import Foundation

/// A local speech model. Audio is always 16 kHz mono and never leaves the Mac.
public protocol SpeechEngine: Sendable {
    /// Loads the model into memory. Does nothing when it is already loaded.
    func load() async throws
    /// Frees the memory. The next `transcribe` loads the model again.
    func unload() async
    /// `language` is a code such as "en", or nil to detect it.
    func transcribe(_ samples: [Float], language: String?) async throws -> String
}

public enum SpeechEngineError: LocalizedError, Equatable {
    case modelMissing
    case modelUnreadable
    case transcriptionFailed
    case unsupportedFile
    case fileTooLong(minutes: Int)

    public var errorDescription: String? {
        switch self {
        case .modelMissing: "The speech model is not on this Mac yet. Download it under Models."
        case .modelUnreadable: "The speech model could not be opened. Remove it under Models and download it again."
        case .transcriptionFailed: "The speech model could not process this recording."
        case .unsupportedFile: "This file has no sound that macOS can read."
        case .fileTooLong(let minutes): "This file is longer than \(minutes) minutes. Split it into shorter parts."
        }
    }
}

public enum SpeechAudio {
    public static let sampleRate = 16_000

    /// Both engines refuse very short clips, so a quick "yes" gets silence added at the end.
    static func padded(_ samples: [Float]) -> [Float] {
        let minimum = sampleRate * 5 / 4
        guard samples.count < minimum else { return samples }
        return samples + [Float](repeating: 0, count: minimum - samples.count)
    }
}
