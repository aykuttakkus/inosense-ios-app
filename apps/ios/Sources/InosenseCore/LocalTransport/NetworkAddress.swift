import Foundation
import Darwin

public struct NetworkInterface: Equatable, Sendable {
    public let name: String
    public let address: String

    public init(name: String, address: String) {
        self.name = name
        self.address = address
    }
}

public enum NetworkAddressError: Error {
    case getifaddrsFailed
}

public enum NetworkAddress {

    /// Adaylar arasından Wi-Fi adresini seçer. Saf fonksiyon, test edilebilir.
    /// en0 önceliklidir; yoksa diğer en* interface'ler denenir.
    public static func selectWiFiAddress(from candidates: [NetworkInterface]) -> String? {
        let eligible = candidates.filter { isRFC1918($0.address) && !isSystemInterface($0.name) }
        return eligible.first(where: { $0.name == "en0" })?.address
            ?? eligible.first(where: { $0.name.hasPrefix("en") })?.address
    }

    /// Cihazdaki tüm IPv4 interface'lerini döner. Platform kodu; testlerde kullanılmaz.
    public static func allInterfaces() throws -> [NetworkInterface] {
        var ifaddrs: UnsafeMutablePointer<ifaddrs>?
        guard getifaddrs(&ifaddrs) == 0, let head = ifaddrs else {
            throw NetworkAddressError.getifaddrsFailed
        }
        defer { freeifaddrs(ifaddrs) }

        var result: [NetworkInterface] = []
        var cursor: UnsafeMutablePointer<ifaddrs>? = head
        while let ifa = cursor {
            defer { cursor = ifa.pointee.ifa_next }
            guard let addr = ifa.pointee.ifa_addr,
                  addr.pointee.sa_family == UInt8(AF_INET) else { continue }

            let name = String(cString: ifa.pointee.ifa_name)
            var buf = [CChar](repeating: 0, count: Int(INET_ADDRSTRLEN))
            addr.withMemoryRebound(to: sockaddr_in.self, capacity: 1) { sinPtr in
                var sinAddr = sinPtr.pointee.sin_addr
                _ = inet_ntop(AF_INET, &sinAddr, &buf, socklen_t(INET_ADDRSTRLEN))
            }
            let address = buf.withUnsafeBufferPointer { String(cString: $0.baseAddress!) }
            result.append(NetworkInterface(name: name, address: address))
        }
        return result
    }

    // MARK: - Private

    /// Dört octet'in de sayısal ve 0…255 aralığında olduğunu doğrular.
    /// `192.168.999.1` gibi sözdizimsel ama geçersiz adresleri reddeder.
    private static func isValidIPv4(_ address: String) -> Bool {
        let parts = address.split(separator: ".", omittingEmptySubsequences: false)
        guard parts.count == 4 else { return false }
        return parts.allSatisfy { part in
            guard let n = Int(part) else { return false }
            return (0...255).contains(n)
        }
    }

    private static func isRFC1918(_ address: String) -> Bool {
        guard isValidIPv4(address) else { return false }
        if address.hasPrefix("10.") { return true }
        if address.hasPrefix("192.168.") { return true }
        if address.hasPrefix("172.") {
            let parts = address.split(separator: ".")
            if parts.count >= 2, let b = Int(parts[1]), (16...31).contains(b) { return true }
        }
        return false
    }

    private static func isSystemInterface(_ name: String) -> Bool {
        name == "lo0" ||
        name.hasPrefix("utun") ||
        name.hasPrefix("awdl") ||
        name.hasPrefix("llw") ||
        name.hasPrefix("bridge")
    }
}
