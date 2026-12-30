import AppKit
import AVFoundation
import ApplicationServices
import Observation

/// The two permissions Sona can use, and what macOS calls them on this version.
@MainActor @Observable
final class Permissions {
    enum Microphone { case notAsked, granted, denied }

    /// `limited` exists since macOS 27.3: the user chose single apps, and macOS then drops Sona's keystrokes.
    enum Control { case missing, limited, granted }

    private(set) var microphone = Microphone.notAsked
    private(set) var control = Control.missing
    var onChange: (() -> Void)?

    private var timer: Timer?

    init() { refresh() }

    func refresh() {
        let nextMicrophone: Microphone = switch AVCaptureDevice.authorizationStatus(for: .audio) {
        case .authorized: .granted
        case .notDetermined: .notAsked
        default: .denied
        }
        let nextControl = Self.controlStatus()
        guard nextMicrophone != microphone || nextControl != control else { return }
        microphone = nextMicrophone
        control = nextControl
        onChange?()
    }

    /// macOS sends no message when a permission changes, so look once a second while it matters.
    func watch(_ active: Bool) {
        timer?.invalidate()
        timer = nil
        refresh()
        guard active else { return }
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refresh() }
        }
    }

    func requestMicrophone() async -> Bool {
        if AVCaptureDevice.authorizationStatus(for: .audio) == .notDetermined {
            _ = await AVCaptureDevice.requestAccess(for: .audio)
        }
        refresh()
        return microphone == .granted
    }

    func openMicrophoneSettings() { open("Privacy_Microphone") }

    /// Up to macOS 27.2 this shows Apple's own question. From 27.3 it only puts Sona under
    /// "Recently Requested", so the settings page is opened as well.
    func requestControl() {
        let trusted = AXIsProcessTrustedWithOptions(["AXTrustedCheckOptionPrompt": true] as CFDictionary)
        if !trusted, Self.usesProtectionOverride { openControlSettings() }
        refresh()
    }

    func openControlSettings() { open("Privacy_Accessibility") }

    /// The name of the page in System Settings > Privacy & Security.
    static var controlName: String {
        if usesProtectionOverride { return "System & App Protection Override" }
        if ProcessInfo.processInfo.operatingSystemVersion.majorVersion >= 27 { return "Device Control and Data Access" }
        return "Accessibility"
    }

    /// The clicks the user has to make, in order.
    static var controlSteps: [String] {
        guard usesProtectionOverride else {
            return [
                "Open System Settings with the button below.",
                "Turn on the switch next to Sona.",
                "Come back here. Sona notices the change by itself."
            ]
        }
        return [
            "Open System Settings with the button below.",
            "Click + and pick Sona. If it is not listed, use Choose App and pick it in Applications.",
            "Click Override System Protections. The blue Choose Apps button is not enough.",
            "Confirm the warnings, click Allow, then enter your password."
        ]
    }

    static var usesProtectionOverride: Bool {
        ProcessInfo.processInfo.isOperatingSystemAtLeast(
            OperatingSystemVersion(majorVersion: 27, minorVersion: 3, patchVersion: 0))
    }

    private static func controlStatus() -> Control {
        guard AXIsProcessTrusted() else { return .missing }
        guard usesProtectionOverride else { return .granted }
        // macOS 27.3 says "trusted" as soon as one app is allowed. This asks about all of them.
        // The two names are looked up at run time because older SDKs do not have them.
        guard let option = constant("kAXTrustedCheckOptionTargetBundleIdentifier"),
              let everyApp = constant("kAXTrustedCheckTargetAllApplications") else { return .granted }
        return AXIsProcessTrustedWithOptions([option: everyApp] as CFDictionary) ? .granted : .limited
    }

    private static func constant(_ name: String) -> CFString? {
        guard let symbol = dlsym(UnsafeMutableRawPointer(bitPattern: -2), name) else { return nil }
        return symbol.assumingMemoryBound(to: Unmanaged<CFString>?.self).pointee?.takeUnretainedValue()
    }

    private func open(_ anchor: String) {
        guard let url = URL(string: "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?\(anchor)")
        else { return }
        NSWorkspace.shared.open(url)
    }
}
