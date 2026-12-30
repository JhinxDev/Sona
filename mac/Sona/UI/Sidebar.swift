import SonaCore
import SwiftUI

struct Sidebar: View {
    let model: AppModel

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Text("Sona")
                .font(Theme.heading)
                .foregroundStyle(Theme.text)
                .padding(.horizontal, 18)
                .padding(.top, 4)
                .padding(.bottom, 6)
            List(selection: selection) {
                ForEach(AppModel.Page.allCases, id: \.self) { page in
                    Label(page.title, systemImage: page.symbol)
                        .font(Theme.body)
                        .padding(.vertical, 2)
                        .tag(page)
                }
            }
            .listStyle(.sidebar)
            .scrollContentBackground(.hidden)
            Rectangle()
                .fill(Theme.line)
                .frame(height: 1)
            SidebarStatus(model: model)
        }
        .background(Theme.panel)
    }

    private var selection: Binding<AppModel.Page?> {
        Binding(get: { model.page }, set: { if let page = $0 { model.page = page } })
    }
}

/// Whether Sona can listen right now, and how to start it.
private struct SidebarStatus: View {
    let model: AppModel
    @Environment(\.stage) private var stage

    var body: some View {
        VStack(alignment: .leading, spacing: 2) {
            Button { model.page = .models } label: { modelLine }
            Button { model.page = .settings } label: { shortcutLine }
        }
        .buttonStyle(.plain)
        .padding(.horizontal, 10)
        .padding(.vertical, 10)
    }

    private var modelLine: some View {
        row {
            switch model.modelState(model.activeModel.id, stage) {
            case .installed:
                StatusLine(text: "Speech model ready", symbol: "checkmark.circle.fill", color: Theme.success)
            case .downloading(let part):
                StatusLine(
                    text: "Downloading model, \(part.formatted(.percent.precision(.fractionLength(0))))",
                    symbol: "arrow.down.circle", color: Theme.accent)
            case .preparing:
                StatusLine(text: "Preparing the model", symbol: "hourglass", color: Theme.accent)
            case .failed:
                StatusLine(text: "Model download failed", symbol: "exclamationmark.triangle.fill", color: Theme.warning)
            case .notInstalled:
                StatusLine(text: "No speech model yet", symbol: "exclamationmark.triangle.fill", color: Theme.warning)
            }
        }
    }

    private var shortcutLine: some View {
        row {
            if let key = model.workingShortcut(stage) {
                let limited = key != model.preferences.shortcut
                StatusLine(
                    text: model.preferences.shortcutMode == .hold ? "Hold \(key.keyLabel)" : "Press \(key.keyLabel)",
                    symbol: limited ? "exclamationmark.circle" : "keyboard",
                    color: limited ? Theme.warning : Theme.accent)
            } else {
                StatusLine(text: "Shortcut not available", symbol: "exclamationmark.circle", color: Theme.warning)
            }
        }
    }

    private func row(@ViewBuilder _ content: () -> some View) -> some View {
        content()
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.horizontal, 8)
            .padding(.vertical, 5)
            .contentShape(.rect)
    }
}
