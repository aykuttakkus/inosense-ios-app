import Foundation

// MARK: - HTTP abstraction (testability)

public protocol HTTPDataFetching: Sendable {
    func data(for request: URLRequest) async throws -> (Data, URLResponse)
}

extension URLSession: HTTPDataFetching {}

// MARK: - Models

public struct JoinResponse: Decodable, Sendable {
    public let phoneAccessToken: String
    public let connectionTokenVerifier: String
    public let pairingExpiresAt: String
}

public enum PairingError: Error, Equatable, Sendable {
    case httpError(Int)    // beklenmeyen HTTP durum kodu
    case invalidResponse   // JSON ayrıştırma, alan doğrulama veya yapı hatası
    case sessionExpired    // pairingExpiresAt geçmişte
}

// MARK: - Client

public struct PairingClient: Sendable {
    private let baseURL: URL
    private let fetcher: any HTTPDataFetching

    public init(baseURL: URL, session: URLSession = .shared) {
        self.baseURL = baseURL
        self.fetcher = session
    }

    public init(baseURL: URL, fetcher: any HTTPDataFetching) {
        self.baseURL = baseURL
        self.fetcher = fetcher
    }

    // MARK: -

    public func join(sessionId: String, pairingToken: String) async throws -> JoinResponse {
        let url = baseURL.appendingPathComponent("v1/sessions/\(sessionId)/join")
        var request = URLRequest(url: url)
        request.httpMethod = "POST"
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.httpBody = try JSONEncoder().encode(JoinRequestBody(pairingToken: pairingToken))

        let (data, response) = try await fetcher.data(for: request)

        guard let http = response as? HTTPURLResponse else { throw PairingError.invalidResponse }
        guard http.statusCode == 200 else { throw PairingError.httpError(http.statusCode) }

        let joined: JoinResponse
        do {
            joined = try JSONDecoder().decode(JoinResponse.self, from: data)
        } catch {
            throw PairingError.invalidResponse
        }

        // Alan biçimleri API sözleşmesiyle uyumlu olmalı
        guard isValidPhoneToken(joined.phoneAccessToken),
              isValidVerifier(joined.connectionTokenVerifier)
        else { throw PairingError.invalidResponse }

        // Süresi geçmiş join yanıtıyla listener başlatılmamalı
        guard let expiresAt = parseISO8601(joined.pairingExpiresAt), expiresAt > Date() else {
            throw PairingError.sessionExpired
        }

        return joined
    }

    public func registerEndpoint(sessionId: String,
                                 phoneToken: String,
                                 host: String,
                                 port: UInt16) async throws {
        let url = baseURL.appendingPathComponent("v1/sessions/\(sessionId)/endpoint")
        var request = URLRequest(url: url)
        request.httpMethod = "PUT"
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.setValue("Bearer \(phoneToken)", forHTTPHeaderField: "Authorization")
        request.httpBody = try JSONEncoder().encode(EndpointRequestBody(host: host, port: Int(port)))

        let (_, response) = try await fetcher.data(for: request)

        guard let http = response as? HTTPURLResponse else { throw PairingError.invalidResponse }
        guard http.statusCode == 204 else { throw PairingError.httpError(http.statusCode) }
    }

    /// 404 de kabul edilir — oturum zaten silinmiş olabilir.
    public func endSession(sessionId: String, phoneToken: String) async throws {
        let url = baseURL.appendingPathComponent("v1/sessions/\(sessionId)")
        var request = URLRequest(url: url)
        request.httpMethod = "DELETE"
        request.setValue("Bearer \(phoneToken)", forHTTPHeaderField: "Authorization")

        let (_, response) = try await fetcher.data(for: request)

        guard let http = response as? HTTPURLResponse else { throw PairingError.invalidResponse }
        guard http.statusCode == 204 || http.statusCode == 404 else {
            throw PairingError.httpError(http.statusCode)
        }
    }

    // MARK: - Private

    private func parseISO8601(_ string: String) -> Date? {
        let withFractional = ISO8601DateFormatter()
        withFractional.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return withFractional.date(from: string) ?? ISO8601DateFormatter().date(from: string)
    }
}

// MARK: - Request bodies

private struct JoinRequestBody: Encodable {
    let pairingToken: String
    let platform = "ios"
    let protocolVersion = TrackingProtocol.protocolVersion
}

private struct EndpointRequestBody: Encodable {
    let host: String
    let port: Int
    let scheme = "ws"
    let protocolVersion = TrackingProtocol.protocolVersion
}

// MARK: - Response field validators

// pa1_ öneki + tam 43 base64url karakteri
private func isValidPhoneToken(_ token: String) -> Bool {
    guard token.hasPrefix("pa1_") else { return false }
    return isBase64URLBody(String(token.dropFirst(4)), length: 43)
}

// Tam 43 base64url karakteri
private func isValidVerifier(_ v: String) -> Bool {
    isBase64URLBody(v, length: 43)
}

private func isBase64URLBody(_ s: String, length: Int) -> Bool {
    guard s.count == length else { return false }
    return s.allSatisfy {
        ($0 >= "A" && $0 <= "Z") || ($0 >= "a" && $0 <= "z") ||
        ($0 >= "0" && $0 <= "9") || $0 == "_" || $0 == "-"
    }
}

// MARK: - API URL validation

/// Yalnız `http` veya `https` scheme'li ve geçerli host içeren URL'leri kabul eder.
/// `AppConfig` bu fonksiyonu, InosenseCore paketi bağlandıktan sonra kullanabilir.
public func validateAPIBaseURL(_ raw: String) -> URL? {
    guard !raw.isEmpty,
          let url = URL(string: raw),
          let scheme = url.scheme,
          scheme == "http" || scheme == "https",
          let host = url.host,
          !host.isEmpty
    else { return nil }
    return url
}
