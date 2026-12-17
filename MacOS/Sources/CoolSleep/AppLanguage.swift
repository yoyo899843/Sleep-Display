import Foundation

enum AppLanguage: String, CaseIterable {
    case traditionalChinese = "zh-Hant"
    case english = "en"

    var title: String {
        switch self {
        case .traditionalChinese: "繁體中文"
        case .english: "English"
        }
    }

    var locale: Locale {
        Locale(identifier: self == .traditionalChinese ? "zh-Hant-TW" : "en-US")
    }

    func text(_ key: String, _ arguments: CVarArg...) -> String {
        let bundle = Self.bundles[self] ?? .main
        let format = bundle.localizedString(forKey: key, value: nil, table: nil)
        return arguments.isEmpty ? format : String(format: format, locale: locale, arguments: arguments)
    }

    func dateString(for date: Date) -> String {
        date.formatted(.dateTime.month(.wide).day().weekday(.wide).locale(locale))
    }

    private static let bundles = Dictionary(uniqueKeysWithValues: allCases.map { language in
        let url = Bundle.main.url(forResource: language.rawValue, withExtension: "lproj")
            ?? Bundle.module.url(forResource: language.rawValue, withExtension: "lproj")
        return (language, url.flatMap(Bundle.init(url:)) ?? .main)
    })
}
