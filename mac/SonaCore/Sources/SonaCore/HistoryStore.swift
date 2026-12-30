import Foundation

public struct HistoryItem: Codable, Sendable, Identifiable, Equatable {
    public let id: UUID
    public let createdAt: Date
    public var original: String
    public var draft: String
    public var inserted: Bool
    public var appName: String?

    public init(id: UUID = UUID(), createdAt: Date = Date(), original: String, draft: String,
                inserted: Bool = false, appName: String? = nil) {
        self.id = id
        self.createdAt = createdAt
        self.original = original
        self.draft = draft
        self.inserted = inserted
        self.appName = appName
    }

    public init(from decoder: any Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        id = try values.decode(UUID.self, forKey: .id)
        createdAt = try values.decode(Date.self, forKey: .createdAt)
        original = try values.decode(String.self, forKey: .original)
        draft = try values.decode(String.self, forKey: .draft)
        inserted = try values.decodeIfPresent(Bool.self, forKey: .inserted) ?? false
        appName = try values.decodeIfPresent(String.self, forKey: .appName)
    }
}

/// The drafts kept on this Mac, newest first as the caller orders them. A file that cannot be read,
/// parsed or verified is never overwritten.
public enum HistoryStore {
    public static let capacity = 200
    static let maximumCharacters = 32_000
    static let maximumBytes = 16 * 1024 * 1024

    private static let gate = FileGate()
    private static let zeroID = UUID(uuid: (0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0))

    /// A missing file is an empty history; anything else that cannot be read throws.
    public static func load(from url: URL) throws -> [HistoryItem] {
        do {
            return try gate.read(url) { try read(url) }
        } catch where FileGate.isMissing(error, at: url) {
            return []
        }
    }

    public static func save(_ items: [HistoryItem], to url: URL) throws {
        guard items.allSatisfy(isValid) else { throw StorageError.invalidDraft }
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.withoutEscapingSlashes]
        let data = try encoder.encode(bounded(items))
        guard data.count <= maximumBytes else { throw StorageError.historyTooLarge }
        try gate.replace(url, with: data, refusal: .historyPreserved) { _ = try read(url) }
    }

    /// Drafts whose text holds `query`, ignoring case and accents. A blank query keeps everything.
    public static func search(_ items: [HistoryItem], query: String) -> [HistoryItem] {
        let needle = query.dotNetTrimmed
        guard !needle.isEmpty else { return items }
        let options: String.CompareOptions = [.caseInsensitive, .diacriticInsensitive]
        return items.filter {
            $0.draft.range(of: needle, options: options) != nil || $0.original.range(of: needle, options: options) != nil
        }
    }

    static func bounded(_ items: [HistoryItem]) -> [HistoryItem] {
        var seen: Set<UUID> = []
        return Array(items.filter { isValid($0) && seen.insert($0.id).inserted }.prefix(capacity))
    }

    private static func isValid(_ item: HistoryItem) -> Bool {
        item.id != zeroID
            && item.original.utf16.count <= maximumCharacters
            && !item.draft.isEmpty && item.draft.utf16.count <= maximumCharacters
    }

    private static func read(_ url: URL) throws -> [HistoryItem] {
        let data = try FileGate.contents(of: url, limit: maximumBytes)
        guard data.count <= maximumBytes else { throw StorageError.historyTooLarge }
        let items = try JSONDecoder().decode([HistoryItem].self, from: data)
        guard items.allSatisfy(isValid) else { throw StorageError.historyPreserved }
        return bounded(items)
    }
}
