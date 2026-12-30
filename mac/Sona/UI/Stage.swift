import Foundation
import SonaCore
import SwiftUI

/// What the picture tests put on screen that a test Mac cannot produce by itself, such as a missing
/// permission or a half finished download. Empty in normal use: then every view shows the real state.
struct Stage: Equatable {
    struct File: Equatable {
        var name: String?
        var text = ""
        var error: String?
        var isReading = false
    }

    var onboardingStep: OnboardingStep?
    var microphone: Permissions.Microphone?
    var control: Permissions.Control?
    var modelStates: [String: ModelLibrary.State] = [:]
    var file: File?
    var canRetry: Bool?
    var update: UpdateChecker.Status?
    var showsHeard = false
    var historyQuery = ""
    /// A rule that is typed but not saved, to show the check beside the table.
    var typedRule: [String] = []
    var trySample = ""
}

extension EnvironmentValues {
    @Entry var stage: Stage = Stage()
}

/// The state the views show: the real one, unless a picture test replaces it.
extension AppModel {
    func microphoneAccess(_ stage: Stage) -> Permissions.Microphone { stage.microphone ?? permissions.microphone }

    func controlAccess(_ stage: Stage) -> Permissions.Control { stage.control ?? permissions.control }

    /// The shortcut that works right now, or nil when another app owns it.
    func workingShortcut(_ stage: Stage) -> ShortcutKey? {
        guard let control = stage.control else { return activeShortcut }
        return control == .granted ? preferences.shortcut : .controlShiftSpace
    }

    func modelState(_ id: String, _ stage: Stage) -> ModelLibrary.State { stage.modelStates[id] ?? models.state(id) }

    func isSpeechReady(_ stage: Stage) -> Bool { modelState(activeModel.id, stage) == .installed }

    /// One model is downloaded at a time.
    func isDownloading(_ stage: Stage) -> Bool {
        models.available.contains { speech in
            switch modelState(speech.id, stage) {
            case .downloading, .preparing: true
            case .notInstalled, .installed, .failed: false
            }
        }
    }

    func canTryAgain(_ stage: Stage) -> Bool { stage.canRetry ?? canRetry }

    func fileState(_ stage: Stage) -> Stage.File {
        stage.file ?? Stage.File(name: fileName, text: fileText, error: fileError, isReading: isReadingFile)
    }
}
