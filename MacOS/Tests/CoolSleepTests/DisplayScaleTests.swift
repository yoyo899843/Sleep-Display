import Foundation
import XCTest
@testable import CoolSleep

final class DisplayScaleTests: XCTestCase {
    private let content = CGSize(width: 800, height: 400)

    func testUsesRequestedPercentageWhenContentFits() {
        let available = CGSize(width: 1600, height: 900)

        XCTAssertEqual(DisplayScale.fitting(40, content: content, in: available), 0.4)
        XCTAssertEqual(DisplayScale.fitting(100, content: content, in: available), 1)
        XCTAssertEqual(DisplayScale.fitting(180, content: content, in: available), 1.8)
    }

    func testKeepsMagnifiedContentWithinBothViewportDimensions() {
        let narrow = CGSize(width: 1200, height: 900)
        let short = CGSize(width: 1600, height: 450)

        XCTAssertEqual(DisplayScale.fitting(180, content: content, in: narrow), 1.5)
        XCTAssertEqual(DisplayScale.fitting(180, content: content, in: short), 1.125)
    }

    func testTriesSmallerFontSizesOnTheSameStepsAsTheSlider() {
        XCTAssertEqual(Array(DisplayScale.candidates(upTo: 1.17).prefix(4)), [1.17, 1.15, 1.10, 1.05])
        XCTAssertEqual(Array(DisplayScale.candidates(upTo: 1.15).prefix(4)), [1.15, 1.10, 1.05, 1])
        XCTAssertEqual(Array(DisplayScale.candidates(upTo: 1.10).prefix(4)), [1.10, 1.05, 1, 0.95])
    }
}
