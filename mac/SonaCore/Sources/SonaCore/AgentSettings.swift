import Foundation

/// The settings an agent may read and change. No vocabulary, snippets, drafts or paths, and nothing
/// that turns on saving drafts, going online or the microphone.
public enum AgentSettings {
    public enum Problem: LocalizedError, Equatable, Sendable {
        case notAnObject
        case unknownSetting(String)
        case wrongValue(setting: String, expected: String)

        public var errorDescription: String? {
            switch self {
            case .notAnObject: "Settings must be a JSON object with at most 30 settings."
            case .unknownSetting(let name): "Unknown setting \"\(name.prefix(60))\"."
            case .wrongValue(let setting, let expected): "Setting \"\(setting)\" must be \(expected)."
            }
        }
    }

    public static func view(_ preferences: Preferences) -> JSONValue {
        .object([
            "language": .string(preferences.language),
            "model": .string(preferences.model),
            "modelIdleMinutes": .number(Double(preferences.modelIdleMinutes)),
            "shortcut": .string(preferences.shortcut.rawValue),
            "shortcutMode": .string(preferences.shortcutMode.rawValue),
            "style": .string(preferences.style.rawValue),
            "appearance": .string(preferences.appearance.rawValue),
            "autoPaste": .bool(preferences.autoPaste),
            "restoreClipboard": .bool(preferences.restoreClipboard),
            "soundEffects": .bool(preferences.soundEffects),
            "microphoneID": preferences.microphoneID.map(JSONValue.string) ?? .null
        ])
    }

    /// The preferences with the patch applied, or an error and no change at all.
    public static func apply(_ patch: JSONValue, to current: Preferences) throws -> Preferences {
        guard case .object(let members) = patch, members.count <= 30 else { throw Problem.notAnObject }
        var next = current
        for (name, value) in members.sorted(by: { $0.key < $1.key }) {
            switch name {
            case "language": next.language = try text(value, name, from: languageCodes)
            case "model": next.model = try text(value, name, from: modelNames)
            case "modelIdleMinutes":
                let range = Preferences.idleMinutesRange
                guard let minutes = value.intValue, range.contains(minutes) else {
                    throw Problem.wrongValue(setting: name, expected: "a whole number from \(range.lowerBound) to \(range.upperBound)")
                }
                next.modelIdleMinutes = minutes
            case "shortcut": next.shortcut = try choice(value, name)
            case "shortcutMode": next.shortcutMode = try choice(value, name)
            case "style": next.style = try choice(value, name)
            case "appearance": next.appearance = try choice(value, name)
            case "autoPaste": next.autoPaste = try flag(value, name)
            case "restoreClipboard": next.restoreClipboard = try flag(value, name)
            case "soundEffects": next.soundEffects = try flag(value, name)
            case "microphoneID":
                if value.isNull {
                    next.microphoneID = nil
                } else if let id = value.stringValue, Preferences.isUsableMicrophoneID(id) {
                    next.microphoneID = id
                } else {
                    throw Problem.wrongValue(setting: name, expected: "a microphone identifier or null")
                }
            default: throw Problem.unknownSetting(name)
            }
        }
        return next
    }

    /// What `apply` accepts, as the MCP input schema.
    static var patchSchema: JSONValue {
        func kind(_ type: String) -> JSONValue { .object(["type": .string(type)]) }
        func choices(_ values: [String]) -> JSONValue {
            .object(["type": .string("string"), "enum": .array(values.map(JSONValue.string))])
        }
        return .object([
            "type": .string("object"),
            "additionalProperties": .bool(false),
            "properties": .object([
                "language": choices(languageCodes),
                "model": choices(modelNames),
                "modelIdleMinutes": .object([
                    "type": .string("integer"),
                    "minimum": .number(Double(Preferences.idleMinutesRange.lowerBound)),
                    "maximum": .number(Double(Preferences.idleMinutesRange.upperBound))
                ]),
                "shortcut": choices(ShortcutKey.allCases.map(\.rawValue)),
                "shortcutMode": choices(ShortcutMode.allCases.map(\.rawValue)),
                "style": choices(DraftStyle.allCases.map(\.rawValue)),
                "appearance": choices(AppearanceChoice.allCases.map(\.rawValue)),
                "autoPaste": kind("boolean"),
                "restoreClipboard": kind("boolean"),
                "soundEffects": kind("boolean"),
                "microphoneID": .object(["type": .array([.string("string"), .string("null")])])
            ])
        ])
    }

    private static var languageCodes: [String] { SpeechLanguage.all.map(\.code) }
    private static var modelNames: [String] { ["auto"] + SpeechModelCatalog.all.map(\.id) }

    private static func flag(_ value: JSONValue, _ name: String) throws -> Bool {
        guard let flag = value.boolValue else { throw Problem.wrongValue(setting: name, expected: "true or false") }
        return flag
    }

    private static func text(_ value: JSONValue, _ name: String, from allowed: [String]) throws -> String {
        guard let text = value.stringValue, allowed.contains(text) else {
            throw Problem.wrongValue(setting: name, expected: "one of \(allowed.joined(separator: ", "))")
        }
        return text
    }

    private static func choice<Choice>(_ value: JSONValue, _ name: String) throws -> Choice
    where Choice: RawRepresentable & CaseIterable, Choice.RawValue == String {
        guard let choice = value.stringValue.flatMap(Choice.init(rawValue:)) else {
            let allowed = Choice.allCases.map(\.rawValue).joined(separator: ", ")
            throw Problem.wrongValue(setting: name, expected: "one of \(allowed)")
        }
        return choice
    }
}
