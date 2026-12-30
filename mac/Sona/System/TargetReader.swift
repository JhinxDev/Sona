import AppKit
import ApplicationServices
import Carbon.HIToolbox
import CryptoKit
import SonaCore

/// Looks at where the text cursor is: which app, which field and which web page.
/// Only used at the start and at the end of a dictation. The contents of the field are never read.
enum TargetReader {
    private static let queue = DispatchQueue(label: "dev.jhinx.sona.target", qos: .userInitiated)
    private static let buttons: Set<String> = [
        "AXButton", "AXCheckBox", "AXRadioButton", "AXSlider", "AXImage", "AXMenuItem", "AXMenuButton", "AXPopUpButton"
    ]
    private static let textFields: Set<String> = ["AXTextField", "AXTextArea", "AXComboBox", "AXSearchField"]

    @MainActor
    static func capture(canInspect: Bool) async -> TargetSnapshot? {
        guard let front = NSWorkspace.shared.frontmostApplication else { return nil }
        let base = TargetSnapshot(
            processID: front.processIdentifier, bundleID: front.bundleIdentifier,
            appName: front.localizedName ?? "this app", fieldToken: nil, isEditable: nil,
            isSecure: false, pageKey: nil)
        guard canInspect, front.processIdentifier != ProcessInfo.processInfo.processIdentifier else { return base }
        return await withCheckedContinuation { continuation in
            queue.async { continuation.resume(returning: inspect(base)) }
        }
    }

    private static func inspect(_ base: TargetSnapshot) -> TargetSnapshot {
        var result = base
        let system = AXUIElementCreateSystemWide()
        AXUIElementSetMessagingTimeout(system, 0.4)
        let app = AXUIElementCreateApplication(base.processID)
        AXUIElementSetMessagingTimeout(app, 0.4)
        guard let field = element(system, "AXFocusedUIElement") ?? element(app, "AXFocusedUIElement") else {
            // Without a readable field, macOS still says whether a password is being typed.
            result.isSecure = IsSecureEventInputEnabled()
            return result
        }
        AXUIElementSetMessagingTimeout(field, 0.4)

        // A floating search bar owns the cursor without being the front app.
        var owner = base.processID
        if AXUIElementGetPid(field, &owner) == .success, owner != base.processID,
           let app = NSRunningApplication(processIdentifier: owner), app.activationPolicy != .prohibited {
            result.processID = owner
            result.bundleID = app.bundleIdentifier
            result.appName = app.localizedName ?? base.appName
        }

        let role = string(field, "AXRole") ?? ""
        result.isSecure = string(field, "AXSubrole") == "AXSecureTextField"
        result.fieldToken = Int(bitPattern: CFHash(field))
        if textFields.contains(role) {
            result.isEditable = true
        } else if buttons.contains(role) || (result.bundleID == "com.apple.finder") {
            result.isEditable = false
        }
        // An app that does not say what kind of field this is. macOS still knows whether a password is being typed.
        if !textFields.contains(role), !result.isSecure { result.isSecure = IsSecureEventInputEnabled() }
        result.pageKey = pageKey(from: field)
        return result
    }

    /// A fingerprint of the page address, so a changed tab is noticed. The address itself is not kept.
    private static func pageKey(from field: AXUIElement) -> String? {
        var current: AXUIElement? = field
        var page: URL?
        for _ in 0..<60 {
            guard let element = current else { break }
            if string(element, "AXRole") == "AXWebArea", let url = url(element, "AXURL") { page = url }
            current = self.element(element, "AXParent")
        }
        guard let page, let host = page.host() else { return nil }
        // Many sites change "?..." and "#..." while you type, so only the path counts.
        let digest = SHA256.hash(data: Data("\(host)\(page.path())".utf8))
        return digest.prefix(8).map { String(format: "%02x", $0) }.joined()
    }

    private static func value(_ element: AXUIElement, _ name: String) -> CFTypeRef? {
        var value: CFTypeRef?
        return AXUIElementCopyAttributeValue(element, name as CFString, &value) == .success ? value : nil
    }

    private static func element(_ element: AXUIElement, _ name: String) -> AXUIElement? {
        guard let value = value(element, name), CFGetTypeID(value) == AXUIElementGetTypeID() else { return nil }
        return (value as! AXUIElement)
    }

    private static func string(_ element: AXUIElement, _ name: String) -> String? { value(element, name) as? String }
    private static func url(_ element: AXUIElement, _ name: String) -> URL? { value(element, name) as? URL }
}
