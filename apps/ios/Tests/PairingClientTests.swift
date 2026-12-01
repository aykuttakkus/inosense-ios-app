import Testing
import Foundation
@testable import InosenseCore

// MARK: - Test doubles

/// Gelen isteği yakalar; sabit yanıt döner.
private final class RequestCapture: @unchecked Sendable {
    var request: URLRequest?
}

private struct CapturingFetcher: HTTPDataFetching {
    let data: Data
    let statusCode: Int
    let capture: RequestCapture

    func data(for request: URLRequest) async throws -> (Data, URLResponse) {
        capture.request = request
        let response = HTTPURLResponse(
            url: request.url!,
            statusCode: statusCode,
            httpVersion: nil,
            headerFields: nil
        )!
        return (data, response)
    }
}

private struct MockFetcher: HTTPDataFetching {
    let data: Data
    let statusCode: Int

    func data(for request: URLRequest) async throws -> (Data, URLResponse) {
        let response = HTTPURLResponse(
            url: request.url!,
            statusCode: statusCode,
            httpVersion: nil,
            headerFields: nil
        )!
        return (data, response)
    }
}

private struct ThrowingFetcher: HTTPDataFetching {
    func data(for request: URLRequest) async throws -> (Data, URLResponse) {
        throw URLError(.notConnectedToInternet)
    }
}

// MARK: - Fixtures

private let baseURL     = URL(string: "http://localhost:8787")!
private let sessionId   = "550e8400-e29b-41d4-a716-446655440000"
private let pairingToken = "pt1_ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopq"
// pa1_ + tam 43 base64url karakteri
private let phoneToken  = "pa1_ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopq"
// Tam 43 base64url karakteri
private let validVerifier = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopq"

private func futureISO8601() -> String {
    let f = ISO8601DateFormatter()
    f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
    return f.string(from: Date().addingTimeInterval(300))
}

private func pastISO8601() -> String {
    let f = ISO8601DateFormatter()
    f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
    return f.string(from: Date().addingTimeInterval(-60))
}

private func joinResponseJSON(phoneToken: String = phoneToken,
                              verifier: String = validVerifier,
                              expiresAt: String) -> Data {
    """
    {
      "phoneAccessToken": "\(phoneToken)",
      "connectionTokenVerifier": "\(verifier)",
      "pairingExpiresAt": "\(expiresAt)"
    }
    """.data(using: .utf8)!
}

// MARK: - Request shape tests

@Test func pairingClientJoinRequestShape() async throws {
    let capture = RequestCapture()
    let fetcher = CapturingFetcher(
        data: joinResponseJSON(expiresAt: futureISO8601()),
        statusCode: 200,
        capture: capture
    )
    _ = try await PairingClient(baseURL: baseURL, fetcher: fetcher)
        .join(sessionId: sessionId, pairingToken: pairingToken)

    let req = try #require(capture.request)
    #expect(req.url?.absoluteString == "http://localhost:8787/v1/sessions/\(sessionId)/join")
    #expect(req.httpMethod == "POST")
    #expect(req.value(forHTTPHeaderField: "Content-Type") == "application/json")

    let body = try #require(req.httpBody)
    let json = try JSONSerialization.jsonObject(with: body) as! [String: Any]
    #expect(json["pairingToken"] as? String == pairingToken)
    #expect(json["platform"] as? String == "ios")
    #expect(json["protocolVersion"] as? Int == 2)
    #expect(json.count == 3)
}

@Test func pairingClientEndpointRequestShape() async throws {
    let capture = RequestCapture()
    let fetcher = CapturingFetcher(data: Data(), statusCode: 204, capture: capture)
    try await PairingClient(baseURL: baseURL, fetcher: fetcher)
        .registerEndpoint(sessionId: sessionId, phoneToken: phoneToken,
                          host: "192.168.1.5", port: 9000)

    let req = try #require(capture.request)
    #expect(req.url?.absoluteString == "http://localhost:8787/v1/sessions/\(sessionId)/endpoint")
    #expect(req.httpMethod == "PUT")
    #expect(req.value(forHTTPHeaderField: "Authorization") == "Bearer \(phoneToken)")

    let body = try #require(req.httpBody)
    let json = try JSONSerialization.jsonObject(with: body) as! [String: Any]
    #expect(json["host"] as? String == "192.168.1.5")
    #expect(json["port"] as? Int == 9000)
    #expect(json["scheme"] as? String == "ws")
    #expect(json["protocolVersion"] as? Int == 2)
    #expect(json.count == 4)
}

@Test func pairingClientDeleteRequestShape() async throws {
    let capture = RequestCapture()
    let fetcher = CapturingFetcher(data: Data(), statusCode: 204, capture: capture)
    try await PairingClient(baseURL: baseURL, fetcher: fetcher)
        .endSession(sessionId: sessionId, phoneToken: phoneToken)

    let req = try #require(capture.request)
    #expect(req.url?.absoluteString == "http://localhost:8787/v1/sessions/\(sessionId)")
    #expect(req.httpMethod == "DELETE")
    #expect(req.value(forHTTPHeaderField: "Authorization") == "Bearer \(phoneToken)")
}

// MARK: - HTTP status tests

@Test func pairingClientJoinSuccess() async throws {
    let fetcher = MockFetcher(data: joinResponseJSON(expiresAt: futureISO8601()), statusCode: 200)
    let response = try await PairingClient(baseURL: baseURL, fetcher: fetcher)
        .join(sessionId: sessionId, pairingToken: pairingToken)
    #expect(response.phoneAccessToken == phoneToken)
    #expect(response.connectionTokenVerifier == validVerifier)
}

@Test func pairingClientJoin404() async throws {
    let fetcher = MockFetcher(data: Data(), statusCode: 404)
    var caughtError: PairingError?
    do {
        _ = try await PairingClient(baseURL: baseURL, fetcher: fetcher)
            .join(sessionId: sessionId, pairingToken: pairingToken)
    } catch let e as PairingError { caughtError = e }
    #expect(caughtError == .httpError(404))
}

@Test func pairingClientJoinNetworkError() async throws {
    var threw = false
    do {
        _ = try await PairingClient(baseURL: baseURL, fetcher: ThrowingFetcher())
            .join(sessionId: sessionId, pairingToken: pairingToken)
    } catch { threw = true }
    #expect(threw)
}

// MARK: - Response field validation tests

@Test func pairingClientJoinMalformedJSON() async throws {
    let fetcher = MockFetcher(data: "not json".data(using: .utf8)!, statusCode: 200)
    var caughtError: PairingError?
    do {
        _ = try await PairingClient(baseURL: baseURL, fetcher: fetcher)
            .join(sessionId: sessionId, pairingToken: pairingToken)
    } catch let e as PairingError { caughtError = e }
    #expect(caughtError == .invalidResponse)
}

@Test func pairingClientJoinMissingField() async throws {
    // connectionTokenVerifier eksik
    let json = """
    {
      "phoneAccessToken": "\(phoneToken)",
      "pairingExpiresAt": "\(futureISO8601())"
    }
    """.data(using: .utf8)!
    let fetcher = MockFetcher(data: json, statusCode: 200)
    var caughtError: PairingError?
    do {
        _ = try await PairingClient(baseURL: baseURL, fetcher: fetcher)
            .join(sessionId: sessionId, pairingToken: pairingToken)
    } catch let e as PairingError { caughtError = e }
    #expect(caughtError == .invalidResponse)
}

@Test func pairingClientJoinInvalidPhoneToken() async throws {
    // pa1_ prefix'i yok → invalidResponse
    let fetcher = MockFetcher(
        data: joinResponseJSON(phoneToken: "badtoken_" + String(repeating: "A", count: 43),
                               expiresAt: futureISO8601()),
        statusCode: 200
    )
    var caughtError: PairingError?
    do {
        _ = try await PairingClient(baseURL: baseURL, fetcher: fetcher)
            .join(sessionId: sessionId, pairingToken: pairingToken)
    } catch let e as PairingError { caughtError = e }
    #expect(caughtError == .invalidResponse)
}

@Test func pairingClientJoinInvalidVerifier() async throws {
    // 43 karakterden kısa verifier → invalidResponse
    let fetcher = MockFetcher(
        data: joinResponseJSON(verifier: "tooshort", expiresAt: futureISO8601()),
        statusCode: 200
    )
    var caughtError: PairingError?
    do {
        _ = try await PairingClient(baseURL: baseURL, fetcher: fetcher)
            .join(sessionId: sessionId, pairingToken: pairingToken)
    } catch let e as PairingError { caughtError = e }
    #expect(caughtError == .invalidResponse)
}

@Test func pairingClientJoinExpiredSession() async throws {
    let fetcher = MockFetcher(data: joinResponseJSON(expiresAt: pastISO8601()), statusCode: 200)
    var caughtError: PairingError?
    do {
        _ = try await PairingClient(baseURL: baseURL, fetcher: fetcher)
            .join(sessionId: sessionId, pairingToken: pairingToken)
    } catch let e as PairingError { caughtError = e }
    #expect(caughtError == .sessionExpired)
}

// MARK: - Endpoint & delete success

@Test func pairingClientRegisterEndpointSuccess() async throws {
    let fetcher = MockFetcher(data: Data(), statusCode: 204)
    try await PairingClient(baseURL: baseURL, fetcher: fetcher)
        .registerEndpoint(sessionId: sessionId, phoneToken: phoneToken,
                          host: "192.168.1.5", port: 9000)
}

@Test func pairingClientEndSessionAccepts404() async throws {
    // 404 = oturum zaten silinmiş, hata sayılmaz
    let fetcher = MockFetcher(data: Data(), statusCode: 404)
    try await PairingClient(baseURL: baseURL, fetcher: fetcher)
        .endSession(sessionId: sessionId, phoneToken: phoneToken)
}

// MARK: - API URL validation

@Test func validateAPIBaseURLAcceptsHTTP() {
    let url = validateAPIBaseURL("http://localhost:8787")
    #expect(url?.scheme == "http")
    #expect(url?.host == "localhost")
}

@Test func validateAPIBaseURLAcceptsHTTPS() {
    let url = validateAPIBaseURL("https://api.example.com/v1")
    #expect(url?.scheme == "https")
    #expect(url?.host == "api.example.com")
}

@Test func validateAPIBaseURLRejectsFTP() {
    #expect(validateAPIBaseURL("ftp://files.example.com") == nil)
}

@Test func validateAPIBaseURLRejectsNoHost() {
    #expect(validateAPIBaseURL("http://") == nil)
}

@Test func validateAPIBaseURLRejectsMalformed() {
    #expect(validateAPIBaseURL("hello") == nil)
    #expect(validateAPIBaseURL("") == nil)
}
