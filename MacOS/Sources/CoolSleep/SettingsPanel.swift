import SwiftUI

struct SettingsPanel: View {
    @Binding var displayScale: Double
    @Binding var clockScale: Double
    @Binding var displayMode: DisplayMode
    @Binding var slideshowInterval: Int
    @Binding var onlineArtwork: Bool
    @Binding var clockTypeface: DisplayTypeface
    @Binding var textTypeface: DisplayTypeface
    @Binding var appearance: Appearance
    @Binding var theme: ColorTheme
    @Binding var customThemeRGB: Int
    @Binding var language: AppLanguage

    let photoCount: Int
    let importingArtwork: Bool
    let chooseArtwork: () -> Void
    let close: () -> Void

    @State private var page: Page?

    private enum Page: String {
        case displayMode = "display.mode"
        case clockFont = "font.clock"
        case textFont = "font.text"
        case appearance = "appearance.title"
        case theme = "theme.title"
        case language = "language.title"

        var symbol: String {
            switch self {
            case .displayMode: "photo.on.rectangle"
            case .clockFont: "clock"
            case .textFont: "textformat"
            case .appearance: "circle.lefthalf.filled"
            case .theme: "paintpalette"
            case .language: "globe"
            }
        }
    }

    private var accent: Color { theme.accent(for: appearance, customRGB: customThemeRGB) }

    var body: some View {
        let outline = RoundedRectangle(cornerRadius: 18)
        let surface = appearance == .dark
            ? Color(red: 0.080, green: 0.096, blue: 0.106)
            : Color(red: 0.985, green: 0.993, blue: 0.990)

        VStack(spacing: 0) {
            header
            Divider()

            ViewThatFits(in: .vertical) {
                pageContents.padding(12).fixedSize(horizontal: false, vertical: true)
                ScrollView { pageContents.padding(12) }.id(page)
            }
        }
        .frame(width: 324)
        .background(surface, in: outline)
        .clipShape(outline)
        .overlay { outline.strokeBorder(.primary.opacity(0.10)).allowsHitTesting(false) }
        .shadow(color: .black.opacity(appearance == .dark ? 0.40 : 0.19), radius: 22, y: 10)
        .accessibilityElement(children: .contain)
    }

    private var header: some View {
        HStack(spacing: 9) {
            if page != nil {
                iconButton("chevron.left", title: language.text("settings.back")) { page = nil }
            }

            Text(language.text(page?.rawValue ?? "settings.title"))
                .font(.system(size: 15, weight: .semibold))
                .accessibilityAddTraits(.isHeader)

            Spacer()

            iconButton("xmark", title: language.text("settings.close"), action: close)
                .keyboardShortcut(.cancelAction)
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 9)
    }

    @ViewBuilder private var pageContents: some View {
        VStack(spacing: 3) {
            switch page {
            case nil:
                scaleControls(language.text("scale.title"), value: $displayScale, hint: language.text("scale.fitHint"))
                navigationGrid.padding(.top, 5)
            case .displayMode:
                displayModeOptions
            case .clockFont:
                scaleControls(language.text("scale.clock"), value: $clockScale).padding(.bottom, 4)
                typefaceOptions(DisplayTypeface.clockChoices, selection: $clockTypeface) { option in
                    option.clockTitle(in: language)
                }
            case .textFont:
                typefaceOptions(DisplayTypeface.allCases, selection: $textTypeface) { option in
                    option.title(in: language)
                }
            case .appearance:
                ForEach(Appearance.allCases, id: \.self) { option in
                    optionRow(option.title(in: language), selected: appearance == option) { appearance = option }
                }
            case .theme:
                themeOptions
            case .language:
                ForEach(AppLanguage.allCases, id: \.self) { option in
                    optionRow(option.title, selected: language == option) { language = option }
                }
            }
        }
    }

    private var navigationGrid: some View {
        Grid(horizontalSpacing: 5, verticalSpacing: 5) {
            GridRow {
                navigationRow(.displayMode, value: displayModeTitle(for: displayMode))
                navigationRow(.appearance, value: appearance.title(in: language))
            }
            GridRow {
                navigationRow(.clockFont, value: clockTypeface.clockTitle(in: language))
                navigationRow(.theme, value: theme.title(in: language))
            }
            GridRow {
                navigationRow(.textFont, value: textTypeface.title(in: language))
                navigationRow(.language, value: language.title)
            }
        }
    }

    private func typefaceOptions(_ typefaces: [DisplayTypeface], selection: Binding<DisplayTypeface>,
                                 title: @escaping (DisplayTypeface) -> String) -> some View {
        LazyVGrid(columns: [GridItem(.flexible(), spacing: 5), GridItem(.flexible(), spacing: 5)], spacing: 5) {
            ForEach(typefaces, id: \.self) { option in
                optionRow(title(option), selected: selection.wrappedValue == option) { selection.wrappedValue = option }
            }
        }
    }

    private func scaleControls(_ title: String, value: Binding<Double>, hint: String? = nil) -> some View {
        let percentage = (value.wrappedValue / 100).formatted(.percent.precision(.fractionLength(0)).locale(language.locale))
        let isStandard = value.wrappedValue == DisplayScale.standard

        return VStack(alignment: .leading, spacing: 7) {
            HStack {
                Text(title).fontWeight(.semibold)
                Spacer()
                Text(percentage)
                    .font(.system(size: 12, weight: .semibold).monospacedDigit())
                    .foregroundStyle(accent)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 4)
                    .background(accent.opacity(0.12), in: Capsule())
            }
            Slider(value: value, in: DisplayScale.range, step: DisplayScale.step) {
                Text(title)
            }
            .labelsHidden()
            .tint(accent)
            .accessibilityValue(percentage)

            if let hint {
                Text(hint)
                    .font(.system(size: 11))
                    .foregroundStyle(.secondary)
            }

            Button(language.text("scale.reset")) { value.wrappedValue = DisplayScale.standard }
                .buttonStyle(.plain)
                .font(.system(size: 11, weight: .semibold))
                .foregroundStyle(accent)
                .opacity(isStandard ? 0.40 : 1)
                .disabled(isStandard)
        }
        .padding(10)
        .background(.primary.opacity(0.035), in: RoundedRectangle(cornerRadius: 10))
    }

    private var displayModeOptions: some View {
        VStack(spacing: 3) {
            Group {
                optionRow(displayModeTitle(for: .nowPlaying), selected: displayMode == .nowPlaying) { displayMode = .nowPlaying }
                optionRow(displayModeTitle(for: .photoStandby), selected: displayMode == .photoStandby) {
                    displayMode = .photoStandby
                }
                Button(action: chooseArtwork) {
                    Label(language.text(photoCount > 0 ? "artwork.replaceCustom" : "artwork.chooseCustom"),
                          systemImage: "photo.badge.plus")
                        .foregroundStyle(accent)
                }
                .buttonStyle(SettingsRowStyle(accent: accent))
            }
            .disabled(importingArtwork)

            if photoCount > 0 {
                Text(language.text("display.photoCount", photoCount))
                    .font(.system(size: 11))
                    .foregroundStyle(.secondary)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.horizontal, 9)
            }

            slideshowIntervalControl.padding(.top, 4)

            Divider().padding(.vertical, 5)
            Toggle(language.text("artwork.onlineHighResolution"), isOn: $onlineArtwork)
                .toggleStyle(SettingsSwitchStyle(accent: accent))
                .padding(.horizontal, 9)
                .padding(.vertical, 5)
        }
    }

    private var slideshowIntervalControl: some View {
        let title = language.text("display.slideshowInterval")
        let seconds = language.text("display.slideshowSeconds", SlideshowSchedule.clamped(slideshowInterval))
        let range = SlideshowSchedule.range
        let value = Binding {
            Double(SlideshowSchedule.clamped(slideshowInterval))
        } set: { selected in
            slideshowInterval = Int(selected.rounded())
        }

        return VStack(alignment: .leading, spacing: 6) {
            HStack {
                Text(title).font(.system(size: 12, weight: .semibold))
                Spacer()
                Text(seconds)
                    .font(.system(size: 12, weight: .semibold).monospacedDigit())
                    .foregroundStyle(accent)
            }
            Slider(value: value, in: Double(range.lowerBound)...Double(range.upperBound), step: 1) {
                Text(title)
            }
            .labelsHidden()
            .tint(accent)
            .accessibilityValue(seconds)
        }
        .padding(.horizontal, 9)
        .padding(.vertical, 7)
        .background(.primary.opacity(0.035), in: RoundedRectangle(cornerRadius: 8))
    }

    private var themeOptions: some View {
        let color = Binding {
            Color(nsColor: ColorTheme.color(from: customThemeRGB))
        } set: { value in
            if let rgb = ColorTheme.rgb(from: value) {
                customThemeRGB = rgb
                theme = .custom
            }
        }

        return VStack(spacing: 3) {
            ForEach(ColorTheme.allCases, id: \.self) { option in
                let swatch = option.accent(for: appearance, customRGB: customThemeRGB)
                optionRow(option.title(in: language), selected: theme == option, swatch: swatch) { theme = option }
            }

            Divider().padding(.vertical, 5)
            ColorPicker(language.text("theme.primaryColor"), selection: color, supportsOpacity: false)
                .padding(.horizontal, 9)
                .padding(.vertical, 5)
        }
    }

    private func displayModeTitle(for mode: DisplayMode) -> String {
        language.text(mode == .nowPlaying ? "display.nowPlaying" : "display.photoStandby")
    }

    private func navigationRow(_ destination: Page, value: String) -> some View {
        Button {
            page = destination
        } label: {
            HStack(spacing: 8) {
                Image(systemName: destination.symbol)
                    .font(.system(size: 12, weight: .medium))
                    .foregroundStyle(accent)
                    .frame(width: 22)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 1) {
                    Text(language.text(destination.rawValue)).lineLimit(1)
                    Text(value).font(.system(size: 11)).foregroundStyle(.secondary).lineLimit(1)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(.vertical, 4)
        }
        .buttonStyle(SettingsRowStyle(accent: accent))
    }

    private func optionRow(_ title: String, selected: Bool, swatch: Color? = nil,
                           action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack {
                if let swatch { Circle().fill(swatch).frame(width: 12, height: 12).accessibilityHidden(true) }
                Text(title)
                Spacer(minLength: 5)
                if selected {
                    Image(systemName: "checkmark")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(accent)
                        .accessibilityHidden(true)
                }
            }
        }
        .buttonStyle(SettingsRowStyle(accent: accent, selected: selected))
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    private func iconButton(_ symbol: String, title: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: symbol)
                .font(.system(size: 10, weight: .semibold))
                .frame(width: 26, height: 26)
                .background(.primary.opacity(0.06), in: RoundedRectangle(cornerRadius: 7))
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(Text(title))
        .help(title)
    }
}

private struct SettingsRowStyle: ButtonStyle {
    @Environment(\.isEnabled) private var isEnabled
    let accent: Color
    var selected = false

    func makeBody(configuration: Configuration) -> some View {
        let shape = RoundedRectangle(cornerRadius: 8)
        let fill = selected ? accent.opacity(configuration.isPressed ? 0.24 : 0.14)
            : Color.primary.opacity(configuration.isPressed ? 0.09 : 0.025)

        configuration.label
            .font(.system(size: 12, weight: .medium))
            .frame(maxWidth: .infinity, minHeight: 32, alignment: .leading)
            .padding(.horizontal, 8)
            .background(fill, in: shape)
            .contentShape(shape)
            .opacity(isEnabled ? 1 : 0.45)
    }
}

private struct SettingsSwitchStyle: ToggleStyle {
    let accent: Color

    func makeBody(configuration: Configuration) -> some View {
        Button {
            configuration.isOn.toggle()
        } label: {
            HStack {
                configuration.label.font(.system(size: 12, weight: .medium))
                Spacer(minLength: 8)
                Capsule()
                    .fill(configuration.isOn ? accent : Color.primary.opacity(0.16))
                    .overlay(alignment: configuration.isOn ? .trailing : .leading) {
                        Circle().fill(.white).frame(width: 12, height: 12).padding(3)
                    }
                    .frame(width: 34, height: 18)
                    .accessibilityHidden(true)
            }
            .frame(minHeight: 28)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityRepresentation {
            Toggle(isOn: configuration.$isOn) { configuration.label }.toggleStyle(.switch)
        }
    }
}
