import Foundation

/// The limits shared by the editors, the preferences file and the agent interface.
enum RuleLimits {
    static let entries = 200
    static let phrase = 120
    static let expansion = 4000
}

/// Vocabulary as bulk text: one `spoken phrase = exact spelling` per line.
/// A line without "=" is a term that only fixes its own capitalisation.
public enum VocabularyRules {
    public enum Problem: LocalizedError, Equatable, Sendable {
        case incomplete, tooLong, duplicate, tooMany

        public var errorDescription: String? {
            switch self {
            case .incomplete: "Add an exact term, or use spoken phrase = exact spelling."
            case .tooLong: "Vocabulary terms and spellings must fit in 120 characters."
            case .duplicate: "Each vocabulary term or spoken correction must be unique."
            case .tooMany: "Keep at most 200 vocabulary entries."
            }
        }
    }

    public static func parse(_ text: String) throws -> [Replacement] {
        var result: [Replacement] = []
        var seen: Set<[UInt32]> = []
        for raw in text.dotNetLines where !raw.isDotNetBlank {
            let line = raw.dotNetTrimmed
            let scalars = line.unicodeScalars
            var spoken = line
            var written = line
            if let equals = scalars.firstIndex(of: "=") {
                spoken = String(scalars[..<equals]).dotNetTrimmed
                written = String(scalars[scalars.index(after: equals)...]).dotNetTrimmed
            }
            if spoken.isEmpty || written.isEmpty { throw Problem.incomplete }
            if spoken.utf16.count > RuleLimits.phrase || written.utf16.count > RuleLimits.phrase { throw Problem.tooLong }
            guard seen.insert(spoken.ordinalIgnoreCaseKey).inserted else { throw Problem.duplicate }
            result.append(Replacement(spoken: spoken, written: written))
            if result.count > RuleLimits.entries { throw Problem.tooMany }
        }
        return result
    }

    /// "don" must not rewrite "don't", nor "it" the start of "it's". A longer word keeps its
    /// possessive, so "jhinx's" is still corrected. `end` is where the match stops.
    static func splitsContraction(_ units: [UInt16], at end: Int) -> Bool {
        guard end + 1 < units.count, units[end].isOne(of: "'’"), units[end + 1].isDotNetLetter else { return false }
        if units[end + 1].isOne(of: "tT"), end + 2 == units.count || !units[end + 2].isDotNetLetterOrDigit { return true }
        var start = end
        while start > 0, units[start - 1].isDotNetLetterOrDigit { start -= 1 }
        return end - start == 1 || end - start == 2
    }

    public static func format(_ vocabulary: [Replacement]) -> String {
        vocabulary
            .map { $0.spoken == $0.written ? $0.spoken : "\($0.spoken) = \($0.written)" }
            .joined(separator: "\n")
    }
}
