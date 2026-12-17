import Foundation

struct NowPlaying {
    let title: String
    let bundleIdentifier: String?
    let artist: String?
    let album: String?
    let artwork: AlbumArtwork?
    let isPlaying: Bool
    let duration: TimeInterval?
    let position: TimeInterval?
    let referenceDate: Date
    let rate: Double

    func elapsed(at date: Date) -> TimeInterval? {
        guard let position else { return nil }
        let advancement = isPlaying ? max(0, date.timeIntervalSince(referenceDate)) * rate : 0
        return min(duration ?? .infinity, max(0, position + advancement))
    }
}

struct MediaRemoteUpdates {
    private var fields: [String: Any] = [:]
    private(set) var track: NowPlaying?

    mutating func apply(_ line: String, receivedAt: Date = .now) -> Bool {
        guard let event = (try? JSONSerialization.jsonObject(with: Data(line.utf8))) as? [String: Any],
              event["type"] as? String == "data",
              let isDiff = event["diff"] as? Bool,
              let payload = event["payload"] as? [String: Any] else {
            return false
        }

        if !isDiff { fields.removeAll() }
        for (key, value) in payload {
            fields[key] = value is NSNull ? nil : value
        }

        guard let title = text("title"), let isPlaying = fields["playing"] as? Bool else {
            track = nil
            return true
        }

        let rate = number("playbackRate") ?? 1
        let hasNewPosition = !isDiff || payload["elapsedTimeMicros"] != nil || payload["timestampEpochMicros"] != nil
        let position: TimeInterval?
        let referenceDate: Date
        if hasNewPosition || track == nil {
            position = seconds("elapsedTimeMicros").flatMap { $0 >= 0 ? $0 : nil }
            // Some players update their position without providing a fresh timestamp.
            let timestamp = !isDiff || payload["timestampEpochMicros"] != nil
                ? seconds("timestampEpochMicros") : nil
            referenceDate = timestamp.map(Date.init(timeIntervalSince1970:)) ?? receivedAt
        } else if let track, track.isPlaying != isPlaying || track.rate != rate {
            position = track.elapsed(at: receivedAt)
            referenceDate = receivedAt
        } else {
            position = track?.position
            referenceDate = track?.referenceDate ?? receivedAt
        }

        let artwork: AlbumArtwork?
        if isDiff && payload["artworkData"] == nil, let track {
            artwork = track.artwork
        } else {
            artwork = text("artworkData")
                .flatMap { Data(base64Encoded: $0) }
                .flatMap { AlbumArtwork(data: $0) }
        }

        track = NowPlaying(
            title: title,
            bundleIdentifier: text("bundleIdentifier"),
            artist: text("artist"),
            album: text("album"),
            artwork: artwork,
            isPlaying: isPlaying,
            duration: seconds("durationMicros").flatMap { $0 > 0 ? $0 : nil },
            position: position,
            referenceDate: referenceDate,
            rate: rate
        )
        return true
    }

    private func text(_ key: String) -> String? {
        guard let value = fields[key] as? String, !value.isEmpty else { return nil }
        return value
    }

    private func number(_ key: String) -> Double? {
        guard let value = fields[key] as? Double, value.isFinite else { return nil }
        return value
    }

    private func seconds(_ key: String) -> TimeInterval? {
        number(key).map { $0 / 1_000_000 }
    }
}
