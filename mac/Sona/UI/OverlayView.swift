import Accessibility
import SonaCore
import SwiftUI

/// The floating pill. It draws itself at the bottom of a clear 420 x 130 panel.
struct OverlayView: View {
    let model: AppModel
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        ZStack(alignment: .bottom) {
            Color.clear
            if model.phase != .idle {
                Pill(model: model, phase: model.phase)
                    .padding(.horizontal, 14)
                    .padding(.bottom, 14)
                    .transition(transition)
            }
        }
        .frame(width: 420, height: 130)
        .animation(.easeOut(duration: 0.18), value: model.phase)
        // The pill is dark over any background, in both appearances.
        .environment(\.colorScheme, .dark)
        .onChange(of: model.phase) { _, phase in announce(phase) }
    }

    /// With "Reduce motion" the pill only fades.
    private var transition: AnyTransition {
        reduceMotion ? .opacity : .opacity.combined(with: .offset(x: 0, y: 10))
    }

    private func announce(_ phase: AppModel.Phase) {
        let words: String? = switch phase {
        case .recording: "Sona is listening"
        case .transcribing: "Writing your words"
        case .finished(let outcome): outcome.headline
        case .idle, .starting: nil
        }
        if let words { AccessibilityNotification.Announcement(AttributedString(words)).post() }
    }
}

private enum PillColor {
    static let surface = Color(.sRGB, red: 0.075, green: 0.063, blue: 0.094, opacity: 0.98)
    static let secondary = Color.white.opacity(0.76)
    static let recording = Color(.sRGB, red: 1, green: 0.35, blue: 0.37, opacity: 1)
    static let success = Color(.sRGB, red: 0.49, green: 0.85, blue: 0.65, opacity: 1)
    static let warning = Color(.sRGB, red: 0.95, green: 0.76, blue: 0.42, opacity: 1)
    static let accent = Color(.sRGB, red: 0.77, green: 0.65, blue: 1, opacity: 1)
}

private struct Pill: View {
    let model: AppModel
    let phase: AppModel.Phase

    var body: some View {
        content
            .font(Theme.body)
            .foregroundStyle(.white)
            .padding(.horizontal, 16)
            .padding(.vertical, 11)
            .background(PillColor.surface, in: .rect(cornerRadius: 22))
            .overlay { RoundedRectangle(cornerRadius: 22).strokeBorder(.white.opacity(0.2)) }
            .shadow(color: .black.opacity(0.35), radius: 9, x: 0, y: 4)
    }

    @ViewBuilder
    private var content: some View {
        switch phase {
        case .idle: EmptyView()
        case .starting: PillBusy(text: "Starting the microphone…")
        case .recording(let handsFree): PillRecording(model: model, handsFree: handsFree)
        case .transcribing: PillBusy(text: "Writing your words…")
        case .finished(let outcome): PillResult(model: model, outcome: outcome)
        }
    }
}

private struct PillBusy: View {
    let text: String

    var body: some View {
        HStack(spacing: 10) {
            ProgressView()
                .controlSize(.small)
                .accessibilityHidden(true)
            Text(text)
        }
        .frame(minHeight: 22)
    }
}

private struct PillRecording: View {
    let model: AppModel
    let handsFree: Bool
    @Environment(\.stage) private var stage

    private var hint: String {
        let key = model.workingShortcut(stage)?.keyLabel
        if handsFree {
            if let key { return "Press \(key) to finish · Esc cancels" }
            return "Click stop to finish · Esc cancels"
        }
        if let key { return "Let go of \(key) to finish · Esc cancels" }
        return "Esc cancels"
    }

    var body: some View {
        VStack(spacing: 6) {
            HStack(spacing: 10) {
                Circle()
                    .fill(PillColor.recording)
                    .frame(width: 9, height: 9)
                    .accessibilityLabel("Listening")
                LevelBars(levels: model.levels, color: .white)
                Spacer(minLength: 8)
                RecordingClock(started: model.recordingStarted)
                    .font(Theme.detail)
                    .foregroundStyle(PillColor.secondary)
                Button {
                    model.toggleRecording()
                } label: {
                    Image(systemName: "stop.fill")
                }
                .buttonStyle(PillButtonStyle())
                .accessibilityLabel("Stop and insert")
                .help("Stop")
            }
            Text(hint)
                .font(Theme.small)
                .foregroundStyle(PillColor.secondary)
                .lineLimit(1)
                .frame(maxWidth: .infinity, alignment: .leading)
        }
        .frame(width: 320)
    }
}

private struct PillResult: View {
    let model: AppModel
    let outcome: AppModel.Outcome
    @Environment(\.stage) private var stage

    private var color: Color {
        switch outcome {
        case .pasted, .pastedClipboardLost, .kept: PillColor.success
        case .copied: PillColor.accent
        case .nothingHeard, .failed: PillColor.warning
        }
    }

    private var offersRetry: Bool {
        if case .failed = outcome { model.canTryAgain(stage) } else { false }
    }

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 10) {
            Image(systemName: outcome.symbol)
                .foregroundStyle(color)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 4) {
                Text(outcome.headline)
                    .fontWeight(.semibold)
                    .lineLimit(3)
                    .fixedSize(horizontal: false, vertical: true)
                if let reason = outcome.reason {
                    Text(reason)
                        .font(Theme.small)
                        .foregroundStyle(PillColor.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
                if offersRetry {
                    Button("Try Again") { model.retry() }
                        .buttonStyle(PillButtonStyle())
                }
            }
        }
        .frame(minHeight: 22)
    }
}

private struct PillButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        PillButton(configuration: configuration)
    }
}

private struct PillButton: View {
    let configuration: ButtonStyleConfiguration
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        configuration.label
            .font(.system(size: 13, weight: .semibold))
            .foregroundStyle(.white)
            .padding(.horizontal, 9)
            .frame(minWidth: 28, minHeight: 28)
            .background(.white.opacity(configuration.isPressed ? 0.3 : 0.17), in: .capsule)
            .contentShape(.capsule)
            .scaleEffect(configuration.isPressed && !reduceMotion ? 0.96 : 1)
            .animation(.easeOut(duration: 0.15), value: configuration.isPressed)
    }
}
