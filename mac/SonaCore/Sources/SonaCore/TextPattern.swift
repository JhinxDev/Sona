import Foundation

/// A compiled regular expression that reads line ends as .NET does: only "\n" ends a line.
/// All ranges are UTF-16, so text is cut with `NSString`.
struct TextPattern: Sendable {
    private let regex: NSRegularExpression

    init?(checking pattern: String, ignoreCase: Bool = false, singleLine: Bool = false) {
        var options: NSRegularExpression.Options = [.useUnixLineSeparators]
        if ignoreCase { options.insert(.caseInsensitive) }
        if singleLine { options.insert(.dotMatchesLineSeparators) }
        guard let regex = try? NSRegularExpression(pattern: pattern, options: options) else { return nil }
        self.regex = regex
    }

    /// For patterns written in the source: a pattern that does not compile is a programming error.
    init(_ pattern: String, ignoreCase: Bool = false, singleLine: Bool = false) {
        guard let compiled = TextPattern(checking: pattern, ignoreCase: ignoreCase, singleLine: singleLine) else {
            preconditionFailure("Invalid pattern: \(pattern)")
        }
        self = compiled
    }

    func matches(_ text: String) -> [NSTextCheckingResult] {
        regex.matches(in: text, range: NSRange(location: 0, length: text.utf16.count))
    }

    func firstMatch(_ text: String) -> NSTextCheckingResult? {
        regex.firstMatch(in: text, range: NSRange(location: 0, length: text.utf16.count))
    }

    func isMatch(_ text: String) -> Bool { firstMatch(text) != nil }

    /// The first match from `start` on. As in .NET, look-behinds still see what comes before it.
    func firstMatch(_ text: String, from start: Int) -> NSTextCheckingResult? {
        regex.firstMatch(in: text, options: .withTransparentBounds,
                         range: NSRange(location: start, length: text.utf16.count - start))
    }

    /// A match that starts exactly at `start`, as .NET's `\G` asks.
    func match(_ text: String, at start: Int) -> NSTextCheckingResult? {
        regex.firstMatch(in: text, options: [.anchored, .withTransparentBounds],
                         range: NSRange(location: start, length: text.utf16.count - start))
    }

    func replacing(_ text: String, _ transform: (NSTextCheckingResult, NSString) -> String) -> String {
        let found = matches(text)
        guard !found.isEmpty else { return text }
        let source = text as NSString
        var result = ""
        var copied = 0
        for match in found {
            result += source.substring(with: NSRange(location: copied, length: match.range.location - copied))
            result += transform(match, source)
            copied = match.range.location + match.range.length
        }
        result += source.substring(from: copied)
        return result
    }

    /// Inserts `literal` as it is: "$" and "\" have no special meaning.
    func replacing(_ text: String, with literal: String) -> String {
        replacing(text) { _, _ in literal }
    }
}

/// Compiles each vocabulary phrase once.
final class PhraseCache: @unchecked Sendable {
    static let shared = PhraseCache()
    private let lock = NSLock()
    private var patterns: [[UInt32]: TextPattern] = [:]

    /// Matches the phrase as whole words, ignoring case.
    func pattern(for phrase: String) -> TextPattern? {
        let key = phrase.unicodeScalars.map(\.value)
        lock.lock()
        defer { lock.unlock() }
        if let cached = patterns[key] { return cached }
        let source = #"(?<![\w])"# + NSRegularExpression.escapedPattern(for: phrase) + #"(?![\w])"#
        guard let pattern = TextPattern(checking: source, ignoreCase: true) else { return nil }
        // 200 entries at most are in use at a time; edited ones must not pile up forever.
        if patterns.count >= 512 { patterns.removeAll() }
        patterns[key] = pattern
        return pattern
    }
}
