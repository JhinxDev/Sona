import Foundation
import SonaCore

/// The `sona` command inside the app: Sona.app/Contents/Helpers/sona
let version = Bundle(url: URL(fileURLWithPath: CommandLine.arguments[0]).resolvingSymlinksInPath()
    .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent())?
    .infoDictionary?["CFBundleShortVersionString"] as? String ?? "unknown"

let help = """
Sona command line. The Sona app must be running.

  sona status                     What Sona is doing now
  sona doctor                     Permissions, microphone and model at a glance
  sona settings get               Show the settings
  sona settings patch '<JSON>'    Change settings
  sona models list                Speech models and their state
  sona models install <id>        Download a model
  sona models use <id>            Choose a model
  sona models verify <id>         Check a model file
  sona models remove <id>         Delete a model
  sona models cancel              Stop the download
  sona transcribe <file>          Turn an audio or video file into text
  sona --mcp                      Run as an MCP server for AI agents

Every answer is JSON. Sona cannot be told to listen from here: only you can start the microphone.
"""

func socketPath() -> String {
    // SONA_PROFILE points the automatic tests at their own copy of the app.
    let root = ProcessInfo.processInfo.environment["SONA_PROFILE"].map { URL(fileURLWithPath: $0, isDirectory: true) }
        ?? URL.applicationSupportDirectory.appendingPathComponent("Sona", isDirectory: true)
    return root.appendingPathComponent("agent.sock").path
}

@Sendable func send(_ request: AgentRequest) async -> AgentReply {
    var request = request
    if request.method == "transcribe", case .object(var values) = request.parameters, let path = values["path"]?.stringValue {
        values["path"] = .string(URL(fileURLWithPath: path).standardizedFileURL.path)
        request.parameters = .object(values)
    }
    guard let descriptor = AgentSocket.connect(to: socketPath()) else {
        return AgentReply(ok: false, data: nil, error: "Sona is not running. Open the app and try again.")
    }
    defer { close(descriptor) }
    AgentSocket.setTimeout(descriptor, seconds: request.method == "transcribe" ? 3_600 : 60)
    do {
        try AgentSocket.write(request, to: descriptor)
        return try AgentSocket.read(AgentReply.self, from: descriptor)
    } catch {
        return AgentReply(ok: false, data: nil, error: "Sona did not answer. \(error.localizedDescription)")
    }
}

func printError(_ text: String) { FileHandle.standardError.write(Data((text + "\n").utf8)) }

signal(SIGPIPE, SIG_IGN)
do {
    switch try AgentCommand.parse(Array(CommandLine.arguments.dropFirst())) {
    case .help: print(help)
    case .version: print(version)
    case .mcp:
        setvbuf(stdout, nil, _IOLBF, 0)
        let server = McpServer(version: version, send: send)
        while let line = readLine(strippingNewline: true) {
            if let answer = await server.handle(line: line) { print(answer) }
        }
    case .request(let request):
        let reply = await send(request)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        print(String(decoding: try encoder.encode(reply), as: UTF8.self))
        exit(reply.ok ? 0 : 1)
    }
} catch {
    printError(error.localizedDescription)
    exit(2)
}
