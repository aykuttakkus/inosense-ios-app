import Testing
@testable import InosenseCore

// Beklenen değer: services/pairing-api/src/crypto.js connectionVerifier() ile hesaplandı
// echo -n "inosense:ws:v1:ct1_AAA..." | openssl dgst -sha256 -binary | base64 | tr '+/' '-_' | tr -d '='
private let knownToken    = "ct1_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
private let knownExpected = "5F1F4bhh--9Lu_P9UFvWNgU1s4MoYNhwzi361zEfXO8"

@Test func verifierMatchesBackend() {
    #expect(computeConnectionVerifier(for: knownToken) == knownExpected)
}

@Test func verifierIsDeterministic() {
    #expect(computeConnectionVerifier(for: knownToken) == computeConnectionVerifier(for: knownToken))
}

@Test func differentTokensDifferentVerifiers() {
    let a = computeConnectionVerifier(for: "ct1_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")
    let b = computeConnectionVerifier(for: "ct1_BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB")
    #expect(a != b)
}

@Test func timingSafeEqualMatch() {
    #expect(timingSafeStringEqual("abc", "abc") == true)
}

@Test func timingSafeEqualDifferentContent() {
    #expect(timingSafeStringEqual("abc", "abd") == false)
}

@Test func timingSafeEqualDifferentLength() {
    #expect(timingSafeStringEqual("abc", "abcd") == false)
    #expect(timingSafeStringEqual("", "a") == false)
}
