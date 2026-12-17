using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CoolSleep.Core;

namespace CoolSleepApp
{
    public partial class MainWindow : Window
    {
        private static readonly TimeSpan ChromeHideDelay = TimeSpan.FromSeconds(3);
        private static readonly Duration FadeDuration = new(TimeSpan.FromMilliseconds(320));

        private readonly AppSettings settings = AppSettings.Load();
        private readonly PowerManager power = new();
        private readonly MediaMonitor media;
        private readonly DispatcherTimer tick;

        private NowPlaying? track;
        private byte[]? artworkBytes;
        private bool showingPlayback;

        private bool isFullScreen;
        private WindowState restoreState;
        private WindowStyle restoreStyle;
        private ResizeMode restoreResizeMode;
        private DateTime lastPointerActivity = DateTime.UtcNow;
        private Point? lastPointerPosition;
        private bool chromeHidden;

        public MainWindow()
        {
            InitializeComponent();

            media = new MediaMonitor(Dispatcher);
            media.Changed += OnMediaChanged;

            tick = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = TimeSpan.FromMilliseconds(200) };
            tick.Tick += (_, _) => OnTick();

            SourceInitialized += (_, _) => ApplyTitleBarTheme();
            SizeChanged += (_, _) => UpdateLayoutSizes();
            Loaded += async (_, _) =>
            {
                ApplyTheme();
                ApplyLanguage();
                UpdateLayoutSizes();
                OnTick();
                tick.Start();
                await media.StartAsync();
            };
        }

        // ---------- 播放資訊 ----------

        private void OnMediaChanged(NowPlaying? newTrack, byte[]? newArtwork)
        {
            track = newTrack;
            if (!ReferenceEquals(newArtwork, artworkBytes))
            {
                artworkBytes = newArtwork;
                ShowArtwork(newArtwork);
            }

            if (track is not null)
            {
                TitleText.Text = track.Title;
                DetailsText.Text = track.Details;
                DetailsText.Visibility = track.Details.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            UpdateMode();
            UpdateProgress();
        }

        private void ShowArtwork(byte[]? bytes)
        {
            var cover = Decode(bytes, decodeWidth: null);
            CoverArt.Background = cover is null ? null : new ImageBrush(cover) { Stretch = Stretch.Uniform };
            CoverPlaceholder.Visibility = cover is null ? Visibility.Visible : Visibility.Collapsed;

            // 背景只需要模糊的大色塊，用很小的解析度解碼即可。
            BackdropImage.Source = Decode(bytes, decodeWidth: 64);
            UpdateBackdropOpacity();
        }

        private static BitmapSource? Decode(byte[]? bytes, int? decodeWidth)
        {
            if (bytes is null || bytes.Length == 0) return null;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = new MemoryStream(bytes);
                if (decodeWidth is { } width) image.DecodePixelWidth = width;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>播放中顯示封面與資訊；暫停或沒有播放時只顯示時鐘（與 macOS 版相同）。</summary>
        private void UpdateMode()
        {
            var playing = track?.IsPlaying == true;
            if (playing == showingPlayback) return;
            showingPlayback = playing;

            Fade(PlaybackView, playing);
            Fade(IdleView, !playing);
            UpdateBackdropOpacity();
        }

        private void UpdateBackdropOpacity()
        {
            var visible = showingPlayback && BackdropImage.Source is not null;
            var target = visible ? Palette.BackdropOpacity(settings.Appearance) : 0;
            BackdropImage.BeginAnimation(OpacityProperty, new DoubleAnimation(target, FadeDuration));
        }

        private static void Fade(UIElement element, bool visible)
        {
            if (visible) element.Visibility = Visibility.Visible;
            var animation = new DoubleAnimation(visible ? 1 : 0, FadeDuration)
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            if (!visible)
            {
                animation.Completed += (_, _) =>
                {
                    if (element.Opacity == 0) element.Visibility = Visibility.Collapsed;
                };
            }
            element.BeginAnimation(OpacityProperty, animation);
        }

        // ---------- 時鐘與進度 ----------

        private void OnTick()
        {
            var now = DateTime.Now;
            var clock = TimeText.Clock(now);
            if (IdleClock.Text != clock) IdleClock.Text = clock;
            if (PlaybackClock.Text != clock) PlaybackClock.Text = clock;

            var date = settings.Language.Date(now);
            if (DateText.Text != date) DateText.Text = date;

            UpdateProgress();
            UpdateChrome();
        }

        private void UpdateProgress()
        {
            if (track is null) return;

            var now = DateTimeOffset.Now;
            var elapsed = track.Elapsed(now);
            var progress = track.Progress(now);

            ProgressTrack.Visibility = progress is null ? Visibility.Collapsed : Visibility.Visible;
            if (progress is { } ratio)
            {
                ProgressDone.Width = new GridLength(ratio, GridUnitType.Star);
                ProgressLeft.Width = new GridLength(1 - ratio, GridUnitType.Star);
            }

            var hasTimes = elapsed is not null || track.Duration is not null;
            ProgressTimes.Visibility = hasTimes ? Visibility.Visible : Visibility.Collapsed;
            ElapsedText.Text = TimeText.Duration(elapsed);
            DurationText.Text = TimeText.Duration(track.Duration);
        }

        private void UpdateLayoutSizes()
        {
            var width = Root.ActualWidth;
            var height = Root.ActualHeight;
            if (width <= 0 || height <= 0) return;

            var layout = PlaybackLayout.For(width, height);
            CoverHost.Width = CoverHost.Height = layout.Cover;
            DetailsColumn.Width = layout.DetailsWidth;
            DetailsColumn.Margin = new Thickness(layout.Spacing, 0, 0, 0);
            PlaybackClock.FontSize = layout.ClockSize;
            IdleClock.FontSize = PlaybackLayout.IdleClockSize(width, height);

            Glow.Fill = GlowBrush();
        }

        // ---------- 全螢幕與防休眠 ----------

        private void SetFullScreen(bool on)
        {
            if (on == isFullScreen) return;

            if (on)
            {
                restoreState = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
                restoreStyle = WindowStyle;
                restoreResizeMode = ResizeMode;

                // 先切回一般大小再最大化，無框視窗才會蓋住工作列。
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                WindowState = WindowState.Normal;
                WindowState = WindowState.Maximized;
            }
            else
            {
                WindowStyle = restoreStyle;
                ResizeMode = restoreResizeMode;
                WindowState = restoreState;
            }

            isFullScreen = on;
            // 與 macOS 版相同：只有全螢幕時防止螢幕與電腦因閒置而休眠。
            power.PreventSleep(on);
            lastPointerActivity = DateTime.UtcNow;
            UpdateChrome();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.F11:
                    SetFullScreen(!isFullScreen);
                    e.Handled = true;
                    break;
                case Key.Escape when isFullScreen:
                    SetFullScreen(false);
                    e.Handled = true;
                    break;
            }
            NotePointerActivity();
        }

        private void OnRootMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                SetFullScreen(!isFullScreen);
                e.Handled = true;
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            // WPF 在版面變動時也會送出 MouseMove，只在游標真的移動時才算。
            var position = e.GetPosition(this);
            if (lastPointerPosition is { } last && (position - last).Length < 2) return;
            lastPointerPosition = position;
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
            var menuOpen = SettingsButton.ContextMenu?.IsOpen == true;
            var hide = isFullScreen && !menuOpen && DateTime.UtcNow - lastPointerActivity > ChromeHideDelay;
            if (hide == chromeHidden) return;
            chromeHidden = hide;

            Cursor = hide ? Cursors.None : null;
            SettingsButton.IsHitTestVisible = !hide;
            SettingsButton.BeginAnimation(OpacityProperty, new DoubleAnimation(hide ? 0 : 1, FadeDuration));
        }

        // ---------- 設定選單 ----------

        private void OnSettingsClick(object sender, RoutedEventArgs e)
        {
            var language = settings.Language;
            var menu = new ContextMenu
            {
                PlacementTarget = SettingsButton,
                Placement = PlacementMode.Bottom,
                HorizontalOffset = SettingsButton.ActualWidth,
            };
            // 讓選單右緣對齊按鈕右緣。
            menu.Opened += (_, _) => menu.HorizontalOffset = SettingsButton.ActualWidth - menu.ActualWidth;
            menu.Closed += (_, _) => NotePointerActivity();

            var languageMenu = new MenuItem { Header = language.Text("language.title") };
            foreach (var option in Enum.GetValues<AppLanguage>())
                languageMenu.Items.Add(Choice(option.LanguageName(), option == settings.Language, () => settings.Language = option));

            var appearanceMenu = new MenuItem { Header = language.Text("appearance.title") };
            foreach (var option in Enum.GetValues<Appearance>())
                appearanceMenu.Items.Add(Choice(language.Text("appearance." + option.ToString().ToLowerInvariant()),
                    option == settings.Appearance, () => settings.Appearance = option));

            var themeMenu = new MenuItem { Header = language.Text("theme.title") };
            foreach (var option in Enum.GetValues<ColorTheme>())
                themeMenu.Items.Add(Choice(language.Text(option.Key()), option == settings.Theme, () => settings.Theme = option));

            var fullScreen = new MenuItem
            {
                Header = language.Text(isFullScreen ? "fullscreen.exit" : "fullscreen.enter"),
                InputGestureText = "F11",
                ToolTip = language.Text("fullscreen.hint"),
            };
            fullScreen.Click += (_, _) => SetFullScreen(!isFullScreen);

            var quit = new MenuItem { Header = language.Text("app.quit"), InputGestureText = "Alt+F4" };
            quit.Click += (_, _) => Close();

            menu.Items.Add(languageMenu);
            menu.Items.Add(appearanceMenu);
            menu.Items.Add(themeMenu);
            menu.Items.Add(new Separator());
            menu.Items.Add(fullScreen);
            menu.Items.Add(quit);

            SettingsButton.ContextMenu = menu;
            menu.IsOpen = true;
        }

        private MenuItem Choice(string header, bool isChecked, Action select)
        {
            var item = new MenuItem { Header = header, IsCheckable = true, IsChecked = isChecked };
            item.Click += (_, _) =>
            {
                select();
                settings.Save();
                ApplyTheme();
                ApplyLanguage();
                OnTick();
            };
            return item;
        }

        // ---------- 外觀與語言 ----------

        private void ApplyLanguage()
        {
            var language = settings.Language;
            // 讓 WPF 選用繁體中文字形。
            Language = XmlLanguage.GetLanguage(language == AppLanguage.TraditionalChinese ? "zh-TW" : "en-US");
            NowPlayingLabel.Text = language.Text("playback.nowPlaying");
            SettingsButton.ToolTip = language.Text("settings.title");
            AutomationLabel(CoverArt, language.Text("artwork.album"));
        }

        private static void AutomationLabel(DependencyObject element, string label) =>
            System.Windows.Automation.AutomationProperties.SetName(element, label);

        private void ApplyTheme()
        {
            var appearance = settings.Appearance;
            var accent = ToColor(Palette.Accent(settings.Theme, appearance));
            var foreground = ToColor(Palette.Foreground(appearance));
            var background = ToColor(Palette.Background(appearance));

            Resources["BackgroundBrush"] = Brush(background);
            Resources["ForegroundBrush"] = Brush(foreground);
            Resources["SecondaryBrush"] = Brush(foreground, Palette.SecondaryOpacity);
            Resources["HairlineBrush"] = Brush(foreground, Palette.HairlineOpacity);
            Resources["AccentBrush"] = Brush(accent);
            Resources["AccentSoftBrush"] = Brush(accent, 0.65);
            Resources["ButtonFillBrush"] = Brush(foreground, 0.07);
            Resources["ButtonHoverBrush"] = Brush(foreground, 0.13);
            Resources["PlaceholderDiscBrush"] = Brush(foreground, 0.05);

            var placeholder = new LinearGradientBrush(WithAlpha(accent, 0.21), WithAlpha(accent, 0.08), new Point(0, 0), new Point(1, 1));
            placeholder.Freeze();
            Resources["PlaceholderBrush"] = placeholder;

            CoverShadow.Opacity = Palette.ShadowOpacity(appearance);
            Glow.Fill = GlowBrush();
            UpdateBackdropOpacity();
            ApplyTitleBarTheme();
        }

        private Brush GlowBrush()
        {
            var accent = ToColor(Palette.Accent(settings.Theme, settings.Appearance));
            var brush = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                Center = new Point(0, 0),
                GradientOrigin = new Point(0, 0),
                RadiusX = 690,
                RadiusY = 690,
                GradientStops =
                {
                    new GradientStop(WithAlpha(accent, Palette.GlowOpacity(settings.Appearance)), 0),
                    new GradientStop(WithAlpha(accent, 0), 1),
                },
            };
            brush.Freeze();
            return brush;
        }

        private static Color ToColor(Rgb rgb) => Color.FromRgb(rgb.R, rgb.G, rgb.B);

        private static Color WithAlpha(Color color, double opacity) =>
            Color.FromArgb((byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255), color.R, color.G, color.B);

        private static SolidColorBrush Brush(Color color, double opacity = 1)
        {
            var brush = new SolidColorBrush(WithAlpha(color, opacity));
            brush.Freeze();
            return brush;
        }

        // 深色外觀時標題列也用深色（Windows 10 20H1 以上）。
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private void ApplyTitleBarTheme()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            var dark = settings.Appearance == Appearance.Dark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
        }

        protected override void OnClosed(EventArgs e)
        {
            tick.Stop();
            media.Dispose();
            power.Dispose();
            base.OnClosed(e);
        }
    }
}
