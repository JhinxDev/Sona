// swift-tools-version: 6.2
import PackageDescription

let package = Package(
    name: "SonaSpeech",
    platforms: [.macOS(.v14)],
    products: [
        .library(name: "SonaSpeech", targets: ["SonaSpeech"]),
        .executable(name: "sona-speech-check", targets: ["SpeechCheck"])
    ],
    dependencies: [
        // No traits: Sona needs speech recognition only, not the voices or speaker labels.
        .package(url: "https://github.com/FluidInference/FluidAudio.git", exact: "0.18.8", traits: [])
    ],
    targets: [
        // The same whisper.cpp build the Windows version uses.
        .binaryTarget(
            name: "whisper",
            url: "https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-b5907-xcframework.zip",
            checksum: "2482ad38f3c8f25a0521d284c9ad3e5838aaa812f57c936f32624b9b7b1bc36c"
        ),
        .target(
            name: "SonaSpeech",
            dependencies: ["whisper", .product(name: "FluidAudio", package: "FluidAudio")]
        ),
        .executableTarget(name: "SpeechCheck", dependencies: ["SonaSpeech"])
    ]
)
