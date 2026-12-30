import AppKit
import SwiftUI

/// What Sona is built on, with the licence texts that come inside the app.
private struct Licence: Identifiable {
    let name: String
    let detail: String
    let licence: String
    /// The name of the text file inside the app.
    var file: String?
    var page: String?

    var id: String { name }

    var text: String? {
        guard let file, let url = Bundle.main.url(forResource: file, withExtension: "txt") else { return nil }
        return try? String(contentsOf: url, encoding: .utf8)
    }

    static let all = [
        Licence(
            name: "NVIDIA Parakeet TDT 0.6B v3", detail: "Speech model by NVIDIA, Core ML version by Fluid Inference",
            licence: "CC-BY-4.0", page: "https://huggingface.co/FluidInference/parakeet-tdt-0.6b-v3-coreml"),
        Licence(
            name: "Whisper", detail: "Speech models by OpenAI", licence: "MIT", file: "Whisper",
            page: "https://github.com/openai/whisper"),
        Licence(name: "FluidAudio", detail: "Runs Parakeet, by Fluid Inference", licence: "Apache-2.0", file: "FluidAudio"),
        Licence(name: "fastcluster", detail: "Part of FluidAudio", licence: "BSD-2-Clause", file: "fastcluster"),
        Licence(name: "whisper.cpp", detail: "Runs Whisper, by the ggml authors", licence: "MIT", file: "whisper.cpp")
    ]
}

struct LicenceSection: View {
    var body: some View {
        Section("Licences") {
            ForEach(Licence.all) { LicenceRow(licence: $0) }
        }
    }
}

private struct LicenceRow: View {
    let licence: Licence
    @State private var isReading = false

    var body: some View {
        LabeledContent {
            HStack(spacing: 10) {
                Text(licence.licence)
                button.tint(Theme.accent)
            }
        } label: {
            Text(licence.name)
            Text(licence.detail)
        }
    }

    @ViewBuilder
    private var button: some View {
        if let text = licence.text {
            Button("Read") { isReading = true }
                .accessibilityLabel("Read the licence of \(licence.name)")
                .sheet(isPresented: $isReading) { LicenceText(name: licence.name, text: text) }
        } else if let page = licence.page, let url = URL(string: page) {
            Button("Web Page") { NSWorkspace.shared.open(url) }
                .accessibilityLabel("Web page of \(licence.name)")
        }
    }
}

private struct LicenceText: View {
    let name: String
    let text: String
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(name)
                .font(Theme.heading)
                .accessibilityAddTraits(.isHeader)
            ScrollView {
                Text(text)
                    .font(Theme.detail)
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
            HStack {
                Spacer()
                Button("Done") { dismiss() }
                    .prominent()
                    .keyboardShortcut(.defaultAction)
            }
        }
        .padding(20)
        .frame(width: 560, height: 420)
    }
}
