import Foundation
import XCTest
@testable import CoolSleep

final class MediaRemoteUpdatesTests: XCTestCase {
    private let start = Date(timeIntervalSince1970: 1_000)

    func testAdvancesPausesAndResumesWithoutPositionUpdates() throws {
        var updates = MediaRemoteUpdates()
        XCTAssertTrue(updates.apply(
            #"{"type":"data","diff":false,"payload":{"title":"Track A","playing":true,"elapsedTimeMicros":32000000,"timestampEpochMicros":1000000000,"durationMicros":90000000}}"#,
            receivedAt: start.addingTimeInterval(1)
        ))
        let initial = try XCTUnwrap(updates.track)
        XCTAssertEqual(initial.elapsed(at: start.addingTimeInterval(3)), 35)

        XCTAssertTrue(updates.apply(
            #"{"type":"data","diff":true,"payload":{"playing":false}}"#,
            receivedAt: start.addingTimeInterval(5)
        ))
        let paused = try XCTUnwrap(updates.track)
        XCTAssertEqual(paused.elapsed(at: start.addingTimeInterval(30)), 37)

        XCTAssertTrue(updates.apply(
            #"{"type":"data","diff":true,"payload":{"playing":true,"playbackRate":2}}"#,
            receivedAt: start.addingTimeInterval(30)
        ))
        let resumed = try XCTUnwrap(updates.track)
        XCTAssertEqual(resumed.elapsed(at: start.addingTimeInterval(31)), 39)
        XCTAssertEqual(resumed.elapsed(at: start.addingTimeInterval(90)), 90)
    }

    func testUpdatesLateArtworkAndClearsOldTrackFields() throws {
        var updates = MediaRemoteUpdates()
        XCTAssertTrue(updates.apply(#"{"type":"data","diff":false,"payload":{"title":"Track A","artist":"Artist A","playing":false}}"#))
        XCTAssertNil(updates.track?.artwork)

        let pixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aX1sAAAAASUVORK5CYII="
        XCTAssertTrue(updates.apply(#"{"type":"data","diff":true,"payload":{"artworkData":"\#(pixel)","artist":null}}"#))
        let artwork = try XCTUnwrap(updates.track?.artwork?.image)
        XCTAssertNil(updates.track?.artist)

        XCTAssertTrue(updates.apply(#"{"type":"data","diff":true,"payload":{"playing":true}}"#))
        XCTAssertIdentical(updates.track?.artwork?.image, artwork)
        XCTAssertTrue(updates.apply(#"{"type":"data","diff":false,"payload":{"title":"Track B","playing":true}}"#))
        XCTAssertEqual(updates.track?.title, "Track B")
        XCTAssertNil(updates.track?.artwork)
        XCTAssertTrue(updates.apply(#"{"type":"data","diff":false,"payload":{}}"#))
        XCTAssertNil(updates.track)
    }

    func testSeeksWithAndWithoutTimestamp() throws {
        var updates = MediaRemoteUpdates()
        XCTAssertTrue(updates.apply(
            #"{"type":"data","diff":false,"payload":{"title":"Track A","playing":true,"elapsedTimeMicros":0,"timestampEpochMicros":1000000000}}"#,
            receivedAt: start
        ))
        let seek = start.addingTimeInterval(10)
        XCTAssertTrue(updates.apply(#"{"type":"data","diff":true,"payload":{"elapsedTimeMicros":42000000}}"#, receivedAt: seek))
        XCTAssertEqual(updates.track?.elapsed(at: seek.addingTimeInterval(1)), 43)

        XCTAssertTrue(updates.apply(
            #"{"type":"data","diff":true,"payload":{"elapsedTimeMicros":4000000,"timestampEpochMicros":1020000000}}"#,
            receivedAt: start.addingTimeInterval(22)
        ))
        XCTAssertEqual(updates.track?.elapsed(at: start.addingTimeInterval(23)), 7)
    }
}
