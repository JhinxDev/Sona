import SonaCore
import SwiftUI

struct HistoryView: View {
    @Bindable var model: AppModel
    @Environment(\.stage) private var stage
    @State private var query = ""
    @State private var selection: HistoryItem.ID? = nil
    @State private var confirmsDeleteAll = false
    @State private var searchRequest = 0

    private var found: [HistoryItem] { HistoryStore.search(model.history, query: query) }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            if model.history.isEmpty {
                HistoryEmptyState(model: model)
            } else {
                if !model.preferences.keepHistory {
                    HistoryOffBar(model: model)
                }
                GeometryReader { space in
                    HStack(spacing: 0) {
                        list
                            .frame(width: space.size.width < 660 ? 220 : 300)
                        Rectangle()
                            .fill(Theme.line)
                            .frame(width: 1)
                        detail
                            .frame(maxWidth: .infinity, maxHeight: .infinity)
                    }
                }
            }
        }
        .onAppear {
            query = stage.historyQuery
            if selection == nil { selection = model.history.first?.id }
        }
        .confirmationDialog("Delete the whole history?", isPresented: $confirmsDeleteAll) {
            Button("Delete All", role: .destructive) { model.deleteAllHistory() }
            Button("Cancel", role: .cancel) {}
        } message: {
            Text("Every saved dictation is removed from this Mac. This cannot be undone.")
        }
    }

    private var list: some View {
        VStack(spacing: 0) {
            SearchField(text: $query, prompt: "Search history", focusRequest: searchRequest)
                .background {
                    Button("Search history") { searchRequest += 1 }
                        .keyboardShortcut("f")
                        .focusable(false)
                        .opacity(0)
                        .accessibilityHidden(true)
                }
                .padding(.horizontal, 12)
                .padding(.bottom, 8)
            HistoryList(items: found, selection: $selection, delete: delete)
            HStack {
                Text(found.count == 1 ? "1 dictation" : "\(found.count) dictations")
                    .monospacedDigit()
                    .font(Theme.small)
                    .foregroundStyle(Theme.secondary)
                Spacer(minLength: 8)
                Button("Delete All…") { confirmsDeleteAll = true }
                    .controlSize(.small)
            }
            .padding(12)
        }
    }

    @ViewBuilder
    private var detail: some View {
        if let item = found.first(where: { $0.id == selection }) ?? found.first {
            HistoryDetail(model: model, item: item, delete: delete)
                .id(item.id)
        } else {
            ContentUnavailableView.search(text: query)
        }
    }

    private func delete(_ id: HistoryItem.ID) {
        // The next one down takes its place, so several can be deleted in a row.
        let items = found
        var next: HistoryItem.ID?
        if let index = items.firstIndex(where: { $0.id == id }) {
            if index + 1 < items.count {
                next = items[index + 1].id
            } else if index > 0 {
                next = items[index - 1].id
            }
        }
        model.deleteHistory([id])
        selection = next
    }
}

private struct HistoryList: View {
    let items: [HistoryItem]
    @Binding var selection: HistoryItem.ID?
    let delete: @MainActor (HistoryItem.ID) -> Void

    private struct Day: Identifiable {
        let id: Date
        var items: [HistoryItem]
    }

    /// History is newest first, so each day is one run of entries.
    private var days: [Day] {
        var result: [Day] = []
        for item in items {
            let start = Calendar.current.startOfDay(for: item.createdAt)
            if result.last?.id == start {
                result[result.count - 1].items.append(item)
            } else {
                result.append(Day(id: start, items: [item]))
            }
        }
        return result
    }

    var body: some View {
        List(selection: $selection) {
            ForEach(days) { day in
                Section {
                    ForEach(day.items) { item in
                        HistoryRow(item: item)
                            .tag(item.id)
                    }
                } header: {
                    Text(Wording.day(day.id))
                        .font(.system(size: 12, weight: .semibold))
                }
            }
        }
        .listStyle(.inset)
        .scrollContentBackground(.hidden)
        .onDeleteCommand {
            if let selection { delete(selection) }
        }
    }
}

private struct HistoryRow: View {
    let item: HistoryItem

    var body: some View {
        VStack(alignment: .leading, spacing: 3) {
            Text(item.draft)
                .font(Theme.detail)
                .lineLimit(2)
            // System styles, so the text turns white on the selected row.
            Text("\(item.createdAt.formatted(date: .omitted, time: .shortened))  \(item.appName ?? "")")
                .monospacedDigit()
                .font(Theme.small)
                .foregroundStyle(.secondary)
                .lineLimit(1)
        }
        .padding(.vertical, 4)
        .accessibilityElement(children: .combine)
    }
}

private struct HistoryDetail: View {
    let model: AppModel
    let item: HistoryItem
    let delete: @MainActor (HistoryItem.ID) -> Void

    private var origin: String {
        let app = item.appName ?? "an app"
        return item.inserted ? "Pasted into \(app)" : "Dictated in \(app)"
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            VStack(alignment: .leading, spacing: 3) {
                Text(item.createdAt.formatted(date: .complete, time: .shortened))
                    .font(Theme.heading)
                    .foregroundStyle(Theme.text)
                    .accessibilityAddTraits(.isHeader)
                Text("\(origin), \(TextStats.wordLabel(item.draft))")
                    .monospacedDigit()
                    .font(Theme.detail)
                    .foregroundStyle(Theme.secondary)
            }
            ScrollView {
                VStack(alignment: .leading, spacing: 16) {
                    Text(item.draft)
                        .lineSpacing(4)
                        .foregroundStyle(Theme.text)
                        .textSelection(.enabled)
                    if item.original != item.draft {
                        DisclosureGroup("What Sona heard") {
                            Text(item.original)
                                .lineSpacing(4)
                                .foregroundStyle(Theme.secondary)
                                .textSelection(.enabled)
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .padding(.top, 6)
                        }
                        .font(Theme.detail)
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(14)
            }
            .fieldSurface()
            HStack(spacing: 8) {
                CopyButton(model: model, text: item.draft, isProminent: true)
                Button("Open in Home") { model.open(item) }
                Spacer(minLength: 8)
                Button("Delete", role: .destructive) { delete(item.id) }
            }
        }
        .padding(.horizontal, 16)
        .padding(.bottom, 16)
    }
}

private struct HistoryOffBar: View {
    @Bindable var model: AppModel

    var body: some View {
        HStack(spacing: 12) {
            StatusLine(
                text: "History is off, so new dictations are not added.",
                symbol: "pause.circle", color: Theme.accent)
            Spacer(minLength: 8)
            Toggle("Keep history", isOn: $model.preferences.keepHistory)
                .toggleStyle(.switch)
                .controlSize(.small)
                .tint(Theme.filled)
                .font(Theme.detail)
        }
        .padding(12)
        .background(Theme.panel, in: .rect(cornerRadius: 10))
        .padding(.horizontal, 16)
        .padding(.bottom, 10)
    }
}

private struct HistoryEmptyState: View {
    @Bindable var model: AppModel

    var body: some View {
        ContentUnavailableView {
            Label(model.preferences.keepHistory ? "Nothing here yet" : "History is off", systemImage: "clock")
        } description: {
            Text(model.preferences.keepHistory
                ? "Your next dictation appears here. The history stays on this Mac."
                : "Turn it on to find earlier dictations here. Up to 200 are kept, as text only, on this Mac.")
        } actions: {
            Toggle("Keep history on this Mac", isOn: $model.preferences.keepHistory)
                .toggleStyle(.switch)
                .tint(Theme.filled)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}
