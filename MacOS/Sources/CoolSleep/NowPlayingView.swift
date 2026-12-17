import AppKit
import SwiftUI
import UniformTypeIdentifiers

struct NowPlayingView: View {
    @Binding var appearance: Appearance
    @Binding var language: AppLanguage

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @AppStorage(DisplayTypeface.clockPreferenceKey) private var clockTypeface = DisplayTypeface.original
    @AppStorage(DisplayTypeface.textPreferenceKey) private var textTypeface = DisplayTypeface.original
    @AppStorage("colorTheme") private var theme = ColorTheme.mint
    @AppStorage("customThemeRGB") private var customThemeRGB = 0x72CDB2
    @AppStorage("displayScale") private var displayScale = DisplayScale.standard
    @AppStorage("clockScale") private var clockScale = DisplayScale.standard
    @AppStorage("onlineArtwork") private var onlineArtwork = true
    @AppStorage("playbackArtworkSource") private var displayMode = DisplayMode.nowPlaying
    @AppStorage("slideshowInterval") private var slideshowInterval = SlideshowSchedule.defaultSeconds
    @State private var showingSettings = false
    @State private var choosingArtwork = false
    @State private var importingArtwork = false
    @State private var artworkImportFailed = false
    @State private var standbyPhotos: StandbyPhotos?
    @State private var slideshowPhoto: (file: URL, artwork: AlbumArtwork)?
    @StateObject private var media = MediaRemoteMonitor()

    private var isDark: Bool { appearance == .dark }
    private var clockSizeFactor: CGFloat { DisplayScale.factor(for: clockScale) }

    private var accent: Color {
        theme.accent(for: appearance, customRGB: customThemeRGB)
    }

    private var backgroundColor: Color {
        isDark ? Color(red: 0.045, green: 0.058, blue: 0.067) : Color(red: 0.96, green: 0.98, blue: 0.97)
    }

    private var playingTrack: NowPlaying? {
        guard standbyPhoto == nil, let track = media.track, track.isPlaying else { return nil }
        return track
    }

    private var standbyPhoto: (file: URL, artwork: AlbumArtwork)? {
        guard displayMode == .photoStandby, let standbyPhotos, let firstFile = standbyPhotos.files.first else { return nil }
        return slideshowPhoto ?? (firstFile, standbyPhotos.firstPhoto)
    }

    private var slideshowSchedule: SlideshowSchedule? {
        guard displayMode == .photoStandby, let standbyPhotos, standbyPhotos.files.count > 1,
              let firstPhoto = standbyPhotos.files.first else { return nil }
        return SlideshowSchedule(firstPhoto: firstPhoto, seconds: slideshowInterval)
    }

    private var displayModeSelection: Binding<DisplayMode> {
        Binding {
            standbyPhoto == nil ? .nowPlaying : .photoStandby
        } set: { selection in
            if selection == .photoStandby && standbyPhotos == nil {
                choosingArtwork = true
            } else {
                if displayMode != selection { slideshowPhoto = nil }
                displayMode = selection
            }
        }
    }

    private var coverRequest: CoverRequest? {
        guard onlineArtwork, let track = playingTrack,
              (track.artwork?.pixelSize ?? 0) < 940 else { return nil }
        if track.bundleIdentifier == "com.kkbox.electron-app" {
            return track.artwork.map(CoverRequest.kkbox)
        }
        return AlbumIdentity(artist: track.artist, title: track.album).map(CoverRequest.catalog)
    }

    private var albumArtwork: AlbumArtwork? {
        guard let track = playingTrack else { return nil }

        let original = track.artwork
        if let downloadedCover = media.downloadedCover,
           downloadedCover.id == coverRequest?.id, downloadedCover.artwork.isUpgrade(from: original) {
            return downloadedCover.artwork
        }
        return original
    }

    var body: some View {
        let track = playingTrack
        let artwork = albumArtwork
        let photo = standbyPhoto
        let requestedCover = coverRequest
        let schedule = slideshowSchedule

        GeometryReader { geometry in
            let viewport = geometry.size
            let available = CGSize(width: max(1, viewport.width - 40), height: max(1, viewport.height - 104))

            ZStack {
                if photo != nil {
                    photoStandbyClock(viewport: viewport)
                        .transition(.opacity)
                        .zIndex(2)
                } else if let track {
                    playback(track, artwork: artwork, viewportWidth: viewport.width, available: available)
                        .transition(.opacity)
                        .zIndex(1)
                } else {
                    let clockSize = min(260, viewport.width * 0.23, viewport.height * 0.48)
                    idleClock(size: clockSize, available: available, foreground: accent)
                        .transition(.opacity)
                        .zIndex(0)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .background {
            Group {
                if let photo {
                    photoBackdrop(photo.artwork, file: photo.file)
                } else {
                    backdrop(artwork)
                }
            }
            .ignoresSafeArea()
        }
        .overlay {
            if showingSettings {
                Color.clear
                    .contentShape(Rectangle())
                    .onTapGesture { showingSettings = false }
                    .accessibilityHidden(true)
            }
        }
        .overlay(alignment: .topTrailing) { settingsOverlay.padding(16) }
        .fileImporter(isPresented: $choosingArtwork, allowedContentTypes: [.image], allowsMultipleSelection: true,
                      onCompletion: importArtwork)
        .alert(language.text("artwork.importFailed"), isPresented: $artworkImportFailed) {
            Button(language.text("settings.done"), role: .cancel) {}
        } message: {
            Text(language.text("artwork.importFailedHint"))
        }
        .animation(reduceMotion ? nil : .easeInOut(duration: 0.32), value: track != nil)
        .animation(reduceMotion ? nil : .easeInOut(duration: 0.32), value: photo != nil)
        .task { await media.listen() }
        .task {
            let savedPhotos = await CustomArtworkStore.shared.load()
            if standbyPhotos == nil { standbyPhotos = savedPhotos }
        }
        .task(id: schedule) {
            if let schedule { await rotateStandbyPhotos(using: schedule) }
        }
        .task(id: requestedCover?.id) {
            if let requestedCover, requestedCover.id != media.downloadedCover?.id {
                await media.loadCover(requestedCover)
            }
        }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.willTerminateNotification)) { _ in
            media.stop()
        }
    }

    private var settingsOverlay: some View {
        let overPhoto = standbyPhoto != nil
        let buttonColor = overPhoto ? Color.white : (showingSettings ? accent : .primary)
        let buttonFill = overPhoto ? Color.black.opacity(0.50) : Color.primary.opacity(showingSettings ? 0.13 : 0.07)

        return VStack(alignment: .trailing, spacing: 8) {
            Button {
                showingSettings.toggle()
            } label: {
                Image(systemName: "line.3.horizontal")
                    .font(.system(size: 17, weight: .medium))
                    .foregroundStyle(buttonColor)
                    .frame(width: 36, height: 36)
                    .background(buttonFill, in: RoundedRectangle(cornerRadius: 9))
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .help(language.text("settings.title"))
            .accessibilityLabel(Text(language.text("settings.title")))
            .accessibilityAddTraits(showingSettings ? .isSelected : [])

            if showingSettings {
                SettingsPanel(
                    displayScale: $displayScale, clockScale: $clockScale,
                    displayMode: displayModeSelection, slideshowInterval: $slideshowInterval, onlineArtwork: $onlineArtwork,
                    clockTypeface: $clockTypeface, textTypeface: $textTypeface, appearance: $appearance,
                    theme: $theme, customThemeRGB: $customThemeRGB, language: $language,
                    photoCount: standbyPhotos?.files.count ?? 0, importingArtwork: importingArtwork,
                    chooseArtwork: { choosingArtwork = true }, close: { showingSettings = false }
                )
            }
        }
    }

    private func importArtwork(_ result: Result<[URL], Error>) {
        switch result {
        case .success(let urls):
            guard !importingArtwork else { return }
            importingArtwork = true
            Task {
                defer { importingArtwork = false }
                do {
                    let photos = try await CustomArtworkStore.shared.importPhotos(from: urls)
                    slideshowPhoto = nil
                    standbyPhotos = photos
                    displayMode = .photoStandby
                } catch {
                    artworkImportFailed = true
                }
            }
        case .failure(let error):
            artworkImportFailed = (error as? CocoaError)?.code != .userCancelled
        }
    }

    private func rotateStandbyPhotos(using schedule: SlideshowSchedule) async {
        guard let photos = standbyPhotos, slideshowSchedule == schedule else { return }
        var index = slideshowPhoto.flatMap { photos.files.firstIndex(of: $0.file) } ?? 0

        while !Task.isCancelled {
            do {
                try await Task.sleep(for: .seconds(schedule.seconds))
            } catch {
                return
            }

            index = (index + 1) % photos.files.count
            let file = photos.files[index]
            let artwork: AlbumArtwork? = if index == 0 { photos.firstPhoto } else {
                await CustomArtworkStore.shared.loadPhoto(at: file)
            }
            guard !Task.isCancelled, slideshowSchedule == schedule else { return }
            if let artwork {
                withAnimation(reduceMotion ? nil : .easeInOut(duration: 0.35)) {
                    slideshowPhoto = (file, artwork)
                }
            }
        }
    }

    private func fittedContent<Content: View>(
        in size: CGSize, upTo limit: CGFloat, axes: Axis.Set = .vertical, alignment: Alignment = .center,
        @ViewBuilder content: @escaping (CGFloat) -> Content
    ) -> some View {
        ViewThatFits(in: axes) {
            ForEach(DisplayScale.candidates(upTo: limit), id: \.self) { scale in
                content(scale).fixedSize(horizontal: axes.contains(.horizontal), vertical: true)
            }
        }
        .frame(width: size.width, height: size.height, alignment: alignment)
    }

    private func playback(_ track: NowPlaying, artwork: AlbumArtwork?, viewportWidth: CGFloat, available: CGSize) -> some View {
        let coverSize = max(1, min(470, viewportWidth * 0.41, available.height))
        let spacing = max(32, coverSize * 0.15)
        let detailsWidth = max(1, min(460, viewportWidth - 76 - coverSize - spacing))
        let baseSize = CGSize(width: coverSize + spacing + detailsWidth, height: coverSize)
        let limit = DisplayScale.fitting(displayScale, content: baseSize, in: available)

        return fittedContent(in: available, upTo: limit) { scale in
            HStack(alignment: .center, spacing: spacing * scale) {
                cover(artwork, scale: scale).frame(width: coverSize * scale, height: coverSize * scale)

                playbackColumn(
                    track, clockSize: min(108, coverSize * 0.27) * scale, scale: scale,
                    width: detailsWidth * scale, availableHeight: available.height
                )
            }
        }
    }

    private func idleClock(size: CGFloat, available: CGSize, foreground: Color, alignment: Alignment = .center) -> some View {
        let limit = DisplayScale.factor(for: displayScale) * clockSizeFactor
        return TimelineView(.periodic(from: .now, by: 1)) { context in
            let time = Self.clockFormatter.string(from: context.date)
            fittedContent(in: available, upTo: limit, axes: [.horizontal, .vertical], alignment: alignment) { scale in
                clockDigits(time, size: size * scale)
                    .foregroundStyle(foreground)
            }
        }
    }

    private func photoStandbyClock(viewport: CGSize) -> some View {
        let inset = min(72, max(28, viewport.width * 0.045))
        let available = CGSize(width: max(1, viewport.width - 2 * inset), height: max(1, viewport.height - 56 - inset))
        let clockSize = min(180, viewport.width * 0.17, viewport.height * 0.34)

        return idleClock(size: clockSize, available: available, foreground: .white, alignment: .bottomLeading)
            .shadow(color: .black.opacity(0.65), radius: 8, y: 2)
            .padding([.leading, .bottom], inset)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .bottomLeading)
    }

    private func playbackColumn(_ track: NowPlaying, clockSize: CGFloat, scale: CGFloat,
                                width: CGFloat, availableHeight: CGFloat) -> some View {
        TimelineView(.periodic(from: .now, by: 1)) { context in
            let time = Self.clockFormatter.string(from: context.date)
            let date = language.dateString(for: context.date)
            let standardHeader = clockHeader(time: time, date: date, size: clockSize, scale: scale)

            PlaybackColumnLayout(width: width, availableHeight: availableHeight) {
                standardHeader.hidden().accessibilityHidden(true)

                ViewThatFits(in: .vertical) {
                    ForEach(DisplayScale.candidates(upTo: clockSizeFactor), id: \.self) { factor in
                        clockHeader(time: time, date: date, size: clockSize * factor, scale: scale)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                }

                VStack(alignment: .leading, spacing: 0) {
                    Rectangle().fill(.primary.opacity(0.13)).frame(height: scale).padding(.vertical, 24 * scale)
                    trackDetails(track, scale: scale)
                }
            }
        }
    }

    private func backdrop(_ artwork: AlbumArtwork?) -> some View {
        ZStack {
            backgroundColor
            RadialGradient(
                colors: [accent.opacity(isDark ? 0.15 : 0.17), .clear],
                center: .topLeading, startRadius: 0, endRadius: 690
            )
            if let artwork {
                GeometryReader { geometry in
                    Image(decorative: artwork.image, scale: 1)
                        .resizable()
                        .scaledToFill()
                        .frame(width: geometry.size.width, height: geometry.size.height)
                        .clipped()
                        .blur(radius: 100)
                        .opacity(isDark ? 0.16 : 0.12)
                }
                .transition(.opacity)
                .zIndex(1)
            }
        }
        .accessibilityHidden(true)
    }

    private func photoBackdrop(_ photo: AlbumArtwork, file: URL) -> some View {
        GeometryReader { geometry in
            ZStack {
                Color.black
                Image(decorative: photo.image, scale: 1)
                    .resizable()
                    .interpolation(.high)
                    .scaledToFit()
                    .frame(width: geometry.size.width, height: geometry.size.height)
                    .id(file)
                    .transition(.opacity)
                    .zIndex(1)
            }
        }
        .accessibilityHidden(true)
    }

    private func cover(_ artwork: AlbumArtwork?, scale: CGFloat) -> some View {
        let outline = RoundedRectangle(cornerRadius: 22 * scale)
        let placeholderColors = [accent.opacity(0.21), accent.opacity(0.08)]
        let artworkLabel = Text(language.text("artwork.album"))

        return ZStack {
            backgroundColor
            LinearGradient(colors: placeholderColors, startPoint: .topLeading, endPoint: .bottomTrailing)
            if let artwork {
                GeometryReader { geometry in
                    Image(artwork.image, scale: 1, label: artworkLabel)
                        .resizable()
                        .interpolation(.high)
                        .scaledToFit()
                        .frame(width: geometry.size.width, height: geometry.size.height)
                }
                .accessibilityLabel(artworkLabel)
            } else {
                ZStack {
                    Circle().fill(.primary.opacity(0.05))
                        .frame(width: 112 * scale, height: 112 * scale)
                    Circle().strokeBorder(.primary.opacity(0.10), lineWidth: scale)
                        .frame(width: 112 * scale, height: 112 * scale)
                    Image(systemName: "waveform")
                        .font(.system(size: 42 * scale, weight: .light))
                        .foregroundStyle(accent.opacity(0.65))
                }
                .accessibilityHidden(true)
            }
        }
        .clipShape(outline)
        .overlay { outline.strokeBorder(.primary.opacity(0.12), lineWidth: scale) }
        .shadow(color: .black.opacity(isDark ? 0.30 : 0.16), radius: 23 * scale, y: 13 * scale)
    }

    private func clockHeader(time: String, date: String, size: CGFloat, scale: CGFloat) -> some View {
        VStack(alignment: .leading, spacing: 5 * scale) {
            textTypeface.text(date, size: 14 * scale, weight: .medium)
            clockDigits(time, size: size)
        }
        .foregroundStyle(accent)
    }

    private func clockDigits(_ time: String, size: CGFloat) -> some View {
        let tracking = clockTypeface == .original || clockTypeface == .rounded ? -size * 0.055 : 0

        return Text(time)
            .font(clockTypeface.clockFont(size: size))
            .tracking(tracking)
            .lineLimit(1)
            .minimumScaleFactor(0.65)
            .accessibilityLabel(Text(language.text("clock.currentTime", time)))
    }

    private func trackDetails(_ track: NowPlaying, scale: CGFloat) -> some View {
        VStack(alignment: .leading, spacing: 7 * scale) {
            Label {
                textTypeface.text(language.text("playback.nowPlaying"), size: 12 * scale, weight: .medium)
            } icon: {
                Image(systemName: "play.fill")
            }
            .font(textTypeface.textFont(size: 12 * scale, weight: .medium))
            .foregroundStyle(accent)

            textTypeface.text(track.title, size: 31 * scale, weight: .semibold)
                .lineLimit(2)
                .fixedSize(horizontal: false, vertical: true)

            let details = [track.artist, track.album].compactMap { $0 }.joined(separator: " · ")
            if !details.isEmpty {
                textTypeface.text(details, size: 14 * scale)
                    .foregroundStyle(.secondary)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
            }

            progress(track, scale: scale).padding(.top, 12 * scale)
        }
    }

    private func progress(_ track: NowPlaying, scale: CGFloat) -> some View {
        TimelineView(.periodic(from: .now, by: 0.2)) { context in
            let elapsed = track.elapsed(at: context.date)

            VStack(alignment: .leading, spacing: 8 * scale) {
                if let duration = track.duration, let elapsed {
                    GeometryReader { geometry in
                        ZStack(alignment: .leading) {
                            Capsule().fill(.primary.opacity(0.13))
                            Capsule().fill(accent).frame(width: geometry.size.width * (elapsed / duration))
                        }
                    }
                    .frame(height: 4 * scale)
                    .accessibilityHidden(true)
                }

                if elapsed != nil || track.duration != nil {
                    let elapsedText = Self.formattedDuration(elapsed)
                    let durationText = Self.formattedDuration(track.duration)

                    HStack {
                        Text(elapsedText)
                        Spacer()
                        Text(durationText)
                    }
                    .font(textTypeface.textFont(size: 12 * scale, weight: .medium).monospacedDigit())
                    .foregroundStyle(.secondary)
                    .accessibilityElement(children: .ignore)
                    .accessibilityLabel(Text(language.text("playback.progress", elapsedText, durationText)))
                }
            }
        }
    }

    private static let clockFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.timeZone = .autoupdatingCurrent
        formatter.dateFormat = "HH:mm"
        return formatter
    }()

    private static func formattedDuration(_ time: TimeInterval?) -> String {
        guard let time, let seconds = Int(exactly: time.rounded(.down)) else { return "–:––" }
        if seconds >= 3600 {
            return String(format: "%lld:%02lld:%02lld", seconds / 3600, (seconds / 60) % 60, seconds % 60)
        }
        return String(format: "%lld:%02lld", seconds / 60, seconds % 60)
    }
}

private struct PlaybackColumnLayout: Layout {
    let width: CGFloat
    let availableHeight: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let sizes = measure(subviews)
        return CGSize(width: width, height: max(sizes.standard, sizes.clock) + sizes.details)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let sizes = measure(subviews)
        let visibleHeight = sizes.clock + sizes.details
        let top = CGPoint(x: bounds.minX, y: bounds.midY - visibleHeight / 2)

        subviews[0].place(at: top, anchor: .topLeading, proposal: ProposedViewSize(width: width, height: nil))
        subviews[1].place(at: top, anchor: .topLeading, proposal: sizes.clockProposal)
        subviews[2].place(at: CGPoint(x: top.x, y: top.y + sizes.clock), anchor: .topLeading,
                          proposal: ProposedViewSize(width: width, height: nil))
    }

    private func measure(_ subviews: Subviews) -> (standard: CGFloat, clock: CGFloat, details: CGFloat, clockProposal: ProposedViewSize) {
        let widthProposal = ProposedViewSize(width: width, height: nil)
        let standard = subviews[0].sizeThatFits(widthProposal).height
        let details = subviews[2].sizeThatFits(widthProposal).height

        // The surrounding layout fits against the standard clock size. An enlarged clock only uses spare height.
        let clockProposal = ProposedViewSize(width: width, height: max(standard, availableHeight - details))
        let clock = subviews[1].sizeThatFits(clockProposal).height
        return (standard, clock, details, clockProposal)
    }
}
