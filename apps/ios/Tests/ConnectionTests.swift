import Testing
import Foundation
@testable import InosenseCore

// MARK: - NetworkAddress — saf seçim testleri

@Test func selectWiFiAddressPrefersEn0() {
    let candidates = [
        NetworkInterface(name: "lo0", address: "127.0.0.1"),
        NetworkInterface(name: "en1", address: "192.168.1.5"),
        NetworkInterface(name: "en0", address: "192.168.1.10"),
    ]
    #expect(NetworkAddress.selectWiFiAddress(from: candidates) == "192.168.1.10")
}

@Test func selectWiFiAddressFallsBackToOtherEn() {
    let candidates = [NetworkInterface(name: "en1", address: "10.0.0.5")]
    #expect(NetworkAddress.selectWiFiAddress(from: candidates) == "10.0.0.5")
}

@Test func selectWiFiAddressExcludesLoopback() {
    let candidates = [NetworkInterface(name: "lo0", address: "127.0.0.1")]
    #expect(NetworkAddress.selectWiFiAddress(from: candidates) == nil)
}

@Test func selectWiFiAddressExcludesVPNInterfaces() {
    let candidates = [
        NetworkInterface(name: "utun0", address: "10.8.0.1"),
        NetworkInterface(name: "utun2", address: "192.168.100.1"),
    ]
    #expect(NetworkAddress.selectWiFiAddress(from: candidates) == nil)
}

@Test func selectWiFiAddressExcludesPublicIP() {
    let candidates = [NetworkInterface(name: "en0", address: "8.8.8.8")]
    #expect(NetworkAddress.selectWiFiAddress(from: candidates) == nil)
}

@Test func selectWiFiAddressAccepts172RFC1918Range() {
    let candidates = [NetworkInterface(name: "en0", address: "172.20.10.1")]
    #expect(NetworkAddress.selectWiFiAddress(from: candidates) == "172.20.10.1")
}

@Test func selectWiFiAddressRejects172OutOfRange() {
    let candidates = [NetworkInterface(name: "en0", address: "172.32.0.1")]
    #expect(NetworkAddress.selectWiFiAddress(from: candidates) == nil)
}

@Test func selectWiFiAddressEmptyReturnsNil() {
    #expect(NetworkAddress.selectWiFiAddress(from: []) == nil)
}

@Test func selectWiFiAddressEn0WinsOverEn1() {
    let candidates = [
        NetworkInterface(name: "en1", address: "192.168.1.2"),
        NetworkInterface(name: "en0", address: "192.168.1.1"),
    ]
    #expect(NetworkAddress.selectWiFiAddress(from: candidates) == "192.168.1.1")
}

@Test func selectWiFiAddressRejectsInvalidIPv4Octets() {
    // Sözdizimsel olarak RFC 1918 prefix'li ama geçersiz oktet (999 > 255)
    let candidates = [
        NetworkInterface(name: "en0", address: "192.168.999.1"),
        NetworkInterface(name: "en1", address: "10.256.0.1"),
    ]
    #expect(NetworkAddress.selectWiFiAddress(from: candidates) == nil)
}

@Test func networkAddressAllInterfacesIncludesLoopback() throws {
    let interfaces = try NetworkAddress.allInterfaces()
    #expect(interfaces.contains(where: { $0.name == "lo0" }))
}

// MARK: - MessageCollector helper

/// Gelen mesajları biriktirip sırayla verir; loopback testlerinde bekleme sağlar.
private actor MessageCollector {
    private var messages: [Data] = []
    private var waiter: CheckedContinuation<Data, Never>?

    func receive(_ data: Data) {
        if let w = waiter {
            waiter = nil
            w.resume(returning: data)
        } else {
            messages.append(data)
        }
    }

    func next() async -> Data {
        if let first = messages.first {
            messages.removeFirst()
            return first
        }
        return await withCheckedContinuation { waiter = $0 }
    }
}

// MARK: - WebSocketServer loopback testleri

@Test func webSocketServerStartsNonzeroPort() async throws {
    let server = try WebSocketServer()
    await server.configure(onMessage: { _ in })
    let port = try await server.start()
    #expect(port > 0)
    await server.stop()
}

@Test func webSocketServerReceivesMessageFromClient() async throws {
    let collector = MessageCollector()
    let server = try WebSocketServer()
    await server.configure(onMessage: { await collector.receive($0) })
    let port = try await server.start()

    let client = URLSession.shared.webSocketTask(with: URL(string: "ws://127.0.0.1:\(port)")!)
    client.resume()

    try await client.send(.string("hello server"))
    let received = await collector.next()
    #expect(String(data: received, encoding: .utf8) == "hello server")

    client.cancel(with: .normalClosure, reason: nil)
    await server.stop()
}

@Test func webSocketServerSendsMessageToClient() async throws {
    let collector = MessageCollector()
    let server = try WebSocketServer()
    await server.configure(onMessage: { await collector.receive($0) })
    let port = try await server.start()

    let client = URLSession.shared.webSocketTask(with: URL(string: "ws://127.0.0.1:\(port)")!)
    client.resume()

    // Bağlantı kurulduğunu doğrula: client → server
    try await client.send(.string("ready"))
    _ = await collector.next()

    // Server → client
    let payload = "hello client"
    try await server.send(payload.data(using: .utf8)!)

    let msg = try await client.receive()
    let text: String? = switch msg {
    case .string(let s): s
    case .data(let d):   String(data: d, encoding: .utf8)
    @unknown default:    nil
    }
    #expect(text == payload)

    client.cancel(with: .normalClosure, reason: nil)
    await server.stop()
}

@Test func webSocketServerStopClosesConnection() async throws {
    let collector = MessageCollector()
    let server = try WebSocketServer()
    await server.configure(onMessage: { await collector.receive($0) })
    let port = try await server.start()

    let client = URLSession.shared.webSocketTask(with: URL(string: "ws://127.0.0.1:\(port)")!)
    client.resume()
    defer { client.cancel(with: .normalClosure, reason: nil) }

    // Bağlantı kurulduğunu doğrula
    try await client.send(.string("init"))
    _ = await collector.next()

    await server.stop()

    // Durdurulmuş sunucuya send → notConnected
    do {
        try await server.send("after-stop".data(using: .utf8)!)
        Issue.record("notConnected hatası beklendi")
    } catch WebSocketServerError.notConnected { /* beklenen */ }

    // İstemci bağlantısı da kapanmalı
    var clientFailed = false
    do { _ = try await client.receive() } catch { clientFailed = true }
    #expect(clientFailed)
}

@Test func webSocketServerRejectsSecondClientWithoutAffectingFirst() async throws {
    let collector = MessageCollector()
    let server = try WebSocketServer()
    await server.configure(onMessage: { await collector.receive($0) })
    let port = try await server.start()
    defer { Task { await server.stop() } }

    let client1 = URLSession.shared.webSocketTask(with: URL(string: "ws://127.0.0.1:\(port)")!)
    client1.resume()
    defer { client1.cancel(with: .normalClosure, reason: nil) }

    // client1 bağlantısını onayla
    try await client1.send(.string("client1"))
    _ = await collector.next()

    // İkinci istemci reddedilmeli
    let client2 = URLSession.shared.webSocketTask(with: URL(string: "ws://127.0.0.1:\(port)")!)
    client2.resume()
    defer { client2.cancel(with: .normalClosure, reason: nil) }

    var client2Rejected = false
    do { _ = try await client2.receive() } catch { client2Rejected = true }
    #expect(client2Rejected)

    // client1 hâlâ çalışıyor olmalı
    try await client1.send(.string("still-connected"))
    let msg = await collector.next()
    #expect(String(data: msg, encoding: .utf8) == "still-connected")
}
