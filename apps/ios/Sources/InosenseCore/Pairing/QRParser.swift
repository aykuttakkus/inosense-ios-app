import Foundation

public enum QRParser {
    public struct PairingInfo: Equatable, Sendable {
        public let sessionId: String
        public let pairingToken: String
    }

    public enum ParseError: Error, Equatable {
        case invalidURL
        case invalidSessionId       // UUID v4 formatında değil
        case missingFragment
        case missingPairingToken    // fragment'ta pt= yok
        case invalidTokenPrefix     // pt1_ prefix'i yok
        case invalidTokenFormat     // pt1_ var ama uzunluk/karakter hatalı
    }

    /// QR içeriğinden eşleşme bilgilerini ayıklar.
    /// Beklenen format: `{origin}/join/{sessionId}#pt={pairingToken}`
    public static func parse(_ urlString: String) throws -> PairingInfo {
        guard let url = URL(string: urlString) else {
            throw ParseError.invalidURL
        }

        let sessionId = url.lastPathComponent
        guard isUUIDv4(sessionId) else {
            throw ParseError.invalidSessionId
        }

        guard let fragment = url.fragment else {
            throw ParseError.missingFragment
        }

        guard fragment.hasPrefix("pt=") else {
            throw ParseError.missingPairingToken
        }

        let pairingToken = String(fragment.dropFirst("pt=".count))

        guard pairingToken.hasPrefix("pt1_") else {
            throw ParseError.invalidTokenPrefix
        }

        guard isValidToken(pairingToken) else {
            throw ParseError.invalidTokenFormat
        }

        return PairingInfo(sessionId: sessionId, pairingToken: pairingToken)
    }

    // MARK: - Private

    /// `pt1_` + tam 43 base64url karakteri (`[A-Za-z0-9_-]`, yalnız ASCII)
    private static func isValidToken(_ token: String) -> Bool {
        let body = token.dropFirst("pt1_".count)
        guard body.count == 43 else { return false }
        return body.allSatisfy {
            ($0 >= "A" && $0 <= "Z") ||
            ($0 >= "a" && $0 <= "z") ||
            ($0 >= "0" && $0 <= "9") ||
            $0 == "_" || $0 == "-"
        }
    }

    /// UUID v4: `xxxxxxxx-xxxx-4xxx-[89ab]xxx-xxxxxxxxxxxx` (büyük/küçük harf serbest)
    private static func isUUIDv4(_ id: String) -> Bool {
        let s = id.lowercased()
        let parts = s.split(separator: "-", omittingEmptySubsequences: false)
        guard parts.count == 5,
              parts[0].count == 8,
              parts[1].count == 4,
              parts[2].count == 4,
              parts[3].count == 4,
              parts[4].count == 12,
              parts.allSatisfy({ $0.allSatisfy(\.isHexDigit) }),
              parts[2].hasPrefix("4"),
              let variant = parts[3].first, "89ab".contains(variant)
        else { return false }
        return true
    }
}
