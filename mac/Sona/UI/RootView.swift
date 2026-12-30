import AppKit
import SonaCore
import SwiftUI

/// The main window: the guided setup on first use, then the sidebar and the pages.
struct RootView: View {
    let model: AppModel

    var body: some View {
        Group {
            if model.preferences.onboardingDone {
                MainShell(model: model)
            } else {
                OnboardingView(model: model)
            }
        }
        // No minimum here: the window has its own, and the title bar would be added on top of it.
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(Theme.canvas)
        .font(Theme.body)
        .onChange(of: model.preferences.appearance, initial: true) { _, choice in
            NSApplication.shared.appearance = choice.nsAppearance
        }
    }
}

private struct MainShell: View {
    let model: AppModel

    var body: some View {
        HStack(spacing: 0) {
            Sidebar(model: model)
                .frame(width: 208)
            Rectangle()
                .fill(Theme.line)
                .frame(width: 1)
                .ignoresSafeArea()
            VStack(spacing: 0) {
                if let notice = model.notice {
                    NoticeBar(model: model, message: notice)
                }
                PageContent(model: model)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
        .background { PageShortcuts(model: model) }
    }
}

/// Command+1 to Command+7 open the pages, in the order of the sidebar.
private struct PageShortcuts: View {
    let model: AppModel

    var body: some View {
        ZStack {
            ForEach(Array(AppModel.Page.allCases.enumerated()), id: \.element) { index, page in
                Button(page.title) { model.page = page }
                    .keyboardShortcut(KeyEquivalent(Character("\(index + 1)")), modifiers: .command)
                    .focusable(false)
            }
        }
        .opacity(0)
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }
}

private struct PageContent: View {
    let model: AppModel

    var body: some View {
        switch model.page {
        case .home: HomeView(model: model)
        case .history: HistoryView(model: model)
        case .vocabulary: RulesView(model: model, kind: .vocabulary).id(RuleKind.vocabulary)
        case .snippets: RulesView(model: model, kind: .snippets).id(RuleKind.snippets)
        case .models: ModelsView(model: model)
        case .files: FilesView(model: model)
        case .settings: SettingsView(model: model)
        }
    }
}
