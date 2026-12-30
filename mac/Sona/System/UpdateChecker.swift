import Foundation
import SonaCore

/// Asks GitHub for the newest release. Sends nothing about the user and installs nothing by itself.
enum UpdateChecker {
    enum Status: Equatable, Sendable {
        case unknown, checking, current
        case available(version: String, page: URL)
        case failed
    }

    private struct Release: Decodable {
        let tag_name: String
        let html_url: URL
        let assets: [Asset]
        struct Asset: Decodable { let name: String }
    }

    static func check(current: String) async -> Status {
        guard let url = URL(string: "https://api.github.com/repos/JhinxDev/Sona/releases/latest") else { return .failed }
        var request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 20)
        request.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        request.setValue("Sona", forHTTPHeaderField: "User-Agent")
        guard let (data, response) = try? await URLSession(configuration: .ephemeral).data(for: request),
              (response as? HTTPURLResponse)?.statusCode == 200, data.count < 4_000_000,
              let release = try? JSONDecoder().decode(Release.self, from: data),
              release.html_url.host() == "github.com" else { return .failed }
        // A release without a Mac installer is not an update for this Mac.
        guard release.assets.contains(where: { $0.name.hasSuffix(".dmg") }),
              ReleaseVersion.isNewer(release.tag_name, than: current) else { return .current }
        return .available(version: release.tag_name, page: release.html_url)
    }
}
