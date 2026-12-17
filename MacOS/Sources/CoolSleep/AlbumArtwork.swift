import CoreGraphics
import Foundation
import ImageIO

struct AlbumArtwork: Sendable {
    let image: CGImage
    let colors: [UInt8]

    var pixelSize: Int { min(image.width, image.height) }

    init?(data: Data, maximumPixelSize: Int = 1600) {
        guard let source = CGImageSourceCreateWithData(data as CFData, nil) else { return nil }
        self.init(source: source, maximumPixelSize: maximumPixelSize)
    }

    init?(contentsOf url: URL, maximumPixelSize: Int) {
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil) else { return nil }
        self.init(source: source, maximumPixelSize: maximumPixelSize)
    }

    private init?(source: CGImageSource, maximumPixelSize: Int) {
        guard let image = CGImageSourceCreateThumbnailAtIndex(source, 0, [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceThumbnailMaxPixelSize: maximumPixelSize
        ] as CFDictionary) else { return nil }

        self.image = image
        self.colors = Self.sampleColors(from: image)
    }

    func isUpgrade(from original: AlbumArtwork?) -> Bool {
        guard let original else { return true }
        return pixelSize > original.pixelSize && colorDistance(to: original) <= 24
    }

    func colorDistance(to original: AlbumArtwork) -> Double {
        guard !colors.isEmpty, colors.count == original.colors.count else { return .infinity }
        // Compare thumbnails at the same size so an alternate edition's cover
        // does not replace the one supplied by the player.
        let colorDistance = zip(colors, original.colors).reduce(0) { sum, pair in
            sum + abs(Int(pair.0) - Int(pair.1))
        }
        return Double(colorDistance) / Double(colors.count)
    }

    private static func sampleColors(from image: CGImage) -> [UInt8] {
        let side = 12
        let rowBytes = side * 4
        guard let colorSpace = CGColorSpace(name: CGColorSpace.sRGB),
              let context = CGContext(
                  data: nil, width: side, height: side, bitsPerComponent: 8,
                  bytesPerRow: rowBytes, space: colorSpace,
                  bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
              ), let bytes = context.data else { return [] }

        context.interpolationQuality = .high
        context.draw(image, in: CGRect(x: 0, y: 0, width: side, height: side))
        let pixels = bytes.assumingMemoryBound(to: UInt8.self)
        return stride(from: 0, to: rowBytes * side, by: 4).flatMap { offset in
            [pixels[offset], pixels[offset + 1], pixels[offset + 2]]
        }
    }
}
