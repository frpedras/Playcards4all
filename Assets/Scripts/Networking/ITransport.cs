using System;

namespace Playcards4all.Networking
{
    // Minimal transport seam so gameplay/room logic runs identically over
    // local loopback in the Unity Editor and native Apple Network.framework on iOS.
    public interface ITransport
    {
        bool IsHost { get; }
        bool IsRunning { get; }

        event Action<string> ClientConnected;
        event Action<string> ClientDisconnected;
        event Action<string, string> MessageReceivedFromClient;
        event Action<string> MessageReceivedFromHost;
        event Action<string> DisconnectedFromHost;

        void StartHost(string roomId);
        void StartClient(string roomId);
        void Stop();

        void SendToClient(string connectionId, string jsonMessage);
        void SendToHost(string jsonMessage);
        void DisconnectClient(string connectionId, string reason);

        // Drain any background-thread callbacks onto Unity's main thread.
        void PumpEvents();
    }
}
