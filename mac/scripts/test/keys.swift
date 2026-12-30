// Presses keys for the automatic tests. Runs only on GitHub's throwaway Macs.
//   keys hold <keyCode> <seconds> [flag]      a modifier key, as the user holds it
//   keys chord <keyCode> <seconds> <flags>    a normal key with modifiers
//   keys tap <keyCode> [flags]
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

switch arguments[1] {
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
