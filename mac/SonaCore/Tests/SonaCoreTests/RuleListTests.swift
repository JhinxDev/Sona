import Foundation
import Testing
@testable import SonaCore

@Suite struct VocabularyRulesTests {
    @Test func readsTermsAndCorrections() throws {
        let rules = try VocabularyRules.parse("FooBar\r\n\n  power shell = PowerShell  \n")
        #expect(rules == [Replacement(spoken: "FooBar", written: "FooBar"), Replacement(spoken: "power shell", written: "PowerShell")])
        #expect(VocabularyRules.format(rules) == "FooBar\npower shell = PowerShell")
        #expect(try VocabularyRules.parse(VocabularyRules.format(rules)) == rules)
    }

    @Test(arguments: [
        ("= x", VocabularyRules.Problem.incomplete),
        ("x =", .incomplete),
        ("term = " + String(repeating: "a", count: 121), .tooLong),
        ("FooBar\nfoobar = FooBar", .duplicate),
        ((0...200).map { "word\($0)" }.joined(separator: "\n"), .tooMany)
    ])
    func refusesWithAMessage(source: String, problem: VocabularyRules.Problem) {
        #expect(throws: problem) { try VocabularyRules.parse(source) }
        #expect(problem.localizedDescription == problem.errorDescription)
    }

    @Test func acceptsExactlyTwoHundred() throws {
        #expect(try VocabularyRules.parse((0..<200).map { "word\($0)" }.joined(separator: "\n")).count == 200)
    }
}

@Suite struct SnippetRulesTests {
    @Test(arguments: [
        Snippet(trigger: "path", expansion: #"C:\new-project"#),
        Snippet(trigger: "literal", expansion: #"keep \n literal"#),
        Snippet(trigger: "lines", expansion: "First.\r\n  Indented.\nLast."),
        Snippet(trigger: "a=b", expansion: "x=y"),
        Snippet(trigger: "spacing", expansion: "  keep both ends  "),
        Snippet(trigger: "trailing", expansion: "ends with a backslash \\")
    ])
    func roundTrips(snippet: Snippet) throws {
        #expect(try SnippetRules.parse(SnippetRules.format([snippet])) == [snippet])
    }

    @Test func pastedWindowsLineEndingsStayOutOfTheText() throws {
        let parsed = try SnippetRules.parse("a = one\r\nb = two\r\n")
        #expect(parsed == [Snippet(trigger: "a", expansion: "one"), Snippet(trigger: "b", expansion: "two")])
    }

    @Test func unknownEscapesStay() throws {
        #expect(try SnippetRules.parse(#"t = a\tb"#) == [Snippet(trigger: "t", expansion: #"a\tb"#)])
    }

    @Test(arguments: [
        ("no separator", SnippetRules.Problem.missingSeparator),
        ("= text", .missingSeparator),
        (#"escaped \= only"#, .missingSeparator),
        ("x =", .invalidLength),
        (String(repeating: "t", count: 121) + " = text", .invalidLength),
        ("t = " + String(repeating: "x", count: 4001), .invalidLength),
        ("Sign = one\nsign = two", .duplicate),
        ((0...200).map { "t\($0) = x" }.joined(separator: "\n"), .tooMany)
    ])
    func refusesWithAMessage(source: String, problem: SnippetRules.Problem) {
        #expect(throws: problem) { try SnippetRules.parse(source) }
        #expect(problem.localizedDescription == problem.errorDescription)
    }
}

@Suite struct TextStatsTests {
    @Test(arguments: [
        ("", 0), ("  ", 0), ("Hello world", 2), ("Don't stop", 2), ("l’été", 1), ("state-of-the-art", 1),
        ("foo_bar = 42", 2), ("version 2.5", 2), ("done. next", 2), ("🎉 party 🎉", 1), ("e\u{301}te\u{301}", 2)
    ])
    func countsWords(text: String, count: Int) {
        #expect(TextStats.wordCount(text) == count)
    }

    @Test func labelsSingularAndPlural() {
        #expect(TextStats.wordLabel("") == "0 words")
        #expect(TextStats.wordLabel("one") == "1 word")
        #expect(TextStats.wordLabel("one two") == "2 words")
    }
}

@Suite struct ReleaseVersionTests {
    @Test(arguments: [
        ("v0.4.0", "0.3.0", true), ("v0.4.0", "0.4.0", false), ("v0.4.0", "0.5.0", false),
        ("v0.10.0", "0.9.9", true), ("v1.0.0", "0.99.99", true), ("v0.4.0", "0.4", true), ("v0.4.0", "0.4.0.0", false),
        ("v0.4.0", " 0.3.0 ", true), ("v0.4.0", "unknown", false), ("v0.4.0", "v0.3.0", false), ("v0.4.0", "0", false),
        ("0.4.0", "0.3.0", false), ("v0.4.0-beta", "0.3.0", false), ("v0.4", "0.3.0", false), ("v00.4.0", "0.3.0", false),
        ("v0.4.0+build", "0.3.0", false), ("v2147483648.0.0", "0.3.0", false), ("v0.4.0/elsewhere", "0.3.0", false),
        ("v0.4.0\n", "0.3.0", false)
    ])
    func comparesStableTags(tag: String, current: String, newer: Bool) {
        #expect(ReleaseVersion.isNewer(tag, than: current) == newer)
    }
}
