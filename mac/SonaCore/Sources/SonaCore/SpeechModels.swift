import Foundation

public struct SpeechModel: Sendable, Identifiable, Hashable {
    public enum Engine: String, Sendable { case parakeet, whisper }

    public let id: String
    public let name: String
    public let summary: String
    public let engine: Engine
    /// Size of the download.
    public let bytes: Int64
    /// The file, address and hash of a single-file model; nil where the engine downloads its own.
    public let fileName: String?
    public let url: URL?
    public let sha256: String?
    public let needsAppleSilicon: Bool
    public let licence: String
}

public enum SpeechModelCatalog {
    public static let all: [SpeechModel] = [
        SpeechModel(
            id: "parakeet-v3", name: "Parakeet TDT 0.6B v3",
            summary: "NVIDIA Parakeet. Fast and accurate, 25 European languages. Needs Apple silicon.",
            engine: .parakeet, bytes: 483_000_000, fileName: nil, url: nil, sha256: nil,
            needsAppleSilicon: true, licence: "CC-BY-4.0"),
        whisper(
            id: "whisper-base", name: "Whisper Base",
            summary: "Smallest download. Quick, with more mistakes.",
            file: "ggml-base-q5_1.bin", bytes: 59_707_625,
            sha256: "422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898"),
        whisper(
            id: "whisper-small", name: "Whisper Small",
            summary: "A balance of size, speed and accuracy.",
            file: "ggml-small-q5_1.bin", bytes: 190_085_487,
            sha256: "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb"),
        whisper(
            id: "whisper-turbo", name: "Whisper Large v3 Turbo",
            summary: "The most accurate Whisper model here. Larger and slower.",
            file: "ggml-large-v3-turbo-q5_0.bin", bytes: 574_041_195,
            sha256: "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2")
    ]

    public static func model(id: String) -> SpeechModel? {
        all.first { $0.id == id }
    }

    public static func recommended(appleSilicon: Bool) -> SpeechModel {
        let id = appleSilicon ? "parakeet-v3" : "whisper-small"
        guard let model = model(id: id) else { preconditionFailure("The catalog has no \(id).") }
        return model
    }

    /// The model to run for a saved preference: the named one if this Mac can run it, else the
    /// recommended one. "auto" and unknown names resolve to the recommended one.
    public static func resolve(_ preference: String, appleSilicon: Bool) -> SpeechModel {
        if let chosen = model(id: preference), appleSilicon || !chosen.needsAppleSilicon { return chosen }
        return recommended(appleSilicon: appleSilicon)
    }

    private static func whisper(id: String, name: String, summary: String, file: String, bytes: Int64, sha256: String) -> SpeechModel {
        SpeechModel(
            id: id, name: name, summary: summary, engine: .whisper, bytes: bytes, fileName: file,
            url: URL(string: "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + file),
            sha256: sha256, needsAppleSilicon: false, licence: "MIT")
    }
}

public struct SpeechLanguage: Sendable, Identifiable, Hashable {
    public let code: String
    public let name: String
    public var id: String { code }

    /// Automatic detection, English, French, then the other languages Whisper and Parakeet share.
    public static let all: [SpeechLanguage] = [
        ("auto", "Automatic"), ("en", "English"), ("fr", "French"),
        ("bg", "Bulgarian"), ("hr", "Croatian"), ("cs", "Czech"), ("da", "Danish"), ("nl", "Dutch"),
        ("et", "Estonian"), ("fi", "Finnish"), ("de", "German"), ("el", "Greek"), ("hu", "Hungarian"),
        ("it", "Italian"), ("lv", "Latvian"), ("lt", "Lithuanian"), ("mt", "Maltese"), ("pl", "Polish"),
        ("pt", "Portuguese"), ("ro", "Romanian"), ("ru", "Russian"), ("sk", "Slovak"), ("sl", "Slovenian"),
        ("es", "Spanish"), ("sv", "Swedish"), ("uk", "Ukrainian")
    ].map { SpeechLanguage(code: $0.0, name: $0.1) }
}
