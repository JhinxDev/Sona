import AppKit

let delegate = AppDelegate(launch: LaunchOptions(CommandLine.arguments))
NSApplication.shared.delegate = delegate
withExtendedLifetime(delegate) { NSApplication.shared.run() }
