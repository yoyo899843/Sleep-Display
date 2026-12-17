using System;
using System.Globalization;
using Cairo;
using CoolSleep.Core;
using Gtk;

namespace CoolSleep.Linux
{
    /// <summary>
    /// 主視窗。整個畫面用 Cairo／Pango 自己畫，版面與 macOS、Windows 版一致，
    /// 也不受 GTK 佈景主題影響。右上角是設定選單按鈕。
    /// </summary>
    public sealed class MainWindow : Gtk.Window
    {
        private const double FadeSeconds = 0.32;
        private static readonly string[] PreferredFamilies =
        {
            "Ubuntu", "Cantarell", "Noto Sans", "Inter", "Fira Sans", "Roboto", "Open Sans", "Source Sans 3", "DejaVu Sans",
        };
        private static string fontFamily = "Sans";
        private static bool familyHasLight;
        private static readonly TimeSpan ChromeHideDelay = TimeSpan.FromSeconds(3);

        private readonly AppSettings settings;
        private readonly SleepInhibitor inhibitor;
        private readonly MediaMonitor media = new();
        private readonly DrawingArea canvas = new();
        private readonly Button settingsButton = new();
        private readonly DrawingArea settingsIcon = new();
        private readonly CssProvider css = new();
        private Menu? menu;

        private NowPlaying? track;
        private byte[]? artworkBytes;
        private Gdk.Pixbuf? cover;
        private Gdk.Pixbuf? backdrop;

        private double playbackAlpha;
        private DateTime lastFrame = DateTime.UtcNow;
        private uint fadeTimer;
        private readonly uint tickTimer;

        private bool isFullScreen;
        private DateTime lastPointerActivity = DateTime.UtcNow;
        private (double X, double Y)? lastPointer;
        private bool chromeHidden;
        private bool closed;

        public MainWindow(Gtk.Application app, AppSettings settings) : base(WindowType.Toplevel)
        {
            this.settings = settings;
            inhibitor = new SleepInhibitor(app, this);

            Title = "Cool Sleep";
            SetDefaultSize(1100, 680);
            SetSizeRequest(480, 320);
            SetPosition(WindowPosition.Center);

            canvas.AddEvents((int)(Gdk.EventMask.ButtonPressMask | Gdk.EventMask.PointerMotionMask));
            canvas.Drawn += OnDrawn;
            canvas.ButtonPressEvent += OnCanvasButtonPress;
            canvas.MotionNotifyEvent += OnMotion;

            ChooseFonts();
            settingsIcon.SetSizeRequest(16, 14);
            settingsIcon.Halign = Align.Center;
            settingsIcon.Valign = Align.Center;
            settingsIcon.Drawn += OnSettingsIconDrawn;
            settingsButton.Add(settingsIcon);
            settingsButton.Halign = Align.End;
            settingsButton.Valign = Align.Start;
            settingsButton.MarginTop = 16;
            settingsButton.MarginEnd = 16;
            settingsButton.CanFocus = false;
            settingsButton.StyleContext.AddClass("coolsleep-settings");
            settingsButton.Clicked += OnSettingsClicked;
            settingsButton.MotionNotifyEvent += OnMotion;

            var overlay = new Overlay();
            overlay.Add(canvas);
            overlay.AddOverlay(settingsButton);
            Add(overlay);

            StyleContext.AddProviderForScreen(Gdk.Screen.Default, css, StyleProviderPriority.Application);
            ApplyTheme();
            ApplyLanguage();

            KeyPressEvent += OnKeyPress;
            WindowStateEvent += OnWindowState;
            DeleteEvent += OnDelete;

            media.Changed += OnMediaChanged;
            media.Start();

            // 時鐘、進度與自動隱藏游標：每 200 ms 更新一次。
            tickTimer = GLib.Timeout.Add(200, () =>
            {
                if (closed) return false;
                canvas.QueueDraw();
                UpdateChrome();
                return true;
            });
        }

        // ---------- 播放資訊 ----------

        private void OnMediaChanged(NowPlaying? newTrack, byte[]? newArtwork)
        {
            track = newTrack;
            if (!ReferenceEquals(newArtwork, artworkBytes))
            {
                artworkBytes = newArtwork;
                cover = Decode(newArtwork);
                backdrop = cover is null ? null : Thumbnail(cover, 16);
            }
            StartFade();
            canvas.QueueDraw();
        }

        private static Gdk.Pixbuf? Decode(byte[]? bytes)
        {
            if (bytes is null || bytes.Length == 0) return null;
            try
            {
                return new Gdk.Pixbuf(bytes);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Cool Sleep: unsupported artwork: {ex.Message}");
                return null;
            }
        }

        private static Gdk.Pixbuf? Thumbnail(Gdk.Pixbuf source, int size)
        {
            var scale = (double)size / Math.Max(source.Width, source.Height);
            return source.ScaleSimple(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)), Gdk.InterpType.Bilinear);
        }

        /// <summary>播放中淡入封面與資訊；暫停或沒有播放時淡回時鐘。</summary>
        private void StartFade()
        {
            if (fadeTimer != 0 || Math.Abs(TargetPlaybackAlpha - playbackAlpha) < 0.001) return;
            lastFrame = DateTime.UtcNow;
            fadeTimer = GLib.Timeout.Add(16, () =>
            {
                if (closed) return false;
                var now = DateTime.UtcNow;
                var step = (now - lastFrame).TotalSeconds / FadeSeconds;
                lastFrame = now;

                var target = TargetPlaybackAlpha;
                playbackAlpha = target > playbackAlpha
                    ? Math.Min(target, playbackAlpha + step)
                    : Math.Max(target, playbackAlpha - step);
                canvas.QueueDraw();

                if (Math.Abs(target - playbackAlpha) < 0.001)
                {
                    fadeTimer = 0;
                    return false;
                }
                return true;
            });
        }

        private double TargetPlaybackAlpha => track?.IsPlaying == true ? 1 : 0;

        // ---------- 繪製 ----------

        private void OnDrawn(object sender, DrawnArgs args)
        {
            var cr = args.Cr;
            double width = canvas.AllocatedWidth, height = canvas.AllocatedHeight;
            var appearance = settings.Appearance;
            var accent = Palette.Accent(settings.Theme, appearance);

            SetColor(cr, Palette.Background(appearance));
            cr.Paint();

            using (var glow = new RadialGradient(0, 0, 0, 0, 0, 690))
            {
                glow.AddColorStop(0, ToColor(accent, Palette.GlowOpacity(appearance)));
                glow.AddColorStop(1, ToColor(accent, 0));
                cr.SetSource(glow);
                cr.Paint();
            }

            var eased = Ease(playbackAlpha);
            if (backdrop is not null && track is not null && eased > 0)
                DrawBackdrop(cr, backdrop, width, height, Palette.BackdropOpacity(appearance) * eased);

            if (eased < 1)
                WithAlpha(cr, 1 - eased, () => DrawIdleClock(cr, width, height, accent));
            if (eased > 0 && track is not null)
                WithAlpha(cr, eased, () => DrawPlayback(cr, track, width, height, accent));
        }

        private static double Ease(double t) => 0.5 - Math.Cos(Math.Clamp(t, 0, 1) * Math.PI) / 2;

        private static void WithAlpha(Context cr, double alpha, System.Action draw)
        {
            cr.PushGroup();
            draw();
            cr.PopGroupToSource();
            cr.PaintWithAlpha(alpha);
        }

        private static void DrawBackdrop(Context cr, Gdk.Pixbuf image, double width, double height, double alpha)
        {
            // 把很小的縮圖放大鋪滿：雙線性內插的效果就像大範圍模糊。
            var scale = Math.Max(width / image.Width, height / image.Height);
            cr.Save();
            cr.Translate((width - image.Width * scale) / 2, (height - image.Height * scale) / 2);
            cr.Scale(scale, scale);
            Gdk.CairoHelper.SetSourcePixbuf(cr, image, 0, 0);
            using (var pattern = cr.GetSource())
            {
                if (pattern is SurfacePattern surface)
                {
                    surface.Filter = Filter.Bilinear;
                    // 延伸邊緣像素，放大後邊緣才不會淡出成一圈暗框。
                    surface.Extend = Extend.Pad;
                }
            }
            cr.PaintWithAlpha(alpha);
            cr.Restore();
        }

        private void DrawIdleClock(Context cr, double width, double height, Rgb accent)
        {
            var size = PlaybackLayout.IdleClockSize(width, height);
            using var layout = Text(cr, TimeText.Clock(DateTime.Now), size, Pango.Weight.Light);
            layout.GetPixelSize(out var textWidth, out var textHeight);
            var scale = PlaybackLayout.FitScale(textWidth, textHeight, width, height);

            cr.Save();
            cr.Translate((width - textWidth * scale) / 2, (height - textHeight * scale) / 2);
            cr.Scale(scale, scale);
            SetColor(cr, accent);
            Pango.CairoHelper.UpdateLayout(cr, layout);
            Pango.CairoHelper.ShowLayout(cr, layout);
            cr.Restore();
        }

        private void DrawPlayback(Context cr, NowPlaying current, double width, double height, Rgb accent)
        {
            var appearance = settings.Appearance;
            var foreground = Palette.Foreground(appearance);
            var language = settings.Language;
            var layout = PlaybackLayout.For(width, height);
            var columnWidth = layout.DetailsWidth;
            var now = DateTime.Now;
            var elapsed = current.Elapsed(DateTimeOffset.Now);
            var progress = current.Progress(DateTimeOffset.Now);

            // 先以原始大小量出右欄高度，再整體縮放到視窗放得下的大小。
            using var date = Text(cr, language.Date(now), 14, Pango.Weight.Medium);
            using var clock = Text(cr, TimeText.Clock(now), layout.ClockSize, Pango.Weight.Light);
            using var label = Text(cr, language.Text("playback.nowPlaying"), 12, Pango.Weight.Medium);
            using var title = Text(cr, current.Title, 31, Pango.Weight.Semibold, columnWidth, maxLines: 2);
            using var details = Text(cr, current.Details, 14, Pango.Weight.Normal, columnWidth, maxLines: 2);
            using var elapsedText = Text(cr, TimeText.Duration(elapsed), 12, Pango.Weight.Medium);
            using var durationText = Text(cr, TimeText.Duration(current.Duration), 12, Pango.Weight.Medium);

            var dateHeight = PixelHeight(date);
            var clockHeight = PixelHeight(clock);
            var labelHeight = Math.Max(10, PixelHeight(label));
            var titleHeight = PixelHeight(title);
            var detailsHeight = current.Details.Length > 0 ? PixelHeight(details) : 0;
            var hasTimes = elapsed is not null || current.Duration is not null;
            var timesHeight = hasTimes ? PixelHeight(elapsedText) : 0;

            var columnHeight = dateHeight + 5 + clockHeight + 24 + 1 + 24 + labelHeight + 7 + titleHeight
                + (detailsHeight > 0 ? 7 + detailsHeight : 0)
                + (hasTimes || progress is not null ? 19 : 0)
                + (progress is not null ? 4 + 8 : 0)
                + timesHeight;
            var contentHeight = Math.Max(layout.Cover, columnHeight);
            var scale = PlaybackLayout.FitScale(layout.Width, contentHeight, width, height);

            cr.Save();
            cr.Translate((width - layout.Width * scale) / 2, (height - contentHeight * scale) / 2);
            cr.Scale(scale, scale);

            DrawCover(cr, 0, (contentHeight - layout.Cover) / 2, layout.Cover, accent, foreground);

            var x = layout.Cover + layout.Spacing;
            var y = (contentHeight - columnHeight) / 2;

            SetColor(cr, accent);
            y = Show(cr, date, x, y) + 5;
            y = Show(cr, clock, x, y) + 24;

            SetColor(cr, foreground, Palette.HairlineOpacity);
            cr.Rectangle(x, y, columnWidth, 1);
            cr.Fill();
            y += 1 + 24;

            // 「▶ 播放中」
            SetColor(cr, accent);
            var triangleTop = y + (labelHeight - 10) / 2;
            cr.MoveTo(x, triangleTop);
            cr.LineTo(x + 8, triangleTop + 5);
            cr.LineTo(x, triangleTop + 10);
            cr.ClosePath();
            cr.Fill();
            Show(cr, label, x + 14, y + (labelHeight - PixelHeight(label)) / 2);
            y += labelHeight + 7;

            SetColor(cr, foreground);
            y = Show(cr, title, x, y);

            if (detailsHeight > 0)
            {
                SetColor(cr, foreground, Palette.SecondaryOpacity);
                y = Show(cr, details, x, y + 7);
            }

            if (hasTimes || progress is not null) y += 19;
            if (progress is { } ratio)
            {
                SetColor(cr, foreground, Palette.HairlineOpacity);
                RoundedRectangle(cr, x, y, columnWidth, 4, 2);
                cr.Fill();
                if (ratio > 0)
                {
                    SetColor(cr, accent);
                    RoundedRectangle(cr, x, y, Math.Max(4, columnWidth * ratio), 4, 2);
                    cr.Fill();
                }
                y += 4 + 8;
            }

            if (hasTimes)
            {
                SetColor(cr, foreground, Palette.SecondaryOpacity);
                Show(cr, elapsedText, x, y);
                durationText.GetPixelSize(out var durationWidth, out _);
                Show(cr, durationText, x + columnWidth - durationWidth, y);
            }

            cr.Restore();
        }

        private void DrawCover(Context cr, double x, double y, double size, Rgb accent, Rgb foreground)
        {
            var appearance = settings.Appearance;
            const double radius = 22;

            // 柔和陰影：疊幾層逐漸變大、變淡的圓角矩形。
            var shadow = Palette.ShadowOpacity(appearance);
            for (var i = 6; i >= 1; i--)
            {
                var spread = i * 4.0;
                cr.SetSourceRGBA(0, 0, 0, shadow / 9);
                RoundedRectangle(cr, x - spread / 2, y + 13 - spread / 2 + 2, size + spread, size + spread, radius + spread / 2);
                cr.Fill();
            }

            cr.Save();
            RoundedRectangle(cr, x, y, size, size, radius);
            cr.Clip();

            SetColor(cr, Palette.Background(appearance));
            cr.Paint();
            using (var placeholder = new LinearGradient(x, y, x + size, y + size))
            {
                placeholder.AddColorStop(0, ToColor(accent, 0.21));
                placeholder.AddColorStop(1, ToColor(accent, 0.08));
                cr.SetSource(placeholder);
                cr.Paint();
            }

            if (cover is not null)
            {
                var scale = Math.Min(size / cover.Width, size / cover.Height);
                cr.Save();
                cr.Translate(x + (size - cover.Width * scale) / 2, y + (size - cover.Height * scale) / 2);
                cr.Scale(scale, scale);
                Gdk.CairoHelper.SetSourcePixbuf(cr, cover, 0, 0);
                using (var pattern = cr.GetSource())
                {
                    if (pattern is SurfacePattern surface) surface.Filter = Filter.Good;
                }
                cr.Paint();
                cr.Restore();
            }
            else
            {
                DrawPlaceholderIcon(cr, x + size / 2, y + size / 2, accent, foreground);
            }
            cr.Restore();

            SetColor(cr, foreground, 0.12);
            cr.LineWidth = 1;
            RoundedRectangle(cr, x + 0.5, y + 0.5, size - 1, size - 1, radius);
            cr.Stroke();
        }

        private static void DrawPlaceholderIcon(Context cr, double centerX, double centerY, Rgb accent, Rgb foreground)
        {
            cr.Arc(centerX, centerY, 56, 0, 2 * Math.PI);
            SetColor(cr, foreground, 0.05);
            cr.FillPreserve();
            SetColor(cr, foreground, 0.10);
            cr.LineWidth = 1;
            cr.Stroke();

            // 波形圖示
            double[] bars = { 14, 28, 40, 22, 32, 12 };
            const double barWidth = 4, gap = 6;
            var left = centerX - (bars.Length * barWidth + (bars.Length - 1) * gap) / 2;
            SetColor(cr, accent, 0.65);
            for (var i = 0; i < bars.Length; i++)
            {
                RoundedRectangle(cr, left + i * (barWidth + gap), centerY - bars[i] / 2, barWidth, bars[i], 2);
                cr.Fill();
            }
        }

        /// <summary>
        /// 明確挑一套已安裝的無襯線字型。只寫泛稱「Sans」加細體時，系統沒有細體字重的話，
        /// fontconfig 可能每次挑到不同字型（甚至襯線字），時鐘看起來會忽大忽小、字形不一。
        /// 中日韓文字仍會由 fontconfig 自動補上對應字型。
        /// </summary>
        private void ChooseFonts()
        {
            try
            {
                var installed = canvas.PangoContext.Families;
                foreach (var name in PreferredFamilies)
                {
                    var family = Array.Find(installed, f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (family is null) continue;
                    fontFamily = family.Name + ", Sans";
                    familyHasLight = Array.Exists(family.Faces, face =>
                        face.FaceName.Contains("Light", StringComparison.OrdinalIgnoreCase)
                        || face.FaceName.Contains("Thin", StringComparison.OrdinalIgnoreCase));
                    return;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Cool Sleep: cannot list fonts: {ex.Message}");
            }
        }

        private static Pango.Layout Text(Context cr, string text, double pixelSize, Pango.Weight weight,
                                         double? width = null, int maxLines = 0)
        {
            var layout = Pango.CairoHelper.CreateLayout(cr);
            var font = Pango.FontDescription.FromString(fontFamily);
            // 沒有細體字重時用一般字重，避免 fontconfig 改挑別的字型。
            font.Weight = weight == Pango.Weight.Light && !familyHasLight ? Pango.Weight.Normal : weight;
            font.AbsoluteSize = Math.Max(1, pixelSize) * Pango.Scale.PangoScale;
            layout.FontDescription = font;
            layout.SetText(text);
            if (width is { } w)
            {
                layout.Width = (int)(w * Pango.Scale.PangoScale);
                layout.Wrap = Pango.WrapMode.WordChar;
                layout.Ellipsize = Pango.EllipsizeMode.End;
                if (maxLines > 0) layout.Height = -maxLines;
            }
            return layout;
        }

        private static int PixelHeight(Pango.Layout layout)
        {
            layout.GetPixelSize(out _, out var height);
            return height;
        }

        /// <summary>在 (x, y) 畫出文字，回傳文字底部的 y。</summary>
        private static double Show(Context cr, Pango.Layout layout, double x, double y)
        {
            cr.MoveTo(x, y);
            Pango.CairoHelper.UpdateLayout(cr, layout);
            Pango.CairoHelper.ShowLayout(cr, layout);
            return y + PixelHeight(layout);
        }

        private static void RoundedRectangle(Context cr, double x, double y, double width, double height, double radius)
        {
            radius = Math.Min(radius, Math.Min(width, height) / 2);
            cr.NewSubPath();
            cr.Arc(x + width - radius, y + radius, radius, -Math.PI / 2, 0);
            cr.Arc(x + width - radius, y + height - radius, radius, 0, Math.PI / 2);
            cr.Arc(x + radius, y + height - radius, radius, Math.PI / 2, Math.PI);
            cr.Arc(x + radius, y + radius, radius, Math.PI, 3 * Math.PI / 2);
            cr.ClosePath();
        }

        private static void SetColor(Context cr, Rgb color, double alpha = 1) =>
            cr.SetSourceRGBA(color.Rd, color.Gd, color.Bd, alpha);

        private static Color ToColor(Rgb color, double alpha) => new(color.Rd, color.Gd, color.Bd, alpha);

        // ---------- 設定按鈕與選單 ----------

        private void OnSettingsIconDrawn(object sender, DrawnArgs args)
        {
            var cr = args.Cr;
            SetColor(cr, Palette.Foreground(settings.Appearance));
            cr.LineWidth = 1.7;
            cr.LineCap = LineCap.Round;
            for (var i = 0; i < 3; i++)
            {
                cr.MoveTo(1, 1.5 + i * 5.5);
                cr.LineTo(15, 1.5 + i * 5.5);
            }
            cr.Stroke();
        }

        private void OnSettingsClicked(object? sender, EventArgs e)
        {
            var language = settings.Language;
            var newMenu = new Menu();

            newMenu.Append(Submenu(language.Text("language.title"), Enum.GetValues<AppLanguage>(),
                option => option.LanguageName(), option => option == settings.Language, option => settings.Language = option));
            newMenu.Append(Submenu(language.Text("appearance.title"), Enum.GetValues<Appearance>(),
                option => language.Text("appearance." + option.ToString().ToLowerInvariant()),
                option => option == settings.Appearance, option => settings.Appearance = option));
            newMenu.Append(Submenu(language.Text("theme.title"), Enum.GetValues<ColorTheme>(),
                option => language.Text(option.Key()), option => option == settings.Theme, option => settings.Theme = option));
            newMenu.Append(new SeparatorMenuItem());

            var fullScreen = new MenuItem(language.Text(isFullScreen ? "fullscreen.exit" : "fullscreen.enter") + "  (F11)")
            {
                TooltipText = language.Text("fullscreen.hint"),
            };
            fullScreen.Activated += (_, _) => SetFullScreen(!isFullScreen);
            newMenu.Append(fullScreen);

            var quit = new MenuItem(language.Text("app.quit"));
            quit.Activated += (_, _) => Close();
            newMenu.Append(quit);

            newMenu.Deactivated += (_, _) => NotePointerActivity();
            newMenu.ShowAll();
            menu?.Destroy();
            menu = newMenu;
            menu.PopupAtWidget(settingsButton, Gdk.Gravity.SouthEast, Gdk.Gravity.NorthEast, Gtk.Global.CurrentEvent);
        }

        private MenuItem Submenu<T>(string title, T[] options, Func<T, string> label, Func<T, bool> isSelected, System.Action<T> select)
        {
            var item = new MenuItem(title);
            var submenu = new Menu();
            foreach (var option in options)
            {
                var choice = new CheckMenuItem(label(option)) { DrawAsRadio = true, Active = isSelected(option) };
                choice.Activated += (_, _) =>
                {
                    select(option);
                    settings.Save();
                    ApplyTheme();
                    ApplyLanguage();
                    canvas.QueueDraw();
                };
                submenu.Append(choice);
            }
            item.Submenu = submenu;
            return item;
        }

        private void ApplyLanguage()
        {
            settingsButton.TooltipText = settings.Language.Text("settings.title");
        }

        private void ApplyTheme()
        {
            var foreground = Palette.Foreground(settings.Appearance);
            string Rgba(double alpha) => string.Format(CultureInfo.InvariantCulture,
                "rgba({0},{1},{2},{3:0.###})", foreground.R, foreground.G, foreground.B, alpha);

            css.LoadFromData($$"""
                button.coolsleep-settings {
                    min-width: 36px; min-height: 36px; padding: 0;
                    border: none; border-radius: 9px; box-shadow: none; outline: none;
                    background-image: none; background-color: {{Rgba(0.07)}};
                    transition: opacity 320ms ease-in-out;
                }
                button.coolsleep-settings:hover { background-color: {{Rgba(0.13)}}; }
                button.coolsleep-settings:active { background-color: {{Rgba(0.18)}}; }
                button.coolsleep-settings.hidden { opacity: 0; }
                """);
            settingsIcon.QueueDraw();
            canvas.QueueDraw();
        }

        // ---------- 全螢幕、游標與鍵盤 ----------

        private void SetFullScreen(bool on)
        {
            if (on) Fullscreen();
            else Unfullscreen();
        }

        private void OnWindowState(object sender, WindowStateEventArgs args)
        {
            var fullScreen = (args.Event.NewWindowState & Gdk.WindowState.Fullscreen) != 0;
            if (fullScreen == isFullScreen) return;
            isFullScreen = fullScreen;

            // 與 macOS 版相同：只有全螢幕時防止螢幕與電腦因閒置而休眠。
            inhibitor.SetActive(fullScreen);
            NotePointerActivity();
        }

        [GLib.ConnectBefore]
        private void OnKeyPress(object sender, KeyPressEventArgs args)
        {
            switch (args.Event.Key)
            {
                case Gdk.Key.F11:
                    SetFullScreen(!isFullScreen);
                    args.RetVal = true;
                    break;
                case Gdk.Key.Escape when isFullScreen:
                    SetFullScreen(false);
                    args.RetVal = true;
                    break;
            }
            NotePointerActivity();
        }

        private void OnCanvasButtonPress(object sender, ButtonPressEventArgs args)
        {
            if (args.Event.Type == Gdk.EventType.TwoButtonPress && args.Event.Button == 1)
            {
                SetFullScreen(!isFullScreen);
                args.RetVal = true;
            }
            NotePointerActivity();
        }

        private void OnMotion(object sender, MotionNotifyEventArgs args)
        {
            var position = (args.Event.XRoot, args.Event.YRoot);
            if (lastPointer is { } last && Math.Abs(last.X - position.XRoot) + Math.Abs(last.Y - position.YRoot) < 2) return;
            lastPointer = position;
            NotePointerActivity();
        }

        private void NotePointerActivity()
        {
            lastPointerActivity = DateTime.UtcNow;
            UpdateChrome();
        }

        /// <summary>全螢幕時，滑鼠靜止幾秒後隱藏游標和設定按鈕。</summary>
        private void UpdateChrome()
        {
            var menuOpen = menu?.Visible == true;
            var hide = isFullScreen && !menuOpen && DateTime.UtcNow - lastPointerActivity > ChromeHideDelay;
            if (hide == chromeHidden) return;
            chromeHidden = hide;

            if (hide) settingsButton.StyleContext.AddClass("hidden");
            else settingsButton.StyleContext.RemoveClass("hidden");
            settingsButton.Sensitive = !hide;

            if (Window is { } gdkWindow)
                gdkWindow.Cursor = hide ? new Gdk.Cursor(Display, "none") : null;
        }

        private void OnDelete(object sender, DeleteEventArgs args)
        {
            closed = true;
            if (fadeTimer != 0) GLib.Source.Remove(fadeTimer);
            GLib.Source.Remove(tickTimer);
            media.Dispose();
            inhibitor.Dispose();
            Gtk.Application.Quit();
        }
    }
}
