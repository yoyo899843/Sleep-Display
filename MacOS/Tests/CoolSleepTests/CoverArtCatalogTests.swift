import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers
import XCTest
@testable import CoolSleep

final class CoverArtCatalogTests: XCTestCase {
    func testChoosesMatchingArtistAndAlbumFromSearchResults() throws {
        let data = Data(#"""
        {"release-groups":[
          {"id":"ca5acc2d-8859-4f60-b1ae-d665a84a0ce2","title":"Test Album (Korean Ver.)","artist-credit":[{"name":"Different Artist"}]},
          {"id":"a7086755-b90f-4bd7-bf0c-4301223f58a0","title":"Test Album","artist-credit":[{"name":"Test Artist"}]},
          {"id":"f8830df9-b590-4ccc-bbb1-8948e15344fb","title":"Test Album (Korean Ver.)","artist-credit":[{"name":"Test Artist"}]}
        ]}
        """#.utf8)
        let album = try XCTUnwrap(AlbumIdentity(artist: "Test Artist", title: "Test Album - Korean Ver."))
        XCTAssertEqual(try CoverArtCatalog.matchingReleaseID(in: data, for: album), UUID(uuidString: "f8830df9-b590-4ccc-bbb1-8948e15344fb"))
    }

    func testUsesLargerMatchingArtworkAndRejectsDifferentCover() throws {
        let original = try solidArtwork(side: 16, red: 0.8)
        let larger = try solidArtwork(side: 32, red: 0.8)
        let different = try solidArtwork(side: 32, red: 0.05)

        XCTAssertEqual(larger.pixelSize, 32)
        XCTAssertTrue(larger.isUpgrade(from: original))
        XCTAssertFalse(original.isUpgrade(from: larger))
        XCTAssertFalse(different.isUpgrade(from: original))
    }

    private func solidArtwork(side: Int, red: CGFloat) throws -> AlbumArtwork {
        let context = try XCTUnwrap(CGContext(
            data: nil, width: side, height: side, bitsPerComponent: 8,
            bytesPerRow: side * 4, space: CGColorSpaceCreateDeviceRGB(),
            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
        ))
        context.setFillColor(red: red, green: 0.2, blue: 0.2, alpha: 1)
        context.fill(CGRect(x: 0, y: 0, width: side, height: side))

        let data = NSMutableData()
        let destination = try XCTUnwrap(CGImageDestinationCreateWithData(data, UTType.png.identifier as CFString, 1, nil))
        CGImageDestinationAddImage(destination, try XCTUnwrap(context.makeImage()), nil)
        XCTAssertTrue(CGImageDestinationFinalize(destination))
        return try XCTUnwrap(AlbumArtwork(data: data as Data))
    }
}
