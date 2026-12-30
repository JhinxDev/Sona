// Transcribes one file from the terminal. Used by the automatic tests on GitHub's Macs.
//   sona-speech-check whisper <model.bin> <audio> [language]
//   sona-speech-check parakeet <models folder> <audio> [language]
import Foundation
import SonaSpeech

let arguments = CommandLine.arguments
guard arguments.count >= 4 else {
    FileHandle.standardError.write(Data("usage: sona-speech-check whisper|parakeet <model> <audio> [language]\n".utf8))
    exit(2)
}
let model = URL(fileURLWithPath: arguments[2])
let audio = URL(fileURLWithPath: arguments[3])
let language = arguments.count > 4 ? arguments[4] : nil

do {
    let samples = try await AudioFile.samples(from: audio)
    let engine: any SpeechEngine
    switch arguments[1] {
    case "whisper":
        engine = WhisperEngine(model: model, useGPU: false)
    case "parakeet":
        let parakeet = ParakeetEngine(modelsDirectory: model, processorOnly: true)
        try await parakeet.install { _ in }
        engine = parakeet
    default:
        exit(2)
    }
    try await engine.load()
    let start = Date()
    let text = try await engine.transcribe(samples, language: language)
    let seconds = Date().timeIntervalSince(start)
    let length = Double(samples.count) / Double(SpeechAudio.sampleRate)
    print(text)
    FileHandle.standardError.write(Data(String(format: "%.1f s of sound in %.1f s\n", length, seconds).utf8))
} catch {
    FileHandle.standardError.write(Data("failed: \(error.localizedDescription)\n".utf8))
    exit(1)
}
