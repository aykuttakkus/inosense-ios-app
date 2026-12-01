import CryptoKit
import Foundation

// SHA-256("inosense:ws:v1:" + token) → URL-safe base64, padding yok
// Backend crypto.js connectionVerifier() ile birebir aynı hesaplama
public func computeConnectionVerifier(for token: String) -> String {
    let hash = SHA256.hash(data: Data("inosense:ws:v1:\(token)".utf8))
    return Data(hash)
        .base64EncodedString()
        .replacingOccurrences(of: "+", with: "-")
        .replacingOccurrences(of: "/", with: "_")
        .replacingOccurrences(of: "=", with: "")
}

// Zamanlama saldırısına karşı sabit süreli string karşılaştırması
public func timingSafeStringEqual(_ a: String, _ b: String) -> Bool {
    let ab = Array(a.utf8), bb = Array(b.utf8)
    guard ab.count == bb.count else { return false }
    var diff: UInt8 = 0
    for i in ab.indices { diff |= ab[i] ^ bb[i] }
    return diff == 0
}
