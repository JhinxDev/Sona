// Presses keys and reads text for the automatic tests. Runs only on GitHub's throwaway Macs.
//   keys hold <keyCode> <seconds> [flag]      a modifier key, as the user holds it
//   keys chord <keyCode> <seconds> <flags>    a normal key with modifiers
//   keys tap <keyCode> [flags]
//   keys read <bundle id>                     the text in the front window of an app
//   keys quit <bundle id>                     asks an app to quit
// AppleScript would do the last two, but macOS asks the user before it lets a script control an app.
import AppKit
import CoreGraphics
import Foundation

func number(_ index: Int) -> Double { Double(CommandLine.arguments[index]) ?? 0 }
let arguments = CommandLine.arguments
guard arguments.count > 2, let source = CGEventSource(stateID: .hidSystemState) else { exit(2) }
let key = CGKeyCode(number(2))

func post(_ code: CGKeyCode, _ down: Bool, _ flags: UInt64, modifier: Bool = false) {
    guard let event = CGEvent(keyboardEventSource: source, virtualKey: code, keyDown: down) else { exit(3) }
    if modifier { event.type = .flagsChanged }
    event.flags = CGEventFlags(rawValue: flags)
    event.post(tap: .cghidEventTap)
}

func attribute(_ element: AXUIElement, _ name: String) -> CFTypeRef? {
    var value: CFTypeRef?
    return AXUIElementCopyAttributeValue(element, name as CFString, &value) == .success ? value : nil
}

func textArea(in element: AXUIElement, depth: Int = 0) -> AXUIElement? {
    if attribute(element, kAXRoleAttribute) as? String == kAXTextAreaRole { return element }
    guard depth < 6, let children = attribute(element, kAXChildrenAttribute) as? [AXUIElement] else { return nil }
    for child in children { if let found = textArea(in: child, depth: depth + 1) { return found } }
    return nil
}

func runningApp() -> NSRunningApplication {
    guard let app = NSRunningApplication.runningApplications(withBundleIdentifier: arguments[2]).first else {
        print("<\(arguments[2]) is not running>")
        exit(4)
    }
    return app
}

switch arguments[1] {
case "read":
    let app = AXUIElementCreateApplication(runningApp().processIdentifier)
    AXUIElementSetMessagingTimeout(app, 3)
    // The first window is the one in front.
    guard let window = (attribute(app, kAXWindowsAttribute) as? [AXUIElement])?.first, let area = textArea(in: window) else {
        print("<no text area>")
        exit(5)
    }
    print(attribute(area, kAXValueAttribute) as? String ?? "<no text>")
    exit(0)
case "quit":
    exit(runningApp().terminate() ? 0 : 6)
case "hold":
    let flags = arguments.count > 4 ? UInt64(number(4)) : CGEventFlags.maskCommand.rawValue | 0x10
    post(key, true, flags, modifier: true)
    Thread.sleep(forTimeInterval: number(3))
    post(key, false, 0, modifier: true)
case "chord":
    post(key, true, UInt64(number(4)))
    Thread.sleep(forTimeInterval: number(3))
    post(key, false, UInt64(number(4)))
case "tap":
    let flags = arguments.count > 3 ? UInt64(number(3)) : 0
    post(key, true, flags)
    Thread.sleep(forTimeInterval: 0.03)
    post(key, false, flags)
default: exit(2)
}
Thread.sleep(forTimeInterval: 0.1)
