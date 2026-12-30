import Foundation

public struct AgentRequest: Codable, Sendable, Equatable {
    public var method: String
    public var parameters: JSONValue

    public init(method: String, parameters: JSONValue = .object([:])) {
        self.method = method
        self.parameters = parameters
    }

    public init(from decoder: any Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        method = try values.decode(String.self, forKey: .method)
        parameters = try values.decodeIfPresent(JSONValue.self, forKey: .parameters) ?? .object([:])
    }
}

public struct AgentReply: Codable, Sendable, Equatable {
    public var ok: Bool
    public var data: JSONValue?
    public var error: String?

    public init(ok: Bool, data: JSONValue? = nil, error: String? = nil) {
        self.ok = ok
        self.data = data
        self.error = error
    }
}

/// A message on the local control socket: its length as four little-endian bytes, then JSON.
public enum AgentFrame {
    public static let maximumBytes = 65_536
    public static let headerBytes = 4

    public enum Problem: LocalizedError, Equatable, Sendable {
        case tooLarge, invalidSize

        public var errorDescription: String? {
            switch self {
            case .tooLarge: "Agent message exceeded its size limit."
            case .invalidSize: "Invalid agent message size."
            }
        }
    }

    /// The header and the message together.
    public static func encode<Message: Encodable>(_ message: Message) throws -> Data {
        let body = try WireJSON.data(message)
        guard body.count <= maximumBytes else { throw Problem.tooLarge }
        var frame = Data((0..<headerBytes).map { UInt8(truncatingIfNeeded: body.count >> ($0 * 8)) })
        frame.append(body)
        return frame
    }

    /// The number of bytes that follow a header, refused before anything is allocated for them.
    public static func decodeLength(_ header: Data) throws -> Int {
        guard header.count == headerBytes else { throw Problem.invalidSize }
        let length = header.reversed().reduce(UInt32(0)) { $0 << 8 | UInt32($1) }
        guard length >= 1, length <= maximumBytes else { throw Problem.invalidSize }
        return Int(length)
    }
}
