import Foundation

/// The Model Context Protocol over stdio: one JSON-RPC 2.0 message per line. The caller reads lines,
/// writes back whatever `handle` returns, and provides `send` to reach the running app. There is
/// deliberately no tool that starts the microphone.
public struct McpServer: Sendable {
    private actor Session {
        private(set) var isInitialized = false
        func initialize() { isInitialized = true }
    }

    private struct Tool: Sendable {
        let method: String
        let summary: String
        var schema = McpServer.object([:])
        var readOnly = false
        var destructive = false
        var openWorld = false

        var name: String { "sona_" + method.replacingOccurrences(of: ".", with: "_") }
    }

    private static let protocolVersions = ["2025-11-25", "2025-06-18", "2025-03-26"]

    private static var tools: [Tool] {
        let ids = SpeechModelCatalog.all.map(\.id)
        let model = object(["id": choices(ids)], required: ["id"])
        return [
            Tool(method: "status", summary: "Read local Sona status. No transcripts or microphone control.", readOnly: true),
            Tool(method: "doctor", summary: "Check permissions, the model and the setup. Read only.", readOnly: true),
            Tool(method: "settings.get", summary: "Read the supported Sona settings.", readOnly: true),
            Tool(method: "settings.patch", summary: "Change whitelisted local settings. Unknown values are rejected.",
                 schema: AgentSettings.patchSchema),
            Tool(method: "models.list", summary: "List the local speech models, their sizes and what is installed.", readOnly: true),
            Tool(method: "models.install", summary: "Explicitly download one pinned model. Check status for progress; use sona_models_cancel to stop.",
                 schema: model, openWorld: true),
            Tool(method: "models.use", summary: "Select the speech model to use, or auto.",
                 schema: object(["id": choices(["auto"] + ids)], required: ["id"])),
            Tool(method: "models.remove", summary: "Delete a downloaded model from this Mac.", schema: model, destructive: true),
            Tool(method: "models.verify", summary: "Check a downloaded model against its pinned size and SHA256.", schema: model, readOnly: true),
            Tool(method: "models.cancel", summary: "Cancel the current model download. A later download of the same Whisper model continues where it stopped."),
            Tool(method: "transcribe", summary: "Transcribe an audio file on this Mac.",
                 schema: object(["path": .object(["type": .string("string")])], required: ["path"]))
        ]
    }

    private let version: String
    private let send: @Sendable (AgentRequest) async -> AgentReply
    private let session = Session()

    public init(version: String, send: @escaping @Sendable (AgentRequest) async -> AgentReply) {
        self.version = version
        self.send = send
    }

    /// The line to write back, or nil for a notification.
    public func handle(line: String) async -> String? {
        guard line.utf16.count <= AgentFrame.maximumBytes else {
            return failure(.null, -32600, "Message exceeds size limit.")
        }
        guard let message = try? WireJSON.value(line) else { return failure(.null, -32700, "Invalid JSON.") }
        guard let root = message.objectValue, root["jsonrpc"] == .string("2.0") else {
            return failure(.null, -32600, "Invalid request.")
        }
        let id = root["id"]
        switch id {
        case .none, .some(.null), .some(.string), .some(.number): break
        default: return failure(.null, -32600, "Invalid request ID.")
        }
        guard let method = root["method"]?.stringValue else { return failure(id ?? .null, -32600, "Invalid request.") }
        // A message without an ID is a notification and gets no answer.
        guard let id else { return nil }

        let parameters: [String: JSONValue]
        switch root["params"] {
        case .none, .some(.null): parameters = [:]
        case .some(.object(let members)): parameters = members
        default: return failure(id, -32602, "Invalid parameters.")
        }

        if method == "initialize" { return await initialize(id, parameters) }
        if method == "ping" { return result(id, .object([:])) }
        guard await session.isInitialized else { return failure(id, -32000, "Initialize first.") }
        switch method {
        case "tools/list": return result(id, .object(["tools": .array(Self.tools.map(Self.describe))]))
        case "tools/call": return await call(id, parameters)
        default: return failure(id, -32601, "Unknown method.")
        }
    }

    private func initialize(_ id: JSONValue, _ parameters: [String: JSONValue]) async -> String {
        let requested = parameters["protocolVersion"]?.stringValue
        let selected = requested.flatMap { Self.protocolVersions.contains($0) ? $0 : nil } ?? Self.protocolVersions[0]
        await session.initialize()
        return result(id, .object([
            "protocolVersion": .string(selected),
            "capabilities": .object(["tools": .object(["listChanged": .bool(false)])]),
            "serverInfo": .object(["name": .string("sona"), "version": .string(version)])
        ]))
    }

    private func call(_ id: JSONValue, _ parameters: [String: JSONValue]) async -> String {
        guard let name = parameters["name"]?.stringValue else { return failure(id, -32602, "Invalid parameters.") }
        guard let tool = Self.tools.first(where: { $0.name == name }) else { return failure(id, -32602, "Unknown tool.") }
        let arguments: JSONValue
        switch parameters["arguments"] {
        case .none, .some(.null): arguments = .object([:])
        case .some(.object(let members)): arguments = .object(members)
        default: return failure(id, -32602, "Invalid parameters.")
        }
        let reply = await send(AgentRequest(method: tool.method, parameters: arguments))
        var members: [String: JSONValue] = ["ok": .bool(reply.ok)]
        if let data = reply.data { members["data"] = data }
        if let error = reply.error { members["error"] = .string(error) }
        let structured = JSONValue.object(members)
        return result(id, .object([
            "content": .array([.object(["type": .string("text"), "text": .string(line(structured))])]),
            "structuredContent": structured,
            "isError": .bool(!reply.ok)
        ]))
    }

    private static func describe(_ tool: Tool) -> JSONValue {
        .object([
            "name": .string(tool.name),
            "description": .string(tool.summary),
            "inputSchema": tool.schema,
            "annotations": .object([
                "readOnlyHint": .bool(tool.readOnly),
                "destructiveHint": .bool(tool.destructive),
                "openWorldHint": .bool(tool.openWorld)
            ])
        ])
    }

    private static func object(_ properties: [String: JSONValue], required: [String] = []) -> JSONValue {
        var schema: [String: JSONValue] = [
            "type": .string("object"),
            "properties": .object(properties),
            "additionalProperties": .bool(false)
        ]
        if !required.isEmpty { schema["required"] = .array(required.map(JSONValue.string)) }
        return .object(schema)
    }

    private static func choices(_ values: [String]) -> JSONValue {
        .object(["type": .string("string"), "enum": .array(values.map(JSONValue.string))])
    }

    private func result(_ id: JSONValue, _ value: JSONValue) -> String {
        line(.object(["jsonrpc": .string("2.0"), "id": id, "result": value]))
    }

    private func failure(_ id: JSONValue, _ code: Int, _ message: String) -> String {
        line(.object([
            "jsonrpc": .string("2.0"), "id": id,
            "error": .object(["code": .number(Double(code)), "message": .string(message)])
        ]))
    }

    private func line(_ value: JSONValue) -> String {
        // A reply can only fail to encode if the app sent a number JSON cannot hold.
        guard let data = try? WireJSON.data(value) else {
            return #"{"error":{"code":-32603,"message":"Internal error."},"id":null,"jsonrpc":"2.0"}"#
        }
        return String(decoding: data, as: UTF8.self)
    }
}
