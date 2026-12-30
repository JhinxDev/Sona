import SonaCore
import SwiftUI

/// The permission that lets Sona type for the user: its state and the way to fix it.
struct ControlAccess: View {
    let model: AppModel
    var showsSteps = false
    @Environment(\.stage) private var stage

    var body: some View {
        let access = model.controlAccess(stage)
        VStack(alignment: .leading, spacing: 10) {
            state(access)
            if access != .granted {
                if showsSteps {
                    StepList(steps: Permissions.controlSteps)
                }
                Button("Open System Settings", action: openSettings)
                    .prominent(showsSteps)
                    .tint(Theme.accent)
                    .controlSize(showsSteps ? .large : .regular)
                if access == .missing {
                    Text("On the list already, after an update? Remove Sona with the minus button and add it again.")
                        .font(Theme.small)
                        .foregroundStyle(Theme.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    @ViewBuilder
    private func state(_ access: Permissions.Control) -> some View {
        switch access {
        case .granted:
            StatusLine(
                text: "Allowed: Sona can type for you (\(Permissions.controlName)).",
                symbol: "checkmark.circle.fill", color: Theme.success)
        case .missing:
            StatusLine(
                text: "Not allowed yet: \(Permissions.controlName). Until then your words wait on the clipboard.",
                symbol: "exclamationmark.circle", color: Theme.warning)
        case .limited:
            StatusLine(
                text: "Only some apps are allowed, so macOS drops the keys Sona presses and nothing arrives. "
                    + "Sona needs Override System Protections; the Choose Apps button is not enough.",
                symbol: "exclamationmark.triangle.fill", color: Theme.warning)
        }
    }

    private func openSettings() {
        model.permissions.requestControl()
        // From macOS 27.3 the request opens the page itself, but not when only some apps are allowed.
        if !Permissions.usesProtectionOverride || model.permissions.control == .limited {
            model.permissions.openControlSettings()
        }
    }
}

private struct StepList: View {
    let steps: [String]

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            ForEach(steps.indices, id: \.self) { index in
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    Text("\(index + 1).")
                        .monospacedDigit()
                        .foregroundStyle(Theme.secondary)
                        .frame(width: 18, alignment: .trailing)
                    Text(steps[index])
                        .foregroundStyle(Theme.text)
                        .fixedSize(horizontal: false, vertical: true)
                }
                .accessibilityElement(children: .combine)
            }
        }
        .font(Theme.detail)
    }
}
