import CoreML
import FluidAudio
import Foundation

/// NVIDIA Parakeet TDT 0.6B v3 through FluidAudio. Needs Apple silicon.
public actor ParakeetEngine: SpeechEngine {
    public enum InstallStep: Sendable, Equatable {
        case downloading(Double)
        case preparing
    }

    /// FluidAudio expects the folder to carry this name.
    public static let folderName = "parakeet-tdt-0.6b-v3"

    private let folder: URL
    private let processorOnly: Bool
    private var manager: AsrManager?

    /// `processorOnly` avoids the Neural Engine, which virtual Macs do not have.
    public init(modelsDirectory: URL, processorOnly: Bool = false) {
        folder = modelsDirectory.appendingPathComponent(Self.folderName, isDirectory: true)
        self.processorOnly = processorOnly
    }

    public static func isInstalled(in modelsDirectory: URL) -> Bool {
        AsrModels.modelsExist(at: modelsDirectory.appendingPathComponent(folderName, isDirectory: true), version: .v3)
    }

    /// Downloads what is missing, then opens the model once: macOS compiles it for this Mac on first use.
    public func install(progress: @escaping @Sendable (InstallStep) -> Void) async throws {
        let models = try await AsrModels.downloadAndLoad(
            to: folder, configuration: Self.configuration(processorOnly: processorOnly), version: .v3
        ) { step in
            if case .downloading = step.phase {
                progress(.downloading(step.fractionCompleted))
            } else {
                progress(.preparing)
            }
        }
        try await use(models)
    }

    public func load() async throws {
        guard manager == nil else { return }
        guard AsrModels.modelsExist(at: folder, version: .v3) else { throw SpeechEngineError.modelMissing }
        // Not `AsrModels.load`: that one deletes a file it cannot open and downloads it again without asking.
        do {
            let models = try AsrModels.loadLocal(
                from: folder, version: .v3, configuration: Self.configuration(processorOnly: processorOnly))
            try await use(models)
        } catch {
            NSLog("Sona: Parakeet did not open: %@", error.localizedDescription)
            throw SpeechEngineError.modelUnreadable
        }
    }

    public func unload() async {
        manager = nil
    }

    public func transcribe(_ samples: [Float], language: String?) async throws -> String {
        try await load()
        guard let manager else { throw SpeechEngineError.modelUnreadable }
        var state = TdtDecoderState.make(decoderLayers: await manager.decoderLayerCount)
        let result = try await manager.transcribe(
            SpeechAudio.padded(samples), decoderState: &state,
            language: language.flatMap { Language(rawValue: $0) })
        return result.text.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// A new object each time: `MLModelConfiguration` may not be shared between threads.
    private static func configuration(processorOnly: Bool) -> sending MLModelConfiguration? {
        guard processorOnly else { return nil }
        let configuration = MLModelConfiguration()
        configuration.computeUnits = .cpuOnly
        return configuration
    }

    private func use(_ models: AsrModels) async throws {
        let next = AsrManager(config: .default)
        try await next.loadModels(models)
        manager = next
    }
}
