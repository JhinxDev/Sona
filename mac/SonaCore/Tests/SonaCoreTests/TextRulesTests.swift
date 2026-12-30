import Foundation
import Testing
@testable import SonaCore

/// One case of `tests/shared/text-rules*.json`, which the Windows tests read as well.
struct SharedCase: Sendable, CustomTestStringConvertible {
    let file: String
    let name: String
    let style: String
    let vocabulary: [Replacement]
    let snippets: [Snippet]
    let input: String
    let expected: String
    let language: String

    var testDescription: String { "\(file): \(name)" }
}

enum SharedRules {
    // Strict on purpose: a misspelt key must fail, not read as empty.
    private struct Word: Decodable { let spoken, written: String }
    private struct Short: Decodable { let trigger, expansion: String }
    private struct Raw: Decodable {
        let name, style: String
        let vocabulary: [Word]
        let snippets: [Short]
        let input, expected: String
        let language: String?
    }

    // <root>/mac/SonaCore/Tests/SonaCoreTests/<this file>
    static let folder = URL(fileURLWithPath: #filePath)
        .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        .deletingLastPathComponent().deletingLastPathComponent()
        .appendingPathComponent("tests")
        .appendingPathComponent("shared")

    static func files() throws -> [URL] {
        try FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil)
            .filter { $0.lastPathComponent.hasPrefix("text-rules") && $0.pathExtension == "json" }
            .sorted { $0.lastPathComponent < $1.lastPathComponent }
    }

    static func load() throws -> [SharedCase] {
        try files().flatMap { file in
            try JSONDecoder().decode([Raw].self, from: Data(contentsOf: file)).map { raw in
                SharedCase(file: file.lastPathComponent, name: raw.name, style: raw.style,
                           vocabulary: raw.vocabulary.map { Replacement(spoken: $0.spoken, written: $0.written) },
                           snippets: raw.snippets.map { Snippet(trigger: $0.trigger, expansion: $0.expansion) },
                           input: raw.input, expected: raw.expected, language: raw.language ?? "auto")
            }
        }
    }

    /// Empty when loading fails; `caseFilesLoad` reports why.
    static let cases = (try? load()) ?? []
}

@Suite struct TextRulesTests {
    @Test func caseFilesLoad() throws {
        let cases = try SharedRules.load()
        #expect(cases.filter { $0.file == "text-rules.json" }.count >= 45)
        #expect(Set(cases.map(\.testDescription)).count == cases.count, "Case names are unique within a file.")
        for testCase in cases {
            #expect(DraftStyle(rawValue: testCase.style) != nil, "\(testCase.testDescription) has an unknown style.")
        }
    }

    @Test(arguments: SharedRules.cases)
    func sharedCase(_ testCase: SharedCase) throws {
        var preferences = Preferences()
        preferences.style = try #require(DraftStyle(rawValue: testCase.style))
        preferences.vocabulary = testCase.vocabulary
        preferences.snippets = testCase.snippets
        preferences.language = testCase.language
        let result = TextPipeline.apply(testCase.input, preferences: preferences)
        #expect(result.isExactly(testCase.expected), "got \(result.debugDescription), expected \(testCase.expected.debugDescription)")
    }

    @Test func manyLiteralsAreRestoredInPlace() {
        let input = (1...12).map { "`code um \($0)`" }.joined(separator: " and ")
        #expect(TextPipeline.apply(input, preferences: Preferences()) == input)
    }

    @Test func rangesSurviveEmojiAndDecomposedAccents() {
        var preferences = Preferences()
        preferences.vocabulary = [Replacement(spoken: "github", written: "GitHub")]
        // A decomposed "é" and two surrogate pairs ahead of the match.
        let input = "👩‍💻 e\u{301}crit sur github 🎉, um, voilà ."
        #expect(TextPipeline.apply(input, preferences: preferences).isExactly("👩‍💻 e\u{301}crit sur GitHub 🎉, voilà ."))
    }

    // The Windows app does this with a look-behind that ICU cannot run, so the Mac has its own code.
    @Test(arguments: [
        ("add a new line", "add a new line"),
        ("add the \u{201C}new line\u{201D}", "add the \u{201C}new line\u{201D}"),
        ("Ajoute une « nouvelle ligne »", "Ajoute une « nouvelle ligne »"),
        ("Apple\u{2019}s New Line, today", "Apple\u{2019}s New Line, today"),
        ("area new line done", "area\ndone"),
        ("a new line then new line then more", "a new line then\nthen more")
    ])
    func commandsAfterADeterminerStayWords(input: String, expected: String) {
        var preferences = Preferences()
        preferences.style = .notes
        #expect(TextPipeline.apply(input, preferences: preferences).isExactly(expected))
    }

    @Test func theFrenchSpaceFollowsTheChosenLanguage() {
        var preferences = Preferences()
        #expect(TextPipeline.apply("Alors um ?", preferences: preferences) == "Alors?")
        preferences.language = "fr"
        #expect(TextPipeline.apply("Alors um ?", preferences: preferences) == "Alors ?")
    }

    @Test func vocabularyIsReadAgainAfterAChange() {
        var preferences = Preferences()
        preferences.vocabulary = [Replacement(spoken: "kay", written: "K")]
        #expect(TextPipeline.apply("kay", preferences: preferences) == "K")
        preferences.vocabulary = [Replacement(spoken: "kay", written: "Kay")]
        #expect(TextPipeline.apply("kay", preferences: preferences) == "Kay")
    }
}
