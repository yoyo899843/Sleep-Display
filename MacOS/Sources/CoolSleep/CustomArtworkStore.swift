import Foundation
import ImageIO
import UniformTypeIdentifiers

enum DisplayMode: String {
    case nowPlaying = "album"
    case photoStandby = "custom"
}

struct StandbyPhotos: Sendable {
    let files: [URL]
    let firstPhoto: AlbumArtwork
}

actor CustomArtworkStore {
    static let shared = CustomArtworkStore(
        legacyFileURL: URL.applicationSupportDirectory.appending(path: "local.coolsleep.app/Custom Artwork.png")
    )

    private static let maximumPixelSize = 2048
    private let legacyFileURL: URL
    private let library: URL

    init(legacyFileURL: URL) {
        self.legacyFileURL = legacyFileURL
        library = legacyFileURL.deletingLastPathComponent().appending(path: "Standby Photos", directoryHint: .isDirectory)
    }

    func load() -> StandbyPhotos? {
        if let directory = selectedDirectory,
           let contents = try? FileManager.default.contentsOfDirectory(at: directory, includingPropertiesForKeys: nil) {
            let files = contents.map(\.lastPathComponent)
                .filter { $0.hasSuffix(".png") }
                .sorted { $0.compare($1, options: .numeric) == .orderedAscending }
                .map { directory.appending(path: $0) }
            for (index, file) in files.enumerated() {
                if let photo = loadPhoto(at: file) {
                    return StandbyPhotos(files: Array(files.dropFirst(index)), firstPhoto: photo)
                }
            }
        }

        guard let photo = loadPhoto(at: legacyFileURL) else { return nil }
        return StandbyPhotos(files: [legacyFileURL], firstPhoto: photo)
    }

    func loadPhoto(at url: URL) -> AlbumArtwork? {
        guard FileManager.default.fileExists(atPath: url.path) else { return nil }
        return AlbumArtwork(contentsOf: url, maximumPixelSize: Self.maximumPixelSize)
    }

    func importPhotos(from sourceURLs: [URL]) throws -> StandbyPhotos {
        guard !sourceURLs.isEmpty else { throw CocoaError(.fileReadNoSuchFile) }

        let previousDirectory = selectedDirectory
        let selection = UUID().uuidString
        let directory = library.appending(path: selection, directoryHint: .isDirectory)
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)

        var committed = false
        defer {
            if !committed { try? FileManager.default.removeItem(at: directory) }
        }

        var files: [URL] = []
        var firstPhoto: AlbumArtwork?
        for (index, sourceURL) in sourceURLs.enumerated() {
            try Task.checkCancellation()
            let file = directory.appending(path: "\(index).png")
            let photo = try savePhoto(from: sourceURL, to: file)
            if firstPhoto == nil { firstPhoto = photo }
            files.append(file)
        }
        guard let firstPhoto else { throw CocoaError(.fileReadCorruptFile) }

        // Publish the new selection only once the entire batch is ready.
        try Task.checkCancellation()
        try Data(selection.utf8).write(to: selectionFile, options: .atomic)
        committed = true

        if let previousDirectory { try? FileManager.default.removeItem(at: previousDirectory) }
        return StandbyPhotos(files: files, firstPhoto: firstPhoto)
    }

    private var selectionFile: URL { library.appending(path: "Selection") }

    private var selectedDirectory: URL? {
        guard let saved = try? String(contentsOf: selectionFile, encoding: .utf8),
              let selection = UUID(uuidString: saved) else { return nil }
        return library.appending(path: selection.uuidString, directoryHint: .isDirectory)
    }

    private func savePhoto(from sourceURL: URL, to file: URL) throws -> AlbumArtwork {
        let hasScopedAccess = sourceURL.startAccessingSecurityScopedResource()
        defer {
            if hasScopedAccess { sourceURL.stopAccessingSecurityScopedResource() }
        }

        guard let artwork = AlbumArtwork(contentsOf: sourceURL, maximumPixelSize: Self.maximumPixelSize) else {
            throw CocoaError(.fileReadCorruptFile)
        }

        guard let destination = CGImageDestinationCreateWithURL(file as CFURL, UTType.png.identifier as CFString, 1, nil) else {
            throw CocoaError(.fileWriteUnknown)
        }
        CGImageDestinationAddImage(destination, artwork.image, nil)
        guard CGImageDestinationFinalize(destination) else { throw CocoaError(.fileWriteUnknown) }

        return artwork
    }
}
