import SwiftUI

struct RootView: View {
    let model: AppModel
    var body: some View { Text("Sona") }
}

struct OverlayView: View {
    let model: AppModel
    var body: some View { Text("Sona") }
}

enum Gallery {
    @MainActor static func draw(model: AppModel, to folder: URL) async { NSApplication.shared.terminate(nil) }
}
