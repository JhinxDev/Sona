import Foundation

/// The push-to-talk reducer. Feed it the shortcut key, any other key press and Escape, all with
/// times in milliseconds from one monotonic clock, and act on what it returns.
///
/// - Hold: the key held for 200 ms begins; releasing finishes. Two quick taps (the second press
///   within 350 ms of the first release) begin hands-free; the next press finishes.
/// - Toggle: one press begins, the next finishes.
/// - Another key while the shortcut key is still arming means it is being used as a modifier:
///   nothing happens. Another key while it is held during a recording cancels.
/// - Other keys during a hands-free recording are ordinary typing. Escape cancels any recording.
///
/// Call `keyDown` only for the shortcut itself. If another modifier is already held when the
/// shortcut goes down, follow it with `otherKeyDown`.
public struct HoldGesture: Sendable {
    public enum Action: Sendable, Equatable {
        case none
        case begin(handsFree: Bool)
        case finish
        case cancel
    }

    private enum Phase: Sendable, Equatable {
        case idle
        /// Held, not yet long enough to record.
        case arming(deadline: Int64, secondTap: Bool)
        /// Recording for as long as the key stays down.
        case holding
        /// Recording until the next press: hands-free, or toggle mode.
        case latched
    }

    private static let holdDelay: Int64 = 200
    private static let doubleTapWindow: Int64 = 350

    private let mode: ShortcutMode
    private var phase = Phase.idle
    /// Also true after the gesture ended while the key stays down; nothing restarts until release.
    private var isDown = false
    private var tapReleased: Int64?

    public init(mode: ShortcutMode) {
        self.mode = mode
    }

    public var isRecording: Bool { phase == .holding || phase == .latched }

    /// When to call `tick`, if the gesture is waiting for time to pass.
    public var nextDeadline: Int64? {
        if case .arming(let deadline, _) = phase { deadline } else { nil }
    }

    public mutating func keyDown(at time: Int64) -> Action {
        // Auto-repeat.
        guard !isDown else { return .none }
        isDown = true
        let previousTap = tapReleased
        tapReleased = nil
        switch phase {
        case .idle where mode == .toggle:
            phase = .latched
            return .begin(handsFree: true)
        case .idle:
            let secondTap = previousTap.map { time - $0 <= Self.doubleTapWindow } ?? false
            phase = .arming(deadline: time + Self.holdDelay, secondTap: secondTap)
            return .none
        case .latched:
            phase = .idle
            return .finish
        case .arming, .holding:
            return .none
        }
    }

    public mutating func keyUp(at time: Int64) -> Action {
        guard isDown else { return .none }
        isDown = false
        switch phase {
        case .arming(let deadline, let secondTap):
            phase = .idle
            guard time < deadline else { return .none }
            if secondTap {
                phase = .latched
                return .begin(handsFree: true)
            }
            tapReleased = time
            return .none
        case .holding:
            phase = .idle
            return .finish
        case .idle, .latched:
            return .none
        }
    }

    public mutating func otherKeyDown(at time: Int64) -> Action {
        tapReleased = nil
        switch phase {
        case .arming:
            phase = .idle
            return .none
        case .holding:
            phase = .idle
            return .cancel
        case .latched where isDown:
            // Toggle mode, and the key that began it is still held: it was a modifier.
            phase = .idle
            return .cancel
        case .idle, .latched:
            return .none
        }
    }

    public mutating func escape(at time: Int64) -> Action {
        tapReleased = nil
        let wasRecording = isRecording
        phase = .idle
        return wasRecording ? .cancel : .none
    }

    public mutating func tick(at time: Int64) -> Action {
        guard case .arming(let deadline, _) = phase, time >= deadline else { return .none }
        phase = .holding
        return .begin(handsFree: false)
    }

    /// Tells the gesture about a hands-free recording that began without the key, such as with a
    /// Record button. The next press then finishes it.
    public mutating func latch() {
        phase = .latched
        tapReleased = nil
    }

    /// Forgets everything, for a lost release, sleep or a changed shortcut. A caller that was
    /// recording (`isRecording`) must stop the recorder itself.
    public mutating func reset() {
        phase = .idle
        isDown = false
        tapReleased = nil
    }
}
