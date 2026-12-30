import Foundation

/// `preferences.json`. A missing file gives the defaults. A file that cannot be read or parsed also
/// gives the defaults, and is never overwritten.
public enum PreferencesFile {
    public enum Status: Sendable { case missing, loaded, unavailable }

    private static let gate = FileGate()
    private static let maximumBytes = 16 * 1024 * 1024

    public static func load(from url: URL) -> (preferences: Preferences, status: Status) {
        do {
            var preferences = try gate.read(url) { try read(url) }
            preferences.normalize()
            return (preferences, .loaded)
        } catch {
            return (Preferences(), FileGate.isMissing(error, at: url) ? .missing : .unavailable)
        }
    }

    /// Atomic. Reads the old file again first and refuses if it became unreadable.
    public static func save(_ preferences: Preferences, to url: URL) throws {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        let data = try encoder.encode(preferences)
        try gate.replace(url, with: data, refusal: .preferencesPreserved) { _ = try read(url) }
    }

    private static func read(_ url: URL) throws -> Preferences {
        let data = try FileGate.contents(of: url, limit: maximumBytes)
        guard data.count <= maximumBytes else { throw StorageError.preferencesPreserved }
        return try JSONDecoder().decode(Preferences.self, from: data)
    }
}
