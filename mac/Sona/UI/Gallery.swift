import AppKit
import SwiftUI

/// Draws every page and state to PNG files for the automatic tests, then quits.
/// Exit code 0 when every picture was made, 1 when one failed.
enum Gallery {
    @MainActor
    static func draw(model: AppModel, to folder: URL) async {
        let run = GalleryRun(model: model, folder: folder)
        let failures = await run.draw()
        exit(failures == 0 ? 0 : 1)
    }
}

@MainActor
private final class GalleryRun {
    private let model: AppModel
    private let folder: URL
    /// Kept alive while its window is drawn.
    private var mainWindow: MainWindow?
    /// The screen gives the truest picture. Without permission for it, the window draws itself.
    private var readsScreen = true
    private var count = 0
    private var failed: [String] = []

    init(model: AppModel, folder: URL) {
        self.model = model
        self.folder = folder
    }

    func draw() async -> Int {
        let preferences = model.preferences
        defer { model.preferences = preferences }
        do {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        } catch {
            print("Sona gallery: the folder could not be made. \(error.localizedDescription)")
            return 1
        }
        await drawWindows()
        await drawPills()
        print("Sona gallery: \(count) pictures, \(failed.count) failed \(failed.joined(separator: ", "))")
        return failed.count
    }

    private func drawWindows() async {
        let main = MainWindow(model: model)
        mainWindow = main
        main.show()
        guard let window = NSApplication.shared.windows.first(where: { $0.title == "Sona" }) else {
            failed.append("the main window")
            return
        }
        // The pictures must not change the size the user's window reopens with.
        window.setFrameAutosaveName("")
        window.animationBehavior = .none
        for shot in GalleryShots.windows() {
            GalleryContent.reset(model)
            model.page = shot.page
            shot.change(model)
            model.preferences.appearance = shot.isDark ? .dark : .light
            NSApplication.shared.appearance = NSAppearance(named: shot.isDark ? .darkAqua : .aqua)
            window.contentView = NSHostingView(filling: RootView(model: model).environment(\.stage, shot.stage))
            window.setContentSize(shot.size)
            await capture(window, as: shot.name, scrolledTo: shot.scroll)
            // A page must never make the window larger. A small screen may make it a little lower.
            if let size = window.contentView?.frame.size, size.width > shot.size.width || size.height > shot.size.height {
                failed.append("\(shot.name) made the window \(Int(size.width))x\(Int(size.height))")
            }
        }
        window.orderOut(nil)
    }

    private func drawPills() async {
        let window = NSWindow(
            contentRect: NSRect(x: 200, y: 200, width: 420, height: 130),
            styleMask: [.borderless], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.hasShadow = false
        window.level = .floating
        window.animationBehavior = .none
        for (ground, white) in [("light", 0.97), ("dark", 0.07)] {
            window.backgroundColor = NSColor(white: white, alpha: 1)
            for shot in GalleryShots.pills() {
                GalleryContent.reset(model)
                shot.change(model)
                window.contentView = NSHostingView(
                    filling: OverlayView(model: model).environment(\.stage, shot.stage))
                window.orderFrontRegardless()
                await capture(window, as: "pill-\(shot.name)-on-\(ground)")
            }
        }
        window.close()
    }

    private func capture(_ window: NSWindow, as name: String, scrolledTo position: Double = 0) async {
        count += 1
        // Lets SwiftUI lay out and finish its short transitions.
        try? await Task.sleep(for: .milliseconds(220))
        if position > 0, let content = window.contentView {
            Self.scroll(content, to: position)
            try? await Task.sleep(for: .milliseconds(150))
        }
        window.displayIfNeeded()
        let file = folder.appendingPathComponent("\(name).png")
        if readsScreen {
            if await Self.readScreen(window.windowNumber, to: file), Self.showsSomething(file) { return }
            readsScreen = false
        }
        if Self.render(window, to: file), Self.showsSomething(file) { return }
        failed.append(name)
    }

    /// Scrolls the longest list or form on the page. 0 is the top and 1 the bottom.
    private static func scroll(_ view: NSView, to position: Double) {
        func scrollers(in view: NSView) -> [NSScrollView] {
            view.subviews.flatMap { child in ((child as? NSScrollView).map { [$0] } ?? []) + scrollers(in: child) }
        }
        func hidden(_ scroller: NSScrollView) -> CGFloat {
            (scroller.documentView?.frame.height ?? 0) - scroller.contentView.bounds.height
        }
        guard let scroller = scrollers(in: view).max(by: { hidden($0) < hidden($1) }), hidden(scroller) > 0,
              let document = scroller.documentView else { return }
        let part = document.isFlipped ? position : 1 - position
        scroller.contentView.scroll(to: NSPoint(x: 0, y: hidden(scroller) * part))
        scroller.reflectScrolledClipView(scroller.contentView)
    }

    private static func readScreen(_ windowNumber: Int, to file: URL) async -> Bool {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
        process.arguments = ["-l", "\(windowNumber)", "-o", "-x", file.path(percentEncoded: false)]
        do {
            try process.run()
        } catch {
            return false
        }
        // Four seconds at most: without permission macOS can wait for an answer that never comes.
        for _ in 0..<200 where process.isRunning {
            try? await Task.sleep(for: .milliseconds(20))
        }
        if process.isRunning {
            process.terminate()
            return false
        }
        return process.terminationStatus == 0
    }

    /// The window draws itself into a picture. This needs no permission.
    private static func render(_ window: NSWindow, to file: URL) -> Bool {
        guard let content = window.contentView else { return false }
        // The view around the content also holds the title bar buttons.
        let view = content.superview ?? content
        view.layoutSubtreeIfNeeded()
        guard let picture = view.bitmapImageRepForCachingDisplay(in: view.bounds) else { return false }
        view.cacheDisplay(in: view.bounds, to: picture)
        guard let data = picture.representation(using: .png, properties: [:]) else { return false }
        do {
            try data.write(to: file)
            return true
        } catch {
            return false
        }
    }

    /// False for a missing file or a picture of one flat colour.
    private static func showsSomething(_ file: URL) -> Bool {
        guard let data = try? Data(contentsOf: file), let picture = NSBitmapImageRep(data: data) else { return false }
        var first: NSColor?
        for x in stride(from: 0, to: picture.pixelsWide, by: max(1, picture.pixelsWide / 60)) {
            for y in stride(from: 0, to: picture.pixelsHigh, by: max(1, picture.pixelsHigh / 60)) {
                guard let colour = picture.colorAt(x: x, y: y) else { continue }
                if let first, first != colour { return true }
                first = colour
            }
        }
        return false
    }
}
