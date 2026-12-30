import Foundation

public struct Replacement: Codable, Sendable, Hashable {
    public var spoken: String
    public var written: String

    public init(spoken: String, written: String) {
        self.spoken = spoken
        self.written = written
    }

    /// A missing or null side reads as empty; `Preferences.normalize()` then drops the entry.
    public init(from decoder: any Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        spoken = try values.decodeIfPresent(String.self, forKey: .spoken) ?? ""
        written = try values.decodeIfPresent(String.self, forKey: .written) ?? ""
    }
}

public struct Snippet: Codable, Sendable, Hashable {
    public var trigger: String
    public var expansion: String

    public init(trigger: String, expansion: String) {
        self.trigger = trigger
        self.expansion = expansion
    }

    public init(from decoder: any Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        trigger = try values.decodeIfPresent(String.self, forKey: .trigger) ?? ""
        expansion = try values.decodeIfPresent(String.self, forKey: .expansion) ?? ""
    }
}

public enum DraftStyle: String, Codable, Sendable, CaseIterable { case clean, verbatim, notes }
public enum ShortcutKey: String, Codable, Sendable, CaseIterable { case rightCommand, rightOption, fn, controlShiftSpace }
public enum ShortcutMode: String, Codable, Sendable, CaseIterable { case hold, toggle }
public enum AppearanceChoice: String, Codable, Sendable, CaseIterable { case system, dark, light }

/// What the person chose. Decoding is tolerant: a missing key keeps its default, an unknown key is
/// ignored and an unknown choice falls back to the default. A value of the wrong type fails.
public struct Preferences: Codable, Sendable, Equatable {
    public var language: String = "auto"
    public var model: String = "auto"
    public var modelIdleMinutes: Int = 10
    public var shortcut: ShortcutKey = .rightCommand
    public var shortcutMode: ShortcutMode = .hold
    public var style: DraftStyle = .clean
    public var autoPaste: Bool = true
    public var restoreClipboard: Bool = true
    public var soundEffects: Bool = true
    public var microphoneID: String? = nil
    public var keepHistory: Bool = false
    public var checkForUpdates: Bool = false
    public var appearance: AppearanceChoice = .system
    public var onboardingDone: Bool = false
    // The same starting list as the Windows app.
    public var vocabulary: [Replacement] = [
        Replacement(spoken: "codex", written: "Codex"), Replacement(spoken: "jhinx", written: "Jhinx"),
        Replacement(spoken: "github", written: "GitHub"), Replacement(spoken: "power shell", written: "PowerShell")
    ]
    public var snippets: [Snippet] = []

    static let idleMinutesRange = 0...240
    static let longestMicrophoneID = 512

    public init() {}

    public init(from decoder: any Decoder) throws {
        self.init()
        let values = try decoder.container(keyedBy: CodingKeys.self)
        language = try values.decodeIfPresent(String.self, forKey: .language) ?? language
        model = try values.decodeIfPresent(String.self, forKey: .model) ?? model
        modelIdleMinutes = try values.decodeIfPresent(Int.self, forKey: .modelIdleMinutes) ?? modelIdleMinutes
        shortcut = try values.choice(.shortcut, or: shortcut)
        shortcutMode = try values.choice(.shortcutMode, or: shortcutMode)
        style = try values.choice(.style, or: style)
        autoPaste = try values.decodeIfPresent(Bool.self, forKey: .autoPaste) ?? autoPaste
        restoreClipboard = try values.decodeIfPresent(Bool.self, forKey: .restoreClipboard) ?? restoreClipboard
        soundEffects = try values.decodeIfPresent(Bool.self, forKey: .soundEffects) ?? soundEffects
        microphoneID = try values.decodeIfPresent(String.self, forKey: .microphoneID)
        keepHistory = try values.decodeIfPresent(Bool.self, forKey: .keepHistory) ?? keepHistory
        checkForUpdates = try values.decodeIfPresent(Bool.self, forKey: .checkForUpdates) ?? checkForUpdates
        appearance = try values.choice(.appearance, or: appearance)
        onboardingDone = try values.decodeIfPresent(Bool.self, forKey: .onboardingDone) ?? onboardingDone
        vocabulary = try values.decodeIfPresent([Replacement?].self, forKey: .vocabulary)?.compactMap { $0 } ?? vocabulary
        snippets = try values.decodeIfPresent([Snippet?].self, forKey: .snippets)?.compactMap { $0 } ?? snippets
    }

    /// Brings every value inside the limits the editors enforce.
    public mutating func normalize() {
        if !SpeechLanguage.all.contains(where: { $0.code == language }) { language = "auto" }
        if model != "auto", SpeechModelCatalog.model(id: model) == nil { model = "auto" }
        modelIdleMinutes = min(max(modelIdleMinutes, Self.idleMinutesRange.lowerBound), Self.idleMinutesRange.upperBound)
        if let id = microphoneID, !Self.isUsableMicrophoneID(id) { microphoneID = nil }
        vocabulary = Self.firstOfEach(vocabulary.filter { item in
            !item.spoken.isDotNetBlank && !item.written.isDotNetBlank
                && item.spoken.utf16.count <= RuleLimits.phrase && item.written.utf16.count <= RuleLimits.phrase
        }, by: \.spoken)
        snippets = Self.firstOfEach(snippets.filter { item in
            !item.trigger.isDotNetBlank && !item.expansion.isDotNetBlank
                && item.trigger.utf16.count <= RuleLimits.phrase && item.expansion.utf16.count <= RuleLimits.expansion
        }, by: \.trigger)
    }

    static func isUsableMicrophoneID(_ id: String) -> Bool {
        !id.isDotNetBlank && id.utf16.count <= longestMicrophoneID
            && !id.unicodeScalars.contains { $0.properties.generalCategory == .control }
    }

    private static func firstOfEach<Entry>(_ entries: [Entry], by key: KeyPath<Entry, String>) -> [Entry] {
        var seen: Set<[UInt32]> = []
        return Array(entries.filter { seen.insert($0[keyPath: key].ordinalIgnoreCaseKey).inserted }.prefix(RuleLimits.entries))
    }
}

extension KeyedDecodingContainer {
    /// A string that names no case falls back; anything but a string fails the file.
    func choice<Choice: RawRepresentable>(_ key: Key, or fallback: Choice) throws -> Choice where Choice.RawValue == String {
        try decodeIfPresent(String.self, forKey: key).flatMap(Choice.init(rawValue:)) ?? fallback
    }
}
