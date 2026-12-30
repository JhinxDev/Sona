import AppKit
import SonaCore
import SwiftUI

struct PageHeader: View {
    let title: String
    let detail: String

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title)
                .font(Theme.title)
                .foregroundStyle(Theme.text)
                .accessibilityAddTraits(.isHeader)
            Text(detail)
                .font(Theme.detail)
                .foregroundStyle(Theme.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}

/// A key as it looks on the keyboard.
struct KeyCap: View {
    let key: ShortcutKey

    var body: some View {
        Text(key.keyLabel)
            .font(.system(size: 14, weight: .medium))
            .foregroundStyle(Theme.text)
            .padding(.horizontal, 12)
            .padding(.vertical, 7)
            .background(Theme.field, in: .rect(cornerRadius: 8))
            .overlay { RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.line, lineWidth: 1.5) }
            .accessibilityLabel(key.name)
    }
}

/// A state with its own shape and words, so it does not depend on colour.
struct StatusLine: View {
    let text: String
    let symbol: String
    let color: Color

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 7) {
            Image(systemName: symbol)
                .foregroundStyle(color)
                .accessibilityHidden(true)
            Text(text)
                .foregroundStyle(Theme.text)
                .fixedSize(horizontal: false, vertical: true)
        }
        .font(Theme.detail)
    }
}

/// The last moments of microphone loudness. The number of bars never changes.
struct LevelBars: View {
    let levels: [Float]
    let color: Color
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        HStack(alignment: .center, spacing: 3) {
            ForEach(0..<levels.count, id: \.self) { index in
                Capsule()
                    .fill(color)
                    .frame(width: 3, height: 3 + CGFloat(levels[index]) * 21)
            }
        }
        .frame(height: 24)
        .animation(reduceMotion ? nil : .linear(duration: 0.08), value: levels)
        .accessibilityHidden(true)
    }
}

/// The time since a recording began, in digits of equal width.
struct RecordingClock: View {
    let started: Date?

    var body: some View {
        TimelineView(.periodic(from: started ?? Date(), by: 1)) { context in
            Text(Wording.clock(started.map { context.date.timeIntervalSince($0) } ?? 0))
                .monospacedDigit()
        }
    }
}

struct CopyButton: View {
    let model: AppModel
    let text: String
    var isProminent = false
    @State private var copied = false

    var body: some View {
        Button {
            model.copyToClipboard(text)
            copied = true
        } label: {
            Label(copied ? "Copied" : "Copy", systemImage: copied ? "checkmark" : "doc.on.doc")
                .frame(minWidth: 70)
        }
        .prominent(isProminent)
        .onChange(of: text) { copied = false }
        .task(id: copied) {
            guard copied else { return }
            try? await Task.sleep(for: .seconds(1.5))
            copied = false
        }
    }
}

/// A problem at the top of the window, until the user dismisses it.
struct NoticeBar: View {
    let model: AppModel
    let message: String

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 10) {
            Image(systemName: "exclamationmark.triangle.fill")
                .foregroundStyle(Theme.warning)
                .accessibilityLabel("Problem")
            Text(message)
                .font(Theme.detail)
                .foregroundStyle(Theme.text)
                .textSelection(.enabled)
                .fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 8)
            Button("Dismiss") { model.notice = nil }
        }
        .padding(12)
        .background(Theme.warning.opacity(0.12), in: .rect(cornerRadius: 10))
        .overlay { RoundedRectangle(cornerRadius: 10).strokeBorder(Theme.warning.opacity(0.4)) }
        .padding(.horizontal, 20)
        .padding(.bottom, 8)
    }
}

/// The native search field, with its own clear button.
struct SearchField: NSViewRepresentable {
    @Binding var text: String
    let prompt: String
    /// Raise it to move the cursor into the field.
    var focusRequest = 0

    func makeNSView(context: Context) -> NSSearchField {
        let field = NSSearchField()
        field.placeholderString = prompt
        field.font = .systemFont(ofSize: 13)
        field.delegate = context.coordinator
        field.setAccessibilityLabel(prompt)
        return field
    }

    func updateNSView(_ field: NSSearchField, context: Context) {
        context.coordinator.text = $text
        if field.stringValue != text { field.stringValue = text }
        if context.coordinator.focusRequest != focusRequest {
            context.coordinator.focusRequest = focusRequest
            Task { field.window?.makeFirstResponder(field) }
        }
    }

    func makeCoordinator() -> Coordinator { Coordinator(text: $text) }

    @MainActor
    final class Coordinator: NSObject, NSSearchFieldDelegate {
        var text: Binding<String>
        var focusRequest = 0

        init(text: Binding<String>) { self.text = text }

        func controlTextDidChange(_ notification: Notification) {
            guard let field = notification.object as? NSSearchField else { return }
            text.wrappedValue = field.stringValue
        }
    }
}
