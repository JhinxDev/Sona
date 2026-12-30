import SonaCore
import SwiftUI

struct ModelsView: View {
    let model: AppModel
    @State private var removing: SpeechModel? = nil

    private var others: [SpeechModel] { model.models.available.filter { $0.id != model.activeModel.id } }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 20) {
                PageHeader(title: "Models", detail: "A model turns your voice into text, on this Mac.")
                FeaturedModel(model: model, speech: model.activeModel, removing: $removing)
                VStack(alignment: .leading, spacing: 0) {
                    Text("Other models")
                        .font(Theme.heading)
                        .foregroundStyle(Theme.text)
                        .padding(.bottom, 8)
                        .accessibilityAddTraits(.isHeader)
                    ForEach(others) { speech in
                        VStack(spacing: 0) {
                            Divider()
                            ModelRow(model: model, speech: speech, removing: $removing)
                        }
                    }
                }
                Text("Models come from Hugging Face, only when you press Download. Their licences are listed in Settings.")
                    .font(Theme.small)
                    .foregroundStyle(Theme.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            .padding(.horizontal, 20)
            .padding(.bottom, 24)
        }
        .confirmationDialog("Remove this model?", isPresented: isAsking, presenting: removing) { speech in
            Button("Remove", role: .destructive) { Task { await model.removeModel(speech.id) } }
            Button("Cancel", role: .cancel) {}
        } message: { speech in
            Text("\(speech.name) is deleted from this Mac. You can download it again (\(speech.size)).")
        }
    }

    private var isAsking: Binding<Bool> {
        Binding(get: { removing != nil }, set: { if !$0 { removing = nil } })
    }
}

/// The model that matters most here: the one in use, or the recommended one in the guided setup.
struct FeaturedModel: View {
    let model: AppModel
    let speech: SpeechModel
    var removing: Binding<SpeechModel?>?
    @Environment(\.stage) private var stage

    var body: some View {
        let state = model.modelState(speech.id, stage)
        VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .firstTextBaseline, spacing: 12) {
                Text(speech.name)
                    .font(.system(size: 18, weight: .semibold))
                    .foregroundStyle(Theme.text)
                    .accessibilityAddTraits(.isHeader)
                Spacer(minLength: 8)
                if state == .installed, model.activeModel.id == speech.id {
                    StatusLine(text: "In use", symbol: "checkmark.circle.fill", color: Theme.success)
                }
            }
            Text(speech.summary)
                .foregroundStyle(Theme.text)
                .fixedSize(horizontal: false, vertical: true)
            Text("\(speech.languages), \(speech.size)")
                .monospacedDigit()
                .font(Theme.detail)
                .foregroundStyle(Theme.secondary)
            ModelProgress(state: state)
            ModelActions(model: model, speech: speech, removing: removing, isFeatured: true)
        }
        .padding(16)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Theme.panel, in: .rect(cornerRadius: 12))
    }
}

struct ModelRow: View {
    let model: AppModel
    let speech: SpeechModel
    var removing: Binding<SpeechModel?>?
    @Environment(\.stage) private var stage

    var body: some View {
        let state = model.modelState(speech.id, stage)
        HStack(alignment: .top, spacing: 16) {
            VStack(alignment: .leading, spacing: 4) {
                Text(speech.name)
                    .font(Theme.heading)
                    .foregroundStyle(Theme.text)
                Text(speech.summary)
                    .font(Theme.detail)
                    .foregroundStyle(Theme.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                Text(facts(state))
                    .monospacedDigit()
                    .font(Theme.small)
                    .foregroundStyle(Theme.secondary)
                ModelProgress(state: state)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            ModelActions(model: model, speech: speech, removing: removing, isFeatured: false)
        }
        .padding(.vertical, 12)
    }

    private func facts(_ state: ModelLibrary.State) -> String {
        let facts = "\(speech.languages), \(speech.size)"
        return state == .installed ? "\(facts), downloaded" : facts
    }
}

/// Download progress, or the reason a download failed.
private struct ModelProgress: View {
    let state: ModelLibrary.State

    var body: some View {
        switch state {
        case .downloading(let part):
            VStack(alignment: .leading, spacing: 4) {
                ProgressView(value: min(1, max(0, part)))
                    .tint(Theme.accent)
                    .accessibilityLabel("Download")
                Text("Downloading, \(part.formatted(.percent.precision(.fractionLength(0))))")
                    .monospacedDigit()
                    .font(Theme.small)
                    .foregroundStyle(Theme.secondary)
            }
            .frame(maxWidth: 360)
        case .preparing:
            VStack(alignment: .leading, spacing: 4) {
                ProgressView()
                    .progressViewStyle(.linear)
                    .tint(Theme.accent)
                    .accessibilityLabel("Preparing")
                Text("Getting it ready for this Mac. This can take a few minutes.")
                    .font(Theme.small)
                    .foregroundStyle(Theme.secondary)
            }
            .frame(maxWidth: 360)
        case .failed(let reason):
            StatusLine(text: reason, symbol: "exclamationmark.triangle.fill", color: Theme.warning)
        case .installed, .notInstalled:
            EmptyView()
        }
    }
}

private struct ModelActions: View {
    let model: AppModel
    let speech: SpeechModel
    let removing: Binding<SpeechModel?>?
    let isFeatured: Bool
    @Environment(\.stage) private var stage

    var body: some View {
        switch model.modelState(speech.id, stage) {
        case .notInstalled:
            download("Download")
        case .failed:
            download("Try Again")
        case .downloading, .preparing:
            Button("Cancel") { model.models.cancel() }
                .accessibilityLabel("Cancel the download of \(speech.name)")
        case .installed:
            HStack(spacing: 8) {
                if model.activeModel.id != speech.id {
                    Button("Use This Model") { model.useModel(speech.id) }
                        .accessibilityLabel("Use \(speech.name)")
                }
                if let removing {
                    if isFeatured {
                        Button("Remove…") { removing.wrappedValue = speech }
                    } else {
                        Menu {
                            Button("Remove…", role: .destructive) { removing.wrappedValue = speech }
                        } label: {
                            Image(systemName: "ellipsis.circle")
                        }
                        .menuStyle(.button)
                        .buttonStyle(.borderless)
                        .menuIndicator(.hidden)
                        .fixedSize()
                        .accessibilityLabel("More for \(speech.name)")
                    }
                }
            }
        }
    }

    private func download(_ title: String) -> some View {
        let waiting = model.isDownloading(stage)
        return Button(title) { model.models.install(speech.id) }
            .prominent(isFeatured)
            .disabled(waiting)
            .help(waiting ? "Another model is downloading." : "Download \(speech.size)")
            .accessibilityLabel("\(title) \(speech.name)")
    }
}
