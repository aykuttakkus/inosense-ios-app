import Testing
@testable import InosenseCore

// Gerçek backend biçimine uygun: UUID v4 + pt1_ + 43 base64url karakteri
private let validSessionId = "550e8400-e29b-41d4-a716-446655440000"
private let validToken     = "pt1_ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopq"
private let validURL       = "http://192.168.1.5:5173/join/\(validSessionId)#pt=\(validToken)"

@Test func qrParserValidURL() throws {
    let info = try QRParser.parse(validURL)
    #expect(info.sessionId == validSessionId)
    #expect(info.pairingToken == validToken)
}

@Test func qrParserMissingFragment() throws {
    var caughtError: QRParser.ParseError?
    do {
        _ = try QRParser.parse("http://192.168.1.5:5173/join/\(validSessionId)")
    } catch let e as QRParser.ParseError { caughtError = e }
    #expect(caughtError == .missingFragment)
}

@Test func qrParserMissingPtParameter() throws {
    var caughtError: QRParser.ParseError?
    do {
        _ = try QRParser.parse("http://192.168.1.5:5173/join/\(validSessionId)#other=xyz")
    } catch let e as QRParser.ParseError { caughtError = e }
    #expect(caughtError == .missingPairingToken)
}

@Test func qrParserInvalidTokenPrefix() throws {
    var caughtError: QRParser.ParseError?
    do {
        _ = try QRParser.parse("http://192.168.1.5:5173/join/\(validSessionId)#pt=wa1_ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopq")
    } catch let e as QRParser.ParseError { caughtError = e }
    #expect(caughtError == .invalidTokenPrefix)
}

@Test func qrParserShortToken() throws {
    var caughtError: QRParser.ParseError?
    do {
        // pt1_ + 10 karakter (43 olmalı)
        _ = try QRParser.parse("http://192.168.1.5:5173/join/\(validSessionId)#pt=pt1_tooshort")
    } catch let e as QRParser.ParseError { caughtError = e }
    #expect(caughtError == .invalidTokenFormat)
}

@Test func qrParserInvalidTokenChars() throws {
    var caughtError: QRParser.ParseError?
    do {
        // pt1_ + 43 karakter ama içinde '+' var (base64 standardı, base64url değil)
        let badToken = "pt1_" + String(repeating: "A", count: 42) + "+"
        _ = try QRParser.parse("http://192.168.1.5:5173/join/\(validSessionId)#pt=\(badToken)")
    } catch let e as QRParser.ParseError { caughtError = e }
    #expect(caughtError == .invalidTokenFormat)
}

@Test func qrParserNotUUIDv4SessionId() throws {
    var caughtError: QRParser.ParseError?
    do {
        // UUID v1 (version nibble = 1, not 4)
        _ = try QRParser.parse("http://192.168.1.5:5173/join/550e8400-e29b-11d4-a716-446655440000#pt=\(validToken)")
    } catch let e as QRParser.ParseError { caughtError = e }
    #expect(caughtError == .invalidSessionId)
}

@Test func qrParserUnicodeTokenChars() throws {
    var caughtError: QRParser.ParseError?
    do {
        // pt1_ + 42 ASCII karakter + Türkçe 'ş' (ASCII dışı, tek Unicode code point)
        let badToken = "pt1_" + String(repeating: "A", count: 42) + "ş"
        _ = try QRParser.parse("http://192.168.1.5:5173/join/\(validSessionId)#pt=\(badToken)")
    } catch let e as QRParser.ParseError { caughtError = e }
    #expect(caughtError == .invalidTokenFormat)
}

@Test func qrParserInvalidSessionId() throws {
    var caughtError: QRParser.ParseError?
    do {
        _ = try QRParser.parse("http://192.168.1.5:5173/join/not-a-uuid#pt=\(validToken)")
    } catch let e as QRParser.ParseError { caughtError = e }
    #expect(caughtError == .invalidSessionId)
}
