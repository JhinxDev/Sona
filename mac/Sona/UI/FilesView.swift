import AppKit
import SonaCore
import SonaSpeech
import SwiftUI
import UniformTypeIdentifiers

struct FilesView: View {
    let model: AppModel
    @Environment(\.stage) private var stage
    @State private var isChoosing = false
    @State private var isTargeted = false
    @State private var wrongType: String? = nil

    var body: some View {
        let file = model.fileState(stage)
        VStack(alignment: .leading, spacing: 14) {
            PageHeader(
                title: "Transcribe File",
                detail: "Turn a recording or a video into text. The file stays on this Mac.")
            if let wrongType {
                StatusLine(text: wrongType, symbol: "exclamationmark.triangle.fill", color: Theme.warning)
            }
            content(file)
        }
        .padding(.horizontal, 20)
        .padding(.bottom, 20)
        .dropDestination(for: URL.self) { urls, _ in
            guard let url = urls.first, !file.isReading else { return false }
            start(url)
            return true
        } isTargeted: { isTargeted = $0 }
        .fileImporter(isPresented: $isChoosing, allowedContentTypes: [.audio, .movie]) { result in
            if case .success(let url) = result { start(url) }
        }
    }

    @ViewBuilder
    private func content(_ file: Stage.File) -> some View {
        if file.isReading {
            FileProgress(model: model, name: file.name ?? "")
        } else if let name = file.name, file.error == nil {
            FileResult(model: model, name: name, text: file.text) { isChoosing = true }
        } else {
            DropZone(model: model, isTargeted: isTargeted, error: file.error) { isChoosing = true }
        }
    }

    private func start(_ url: URL) {
        guard let type = UTType(filenameExtension: url.pathExtension), type.conforms(to: .audiovisualContent) else {
            wrongType = "“\(url.lastPathComponent)” is not an audio or video file."
            return
        }
        wrongType = nil
        model.transcribe(file: url)
    }
}

private struct DropZone: View {
    let model: AppModel
    let isTargeted: Bool
    let error: String?
    let choose: @MainActor () -> Void
    @Environment(\.stage) private var stage

    var body: some View {
        VStack(spacing: 12) {
            Image(systemName: "waveform")
                .font(.system(size: 40))
                .foregroundStyle(Theme.accent)
                .accessibilityHidden(true)
            Text(isTargeted ? "Let go to start" : "Drop an audio or video file here")
                .font(Theme.title)
                .foregroundStyle(Theme.text)
                .multilineTextAlignment(.center)
            Text("Up to \(AudioFile.maximumMinutes / 60) hours long.")
                .foregroundStyle(Theme.secondary)
            if let error {
                StatusLine(text: error, symbol: "exclamationmark.triangle.fill", color: Theme.warning)
            }
            if model.isSpeechReady(stage) {
                Button("Choose File…", action: choose)
                    .prominent()
                    .controlSize(.large)
                    .keyboardShortcut("o")
            } else {
                Text("A speech model is needed first.")
                    .foregroundStyle(Theme.secondary)
                Button("Get a Speech Model") { model.page = .models }
                    .prominent()
                    .controlSize(.large)
            }
        }
        .padding(24)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(isTargeted ? Theme.accent.opacity(0.1) : Color.clear, in: .rect(cornerRadius: 14))
        .overlay {
            RoundedRectangle(cornerRadius: 14)
                .strokeBorder(
                    isTargeted ? Theme.accent : Theme.line,
                    style: StrokeStyle(lineWidth: isTargeted ? 2 : 1.5, dash: [7, 6]))
        }
    }
}

private struct FileProgress: View {
    let model: AppModel
    let name: String

    var body: some View {
        VStack(spacing: 14) {
            Image(systemName: "waveform")
                .font(.system(size: 40))
                .foregroundStyle(Theme.accent)
                .accessibilityHidden(true)
            Text(name)
                .font(Theme.heading)
                .foregroundStyle(Theme.text)
                .lineLimit(1)
                .truncationMode(.middle)
                .help(name)
            ProgressView()
                .progressViewStyle(.linear)
                .tint(Theme.accent)
                .frame(maxWidth: 320)
                .accessibilityLabel("Writing the text")
            Text("Writing the text. A long recording can take a few minutes.")
                .foregroundStyle(Theme.secondary)
                .multilineTextAlignment(.center)
            Button("Cancel") { model.cancelFile() }
                .keyboardShortcut(.cancelAction)
        }
        .padding(24)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

private struct FileResult: View {
    let model: AppModel
    let name: String
    let text: String
    let chooseAnother: @MainActor () -> Void
    /// The user may correct the text before copying or saving it.
    @State private var edited = ""

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .firstTextBaseline, spacing: 12) {
                Text(name)
                    .font(Theme.heading)
                    .foregroundStyle(Theme.text)
                    .lineLimit(1)
                    .truncationMode(.middle)
                    .help(name)
                Spacer(minLength: 8)
                Text(TextStats.wordLabel(edited))
                    .monospacedDigit()
                    .font(Theme.detail)
                    .foregroundStyle(Theme.secondary)
                    .fixedSize()
            }
            if text.isEmpty {
                Text("No speech was found in this file.")
                    .foregroundStyle(Theme.secondary)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                    .fieldSurface()
            } else {
                TextEditor(text: $edited)
                    .font(Theme.body)
                    .lineSpacing(4)
                    .scrollContentBackground(.hidden)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 12)
                    .fieldSurface()
                    .accessibilityLabel("Text of the file")
            }
            HStack(spacing: 8) {
                if !text.isEmpty {
                    CopyButton(model: model, text: edited, isProminent: true)
                    Button("Save as Text…", action: save)
                        .keyboardShortcut("s")
                }
                Spacer(minLength: 8)
                Button("Choose Another File…", action: chooseAnother)
                    .keyboardShortcut("o")
            }
        }
        .onChange(of: text, initial: true) { _, latest in edited = latest }
    }

    private func save() {
        let panel = NSSavePanel()
        panel.allowedContentTypes = [.plainText]
        panel.nameFieldStringValue = (name as NSString).deletingPathExtension + ".txt"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        do {
            try edited.write(to: url, atomically: true, encoding: .utf8)
        } catch {
            model.notice = "The text could not be saved. \(error.localizedDescription)"
        }
    }
}
