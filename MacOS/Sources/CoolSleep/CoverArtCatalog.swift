import Foundation

struct AlbumIdentity: Hashable, Sendable {
    let artist: String
    let title: String

    init?(artist: String?, title: String?) {
        guard let artist = artist?.trimmingCharacters(in: .whitespacesAndNewlines),
              let title = title?.trimmingCharacters(in: .whitespacesAndNewlines),
              !Self.normalized(artist).isEmpty, !Self.normalized(title).isEmpty else { return nil }
        self.artist = artist
        self.title = title
    }

    func matches(artist: String, title: String) -> Bool {
        Self.normalized(self.artist) == Self.normalized(artist)
            && Self.normalized(self.title) == Self.normalized(title)
    }

    private static func normalized(_ value: String) -> String {
        let folded = value.folding(options: [.caseInsensitive, .diacriticInsensitive, .widthInsensitive], locale: nil)
        return String(String.UnicodeScalarView(folded.unicodeScalars.filter { CharacterSet.alphanumerics.contains($0) }))
    }
}

actor CoverArtCatalog {
    static let shared = CoverArtCatalog()

    private struct SearchResults: Decodable {
        struct ReleaseGroup: Decodable {
            struct Credit: Decodable {
                let name: String
                let joinphrase: String?
            }

            let id: UUID
            let title: String
            let artistCredit: [Credit]

            enum CodingKeys: String, CodingKey {
                case id, title
                case artistCredit = "artist-credit"
            }

            var artist: String { artistCredit.map { $0.name + ($0.joinphrase ?? "") }.joined() }
        }

        let releaseGroups: [ReleaseGroup]

        enum CodingKeys: String, CodingKey {
            case releaseGroups = "release-groups"
        }
    }

    private final class CachedArtwork {
        let artwork: AlbumArtwork?

        init(_ artwork: AlbumArtwork?) { self.artwork = artwork }
    }

    private let session: URLSession
    private let cache = NSCache<NSString, CachedArtwork>()
    private let clock = ContinuousClock()
    private var lastSearch: ContinuousClock.Instant?

    init() {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.httpShouldSetCookies = false
        configuration.timeoutIntervalForRequest = 7
        configuration.timeoutIntervalForResource = 12
        session = URLSession(configuration: configuration)
        cache.countLimit = 24
        cache.totalCostLimit = 32 * 1024 * 1024
    }

    func artwork(for album: AlbumIdentity) async throws -> AlbumArtwork? {
        let key = "\(album.artist.count):\(album.artist)\(album.title)" as NSString
        if let cached = cache.object(forKey: key) { return cached.artwork }

        // MusicBrainz asks clients to send at most one request per second.
        while let lastSearch, clock.now < lastSearch + .seconds(1) {
            try await clock.sleep(until: lastSearch + .seconds(1))
        }
        try Task.checkCancellation()
        lastSearch = clock.now

        let release = try await matchingRelease(for: album)
        let artwork: AlbumArtwork?
        if let release {
            artwork = try await frontCover(for: release)
        } else {
            artwork = nil
        }
        try Task.checkCancellation()
        let imageBytes = artwork.map { $0.image.bytesPerRow * $0.image.height } ?? 0
        cache.setObject(CachedArtwork(artwork), forKey: key, cost: imageBytes)
        return artwork
    }

    private func matchingRelease(for album: AlbumIdentity) async throws -> UUID? {
        func quoted(_ phrase: String) -> String {
            "\"" + phrase.replacingOccurrences(of: "\\", with: "\\\\").replacingOccurrences(of: "\"", with: "\\\"") + "\""
        }

        var search = URLComponents()
        search.scheme = "https"
        search.host = "musicbrainz.org"
        search.path = "/ws/2/release-group"
        search.queryItems = [
            URLQueryItem(name: "query", value: "\(quoted(album.title)) AND artist:\(quoted(album.artist))"),
            URLQueryItem(name: "fmt", value: "json"),
            URLQueryItem(name: "limit", value: "12")
        ]
        search.percentEncodedQuery = search.percentEncodedQuery?.replacingOccurrences(of: "+", with: "%2B")
        guard let url = search.url else { throw URLError(.badURL) }

        var request = URLRequest(url: url)
        request.setValue("CoolSleep/0.1.1 (macOS album artwork display)", forHTTPHeaderField: "User-Agent")
        let (data, response) = try await session.data(for: request)
        guard let http = response as? HTTPURLResponse else { throw URLError(.badServerResponse) }
        guard http.statusCode == 200 else { throw HTTPFailure(service: "MusicBrainz", status: http.statusCode) }
        return try Self.matchingReleaseID(in: data, for: album)
    }

    static func matchingReleaseID(in data: Data, for album: AlbumIdentity) throws -> UUID? {
        let releases = try JSONDecoder().decode(SearchResults.self, from: data).releaseGroups
        return releases.first { album.matches(artist: $0.artist, title: $0.title) }?.id
    }

    private func frontCover(for id: UUID) async throws -> AlbumArtwork? {
        let release = "https://coverartarchive.org/release-group/\(id.uuidString.lowercased())"
        for size in [1200, 500] {
            guard let url = URL(string: "\(release)/front-\(size)") else { throw URLError(.badURL) }
            let (data, response) = try await session.data(from: url)
            guard let http = response as? HTTPURLResponse else { throw URLError(.badServerResponse) }
            switch http.statusCode {
            case 200: return AlbumArtwork(data: data)
            case 404: continue
            default: throw HTTPFailure(service: "Cover Art Archive", status: http.statusCode)
            }
        }
        return nil
    }

    private struct HTTPFailure: Error {
        let service: String
        let status: Int
    }
}
