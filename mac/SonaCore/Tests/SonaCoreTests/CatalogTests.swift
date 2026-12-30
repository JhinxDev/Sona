import Testing
@testable import SonaCore

@Suite struct CatalogTests {
    @Test func modelsArePinned() throws {
        let all = SpeechModelCatalog.all
        #expect(all.map(\.id) == ["parakeet-v3", "whisper-base", "whisper-small", "whisper-turbo"])
        let parakeet = try #require(SpeechModelCatalog.model(id: "parakeet-v3"))
        #expect(parakeet.engine == .parakeet && parakeet.needsAppleSilicon && parakeet.url == nil)
        #expect(parakeet.bytes == 483_000_000 && parakeet.licence == "CC-BY-4.0")
        for model in all where model.engine == .whisper {
            let hash = try #require(model.sha256)
            #expect(hash.count == 64 && hash.allSatisfy(\.isHexDigit), "\(model.id)")
            #expect(model.url?.absoluteString == "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + (model.fileName ?? ""))
            #expect(!model.needsAppleSilicon && model.licence == "MIT" && model.bytes > 0)
        }
    }

    @Test func recommendsAndResolvesForTheMac() {
        #expect(SpeechModelCatalog.recommended(appleSilicon: true).id == "parakeet-v3")
        #expect(SpeechModelCatalog.recommended(appleSilicon: false).id == "whisper-small")
        #expect(SpeechModelCatalog.resolve("auto", appleSilicon: true).id == "parakeet-v3")
        #expect(SpeechModelCatalog.resolve("parakeet-v3", appleSilicon: false).id == "whisper-small")
        #expect(SpeechModelCatalog.resolve("whisper-turbo", appleSilicon: false).id == "whisper-turbo")
        #expect(SpeechModelCatalog.resolve("whisper-base", appleSilicon: true).id == "whisper-base")
        #expect(SpeechModelCatalog.resolve("gone", appleSilicon: false).id == "whisper-small")
        for preference in SpeechModelCatalog.all.map(\.id) + ["auto", ""] {
            #expect(!SpeechModelCatalog.resolve(preference, appleSilicon: false).needsAppleSilicon)
        }
    }

    @Test func languages() {
        let codes = SpeechLanguage.all.map(\.code)
        #expect(Array(codes.prefix(3)) == ["auto", "en", "fr"])
        #expect(Set(codes).count == codes.count)
        #expect(codes.count == 26)
        #expect(SpeechLanguage.all.allSatisfy { !$0.name.isEmpty })
    }
}
