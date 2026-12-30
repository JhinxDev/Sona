import Foundation
import SonaCore

/// Made-up content for the pictures.
@MainActor
enum GalleryContent {
    static let draft = "Hi Sam, the blue folder is on your desk. Can you check the numbers before lunch? "
        + "I will be back around two."
    static let heard = "Um, hi Sam, the blue folder is on your desk. Can you, uh, check the numbers before "
        + "lunch? I will be back around two."
    static let longFileName = "Team meeting about the autumn plans, the new office and the hiring round "
        + "(recorded on Thursday afternoon, final version).m4a"
    static let longText = Array(
        repeating: "We agreed to move the launch by one week so the team can finish the last round of testing. "
            + "Sam will write to the supplier today, and Alex takes care of the room for Monday.",
        count: 9).joined(separator: "\n\n")

    static var recommended: String {
        SpeechModelCatalog.recommended(appleSilicon: ModelLibrary.appleSilicon).id
    }

    /// Everything allowed and the recommended model installed, whatever the test Mac really has.
    static func stage() -> Stage {
        var stage = Stage()
        stage.microphone = .granted
        stage.control = .granted
        for model in SpeechModelCatalog.all {
            stage.modelStates[model.id] = model.id == recommended ? .installed : .notInstalled
        }
        return stage
    }

    static func reset(_ model: AppModel) {
        var preferences = Preferences()
        preferences.onboardingDone = true
        preferences.keepHistory = true
        preferences.soundEffects = false
        preferences.vocabulary = [
            Replacement(spoken: "kube control", written: "kubectl"),
            Replacement(spoken: "github", written: "GitHub"),
            Replacement(spoken: "sam o'neill", written: "Sam O'Neill")
        ]
        preferences.snippets = [
            Snippet(trigger: "my address", expansion: "12 Maple Street\nSpringfield"),
            Snippet(trigger: "sign off", expansion: "Best regards,\nAlex")
        ]
        model.preferences = preferences
        model.notice = nil
        model.page = .home
        load(model)
    }

    static func load(
        _ model: AppModel, phase: AppModel.Phase = .idle, draft: String = GalleryContent.draft,
        original: String = GalleryContent.heard
    ) {
        model.loadExample(phase: phase, draft: draft, original: draft.isEmpty ? "" : original, history: history())
    }

    private static func history() -> [HistoryItem] {
        let now = Date()
        func item(_ hoursAgo: Double, _ app: String, _ text: String, heard: String? = nil) -> HistoryItem {
            HistoryItem(
                createdAt: now.addingTimeInterval(-hoursAgo * 3600), original: heard ?? text, draft: text,
                inserted: true, appName: app)
        }
        return [
            item(0.1, "Mail", draft, heard: heard),
            item(0.6, "Messages", "Running ten minutes late, start without me."),
            item(2, "Notes", "Groceries for the weekend: coffee, oat milk, lemons and something for the grill."),
            item(26, "Pages", longText),
            item(28, "Safari", "Do you still have the grey chair in the small size?"),
            item(75, "TextEdit", "Please send the blue folder to Martin before lunch.")
        ]
    }
}
