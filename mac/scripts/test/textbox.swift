// A window with one text box, for test Macs where TextEdit opens without a window.
import AppKit

let app = NSApplication.shared
app.setActivationPolicy(.regular)
let menu = NSMenu()
let edit = NSMenuItem()
edit.submenu = NSMenu(title: "Edit")
edit.submenu?.addItem(withTitle: "Paste", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
menu.addItem(NSMenuItem())
menu.addItem(edit)
app.mainMenu = menu

let window = NSWindow(
    contentRect: NSRect(x: 0, y: 0, width: 480, height: 240), styleMask: [.titled, .closable],
    backing: .buffered, defer: false)
window.title = "Text box"
let scroll = NSTextView.scrollableTextView()
window.contentView = scroll
window.center()
window.makeKeyAndOrderFront(nil)
window.makeFirstResponder(scroll.documentView)
app.activate(ignoringOtherApps: true)
app.run()
