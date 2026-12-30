using System;
using System.Collections.Generic;

namespace Playcards4all.Networking
{
    // In-memory loopback transport for testing host/client multiplayer flows inside Unity Editor
    // without needing to deploy to physical iOS devices on every iteration.
    public sealed class LocalLoopbackHub
    {
        private readonly Dictionary<string, LocalLoopbackTransport> _clients = new Dictionary<string, LocalLoopbackTransport>();
        private LocalLoopbackTransport _host;
        private int _nextConnectionNumber = 1;

        internal void RegisterHost(LocalLoopbackTransport host)
        {
            _host = host;
        }

        internal void UnregisterHost(LocalLoopbackTransport host)
        {
            if (_host == host)
            {
                _host = null;
            }
        }

        internal string ConnectClient(LocalLoopbackTransport client)
        {
            string connId = $"loop_{_nextConnectionNumber++}";
            _clients[connId] = client;
            _host?.Enqueue(() => _host.RaiseClientConnected(connId));
            return connId;
        }

        internal void DisconnectClient(string connId, string reason, bool notifyClient)
        {
            if (!_clients.TryGetValue(connId, out LocalLoopbackTransport client))
            {
                return;
            }

            _clients.Remove(connId);
            if (notifyClient)
            {
                client.Enqueue(() => client.RaiseDisconnectedFromHost(reason));
            }
            else
            {
                _host?.Enqueue(() => _host.RaiseClientDisconnected(connId));
            }
        }

        internal void SendToHost(string connId, string jsonMessage)
        {
            _host?.Enqueue(() => _host.RaiseMessageFromClient(connId, jsonMessage));
        }

        internal void SendToClient(string connId, string jsonMessage)
        {
            if (_clients.TryGetValue(connId, out LocalLoopbackTransport client))
            {
                client.Enqueue(() => client.RaiseMessageFromHost(jsonMessage));
            }
        }
    }

    public sealed class LocalLoopbackTransport : ITransport
    {
        private readonly LocalLoopbackHub _hub;
        private readonly Queue<Action> _queue = new Queue<Action>();
        private string _myConnectionId;

        public bool IsHost { get; private set; }
        public bool IsRunning { get; private set; }

        public event Action<string> ClientConnected;
        public event Action<string> ClientDisconnected;
        public event Action<string, string> MessageReceivedFromClient;
        public event Action<string> MessageReceivedFromHost;
        public event Action<string> DisconnectedFromHost;

        public LocalLoopbackTransport(LocalLoopbackHub hub)
        {
            _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        }

        public void StartHost(string roomId)
        {
            IsHost = true;
            IsRunning = true;
            _hub.RegisterHost(this);
        }

        public void StartClient(string roomId)
        {
            IsHost = false;
            IsRunning = true;
            _myConnectionId = _hub.ConnectClient(this);
        }

        public void Stop()
        {
            if (!IsRunning)
            {
                return;
            }

            IsRunning = false;
            if (IsHost)
            {
                _hub.UnregisterHost(this);
            }
            else if (!string.IsNullOrEmpty(_myConnectionId))
            {
                _hub.DisconnectClient(_myConnectionId, "Client stopped.", false);
                _myConnectionId = null;
            }
        }

        public void SendToClient(string connectionId, string jsonMessage)
        {
            if (IsHost && IsRunning)
            {
                _hub.SendToClient(connectionId, jsonMessage);
            }
        }

        public void SendToHost(string jsonMessage)
        {
            if (!IsHost && IsRunning && !string.IsNullOrEmpty(_myConnectionId))
            {
                _hub.SendToHost(_myConnectionId, jsonMessage);
            }
        }

        public void DisconnectClient(string connectionId, string reason)
        {
            if (IsHost)
            {
                _hub.DisconnectClient(connectionId, reason, true);
            }
        }

        public void PumpEvents()
        {
            while (_queue.Count > 0)
            {
                Action action = _queue.Dequeue();
                action?.Invoke();
            }
        }

        internal void Enqueue(Action action)
        {
            _queue.Enqueue(action);
        }

        internal void RaiseClientConnected(string connId) => ClientConnected?.Invoke(connId);
        internal void RaiseClientDisconnected(string connId) => ClientDisconnected?.Invoke(connId);
        internal void RaiseMessageFromClient(string connId, string json) => MessageReceivedFromClient?.Invoke(connId, json);
        internal void RaiseMessageFromHost(string json) => MessageReceivedFromHost?.Invoke(json);
        internal void RaiseDisconnectedFromHost(string reason) => DisconnectedFromHost?.Invoke(reason);
    }
}
