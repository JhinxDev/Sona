import Foundation
import SonaCore

/// One picture: what to set up, at what size and in which appearance.
@MainActor
struct GalleryShot {
    static let large = CGSize(width: 980, height: 680)
    static let small = CGSize(width: 760, height: 540)

    var name: String
    var page = AppModel.Page.home
    var size = GalleryShot.large
    var isDark = true
    /// How far down the page is scrolled: 0 to 1.
    var scroll = 0.0
    var stage = GalleryContent.stage()
    var change: @MainActor (AppModel) -> Void = { _ in }
}

@MainActor
enum GalleryShots {
    static func windows() -> [GalleryShot] {
        let both = [true, false].flatMap { isDark in
            (pages() + setup()).map { shot in
                var shot = shot
                shot.isDark = isDark
                shot.name += isDark ? "-dark" : "-light"
                return shot
            }
        }
        return both + states() + small()
    }

    private static func pages() -> [GalleryShot] {
        var models = GalleryShot(name: "models", page: .models)
        models.stage.modelStates["whisper-base"] = .failed(
            "The connection to the download server failed. Check your internet and try again.")
        models.stage.modelStates["whisper-turbo"] = .downloading(0.42)
        var vocabulary = GalleryShot(name: "vocabulary", page: .vocabulary)
        vocabulary.stage.trySample = "Um, restart it with kube control."
        var snippets = GalleryShot(name: "snippets", page: .snippets)
        snippets.stage.trySample = "my address"
        return [
            GalleryShot(name: "home"),
            GalleryShot(name: "history", page: .history),
            vocabulary,
            snippets,
            models,
            GalleryShot(name: "files", page: .files),
            GalleryShot(name: "settings", page: .settings)
        ]
    }

    private static func setup() -> [GalleryShot] {
        OnboardingStep.allCases.map { step in
            var shot = firstRun("setup-\(step.rawValue + 1)-\(step)", at: step)
            switch step {
            case .welcome:
                break
            case .microphone:
                shot.stage.microphone = .notAsked
            case .model:
                shot.stage.modelStates[GalleryContent.recommended] = .notInstalled
            case .shortcut:
                shot.stage.control = .missing
            case .tryIt:
                shot.change = { model in
                    model.preferences.onboardingDone = false
                    model.draft = GalleryContent.draft
                }
            }
            return shot
        }
    }

    private static func firstRun(_ name: String, at step: OnboardingStep) -> GalleryShot {
        var shot = GalleryShot(name: name)
        shot.stage.onboardingStep = step
        shot.change = { $0.preferences.onboardingDone = false }
        return shot
    }

    private static func states() -> [GalleryShot] {
        homeStates() + listStates() + fileStates() + settingsStates() + setupStates()
    }

    private static func homeStates() -> [GalleryShot] {
        var empty = GalleryShot(name: "home-empty")
        empty.change = { GalleryContent.load($0, draft: "") }

        var clipboard = empty
        clipboard.name = "home-empty-without-permission"
        clipboard.stage.control = .missing

        var notReady = empty
        notReady.name = "home-model-downloading"
        notReady.stage.modelStates[GalleryContent.recommended] = .downloading(0.42)

        var long = GalleryShot(name: "home-long-text-and-heard")
        long.stage.showsHeard = true
        long.change = { GalleryContent.load($0, draft: GalleryContent.longText, original: "Um, " + GalleryContent.longText) }

        var recording = GalleryShot(name: "home-recording")
        recording.change = { GalleryContent.load($0, phase: .recording(handsFree: true)) }

        var retry = GalleryShot(name: "home-try-again")
        retry.stage.canRetry = true
        retry.change = { model in
            GalleryContent.load(model, phase: .finished(.failed("The speech model could not process this recording.")))
        }

        var notice = GalleryShot(name: "home-notice")
        notice.change = { model in
            model.notice = "Your settings could not be saved. They stay active until you quit Sona."
        }
        return [empty, clipboard, notReady, long, recording, retry, notice]
    }

    private static func listStates() -> [GalleryShot] {
        var off = GalleryShot(name: "history-off", page: .history)
        off.change = { $0.preferences.keepHistory = false }

        var offEmpty = GalleryShot(name: "history-off-empty", page: .history)
        offEmpty.change = { model in
            model.preferences.keepHistory = false
            model.deleteAllHistory()
        }

        var empty = GalleryShot(name: "history-empty", page: .history)
        empty.change = { $0.deleteAllHistory() }

        var nothing = GalleryShot(name: "history-search-nothing", page: .history)
        nothing.stage.historyQuery = "zebra"

        var noWords = GalleryShot(name: "vocabulary-empty", page: .vocabulary)
        noWords.change = { $0.preferences.vocabulary = [] }

        var mistake = GalleryShot(name: "vocabulary-mistake", page: .vocabulary)
        mistake.stage.typedRule = ["kube control", "Kubernetes"]

        var preparing = GalleryShot(name: "models-preparing", page: .models)
        preparing.stage.modelStates[GalleryContent.recommended] = .preparing
        return [off, offEmpty, empty, nothing, noWords, mistake, preparing]
    }

    private static func fileStates() -> [GalleryShot] {
        var reading = GalleryShot(name: "files-reading", page: .files)
        reading.stage.file = Stage.File(name: GalleryContent.longFileName, isReading: true)

        var result = GalleryShot(name: "files-result", page: .files)
        result.stage.file = Stage.File(name: GalleryContent.longFileName, text: GalleryContent.longText)

        var error = GalleryShot(name: "files-error", page: .files)
        error.stage.file = Stage.File(name: "holiday.mov", error: "This file has no sound that macOS can read.")
        return [reading, result, error]
    }

    private static func settingsStates() -> [GalleryShot] {
        let lower = [("middle", 0.5), ("bottom", 1.0)].flatMap { part, position in
            [true, false].map { isDark in
                GalleryShot(
                    name: "settings-\(part)-\(isDark ? "dark" : "light")", page: .settings, isDark: isDark,
                    scroll: position)
            }
        }

        var trouble = GalleryShot(name: "settings-trouble", page: .settings)
        trouble.stage.control = .limited
        trouble.stage.microphone = .denied

        var update = GalleryShot(name: "settings-update", page: .settings, scroll: 0.8)
        if let page = URL(string: "https://github.com/JhinxDev/Sona/releases/latest") {
            update.stage.update = .available(version: "v1.2.0", page: page)
        }
        return lower + [trouble, update]
    }

    private static func setupStates() -> [GalleryShot] {
        var denied = firstRun("setup-2-microphone-denied", at: .microphone)
        denied.stage.microphone = .denied

        var downloading = firstRun("setup-3-model-downloading", at: .model)
        downloading.stage.modelStates[GalleryContent.recommended] = .downloading(0.42)

        var limited = firstRun("setup-4-shortcut-limited", at: .shortcut)
        limited.stage.control = .limited

        let granted = firstRun("setup-4-shortcut-granted", at: .shortcut)
        return [denied, downloading, limited, granted]
    }

    /// The main screens at the smallest window size.
    private static func small() -> [GalleryShot] {
        var models = GalleryShot(name: "models", page: .models)
        models.stage.modelStates["whisper-turbo"] = .downloading(0.42)

        var result = GalleryShot(name: "files-result", page: .files)
        result.stage.file = Stage.File(name: GalleryContent.longFileName, text: GalleryContent.longText)

        var shortcut = firstRun("setup-shortcut", at: .shortcut)
        shortcut.stage.control = .missing

        let shots = [
            GalleryShot(name: "home"),
            GalleryShot(name: "history", page: .history),
            GalleryShot(name: "vocabulary", page: .vocabulary),
            models,
            result,
            GalleryShot(name: "settings", page: .settings),
            shortcut,
            firstRun("setup-try", at: .tryIt)
        ]
        return shots.map { shot in
            var shot = shot
            shot.name = "small-\(shot.name)"
            shot.size = GalleryShot.small
            return shot
        }
    }

    static func pills() -> [GalleryShot] {
        let phases: [(String, AppModel.Phase)] = [
            ("starting", .starting),
            ("recording", .recording(handsFree: false)),
            ("recording-hands-free", .recording(handsFree: true)),
            ("transcribing", .transcribing),
            ("pasted", .finished(.pasted)),
            ("pasted-clipboard-lost", .finished(.pastedClipboardLost)),
            ("copied", .finished(.copied(.noPermission))),
            ("copied-password", .finished(.copied(.passwordField))),
            ("kept", .finished(.kept)),
            ("nothing-heard", .finished(.nothingHeard)),
            ("failed", .finished(.failed(
                "The microphone did not start. Choose another one in Settings or reconnect it.")))
        ]
        return phases.map { name, phase in
            var shot = GalleryShot(name: name)
            shot.stage.canRetry = name == "failed"
            shot.change = { GalleryContent.load($0, phase: phase) }
            return shot
        }
    }
}
