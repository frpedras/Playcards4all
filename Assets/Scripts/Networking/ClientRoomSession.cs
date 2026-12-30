using System;
using UnityEngine;

namespace Playcards4all.Networking
{
    // Client-side session wrapper over ITransport.
    // All game views render exclusively from the latest privacy-filtered PlayerViewSnapshot.
    public sealed class ClientRoomSession : IDisposable
    {
        private readonly ITransport _transport;
        private string _pendingAction;
        private string _pendingRoomId;
        private string _pendingUsername;
        private string _pendingSessionToken;

        public string PlayerId { get; private set; }
        public string Username { get; private set; }
        public string RoomId { get; private set; }
        public string SessionToken { get; private set; }
        public PlayerViewSnapshot LatestSnapshot { get; private set; }
        public bool IsJoined => !string.IsNullOrEmpty(PlayerId);

        public event Action<JoinResultMessage> JoinResultReceived;
        public event Action<PlayerViewSnapshot> SnapshotUpdated;
        public event Action<string> Replaced;
        public event Action<string> RoomEnded;
        public event Action<string> ErrorReceived;
        public event Action<string> Disconnected;

        public ClientRoomSession(ITransport transport)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _transport.MessageReceivedFromHost += OnMessageFromHost;
            _transport.DisconnectedFromHost += OnDisconnectedFromHost;
        }

        public void ConnectAndJoin(string roomId, string username)
        {
            RoomId = (roomId ?? string.Empty).Trim().ToUpperInvariant();
            Username = (username ?? string.Empty).Trim();
            _pendingAction = "join";
            _pendingRoomId = RoomId;
            _pendingUsername = Username;
            _pendingSessionToken = null;

            _transport.StartClient(RoomId);
            SendPendingAuthRequest();
        }

        public void ConnectAndReconnect(string roomId, string sessionToken)
        {
            RoomId = (roomId ?? string.Empty).Trim().ToUpperInvariant();
            _pendingAction = "reconnect";
            _pendingRoomId = RoomId;
            _pendingUsername = null;
            _pendingSessionToken = sessionToken;

            _transport.StartClient(RoomId);
            SendPendingAuthRequest();
        }

        public void ConfirmTakeover(string roomId, string username)
        {
            RoomId = (roomId ?? string.Empty).Trim().ToUpperInvariant();
            Username = (username ?? string.Empty).Trim();

            var req = new ActionRequestMessage
            {
                action = RoomActionType.Takeover,
                roomId = RoomId,
                username = Username,
                boolValue = true
            };

            SendRawAction(req);
        }

        public void SendAction(ActionRequestMessage request)
        {
            if (request == null || !_transport.IsRunning)
            {
                return;
            }

            SendRawAction(request);
        }

        public void Tick()
        {
            _transport.PumpEvents();
        }

        public void Disconnect()
        {
            _transport.Stop();
        }

        public void Dispose()
        {
            _transport.MessageReceivedFromHost -= OnMessageFromHost;
            _transport.DisconnectedFromHost -= OnDisconnectedFromHost;
            _transport.Stop();
        }

        private void SendPendingAuthRequest()
        {
            if (_pendingAction == "reconnect")
            {
                SendRawAction(new ActionRequestMessage
                {
                    action = RoomActionType.Reconnect,
                    roomId = _pendingRoomId,
                    sessionToken = _pendingSessionToken
                });
                return;
            }

            SendRawAction(new ActionRequestMessage
            {
                action = RoomActionType.Join,
                roomId = _pendingRoomId,
                username = _pendingUsername
            });
        }

        private void SendRawAction(ActionRequestMessage request)
        {
            ulong knownVersion = LatestSnapshot != null ? LatestSnapshot.stateVersion : 0;
            string json = NetworkEnvelope.Pack(MessageTypes.ActionRequest, knownVersion, request);
            _transport.SendToHost(json);
        }

        private void OnMessageFromHost(string rawJson)
        {
            if (string.IsNullOrEmpty(rawJson))
            {
                return;
            }

            NetworkEnvelope envelope = NetworkEnvelope.Unpack(rawJson);
            if (envelope == null)
            {
                return;
            }

            switch (envelope.type)
            {
                case MessageTypes.JoinResult:
                    var joinResult = JsonUtility.FromJson<JoinResultMessage>(envelope.payloadJson);
                    if (joinResult != null && joinResult.success)
                    {
                        PlayerId = joinResult.playerId;
                        SessionToken = joinResult.sessionToken;
                    }
                    JoinResultReceived?.Invoke(joinResult);
                    break;

                case MessageTypes.StateSnapshot:
                    var snapshot = JsonUtility.FromJson<PlayerViewSnapshot>(envelope.payloadJson);
                    if (snapshot != null)
                    {
                        // Ignore stale out-of-order snapshots.
                        if (LatestSnapshot != null && snapshot.stateVersion < LatestSnapshot.stateVersion)
                        {
                            return;
                        }

                        LatestSnapshot = snapshot;
                        RoomId = snapshot.roomId;
                        PlayerId = snapshot.myPlayerId;
                        SessionToken = snapshot.mySessionToken;
                        SnapshotUpdated?.Invoke(snapshot);
                    }
                    break;

                case MessageTypes.Replaced:
                    var replaced = JsonUtility.FromJson<NoticeMessage>(envelope.payloadJson);
                    Replaced?.Invoke(replaced != null ? replaced.reason : "Your seat was taken over.");
                    break;

                case MessageTypes.RoomEnded:
                    var ended = JsonUtility.FromJson<NoticeMessage>(envelope.payloadJson);
                    RoomEnded?.Invoke(ended != null ? ended.reason : "Room ended.");
                    break;

                case MessageTypes.ActionError:
                    var err = JsonUtility.FromJson<NoticeMessage>(envelope.payloadJson);
                    ErrorReceived?.Invoke(err != null ? err.reason : "Action failed.");
                    break;
            }
        }

        private void OnDisconnectedFromHost(string reason)
        {
            Disconnected?.Invoke(reason);
        }
    }
}
