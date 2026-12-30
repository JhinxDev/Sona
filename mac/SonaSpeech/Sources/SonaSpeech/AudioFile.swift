@preconcurrency import AVFoundation
import Foundation

/// Reads the sound of an audio or video file as 16 kHz mono.
public enum AudioFile {
    public static let maximumMinutes = 180

    public static func samples(from url: URL) async throws -> [Float] {
        let asset = AVURLAsset(url: url)
        guard let track = try? await asset.loadTracks(withMediaType: .audio).first else {
            throw SpeechEngineError.unsupportedFile
        }
        let seconds = (try? await asset.load(.duration).seconds) ?? 0
        guard seconds <= Double(maximumMinutes * 60) else {
            throw SpeechEngineError.fileTooLong(minutes: maximumMinutes)
        }
        guard let reader = try? AVAssetReader(asset: asset) else { throw SpeechEngineError.unsupportedFile }
        let output = AVAssetReaderTrackOutput(track: track, outputSettings: pcmSettings)
        output.alwaysCopiesSampleData = false
        guard reader.canAdd(output) else { throw SpeechEngineError.unsupportedFile }
        reader.add(output)
        guard reader.startReading() else { throw SpeechEngineError.unsupportedFile }

        var samples: [Float] = []
        samples.reserveCapacity(Int(max(seconds, 1)) * SpeechAudio.sampleRate)
        while let buffer = output.copyNextSampleBuffer() {
            try Task.checkCancellation()
            samples.append(contentsOf: floats(in: buffer))
        }
        guard reader.status == .completed, !samples.isEmpty else { throw SpeechEngineError.unsupportedFile }
        return samples
    }

    /// 16 kHz, mono, 32-bit float: what both engines take.
    public static var pcmSettings: [String: Any] {
        [
            AVFormatIDKey: kAudioFormatLinearPCM,
            AVSampleRateKey: Double(SpeechAudio.sampleRate),
            AVNumberOfChannelsKey: 1,
            AVLinearPCMBitDepthKey: 32,
            AVLinearPCMIsFloatKey: true,
            AVLinearPCMIsBigEndianKey: false,
            AVLinearPCMIsNonInterleaved: false
        ]
    }

    public static func floats(in buffer: CMSampleBuffer) -> [Float] {
        guard let block = CMSampleBufferGetDataBuffer(buffer) else { return [] }
        let bytes = CMBlockBufferGetDataLength(block)
        let count = bytes / MemoryLayout<Float>.size
        guard count > 0 else { return [] }
        return [Float](unsafeUninitializedCapacity: count) { target, filled in
            let status = CMBlockBufferCopyDataBytes(
                block, atOffset: 0, dataLength: count * MemoryLayout<Float>.size,
                destination: target.baseAddress!)
            filled = status == kCMBlockBufferNoErr ? count : 0
        }
    }
}
