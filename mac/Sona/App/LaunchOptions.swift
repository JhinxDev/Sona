import Foundation

/// Command line switches for the automatic tests. A normal start uses none of them.
struct LaunchOptions: Sendable {
    /// Keeps settings, history and models in another folder.
    var profile: URL?
    /// Plays this file into Sona instead of opening the microphone.
    var testAudio: URL?
    /// Draws every page to PNG files in this folder, then quits.
    var gallery: URL?
    /// Uses the processor only: virtual Macs have no Neural Engine and no real graphics chip.
    var processorOnly = false

    init(_ arguments: [String]) {
        var rest = arguments.dropFirst().makeIterator()
        while let argument = rest.next() {
            switch argument {
            case "--profile": profile = rest.next().map { URL(fileURLWithPath: $0, isDirectory: true) }
            case "--test-audio": testAudio = rest.next().map { URL(fileURLWithPath: $0) }
            case "--gallery": gallery = rest.next().map { URL(fileURLWithPath: $0, isDirectory: true) }
            case "--processor-only": processorOnly = true
            default: break
            }
        }
        // The pictures change settings to show every state. Never the user's own.
        if gallery != nil, profile == nil {
            profile = FileManager.default.temporaryDirectory.appendingPathComponent("Sona-pictures", isDirectory: true)
        }
    }
}

struct AppPaths: Sendable {
    let root: URL
    var preferences: URL { root.appendingPathComponent("preferences.json") }
    var history: URL { root.appendingPathComponent("history.json") }
    var models: URL { root.appendingPathComponent("Models", isDirectory: true) }
    var socket: URL { root.appendingPathComponent("agent.sock") }

    init(profile: URL?) {
        root = profile ?? URL.applicationSupportDirectory.appendingPathComponent("Sona", isDirectory: true)
    }

    func prepare() throws {
        try FileManager.default.createDirectory(
            at: models, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        try FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: root.path)
    }
}
