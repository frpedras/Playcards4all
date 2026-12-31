#if os(iOS)
import CryptoKit
import Dispatch
import Foundation
import Network
import Security

// Native iOS offline peer-to-peer transport built on Apple Network.framework.
// Uses Bonjour discovery (_playcards._tcp) with includePeerToPeer = true (AWDL)
// and TLS 1.2 Pre-Shared Key (PSK) derived from the room code.
// No internet connection or Wi-Fi router is required, as long as Wi-Fi is switched ON.
final class PlaycardsLocalNetworkManager {
    static let shared = PlaycardsLocalNetworkManager()

    private static let serviceType = "_playcards._tcp"
    private static let maxFrameBytes = 1024 * 1024

    private let queue = DispatchQueue(label: "com.playcards4all.localnetwork", qos: .userInitiated)

    private var listener: NWListener?
    private var browser: NWBrowser?
    private var clientConnection: NWConnection?
    private var hostConnections: [String: NWConnection] = [:]
    private var connectionBuffers: [String: Data] = [:]
    private var nextConnNumber: Int = 1

    private var isHostMode = false
    private var activeRoomCode = ""
    private var hasConnectedAsClient = false
    private var isClientReady = false
    private var pendingClientMessages: [String] = []
    private var myPeerInstanceName = "pc4a-\(UUID().uuidString.prefix(8))"

    // C function pointer callbacks registered from Unity C# (IL2CPP-safe).
    private var onClientConnected: (@convention(c) (UnsafePointer<CChar>?) -> Void)?
    private var onClientDisconnected: (@convention(c) (UnsafePointer<CChar>?) -> Void)?
    private var onMessageFromClient: (@convention(c) (UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> Void)?
    private var onMessageFromHost: (@convention(c) (UnsafePointer<CChar>?) -> Void)?
    private var onDisconnectedFromHost: (@convention(c) (UnsafePointer<CChar>?) -> Void)?
    private var onStatusChanged: (@convention(c) (UnsafePointer<CChar>?) -> Void)?

    func registerCallbacks(
        clientConnected: (@convention(c) (UnsafePointer<CChar>?) -> Void)?,
        clientDisconnected: (@convention(c) (UnsafePointer<CChar>?) -> Void)?,
        messageFromClient: (@convention(c) (UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> Void)?,
        messageFromHost: (@convention(c) (UnsafePointer<CChar>?) -> Void)?,
        disconnectedFromHost: (@convention(c) (UnsafePointer<CChar>?) -> Void)?,
        statusChanged: (@convention(c) (UnsafePointer<CChar>?) -> Void)?
    ) {
        queue.async {
            self.onClientConnected = clientConnected
            self.onClientDisconnected = clientDisconnected
            self.onMessageFromClient = messageFromClient
            self.onMessageFromHost = messageFromHost
            self.onDisconnectedFromHost = disconnectedFromHost
            self.onStatusChanged = statusChanged
        }
    }

    func startHost(roomCode: String) {
        queue.async {
            self.stopInternal()
            self.isHostMode = true
            self.activeRoomCode = roomCode.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
            self.startListener(roomCode: self.activeRoomCode)
        }
    }

    // Replaces the listener for new joins without tearing down already-connected client sockets.
    func updateHostRoomCode(roomCode: String) {
        queue.async {
            guard self.isHostMode else { return }
            let normalized = roomCode.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
            guard !normalized.isEmpty, normalized != self.activeRoomCode else { return }

            self.activeRoomCode = normalized
            self.listener?.cancel()
            self.listener = nil
            self.startListener(roomCode: normalized)
            self.emitStatus("Room code updated to \(normalized)")
        }
    }

    func startClient(roomCode: String) {
        queue.async {
            self.stopInternal()
            self.isHostMode = false
            self.hasConnectedAsClient = false
            self.activeRoomCode = roomCode.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
            self.startBrowsing(roomCode: self.activeRoomCode)
        }
    }

    func stop() {
        queue.async {
            self.stopInternal()
        }
    }

    func sendToClient(connectionId: String, message: String) {
        queue.async {
            guard let conn = self.hostConnections[connectionId] else { return }
            self.sendFramed(message, over: conn)
        }
    }

    func sendToHost(message: String) {
        queue.async {
            // Buffer outgoing Join/Reconnect messages while NWBrowser & TLS-PSK finish connecting.
            guard let conn = self.clientConnection, self.isClientReady else {
                self.pendingClientMessages.append(message)
                return
            }
            self.sendFramed(message, over: conn)
        }
    }

    func disconnectClient(connectionId: String) {
        queue.async {
            guard let conn = self.hostConnections.removeValue(forKey: connectionId) else { return }
            self.connectionBuffers.removeValue(forKey: connectionId)
            // Give any final RoomEnded / Replaced frame queued right before disconnect time to flush.
            self.queue.asyncAfter(deadline: .now() + 0.15) {
                conn.cancel()
            }
        }
    }

    private func stopInternal() {
        browser?.cancel()
        browser = nil

        listener?.cancel()
        listener = nil

        clientConnection?.cancel()
        clientConnection = nil

        for (_, conn) in hostConnections {
            conn.cancel()
        }
        hostConnections.removeAll()
        connectionBuffers.removeAll()
        pendingClientMessages.removeAll()
        hasConnectedAsClient = false
        isClientReady = false
    }

    private func startListener(roomCode: String) {
        let params = makeTlsPskParameters(roomCode: roomCode)
        do {
            let listener = try NWListener(using: params)
            let txtRecord = NWTXTRecord(["room": roomCode])
            listener.service = NWListener.Service(name: myPeerInstanceName, type: Self.serviceType, txtRecord: txtRecord)

            listener.stateUpdateHandler = { [weak self] state in
                guard let self = self else { return }
                switch state {
                case .ready:
                    self.emitStatus("Hosting room \(roomCode) (offline P2P ready)")
                case .waiting(let error):
                    self.emitStatus("Waiting for Wi-Fi / permission: \(error.localizedDescription)")
                case .failed(let error):
                    self.emitStatus("Host failed: \(error.localizedDescription)")
                case .cancelled:
                    break
                default:
                    break
                }
            }

            listener.newConnectionHandler = { [weak self] connection in
                self?.acceptIncomingClient(connection)
            }

            self.listener = listener
            listener.start(queue: queue)
        } catch {
            emitStatus("Unable to start host listener: \(error.localizedDescription)")
        }
    }

    private func acceptIncomingClient(_ connection: NWConnection) {
        let connId = "ios_\(nextConnNumber)"
        nextConnNumber += 1

        hostConnections[connId] = connection
        connectionBuffers[connId] = Data()

        connection.stateUpdateHandler = { [weak self] state in
            guard let self = self else { return }
            switch state {
            case .ready:
                self.emitString(self.onClientConnected, connId)
                self.receiveLoop(key: connId, connection: connection, isClientSide: false)
            case .failed, .cancelled:
                if self.hostConnections.removeValue(forKey: connId) != nil {
                    self.connectionBuffers.removeValue(forKey: connId)
                    self.emitString(self.onClientDisconnected, connId)
                }
            default:
                break
            }
        }

        connection.start(queue: queue)
    }

    private func startBrowsing(roomCode: String) {
        let browseParams = NWParameters()
        browseParams.includePeerToPeer = true

        let descriptor = NWBrowser.Descriptor.bonjourWithTXTRecord(type: Self.serviceType, domain: "local.")
        let browser = NWBrowser(for: descriptor, using: browseParams)

        browser.stateUpdateHandler = { [weak self] state in
            guard let self = self else { return }
            switch state {
            case .ready:
                self.emitStatus("Searching for room \(roomCode)...")
            case .waiting(let error):
                self.emitStatus("Check Wi-Fi & Local Network permission: \(error.localizedDescription)")
            case .failed(let error):
                self.emitStatus("Search failed: \(error.localizedDescription)")
            case .cancelled:
                break
            default:
                break
            }
        }

        browser.browseResultsChangedHandler = { [weak self] results, _ in
            guard let self = self, !self.hasConnectedAsClient else { return }

            for result in results {
                if case let .bonjour(txtRecord) = result.metadata {
                    let advertisedRoom = txtRecord["room"]?.uppercased() ?? ""
                    if advertisedRoom == roomCode {
                        self.connectToHost(endpoint: result.endpoint, roomCode: roomCode)
                        break
                    }
                }
            }
        }

        self.browser = browser
        browser.start(queue: queue)
    }

    private func connectToHost(endpoint: NWEndpoint, roomCode: String) {
        hasConnectedAsClient = true
        browser?.cancel()
        browser = nil

        let params = makeTlsPskParameters(roomCode: roomCode)
        let connection = NWConnection(to: endpoint, using: params)
        clientConnection = connection
        connectionBuffers["__host__"] = Data()

        connection.stateUpdateHandler = { [weak self] state in
            guard let self = self else { return }
            switch state {
            case .ready:
                self.isClientReady = true
                self.emitStatus("Connected to room \(roomCode)")
                let queued = self.pendingClientMessages
                self.pendingClientMessages.removeAll()
                for msg in queued {
                    self.sendFramed(msg, over: connection)
                }
                self.receiveLoop(key: "__host__", connection: connection, isClientSide: true)
            case .waiting(let error):
                self.emitStatus("Connecting... \(error.localizedDescription)")
            case .failed(let error):
                self.connectionBuffers.removeValue(forKey: "__host__")
                self.clientConnection = nil
                self.hasConnectedAsClient = false
                self.isClientReady = false
                self.pendingClientMessages.removeAll()
                self.emitString(self.onDisconnectedFromHost, "Connection failed: \(error.localizedDescription)")
            case .cancelled:
                self.connectionBuffers.removeValue(forKey: "__host__")
                self.clientConnection = nil
                self.hasConnectedAsClient = false
                self.isClientReady = false
                self.pendingClientMessages.removeAll()
                self.emitString(self.onDisconnectedFromHost, "Disconnected from host.")
            default:
                break
            }
        }

        connection.start(queue: queue)
    }

    private func makeTlsPskParameters(roomCode: String) -> NWParameters {
        let tlsOptions = NWProtocolTLS.Options()
        let secOptions = tlsOptions.securityProtocolOptions

        sec_protocol_options_set_min_tls_protocol_version(secOptions, .TLSv12)
        sec_protocol_options_set_max_tls_protocol_version(secOptions, .TLSv12)

        // TLS_PSK_WITH_AES_128_GCM_SHA256 (RFC 5487, 0x00A8).
        if let suite = tls_ciphersuite_t(rawValue: 0x00A8) {
            sec_protocol_options_append_tls_ciphersuite(secOptions, suite)
        }

        let seed = Data("playcards4all-v1:\(roomCode.uppercased())".utf8)
        let digest = SHA256.hash(data: seed)
        let pskKey = Data(digest)
        let pskIdentity = Data("room:\(roomCode.uppercased())".utf8)

        let keyDispatch = makeDispatchData(from: pskKey)
        let idDispatch = makeDispatchData(from: pskIdentity)
        sec_protocol_options_add_pre_shared_key(secOptions, keyDispatch, idDispatch)

        let tcpOptions = NWProtocolTCP.Options()
        tcpOptions.noDelay = true

        let params = NWParameters(tls: tlsOptions, tcp: tcpOptions)
        params.includePeerToPeer = true
        return params
    }

    private func makeDispatchData(from data: Data) -> dispatch_data_t {
        return data.withUnsafeBytes { rawBuffer in
            return DispatchData(bytes: rawBuffer) as __DispatchData
        }
    }

    private func sendFramed(_ message: String, over connection: NWConnection) {
        let payload = Data(message.utf8)
        guard payload.count <= Self.maxFrameBytes else {
            emitStatus("Outgoing message too large (\(payload.count) bytes).")
            return
        }

        // 4-byte little-endian length prefix matching C# MessageFramer.
        var length = UInt32(payload.count).littleEndian
        var frame = Data(bytes: &length, count: 4)
        frame.append(payload)

        connection.send(content: frame, completion: .contentProcessed { [weak self] error in
            if let error = error {
                self?.emitStatus("Send error: \(error.localizedDescription)")
            }
        })
    }

    private func receiveLoop(key: String, connection: NWConnection, isClientSide: Bool) {
        connection.receive(minimumIncompleteLength: 1, maximumLength: 65536) { [weak self] data, _, isComplete, error in
            guard let self = self else { return }

            if let data = data, !data.isEmpty {
                var buffer = self.connectionBuffers[key] ?? Data()
                buffer.append(data)

                let extracted = self.extractFrames(from: &buffer)
                self.connectionBuffers[key] = buffer

                for msg in extracted {
                    if isClientSide {
                        self.emitString(self.onMessageFromHost, msg)
                    } else {
                        self.emitPair(self.onMessageFromClient, key, msg)
                    }
                }
            }

            if let error = error {
                self.emitStatus("Receive error: \(error.localizedDescription)")
                connection.cancel()
                return
            }

            if isComplete {
                connection.cancel()
                return
            }

            self.receiveLoop(key: key, connection: connection, isClientSide: isClientSide)
        }
    }

    private func extractFrames(from buffer: inout Data) -> [String] {
        var messages: [String] = []
        while buffer.count >= 4 {
            let length = buffer.withUnsafeBytes { raw -> Int in
                let b0 = Int(raw[0])
                let b1 = Int(raw[1]) << 8
                let b2 = Int(raw[2]) << 16
                let b3 = Int(raw[3]) << 24
                return b0 | b1 | b2 | b3
            }

            if length < 0 || length > Self.maxFrameBytes {
                buffer.removeAll()
                emitStatus("Corrupt frame received (length \(length)).")
                break
            }

            if buffer.count < 4 + length {
                break
            }

            let start = buffer.index(buffer.startIndex, offsetBy: 4)
            let end = buffer.index(start, offsetBy: length)
            let payload = buffer.subdata(in: start..<end)
            buffer.removeSubrange(buffer.startIndex..<end)

            if let text = String(data: payload, encoding: .utf8) {
                messages.append(text)
            }
        }

        return messages
    }

    private func emitStatus(_ message: String) {
        emitString(onStatusChanged, message)
    }

    private func emitString(_ callback: (@convention(c) (UnsafePointer<CChar>?) -> Void)?, _ value: String) {
        guard let callback = callback else { return }
        value.withCString { cStr in
            callback(cStr)
        }
    }

    private func emitPair(_ callback: (@convention(c) (UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> Void)?, _ first: String, _ second: String) {
        guard let callback = callback else { return }
        first.withCString { cFirst in
            second.withCString { cSecond in
                callback(cFirst, cSecond)
            }
        }
    }
}

// MARK: - C ABI exports for Unity C# P/Invoke

@_cdecl("PlaycardsNet_RegisterCallbacks")
public func PlaycardsNet_RegisterCallbacks(
    _ clientConnected: (@convention(c) (UnsafePointer<CChar>?) -> Void)?,
    _ clientDisconnected: (@convention(c) (UnsafePointer<CChar>?) -> Void)?,
    _ messageFromClient: (@convention(c) (UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> Void)?,
    _ messageFromHost: (@convention(c) (UnsafePointer<CChar>?) -> Void)?,
    _ disconnectedFromHost: (@convention(c) (UnsafePointer<CChar>?) -> Void)?,
    _ statusChanged: (@convention(c) (UnsafePointer<CChar>?) -> Void)?
) {
    PlaycardsLocalNetworkManager.shared.registerCallbacks(
        clientConnected: clientConnected,
        clientDisconnected: clientDisconnected,
        messageFromClient: messageFromClient,
        messageFromHost: messageFromHost,
        disconnectedFromHost: disconnectedFromHost,
        statusChanged: statusChanged
    )
}

@_cdecl("PlaycardsNet_StartHost")
public func PlaycardsNet_StartHost(_ roomCodePtr: UnsafePointer<CChar>?) {
    guard let roomCodePtr = roomCodePtr else { return }
    PlaycardsLocalNetworkManager.shared.startHost(roomCode: String(cString: roomCodePtr))
}

@_cdecl("PlaycardsNet_UpdateRoomCode")
public func PlaycardsNet_UpdateRoomCode(_ roomCodePtr: UnsafePointer<CChar>?) {
    guard let roomCodePtr = roomCodePtr else { return }
    PlaycardsLocalNetworkManager.shared.updateHostRoomCode(roomCode: String(cString: roomCodePtr))
}

@_cdecl("PlaycardsNet_StartClient")
public func PlaycardsNet_StartClient(_ roomCodePtr: UnsafePointer<CChar>?) {
    guard let roomCodePtr = roomCodePtr else { return }
    PlaycardsLocalNetworkManager.shared.startClient(roomCode: String(cString: roomCodePtr))
}

@_cdecl("PlaycardsNet_Stop")
public func PlaycardsNet_Stop() {
    PlaycardsLocalNetworkManager.shared.stop()
}

@_cdecl("PlaycardsNet_SendToClient")
public func PlaycardsNet_SendToClient(_ connIdPtr: UnsafePointer<CChar>?, _ messagePtr: UnsafePointer<CChar>?) {
    guard let connIdPtr = connIdPtr, let messagePtr = messagePtr else { return }
    PlaycardsLocalNetworkManager.shared.sendToClient(
        connectionId: String(cString: connIdPtr),
        message: String(cString: messagePtr)
    )
}

@_cdecl("PlaycardsNet_SendToHost")
public func PlaycardsNet_SendToHost(_ messagePtr: UnsafePointer<CChar>?) {
    guard let messagePtr = messagePtr else { return }
    PlaycardsLocalNetworkManager.shared.sendToHost(message: String(cString: messagePtr))
}

@_cdecl("PlaycardsNet_DisconnectClient")
public func PlaycardsNet_DisconnectClient(_ connIdPtr: UnsafePointer<CChar>?) {
    guard let connIdPtr = connIdPtr else { return }
    PlaycardsLocalNetworkManager.shared.disconnectClient(connectionId: String(cString: connIdPtr))
}
#endif
