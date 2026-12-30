import SonaCore
import SwiftUI

/// Vocabulary and snippets are both a two column list, so one editor serves them.
enum RuleKind: Hashable {
    case vocabulary, snippets

    struct Pair: Equatable {
        var first: String
        var second: String
    }

    var title: String { self == .vocabulary ? "Vocabulary" : "Snippets" }

    var detail: String {
        switch self {
        case .vocabulary: "Names and words Sona should spell your way."
        case .snippets: "Say a short phrase and Sona writes a longer text you use often."
        }
    }

    var firstColumn: String { self == .vocabulary ? "Heard as" : "You say" }
    var secondColumn: String { self == .vocabulary ? "Written as" : "Sona writes" }
    var firstPrompt: String { self == .vocabulary ? "kube control" : "my address" }
    var secondPrompt: String { self == .vocabulary ? "Same as heard" : "The full text. Option+Return starts a new line." }
    var addLabel: String { self == .vocabulary ? "Add Word" : "Add Snippet" }
    var emptyTitle: String { self == .vocabulary ? "No words yet" : "No snippets yet" }
    var samplePrompt: String { self == .vocabulary ? "Type a sentence as you would say it" : "Type a phrase you added" }

    var emptyText: String {
        switch self {
        case .vocabulary: "Add a name or a word that comes out wrong. Fill only the first column to fix its capitals."
        case .snippets: "Add a phrase such as “my address” and the text it should become."
        }
    }

    func rows(in preferences: Preferences) -> [RuleRow] {
        switch self {
        case .vocabulary: preferences.vocabulary.map { RuleRow(first: $0.spoken, second: $0.written) }
        case .snippets: preferences.snippets.map { RuleRow(first: $0.trigger, second: $0.expansion) }
        }
    }

    func saved(in preferences: Preferences) -> [Pair] {
        rows(in: preferences).map { Pair(first: $0.first, second: $0.second) }
    }

    /// A row as it is written to the settings.
    private func pair(_ row: RuleRow) -> Pair {
        let first = row.first.trimmingCharacters(in: .whitespacesAndNewlines)
        switch self {
        case .vocabulary:
            let second = row.second.trimmingCharacters(in: .whitespacesAndNewlines)
            return Pair(first: first, second: second.isEmpty ? first : second)
        case .snippets:
            return Pair(first: first, second: row.second)
        }
    }

    func write(_ rows: [RuleRow], into preferences: inout Preferences) {
        let pairs = rows.map { pair($0) }
        switch self {
        case .vocabulary: preferences.vocabulary = pairs.map { Replacement(spoken: $0.first, written: $0.second) }
        case .snippets: preferences.snippets = pairs.map { Snippet(trigger: $0.first, expansion: $0.second) }
        }
    }

    /// What the settings would keep of these rows. The rules of the app decide, not this editor.
    func accepted(_ rows: [RuleRow]) -> [Pair] {
        var check = Preferences()
        write(rows, into: &check)
        check.normalize()
        return saved(in: check)
    }

    /// The reason for every row that would be left out.
    func problems(in rows: [RuleRow]) -> [RuleRow.ID: String] {
        let kept = accepted(rows)
        var next = 0
        var problems: [RuleRow.ID: String] = [:]
        for row in rows {
            let wanted = pair(row)
            if next < kept.count, kept[next] == wanted {
                next += 1
            } else if !(row.first.isEmpty && row.second.isEmpty) {
                problems[row.id] = reason(for: wanted, keptBefore: next)
            }
        }
        return problems
    }

    private func reason(for pair: Pair, keptBefore: Int) -> String {
        let blankSecond = pair.second.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        if pair.first.isEmpty || blankSecond {
            return self == .vocabulary ? "Add what Sona hears, in the first column." : "Fill in both columns."
        }
        let tooLong = pair.first.utf16.count > 120 || pair.second.utf16.count > (self == .vocabulary ? 120 : 4000)
        switch self {
        case .vocabulary:
            let problem: VocabularyRules.Problem = tooLong ? .tooLong : keptBefore >= 200 ? .tooMany : .duplicate
            return problem.localizedDescription
        case .snippets:
            let problem: SnippetRules.Problem = tooLong ? .invalidLength : keptBefore >= 200 ? .tooMany : .duplicate
            return problem.localizedDescription
        }
    }
}

struct RuleRow: Identifiable, Equatable {
    let id = UUID()
    var first: String
    var second: String
}

private struct RuleCell: Hashable {
    var row: RuleRow.ID
    var isSecond: Bool
}

struct RulesView: View {
    let model: AppModel
    let kind: RuleKind
    @Environment(\.stage) private var stage
    @State private var rows: [RuleRow] = []
    @State private var selection: Set<RuleRow.ID> = []
    @State private var sample = ""
    @FocusState private var focus: RuleCell?

    /// The rows the Remove button takes away: the one being typed in, else the selected ones.
    private var chosen: Set<RuleRow.ID> {
        if let focus { [focus.row] } else { selection }
    }

    var body: some View {
        let problems = kind.problems(in: rows)
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: kind.title, detail: kind.detail)
            table(problems)
            bar(problems)
            TryRules(model: model, kind: kind, sample: $sample)
        }
        .padding(.horizontal, 20)
        .padding(.bottom, 20)
        .onAppear(perform: appear)
        .onChange(of: rows) { save() }
        .onChange(of: kind.saved(in: model.preferences)) { _, saved in
            // Changed somewhere else, for example by the command line.
            if saved != kind.accepted(rows) { rows = kind.rows(in: model.preferences) }
        }
    }

    private func table(_ problems: [RuleRow.ID: String]) -> some View {
        Table(rows, selection: $selection) {
            TableColumn(kind.firstColumn) { row in
                cell(row.id, isSecond: false, problem: problems[row.id])
            }
            TableColumn(kind.secondColumn) { row in
                cell(row.id, isSecond: true, problem: nil)
            }
        }
        .alternatingRowBackgrounds(.disabled)
        .scrollContentBackground(.hidden)
        .fieldSurface()
        .overlay {
            if rows.isEmpty {
                ContentUnavailableView {
                    Label(kind.emptyTitle, systemImage: kind == .vocabulary ? "character.book.closed" : "text.badge.plus")
                } description: {
                    Text(kind.emptyText)
                } actions: {
                    Button(kind.addLabel, action: add).prominent()
                }
            }
        }
        .onDeleteCommand(perform: remove)
    }

    private func cell(_ id: RuleRow.ID, isSecond: Bool, problem: String?) -> some View {
        HStack(spacing: 6) {
            TextField(
                isSecond ? kind.secondPrompt : kind.firstPrompt, text: text(id, isSecond: isSecond),
                axis: isSecond && kind == .snippets ? .vertical : .horizontal)
                .textFieldStyle(.plain)
                .lineLimit(1...4)
                .font(Theme.detail)
                .focused($focus, equals: RuleCell(row: id, isSecond: isSecond))
                .accessibilityLabel(isSecond ? kind.secondColumn : kind.firstColumn)
            if let problem {
                Image(systemName: "exclamationmark.triangle.fill")
                    .foregroundStyle(Theme.warning)
                    .help(problem)
                    .accessibilityLabel(problem)
            }
        }
        .padding(.vertical, 4)
    }

    private func bar(_ problems: [RuleRow.ID: String]) -> some View {
        HStack(spacing: 8) {
            Button(action: add) { Label(kind.addLabel, systemImage: "plus") }
            Button(action: remove) { Label("Remove", systemImage: "minus") }
                .disabled(chosen.isEmpty)
            if let row = rows.first(where: { problems[$0.id] != nil }), let problem = problems[row.id] {
                StatusLine(
                    text: row.first.isEmpty ? "Not saved. \(problem)" : "“\(row.first.prefix(30))” is not saved. \(problem)",
                    symbol: "exclamationmark.triangle.fill", color: Theme.warning)
            }
            Spacer(minLength: 8)
            Text("Saved as you type")
                .font(Theme.small)
                .foregroundStyle(Theme.secondary)
        }
    }

    private func text(_ id: RuleRow.ID, isSecond: Bool) -> Binding<String> {
        Binding(
            get: {
                guard let row = rows.first(where: { $0.id == id }) else { return "" }
                return isSecond ? row.second : row.first
            },
            set: { value in
                guard let index = rows.firstIndex(where: { $0.id == id }) else { return }
                if isSecond { rows[index].second = value } else { rows[index].first = value }
            })
    }

    private func appear() {
        rows = kind.rows(in: model.preferences)
        sample = stage.trySample
        if stage.typedRule.count == 2 {
            rows.append(RuleRow(first: stage.typedRule[0], second: stage.typedRule[1]))
        }
    }

    private func save() {
        var next = model.preferences
        kind.write(rows, into: &next)
        next.normalize()
        if next != model.preferences { model.preferences = next }
    }

    private func add() {
        let row = RuleRow(first: "", second: "")
        rows.append(row)
        selection = [row.id]
        Task {
            // The table needs a moment to show the new row before it can take the cursor.
            try? await Task.sleep(for: .milliseconds(80))
            focus = RuleCell(row: row.id, isSecond: false)
        }
    }

    private func remove() {
        let doomed = chosen
        focus = nil
        selection = []
        rows.removeAll { doomed.contains($0.id) }
    }
}

/// Shows what the rules do to a sentence, with the same code a dictation uses.
private struct TryRules: View {
    let model: AppModel
    let kind: RuleKind
    @Binding var sample: String

    var body: some View {
        let result = TextPipeline.apply(sample, preferences: model.preferences)
        VStack(alignment: .leading, spacing: 8) {
            Text("Try it")
                .font(Theme.heading)
                .foregroundStyle(Theme.text)
                .accessibilityAddTraits(.isHeader)
            HStack(alignment: .firstTextBaseline, spacing: 12) {
                TextField(kind.samplePrompt, text: $sample, axis: .vertical)
                    .textFieldStyle(.plain)
                    .lineLimit(1...3)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 7)
                    .fieldSurface()
                    .frame(maxWidth: .infinity)
                Image(systemName: "arrow.right")
                    .foregroundStyle(Theme.secondary)
                    .accessibilityHidden(true)
                Text(result.isEmpty ? "The result appears here." : result)
                    .foregroundStyle(result.isEmpty ? Theme.secondary : Theme.text)
                    .lineLimit(3)
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .accessibilityLabel("Result: \(result)")
            }
            if model.preferences.style == .verbatim {
                StatusLine(
                    text: "Your text style is Verbatim, so nothing is replaced.",
                    symbol: "info.circle", color: Theme.accent)
            } else if kind == .snippets {
                Text("A snippet is used when you say its phrase on its own.")
                    .font(Theme.small)
                    .foregroundStyle(Theme.secondary)
            }
        }
        .padding(14)
        .background(Theme.panel, in: .rect(cornerRadius: 10))
    }
}
