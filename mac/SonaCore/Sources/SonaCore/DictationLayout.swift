import Foundation

/// Port of the Windows `DictationLayout`. Transcript line endings are not paragraph decisions: only
/// Clean folds prose lines. Explicit structure and spoken layout commands remain intentional.
enum DictationLayout {
    // Two pound signs around the literal: "\#" would be an escape inside #"..."#.
    private static let structure = TextPattern(##"^\s*(?:[-*+•]\s|\d+[.)]\s|\#{1,6}\s|>|\||[\uE000]\d+[\uE001]\s*$)"##)
    private static let paragraphCommand = TextPattern(#"\b(?:new paragraph|nouveau paragraphe)\b[,.]?"#, ignoreCase: true)
    private static let lineCommand = TextPattern(#"\b(?:new line|nouvelle ligne)\b[,.]?"#, ignoreCase: true)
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
        text = paragraphCommand.replacing(text, with: "\n\n")
        text = lineCommand.replacing(text, with: "\n")
        return lineEdges.replacing(text, with: "\n").dotNetTrimmed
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
