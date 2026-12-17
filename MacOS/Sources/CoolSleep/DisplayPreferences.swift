import AppKit
import CoreText
import SwiftUI

enum DisplayScale {
    static let standard = 100.0
    static let range = 40.0...180.0
    static let step = 5.0

    static func factor(for percentage: Double) -> CGFloat {
        let selection = percentage.isFinite ? percentage : standard
        return CGFloat(min(max(selection, range.lowerBound), range.upperBound) / 100)
    }

    static func fitting(_ percentage: Double, content: CGSize, in available: CGSize) -> CGFloat {
        let widthLimit = available.width / max(content.width, 1)
        let heightLimit = available.height / max(content.height, 1)
        return max(0, min(factor(for: percentage), widthLimit, heightLimit))
    }

    static func candidates(upTo limit: CGFloat) -> [CGFloat] {
        // Reuse the slider's increments so increasing its value never skips a smaller fit.
        let firstStep = Int((limit * 100 / step).rounded(.up)) - 1
        let lowerSteps = stride(from: firstStep, through: 4, by: -1).map { CGFloat(Double($0) * step / 100) }
        return [limit] + lowerSteps.filter { $0 < limit }
    }
}

struct SlideshowSchedule: Equatable {
    static let defaultSeconds = 10
    static let range = 1...120

    let firstPhoto: URL
    let seconds: Int

    init(firstPhoto: URL, seconds: Int) {
        self.firstPhoto = firstPhoto
        self.seconds = Self.clamped(seconds)
    }

    static func clamped(_ seconds: Int) -> Int {
        min(max(seconds, range.lowerBound), range.upperBound)
    }
}

enum Appearance: String, CaseIterable {
    case dark, light

    func title(in language: AppLanguage) -> String {
        language.text("appearance.\(rawValue)")
    }

    var colorScheme: ColorScheme {
        self == .dark ? .dark : .light
    }
}

enum ColorTheme: String, CaseIterable {
    case mint, ocean, lavender, amber, graphite, custom

    func title(in language: AppLanguage) -> String {
        language.text("theme.\(rawValue)")
    }

    func accent(for appearance: Appearance, customRGB: Int) -> Color {
        let rgb: Int
        switch (self, appearance) {
        case (.mint, .dark): rgb = 0xA6E8CC
        case (.mint, .light): rgb = 0x196454
        case (.ocean, .dark): rgb = 0xA4CBFF
        case (.ocean, .light): rgb = 0x234D90
        case (.lavender, .dark): rgb = 0xD8BCFF
        case (.lavender, .light): rgb = 0x613991
        case (.amber, .dark): rgb = 0xF4C37C
        case (.amber, .light): rgb = 0x75430B
        case (.graphite, .dark): rgb = 0xCED3DA
        case (.graphite, .light): rgb = 0x414B5B
        case (.custom, _):
            let tint = Self.color(from: customRGB)
            let isDark = appearance == .dark
            let contrastColor = isDark ? NSColor.white : NSColor.black
            let legibleColor = tint.blended(withFraction: isDark ? 0.60 : 0.66, of: contrastColor)
            return Color(nsColor: legibleColor ?? contrastColor)
        }
        return Color(nsColor: Self.color(from: rgb))
    }

    static func color(from rgb: Int) -> NSColor {
        NSColor(
            srgbRed: CGFloat((rgb >> 16) & 0xFF) / 255,
            green: CGFloat((rgb >> 8) & 0xFF) / 255,
            blue: CGFloat(rgb & 0xFF) / 255,
            alpha: 1
        )
    }

    static func rgb(from color: Color) -> Int? {
        guard let srgb = NSColor(color).usingColorSpace(.sRGB) else { return nil }
        let red = Int((srgb.redComponent * 255).rounded())
        let green = Int((srgb.greenComponent * 255).rounded())
        let blue = Int((srgb.blueComponent * 255).rounded())
        return (red << 16) | (green << 8) | blue
    }
}

enum DisplayTypeface: String, CaseIterable {
    case original, sansSerif, rounded, serif, monospaced, digitalSeven, retroClock, cheri, collegeBlock, simplyOlive

    static let clockPreferenceKey = "clockTypeface"
    static let textPreferenceKey = "textTypeface"
    static let clockChoices = allCases.filter { !$0.isLatinOnly }

    static func migrateLegacyPreference(in defaults: UserDefaults) {
        guard let previous = defaults.string(forKey: "displayTypeface"), Self(rawValue: previous) != nil else { return }
        for key in [clockPreferenceKey, textPreferenceKey] where defaults.object(forKey: key) == nil {
            defaults.set(previous, forKey: key)
        }
    }

    func title(in language: AppLanguage) -> String {
        language.text("font.\(rawValue)")
    }

    @MainActor func clockTitle(in language: AppLanguage) -> String {
        self == .retroClock && customClockFontName == nil ? language.text("font.retroRounded") : title(in: language)
    }

    @MainActor func clockFont(size: CGFloat) -> Font {
        if let customClockFontName {
            return .custom(customClockFontName, fixedSize: size)
        }
        let weight: Font.Weight = self == .retroClock ? .black : .light
        return .system(size: size, weight: weight, design: design ?? .rounded).monospacedDigit()
    }

    @MainActor func textFont(size: CGFloat, weight: Font.Weight = .regular) -> Font {
        if !isLatinOnly, let customFont {
            return .custom(customFont.fontName, fixedSize: size)
        }
        return .system(size: size, weight: weight, design: design ?? .default)
    }

    @MainActor func text(_ value: String, size: CGFloat, weight: Font.Weight = .regular) -> Text {
        let baseFont = textFont(size: size, weight: weight)
        guard isLatinOnly, let customFont else { return Text(value).font(baseFont) }

        let latinFont = Font.custom(customFont.fontName, fixedSize: size)
        return Text(Self.applyingLatinFont(latinFont, to: value)).font(baseFont)
    }

    static func applyingLatinFont(_ font: Font, to value: String) -> AttributedString {
        var result = AttributedString(value)
        for match in value.ranges(of: /(?:\p{Latin}\p{M}*)+/) {
            if let range = Range(match, in: result) {
                result[range].swiftUI.font = font
            }
        }
        return result
    }

    private var isLatinOnly: Bool {
        switch self {
        case .cheri, .collegeBlock, .simplyOlive: true
        default: false
        }
    }

    private var design: Font.Design? {
        switch self {
        case .original, .digitalSeven, .retroClock, .cheri, .collegeBlock, .simplyOlive: nil
        case .sansSerif: .default
        case .rounded: .rounded
        case .serif: .serif
        case .monospaced: .monospaced
        }
    }

    @MainActor private var customClockFontName: String? {
        guard !isLatinOnly, let customFont,
              customFont.coveredCharacterSet.isSuperset(of: CharacterSet(charactersIn: "0123456789:")) else { return nil }
        return customFont.fontName
    }

    @MainActor private var customFont: NSFont? {
        switch self {
        case .digitalSeven: DisplayFonts.digitalSeven
        case .retroClock: DisplayFonts.retroClock
        case .cheri: DisplayFonts.cheri
        case .collegeBlock: DisplayFonts.collegeBlock
        case .simplyOlive: DisplayFonts.simplyOlive
        default: nil
        }
    }
}

@MainActor
private enum DisplayFonts {
    private static let localFonts = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)
        .first?.appending(path: "local.coolsleep.app/Fonts", directoryHint: .isDirectory)

    static let digitalSeven = load(
        "Digital-7Mono", from: Bundle.main.url(forResource: "Digital-7-Mono", withExtension: "ttf")
    )

    static let retroClock = load("RetroClock", from: localFonts?.appending(path: "Retro Clock.ttf"))
    static let cheri = load("Cheri", from: localFonts?.appending(path: "Cheri.ttf"))
    static let collegeBlock = load("CollegeBlock", from: localFonts?.appending(path: "College Block.otf"))
    static let simplyOlive = load("SimplyOlive-Regular", from: localFonts?.appending(path: "Simply Olive DEMO.ttf"))

    private static func load(_ name: String, from url: URL?) -> NSFont? {
        if let url, FileManager.default.fileExists(atPath: url.path) {
            CTFontManagerRegisterFontsForURL(url as CFURL, .process, nil)
        }
        return NSFont(name: name, size: 16)
    }
}
