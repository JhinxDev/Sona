import Foundation

public enum StorageError: LocalizedError, Equatable, Sendable {
    case preferencesPreserved, historyPreserved, invalidDraft, historyTooLarge

    public var errorDescription: String? {
        switch self {
        case .preferencesPreserved:
            "Saved preferences could not be read. Temporary defaults are in use. Your saved file is preserved; "
                + "restore access or repair the file, then restart Sona before saving settings."
        case .historyPreserved: "Saved drafts could not be verified. The existing file was preserved."
        case .invalidDraft: "A draft exceeds the history limit or is invalid. The existing file was preserved."
        case .historyTooLarge: "History exceeds the 16 MiB storage limit. The existing file was preserved."
        }
    }
}

/// Keeps a file that could not be read from ever being replaced. A failed read holds the path until
/// a later read succeeds, so defaults loaded in its place cannot be saved over it.
final class FileGate: @unchecked Sendable {
    private let lock = NSLock()
    private var held: Set<String> = []

    func read<Value>(_ url: URL, _ body: () throws -> Value) throws -> Value {
        lock.lock()
        defer { lock.unlock() }
        do {
            let value = try body()
            held.remove(key(url))
            return value
        } catch {
            if Self.isMissing(error) { held.remove(key(url)) } else { held.insert(key(url)) }
            throw error
        }
    }

    /// Reads the existing file again with `verify`, then replaces it atomically. The new bytes are
    /// written beside it and flushed before they take its place.
    func replace(_ url: URL, with data: Data, refusal: StorageError, verify: () throws -> Void) throws {
        lock.lock()
        defer { lock.unlock() }
        if held.contains(key(url)) { throw refusal }
        do {
            try verify()
        } catch where Self.isMissing(error) {
            // Nothing to preserve.
        } catch {
            held.insert(key(url))
            throw refusal
        }
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try data.write(to: url, options: .atomic)
    }

    // The default Mac volume ignores case. Holding too much on other volumes is harmless.
    private func key(_ url: URL) -> String { url.standardizedFileURL.path.lowercased() }

    static func isMissing(_ error: any Error) -> Bool {
        let error = error as NSError
        return error.domain == NSCocoaErrorDomain
            && (error.code == CocoaError.Code.fileReadNoSuchFile.rawValue || error.code == CocoaError.Code.fileNoSuchFile.rawValue)
    }

    /// At most `limit + 1` bytes, so an oversized file is recognised without loading all of it.
    static func contents(of url: URL, limit: Int) throws -> Data {
        let file = try FileHandle(forReadingFrom: url)
        defer { try? file.close() }
        var data = Data()
        while data.count <= limit, let chunk = try file.read(upToCount: limit + 1 - data.count), !chunk.isEmpty {
            data.append(chunk)
        }
        return data
    }
}
