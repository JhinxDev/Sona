import Darwin
import Foundation
import SonaCore

/// Reads and writes one framed message on a Unix socket. Used by the app and by the `sona` command.
enum AgentSocket {
    static func withAddress<T>(_ path: String, _ body: (UnsafePointer<sockaddr>, socklen_t) -> T) -> T {
        var address = sockaddr_un()
        address.sun_family = sa_family_t(AF_UNIX)
        withUnsafeMutableBytes(of: &address.sun_path) { target in
            target.copyBytes(from: path.utf8.prefix(target.count - 1))
        }
        return withUnsafePointer(to: &address) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                body($0, socklen_t(MemoryLayout<sockaddr_un>.size))
            }
        }
    }

    static func connect(to path: String) -> Int32? {
        // Longer paths would be cut and could reach another socket.
        guard path.utf8.count < MemoryLayout.size(ofValue: sockaddr_un().sun_path) else { return nil }
        let descriptor = socket(AF_UNIX, SOCK_STREAM, 0)
        guard descriptor >= 0 else { return nil }
        guard withAddress(path, { Darwin.connect(descriptor, $0, $1) }) == 0 else {
            close(descriptor)
            return nil
        }
        return descriptor
    }

    static func isAnswering(at path: String) -> Bool {
        guard let descriptor = connect(to: path) else { return false }
        close(descriptor)
        return true
    }

    static func setTimeout(_ descriptor: Int32, seconds: Int) {
        var limit = timeval(tv_sec: seconds, tv_usec: 0)
        setsockopt(descriptor, SOL_SOCKET, SO_RCVTIMEO, &limit, socklen_t(MemoryLayout<timeval>.size))
        setsockopt(descriptor, SOL_SOCKET, SO_SNDTIMEO, &limit, socklen_t(MemoryLayout<timeval>.size))
    }

    static func read<T: Decodable>(_ type: T.Type, from descriptor: Int32) throws -> T {
        let length = try AgentFrame.decodeLength(try bytes(4, from: descriptor))
        return try JSONDecoder().decode(type, from: try bytes(length, from: descriptor))
    }

    static func write<T: Encodable>(_ value: T, to descriptor: Int32) throws {
        let data = try AgentFrame.encode(value)
        try data.withUnsafeBytes { buffer in
            var sent = 0
            while sent < buffer.count {
                let count = Darwin.write(descriptor, buffer.baseAddress! + sent, buffer.count - sent)
                if count < 0, errno == EINTR { continue }
                guard count > 0 else { throw lastError() }
                sent += count
            }
        }
    }

    static func lastError() -> POSIXError { POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }

    private static func bytes(_ count: Int, from descriptor: Int32) throws -> Data {
        var data = Data(count: count)
        try data.withUnsafeMutableBytes { buffer in
            var received = 0
            while received < count {
                let part = Darwin.read(descriptor, buffer.baseAddress! + received, count - received)
                if part < 0, errno == EINTR { continue }
                guard part > 0 else { throw lastError() }
                received += part
            }
        }
        return data
    }
}
