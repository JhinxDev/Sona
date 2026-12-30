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
            if units[index].isDotNetLetterOrDigit {
                if !inWord {
                    count += 1
                    inWord = true
                }
            } else if !(inWord && isJoiner(units[index]) && index + 1 < units.count && units[index + 1].isDotNetLetterOrDigit) {
                inWord = false
            }
        }
        return count
    }

    public static func wordLabel(_ text: String) -> String {
        let words = wordCount(text)
        return words == 1 ? "1 word" : "\(words) words"
    }

    private static func isJoiner(_ unit: UInt16) -> Bool {
        unit.isOne(of: "'’-_.")
    }
}
