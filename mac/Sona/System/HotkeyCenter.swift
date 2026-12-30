import AppKit
import Carbon.HIToolbox
import SonaCore

/// Turns the chosen shortcut into "begin", "finish" and "cancel".
///
/// Right Command, Right Option and Fn are single keys. macOS only shows those to apps with the control
/// permission. Control+Shift+Space needs no permission, so Sona uses it until the permission is there.
@MainActor
final class HotkeyCenter {
    var onAction: ((HoldGesture.Action) -> Void)?
    private(set) var active: ShortcutKey?

    private var gesture = HoldGesture(mode: .hold)
    private var keyTap: KeyTap?
    private var chord: SystemHotkey?
    private var escapes: [SystemHotkey] = []
    private var deadline: Task<Void, Never>?
    private var releaseCheck: Timer?

    /// Returns the shortcut that really works now, or nil when another app already owns it.
    @discardableResult
    func apply(key: ShortcutKey, mode: ShortcutMode, canWatchKeys: Bool) -> ShortcutKey? {
        stop()
        gesture = HoldGesture(mode: mode)
        if key != .controlShiftSpace, canWatchKeys {
            keyTap = KeyTap(key: key) { [weak self] event in self?.handle(event) }
            if keyTap != nil { active = key }
        }
        if active == nil {
            chord = SystemHotkey(id: 1, keyCode: kVK_Space, modifiers: controlKey | shiftKey) { [weak self] pressed in
                self?.handle(pressed ? .down : .up)
            }
            if chord != nil { active = .controlShiftSpace }
        }
        return active
    }

    func stop() {
        keyTap?.invalidate()
        keyTap = nil
        chord?.invalidate()
        chord = nil
        active = nil
        reset()
    }

    /// Call when a recording ends for another reason than the shortcut, so the next press starts fresh.
    func reset() {
        gesture.reset()
        deadline?.cancel()
        deadline = nil
        setRecording(false)
    }

    /// A hands-free recording is running, however it began: the next press finishes it.
    func latch() {
        deadline?.cancel()
        deadline = nil
        gesture.latch()
    }

    /// Escape belongs to Sona only while it records.
    func setRecording(_ recording: Bool) {
        if recording, escapes.isEmpty {
            // Control and Shift are still down while Control+Shift+Space is held.
            let combinations = chord == nil ? [0] : [0, controlKey | shiftKey]
            escapes = combinations.enumerated().compactMap { index, modifiers in
                SystemHotkey(id: UInt32(2 + index), keyCode: kVK_Escape, modifiers: modifiers) { [weak self] pressed in
                    if pressed { self?.handle(.escape) }
                }
            }
        } else if !recording {
            escapes.forEach { $0.invalidate() }
            escapes = []
        }
        releaseCheck?.invalidate()
        releaseCheck = nil
        guard recording, keyTap != nil else { return }
        // If macOS swallows the release (screen lock, password field), do not record forever.
        releaseCheck = Timer.scheduledTimer(withTimeInterval: 0.5, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, let key = self.active, self.keyTap?.isDown == true, !KeyTap.isHeld(key) else { return }
                self.keyTap?.isDown = false
                self.handle(.up)
            }
        }
    }

    private func handle(_ event: KeyTap.Event) {
        let now = Int64(DispatchTime.now().uptimeNanoseconds / 1_000_000)
        let action: HoldGesture.Action = switch event {
        case .down: gesture.keyDown(at: now)
        case .up: gesture.keyUp(at: now)
        case .other: gesture.otherKeyDown(at: now)
        case .escape:
            // Whatever the gesture is doing, Escape ends the recording. AppModel ignores it otherwise.
            .cancel
        }
        send(action)
    }

    private func send(_ action: HoldGesture.Action) {
        deadline?.cancel()
        deadline = nil
        if let next = gesture.nextDeadline {
            deadline = Task { [weak self] in
                let now = Int64(DispatchTime.now().uptimeNanoseconds / 1_000_000)
                try? await Task.sleep(for: .milliseconds(max(0, next - now)))
                guard !Task.isCancelled, let self else { return }
                if let key = self.active, let tap = self.keyTap, tap.isDown, !KeyTap.isHeld(key) {
                    // Already let go. The release is still on its way because the Mac is busy, so this was a tap.
                    tap.isDown = false
                    self.send(self.gesture.keyUp(at: next - 1))
                    return
                }
                self.send(self.gesture.tick(at: Int64(DispatchTime.now().uptimeNanoseconds / 1_000_000)))
            }
        }
        if action != .none { onAction?(action) }
    }
}

/// Watches one modifier key. Other keys only count as "another key was pressed": which one is never kept.
@MainActor
final class KeyTap {
    enum Event: Sendable { case down, up, other, escape }

    /// Marks the Command+V that Sona sends itself.
    nonisolated static let ownEventMarker: Int64 = 0x534F4E41

    var isDown = false
    private let box: Box
    private let handler: (Event) -> Void

    init?(key: ShortcutKey, handler: @escaping (Event) -> Void) {
        guard let target = Self.target(for: key) else { return nil }
        self.handler = handler
        box = Box(keyCode: target.code, flag: target.flag)
        box.deliver = { [weak self] event in
            DispatchQueue.main.async { MainActor.assumeIsolated { self?.receive(event) } }
        }
        guard box.start() else { return nil }
    }

    func invalidate() { box.stop() }

    static func isHeld(_ key: ShortcutKey) -> Bool {
        guard let target = target(for: key) else { return false }
        return CGEventSource.flagsState(.combinedSessionState).contains(target.general)
    }

    private func receive(_ event: Event) {
        switch event {
        case .down where isDown, .up where !isDown: return
        case .down: isDown = true
        case .up: isDown = false
        default: break
        }
        handler(event)
    }

    private struct Target {
        let code: Int64
        /// The bit for this exact key. The general flag cannot tell left from right.
        let flag: UInt64
        let general: CGEventFlags
    }

    private static func target(for key: ShortcutKey) -> Target? {
        switch key {
        case .rightCommand: Target(code: Int64(kVK_RightCommand), flag: 0x10, general: .maskCommand)
        case .rightOption: Target(code: Int64(kVK_RightOption), flag: 0x40, general: .maskAlternate)
        case .fn: Target(code: Int64(kVK_Function), flag: CGEventFlags.maskSecondaryFn.rawValue, general: .maskSecondaryFn)
        case .controlShiftSpace: nil
        }
    }

    /// Lives on its own thread, so a busy Sona window can never slow down the user's typing.
    private final class Box: @unchecked Sendable {
        let keyCode: Int64
        let flag: UInt64
        var deliver: (@Sendable (Event) -> Void)?
        private var port: CFMachPort?
        private var loop: CFRunLoop?

        init(keyCode: Int64, flag: UInt64) {
            self.keyCode = keyCode
            self.flag = flag
        }

        func start() -> Bool {
            let mask = CGEventMask(1 << CGEventType.flagsChanged.rawValue | 1 << CGEventType.keyDown.rawValue)
            guard let port = CGEvent.tapCreate(
                tap: .cgSessionEventTap, place: .headInsertEventTap, options: .defaultTap, eventsOfInterest: mask,
                callback: { _, type, event, info in
                    if let info { Unmanaged<Box>.fromOpaque(info).takeUnretainedValue().handle(type, event) }
                    return Unmanaged.passUnretained(event)
                },
                userInfo: Unmanaged.passUnretained(self).toOpaque()) else { return false }
            self.port = port
            let ready = DispatchSemaphore(value: 0)
            let thread = Thread { [self] in
                guard let port = self.port else { ready.signal(); return }
                loop = CFRunLoopGetCurrent()
                CFRunLoopAddSource(loop, CFMachPortCreateRunLoopSource(nil, port, 0), .commonModes)
                CGEvent.tapEnable(tap: port, enable: true)
                ready.signal()
                CFRunLoopRun()
            }
            thread.name = "Sona shortcut"
            thread.qualityOfService = .userInteractive
            thread.start()
            ready.wait()
            return true
        }

        /// The thread keeps this object alive until its run loop has ended.
        func stop() {
            if let port {
                CGEvent.tapEnable(tap: port, enable: false)
                CFMachPortInvalidate(port)
            }
            if let loop { CFRunLoopStop(loop) }
        }

        private func handle(_ type: CGEventType, _ event: CGEvent) {
            switch type {
            case .tapDisabledByTimeout, .tapDisabledByUserInput:
                if let port { CGEvent.tapEnable(tap: port, enable: true) }
            case .flagsChanged:
                if event.getIntegerValueField(.keyboardEventKeycode) == keyCode {
                    deliver?(event.flags.rawValue & flag != 0 ? .down : .up)
                } else {
                    deliver?(.other)
                }
            case .keyDown:
                if event.getIntegerValueField(.eventSourceUserData) != KeyTap.ownEventMarker { deliver?(.other) }
            default: break
            }
        }
    }
}

/// A shortcut registered with macOS itself. Needs no permission.
@MainActor
final class SystemHotkey {
    private static var handlers: [UInt32: (Bool) -> Void] = [:]
    private static var installed = false
    private static let signature: OSType = 0x534F4E41

    private let id: UInt32
    private var reference: EventHotKeyRef?

    init?(id: UInt32, keyCode: Int, modifiers: Int, handler: @escaping (Bool) -> Void) {
        self.id = id
        Self.installHandler()
        let status = RegisterEventHotKey(
            UInt32(keyCode), UInt32(modifiers), EventHotKeyID(signature: Self.signature, id: id),
            GetApplicationEventTarget(), 0, &reference)
        guard status == noErr else { return nil }
        Self.handlers[id] = handler
    }

    func invalidate() {
        guard let reference else { return }
        UnregisterEventHotKey(reference)
        self.reference = nil
        Self.handlers[id] = nil
    }

    private static func installHandler() {
        guard !installed else { return }
        installed = true
        let events = [
            EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed)),
            EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyReleased))
        ]
        InstallEventHandler(GetApplicationEventTarget(), { _, event, _ in
            var hotkey = EventHotKeyID()
            GetEventParameter(
                event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil,
                MemoryLayout<EventHotKeyID>.size, nil, &hotkey)
            let pressed = GetEventKind(event) == UInt32(kEventHotKeyPressed)
            let id = hotkey.id
            MainActor.assumeIsolated { SystemHotkey.handlers[id]?(pressed) }
            return noErr
        }, events.count, events, nil, nil)
    }
}
