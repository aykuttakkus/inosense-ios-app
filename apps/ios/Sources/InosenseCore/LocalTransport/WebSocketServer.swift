import Foundation
import Network

public enum WebSocketServerError: Error, Sendable {
    case notConnected   // send() çağrıldığında aktif bağlantı yok
    case alreadyStopped // start() zaten iptal edildi veya listener kapalı
}

/// NWListener + NWProtocolWebSocket üzerine kurulu, tek istemcili WebSocket sunucusu.
///
/// Tüm mutable state actor izolasyonu ile korunur.
/// Network.framework callback'leri serial `queue` üzerinde çalışır;
/// actor'a `Task { await self.method() }` köprüsüyle iletilir.
public actor WebSocketServer {

    private var listener: NWListener?
    private var activeConnection: NWConnection?
    private let queue = DispatchQueue(label: "inosense.ws.server", qos: .userInitiated)

    /// `start()` devam ettiği sürece tutulur; yalnız bir kez resume edilir.
    private var startContinuation: CheckedContinuation<UInt16, Error>?

    /// Gelen mesajları sırayla işleyen tek task.
    private var receiveTask: Task<Void, Never>?

    private var connectHandler: (@Sendable () async -> Void)?
    private var messageHandler: (@Sendable (Data) async -> Void)?
    private var disconnectHandler: (@Sendable () async -> Void)?

    public init() throws {
        let wsOptions = NWProtocolWebSocket.Options(.version13)
        let params = NWParameters.tcp
        params.defaultProtocolStack.applicationProtocols.insert(wsOptions, at: 0)
        self.listener = try NWListener(using: params)
    }

    // MARK: - Public API

    /// Mesaj ve bağlantı işleyicilerini ayarlar. `start()` öncesinde çağrılmalıdır.
    public func configure(
        onConnect: (@Sendable () async -> Void)? = nil,
        onMessage: @escaping @Sendable (Data) async -> Void,
        onDisconnect: (@Sendable () async -> Void)? = nil
    ) {
        self.connectHandler = onConnect
        self.messageHandler = onMessage
        self.disconnectHandler = onDisconnect
    }

    /// Listener'ı başlatır ve OS'un atadığı portu döner.
    /// Continuation yalnız bir kez resume edilir; tekrar `.cancelled`/`.failed` gelirse görmezden gelinir.
    public func start() async throws -> UInt16 {
        guard let listener else { throw WebSocketServerError.alreadyStopped }

        return try await withCheckedThrowingContinuation { continuation in
            self.startContinuation = continuation

            listener.stateUpdateHandler = { [weak self] state in
                Task { await self?.handleListenerState(state) }
            }
            listener.newConnectionHandler = { [weak self] connection in
                Task { await self?.accept(connection) }
            }
            listener.start(queue: queue)
        }
    }

    /// Metin frame gönderir. Aktif bağlantı yoksa `notConnected` fırlatır.
    public func send(_ data: Data) async throws {
        guard let connection = activeConnection else {
            throw WebSocketServerError.notConnected
        }
        try await withCheckedThrowingContinuation { (cont: CheckedContinuation<Void, Error>) in
            let metadata = NWProtocolWebSocket.Metadata(opcode: .text)
            let ctx = NWConnection.ContentContext(identifier: "ws-text", metadata: [metadata])
            connection.send(content: data, contentContext: ctx, isComplete: true,
                            completion: .contentProcessed { error in
                                if let error { cont.resume(throwing: error) } else { cont.resume() }
                            })
        }
    }

    /// Aktif bağlantıyı kapatır; NWListener çalışmaya devam eder.
    /// Bağlantı kesilmesi onDisconnect handler'ını normal state machine akışıyla tetikler.
    public func closeActiveConnection() {
        activeConnection?.cancel()
    }

    /// Listener ve aktif bağlantıyı kapatır. `onDisconnect` çağrılmaz (bilinçli durdurma).
    public func stop() {
        // activeConnection'ı temizle → handleDisconnect guard'ı geçemez → onDisconnect çağrılmaz
        let conn = activeConnection
        activeConnection = nil
        receiveTask?.cancel()
        receiveTask = nil
        conn?.cancel()
        listener?.cancel()
        listener = nil

        // Henüz çözülmemiş start continuation varsa iptal edildiğini bildir
        if let cont = startContinuation {
            startContinuation = nil
            cont.resume(throwing: CancellationError())
        }
    }

    // MARK: - Listener callbacks

    private func handleListenerState(_ state: NWListener.State) {
        // startContinuation nil ise zaten resume edilmiş; çift resume'u önler
        guard let continuation = startContinuation else { return }
        switch state {
        case .ready:
            guard let port = listener?.port?.rawValue else { return }
            startContinuation = nil
            continuation.resume(returning: port)
        case .failed(let error):
            startContinuation = nil
            continuation.resume(throwing: error)
        case .cancelled:
            startContinuation = nil
            continuation.resume(throwing: CancellationError())
        default:
            break
        }
    }

    // MARK: - Connection management

    private func accept(_ newConnection: NWConnection) async {
        // İkinci bağlantı anında reddedilir; mevcut aktif bağlantı etkilenmez
        guard activeConnection == nil else {
            newConnection.cancel()
            return
        }
        activeConnection = newConnection

        let (stream, streamCont) = AsyncStream<Data>.makeStream()

        newConnection.stateUpdateHandler = { [weak self, streamCont] state in
            switch state {
            case .cancelled, .failed:
                // Stream'i kapat; consumer task kendi handleDisconnect'ini çağırır
                streamCont.finish()
                Task { await self?.handleDisconnect(for: newConnection) }
            default:
                break
            }
        }

        // Non-isolated döngü: queue'da çalışır, actor'a hop yapmadan mesajları stream'e alır
        startReceiveLoop(on: newConnection, into: streamCont)

        // Tek consumer task: mesajları sırayla işler, çift çağrıyı önler
        receiveTask = Task { [weak self] in
            guard let self else { return }
            for await data in stream {
                await messageHandler?(data)
            }
            // Stream bitti (bağlantı kapandı veya hata)
            await handleDisconnect(for: newConnection)
        }

        newConnection.start(queue: queue)
        await connectHandler?()
    }

    /// Yalnız ilgili bağlantı hâlâ aktifse temizler; `onDisconnect` tek çağrılır.
    private func handleDisconnect(for connection: NWConnection) async {
        guard activeConnection === connection else { return }
        activeConnection = nil
        receiveTask?.cancel()
        receiveTask = nil
        await disconnectHandler?()
    }

    // MARK: - Non-isolated receive loop

    /// Actor'a hop yapmadan queue üzerinde recursive çalışır.
    /// Hata veya bağlantı kapanışında stream'i kapatır; döngü durur.
    nonisolated private func startReceiveLoop(on connection: NWConnection,
                                              into continuation: AsyncStream<Data>.Continuation) {
        connection.receiveMessage { [weak self, continuation] data, _, _, error in
            guard error == nil else {
                continuation.finish()
                return
            }
            if let data, !data.isEmpty {
                continuation.yield(data)
            }
            self?.startReceiveLoop(on: connection, into: continuation)
        }
    }
}
