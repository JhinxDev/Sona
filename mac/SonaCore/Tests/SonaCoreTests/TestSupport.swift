import Foundation
@testable import SonaCore

/// A fresh folder per test, so the never-overwrite guard of one test cannot reach another.
func withTemporaryDirectory(_ body: (URL) throws -> Void) throws {
    let directory = FileManager.default.temporaryDirectory.appendingPathComponent("sonacore-" + UUID().uuidString)
    try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
    defer { try? FileManager.default.removeItem(at: directory) }
    try body(directory)
}

extension String {
    /// Swift treats composed and decomposed accents as equal; the shared rules must not.
    func isExactly(_ other: String) -> Bool { unicodeScalars.elementsEqual(other.unicodeScalars) }
}

/// Windows lets only some accounts create symbolic links.
let canMakeLinks: Bool = {
    let link = FileManager.default.temporaryDirectory.appendingPathComponent("sonacore-link-" + UUID().uuidString)
    defer { try? FileManager.default.removeItem(at: link) }
    do {
        try FileManager.default.createSymbolicLink(at: link, withDestinationURL: link.appendingPathExtension("target"))
        return true
    } catch {
        return false
    }
}()
