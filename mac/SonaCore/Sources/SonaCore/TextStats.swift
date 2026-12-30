import Foundation

/// Small local text statistics. No text is stored or transmitted.
public enum TextStats {
    /// Counts letter and digit runs; apostrophes, hyphens, underscores and dots join a word.
    public static func wordCount(_ text: String) -> Int {
        // UTF-16 units, as the Windows app counts: a surrogate half is never a letter.
        let units = Array(text.utf16)
        var count = 0
        var inWord = false
        for index in units.indices {
            if isLetterOrDigit(units[index]) {
                if !inWord {
                    count += 1
                    inWord = true
                }
            } else if !(inWord && isJoiner(units[index]) && index + 1 < units.count && isLetterOrDigit(units[index + 1])) {
                inWord = false
            }
        }
        return count
    }

    public static func wordLabel(_ text: String) -> String {
        let words = wordCount(text)
        return words == 1 ? "1 word" : "\(words) words"
    }

    private static func isLetterOrDigit(_ unit: UInt16) -> Bool {
        guard let scalar = Unicode.Scalar(unit) else { return false }
        switch scalar.properties.generalCategory {
        case .uppercaseLetter, .lowercaseLetter, .titlecaseLetter, .modifierLetter, .otherLetter, .decimalNumber: return true
        default: return false
        }
    }

    private static func isJoiner(_ unit: UInt16) -> Bool {
        // ' ’ - _ .
        unit == 0x27 || unit == 0x2019 || unit == 0x2D || unit == 0x5F || unit == 0x2E
    }
}
