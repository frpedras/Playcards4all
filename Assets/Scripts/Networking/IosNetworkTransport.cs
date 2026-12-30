using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Playcards4all.Networking
{
    // Native iOS ITransport backed by Apple Network.framework (PlaycardsLocalNetwork.swift).
    // Background callbacks from Swift are queued under a lock and drained on Unity's main thread via PumpEvents().
    public sealed class IosNetworkTransport : ITransport
    {
        public bool IsHost { get; private set; }
        public bool IsRunning { get; private set; }

#if !UNITY_IOS || UNITY_EDITOR
#pragma warning disable CS0067
#endif
        public event Action<string> ClientConnected;
        public event Action<string> ClientDisconnected;
        public event Action<string, string> MessageReceivedFromClient;
        public event Action<string> MessageReceivedFromHost;
        public event Action<string> DisconnectedFromHost;
#if !UNITY_IOS || UNITY_EDITOR
#pragma warning restore CS0067
#endif
        public event Action<string> StatusChanged;

#if UNITY_IOS && !UNITY_EDITOR
        private delegate void OneStringCallback(string value);
        private delegate void TwoStringCallback(string first, string second);

        [DllImport("__Internal")]
        private static extern void PlaycardsNet_RegisterCallbacks(
            OneStringCallback clientConnected,
            OneStringCallback clientDisconnected,
            TwoStringCallback messageFromClient,
            OneStringCallback messageFromHost,
            OneStringCallback disconnectedFromHost,
            OneStringCallback statusChanged);

        [DllImport("__Internal")]
        private static extern void PlaycardsNet_StartHost(string roomCode);

        [DllImport("__Internal")]
        private static extern void PlaycardsNet_UpdateRoomCode(string roomCode);

        [DllImport("__Internal")]
        private static extern void PlaycardsNet_StartClient(string roomCode);

        [DllImport("__Internal")]
        private static extern void PlaycardsNet_Stop();

        [DllImport("__Internal")]
        private static extern void PlaycardsNet_SendToClient(string connectionId, string message);

        [DllImport("__Internal")]
        private static extern void PlaycardsNet_SendToHost(string message);

        [DllImport("__Internal")]
        private static extern void PlaycardsNet_DisconnectClient(string connectionId);

        // Cache delegates statically so IL2CPP/GC never collects them while Swift holds function pointers.
        private static readonly OneStringCallback CachedClientConnected = OnNativeClientConnected;
        private static readonly OneStringCallback CachedClientDisconnected = OnNativeClientDisconnected;
        private static readonly TwoStringCallback CachedMessageFromClient = OnNativeMessageFromClient;
        private static readonly OneStringCallback CachedMessageFromHost = OnNativeMessageFromHost;
        private static readonly OneStringCallback CachedDisconnectedFromHost = OnNativeDisconnectedFromHost;
        private static readonly OneStringCallback CachedStatusChanged = OnNativeStatusChanged;

        private static IosNetworkTransport _activeInstance;
        private static bool _callbacksRegistered;
#endif

        private readonly object _queueLock = new object();
        private readonly Queue<Action> _mainThreadQueue = new Queue<Action>();

        public void StartHost(string roomId)
        {
            IsHost = true;
            IsRunning = true;

#if UNITY_IOS && !UNITY_EDITOR
            EnsureRegistered();
            PlaycardsNet_StartHost(roomId);
#else
            Enqueue(() => StatusChanged?.Invoke("iOS Network.framework transport is only active on physical iOS devices."));
#endif
        }

        public void UpdateAdvertisedRoomCode(string newRoomId)
        {
#if UNITY_IOS && !UNITY_EDITOR
            if (IsHost && IsRunning)
            {
                PlaycardsNet_UpdateRoomCode(newRoomId);
            }
#endif
        }

        public void StartClient(string roomId)
        {
            IsHost = false;
            IsRunning = true;

#if UNITY_IOS && !UNITY_EDITOR
            EnsureRegistered();
            PlaycardsNet_StartClient(roomId);
#else
            Enqueue(() => StatusChanged?.Invoke("iOS Network.framework transport is only active on physical iOS devices."));
#endif
        }

        public void Stop()
        {
            IsRunning = false;

#if UNITY_IOS && !UNITY_EDITOR
            PlaycardsNet_Stop();
            if (_activeInstance == this)
            {
                _activeInstance = null;
            }
#endif
        }

        public void SendToClient(string connectionId, string jsonMessage)
        {
#if UNITY_IOS && !UNITY_EDITOR
            if (IsHost && IsRunning)
            {
                PlaycardsNet_SendToClient(connectionId, jsonMessage);
            }
#endif
        }

        public void SendToHost(string jsonMessage)
        {
#if UNITY_IOS && !UNITY_EDITOR
            if (!IsHost && IsRunning)
            {
                PlaycardsNet_SendToHost(jsonMessage);
            }
#endif
        }

        public void DisconnectClient(string connectionId, string reason)
        {
#if UNITY_IOS && !UNITY_EDITOR
            if (IsHost)
            {
                PlaycardsNet_DisconnectClient(connectionId);
            }
#endif
        }

        public void PumpEvents()
        {
            while (true)
            {
                Action next = null;
                lock (_queueLock)
                {
                    if (_mainThreadQueue.Count == 0)
                    {
                        break;
                    }

                    next = _mainThreadQueue.Dequeue();
                }

                next?.Invoke();
            }
        }

        private void Enqueue(Action action)
        {
            lock (_queueLock)
            {
                _mainThreadQueue.Enqueue(action);
            }
        }

#if UNITY_IOS && !UNITY_EDITOR
        private void EnsureRegistered()
        {
            _activeInstance = this;
            if (_callbacksRegistered)
            {
                return;
            }

            PlaycardsNet_RegisterCallbacks(
                CachedClientConnected,
                CachedClientDisconnected,
                CachedMessageFromClient,
                CachedMessageFromHost,
                CachedDisconnectedFromHost,
                CachedStatusChanged);
            _callbacksRegistered = true;
        }

        [AOT.MonoPInvokeCallback(typeof(OneStringCallback))]
        private static void OnNativeClientConnected(string connectionId)
        {
            IosNetworkTransport instance = _activeInstance;
            instance?.Enqueue(() => instance.ClientConnected?.Invoke(connectionId));
        }

        [AOT.MonoPInvokeCallback(typeof(OneStringCallback))]
        private static void OnNativeClientDisconnected(string connectionId)
        {
            IosNetworkTransport instance = _activeInstance;
            instance?.Enqueue(() => instance.ClientDisconnected?.Invoke(connectionId));
        }

        [AOT.MonoPInvokeCallback(typeof(TwoStringCallback))]
        private static void OnNativeMessageFromClient(string connectionId, string jsonMessage)
        {
            IosNetworkTransport instance = _activeInstance;
            instance?.Enqueue(() => instance.MessageReceivedFromClient?.Invoke(connectionId, jsonMessage));
        }

        [AOT.MonoPInvokeCallback(typeof(OneStringCallback))]
        private static void OnNativeMessageFromHost(string jsonMessage)
        {
            IosNetworkTransport instance = _activeInstance;
            instance?.Enqueue(() => instance.MessageReceivedFromHost?.Invoke(jsonMessage));
        }

        [AOT.MonoPInvokeCallback(typeof(OneStringCallback))]
        private static void OnNativeDisconnectedFromHost(string reason)
        {
            IosNetworkTransport instance = _activeInstance;
            instance?.Enqueue(() => instance.DisconnectedFromHost?.Invoke(reason));
        }

        [AOT.MonoPInvokeCallback(typeof(OneStringCallback))]
        private static void OnNativeStatusChanged(string status)
        {
            IosNetworkTransport instance = _activeInstance;
            instance?.Enqueue(() => instance.StatusChanged?.Invoke(status));
        }
#endif
    }
}
