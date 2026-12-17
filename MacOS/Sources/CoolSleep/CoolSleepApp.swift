import SwiftUI

@main
struct CoolSleepApp: App {
    @AppStorage("appearance") private var appearance = Appearance.dark
    @AppStorage("appLanguage") private var language = AppLanguage.traditionalChinese

    init() {
        DisplayTypeface.migrateLegacyPreference(in: .standard)
    }

    var body: some Scene {
        Window("Cool Sleep", id: "main") {
            NowPlayingView(appearance: $appearance, language: $language)
                .frame(minWidth: 620, minHeight: 390)
                .background { FullScreenSleepPrevention() }
                .preferredColorScheme(appearance.colorScheme)
                .environment(\.locale, language.locale)
        }
        .defaultSize(width: 960, height: 580)
        .windowStyle(.hiddenTitleBar)
    }
}
