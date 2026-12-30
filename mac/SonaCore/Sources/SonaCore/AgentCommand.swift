import Foundation

/// The arguments of the `sona` command line tool, without the program name.
public enum AgentCommand {
    public enum Parsed: Sendable, Equatable {
        case request(AgentRequest)
        case mcp
        case help
        case version
    }

    public enum Problem: LocalizedError, Equatable, Sendable {
        case unknownCommand, invalidJSON, tooLarge

        public var errorDescription: String? {
            switch self {
            case .unknownCommand: "Unknown command. Run sona --help."
            case .invalidJSON: "The argument is not valid JSON."
            case .tooLarge: "The request exceeds the 64 KiB limit."
            }
        }
    }

    public static let usage = """
        sona status
        sona doctor
        sona settings get
        sona settings patch <JSON>
        sona models list
        sona models install|use|remove|verify <id>
        sona models cancel
        sona transcribe <file>
        sona request <method> [JSON]
        sona --mcp
        sona --help
        sona --version
        All results are JSON. Requires Sona to be running. There is no command to start the microphone.
        """

    public static func parse(_ arguments: [String]) throws -> Parsed {
        if arguments.contains("--mcp") { return .mcp }
        if arguments.contains("--help") { return .help }
        if arguments.contains("--version") { return .version }
        // Every result is JSON already.
        let words = arguments.filter { $0 != "--json" }
        guard let command = words.first else { return .help }
        let rest = Array(words.dropFirst())
        let action = rest.first ?? ""
        switch (command, rest.count) {
        case ("status", 0), ("doctor", 0):
            return request(command)
        case ("settings", 1) where action == "get":
            return request("settings.get")
        case ("settings", 2) where action == "patch":
            return request("settings.patch", try json(rest[1]))
        case ("models", 1) where action == "list" || action == "cancel":
            return request("models.\(action)")
        case ("models", 2) where ["install", "use", "remove", "verify"].contains(action):
            return request("models.\(action)", .object(["id": .string(rest[1])]))
        case ("transcribe", 1):
            // The app has another working directory, so it needs the full path.
            let path = URL(fileURLWithPath: rest[0]).standardizedFileURL.path
            return request("transcribe", .object(["path": .string(path)]))
        case ("request", 1):
            return request(action)
        case ("request", 2):
            return request(action, try json(rest[1]))
        default:
            throw Problem.unknownCommand
        }
    }

    private static func request(_ method: String, _ parameters: JSONValue = .object([:])) -> Parsed {
        .request(AgentRequest(method: method, parameters: parameters))
    }

    private static func json(_ text: String) throws -> JSONValue {
        guard text.utf8.count <= AgentFrame.maximumBytes else { throw Problem.tooLarge }
        guard let value = try? WireJSON.value(text) else { throw Problem.invalidJSON }
        return value
    }
}
