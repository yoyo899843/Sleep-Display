import Combine
import Foundation
import os

enum CoverRequest {
    case kkbox(AlbumArtwork)
    case catalog(AlbumIdentity)

    enum ID: Hashable {
        case kkbox([UInt8])
        case catalog(AlbumIdentity)
    }

    var id: ID {
        switch self {
        case .kkbox(let artwork): .kkbox(artwork.colors)
        case .catalog(let album): .catalog(album)
        }
    }
}

@MainActor
final class MediaRemoteMonitor: ObservableObject {
    @Published private(set) var track: NowPlaying?
    @Published private(set) var downloadedCover: (id: CoverRequest.ID, artwork: AlbumArtwork)?
    private var process: Process?

    func loadCover(_ request: CoverRequest) async {
        do {
            let result: AlbumArtwork?
            switch request {
            case .kkbox(let artwork): result = try await KKBOXCoverCatalog.shared.artwork(matching: artwork)
            case .catalog(let album): result = try await CoverArtCatalog.shared.artwork(for: album)
            }
            guard let result, !Task.isCancelled else { return }
            downloadedCover = (request.id, result)
        } catch where !Task.isCancelled {
            Logger(subsystem: "local.coolsleep.app", category: "CoverArt")
                .debug("High-resolution cover lookup failed: \(String(describing: error), privacy: .private)")
        } catch {}
    }

    func stop() {
        if let process, process.isRunning { process.terminate() }
    }

    func listen() async {
        track = nil

        guard let script = Bundle.main.url(forResource: "mediaremote-adapter", withExtension: "pl"),
              let framework = Bundle.main.privateFrameworksURL?.appendingPathComponent("MediaRemoteAdapter.framework"),
              FileManager.default.fileExists(atPath: framework.path) else {
            Logger(subsystem: "local.coolsleep.app", category: "MediaRemote")
                .error("Bundled MediaRemote Adapter is missing")
            return
        }

        let output = Pipe()
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/perl")
        process.arguments = [script.path, framework.path, "stream", "--micros", "--debounce=50"]
        process.standardOutput = output

        do {
            try Task.checkCancellation()
            try process.run()
            self.process = process
            defer {
                if process.isRunning { process.terminate() }
                self.process = nil
            }

            var updates = MediaRemoteUpdates()
            try await withTaskCancellationHandler {
                for try await line in output.fileHandleForReading.bytes.lines {
                    try Task.checkCancellation()
                    if updates.apply(line) {
                        track = updates.track
                    }
                }
            } onCancel: {
                if process.isRunning { process.terminate() }
            }
        } catch is CancellationError {
            return
        } catch {
            Logger(subsystem: "local.coolsleep.app", category: "MediaRemote")
                .error("MediaRemote stream failed: \(error.localizedDescription, privacy: .public)")
        }

        if !Task.isCancelled {
            track = nil
        }
    }
}
