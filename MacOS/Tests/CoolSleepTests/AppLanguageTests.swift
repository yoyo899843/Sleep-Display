import Foundation
import XCTest
@testable import CoolSleep

final class AppLanguageTests: XCTestCase {
    func testLooksUpStringsInTheSelectedLanguage() {
        let traditionalChinese = AppLanguage.traditionalChinese
        let english = AppLanguage.english

        XCTAssertEqual(traditionalChinese.text("language.title"), "語言")
        XCTAssertEqual(english.text("language.title"), "Language")
        XCTAssertEqual(traditionalChinese.text("playback.progress", "1:05", "3:20"), "已播放 1:05，總長 3:20")
        XCTAssertEqual(english.text("playback.progress", "1:05", "3:20"), "Elapsed 1:05, total 3:20")
        XCTAssertEqual(traditionalChinese.text("artwork.album"), "專輯封面")
    }

    func testFormatsTheDateInTheSelectedLanguage() throws {
        let calendar = Calendar(identifier: .gregorian)
        let date = try XCTUnwrap(calendar.date(from: DateComponents(year: 2026, month: 12, day: 8, hour: 12)))

        let traditionalChinese = AppLanguage.traditionalChinese.dateString(for: date)
        XCTAssertTrue(traditionalChinese.contains("12月8日"))
        XCTAssertTrue(traditionalChinese.contains("星期二"))
        XCTAssertEqual(AppLanguage.english.dateString(for: date), "Tuesday, December 8")
    }
}
