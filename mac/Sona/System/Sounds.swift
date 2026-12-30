import AVFoundation
import Foundation

/// The same four quiet tones as Sona on Windows. A missing sound never stops a dictation.
@MainActor
final class Sounds {
    enum Cue: CaseIterable { case start, ready, kept }

    var enabled = true
    private var players: [Cue: AVAudioPlayer] = [:]

    func play(_ cue: Cue) {
        guard enabled else { return }
        let player = players[cue] ?? (try? AVAudioPlayer(data: Self.wave(cue)))
        players[cue] = player
        player?.currentTime = 0
        player?.play()
    }

    private static func wave(_ cue: Cue) -> Data {
        let rate = 24_000.0
        let duration = switch cue { case .start: 0.14; case .ready: 0.22; case .kept: 0.2 }
        let count = Int(duration * rate)
        var data = Data()
        func append<T: FixedWidthInteger>(_ value: T) { withUnsafeBytes(of: value.littleEndian) { data.append(contentsOf: $0) } }
        data.append(contentsOf: "RIFF".utf8); append(UInt32(36 + count * 2))
        data.append(contentsOf: "WAVEfmt ".utf8); append(UInt32(16)); append(UInt16(1)); append(UInt16(1))
        append(UInt32(rate)); append(UInt32(rate) * 2); append(UInt16(2)); append(UInt16(16))
        data.append(contentsOf: "data".utf8); append(UInt32(count * 2))
        for index in 0..<count {
            let time = Double(index) / rate
            let signal = switch cue {
            case .start: tone(time, 0, 0.14, 246.94)
            case .ready: 0.68 * tone(time, 0, 0.16, 196) + 0.6 * tone(time, 0.06, 0.16, 261.63)
            case .kept: 0.72 * tone(time, 0, 0.2, 196) + 0.28 * tone(time, 0.015, 0.185, 293.66)
            }
            append(Int16((max(-1, min(1, signal)) * 0.05 * Double(Int16.max)).rounded()))
        }
        return data
    }

    private static func tone(_ time: Double, _ start: Double, _ length: Double, _ frequency: Double) -> Double {
        let local = time - start
        guard local >= 0, local < length else { return 0 }
        func smooth(_ value: Double) -> Double { let x = max(0, min(1, value)); return x * x * (3 - 2 * x) }
        let envelope = smooth(local / 0.018) * smooth((length - local) / 0.07) * exp(-local * 9)
        return envelope * (0.8 * sin(2 * .pi * frequency * local)
            + 0.14 * sin(.pi * frequency * local)
            + 0.06 * exp(-local * 28) * sin(3 * .pi * frequency * local))
    }
}
