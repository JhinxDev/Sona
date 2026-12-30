import Foundation
import whisper

/// OpenAI Whisper through whisper.cpp. Works on Apple silicon and Intel.
public final class WhisperEngine: SpeechEngine, @unchecked Sendable {
    // Every use of `context` happens on this queue: whisper.cpp allows one call at a time.
    private let queue = DispatchQueue(label: "dev.jhinx.sona.whisper", qos: .userInitiated)
    private let model: URL
    private let useGPU: Bool
    private var context: OpaquePointer?

    /// Intel Macs run on the processor: whisper.cpp is not reliable on their graphics chips.
    public static var graphicsRecommended: Bool {
        #if arch(arm64)
        true
        #else
        false
        #endif
    }

    public init(model: URL, useGPU: Bool = WhisperEngine.graphicsRecommended) {
        self.model = model
        self.useGPU = useGPU
        whisper_log_set({ _, _, _ in }, nil)
    }

    deinit {
        if let context { whisper_free(context) }
    }

    public func load() async throws {
        try await run { try self.openIfNeeded() }
    }

    public func unload() async {
        try? await run {
            if let context = self.context { whisper_free(context) }
            self.context = nil
        }
    }

    public func transcribe(_ samples: [Float], language: String?) async throws -> String {
        let cancellation = CancellationFlag()
        return try await withTaskCancellationHandler {
            try await run {
                try self.openIfNeeded()
                return try self.recognise(SpeechAudio.padded(samples), language: language, cancellation: cancellation)
            }
        } onCancel: {
            cancellation.set()
        }
    }

    private func run<T: Sendable>(_ work: @escaping @Sendable () throws -> T) async throws -> T {
        try await withCheckedThrowingContinuation { continuation in
            queue.async { continuation.resume(with: Result(catching: work)) }
        }
    }

    private func openIfNeeded() throws {
        guard context == nil else { return }
        guard FileManager.default.fileExists(atPath: model.path) else { throw SpeechEngineError.modelMissing }
        var parameters = whisper_context_default_params()
        parameters.use_gpu = useGPU
        context = whisper_init_from_file_with_params(model.path, parameters)
        if context == nil { throw SpeechEngineError.modelUnreadable }
    }

    private func recognise(_ samples: [Float], language: String?, cancellation: CancellationFlag) throws -> String {
        guard let context else { throw SpeechEngineError.modelUnreadable }
        var parameters = whisper_full_default_params(WHISPER_SAMPLING_GREEDY)
        parameters.print_progress = false
        parameters.print_realtime = false
        parameters.print_timestamps = false
        parameters.print_special = false
        parameters.translate = false
        parameters.no_context = true
        parameters.suppress_blank = true
        parameters.suppress_nst = true
        parameters.n_threads = Int32(max(2, min(8, ProcessInfo.processInfo.activeProcessorCount - 1)))
        parameters.abort_callback = { data in
            guard let data else { return false }
            return Unmanaged<CancellationFlag>.fromOpaque(data).takeUnretainedValue().isSet
        }
        parameters.abort_callback_user_data = Unmanaged.passUnretained(cancellation).toOpaque()

        let status = (language ?? "auto").withCString { code in
            parameters.language = code
            return samples.withUnsafeBufferPointer { buffer in
                whisper_full(context, parameters, buffer.baseAddress, Int32(buffer.count))
            }
        }
        if cancellation.isSet { throw CancellationError() }
        guard status == 0 else { throw SpeechEngineError.transcriptionFailed }

        var text = ""
        for index in 0..<whisper_full_n_segments(context) {
            guard let raw = whisper_full_get_segment_text(context, index) else { continue }
            let segment = String(cString: raw)
            if !Self.isSoundLabel(segment) { text += segment }
        }
        return text.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// Whisper writes "[BLANK_AUDIO]" or "(music)" for sound without speech. Nobody dictated that.
    static func isSoundLabel(_ segment: String) -> Bool {
        let trimmed = segment.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let first = trimmed.first, let last = trimmed.last, trimmed.count > 2 else { return false }
        let inside = trimmed.dropFirst().dropLast()
        switch (first, last) {
        case ("[", "]"): return !inside.contains("]")
        case ("(", ")"): return !inside.contains(")")
        case ("*", "*"): return !inside.contains("*")
        case ("♪", "♪"): return true
        default: return false
        }
    }
}

final class CancellationFlag: @unchecked Sendable {
    private let lock = NSLock()
    private var value = false
    var isSet: Bool { lock.withLock { value } }
    func set() { lock.withLock { value = true } }
}
