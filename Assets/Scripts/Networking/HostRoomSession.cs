using System;
using System.Collections.Generic;
using Playcards4all.Cards;
using Playcards4all.Players;
using Playcards4all.Table;
using UnityEngine;

namespace Playcards4all.Networking
{
    // Authoritative host coordinator: maps connections to seats, enforces privacy/takeover rules,
    // mutates RoomTableState sequentially, and distributes per-client snapshots.
    public sealed class HostRoomSession : IDisposable
    {
        private readonly ITransport _transport;
        private readonly Dictionary<string, string> _connectionToPlayerId = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _playerIdToConnection = new Dictionary<string, string>();

        private string _lastNotice;
        private string _lastActorPlayerId;

        public RoomTableState Table { get; }
        public PlayerState HostPlayer { get; }
        public bool IsActive { get; private set; }

        public event Action<PlayerViewSnapshot> HostSnapshotUpdated;
        public event Action<string> RoomClosed;

        public HostRoomSession(
            ITransport transport,
            string roomId,
            string hostUsername,
            DeckConfig deckConfig,
            System.Random random = null)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            Table = new RoomTableState(roomId, deckConfig, random);

            if (!Table.AddPlayer(hostUsername, true, out PlayerState host, out string error))
            {
                throw new InvalidOperationException($"Failed to create host player: {error}");
            }

            HostPlayer = host;
            IsActive = true;

            _transport.ClientConnected += OnClientConnected;
            _transport.ClientDisconnected += OnClientDisconnected;
            _transport.MessageReceivedFromClient += OnClientMessage;
        }

        public void Start()
        {
            _transport.StartHost(Table.RoomId);
            BroadcastSnapshots($"+ {Table.RoomId}");
        }

        public void Tick()
        {
            _transport.PumpEvents();
        }

        public void ExecuteHostAction(ActionRequestMessage request)
        {
            if (!IsActive || request == null)
            {
                return;
            }

            ProcessAuthenticatedAction(HostPlayer, request, out string error);
            if (!string.IsNullOrEmpty(error))
            {
                _lastNotice = error;
                NotifyHostSnapshot();
            }
        }

        public void Dispose()
        {
            _transport.ClientConnected -= OnClientConnected;
            _transport.ClientDisconnected -= OnClientDisconnected;
            _transport.MessageReceivedFromClient -= OnClientMessage;
            IsActive = false;
        }

        private void OnClientConnected(string connectionId)
        {
            // Wait for explicit Join / Reconnect / Takeover request from client.
        }

        private void OnClientDisconnected(string connectionId)
        {
            if (!_connectionToPlayerId.TryGetValue(connectionId, out string playerId))
            {
                return;
            }

            _connectionToPlayerId.Remove(connectionId);
            if (_playerIdToConnection.TryGetValue(playerId, out string currentConn) && currentConn == connectionId)
            {
                _playerIdToConnection.Remove(playerId);
                PlayerState player = Table.FindPlayerById(playerId);
                if (player != null)
                {
                    player.IsConnected = false;
                    Table.SetDiscardBrowsing(playerId, false);
                    BroadcastSnapshots($"- {player.Username}");
                }
            }
        }

        private void OnClientMessage(string connectionId, string rawJson)
        {
            if (!IsActive || string.IsNullOrEmpty(rawJson))
            {
                return;
            }

            NetworkEnvelope envelope = NetworkEnvelope.Unpack(rawJson);
            if (envelope == null || envelope.type != MessageTypes.ActionRequest)
            {
                return;
            }

            ActionRequestMessage request = JsonUtility.FromJson<ActionRequestMessage>(envelope.payloadJson);
            if (request == null)
            {
                return;
            }

            if (request.action == RoomActionType.Join)
            {
                HandleJoin(connectionId, request);
                return;
            }

            if (request.action == RoomActionType.Reconnect)
            {
                HandleReconnect(connectionId, request);
                return;
            }

            if (request.action == RoomActionType.Takeover)
            {
                HandleTakeover(connectionId, request);
                return;
            }

            if (!_connectionToPlayerId.TryGetValue(connectionId, out string playerId))
            {
                SendError(connectionId, "Not joined to room.");
                return;
            }

            PlayerState player = Table.FindPlayerById(playerId);
            if (player == null)
            {
                SendError(connectionId, "Player seat not found.");
                return;
            }

            if (!ProcessAuthenticatedAction(player, request, out string error) && !string.IsNullOrEmpty(error))
            {
                SendError(connectionId, error);
            }
        }

        private void HandleJoin(string connectionId, ActionRequestMessage request)
        {
            if (!string.Equals(request.roomId, Table.RoomId, StringComparison.OrdinalIgnoreCase))
            {
                SendJoinResult(connectionId, new JoinResultMessage
                {
                    success = false,
                    error = "Invalid room code."
                });
                return;
            }

            PlayerState existing = Table.FindPlayerByUsername(request.username);
            if (existing != null)
            {
                SendJoinResult(connectionId, new JoinResultMessage
                {
                    success = false,
                    requiresTakeoverConfirmation = !existing.IsHost,
                    isHostSeatBlocked = existing.IsHost,
                    error = existing.IsHost
                        ? "Host username cannot be taken over. Choose another name."
                        : "Username is already in use. Confirm takeover or choose another name."
                });
                return;
            }

            if (!Table.AddPlayer(request.username, false, out PlayerState created, out string error))
            {
                SendJoinResult(connectionId, new JoinResultMessage
                {
                    success = false,
                    error = error
                });
                return;
            }

            BindConnection(connectionId, created);
            SendJoinResult(connectionId, new JoinResultMessage
            {
                success = true,
                playerId = created.PlayerId,
                sessionToken = created.SessionToken
            });
            BroadcastSnapshots($"+ {created.Username}");
        }

        private void HandleReconnect(string connectionId, ActionRequestMessage request)
        {
            if (string.IsNullOrEmpty(request.sessionToken))
            {
                SendJoinResult(connectionId, new JoinResultMessage { success = false, error = "Missing session token." });
                return;
            }

            PlayerState matched = null;
            for (int i = 0; i < Table.Players.Count; i++)
            {
                if (Table.Players[i].SessionToken == request.sessionToken)
                {
                    matched = Table.Players[i];
                    break;
                }
            }

            if (matched == null || matched.IsHost)
            {
                SendJoinResult(connectionId, new JoinResultMessage { success = false, error = "Session expired or invalid." });
                return;
            }

            // Reconnect succeeds even if the host regenerated the room code while disconnected.
            if (_playerIdToConnection.TryGetValue(matched.PlayerId, out string oldConn) && oldConn != connectionId)
            {
                _connectionToPlayerId.Remove(oldConn);
                _transport.DisconnectClient(oldConn, "Reconnected on same session.");
            }

            BindConnection(connectionId, matched);
            SendJoinResult(connectionId, new JoinResultMessage
            {
                success = true,
                playerId = matched.PlayerId,
                sessionToken = matched.SessionToken
            });
            BroadcastSnapshots($"↔ {matched.Username}");
        }

        private void HandleTakeover(string connectionId, ActionRequestMessage request)
        {
            if (!request.boolValue)
            {
                SendJoinResult(connectionId, new JoinResultMessage { success = false, error = "Takeover was not confirmed." });
                return;
            }

            if (!string.Equals(request.roomId, Table.RoomId, StringComparison.OrdinalIgnoreCase))
            {
                SendJoinResult(connectionId, new JoinResultMessage { success = false, error = "Invalid room code." });
                return;
            }

            PlayerState target = Table.FindPlayerByUsername(request.username);
            if (target == null)
            {
                SendJoinResult(connectionId, new JoinResultMessage { success = false, error = "Player not found." });
                return;
            }

            if (target.IsHost)
            {
                SendJoinResult(connectionId, new JoinResultMessage
                {
                    success = false,
                    isHostSeatBlocked = true,
                    error = "Host seat cannot be taken over."
                });
                return;
            }

            if (_playerIdToConnection.TryGetValue(target.PlayerId, out string oldConn) && oldConn != connectionId)
            {
                _connectionToPlayerId.Remove(oldConn);
                string replacedJson = NetworkEnvelope.Pack(MessageTypes.Replaced, Table.StateVersion, new NoticeMessage
                {
                    reason = "Your seat was taken over by another device."
                });
                _transport.SendToClient(oldConn, replacedJson);
                _transport.DisconnectClient(oldConn, "Replaced by takeover.");
            }

            target.SessionToken = Guid.NewGuid().ToString("N");
            BindConnection(connectionId, target);

            SendJoinResult(connectionId, new JoinResultMessage
            {
                success = true,
                playerId = target.PlayerId,
                sessionToken = target.SessionToken
            });
            BroadcastSnapshots($"↔ {target.Username}");
        }

        private bool ProcessAuthenticatedAction(PlayerState actor, ActionRequestMessage req, out string error)
        {
            error = null;
            string notice = null;
            bool changed = false;

            switch (req.action)
            {
                case RoomActionType.Draw:
                    changed = Table.TryDrawCard(actor.PlayerId, out _);
                    if (changed)
                    {
                        notice = $"{actor.Username} ← ■";
                    }
                    break;

                case RoomActionType.Deal:
                    changed = Table.TryDealCard(actor.PlayerId, req.targetSeatIndex, out _);
                    if (changed)
                    {
                        PlayerState recipient = Table.FindPlayerBySeat(req.targetSeatIndex);
                        notice = recipient != null ? $"{actor.Username}: ■ → {recipient.Username}" : null;
                    }
                    break;

                case RoomActionType.HandToPlayArea:
                    changed = Table.TryMoveHandCardToPlayArea(actor.PlayerId, req.publicInstanceId, req.canonicalPosition, req.boolValue, out TableCard playedFromHand);
                    if (changed)
                    {
                        notice = req.boolValue && playedFromHand != null
                            ? $"{actor.Username} → {playedFromHand.Card.GetDisplayLabel()}"
                            : $"{actor.Username} → ■";
                    }
                    break;

                case RoomActionType.DeckToPlayArea:
                    changed = Table.TryDrawDeckToPlayArea(actor.PlayerId, req.canonicalPosition, req.boolValue, out TableCard playedFromDeck);
                    if (changed)
                    {
                        notice = req.boolValue && playedFromDeck != null
                            ? $"{actor.Username}: ■ → {playedFromDeck.Card.GetDisplayLabel()}"
                            : $"{actor.Username}: ■ → ■";
                    }
                    break;

                case RoomActionType.FlipPlayAreaCard:
                    changed = Table.TryFlipPlayAreaCardFaceUp(actor.PlayerId, req.publicInstanceId, out TableCard flippedCard);
                    if (changed)
                    {
                        string flippedLabel = flippedCard != null ? flippedCard.Card.GetDisplayLabel() : "□";
                        notice = $"{actor.Username}: ■ → {flippedLabel}";
                    }
                    break;

                case RoomActionType.MovePlayAreaCard:
                    changed = Table.TryMovePlayAreaCard(actor.PlayerId, req.publicInstanceId, req.canonicalPosition, out _);
                    break;

                case RoomActionType.PlayAreaToHand:
                    string takenTableLabel = FindPublicPlayAreaCardLabel(req.publicInstanceId);
                    changed = Table.TryMovePlayAreaCardToHand(actor.PlayerId, req.publicInstanceId, out _);
                    if (changed)
                    {
                        notice = $"{actor.Username} ← {takenTableLabel}";
                    }
                    break;

                case RoomActionType.HandToDiscard:
                    changed = Table.TryMoveHandCardToDiscard(actor.PlayerId, req.publicInstanceId, out TableCard discardedFromHand);
                    if (changed)
                    {
                        string discLabel = discardedFromHand != null ? discardedFromHand.Card.GetDisplayLabel() : "□";
                        notice = $"{actor.Username} → {discLabel} ×";
                    }
                    break;

                case RoomActionType.PlayAreaToDiscard:
                    changed = Table.TryMovePlayAreaCardToDiscard(actor.PlayerId, req.publicInstanceId, out TableCard discardedFromPlay);
                    if (changed)
                    {
                        string discLabel = discardedFromPlay != null ? discardedFromPlay.Card.GetDisplayLabel() : "□";
                        notice = $"{actor.Username}: {discLabel} → ×";
                    }
                    break;

                case RoomActionType.ClearPlayAreaToDiscard:
                    int clearedCount = Table.ClearPlayAreaToDiscard(actor.PlayerId);
                    if (clearedCount > 0)
                    {
                        changed = true;
                        notice = $"{actor.Username}: {clearedCount}□ → ×";
                    }
                    break;

                case RoomActionType.ShuffleDiscardPile:
                    changed = Table.TryShuffleDiscardPile(actor.PlayerId);
                    if (changed)
                    {
                        notice = $"{actor.Username}: ↔×";
                    }
                    break;

                case RoomActionType.ReturnHandToDeck:
                    changed = Table.TryReturnHandCardToDeck(actor.PlayerId, req.publicInstanceId, req.boolValue);
                    if (changed)
                    {
                        notice = req.boolValue ? $"{actor.Username} → ↓■" : $"{actor.Username} → ↑■";
                    }
                    break;

                case RoomActionType.ReturnPlayAreaToDeck:
                    string returnedTableLabel = FindPublicPlayAreaCardLabel(req.publicInstanceId);
                    changed = Table.TryReturnPlayAreaCardToDeck(actor.PlayerId, req.publicInstanceId, req.boolValue);
                    if (changed)
                    {
                        notice = req.boolValue
                            ? $"{actor.Username}: {returnedTableLabel} → ↓■"
                            : $"{actor.Username}: {returnedTableLabel} → ↑■";
                    }
                    break;

                case RoomActionType.ReorderHand:
                    changed = Table.TryReorderHandCard(actor.PlayerId, req.publicInstanceId, req.targetIndex);
                    break;

                case RoomActionType.TakeTopDiscardToHand:
                    changed = Table.TryTakeTopDiscardToHand(actor.PlayerId, out TableCard topDiscardTaken);
                    if (changed)
                    {
                        string takenLabel = topDiscardTaken != null ? topDiscardTaken.Card.GetDisplayLabel() : string.Empty;
                        notice = string.IsNullOrEmpty(takenLabel)
                            ? $"{actor.Username} ← ×"
                            : $"{actor.Username} ← × {takenLabel}";
                    }
                    break;

                case RoomActionType.TakeDiscardCardToHand:
                    changed = Table.TryTakeDiscardCardToHand(actor.PlayerId, req.publicInstanceId, out TableCard discardTaken);
                    if (changed)
                    {
                        string takenLabel = discardTaken != null ? discardTaken.Card.GetDisplayLabel() : string.Empty;
                        notice = string.IsNullOrEmpty(takenLabel)
                            ? $"{actor.Username} ← ×"
                            : $"{actor.Username} ← × {takenLabel}";
                    }
                    break;

                case RoomActionType.TakeTopDiscardToPlayArea:
                    changed = Table.TryTakeTopDiscardToPlayArea(actor.PlayerId, req.canonicalPosition, out TableCard discardToPlay);
                    if (changed)
                    {
                        string movedLabel = discardToPlay != null ? discardToPlay.Card.GetDisplayLabel() : "□";
                        notice = $"{actor.Username}: × → {movedLabel}";
                    }
                    break;

                case RoomActionType.SetDiscardBrowsing:
                    changed = Table.SetDiscardBrowsing(actor.PlayerId, req.boolValue);
                    if (changed && req.boolValue)
                    {
                        notice = $"{actor.Username} → ?×";
                    }
                    break;

                case RoomActionType.ShuffleDeck:
                    Table.ShuffleDeck();
                    changed = true;
                    notice = $"{actor.Username}: ↔■";
                    break;

                case RoomActionType.GatherAndShuffle:
                    Table.GatherAndShuffle();
                    changed = true;
                    notice = $"{actor.Username}: ↓■↔";
                    break;

                case RoomActionType.RequestRandomCard:
                    changed = Table.TryCreateRandomCardRequest(actor.PlayerId, req.targetPlayerId, out _);
                    if (changed)
                    {
                        PlayerState target = Table.FindPlayerById(req.targetPlayerId);
                        notice = target != null ? $"{actor.Username} ←? {target.Username}" : null;
                    }
                    break;

                case RoomActionType.RespondRandomCardRequest:
                    string requesterName = FindPendingRequesterName(req.requestId);
                    changed = Table.TryRespondToRandomCardRequest(actor.PlayerId, req.requestId, req.boolValue, out TableCard transferred);
                    if (changed)
                    {
                        notice = req.boolValue && transferred != null
                            ? $"{actor.Username} → {requesterName}"
                            : $"{actor.Username} ×→ {requesterName}";
                    }
                    break;

                case RoomActionType.LeaveRoom:
                    if (actor.IsHost)
                    {
                        EndRoom("Host ended the room.");
                        return true;
                    }

                    RemovePlayerAndDisconnect(actor, $"- {actor.Username}", "You left the room.");
                    return true;

                case RoomActionType.KickPlayer:
                    if (!actor.IsHost)
                    {
                        error = "Only the host can remove players.";
                        return false;
                    }

                    PlayerState kicked = Table.FindPlayerById(req.targetPlayerId);
                    if (kicked == null || kicked.IsHost)
                    {
                        error = "Cannot remove that player.";
                        return false;
                    }

                    RemovePlayerAndDisconnect(kicked, $"× {kicked.Username}", "You were removed by the host.");
                    return true;

                case RoomActionType.ChangeRoomId:
                    if (!actor.IsHost)
                    {
                        error = "Only the host can change the room code.";
                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(req.roomId))
                    {
                        error = "Room code cannot be empty.";
                        return false;
                    }

                    Table.RoomId = req.roomId.Trim().ToUpperInvariant();
                    (_transport as IosNetworkTransport)?.UpdateAdvertisedRoomCode(Table.RoomId);
                    changed = true;
                    notice = $"↔ {Table.RoomId}";
                    break;

                case RoomActionType.EndRoom:
                    if (!actor.IsHost)
                    {
                        error = "Only the host can end the room.";
                        return false;
                    }

                    EndRoom("Host ended the room.");
                    return true;

                default:
                    error = "Unsupported action.";
                    return false;
            }

            if (changed)
            {
                BroadcastSnapshots(notice, actor.PlayerId);
            }
            else if (string.IsNullOrEmpty(error))
            {
                error = "Action could not be completed.";
            }

            return changed;
        }

        private string FindPublicPlayAreaCardLabel(string publicInstanceId)
        {
            for (int i = 0; i < Table.PlayArea.Count; i++)
            {
                TableCard card = Table.PlayArea[i];
                if (card.PublicInstanceId == publicInstanceId)
                {
                    // Privacy rule: only expose card identity if it was already publicly face-up on the table.
                    return card.IsFaceUp ? card.Card.GetDisplayLabel() : "■";
                }
            }

            return "■";
        }

        private string FindPendingRequesterName(string requestId)
        {
            for (int i = 0; i < Table.PendingCardRequests.Count; i++)
            {
                PendingCardRequest req = Table.PendingCardRequests[i];
                if (req.RequestId == requestId)
                {
                    PlayerState requester = Table.FindPlayerById(req.RequesterPlayerId);
                    if (requester != null)
                    {
                        return requester.Username;
                    }
                }
            }

            return "?";
        }

        private void RemovePlayerAndDisconnect(PlayerState player, string tableNotice, string clientReason)
        {
            if (_playerIdToConnection.TryGetValue(player.PlayerId, out string connId))
            {
                _playerIdToConnection.Remove(player.PlayerId);
                _connectionToPlayerId.Remove(connId);
                string endJson = NetworkEnvelope.Pack(MessageTypes.RoomEnded, Table.StateVersion, new NoticeMessage { reason = clientReason });
                _transport.SendToClient(connId, endJson);
                _transport.DisconnectClient(connId, clientReason);
            }

            Table.RemovePlayerAndDropHandFaceDown(player.PlayerId, out _);
            BroadcastSnapshots(tableNotice);
        }

        private void EndRoom(string reason)
        {
            IsActive = false;
            string json = NetworkEnvelope.Pack(MessageTypes.RoomEnded, Table.StateVersion, new NoticeMessage { reason = reason });

            foreach (var pair in _playerIdToConnection)
            {
                _transport.SendToClient(pair.Value, json);
                _transport.DisconnectClient(pair.Value, reason);
            }

            _connectionToPlayerId.Clear();
            _playerIdToConnection.Clear();
            _transport.Stop();
            RoomClosed?.Invoke(reason);
        }

        private void BindConnection(string connectionId, PlayerState player)
        {
            _connectionToPlayerId[connectionId] = player.PlayerId;
            _playerIdToConnection[player.PlayerId] = connectionId;
            player.IsConnected = true;
        }

        private void BroadcastSnapshots(string notice, string actorPlayerId = null)
        {
            _lastNotice = notice;
            _lastActorPlayerId = actorPlayerId;
            NotifyHostSnapshot();

            foreach (var pair in _playerIdToConnection)
            {
                PlayerState player = Table.FindPlayerById(pair.Key);
                if (player == null)
                {
                    continue;
                }

                PlayerViewSnapshot snapshot = SnapshotBuilder.BuildForPlayer(Table, player, false, notice, _lastActorPlayerId);
                string json = NetworkEnvelope.Pack(MessageTypes.StateSnapshot, snapshot.stateVersion, snapshot);
                _transport.SendToClient(pair.Value, json);
            }
        }

        private void NotifyHostSnapshot()
        {
            PlayerViewSnapshot hostSnapshot = SnapshotBuilder.BuildForPlayer(Table, HostPlayer, false, _lastNotice, _lastActorPlayerId);
            HostSnapshotUpdated?.Invoke(hostSnapshot);
        }

        private void SendJoinResult(string connectionId, JoinResultMessage result)
        {
            string json = NetworkEnvelope.Pack(MessageTypes.JoinResult, Table.StateVersion, result);
            _transport.SendToClient(connectionId, json);
        }

        private void SendError(string connectionId, string error)
        {
            string json = NetworkEnvelope.Pack(MessageTypes.ActionError, Table.StateVersion, new NoticeMessage { reason = error });
            _transport.SendToClient(connectionId, json);
        }
    }
}
