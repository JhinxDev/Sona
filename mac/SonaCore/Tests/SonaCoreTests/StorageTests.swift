import Foundation
import Testing
@testable import SonaCore

@Suite struct PreferencesTests {
    @Test func defaults() {
        let preferences = Preferences()
        #expect(preferences.language == "auto" && preferences.model == "auto" && preferences.modelIdleMinutes == 10)
        #expect(preferences.shortcut == .rightCommand && preferences.shortcutMode == .hold && preferences.style == .clean)
        #expect(preferences.autoPaste && preferences.restoreClipboard && preferences.soundEffects)
        #expect(preferences.microphoneID == nil && !preferences.keepHistory && !preferences.checkForUpdates)
        #expect(preferences.appearance == .system && !preferences.onboardingDone)
        #expect(preferences.vocabulary.map(\.spoken) == ["codex", "jhinx", "github", "power shell"])
        #expect(preferences.vocabulary.map(\.written) == ["Codex", "Jhinx", "GitHub", "PowerShell"])
        #expect(preferences.snippets.isEmpty)
        #expect(ShortcutKey.controlShiftSpace.rawValue == "controlShiftSpace")
    }

    @Test func aMissingFileGivesDefaultsAndCanBeSaved() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("new").appendingPathComponent("preferences.json")
            let loaded = PreferencesFile.load(from: url)
            #expect(loaded.status == .missing)
            #expect(loaded.preferences == Preferences())
            var preferences = loaded.preferences
            preferences.language = "fr"
            preferences.microphoneID = "BuiltInMicrophoneDevice"
            preferences.shortcut = .controlShiftSpace
            preferences.vocabulary = [Replacement(spoken: "next cloud", written: "Nextcloud")]
            preferences.snippets = [Snippet(trigger: "sig", expansion: "Line one\nLine two / é 🎉")]
            try PreferencesFile.save(preferences, to: url)
            let reloaded = PreferencesFile.load(from: url)
            #expect(reloaded.status == .loaded)
            #expect(reloaded.preferences == preferences)
            #expect(try FileManager.default.contentsOfDirectory(atPath: url.deletingLastPathComponent().path) == ["preferences.json"])
        }
    }

    @Test func decodingIsTolerant() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("preferences.json")
            let json = """
            {"language":null,"style":"fancy","shortcut":"controlOptionSpace","shortcutMode":"toggle","appearance":"neon",
             "futureSetting":{"a":[1,2]},"autoPaste":false,"modelIdleMinutes":999,"model":"../../other",
             "vocabulary":[null,{"spoken":null,"written":"bad"},{"spoken":"good","written":"GOOD","extra":1}],"snippets":[null,{}]}
            """
            try Data(json.utf8).write(to: url)
            let loaded = PreferencesFile.load(from: url)
            #expect(loaded.status == .loaded)
            var expected = Preferences()
            expected.shortcutMode = .toggle
            expected.autoPaste = false
            expected.modelIdleMinutes = 240
            expected.vocabulary = [Replacement(spoken: "good", written: "GOOD")]
            #expect(loaded.preferences == expected)
        }
    }

    @Test(arguments: [
        "{broken", "", "null", "[]", "12", #"{"autoPaste":"yes"}"#, #"{"style":3}"#,
        #"{"modelIdleMinutes":"10"}"#, #"{"vocabulary":["word"]}"#
    ])
    func aBrokenFileIsNeverOverwritten(broken: String) throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("preferences.json")
            try Data(broken.utf8).write(to: url)
            let loaded = PreferencesFile.load(from: url)
            #expect(loaded.status == .unavailable)
            #expect(loaded.preferences == Preferences())
            #expect(throws: StorageError.preferencesPreserved) { try PreferencesFile.save(loaded.preferences, to: url) }
            #expect(try Data(contentsOf: url) == Data(broken.utf8))
        }
    }

    @Test func aRepairedFileIsProtectedUntilItIsLoadedAgain() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("preferences.json")
            try Data("{broken".utf8).write(to: url)
            let fallback = PreferencesFile.load(from: url).preferences
            let repaired = Data(#"{"language":"fr"}"#.utf8)
            try repaired.write(to: url)
            // The defaults in memory would erase what the person had.
            #expect(throws: StorageError.preferencesPreserved) { try PreferencesFile.save(fallback, to: url) }
            #expect(try Data(contentsOf: url) == repaired)
            let loaded = PreferencesFile.load(from: url)
            #expect(loaded.status == .loaded && loaded.preferences.language == "fr")
            try PreferencesFile.save(loaded.preferences, to: url)
        }
    }

    @Test func damageAfterLoadingStopsTheSave() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("preferences.json")
            try PreferencesFile.save(Preferences(), to: url)
            let loaded = PreferencesFile.load(from: url)
            try Data("{damaged".utf8).write(to: url)
            #expect(throws: StorageError.preferencesPreserved) { try PreferencesFile.save(loaded.preferences, to: url) }
            #expect(try Data(contentsOf: url) == Data("{damaged".utf8))
        }
    }

    @Test func somethingUnreadableIsNotTakenForMissing() throws {
        try withTemporaryDirectory { directory in
            // A folder where the file should be cannot be read on any system.
            let url = directory.appendingPathComponent("preferences.json")
            try FileManager.default.createDirectory(at: url, withIntermediateDirectories: false)
            #expect(PreferencesFile.load(from: url).status == .unavailable)
            #expect(throws: StorageError.preferencesPreserved) { try PreferencesFile.save(Preferences(), to: url) }
        }
    }

    @Test(.enabled(if: canMakeLinks, "This account may not create links."))
    func aLinkThatLeadsNowhereIsNotTakenForMissing() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("preferences.json")
            let target = directory.appendingPathComponent("elsewhere.json")
            try FileManager.default.createSymbolicLink(at: url, withDestinationURL: target)
            #expect(PreferencesFile.load(from: url).status == .unavailable)
            #expect(throws: StorageError.preferencesPreserved) { try PreferencesFile.save(Preferences(), to: url) }
            #expect(try FileManager.default.destinationOfSymbolicLink(atPath: url.path).hasSuffix("elsewhere.json"))
            #expect(!FileManager.default.fileExists(atPath: target.path))
        }
    }

    @Test func normalizeEnforcesTheLimits() {
        var preferences = Preferences()
        preferences.language = "xx"
        preferences.model = "tiny"
        preferences.modelIdleMinutes = -5
        preferences.microphoneID = "  "
        preferences.vocabulary = [
            Replacement(spoken: "Word", written: "first"),
            Replacement(spoken: "word", written: "duplicate"),
            Replacement(spoken: " ", written: "blank"),
            Replacement(spoken: "blank", written: ""),
            Replacement(spoken: String(repeating: "a", count: 121), written: "long"),
            Replacement(spoken: "long", written: String(repeating: "a", count: 121))
        ] + (0..<250).map { Replacement(spoken: "w\($0)", written: "x") }
        preferences.snippets = [
            Snippet(trigger: "a", expansion: String(repeating: "x", count: 4000)),
            Snippet(trigger: "A", expansion: "duplicate"),
            Snippet(trigger: "b", expansion: String(repeating: "x", count: 4001)),
            Snippet(trigger: "c", expansion: " \n ")
        ] + (0..<250).map { Snippet(trigger: "s\($0)", expansion: "x") }
        preferences.normalize()
        #expect(preferences.language == "auto" && preferences.model == "auto" && preferences.modelIdleMinutes == 0)
        #expect(preferences.microphoneID == nil)
        #expect(preferences.vocabulary.count == 200)
        #expect(preferences.vocabulary.first == Replacement(spoken: "Word", written: "first"))
        #expect(preferences.snippets.count == 200)
        #expect(preferences.snippets.first?.expansion.count == 4000)
        #expect(preferences.snippets[1].trigger == "s0")
    }

    @Test func aKnownModelAndLanguageStay() {
        var preferences = Preferences()
        preferences.model = "parakeet-v3"
        preferences.language = "uk"
        preferences.normalize()
        #expect(preferences.model == "parakeet-v3" && preferences.language == "uk")
    }
}

@Suite struct HistoryStoreTests {
    private func item(_ draft: String, original: String = "um original", id: UUID = UUID()) -> HistoryItem {
        HistoryItem(id: id, original: original, draft: draft, inserted: true, appName: "Notes")
    }

    @Test func aMissingFileIsEmptyAndIsNotCreated() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("history.json")
            let items = try HistoryStore.load(from: url)
            #expect(items.isEmpty)
            #expect(!FileManager.default.fileExists(atPath: url.path))
        }
    }

    @Test func roundTripsExactly() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("sub").appendingPathComponent("history.json")
            let items = [item("Voilà, c'est prêt 🎉."), HistoryItem(original: "", draft: "No app name")]
            try HistoryStore.save(items, to: url)
            #expect(try HistoryStore.load(from: url) == items)
            var changed = items
            changed[0].draft = "An intentional correction"
            try HistoryStore.save(changed, to: url)
            #expect(try HistoryStore.load(from: url) == changed)
        }
    }

    @Test func keepsTwoHundredDistinctItems() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("history.json")
            let first = item("first")
            let items = [first, first] + (0..<250).map { item("draft \($0)") }
            try HistoryStore.save(items, to: url)
            let loaded = try HistoryStore.load(from: url)
            #expect(loaded.count == 200)
            #expect(loaded.first == first)
            #expect(Set(loaded.map(\.id)).count == 200)
        }
    }

    @Test func oneLongTextDoesNotStopTheOthersFromBeingSaved() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("history.json")
            // The limit falls between the two halves of the emoji.
            let long = String(repeating: "x", count: 31_999) + "😀 and more"
            let items = [item("short"), item(long, original: long)]
            let fitted = HistoryStore.fitted(items)
            #expect(fitted.shortened)
            #expect(fitted.items.map(\.id) == items.map(\.id))
            #expect(fitted.items[0] == items[0])
            #expect(fitted.items[1].draft == String(repeating: "x", count: 31_999))
            #expect(fitted.items[1].original == fitted.items[1].draft)
            try HistoryStore.save(fitted.items, to: url)
            #expect(try HistoryStore.load(from: url) == fitted.items)
            #expect(!HistoryStore.fitted([item("short")]).shortened)
        }
    }

    @Test func invalidItemsAreRefusedBeforeAnythingIsWritten() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("history.json")
            let zero = UUID(uuid: (0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0))
            for bad in [item(""), item(String(repeating: "x", count: 32_001)), item("x", id: zero),
                        item("x", original: String(repeating: "x", count: 32_001))] {
                #expect(throws: StorageError.invalidDraft) { try HistoryStore.save([bad], to: url) }
            }
            #expect(!FileManager.default.fileExists(atPath: url.path))
        }
    }

    @Test(arguments: [
        "{damaged", "", "null", #"{"unexpected":true}"#, "[null]", #"[{"draft":"no id"}]"#,
        #"[{"id":"00000000-0000-0000-0000-000000000000","createdAt":0,"original":"","draft":"x"}]"#,
        #"[{"id":"5F0C3D3E-8A2B-4C57-9B0E-2D1F6C7A9B10","createdAt":0,"original":"","draft":""}]"#
    ])
    func aDamagedFileIsNeverOverwritten(damaged: String) throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("history.json")
            try HistoryStore.save([item("kept")], to: url)
            let inMemory = try HistoryStore.load(from: url)
            try Data(damaged.utf8).write(to: url)
            #expect(throws: StorageError.historyPreserved) { try HistoryStore.save(inMemory, to: url) }
            #expect(throws: (any Error).self) { try HistoryStore.load(from: url) }
            #expect(throws: StorageError.historyPreserved) { try HistoryStore.save([], to: url) }
            #expect(try Data(contentsOf: url) == Data(damaged.utf8))
        }
    }

    @Test func aFailedLoadHoldsTheFileUntilItLoadsAgain() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("history.json")
            try HistoryStore.save([item("old one"), item("old two")], to: url)
            let good = try Data(contentsOf: url)
            try Data("{half".utf8).write(to: url)
            #expect(throws: (any Error).self) { try HistoryStore.load(from: url) }
            try good.write(to: url)
            // An app that carried on with an empty list must not replace the two old drafts.
            #expect(throws: StorageError.historyPreserved) { try HistoryStore.save([item("new")], to: url) }
            #expect(try Data(contentsOf: url) == good)
            #expect(try HistoryStore.load(from: url).count == 2)
            try HistoryStore.save([item("new")], to: url)
        }
    }

    @Test func oversizedFilesAndHistoriesAreRefused() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("history.json")
            let big = Data(repeating: 0x20, count: 16 * 1024 * 1024 + 1)
            try big.write(to: url)
            #expect(throws: StorageError.historyTooLarge) { try HistoryStore.load(from: url) }
            #expect(throws: StorageError.historyPreserved) { try HistoryStore.save([item("x")], to: url) }
            #expect(try Data(contentsOf: url) == big)

            let other = directory.appendingPathComponent("other.json")
            try HistoryStore.save([item("small")], to: other)
            let before = try Data(contentsOf: other)
            let dense = String(repeating: "語", count: 32_000)
            #expect(throws: StorageError.historyTooLarge) {
                try HistoryStore.save((0..<200).map { _ in item(dense, original: dense) }, to: other)
            }
            #expect(try Data(contentsOf: other) == before)
        }
    }

    @Test func somethingUnreadableThrows() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("history.json")
            try FileManager.default.createDirectory(at: url, withIntermediateDirectories: false)
            #expect(throws: (any Error).self) { try HistoryStore.load(from: url) }
            #expect(throws: StorageError.historyPreserved) { try HistoryStore.save([item("x")], to: url) }
        }
    }

    @Test func searchIgnoresCaseAndAccents() {
        let items = [item("Hello Codex", original: "Bonjour le monde"), item("L'Été arrive", original: "lete arrive")]
        #expect(HistoryStore.search(items, query: "  BONJOUR ") == [items[0]])
        #expect(HistoryStore.search(items, query: "codex") == [items[0]])
        #expect(HistoryStore.search(items, query: "ete") == [items[1]])
        #expect(HistoryStore.search(items, query: "ÉTÉ") == [items[1]])
        #expect(HistoryStore.search(items, query: "absent").isEmpty)
        #expect(HistoryStore.search(items, query: "   ") == items)
    }
}

/// The never-overwrite rule itself. macOS says "no such file" for things that are there, such as a
/// folder opened as a file, so these cases use that error by hand on every system.
@Suite struct FileGateTests {
    private let noSuchFile: any Error = CocoaError(.fileReadNoSuchFile)
    private let data = Data("new".utf8)

    @Test func theErrorAloneDoesNotProveAFileIsMissing() throws {
        try withTemporaryDirectory { directory in
            let file = directory.appendingPathComponent("file.json")
            try Data("old".utf8).write(to: file)
            #expect(!FileGate.isMissing(noSuchFile, at: file))
            #expect(!FileGate.isMissing(noSuchFile, at: directory))
            #expect(FileGate.isMissing(noSuchFile, at: directory.appendingPathComponent("absent.json")))
            #expect(!FileGate.isMissing(CocoaError(.fileReadNoPermission), at: directory.appendingPathComponent("absent.json")))
        }
    }

    @Test func somethingThereIsNotReplacedAfterSuchAnError() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("file.json")
            try Data("old".utf8).write(to: url)
            let gate = FileGate()
            #expect(throws: StorageError.historyPreserved) {
                try gate.replace(url, with: data, refusal: .historyPreserved) { throw noSuchFile }
            }
            #expect(try Data(contentsOf: url) == Data("old".utf8))
        }
    }

    @Test func somethingThereStaysHeldAfterSuchAnErrorOnReading() throws {
        try withTemporaryDirectory { directory in
            let url = directory.appendingPathComponent("file.json")
            try Data("old".utf8).write(to: url)
            let gate = FileGate()
            #expect(throws: (any Error).self) { try gate.read(url) { () -> Int in throw noSuchFile } }
            #expect(throws: StorageError.historyPreserved) {
                try gate.replace(url, with: data, refusal: .historyPreserved) {}
            }
            #expect(try Data(contentsOf: url) == Data("old".utf8))
        }
    }

    @Test func aFailedWriteIsNotHeldAgainstTheFile() throws {
        try withTemporaryDirectory { directory in
            // A folder in the way makes the write itself fail after the check has passed.
            let url = directory.appendingPathComponent("file.json")
            try FileManager.default.createDirectory(at: url, withIntermediateDirectories: false)
            let gate = FileGate()
            var failure: (any Error)?
            do { try gate.replace(url, with: data, refusal: .historyPreserved) {} } catch { failure = error }
            #expect(failure != nil && !(failure is StorageError), "got \(String(describing: failure))")
            try FileManager.default.removeItem(at: url)
            try gate.replace(url, with: data, refusal: .historyPreserved) {}
            #expect(try Data(contentsOf: url) == data)
        }
    }
}
