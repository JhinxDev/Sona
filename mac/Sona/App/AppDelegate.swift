import AppKit
import SonaCore
import SwiftUI

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private let launch: LaunchOptions
    private var model: AppModel?
    private var window: MainWindow?
    private var overlay: OverlayPanel?
    private var statusItem: StatusItem?
    private var agent: AgentServer?

    init(launch: LaunchOptions) { self.launch = launch }

    func applicationWillFinishLaunching(_ notification: Notification) {
        NSApplication.shared.mainMenu = MainMenu.make(delegate: self)
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        if launch.profile == nil, launch.gallery == nil, showRunningCopy() { return }
        let model = AppModel(launch: launch)
        self.model = model
        if let folder = launch.gallery {
            Task { await Gallery.draw(model: model, to: folder) }
            return
        }
        let window = MainWindow(model: model)
        self.window = window
        overlay = OverlayPanel(model: model)
        statusItem = StatusItem(model: model) { window.show() }
        startAgent(for: model)
        watchForSleep()

        // Opened at login, Sona stays in the menu bar.
        let event = NSAppleEventManager.shared().currentAppleEvent
        let openedAtLogin = event?.eventID == kAEOpenApplication
            && event?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
        if !openedAtLogin || !model.preferences.onboardingDone { window.show() }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
        window?.show()
        return false
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard let model, model.hasUnfinishedWork else { return .terminateNow }
        Task {
            await model.finishWork()
            sender.reply(toApplicationShouldTerminate: true)
        }
        return .terminateLater
    }

    func applicationWillTerminate(_ notification: Notification) {
        model?.shutDown()
        agent?.stop()
    }

    @objc func showSettings() {
        model?.page = .settings
        window?.show()
    }

    /// Two copies would fight over the shortcut, the microphone and the settings file.
    private func showRunningCopy() -> Bool {
        let own = NSRunningApplication.current
        guard let identifier = own.bundleIdentifier,
              let other = NSRunningApplication.runningApplications(withBundleIdentifier: identifier)
                .first(where: { $0.processIdentifier != own.processIdentifier && !$0.isTerminated }) else { return false }
        other.activate()
        NSApplication.shared.terminate(nil)
        return true
    }

    private func watchForSleep() {
        NSWorkspace.shared.notificationCenter.addObserver(
            self, selector: #selector(sleepOrLock), name: NSWorkspace.willSleepNotification, object: nil)
        NSWorkspace.shared.notificationCenter.addObserver(
            self, selector: #selector(sleepOrLock), name: NSWorkspace.sessionDidResignActiveNotification, object: nil)
        DistributedNotificationCenter.default().addObserver(
            self, selector: #selector(sleepOrLock), name: .init("com.apple.screenIsLocked"), object: nil)
    }

    @objc private func sleepOrLock() { model?.pauseForSleep() }

    private func startAgent(for model: AppModel) {
        let handler = AgentHandler(model: model)
        let server = AgentServer(socket: AppPaths(profile: launch.profile).socket) { await handler.reply(to: $0) }
        do {
            try server.start()
            agent = server
        } catch {
            // Dictation works without it.
            NSLog("Sona: the command line connection is off: %@", error.localizedDescription)
        }
    }
}

/// The normal Mac menus. Without an Edit menu, Command+C and Command+V would not work in Sona's own fields.
@MainActor
enum MainMenu {
    static func make(delegate: AppDelegate) -> NSMenu {
        let menu = NSMenu()
        let app = submenu("Sona", in: menu)
        app.addItem(withTitle: "About Sona", action: #selector(NSApplication.orderFrontStandardAboutPanel(_:)), keyEquivalent: "")
        app.addItem(.separator())
        let settings = app.addItem(withTitle: "Settings…", action: #selector(AppDelegate.showSettings), keyEquivalent: ",")
        settings.target = delegate
        app.addItem(.separator())
        app.addItem(withTitle: "Hide Sona", action: #selector(NSApplication.hide(_:)), keyEquivalent: "h")
        app.addItem(.separator())
        app.addItem(withTitle: "Quit Sona", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")

        let edit = submenu("Edit", in: menu)
        edit.addItem(withTitle: "Undo", action: Selector(("undo:")), keyEquivalent: "z")
        edit.addItem(withTitle: "Redo", action: Selector(("redo:")), keyEquivalent: "Z")
        edit.addItem(.separator())
        edit.addItem(withTitle: "Cut", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        edit.addItem(withTitle: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: "Paste", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: "Select All", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")

        let window = submenu("Window", in: menu)
        window.addItem(withTitle: "Minimize", action: #selector(NSWindow.performMiniaturize(_:)), keyEquivalent: "m")
        window.addItem(withTitle: "Close", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        NSApplication.shared.windowsMenu = window
        return menu
    }

    private static func submenu(_ title: String, in menu: NSMenu) -> NSMenu {
        let item = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        let submenu = NSMenu(title: title)
        item.submenu = submenu
        menu.addItem(item)
        return submenu
    }
}
