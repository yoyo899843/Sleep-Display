import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers
import XCTest
@testable import CoolSleep

final class CustomArtworkStoreTests: XCTestCase {
    @MainActor
    func testRestoresPhotosInOrderAfterOriginalsAreRemoved() async throws {
        let directory = try makeTemporaryDirectory()
        defer { try? FileManager.default.removeItem(at: directory) }

        let originals = try (0..<12).map { index in
            let original = directory.appending(path: "Photo \(index).jpg")
            try writePhoto(to: original, width: 48 + index)
            return original
        }
        let legacyURL = directory.appending(path: "App Support/Custom Artwork.png")

        let imported = try await CustomArtworkStore(legacyFileURL: legacyURL).importPhotos(from: originals)
        for original in originals { try FileManager.default.removeItem(at: original) }

        let reloadedStore = CustomArtworkStore(legacyFileURL: legacyURL)
        let saved = await reloadedStore.load()
        let restored = try XCTUnwrap(saved)
        XCTAssertEqual(restored.files, imported.files)
        XCTAssertEqual(restored.files.count, originals.count)
        XCTAssertEqual(restored.firstPhoto.colors, imported.firstPhoto.colors)

        for (index, file) in restored.files.enumerated() {
            let photo = await reloadedStore.loadPhoto(at: file)
            XCTAssertEqual(photo?.image.width, 48 + index)
        }
    }

    @MainActor
    func testRejectedReplacementKeepsPreviousPhotos() async throws {
        let directory = try makeTemporaryDirectory()
        defer { try? FileManager.default.removeItem(at: directory) }

        let originalURL = directory.appending(path: "Photo.jpg")
        let invalidURL = directory.appending(path: "Invalid.png")
        let legacyURL = directory.appending(path: "Custom Artwork.png")
        try writePhoto(to: originalURL)
        try Data("invalid".utf8).write(to: invalidURL)

        let store = CustomArtworkStore(legacyFileURL: legacyURL)
        let previous = try await store.importPhotos(from: [originalURL])
        let previousFile = try XCTUnwrap(previous.files.first)
        let previouslySaved = try Data(contentsOf: previousFile)

        do {
            _ = try await store.importPhotos(from: [originalURL, invalidURL])
            XCTFail("A batch with an invalid image should be rejected")
        } catch let error as CocoaError {
            XCTAssertEqual(error.code, .fileReadCorruptFile)
        }
        let restored = await store.load()
        XCTAssertEqual(restored?.files, previous.files)
        XCTAssertEqual(try Data(contentsOf: previousFile), previouslySaved)
    }

    @MainActor
    func testLoadsFormerSinglePhoto() async throws {
        let directory = try makeTemporaryDirectory()
        defer { try? FileManager.default.removeItem(at: directory) }

        let legacyURL = directory.appending(path: "Custom Artwork.png")
        try writePhoto(to: legacyURL, type: .png)

        let restored = await CustomArtworkStore(legacyFileURL: legacyURL).load()
        XCTAssertEqual(restored?.files, [legacyURL])
        XCTAssertEqual(restored?.firstPhoto.image.height, 32)
    }

    private func makeTemporaryDirectory() throws -> URL {
        let directory = URL.temporaryDirectory.appending(path: "CoolSleepTests.\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        return directory
    }

    private func writePhoto(to url: URL, width: Int = 48, type: UTType = .jpeg) throws {
        let context = try XCTUnwrap(CGContext(
            data: nil, width: width, height: 32, bitsPerComponent: 8, bytesPerRow: 0,
            space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue
        ))
        context.setFillColor(red: 0.8, green: 0.3, blue: 0.1, alpha: 1)
        context.fill(CGRect(x: 0, y: 0, width: width, height: 32))
        let image = try XCTUnwrap(context.makeImage())
        let destination = try XCTUnwrap(CGImageDestinationCreateWithURL(url as CFURL, type.identifier as CFString, 1, nil))
        CGImageDestinationAddImage(destination, image, nil)
        XCTAssertTrue(CGImageDestinationFinalize(destination))
    }
}
