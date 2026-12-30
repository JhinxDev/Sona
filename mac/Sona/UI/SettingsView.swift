import AppKit
import SonaCore
import SwiftUI

struct SettingsView: View {
    let model: AppModel

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            PageHeader(title: "Settings", detail: "Changes are saved as you make them.")
                .padding(.horizontal, 20)
                .padding(.bottom, 12)
            Rectangle()
                .fill(Theme.line)
                .frame(height: 1)
            Form {
                ShortcutSettings(model: model)
                MicrophoneSettings(model: model)
                TextSettings(model: model)
                PasteSettings(model: model)
                GeneralSettings(model: model)
                UpdateSettings(model: model)
                AboutSettings(model: model)
            }
            .formStyle(.grouped)
            .scrollContentBackground(.hidden)
            .tint(Theme.filled)
        }
        .onAppear { model.refreshMicrophones() }
    }
}

private struct ShortcutSettings: View {
    @Bindable var model: AppModel

    var body: some View {
        Section("Shortcut") {
            Picker("Key", selection: $model.preferences.shortcut) {
                ForEach(ShortcutKey.allCases, id: \.self) { key in
                    Text(key.name).tag(key)
                }
            }
            Picker("How it works", selection: $model.preferences.shortcutMode) {
                ForEach(ShortcutMode.allCases, id: \.self) { mode in
                    Text(mode.name).tag(mode)
                }
            }
            if model.preferences.shortcut != .controlShiftSpace {
                ControlAccess(model: model)
            }
            if model.preferences.shortcut == .fn {
                Text("If Fn also opens something else, set “Press 🌐 key to” to “Do Nothing” in Keyboard settings.")
                    .font(Theme.small)
                    .foregroundStyle(Theme.secondary)
            }
        }
    }
}

private struct MicrophoneSettings: View {
    @Bindable var model: AppModel
    @Environment(\.stage) private var stage

    var body: some View {
        Section("Microphone") {
            Picker("Use", selection: $model.preferences.microphoneID) {
                Text("System default").tag(String?.none)
                ForEach(model.microphones) { microphone in
                    Text(microphone.name).tag(String?.some(microphone.id))
                }
                if let id = model.preferences.microphoneID, !model.microphones.contains(where: { $0.id == id }) {
                    Text("Chosen microphone (not connected)").tag(String?.some(id))
                }
            }
            switch model.microphoneAccess(stage) {
            case .granted:
                EmptyView()
            case .notAsked:
                LabeledContent {
                    Button("Allow Microphone") { Task { _ = await model.permissions.requestMicrophone() } }
                        .tint(Theme.accent)
                } label: {
                    Text("Sona has not asked to use the microphone yet.")
                }
            case .denied:
                LabeledContent {
                    Button("Open System Settings") { model.permissions.openMicrophoneSettings() }
                        .tint(Theme.accent)
                } label: {
                    StatusLine(
                        text: "The microphone is turned off for Sona.",
                        symbol: "exclamationmark.triangle.fill", color: Theme.warning)
                }
            }
        }
    }
}

private struct TextSettings: View {
    @Bindable var model: AppModel

    var body: some View {
        Section("Language") {
            Picker("I speak", selection: $model.preferences.language) {
                ForEach(SpeechLanguage.all) { language in
                    Text(language.name).tag(language.code)
                }
            }
        }
        Section("Text style") {
            ForEach(DraftStyle.allCases, id: \.self) { style in
                StyleChoice(model: model, style: style)
            }
        }
    }
}

/// One text style as a radio button with its example.
private struct StyleChoice: View {
    let model: AppModel
    let style: DraftStyle

    var body: some View {
        let isChosen = model.preferences.style == style
        Button {
            model.preferences.style = style
        } label: {
            HStack(alignment: .firstTextBaseline, spacing: 10) {
                Image(systemName: isChosen ? "largecircle.fill.circle" : "circle")
                    .foregroundStyle(isChosen ? Theme.accent : Theme.secondary)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 2) {
                    Text(style.name)
                        .foregroundStyle(Theme.text)
                    Text(style.example)
                        .font(Theme.small)
                        .foregroundStyle(Theme.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: 0)
            }
            .contentShape(.rect)
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(isChosen ? .isSelected : [])
    }
}

private struct PasteSettings: View {
    @Bindable var model: AppModel

    var body: some View {
        Section("Where your words go") {
            Toggle(isOn: $model.preferences.autoPaste) {
                Text("Paste automatically")
                Text("When off, your words wait on the clipboard for Command+V.")
            }
            Toggle(isOn: $model.preferences.restoreClipboard) {
                Text("Put the old clipboard back")
                Text(Paster.canReadClipboard
                    ? "After pasting, what you had copied before returns."
                    : "macOS would ask each time, so your words stay on the clipboard instead.")
            }
            .disabled(!model.preferences.autoPaste)
            // The other shortcuts show this permission above.
            if model.preferences.autoPaste, model.preferences.shortcut == .controlShiftSpace {
                ControlAccess(model: model)
            }
        }
    }
}

private struct GeneralSettings: View {
    @Bindable var model: AppModel

    private var idleChoices: [Int] {
        let usual = [2, 5, 10, 30, 60, 0]
        let chosen = model.preferences.modelIdleMinutes
        return usual.contains(chosen) ? usual : [chosen] + usual
    }

    var body: some View {
        Section("General") {
            Toggle("Play quiet sounds", isOn: $model.preferences.soundEffects)
            Toggle(isOn: $model.preferences.keepHistory) {
                Text("Keep history")
                Text("Up to 200 dictations, as text only, on this Mac.")
            }
            Toggle("Open Sona when I log in", isOn: opensAtLogin)
            Picker(selection: $model.preferences.modelIdleMinutes) {
                ForEach(idleChoices, id: \.self) { minutes in
                    Text(label(minutes)).tag(minutes)
                }
            } label: {
                Text("Free memory after")
                Text("The model loads again when you speak.")
            }
            Picker("Appearance", selection: $model.preferences.appearance) {
                ForEach(AppearanceChoice.allCases, id: \.self) { choice in
                    Text(choice.name).tag(choice)
                }
            }
            .pickerStyle(.segmented)
        }
    }

    private var opensAtLogin: Binding<Bool> {
        Binding(get: { model.opensAtLogin }, set: { model.setOpensAtLogin($0) })
    }

    private func label(_ minutes: Int) -> String {
        switch minutes {
        case 0: "Never"
        case 1: "1 minute"
        case 60: "1 hour"
        default: "\(minutes) minutes"
        }
    }
}

private struct UpdateSettings: View {
    @Bindable var model: AppModel
    @Environment(\.stage) private var stage

    var body: some View {
        let update = stage.update ?? model.update
        Section("Updates") {
            Toggle(isOn: $model.preferences.checkForUpdates) {
                Text("Check for updates when Sona starts")
                Text("Asks GitHub for the newest version. Sends nothing about you.")
            }
            LabeledContent {
                HStack(spacing: 8) {
                    if case .available(_, let page) = update {
                        Button("Open Download Page") { NSWorkspace.shared.open(page) }
                            .prominent()
                    }
                    Button("Check Now") { model.checkForUpdate() }
                        .disabled(update == .checking)
                }
                .tint(Theme.accent)
            } label: {
                Text("Sona \(model.version)")
                    .monospacedDigit()
                Text(message(update))
            }
        }
    }

    private func message(_ update: UpdateChecker.Status) -> String {
        switch update {
        case .unknown: "Not checked yet."
        case .checking: "Checking…"
        case .current: "You have the newest version."
        case .available(let version, _): "Version \(version) is available."
        case .failed: "Sona could not check. Try again when you are online."
        }
    }
}

private struct AboutSettings: View {
    let model: AppModel

    private var toolPath: String {
        Bundle.main.bundleURL.appendingPathComponent("Contents/Helpers/sona").path(percentEncoded: false)
    }

    var body: some View {
        LicenceSection()
        Section("Command line and AI agents") {
            LabeledContent {
                Button("Copy Path") { model.copyToClipboard(toolPath) }
                    .tint(Theme.accent)
            } label: {
                Text("The sona command")
                Text(toolPath)
                    .lineLimit(1)
                    .truncationMode(.middle)
                    .textSelection(.enabled)
            }
        }
        Section {
            LabeledContent("Guided setup") {
                Button("Run Setup Again") { model.preferences.onboardingDone = false }
                    .tint(Theme.accent)
            }
        }
    }
}
