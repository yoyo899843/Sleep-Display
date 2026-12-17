import AppKit
import IOKit.pwr_mgt
import OSLog
import SwiftUI

struct FullScreenSleepPrevention: NSViewRepresentable {
    func makeNSView(context: Context) -> WindowObserver {
        WindowObserver()
    }

    func updateNSView(_ nsView: WindowObserver, context: Context) {}

    final class WindowObserver: NSView {
        private let logger = Logger(subsystem: "local.coolsleep.app", category: "Power")
        private var assertionID: IOPMAssertionID?

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            let notifications = NotificationCenter.default
            notifications.removeObserver(self)

            if let window {
                notifications.addObserver(self, selector: #selector(enteredFullScreen),
                                          name: NSWindow.didEnterFullScreenNotification, object: window)
                notifications.addObserver(self, selector: #selector(releaseAssertion),
                                          name: NSWindow.didExitFullScreenNotification, object: window)
                notifications.addObserver(self, selector: #selector(releaseAssertion),
                                          name: NSWindow.willCloseNotification, object: window)
            }

            if window?.styleMask.contains(.fullScreen) == true {
                enteredFullScreen()
            } else {
                releaseAssertion()
            }
        }

        @objc private func enteredFullScreen() {
            guard assertionID == nil else { return }

            var id: IOPMAssertionID = 0
            let result = IOPMAssertionCreateWithName(
                kIOPMAssertionTypePreventUserIdleDisplaySleep as CFString,
                IOPMAssertionLevel(kIOPMAssertionLevelOn),
                "Cool Sleep is in full screen" as CFString,
                &id
            )
            guard result == kIOReturnSuccess else {
                logger.error("Could not prevent idle sleep (IOKit error \(result))")
                return
            }
            assertionID = id
        }

        @objc private func releaseAssertion() {
            guard let assertionID else { return }
            IOPMAssertionRelease(assertionID)
            self.assertionID = nil
        }

        deinit {
            if let assertionID {
                IOPMAssertionRelease(assertionID)
            }
        }
    }
}
