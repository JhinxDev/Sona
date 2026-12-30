import Foundation

/// Port of the Windows `TextPipeline`. Formatting acts outside literal tokens; it does not invent
/// or paraphrase words. `tests/shared/text-rules*.json` holds the cases both apps must match.
public enum TextPipeline {
    // Code blocks, code spans, URLs, paths, dotted names and calls.
    private static let protected = TextPattern(#"(?m)^[ \t]*```[^\r\n]*\r?\n[\s\S]*?^[ \t]*```[^\r\n]*|^[ \t]*~~~[^\r\n]*\r?\n[\s\S]*?^[ \t]*~~~[^\r\n]*|^(?: {4}|\t)[^\r\n]*(?:\r?\n(?: {4}|\t)[^\r\n]*)*|`[^`]*`|https?://\S+|\S*[/\\]\S+|\b[\w]+[._][\w.]+\b|\b[A-Za-z_]+\([^)]*\)"#)
    // A hyphen or an apostrophe makes it another word, as in "Uh-huh".
    private static let filler = TextPattern(#"(?<![\w]|\w[-'’])(?:um+|uh+|erm|euh+)(?![\w]|[-'’]\w)"#, ignoreCase: true)
    // A mark that closes the words before it, unlike the dot that opens ".NET" or ".5". Used with `match(_:at:)`.
    private static let mark = TextPattern(#"(?>[,.;:!?…]+)(?![\p{L}\p{N}_])"#)
    // A word in small letters only, so "iPhone" keeps its own spelling. Used with `match(_:at:)`.
    private static let plainWord = TextPattern(#"\p{Ll}[\p{Ll}\p{M}'’]*(?![\p{L}\p{M}\p{N}_])"#)
    private static let repeatedSpace = TextPattern(#"[ \t]{2,}"#)
    private static let correctionMarker = TextPattern(#"(?<![\p{L}\p{M}\p{N}_'’-])(?:correction|corrige)\s*:\s*(?=\S)"#, ignoreCase: true)
    private static let sentenceBreak = TextPattern(#"(?:[.!?…]+["'»”’)\]]*|\uE000(?<literal>[0-9]+)\uE001)(?=\s)|\n"#)
    private static let terminator = TextPattern(#"[.!?…]["'»”’)\]]*\z"#)
    // Case matters: "M." is a title, while "5 m." ends a sentence.
    private static let title = TextPattern(#"(?<![\w])(?:Mr|Mrs|Ms|Dr|Prof|Mme|Mlle|M|vs)\.\z"#)

    public static func apply(_ transcript: String, preferences: Preferences) -> String {
        if preferences.style == .verbatim { return transcript.dotNetTrimmed }

        var literals: [String] = []
        var text = protected.replacing(transcript) { match, source in
            literals.append(source.substring(with: match.range))
            return placeholder(literals.count - 1)
        }
        if let expansion = snippet(for: transcript, in: preferences.snippets) { return expansion }
        text = removeFillers(text, french: preferences.language == "fr")
        text = applyVocabulary(preferences.vocabulary, to: text, literals: &literals)
        text = repeatedSpace.replacing(text, with: " ").trimmingScalars { $0 == " " || $0 == "," }
        text = DictationLayout.apply(text, style: preferences.style)
        text = retract(text, literals: literals)
        for (index, literal) in literals.enumerated() {
            text = text.replacingOccurrences(of: placeholder(index), with: literal, options: .literal)
        }
        return text.dotNetTrimmed
    }

    private static func placeholder(_ index: Int) -> String { "\u{E000}\(index)\u{E001}" }

    /// A snippet expands only when the whole utterance matches an explicit trigger, which may hold a
    /// literal such as "node.js".
    private static func snippet(for text: String, in snippets: [Snippet]) -> String? {
        let spoken = text.dotNetTrimmed
            .trimmingScalars(leading: false) { $0 == "." || $0 == "!" || $0 == "?" }
            .ordinalIgnoreCaseKey
        return snippets.first { $0.trigger.dotNetTrimmed.ordinalIgnoreCaseKey == spoken }?.expansion
    }

    /// Takes out hesitations with the spaces and commas that only belonged to them. A space the
    /// recogniser wrote anywhere else, as before ".NET" or a French question mark, stays.
    private static func removeFillers(_ text: String, french: Bool) -> String {
        let fillers = filler.matches(text)
        guard !fillers.isEmpty else { return text }
        let units = Array(text.utf16)
        var output: [UInt16] = []
        var cursor = 0
        var removed = false
        var capital = false
        // "Um, restart it." The capital that opened the sentence moves to the word that opens it now.
        func take(until end: Int) {
            guard cursor < end else { return }
            if capital, plainWord.match(text, at: cursor) != nil {
                output += String(decoding: units[cursor...cursor], as: UTF16.self).ordinalIgnoreCaseKey.map { UInt16($0) }
            } else {
                output.append(units[cursor])
            }
            output += units[(cursor + 1)..<end]
            capital = false
        }
        for found in fillers {
            let start = found.range.location
            let end = start + found.range.length
            // All capitals is an acronym, such as ERM.
            if start < cursor || units[start..<end].allSatisfy(isCapital) { continue }
            take(until: start)
            removed = true
            if isCapital(units[start]), opensSentence(output) { capital = true }
            var next = skipSpaces(units, from: end)
            let spaced = next > end
            let ownComma = next < units.count && units[next].isOne(of: ",")
            if ownComma { next = skipSpaces(units, from: next + 1) }
            let closing = mark.match(text, at: next)
            if let closing, units[next].isOne(of: ".!?…"), opensSentence(output) {
                // "Done. Um. Next." The hesitation was a sentence of its own, so its mark goes too.
                next = skipSpaces(units, from: next + closing.range.length)
            } else if closing != nil {
                trimSpaces(&output)
                // A comma that only set the hesitation off goes with it: "I think, um." keeps one mark.
                if output.last?.isOne(of: ",") == true, units[next].isOne(of: ",.!?…") { output.removeLast() }
                // French writes a space before these marks, and the recogniser wrote it.
                if spaced, !ownComma, units[next].isOne(of: "?!;:"), french || startsLikeEuh(units[start..<end]) {
                    output.append(space)
                }
            } else if next == units.count || units[next].isOne(of: "\r\n") {
                trimSpaces(&output)
            } else if spaced, output.last?.isOne(of: ",.;:!?…") == true {
                output.append(space)
            }
            cursor = next
        }
        guard removed else { return text }
        take(until: units.count)
        let result = String(decoding: output, as: UTF16.self)
        // Nothing but hesitation was said, so no lone mark is left behind.
        return result.unicodeScalars.allSatisfy { $0.isDotNetSpace || $0.isDotNetPunctuation } ? "" : result
    }

    private static let space = UInt16(0x20)

    private static func isCapital(_ unit: UInt16) -> Bool {
        Unicode.Scalar(unit)?.properties.generalCategory == .uppercaseLetter
    }

    private static func startsLikeEuh(_ filler: ArraySlice<UInt16>) -> Bool {
        String(decoding: filler.prefix(2), as: UTF16.self).lowercased() == "eu"
    }

    private static func skipSpaces(_ units: [UInt16], from start: Int) -> Int {
        var index = start
        while index < units.count, units[index].isOne(of: " \t") { index += 1 }
        return index
    }

    private static func trimSpaces(_ units: inout [UInt16]) {
        while units.last?.isOne(of: " \t") == true { units.removeLast() }
    }

    private static func opensSentence(_ units: [UInt16]) -> Bool {
        guard let last = units.last(where: { !$0.isOne(of: " \t\"'»”’)]") }) else { return true }
        return last.isOne(of: ".!?…\n\r")
    }

    private static func applyVocabulary(
        _ vocabulary: [Replacement], to text: String, literals: inout [String]
    ) -> String {
        // Longest phrase first; phrases of equal length keep the order of the list.
        let ordered = vocabulary.enumerated().sorted { first, second in
            let (a, b) = (first.element.spoken.utf16.count, second.element.spoken.utf16.count)
            return a == b ? first.offset < second.offset : a > b
        }
        var result = text
        for (_, item) in ordered where !item.spoken.isDotNetBlank {
            // A literal stays as it was said, unless the vocabulary names exactly that literal.
            let spoken = item.spoken.dotNetTrimmed.ordinalIgnoreCaseKey
            for index in literals.indices where literals[index].ordinalIgnoreCaseKey == spoken {
                literals[index] = item.written
            }
            guard let pattern = PhraseCache.shared.pattern(for: item.spoken) else { continue }
            let units = Array(result.utf16)
            result = pattern.replacing(result) { match, source in
                let end = match.range.location + match.range.length
                return VocabularyRules.splitsContraction(units, at: end) ? source.substring(with: match.range) : item.written
            }
        }
        return result
    }

    /// "Correction:" retracts only the one sentence before it, and only when it opens a sentence of
    /// its own. Anything else, such as "one correction: ...", is ordinary speech and stays whole.
    private static func retract(_ input: String, literals: [String]) -> String {
        var text = input
        var marker = correctionMarker.firstMatch(text)
        while let found = marker {
            let source = text as NSString
            let after = found.range.location + found.range.length
            let before = source.substring(to: found.range.location)
            let said = before.dotNetTrimmedEnd.utf16.count
            let breaks = sentenceBreak.matches(before)
                .filter { endsSentence($0, in: before as NSString, literals: literals) }
                .map { $0.range.location + $0.range.length }
            if said == 0 || !breaks.contains(where: { $0 >= said }) {
                marker = correctionMarker.firstMatch(text, from: after)
                continue
            }
            var start = breaks.last { $0 < said } ?? 0
            if start > 0 {
                let units = Array(before.utf16)
                while Unicode.Scalar(units[start])?.isDotNetSpace == true { start += 1 }
            }
            text = (before as NSString).substring(to: start) + source.substring(from: after)
            marker = correctionMarker.firstMatch(text, from: start)
        }
        return text
    }

    private static func endsSentence(_ found: NSTextCheckingResult, in text: NSString, literals: [String]) -> Bool {
        if text.substring(with: found.range) == "\n" { return true }
        // A URL or path takes its closing full stop into the literal token.
        let literal = found.range(at: 1)
        if literal.location != NSNotFound {
            guard let index = Int(text.substring(with: literal)), literals.indices.contains(index) else { return false }
            return terminator.isMatch(literals[index])
        }
        return !title.isMatch(text.substring(to: found.range.location + found.range.length))
    }
}
