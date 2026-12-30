import Foundation

public enum ReleaseVersion {
    private static let stableTag = TextPattern(#"\Av(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z"#)

    /// True when `tag` is a stable release tag (`v1.2.3`) above the installed version (`1.2.2`).
    /// Anything that cannot be read is never an update.
    public static func isNewer(_ tag: String, than current: String) -> Bool {
        guard tag.utf16.count <= 64, stableTag.isMatch(tag),
              let release = components(String(tag.dropFirst())),
              let installed = components(current) else { return false }
        return installed.lexicographicallyPrecedes(release)
    }

    /// Reads two to four numbers as .NET `Version` does; a missing one sorts below zero.
    private static func components(_ version: String) -> [Int32]? {
        let parts = version.split(separator: ".", omittingEmptySubsequences: false)
        guard (2...4).contains(parts.count) else { return nil }
        var numbers: [Int32] = []
        for part in parts {
            guard let number = Int32(String(part).dotNetTrimmed), number >= 0 else { return nil }
            numbers.append(number)
        }
        return numbers + Array(repeating: -1, count: 4 - numbers.count)
    }
}
