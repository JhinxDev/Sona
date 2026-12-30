import Foundation

// The text rules were written against .NET strings. These helpers keep that behaviour where Swift
// differs: comparisons go code point by code point (no canonical equivalence), "\r\n" is two
// characters, and lengths count UTF-16 code units.

extension Unicode.Scalar {
    /// .NET `char.IsWhiteSpace`.
    var isDotNetSpace: Bool {
        switch value {
        case 0x09...0x0D, 0x20, 0x85, 0xA0, 0x1680, 0x2000...0x200A, 0x2028, 0x2029, 0x202F, 0x205F, 0x3000: true
        default: false
        }
    }

    /// .NET `char.IsPunctuation`, which sees only one code unit: nothing above U+FFFF counts.
    var isDotNetPunctuation: Bool {
        guard value <= 0xFFFF else { return false }
        switch properties.generalCategory {
        case .connectorPunctuation, .dashPunctuation, .openPunctuation, .closePunctuation, .initialPunctuation,
             .finalPunctuation, .otherPunctuation: return true
        default: return false
        }
    }
}

// The .NET `char` tests work on one UTF-16 code unit. A surrogate half is none of these.
extension UInt16 {
    /// .NET `char.IsLetter`.
    var isDotNetLetter: Bool {
        switch Unicode.Scalar(self)?.properties.generalCategory {
        case .uppercaseLetter, .lowercaseLetter, .titlecaseLetter, .modifierLetter, .otherLetter: true
        default: false
        }
    }

    /// .NET `char.IsLetterOrDigit`.
    var isDotNetLetterOrDigit: Bool {
        isDotNetLetter || Unicode.Scalar(self)?.properties.generalCategory == .decimalNumber
    }

    func isOne(of characters: String) -> Bool { characters.utf16.contains(self) }
}

extension String {
    func trimmingScalars(leading: Bool = true, trailing: Bool = true, where remove: (Unicode.Scalar) -> Bool) -> String {
        let scalars = unicodeScalars
        var start = scalars.startIndex
        var end = scalars.endIndex
        if leading {
            while start < end, remove(scalars[start]) { scalars.formIndex(after: &start) }
        }
        if trailing {
            while start < end {
                let last = scalars.index(before: end)
                guard remove(scalars[last]) else { break }
                end = last
            }
        }
        return String(scalars[start..<end])
    }

    /// C# `Trim()`.
    var dotNetTrimmed: String { trimmingScalars { $0.isDotNetSpace } }

    /// C# `TrimEnd()`.
    var dotNetTrimmedEnd: String { trimmingScalars(leading: false) { $0.isDotNetSpace } }

    /// C# `string.IsNullOrWhiteSpace`.
    var isDotNetBlank: Bool { unicodeScalars.allSatisfy { $0.isDotNetSpace } }

    /// C# `Split('\n')`.
    var dotNetLines: [String] {
        unicodeScalars.split(separator: "\n", omittingEmptySubsequences: false).map { String($0) }
    }

    /// What C# `StringComparison.OrdinalIgnoreCase` compares: each code point in upper case,
    /// keeping those whose upper case is not a single code point.
    var ordinalIgnoreCaseKey: [UInt32] {
        unicodeScalars.map { scalar in
            let upper = scalar.properties.uppercaseMapping.unicodeScalars
            guard upper.count == 1, let single = upper.first else { return scalar.value }
            return single.value
        }
    }
}
