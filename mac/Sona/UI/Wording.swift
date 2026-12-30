import AppKit
import Foundation
import SonaCore

/// The words Sona uses, in one place so every screen says the same thing.
extension AppModel.Page {
    var title: String {
        switch self {
        case .home: "Home"
        case .history: "History"
        case .vocabulary: "Vocabulary"
        case .snippets: "Snippets"
        case .models: "Models"
        case .files: "Transcribe File"
        case .settings: "Settings"
        }
    }

    var symbol: String {
        switch self {
        case .home: "house"
        case .history: "clock"
        case .vocabulary: "character.book.closed"
        case .snippets: "text.badge.plus"
        case .models: "cpu"
        case .files: "doc.text"
        case .settings: "gearshape"
        }
    }
}

extension ShortcutKey {
    var name: String {
        switch self {
        case .rightCommand: "Right Command"
        case .rightOption: "Right Option"
        case .fn: "Fn"
        case .controlShiftSpace: "Control+Shift+Space"
        }
    }

    /// As printed on the keyboard.
    var keyLabel: String {
        switch self {
        case .rightCommand: "right ⌘"
        case .rightOption: "right ⌥"
        case .fn: "fn"
        case .controlShiftSpace: "⌃ ⇧ Space"
        }
    }

    /// "Hold Right Command, speak, then let go."
    func instruction(_ mode: ShortcutMode) -> String {
        switch mode {
        case .hold: "Hold \(name), speak, then let go."
        case .toggle: "Press \(name), speak, then press it again."
        }
    }
}

extension ShortcutMode {
    var name: String {
        switch self {
        case .hold: "Hold while speaking"
        case .toggle: "Press to start, press to stop"
        }
    }
}

extension DraftStyle {
    var name: String {
        switch self {
        case .clean: "Clean"
        case .verbatim: "Verbatim"
        case .notes: "Notes"
        }
    }

    var example: String {
        switch self {
        case .clean: "“Um, I can send it Friday” is written “I can send it Friday”."
        case .verbatim: "Every word stays as it was heard, “um” included."
        case .notes: "Line breaks are kept, for lists and notes."
        }
    }
}

extension AppearanceChoice {
    var name: String {
        switch self {
        case .system: "System"
        case .light: "Light"
        case .dark: "Dark"
        }
    }

    var nsAppearance: NSAppearance? {
        switch self {
        case .system: nil
        case .light: NSAppearance(named: .aqua)
        case .dark: NSAppearance(named: .darkAqua)
        }
    }
}

extension DeliveryDecision.Reason {
    /// Why the words were not typed, in a few words.
    var explanation: String {
        switch self {
        case .autoPasteOff: "Automatic pasting is turned off."
        case .noPermission: "Sona is not allowed to type for you yet."
        case .noTarget: "Sona could not tell where you were typing."
        case .appChanged: "You switched to another app."
        case .fieldChanged: "You moved to another text box."
        case .pageChanged: "The page changed while you spoke."
        case .passwordField: "Sona never types into password fields."
        case .notEditable: "There was no text box to type in."
        case .ownWindow: "Your words are in Sona."
        case .keysHeld: "Another key was still held down."
        }
    }
}

extension AppModel.Outcome {
    var headline: String {
        switch self {
        case .pasted, .pastedClipboardLost: "Pasted"
        case .copied: "Copied. Press ⌘V to paste."
        case .kept: "Your words are in Sona"
        case .nothingHeard: "Nothing heard. Is the microphone muted?"
        case .failed(let message): message
        }
    }

    var symbol: String {
        switch self {
        case .pasted, .pastedClipboardLost, .kept: "checkmark.circle.fill"
        case .copied: "doc.on.clipboard.fill"
        case .nothingHeard: "mic.slash.fill"
        case .failed: "exclamationmark.triangle.fill"
        }
    }

    var reason: String? {
        switch self {
        case .copied(let reason): reason.explanation
        case .pastedClipboardLost: "What you had copied before could not be put back."
        default: nil
        }
    }
}

extension SpeechModel {
    var languages: String { engine == .parakeet ? "25 European languages" : "99 languages" }
    var size: String { bytes.formatted(.byteCount(style: .file)) }
}

enum Wording {
    /// "0:07" for the recording time.
    static func clock(_ seconds: TimeInterval) -> String {
        let whole = max(0, Int(seconds))
        let rest = whole % 60
        return "\(whole / 60):\(rest < 10 ? "0" : "")\(rest)"
    }

    static func day(_ date: Date) -> String {
        let calendar = Calendar.current
        if calendar.isDateInToday(date) { return "Today" }
        if calendar.isDateInYesterday(date) { return "Yesterday" }
        return date.formatted(.dateTime.weekday(.wide).month(.wide).day())
    }
}
