import SonaCore
import SwiftUI

struct HomeView: View {
    let model: AppModel
    @Environment(\.stage) private var stage

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            DictationStrip(model: model)
            if model.canTryAgain(stage), !model.isBusy {
                RetryRow(model: model)
            }
            if model.draft.isEmpty {
                HomeEmptyState(model: model)
            } else {
                DraftArea(model: model)
            }
        }
        .padding(.horizontal, 20)
        .padding(.bottom, 20)
    }
}

/// What Sona is doing now, with the button that starts or stops it.
struct DictationStrip: View {
    let model: AppModel
    /// In the guided setup there is no Models page to send the user to.
    var isInSetup = false
    @Environment(\.stage) private var stage

    var body: some View {
        HStack(spacing: 12) {
            DictationState(model: model)
            Spacer(minLength: 8)
            controls
        }
        .frame(minHeight: 44)
    }

    @ViewBuilder
    private var controls: some View {
        if model.isRecording || model.phase == .starting {
            Button("Cancel") { model.cancelRecording() }
            record(title: "Stop", symbol: "stop.fill")
        } else if model.phase == .transcribing {
            ProgressView()
                .controlSize(.small)
                .accessibilityLabel("Writing your words")
        } else if model.isSpeechReady(stage) {
            record(title: "Record", symbol: "mic.fill")
        } else if !isInSetup {
            Button("Get a Speech Model") { model.page = .models }
                .prominent()
                .controlSize(.large)
        }
    }

    private func record(title: String, symbol: String) -> some View {
        Button {
            model.toggleRecording()
        } label: {
            Label(title, systemImage: symbol)
                .frame(minWidth: 76)
        }
        .prominent()
        .controlSize(.large)
        .keyboardShortcut(.return, modifiers: .command)
        .help("\(title) (⌘ Return)")
    }
}

private struct DictationState: View {
    let model: AppModel
    @Environment(\.stage) private var stage

    var body: some View {
        switch model.phase {
        case .idle:
            title(model.isSpeechReady(stage) ? "Ready" : "Not ready yet")
        case .starting:
            title("Starting the microphone…")
        case .recording:
            HStack(spacing: 12) {
                title("Listening")
                LevelBars(levels: Array(model.levels.suffix(20)), color: Theme.accent)
                RecordingClock(started: model.recordingStarted)
                    .font(Theme.detail)
                    .foregroundStyle(Theme.secondary)
            }
        case .transcribing:
            title("Writing your words…")
        case .finished(let outcome):
            VStack(alignment: .leading, spacing: 2) {
                title(outcome.headline)
                if let reason = outcome.reason {
                    Text(reason)
                        .font(Theme.detail)
                        .foregroundStyle(Theme.secondary)
                }
            }
        }
    }

    private func title(_ text: String) -> some View {
        Text(text)
            .font(Theme.heading)
            .foregroundStyle(Theme.text)
            .lineLimit(2)
            .fixedSize(horizontal: false, vertical: true)
    }
}

private struct RetryRow: View {
    let model: AppModel

    var body: some View {
        HStack(spacing: 10) {
            StatusLine(
                text: "The last recording was not written. Sona still has it.",
                symbol: "exclamationmark.triangle.fill", color: Theme.warning)
            Spacer(minLength: 8)
            Button("Try Again") { model.retry() }
        }
        .padding(12)
        .background(Theme.warning.opacity(0.12), in: .rect(cornerRadius: 10))
    }
}

/// Teaches the shortcut that works right now.
private struct HomeEmptyState: View {
    let model: AppModel
    @Environment(\.stage) private var stage

    var body: some View {
        VStack(spacing: 14) {
            if !model.isSpeechReady(stage) {
                if model.isDownloading(stage) {
                    headline("The speech model is on its way")
                    explanation("You can dictate when the download has finished.")
                } else {
                    headline("First, get a speech model")
                    explanation("It turns your voice into text on this Mac. You download it once.")
                }
            } else if let key = model.workingShortcut(stage) {
                KeyCap(key: key)
                headline(key.instruction(model.preferences.shortcutMode))
                explanation(model.controlAccess(stage) == .granted && model.preferences.autoPaste
                    ? "Click in any app where you can type, then use the key. Your words appear there."
                    : "Your words wait on the clipboard. Press Command+V to paste them where you want them.")
                if key != model.preferences.shortcut {
                    Button("Allow \(model.preferences.shortcut.name)…") { model.page = .settings }
                        .buttonStyle(.link)
                }
            } else {
                headline("Press Record and speak.")
                explanation("Another app uses Control+Shift+Space, so the shortcut is off for now.")
            }
        }
        .padding(24)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private func headline(_ text: String) -> some View {
        Text(text)
            .font(Theme.title)
            .foregroundStyle(Theme.text)
            .multilineTextAlignment(.center)
            .fixedSize(horizontal: false, vertical: true)
            .accessibilityAddTraits(.isHeader)
    }

    private func explanation(_ text: String) -> some View {
        Text(text)
            .foregroundStyle(Theme.secondary)
            .multilineTextAlignment(.center)
            .frame(maxWidth: 440)
            .fixedSize(horizontal: false, vertical: true)
    }
}

/// The last dictation, editable, with what the model heard beside it on request.
private struct DraftArea: View {
    @Bindable var model: AppModel
    @Environment(\.stage) private var stage
    @State private var showsHeard = false

    private var differs: Bool { !model.original.isEmpty && model.original != model.draft }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 12) {
                TextEditor(text: $model.draft)
                    .font(Theme.body)
                    .lineSpacing(4)
                    .scrollContentBackground(.hidden)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 12)
                    .fieldSurface()
                    .accessibilityLabel("Last dictation")
                if showsHeard, differs {
                    HeardPane(text: model.original)
                }
            }
            HStack(spacing: 16) {
                Text(TextStats.wordLabel(model.draft))
                    .monospacedDigit()
                    .font(Theme.detail)
                    .foregroundStyle(Theme.secondary)
                if differs {
                    Toggle("Show what was heard", isOn: $showsHeard)
                        .toggleStyle(.checkbox)
                        .font(Theme.detail)
                }
                Spacer(minLength: 8)
                CopyButton(model: model, text: model.draft, isProminent: false)
                    .keyboardShortcut("c", modifiers: [.command, .shift])
                    .controlSize(.large)
            }
        }
        .onAppear { if stage.showsHeard { showsHeard = true } }
    }
}

private struct HeardPane: View {
    let text: String

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("What Sona heard")
                .font(.system(size: 13, weight: .semibold))
                .foregroundStyle(Theme.secondary)
                .accessibilityAddTraits(.isHeader)
            ScrollView {
                Text(text)
                    .lineSpacing(4)
                    .foregroundStyle(Theme.text)
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
        .padding(14)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .background(Theme.panel, in: .rect(cornerRadius: 10))
    }
}
