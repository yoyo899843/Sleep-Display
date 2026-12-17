import Foundation

actor KKBOXCoverCatalog {
    static let shared = KKBOXCoverCatalog()

    private struct CachedCover {
        let url: URL
        let data: Data
    }

    private static let coverURLPattern = #"https://i\.kfs\.io/album/global/[0-9]+,[0-9]+v[0-9]+/fit/[0-9]+x[0-9]+\.jpg\z"#
    private let cacheDirectory = FileManager.default.homeDirectoryForCurrentUser
        .appending(path: "Library/Application Support/KKBOX/Cache/Cache_Data", directoryHint: .isDirectory)
    private let session: URLSession

    init() {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.httpShouldSetCookies = false
        configuration.timeoutIntervalForRequest = 7
        session = URLSession(configuration: configuration)
    }

    func artwork(matching reference: AlbumArtwork) async throws -> AlbumArtwork? {
        guard let match = try bestCover(matching: reference) else { return nil }
        let local = AlbumArtwork(data: match.data)
        if let local, local.pixelSize >= 1000 { return local }

        // The public image URL identifies the exact album image and revision.
        let url = match.url.deletingLastPathComponent().appending(path: "1000x1000.jpg")
        do {
            let (data, response) = try await session.data(from: url)
            if (response as? HTTPURLResponse)?.statusCode == 200,
               let artwork = AlbumArtwork(data: data),
               artwork.pixelSize > (local?.pixelSize ?? reference.pixelSize),
               artwork.colorDistance(to: reference) <= 10 {
                return artwork
            }
        } catch {
            try Task.checkCancellation()
        }
        return local
    }

    private func bestCover(matching reference: AlbumArtwork) throws -> CachedCover? {
        let keys: Set<URLResourceKey> = [.isRegularFileKey, .fileSizeKey]
        guard let files = try? FileManager.default.contentsOfDirectory(
            at: cacheDirectory, includingPropertiesForKeys: Array(keys), options: .skipsHiddenFiles
        ) else { return nil }

        var best: (cover: CachedCover, distance: Double)?
        for file in files where file.lastPathComponent.hasSuffix("_0") {
            try Task.checkCancellation()
            guard let properties = try? file.resourceValues(forKeys: keys),
                  properties.isRegularFile == true, let size = properties.fileSize else { continue }

            // Skip non-image cache entries before reading past their cache key.
            autoreleasepool {
                guard let cover = try? Self.readCover(at: file, fileSize: size),
                      let thumbnail = AlbumArtwork(data: cover.data, maximumPixelSize: 48) else { return }
                let distance = thumbnail.colorDistance(to: reference)
                if distance <= 8, distance < (best?.distance ?? .infinity) {
                    best = (cover, distance)
                }
            }
        }
        return best?.cover
    }

    // Electron's Chromium Simple Cache stores the URL key ahead of the image
    // body, and the sizes and flags in a fixed-length footer.
    private static func readCover(at file: URL, fileSize: Int) throws -> CachedCover? {
        let recordSize = 24
        let fileMagic: UInt64 = 0xfcfb6d1ba7725c30
        let footerMagic: UInt64 = 0xf4fa6f45970d41d8

        let handle = try FileHandle(forReadingFrom: file)
        defer { try? handle.close() }
        guard let header = try handle.read(upToCount: recordSize), header.count == recordSize,
              littleEndian(header, at: 0, as: UInt64.self) == fileMagic,
              littleEndian(header, at: 8, as: UInt32.self) == 5 else { return nil }

        let keyLength = Int(littleEndian(header, at: 12, as: UInt32.self))
        guard (1...384).contains(keyLength), fileSize >= recordSize * 3 + keyLength,
              let keyData = try handle.read(upToCount: keyLength), keyData.count == keyLength,
              let key = String(data: keyData, encoding: .utf8),
              key.contains("https://i.kfs.io/album/global/"),
              let match = key.range(of: coverURLPattern, options: .regularExpression),
              let url = URL(string: String(key[match])) else { return nil }

        let footerOffset = fileSize - recordSize
        try handle.seek(toOffset: UInt64(footerOffset))
        guard let footer = try handle.read(upToCount: recordSize), footer.count == recordSize,
              littleEndian(footer, at: 0, as: UInt64.self) == footerMagic else { return nil }

        let flags = littleEndian(footer, at: 8, as: UInt32.self)
        let keyHashSize = flags & 2 == 0 ? 0 : 32
        let metadataSize = Int(littleEndian(footer, at: 16, as: UInt32.self))
        let imageStart = recordSize + keyLength
        let imageEnd = footerOffset - keyHashSize - metadataSize - recordSize
        let imageSize = imageEnd - imageStart
        guard (3...4_000_000).contains(imageSize) else { return nil }

        try handle.seek(toOffset: UInt64(imageEnd))
        guard let bodyFooter = try handle.read(upToCount: recordSize), bodyFooter.count == recordSize,
              littleEndian(bodyFooter, at: 0, as: UInt64.self) == footerMagic else { return nil }
        try handle.seek(toOffset: UInt64(imageStart))
        guard let image = try handle.read(upToCount: imageSize), image.count == imageSize else { return nil }
        return CachedCover(url: url, data: image)
    }

    private static func littleEndian<T: FixedWidthInteger>(_ data: Data, at offset: Int, as type: T.Type) -> T {
        data.withUnsafeBytes { T(littleEndian: $0.loadUnaligned(fromByteOffset: offset, as: type)) }
    }
}
