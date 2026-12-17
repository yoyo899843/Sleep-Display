import Foundation
import SwiftUI
import XCTest
@testable import CoolSleep

final class DisplayTypefaceTests: XCTestCase {
    func testStylesLatinLettersInMixedText() {
        let title = "Cheri 中文 42 Cafe\u{301}!"
        let styled = DisplayTypeface.applyingLatinFont(.system(size: 31), to: title)
        let latinRuns = styled.runs.compactMap { run in
            run.swiftUI.font.map { _ in String(styled[run.range].characters) }
        }

        XCTAssertEqual(String(styled.characters), title)
        XCTAssertEqual(latinRuns, ["Cheri", "Cafe\u{301}"])
    }

    func testKeepsLatinDisplayFontsOutOfClockChoices() {
        XCTAssertEqual(Set(DisplayTypeface.allCases).subtracting(DisplayTypeface.clockChoices), [.cheri, .collegeBlock, .simplyOlive])
    }

    func testMigratesSharedTypefaceAndPreservesIndependentChoices() throws {
        let suiteName = "CoolSleepTests.\(UUID().uuidString)"
        let defaults = try XCTUnwrap(UserDefaults(suiteName: suiteName))
        defer { defaults.removePersistentDomain(forName: suiteName) }

        defaults.set(DisplayTypeface.serif.rawValue, forKey: "displayTypeface")
        DisplayTypeface.migrateLegacyPreference(in: defaults)

        let clockKey = DisplayTypeface.clockPreferenceKey
        let textKey = DisplayTypeface.textPreferenceKey
        XCTAssertEqual(defaults.string(forKey: clockKey), DisplayTypeface.serif.rawValue)
        XCTAssertEqual(defaults.string(forKey: textKey), DisplayTypeface.serif.rawValue)

        defaults.set(DisplayTypeface.digitalSeven.rawValue, forKey: clockKey)
        XCTAssertEqual(defaults.string(forKey: textKey), DisplayTypeface.serif.rawValue)

        defaults.set(DisplayTypeface.retroClock.rawValue, forKey: textKey)
        DisplayTypeface.migrateLegacyPreference(in: defaults)
        XCTAssertEqual(defaults.string(forKey: clockKey), DisplayTypeface.digitalSeven.rawValue)
        XCTAssertEqual(defaults.string(forKey: textKey), DisplayTypeface.retroClock.rawValue)
    }
}
