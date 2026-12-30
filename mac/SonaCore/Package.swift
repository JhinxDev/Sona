// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "SonaCore",
    platforms: [.macOS(.v14)],
    products: [.library(name: "SonaCore", targets: ["SonaCore"])],
    targets: [
        .target(name: "SonaCore"),
        .testTarget(name: "SonaCoreTests", dependencies: ["SonaCore"])
    ],
    swiftLanguageModes: [.v6]
)
