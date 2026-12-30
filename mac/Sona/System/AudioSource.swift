import AppKit
@preconcurrency import AVFoundation
import SonaSpeech

/// Where a recording comes from: the microphone, or a file in the automatic tests.
protocol AudioSource: Sendable {
    /// Returns when sound is really arriving. `level` runs from 0 to 1.
    func start(
        deviceID: String?, level: @escaping @Sendable (Float) -> Void,
        interrupted: @escaping @Sendable () -> Void) async throws
    /// Ends the recording and returns everything heard, as 16 kHz mono.
    func stop() async -> [Float]
}

enum AudioSourceError: LocalizedError {
    case noMicrophone, microphoneSilent
    var errorDescription: String? {
        switch self {
        case .noMicrophone: "No microphone was found. Connect one or choose another in Settings."
        case .microphoneSilent: "The microphone did not start. Choose another one in Settings or reconnect it."
        }
    }
}

struct Microphone: Identifiable, Hashable, Sendable {
    let id: String
    let name: String

    static func all() -> [Microphone] {
        AVCaptureDevice.DiscoverySession(deviceTypes: [.microphone, .external], mediaType: .audio, position: .unspecified)
            .devices.map { Microphone(id: $0.uniqueID, name: $0.localizedName) }
    }
}

final class MicrophoneSource: NSObject, AudioSource, AVCaptureAudioDataOutputSampleBufferDelegate, @unchecked Sendable {
    /// Keeps the end of the last word when the key is released a little early.
    private static let tail = Duration.milliseconds(160)

    // Everything below is only touched on this queue. macOS delivers the sound on it as well.
    private let queue = DispatchQueue(label: "dev.jhinx.sona.microphone", qos: .userInteractive)
    private var session: AVCaptureSession?
    private var samples: [Float] = []
    private var rate = Double(SpeechAudio.sampleRate)
    private var level: (@Sendable (Float) -> Void)?
    private var firstSound: CheckedContinuation<Void, any Error>?
    private var observers: [any NSObjectProtocol] = []

    func start(
        deviceID: String?, level: @escaping @Sendable (Float) -> Void,
        interrupted: @escaping @Sendable () -> Void
    ) async throws {
        try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<Void, any Error>) in
            queue.async {
                self.close()
                self.samples = []
                self.level = level
                do {
                    let session = try self.open(deviceID: deviceID, interrupted: interrupted)
                    self.firstSound = continuation
                    session.startRunning()
                    self.queue.asyncAfter(deadline: .now() + 5) {
                        guard self.session === session, let waiting = self.firstSound else { return }
                        self.firstSound = nil
                        self.close()
                        waiting.resume(throwing: AudioSourceError.microphoneSilent)
                    }
                } catch {
                    continuation.resume(throwing: error)
                }
            }
        }
    }

    func stop() async -> [Float] {
        try? await Task.sleep(for: Self.tail)
        let (recorded, rate) = await withCheckedContinuation { continuation in
            queue.async {
                self.close()
                continuation.resume(returning: (self.samples, self.rate))
                self.samples = []
            }
        }
        return AudioConversion.resample(recorded, from: rate)
    }

    private func open(deviceID: String?, interrupted: @escaping @Sendable () -> Void) throws -> AVCaptureSession {
        let chosen = deviceID.flatMap { AVCaptureDevice(uniqueID: $0) }
        guard let device = chosen ?? AVCaptureDevice.default(for: .audio) else { throw AudioSourceError.noMicrophone }
        let session = AVCaptureSession()
        let input = try AVCaptureDeviceInput(device: device)
        let output = AVCaptureAudioDataOutput()
        output.audioSettings = AudioFile.pcmSettings
        output.setSampleBufferDelegate(self, queue: queue)
        guard session.canAddInput(input), session.canAddOutput(output) else { throw AudioSourceError.noMicrophone }
        session.addInput(input)
        session.addOutput(output)
        self.session = session

        let center = NotificationCenter.default
        observers = [
            center.addObserver(forName: AVCaptureSession.runtimeErrorNotification, object: session, queue: nil) { _ in
                interrupted()
            },
            center.addObserver(forName: AVCaptureDevice.wasDisconnectedNotification, object: device, queue: nil) { _ in
                interrupted()
            }
        ]
        return session
    }

    private func close() {
        observers.forEach(NotificationCenter.default.removeObserver)
        observers = []
        session?.stopRunning()
        session = nil
        level = nil
        firstSound?.resume(throwing: CancellationError())
        firstSound = nil
    }

    func captureOutput(
        _ output: AVCaptureOutput, didOutput sampleBuffer: CMSampleBuffer, from connection: AVCaptureConnection
    ) {
        guard session != nil else { return }
        if let format = sampleBuffer.formatDescription?.audioStreamBasicDescription { rate = format.mSampleRate }
        let heard = AudioFile.floats(in: sampleBuffer)
        guard !heard.isEmpty else { return }
        samples.append(contentsOf: heard)
        level?(AudioConversion.level(of: heard))
        firstSound?.resume()
        firstSound = nil
    }
}

/// Plays a file into Sona at normal speed, so the whole path can be tested without a person speaking.
actor FileSource: AudioSource {
    private let url: URL
    private var samples: [Float] = []
    private var started = Date()
    private var meter: Task<Void, Never>?

    init(url: URL) { self.url = url }

    func start(
        deviceID: String?, level: @escaping @Sendable (Float) -> Void,
        interrupted: @escaping @Sendable () -> Void
    ) async throws {
        samples = try await AudioFile.samples(from: url)
        started = Date()
        let samples = samples
        meter = Task {
            var position = 0
            while !Task.isCancelled, position < samples.count {
                let end = min(samples.count, position + SpeechAudio.sampleRate / 25)
                level(AudioConversion.level(of: Array(samples[position..<end])))
                position = end
                try? await Task.sleep(for: .milliseconds(40))
            }
        }
    }

    func stop() async -> [Float] {
        meter?.cancel()
        let heard = Int(Date().timeIntervalSince(started) * Double(SpeechAudio.sampleRate))
        return Array(samples.prefix(heard))
    }
}

enum AudioConversion {
    /// Loudness for the moving bars. Speech lands around the middle.
    static func level(of samples: [Float]) -> Float {
        guard !samples.isEmpty else { return 0 }
        let power = samples.reduce(Float(0)) { $0 + $1 * $1 } / Float(samples.count)
        let decibels = 10 * log10(max(power, 1e-9))
        return min(1, max(0, (decibels + 60) / 45))
    }

    /// True when nothing louder than a quiet room was recorded, for example with a muted microphone.
    static func isSilent(_ samples: [Float]) -> Bool {
        let window = SpeechAudio.sampleRate / 10
        var start = 0
        while start < samples.count {
            let end = min(samples.count, start + window)
            let power = samples[start..<end].reduce(Float(0)) { $0 + $1 * $1 } / Float(end - start)
            if power > 1.6e-6 { return false }
            start = end
        }
        return true
    }

    static func resample(_ samples: [Float], from rate: Double) -> [Float] {
        let target = Double(SpeechAudio.sampleRate)
        guard rate != target, rate > 0, !samples.isEmpty,
              let from = AVAudioFormat(commonFormat: .pcmFormatFloat32, sampleRate: rate, channels: 1, interleaved: false),
              let to = AVAudioFormat(commonFormat: .pcmFormatFloat32, sampleRate: target, channels: 1, interleaved: false),
              let converter = AVAudioConverter(from: from, to: to),
              let input = AVAudioPCMBuffer(pcmFormat: from, frameCapacity: AVAudioFrameCount(samples.count)),
              let output = AVAudioPCMBuffer(
                pcmFormat: to, frameCapacity: AVAudioFrameCount(Double(samples.count) * target / rate) + 1024)
        else { return samples }
        input.frameLength = AVAudioFrameCount(samples.count)
        samples.withUnsafeBufferPointer { input.floatChannelData![0].update(from: $0.baseAddress!, count: samples.count) }
        nonisolated(unsafe) var pending: AVAudioPCMBuffer? = input
        var failure: NSError?
        converter.convert(to: output, error: &failure) { _, status in
            defer { pending = nil }
            status.pointee = pending == nil ? .endOfStream : .haveData
            return pending
        }
        guard failure == nil, output.frameLength > 0 else { return samples }
        return Array(UnsafeBufferPointer(start: output.floatChannelData![0], count: Int(output.frameLength)))
    }
}
