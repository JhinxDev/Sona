import Foundation
import Testing
@testable import SonaCore

private func parse(_ text: String) throws -> JSONValue {
    try JSONDecoder().decode(JSONValue.self, from: Data(text.utf8))
}

@Suite struct AgentFrameTests {
    @Test func framesALengthAndJSON() throws {
        let request = AgentRequest(method: "models.use", parameters: .object(["id": .string("whisper-base")]))
        let frame = try AgentFrame.encode(request)
        let length = try AgentFrame.decodeLength(frame.prefix(4))
        #expect(length == frame.count - 4)
        #expect(Array(frame.prefix(4)) == [UInt8(length), 0, 0, 0])
        // A slice keeps the indices of the whole, as socket buffers do.
        let body = frame.dropFirst(4)
        #expect(try JSONDecoder().decode(AgentRequest.self, from: Data(body)) == request)
        #expect(String(decoding: body, as: UTF8.self) == #"{"method":"models.use","parameters":{"id":"whisper-base"}}"#)
    }

    @Test(arguments: [
        ([1, 0, 0, 0] as [UInt8], 1), ([0x00, 0x01, 0, 0], 256), ([0, 0, 1, 0], 65_536)
    ])
    func readsLittleEndianLengths(header: [UInt8], length: Int) throws {
        #expect(try AgentFrame.decodeLength(Data(header)) == length)
    }

    @Test(arguments: [
        [0, 0, 0, 0] as [UInt8], [1, 0, 1, 0], [0xFF, 0xFF, 0xFF, 0xFF], [0, 0, 0, 0x80], [1, 0, 0], [1, 0, 0, 0, 0], []
    ])
    func refusesBadHeaders(header: [UInt8]) {
        #expect(throws: AgentFrame.Problem.invalidSize) { try AgentFrame.decodeLength(Data(header)) }
    }

    @Test func refusesOversizedMessages() throws {
        let envelope = try AgentFrame.encode(AgentReply(ok: true, error: "")).count - 4
        let largest = AgentReply(ok: true, error: String(repeating: "x", count: AgentFrame.maximumBytes - envelope))
        #expect(try AgentFrame.encode(largest).count == AgentFrame.maximumBytes + 4)
        var tooLarge = largest
        tooLarge.error?.append("x")
        #expect(throws: AgentFrame.Problem.tooLarge) { try AgentFrame.encode(tooLarge) }
    }

    @Test func requestsAndRepliesDecodeWithoutOptionalParts() throws {
        let request = try JSONDecoder().decode(AgentRequest.self, from: Data(#"{"method":"status"}"#.utf8))
        #expect(request == AgentRequest(method: "status"))
        let reply = try JSONDecoder().decode(AgentReply.self, from: Data(#"{"ok":false,"data":null,"error":"busy"}"#.utf8))
        #expect(reply == AgentReply(ok: false, error: "busy"))
    }
}

@Suite struct JSONValueTests {
    @Test func roundTripsEveryKind() throws {
        let text = #"{"a":[null,true,false,1,1.5,-3,"é 🎉"],"b":{},"c":[]}"#
        let value = try parse(text)
        #expect(String(decoding: try WireJSON.data(value), as: UTF8.self) == text)
        #expect(value["a"]?[0]?.isNull == true)
        #expect(value["a"]?[1]?.boolValue == true)
        #expect(value["a"]?[3]?.intValue == 1)
        #expect(value["a"]?[4]?.doubleValue == 1.5)
        #expect(value["a"]?[4]?.intValue == nil)
        #expect(value["a"]?[6]?.stringValue == "é 🎉")
        #expect(value["a"]?.arrayValue?.count == 7)
        #expect(value["b"]?.objectValue?.isEmpty == true)
        #expect(value["a"]?[99] == nil)
        #expect(value["missing"] == nil)
        #expect(JSONValue.number(1).boolValue == nil)
    }

    @Test func refusesDeepNesting() {
        let deep = String(repeating: "[", count: 200) + String(repeating: "]", count: 200)
        #expect(throws: (any Error).self) { try parse(deep) }
        #expect(throws: Never.self) { try parse(String(repeating: "[", count: 40) + String(repeating: "]", count: 40)) }
    }
}

@Suite struct AgentSettingsTests {
    @Test func viewHidesPrivateContent() throws {
        var preferences = Preferences()
        preferences.vocabulary = [Replacement(spoken: "secretword", written: "Secretword")]
        preferences.snippets = [Snippet(trigger: "secrettrigger", expansion: "secret text")]
        let view = AgentSettings.view(preferences)
        let text = String(decoding: try WireJSON.data(view), as: UTF8.self)
        #expect(!text.lowercased().contains("secret"))
        #expect(Set(view.objectValue?.keys.map { $0 } ?? []) == [
            "language", "model", "modelIdleMinutes", "shortcut", "shortcutMode", "style", "appearance",
            "autoPaste", "restoreClipboard", "soundEffects", "microphoneID"
        ])
        // Everything shown can be sent back unchanged, and is described in the schema.
        #expect(try AgentSettings.apply(view, to: preferences) == preferences)
        #expect(AgentSettings.patchSchema["properties"]?.objectValue?.keys.sorted() == view.objectValue?.keys.sorted())
    }

    @Test func appliesAPatchToACopy() throws {
        let original = Preferences()
        let patch = try parse("""
        {"language":"fr","model":"whisper-small","modelIdleMinutes":0,"shortcut":"controlShiftSpace","shortcutMode":"toggle",
         "style":"notes","appearance":"dark","autoPaste":false,"restoreClipboard":false,"soundEffects":false,"microphoneID":"usb-1"}
        """)
        var expected = Preferences()
        expected.language = "fr"
        expected.model = "whisper-small"
        expected.modelIdleMinutes = 0
        expected.shortcut = .controlShiftSpace
        expected.shortcutMode = .toggle
        expected.style = .notes
        expected.appearance = .dark
        expected.autoPaste = false
        expected.restoreClipboard = false
        expected.soundEffects = false
        expected.microphoneID = "usb-1"
        let patched = try AgentSettings.apply(patch, to: original)
        #expect(patched == expected)
        #expect(original == Preferences())
        #expect(try AgentSettings.apply(parse(#"{"microphoneID":null}"#), to: patched).microphoneID == nil)
        #expect(try AgentSettings.apply(parse("{}"), to: original) == original)
    }

    @Test(arguments: [
        #"{"language":"secret-input"}"#, #"{"model":"../../other"}"#, #"{"modelIdleMinutes":241}"#,
        #"{"modelIdleMinutes":-1}"#, #"{"modelIdleMinutes":1.5}"#, #"{"modelIdleMinutes":"10"}"#,
        #"{"shortcut":"controlOptionSpace"}"#, #"{"shortcutMode":"Hold"}"#, #"{"style":1}"#, #"{"appearance":null}"#,
        #"{"autoPaste":"false"}"#, #"{"soundEffects":1}"#, #"{"restoreClipboard":null}"#,
        #"{"microphoneID":""}"#, #"{"microphoneID":7}"#, #"{"microphoneID":"a\u0000b"}"#
    ])
    func rejectsWrongValues(patch: String) throws {
        let value = try parse(patch)
        let name = try #require(value.objectValue?.keys.first)
        do {
            _ = try AgentSettings.apply(value, to: Preferences())
            Issue.record("\(patch) was accepted")
        } catch AgentSettings.Problem.wrongValue(let setting, let expected) {
            #expect(setting == name && !expected.isEmpty)
        }
    }

    @Test(arguments: ["startup", "keepHistory", "checkForUpdates", "onboardingDone", "vocabulary", "snippets", "Language", "path"])
    func rejectsUnknownSettings(name: String) throws {
        let patch = JSONValue.object([name: .bool(true), "autoPaste": .bool(false)])
        #expect(throws: AgentSettings.Problem.unknownSetting(name)) { try AgentSettings.apply(patch, to: Preferences()) }
        #expect(AgentSettings.Problem.unknownSetting(name).errorDescription == "Unknown setting \"\(name)\".")
    }

    @Test(arguments: ["[]", "null", "\"x\"", "1"])
    func rejectsAnythingButAnObject(patch: String) throws {
        let value = try parse(patch)
        #expect(throws: AgentSettings.Problem.notAnObject) { try AgentSettings.apply(value, to: Preferences()) }
    }
}

@Suite struct AgentCommandTests {
    @Test(arguments: [
        (["status"], "status", "{}"),
        (["doctor", "--json"], "doctor", "{}"),
        (["settings", "get"], "settings.get", "{}"),
        (["settings", "patch", #"{"autoPaste":false}"#], "settings.patch", #"{"autoPaste":false}"#),
        (["models", "list"], "models.list", "{}"),
        (["models", "install", "whisper-base"], "models.install", #"{"id":"whisper-base"}"#),
        (["models", "use", "auto"], "models.use", #"{"id":"auto"}"#),
        (["models", "remove", "whisper-base"], "models.remove", #"{"id":"whisper-base"}"#),
        (["models", "verify", "whisper-base"], "models.verify", #"{"id":"whisper-base"}"#),
        (["models", "cancel"], "models.cancel", "{}"),
        (["request", "status"], "status", "{}"),
        (["request", "models.use", #"{"id":"auto"}"#], "models.use", #"{"id":"auto"}"#)
    ])
    func readsRequests(arguments: [String], method: String, parameters: String) throws {
        let expected = AgentRequest(method: method, parameters: try parse(parameters))
        #expect(try AgentCommand.parse(arguments) == .request(expected))
    }

    @Test func readsTheOtherForms() throws {
        #expect(try AgentCommand.parse(["--mcp"]) == .mcp)
        #expect(try AgentCommand.parse(["status", "--mcp"]) == .mcp)
        #expect(try AgentCommand.parse([]) == .help)
        #expect(try AgentCommand.parse(["--help"]) == .help)
        #expect(try AgentCommand.parse(["models", "--help"]) == .help)
        #expect(try AgentCommand.parse(["--json"]) == .help)
        #expect(try AgentCommand.parse(["--version"]) == .version)
    }

    @Test func transcribeSendsAFullPath() throws {
        guard case .request(let request) = try AgentCommand.parse(["transcribe", "clip.m4a"]) else {
            Issue.record("Not a request")
            return
        }
        let path = try #require(request.parameters["path"]?.stringValue)
        #expect(request.method == "transcribe")
        #expect(path.hasSuffix("/clip.m4a") && path.count > "/clip.m4a".count)
    }

    @Test(arguments: [
        ["record"], ["status", "extra"], ["settings"], ["settings", "set"], ["settings", "get", "x"], ["settings", "patch"],
        ["models"], ["models", "info", "x"], ["models", "install"], ["models", "list", "x"], ["models", "cancel", "x"],
        ["transcribe"], ["transcribe", "a", "b"], ["request"], ["request", "a", "{}", "b"]
    ])
    func refusesUnknownForms(arguments: [String]) {
        #expect(throws: AgentCommand.Problem.unknownCommand) { try AgentCommand.parse(arguments) }
    }

    @Test func refusesBadJSON() {
        #expect(throws: AgentCommand.Problem.invalidJSON) { try AgentCommand.parse(["settings", "patch", "{bad"]) }
        #expect(throws: AgentCommand.Problem.invalidJSON) { try AgentCommand.parse(["request", "status", ""]) }
        let large = "\"" + String(repeating: "x", count: AgentFrame.maximumBytes) + "\""
        #expect(throws: AgentCommand.Problem.tooLarge) { try AgentCommand.parse(["request", "status", large]) }
    }
}

private actor Sent {
    private(set) var requests: [AgentRequest] = []
    func add(_ request: AgentRequest) { requests.append(request) }
}

@Suite struct McpServerTests {
    private let sent = Sent()

    private func server(reply: AgentReply = AgentReply(ok: true, data: .object(["state": .string("idle")]))) -> McpServer {
        let sent = sent
        return McpServer(version: "1.2.3") { request in
            await sent.add(request)
            return reply
        }
    }

    private func answer(_ server: McpServer, _ line: String) async throws -> JSONValue {
        let response = try #require(await server.handle(line: line))
        #expect(!response.contains("\n"))
        return try parse(response)
    }

    private func initialized(reply: AgentReply = AgentReply(ok: true)) async throws -> McpServer {
        let server = server(reply: reply)
        _ = try await answer(server, #"{"jsonrpc":"2.0","id":0,"method":"initialize","params":{}}"#)
        #expect(await server.handle(line: #"{"jsonrpc":"2.0","method":"notifications/initialized"}"#) == nil)
        return server
    }

    @Test(arguments: [("2025-06-18", "2025-06-18"), ("1999-01-01", "2025-11-25")])
    func initializes(requested: String, selected: String) async throws {
        let response = try await answer(server(), """
        {"jsonrpc":"2.0","id":"a","method":"initialize","params":{"protocolVersion":"\(requested)"}}
        """)
        #expect(response["id"] == .string("a"))
        #expect(response["result"]?["protocolVersion"] == .string(selected))
        #expect(response["result"]?["serverInfo"]?["name"] == .string("sona"))
        #expect(response["result"]?["serverInfo"]?["version"] == .string("1.2.3"))
        #expect(response["result"]?["capabilities"]?["tools"]?["listChanged"] == .bool(false))
    }

    @Test func toolsNeedInitialization() async throws {
        let server = server()
        #expect(try await answer(server, #"{"jsonrpc":"2.0","id":1,"method":"ping"}"#)["result"] == .object([:]))
        for method in ["tools/list", "tools/call"] {
            let response = try await answer(server, #"{"jsonrpc":"2.0","id":2,"method":""# + method + #""}"#)
            #expect(response["error"]?["code"]?.intValue == -32000)
        }
        #expect(await sent.requests.isEmpty)
    }

    @Test func listsTheSameOperationsAsTheCommandLine() async throws {
        let server = try await initialized()
        let line = try #require(await server.handle(line: #"{"jsonrpc":"2.0","id":7,"method":"tools/list"}"#))
        #expect(line.contains(#""id":7,"#), "A whole number goes back without a decimal point.")
        let tools = try #require(try parse(line)["result"]?["tools"]?.arrayValue)
        #expect(tools.compactMap { $0["name"]?.stringValue } == [
            "sona_status", "sona_doctor", "sona_settings_get", "sona_settings_patch", "sona_models_list", "sona_models_install",
            "sona_models_use", "sona_models_remove", "sona_models_verify", "sona_models_cancel", "sona_transcribe"
        ])
        for tool in tools {
            #expect(tool["inputSchema"]?["type"] == .string("object"))
            #expect(tool["inputSchema"]?["additionalProperties"] == .bool(false))
            #expect(tool["description"]?.stringValue?.isEmpty == false)
        }
        let destructive = tools.filter { $0["annotations"]?["destructiveHint"] == .bool(true) }
        #expect(destructive.compactMap { $0["name"]?.stringValue } == ["sona_models_remove"])
    }

    @Test(arguments: [
        ("sona_status", "status"), ("sona_doctor", "doctor"), ("sona_settings_get", "settings.get"),
        ("sona_settings_patch", "settings.patch"), ("sona_models_list", "models.list"), ("sona_models_install", "models.install"),
        ("sona_models_use", "models.use"), ("sona_models_remove", "models.remove"), ("sona_models_verify", "models.verify"),
        ("sona_models_cancel", "models.cancel"), ("sona_transcribe", "transcribe")
    ])
    func callsSendTheMatchingRequest(tool: String, method: String) async throws {
        let server = try await initialized(reply: AgentReply(ok: true, data: .object(["state": .string("idle")])))
        let response = try await answer(server, """
        {"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"\(tool)","arguments":{"k":"v"}}}
        """)
        #expect(await sent.requests == [AgentRequest(method: method, parameters: .object(["k": .string("v")]))])
        let result = try #require(response["result"])
        #expect(result["isError"] == .bool(false))
        #expect(result["structuredContent"]?["data"]?["state"] == .string("idle"))
        #expect(result["content"]?[0]?["type"] == .string("text"))
        let text = try #require(result["content"]?[0]?["text"]?.stringValue)
        #expect(try parse(text) == result["structuredContent"])
    }

    @Test func aFailedReplyIsAToolError() async throws {
        let server = try await initialized(reply: AgentReply(ok: false, error: "Sona is busy."))
        let response = try await answer(server, #"{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"sona_status"}}"#)
        #expect(response["result"]?["isError"] == .bool(true))
        #expect(response["result"]?["structuredContent"]?["error"] == .string("Sona is busy."))
        #expect(await sent.requests == [AgentRequest(method: "status")])
    }

    @Test(arguments: [
        ("{bad", -32700), ("", -32700), ("[]", -32600), ("12", -32600), (#"{"jsonrpc":"1.0","id":1,"method":"ping"}"#, -32600),
        (#"{"id":1,"method":"ping"}"#, -32600), (#"{"jsonrpc":"2.0","id":{},"method":"ping"}"#, -32600),
        (#"{"jsonrpc":"2.0","id":true,"method":"ping"}"#, -32600), (#"{"jsonrpc":"2.0","id":1}"#, -32600),
        (#"{"jsonrpc":"2.0","id":1,"method":5}"#, -32600), (#"{"jsonrpc":"2.0","id":1,"method":"nope"}"#, -32601),
        (#"{"jsonrpc":"2.0","id":1,"method":"ping","params":[1]}"#, -32602),
        (#"{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{}}"#, -32602),
        (#"{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"sona_record"}}"#, -32602),
        (#"{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"sona_status","arguments":[]}}"#, -32602),
        (String(repeating: "[", count: 30_000), -32700),
        (String(repeating: "[", count: 200) + String(repeating: "]", count: 200), -32700),
        (#"{"jsonrpc":"2.0","id":1,"method":"ping","params":{"x":""# + String(repeating: "x", count: 65_536) + #""}}"#, -32600)
    ])
    func malformedInputGetsAnErrorAndTheServerCarriesOn(line: String, code: Int) async throws {
        let server = try await initialized()
        let response = try await answer(server, line)
        #expect(response["jsonrpc"] == .string("2.0"))
        #expect(response["error"]?["code"]?.intValue == code)
        #expect(response["error"]?["message"]?.stringValue?.isEmpty == false)
        #expect(response["id"] != nil)
        #expect(try await answer(server, #"{"jsonrpc":"2.0","id":9,"method":"ping"}"#)["result"] == .object([:]))
        #expect(await sent.requests.isEmpty)
    }

    @Test func notificationsGetNoAnswerAndANullIdDoes() async throws {
        let server = server()
        #expect(await server.handle(line: #"{"jsonrpc":"2.0","method":"notifications/cancelled","params":{}}"#) == nil)
        #expect(await server.handle(line: #"{"jsonrpc":"2.0","method":"ping"}"#) == nil)
        let response = try #require(await server.handle(line: #"{"jsonrpc":"2.0","id":null,"method":"ping"}"#))
        #expect(response == #"{"id":null,"jsonrpc":"2.0","result":{}}"#)
    }
}
