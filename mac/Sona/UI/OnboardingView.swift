import SonaCore
import SwiftUI

enum OnboardingStep: Int, CaseIterable {
    case welcome, microphone, model, shortcut, tryIt

    var title: String {
        switch self {
        case .welcome: "What Sona does"
        case .microphone: "Microphone"
        case .model: "Speech model"
        case .shortcut: "Shortcut"
        case .tryIt: "Try it"
        }
    }
}

/// The guided setup of the first start, one step at a time. Every step after the first can wait.
struct OnboardingView: View {
    let model: AppModel
    @Environment(\.stage) private var stage
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var step = OnboardingStep.welcome

    var body: some View {
        HStack(spacing: 0) {
            SetupRail(step: step, isDone: isDone, go: go)
                .frame(width: 220)
            Rectangle()
                .fill(Theme.line)
                .frame(width: 1)
                .ignoresSafeArea()
            VStack(alignment: .leading, spacing: 0) {
                if let notice = model.notice {
                    NoticeBar(model: model, message: notice)
                }
                ScrollView {
                    page
                        .id(step)
                        .transition(transition)
                        .frame(maxWidth: 580, alignment: .leading)
                        .padding(.horizontal, 32)
                        .padding(.top, 8)
                        .padding(.bottom, 24)
                        .frame(maxWidth: .infinity, alignment: .leading)
                }
                Rectangle()
                    .fill(Theme.line)
                    .frame(height: 1)
                footer
            }
        }
        .onChange(of: stage.onboardingStep, initial: true) { _, wanted in
            if let wanted { step = wanted }
        }
    }

    @ViewBuilder
    private var page: some View {
        switch step {
        case .welcome: WelcomeStep()
        case .microphone: MicrophoneStep(model: model)
        case .model: ModelStep(model: model)
        case .shortcut: ShortcutStep(model: model)
        case .tryIt: TryStep(model: model)
        }
    }

    private var transition: AnyTransition {
        reduceMotion ? .opacity : .opacity.combined(with: .offset(x: 14, y: 0))
    }

    private var footer: some View {
        HStack(spacing: 12) {
            if let previous = OnboardingStep(rawValue: step.rawValue - 1) {
                Button("Back") { go(previous) }
                    .keyboardShortcut("[")
                    .controlSize(.large)
            }
            Spacer(minLength: 8)
            if let next = OnboardingStep(rawValue: step.rawValue + 1) {
                if isDone(step) {
                    Button(step == .welcome ? "Get Started" : "Continue") { go(next) }
                        .prominent()
                        .controlSize(.large)
                        .keyboardShortcut(.defaultAction)
                } else {
                    Button("Set Up Later") { go(next) }
                        .controlSize(.large)
                }
            } else {
                // Not the Return key: in the box above it must not end the setup.
                Button("Done", action: finish)
                    .prominent()
                    .controlSize(.large)
            }
        }
        .padding(.horizontal, 32)
        .padding(.vertical, 16)
    }

    private func isDone(_ step: OnboardingStep) -> Bool {
        switch step {
        case .welcome, .tryIt:
            true
        case .microphone:
            model.microphoneAccess(stage) == .granted
        case .model:
            // A download that is still running is enough to go on.
            model.isDownloading(stage)
                || model.models.available.contains { model.modelState($0.id, stage) == .installed }
        case .shortcut:
            model.preferences.shortcut == .controlShiftSpace || model.controlAccess(stage) == .granted
        }
    }

    private func go(_ next: OnboardingStep) {
        withAnimation(.easeOut(duration: 0.18)) { step = next }
    }

    private func finish() {
        model.page = .home
        model.finishOnboarding()
    }
}

/// Where the user is in the setup. Earlier steps can be opened again.
private struct SetupRail: View {
    let step: OnboardingStep
    let isDone: @MainActor (OnboardingStep) -> Bool
    let go: @MainActor (OnboardingStep) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text("Set up Sona")
                .font(Theme.heading)
                .foregroundStyle(Theme.text)
                .padding(.horizontal, 10)
                .padding(.bottom, 10)
                .accessibilityAddTraits(.isHeader)
            ForEach(OnboardingStep.allCases, id: \.self) { item in
                Button { go(item) } label: { row(item) }
                    .buttonStyle(.plain)
                    .disabled(item.rawValue > step.rawValue)
                    .accessibilityAddTraits(item == step ? .isSelected : [])
            }
            Spacer(minLength: 12)
            StatusLine(text: "Your voice stays on this Mac.", symbol: "lock.fill", color: Theme.accent)
                .padding(.horizontal, 10)
        }
        .padding(.horizontal, 10)
        .padding(.top, 8)
        .padding(.bottom, 16)
        .background(Theme.panel)
    }

    private func row(_ item: OnboardingStep) -> some View {
        let isPast = item.rawValue < step.rawValue
        let symbol = item == step ? "circle.inset.filled"
            : isPast ? (isDone(item) ? "checkmark.circle.fill" : "circle.dashed") : "circle"
        return HStack(spacing: 8) {
            Image(systemName: symbol)
                .foregroundStyle(item == step || isPast ? Theme.accent : Theme.secondary)
                .accessibilityHidden(true)
            Text(item.title)
                .fontWeight(item == step ? .semibold : .regular)
                .foregroundStyle(item.rawValue <= step.rawValue ? Theme.text : Theme.secondary)
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 7)
        .background(item == step ? Theme.accent.opacity(0.14) : Color.clear, in: .rect(cornerRadius: 8))
        .contentShape(.rect)
    }
}

private struct StepHeading: View {
    let title: String
    let detail: String

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(title)
                .font(Theme.title)
                .foregroundStyle(Theme.text)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityAddTraits(.isHeader)
            Text(detail)
                .foregroundStyle(Theme.secondary)
                .lineSpacing(3)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}

private struct WelcomeStep: View {
    var body: some View {
        VStack(alignment: .leading, spacing: 24) {
            StepHeading(
                title: "Speak, and your words are written",
                detail: "Sona types what you say into the app you are using. Your voice is turned into text "
                    + "on this Mac and is not uploaded.")
            VStack(alignment: .leading, spacing: 18) {
                HowRow(symbol: "keyboard", title: "Hold a key", detail: "First click where you want to write.")
                HowRow(symbol: "mic", title: "Speak", detail: "Say it the way you would say it to a person.")
                HowRow(
                    symbol: "character.cursor.ibeam", title: "Let go",
                    detail: "The words appear where you were typing.")
            }
        }
    }
}

private struct HowRow: View {
    let symbol: String
    let title: String
    let detail: String

    var body: some View {
        HStack(alignment: .top, spacing: 14) {
            Image(systemName: symbol)
                .font(.system(size: 20))
                .foregroundStyle(Theme.accent)
                .frame(width: 30)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 3) {
                Text(title)
                    .font(Theme.heading)
                    .foregroundStyle(Theme.text)
                Text(detail)
                    .foregroundStyle(Theme.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .accessibilityElement(children: .combine)
    }
}

private struct MicrophoneStep: View {
    let model: AppModel
    @Environment(\.stage) private var stage

    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            StepHeading(
                title: "Let Sona hear you",
                detail: "macOS asks once. Sona listens only while you hold your shortcut or press Record.")
            switch model.microphoneAccess(stage) {
            case .granted:
                StatusLine(
                    text: "Sona can use the microphone.", symbol: "checkmark.circle.fill", color: Theme.success)
            case .notAsked:
                Button("Allow Microphone") { Task { _ = await model.permissions.requestMicrophone() } }
                    .prominent()
                    .controlSize(.large)
            case .denied:
                StatusLine(
                    text: "The microphone is turned off for Sona. Turn on Sona under Privacy & Security, "
                        + "Microphone. Sona notices the change by itself.",
                    symbol: "exclamationmark.triangle.fill", color: Theme.warning)
                Button("Open System Settings") { model.permissions.openMicrophoneSettings() }
                    .prominent()
                    .controlSize(.large)
            }
        }
    }
}

private struct ModelStep: View {
    let model: AppModel
    @Environment(\.stage) private var stage
    @State private var showsOthers = false

    private var recommended: SpeechModel {
        SpeechModelCatalog.recommended(appleSilicon: ModelLibrary.appleSilicon)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            StepHeading(
                title: "Get the speech model",
                detail: "It turns your voice into text. It downloads once and then works without the internet. "
                    + "You can go on while it downloads.")
            FeaturedModel(model: model, speech: recommended)
            DisclosureGroup("Other models", isExpanded: $showsOthers) {
                VStack(spacing: 0) {
                    ForEach(model.models.available.filter { $0.id != recommended.id }) { speech in
                        VStack(spacing: 0) {
                            Divider()
                            ModelRow(model: model, speech: speech)
                        }
                    }
                }
                .padding(.top, 6)
            }
        }
    }
}

private struct ShortcutStep: View {
    let model: AppModel
    @Environment(\.stage) private var stage

    private var detail: String {
        let key = model.preferences.shortcut
        if key == .controlShiftSpace {
            return "Control+Shift+Space works right away. To type straight into other apps, Sona needs one "
                + "more permission, called \(Permissions.controlName)."
        }
        return "With \(key.name), Sona types straight into the app you are using. For that, macOS asks for one "
            + "more permission, called \(Permissions.controlName)."
    }

    var body: some View {
        let key = model.preferences.shortcut
        VStack(alignment: .leading, spacing: 18) {
            StepHeading(title: "Talk with one key", detail: detail)
            HStack(spacing: 12) {
                KeyCap(key: key)
                Text(key.instruction(model.preferences.shortcutMode))
                    .foregroundStyle(Theme.text)
                    .fixedSize(horizontal: false, vertical: true)
            }
            ControlAccess(model: model, showsSteps: true)
            if key != .controlShiftSpace, model.controlAccess(stage) != .granted {
                Text("Rather not? Control+Shift+Space works right away. Your words wait on the clipboard: "
                    + "press Command+V to paste them.")
                    .font(Theme.detail)
                    .foregroundStyle(Theme.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
    }
}

private struct TryStep: View {
    @Bindable var model: AppModel
    @Environment(\.stage) private var stage

    private var detail: String {
        guard let key = model.workingShortcut(stage) else {
            return "Press Record, say a sentence and press Stop. Your words appear in the box."
        }
        return "Click in the box. \(key.instruction(model.preferences.shortcutMode)) Your words appear in the box."
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            StepHeading(title: "Try it", detail: detail)
            DictationStrip(model: model, isInSetup: true)
            TextEditor(text: $model.draft)
                .font(Theme.body)
                .lineSpacing(4)
                .scrollContentBackground(.hidden)
                .padding(.horizontal, 8)
                .padding(.vertical, 12)
                .frame(height: 150)
                .fieldSurface()
                .overlay(alignment: .topLeading) {
                    if model.draft.isEmpty {
                        Text("Your words appear here.")
                            .foregroundStyle(Theme.secondary)
                            .padding(.horizontal, 13)
                            .padding(.vertical, 12)
                            .allowsHitTesting(false)
                    }
                }
                .accessibilityLabel("Try it here")
            if !model.isSpeechReady(stage) {
                StatusLine(
                    text: "The speech model is not ready yet. You can finish now and try later.",
                    symbol: "hourglass", color: Theme.accent)
            }
        }
    }
}
