import AppKit
import Observation
import SonaCore
import SwiftUI

extension NSHostingView {
    /// A view that takes the size of its window. By default SwiftUI also sets the smallest size of
    /// the window, and measures it with the text squeezed into a very narrow column. A wrapped
    /// sentence then makes the window taller than the screen.
    convenience init(filling content: Content) {
        self.init(rootView: content)
        sizingOptions = []
    }
}

/// The main window. Sona shows a Dock icon only while this window is open.
@MainActor
final class MainWindow: NSObject, NSWindowDelegate {
    private let model: AppModel
    private var window: NSWindow?

    init(model: AppModel) { self.model = model }

    func show() {
        let window = window ?? make()
        self.window = window
        NSApplication.shared.setActivationPolicy(.regular)
        NSApplication.shared.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
        model.permissions.watch(true)
        model.refreshMicrophones()
        model.models.refresh()
    }

    func windowWillClose(_ notification: Notification) {
        NSApplication.shared.setActivationPolicy(.accessory)
        model.permissions.watch(false)
    }

    private func make() -> NSWindow {
        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 980, height: 680),
            styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
            backing: .buffered, defer: false)
        window.title = "Sona"
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.isReleasedWhenClosed = false
        window.contentMinSize = NSSize(width: 760, height: 540)
        window.contentView = NSHostingView(filling: RootView(model: model))
        window.delegate = self
        if !window.setFrameUsingName("Main") { window.center() }
        window.setFrameAutosaveName("Main")
        return window
    }
}

/// The floating pill. It never takes the keyboard away from the app the user is typing in.
@MainActor
final class OverlayPanel {
    private let model: AppModel
    private let panel: NSPanel
    private var hiding: Task<Void, Never>?

    init(model: AppModel) {
        self.model = model
        panel = NonActivatingPanel(
            contentRect: NSRect(x: 0, y: 0, width: 420, height: 130),
            styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        // The SwiftUI view draws its own shadow around the pill.
        panel.hasShadow = false
        panel.level = .statusBar
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        panel.hidesOnDeactivate = false
        panel.isMovable = false
        panel.contentView = FirstClickView(filling: OverlayView(model: model))
        follow()
    }

    /// Runs again whenever the phase changes.
    private func follow() {
        let phase = withObservationTracking { model.phase } onChange: { [weak self] in
            Task { @MainActor in self?.follow() }
        }
        hiding?.cancel()
        if phase == .idle {
            // The pill fades out first.
            hiding = Task { [weak self] in
                try? await Task.sleep(for: .milliseconds(250))
                if !Task.isCancelled { self?.panel.orderOut(nil) }
            }
        } else {
            place()
            panel.orderFrontRegardless()
        }
    }

    /// Bottom centre of the screen the user is working on.
    private func place() {
        guard !panel.isVisible else { return }
        let mouse = NSEvent.mouseLocation
        guard let screen = NSScreen.screens.first(where: { $0.frame.contains(mouse) }) ?? NSScreen.main else { return }
        let area = screen.visibleFrame
        panel.setFrameOrigin(NSPoint(x: area.midX - panel.frame.width / 2, y: area.minY + 12))
    }

    /// Another app is always in front, so the very first click has to count.
    private final class FirstClickView: NSHostingView<OverlayView> {
        override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    }

    private final class NonActivatingPanel: NSPanel {
        override var canBecomeKey: Bool { false }
        override var canBecomeMain: Bool { false }
    }
}

/// The menu bar icon and its menu.
@MainActor
final class StatusItem: NSObject, NSMenuDelegate {
    private let model: AppModel
    private let show: () -> Void
    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)

    init(model: AppModel, show: @escaping () -> Void) {
        self.model = model
        self.show = show
        super.init()
        let menu = NSMenu()
        menu.delegate = self
        item.menu = menu
        follow()
    }

    private func follow() {
        let recording = withObservationTracking { model.isRecording || model.phase == .starting } onChange: { [weak self] in
            Task { @MainActor in self?.follow() }
        }
        let image = NSImage(systemSymbolName: recording ? "waveform.circle.fill" : "waveform", accessibilityDescription: nil)
        image?.isTemplate = true
        item.button?.image = image
        item.button?.toolTip = recording ? "Sona is listening" : "Sona"
        item.button?.setAccessibilityLabel(recording ? "Sona, listening" : "Sona")
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        let recording = model.isRecording || model.phase == .starting
        add(recording ? "Stop and insert" : "Start dictation", #selector(toggle), to: menu)
            .isEnabled = model.isModelReady && model.phase != .transcribing
        if recording { add("Cancel dictation", #selector(cancel), to: menu) }
        let copy = add("Copy last dictation", #selector(copyDraft), to: menu)
        copy.isEnabled = !model.draft.isEmpty
        menu.addItem(.separator())
        add("Open Sona", #selector(open), to: menu)
        menu.addItem(.separator())
        menu.addItem(withTitle: "Quit Sona", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "")
        menu.autoenablesItems = false
    }

    @discardableResult
    private func add(_ title: String, _ action: Selector, to menu: NSMenu) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: "")
        item.target = self
        menu.addItem(item)
        return item
    }

    @objc private func toggle() { model.toggleRecording() }
    @objc private func cancel() { model.cancelRecording() }
    @objc private func copyDraft() { model.copyToClipboard(model.draft) }
    @objc private func open() { show() }
}
