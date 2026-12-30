import Foundation

/// Port of the Windows `TextPipeline`. Formatting acts outside literal tokens; it does not invent
/// or paraphrase words. `tests/shared/text-rules*.json` holds the cases both apps must match.
public enum TextPipeline {
    // Code blocks, code spans, URLs, paths, dotted names and calls.
    private static let protected = TextPattern(#"(?m)^[ \t]*```[^\r\n]*\r?\n[\s\S]*?^[ \t]*```[^\r\n]*|^[ \t]*~~~[^\r\n]*\r?\n[\s\S]*?^[ \t]*~~~[^\r\n]*|^(?: {4}|\t)[^\r\n]*(?:\r?\n(?: {4}|\t)[^\r\n]*)*|`[^`]*`|https?://\S+|\S*[/\\]\S+|\b[\w]+[._][\w.]+\b|\b[A-Za-z_]+\([^)]*\)"#)
    private static let filler = TextPattern(#"(?<![\w])(?:um+|uh+|erm|euh+)(?![\w])[, ]*"#, ignoreCase: true)
    private static let repeatedSpace = TextPattern(#"[ \t]{2,}"#)
    private static let spaceBeforePunctuation = TextPattern(#"\s+([,.;:!?])"#)
    // Explicit correction syntax only. Ambiguous natural self-corrections remain visible.
    private static let correction = TextPattern(#"^(.*?)\b(?:correction|corrige)\s*:\s*(.+)$"#, ignoreCase: true, singleLine: true)

    public static func apply(_ transcript: String, preferences: Preferences) -> String {
        if preferences.style == .verbatim { return transcript.dotNetTrimmed }

        var literals: [String] = []
        var text = protected.replacing(transcript) { match, source in
            literals.append(source.substring(with: match.range))
            return placeholder(literals.count - 1)
        }
        if let expansion = snippet(for: text, in: preferences.snippets) { return expansion }
        text = filler.replacing(text, with: "")
        text = applyVocabulary(preferences.vocabulary, to: text)
        text = repeatedSpace.replacing(text, with: " ")
        text = spaceBeforePunctuation.replacing(text) { match, source in source.substring(with: match.range(at: 1)) }
        text = text.trimmingScalars { $0 == " " || $0 == "," }
        text = DictationLayout.apply(text, style: preferences.style)
        text = applyCorrection(to: text)
        for (index, literal) in literals.enumerated() {
            text = text.replacingOccurrences(of: placeholder(index), with: literal, options: .literal)
        }
        return text.dotNetTrimmed
    }

    private static func placeholder(_ index: Int) -> String { "\u{E000}\(index)\u{E001}" }

    /// A snippet expands only when the whole utterance matches an explicit trigger.
    private static func snippet(for text: String, in snippets: [Snippet]) -> String? {
        let spoken = text.dotNetTrimmed
            .trimmingScalars(leading: false) { $0 == "." || $0 == "!" || $0 == "?" }
            .ordinalIgnoreCaseKey
        return snippets.first { $0.trigger.dotNetTrimmed.ordinalIgnoreCaseKey == spoken }?.expansion
    }

    private static func applyVocabulary(_ vocabulary: [Replacement], to text: String) -> String {
        // Longest phrase first; phrases of equal length keep the order of the list.
        let ordered = vocabulary.enumerated().sorted { first, second in
            let (a, b) = (first.element.spoken.utf16.count, second.element.spoken.utf16.count)
            return a == b ? first.offset < second.offset : a > b
        }
        var result = text
        for (_, item) in ordered where !item.spoken.isDotNetBlank {
            guard let pattern = PhraseCache.shared.pattern(for: item.spoken) else { continue }
            result = pattern.replacing(result, with: item.written)
        }
        return result
    }

    private static func applyCorrection(to text: String) -> String {
        guard let match = correction.firstMatch(text) else { return text }
        return (text as NSString).substring(with: match.range(at: 2)).dotNetTrimmed
    }
}
