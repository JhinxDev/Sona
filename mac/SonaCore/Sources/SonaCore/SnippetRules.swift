import Foundation

/// Snippets as bulk text: one `trigger = expanded text` per line. Inside either side, `\n`, `\r`,
/// `\\` and `\=` stand for a line break, a carriage return, a backslash and an equals sign.
public enum SnippetRules {
    public enum Problem: LocalizedError, Equatable, Sendable {
        case missingSeparator, invalidLength, duplicate, tooMany

        public var errorDescription: String? {
            switch self {
            case .missingSeparator: "Use trigger = expanded text on each line."
            case .invalidLength: "Use a trigger up to 120 characters and expanded text up to 4000."
            case .duplicate: "Each snippet trigger must be unique."
            case .tooMany: "Keep at most 200 snippets."
            }
        }
    }

    public static func format(_ snippets: [Snippet]) -> String {
        snippets.map { "\(encode($0.trigger)) = \(encode($0.expansion))" }.joined(separator: "\n")
    }

    public static func parse(_ text: String) throws -> [Snippet] {
        var result: [Snippet] = []
        var seen: Set<[UInt32]> = []
        for raw in text.dotNetLines where !raw.isDotNetBlank {
            var line = raw.unicodeScalars[...]
            // A pasted "\r\n" line ending, not part of the text: a real one is written \r.
            if line.last == "\r" { line = line.dropLast() }
            guard let separator = separator(in: line), separator != line.startIndex else { throw Problem.missingSeparator }
            let trigger = decode(String(line[..<separator]).dotNetTrimmed)
            var encoded = line[line.index(after: separator)...]
            if encoded.first == " " { encoded = encoded.dropFirst() }
            let expansion = decode(String(encoded))
            if trigger.isDotNetBlank || trigger.utf16.count > RuleLimits.phrase
                || expansion.isDotNetBlank || expansion.utf16.count > RuleLimits.expansion {
                throw Problem.invalidLength
            }
            guard seen.insert(trigger.ordinalIgnoreCaseKey).inserted else { throw Problem.duplicate }
            result.append(Snippet(trigger: trigger, expansion: expansion))
            if result.count > RuleLimits.entries { throw Problem.tooMany }
        }
        return result
    }

    /// The first "=" that is not escaped.
    private static func separator(in line: Substring.UnicodeScalarView) -> String.Index? {
        var escaped = false
        for index in line.indices {
            if escaped { escaped = false } else if line[index] == "\\" { escaped = true } else if line[index] == "=" { return index }
        }
        return nil
    }

    private static func encode(_ text: String) -> String {
        var result = ""
        for scalar in text.unicodeScalars {
            switch scalar {
            case "\\": result += #"\\"#
            case "\r": result += #"\r"#
            case "\n": result += #"\n"#
            case "=": result += #"\="#
            default: result.unicodeScalars.append(scalar)
            }
        }
        return result
    }

    private static func decode(_ text: String) -> String {
        var result = ""
        var escaped = false
        for scalar in text.unicodeScalars {
            if escaped {
                escaped = false
                switch scalar {
                case "n": result += "\n"
                case "r": result += "\r"
                case "\\": result += "\\"
                case "=": result += "="
                default:
                    result += "\\"
                    result.unicodeScalars.append(scalar)
                }
            } else if scalar == "\\" {
                escaped = true
            } else {
                result.unicodeScalars.append(scalar)
            }
        }
        if escaped { result += "\\" }
        return result
    }
}
