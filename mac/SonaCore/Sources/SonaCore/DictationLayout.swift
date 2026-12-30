import Foundation

/// Port of the Windows `DictationLayout`. Transcript line endings are not paragraph decisions: only
/// Clean folds prose lines. Explicit structure and spoken layout commands remain intentional.
enum DictationLayout {
    // Two pound signs around the literal: "\#" would be an escape inside #"..."#.
    private static let structure = TextPattern(##"^\s*(?:[-*+•]\s|\d+[.)]\s|\#{1,6}\s|>|\||[\uE000]\d+[\uE001]\s*$)"##)
    // "Add a new line of code" talks about a line. After a determiner or possessive, before "of" or
    // "de", or as part of a hyphenated word, the phrase stays as ordinary words. French phrases look
    // only at French determiners, because "a" in "il y a" is a verb.
    private static let frenchDeterminers = "un|une|le|la|les|ce|cet|cette|ces|chaque|notre|votre|nos|vos|mon|ma|mes|ton|ta|tes|son|sa|ses|leur|leurs|quel|quelle|aucun|aucune|autre|de|du|au"
    private static let allDeterminers = "a|an|the|this|that|these|those|each|every|another|any|some|no|its|our|my|your|his|her|their|whose|which|brand|" + frenchDeterminers
    private static let paragraphCommand = SpokenCommand(english: "new paragraph", french: "nouveau paragraphe")
    private static let lineCommand = SpokenCommand(english: "new line", french: "nouvelle ligne")
    private static let sentenceEnd = TextPattern(#"(?<=[.!?]) +(?=[\p{Lu}\p{N}])"#)
    private static let word = TextPattern(#"\S+"#)
    private static let abbreviation = TextPattern(#"\b(?:Mr|Mrs|Ms|Dr|Prof|Sr|Jr|St|vs|etc)\.$"#, ignoreCase: true)
    private static let lineEdges = TextPattern(#"[ \t]*\n[ \t]*"#)

    // Long single-topic dictations are cut into reading chunks at sentence ends.
    private static let wordsBeforeSplitting = 150
    private static let shortestParagraph = 90
    private static let shortestRemainder = 30

    static func apply(_ input: String, style: DraftStyle) -> String {
        var text = input
            .replacingOccurrences(of: "\r\n", with: "\n", options: .literal)
            .replacingOccurrences(of: "\r", with: "\n", options: .literal)
        if style == .clean { text = fold(text) }
        // Expand after folding so an explicit single line break is never lost.
        text = paragraphCommand.expanding(text, to: "\n\n")
        text = lineCommand.expanding(text, to: "\n")
        return lineEdges.replacing(text, with: "\n").dotNetTrimmed
    }

    /// A layout command in both languages. The Windows app checks the words before it with a
    /// look-behind over any number of spaces, which ICU does not allow, so they are checked here.
    private struct SpokenCommand: Sendable {
        private let phrase: TextPattern
        private let afterDeterminer = SpokenCommand.afterOne(of: DictationLayout.allDeterminers)
        private let afterFrenchDeterminer = SpokenCommand.afterOne(of: DictationLayout.frenchDeterminers)
        private let afterPossessive = TextPattern(#"[\p{L}]['’]s[ \t]+\z"#, ignoreCase: true)

        init(english: String, french: String) {
            phrase = TextPattern(
                #"(?<![\p{L}\p{M}\p{N}_-])(?:("# + english + ")|" + french + ")"
                    + #"(?![\p{L}\p{M}\p{N}_-])(?![ \t]+(?:of|de)(?![\p{L}\p{M}\p{N}_-])|[ \t]+d['’])[,.]?"#,
                ignoreCase: true)
        }

        private static func afterOne(of determiners: String) -> TextPattern {
            TextPattern(#"(?<![\p{L}\p{M}\p{N}_-])(?:"# + determiners + #")[ \t]+["“«]?[ \t]*\z"#, ignoreCase: true)
        }

        func expanding(_ text: String, to lineBreaks: String) -> String {
            phrase.replacing(text) { match, source in
                let before = source.substring(to: match.range.location)
                let determiner = match.range(at: 1).location == NSNotFound ? afterFrenchDeterminer : afterDeterminer
                let named = determiner.isMatch(before) || afterPossessive.isMatch(before)
                return named ? source.substring(with: match.range) : lineBreaks
            }
        }
    }

    private static func fold(_ text: String) -> String {
        var output: [String] = []
        var prose: [String] = []
        func flush() {
            guard !prose.isEmpty else { return }
            output.append(paragraphs(prose.joined(separator: " ")))
            prose.removeAll()
        }
        for line in text.dotNetLines {
            if line.isDotNetBlank {
                flush()
                if let last = output.last, !last.isEmpty { output.append("") }
            } else if structure.isMatch(line) {
                flush()
                output.append(line.dotNetTrimmedEnd)
            } else {
                prose.append(line.dotNetTrimmed)
            }
        }
        flush()
        return output.joined(separator: "\n").dotNetTrimmed
    }

    private static func paragraphs(_ text: String) -> String {
        let words = word.matches(text)
        guard words.count >= wordsBeforeSplitting else { return text }
        let source = text as NSString
        var result: [String] = []
        var start = 0
        var wordIndex = 0
        var paragraphFirstWord = 0
        for boundary in sentenceEnd.matches(text) {
            let end = boundary.range.location
            let preceding = source.substring(with: NSRange(location: start, length: end - start))
            while wordIndex < words.count, words[wordIndex].range.location < end { wordIndex += 1 }
            if wordIndex - paragraphFirstWord < shortestParagraph || abbreviation.isMatch(preceding)
                || words.count - wordIndex < shortestRemainder { continue }
            result.append(preceding)
            start = end + boundary.range.length
            paragraphFirstWord = wordIndex
        }
        result.append(source.substring(from: start))
        return result.joined(separator: "\n\n")
    }
}
