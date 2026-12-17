using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using CoolSleep.Core;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace CoolSleepApp
{
    /// <summary>
    /// 透過 Windows 的系統媒體控制（GSMTC）讀取播放資訊。Spotify、瀏覽器、
    /// 媒體播放器等會出現在音量浮動視窗的 App 都適用。
    /// 所有狀態都在 UI 執行緒上處理；WinRT 事件會先轉回 UI 執行緒。
    /// </summary>
    internal sealed class MediaMonitor : IDisposable
    {
        private readonly Dispatcher dispatcher;
        private readonly DispatcherTimer pollTimer;
        private GlobalSystemMediaTransportControlsSessionManager? manager;
        private GlobalSystemMediaTransportControlsSession? watched;
        private string? watchedId;
        private bool refreshing;
        private bool refreshAgain;
        private bool disposed;

        private string? artworkTrackKey;
        private byte[]? artwork;
        private int artworkAttempts;

        /// <summary>播放狀態更新（在 UI 執行緒觸發）。沒有可顯示的媒體時 track 為 null。</summary>
        public event Action<NowPlaying?, byte[]?>? Changed;

        public MediaMonitor(Dispatcher dispatcher)
        {
            this.dispatcher = dispatcher;
            // 有些 App 的事件不可靠，所以每秒再主動確認一次。
            pollTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromSeconds(1) };
            pollTimer.Tick += (_, _) => RequestRefresh();
        }

        public async Task StartAsync()
        {
            try
            {
                manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            }
            catch (Exception ex)
            {
                // 例如 Windows N 版缺少媒體元件：只顯示時鐘。
                Debug.WriteLine($"Media sessions unavailable: {ex}");
                return;
            }
            if (disposed) return;

            manager.CurrentSessionChanged += OnSessionEvent;
            manager.SessionsChanged += OnSessionEvent;
            pollTimer.Start();
            RequestRefresh();
        }

        private void OnSessionEvent(object? sender, object args) =>
            dispatcher.BeginInvoke(RequestRefresh);

        private void OnMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) =>
            dispatcher.BeginInvoke(() =>
            {
                // 封面常在歌名之後才更新，重新讀一次。
                artworkTrackKey = null;
                RequestRefresh();
            });

        private void OnPlaybackEvent(GlobalSystemMediaTransportControlsSession sender, object args) =>
            dispatcher.BeginInvoke(RequestRefresh);

        private async void RequestRefresh()
        {
            if (disposed || manager is null) return;
            if (refreshing)
            {
                refreshAgain = true;
                return;
            }

            refreshing = true;
            try
            {
                do
                {
                    refreshAgain = false;
                    await RefreshAsync(manager);
                } while (refreshAgain && !disposed);
            }
            catch (Exception ex)
            {
                // Session 可能在讀取途中關閉；下一輪再試。
                Debug.WriteLine($"Media refresh failed: {ex.Message}");
            }
            finally
            {
                refreshing = false;
            }
        }

        private async Task RefreshAsync(GlobalSystemMediaTransportControlsSessionManager manager)
        {
            var session = ChooseSession(manager);
            Watch(session);
            if (session is null)
            {
                Publish(null, null);
                return;
            }

            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            var properties = await session.TryGetMediaPropertiesAsync();
            if (disposed) return;

            var title = Clean(properties?.Title);
            if (properties is null || title is null)
            {
                Publish(null, null);
                return;
            }

            var artist = Clean(properties.Artist) ?? Clean(properties.AlbumArtist);
            var album = Clean(properties.AlbumTitle);
            var trackKey = $"{session.SourceAppUserModelId}\n{title}\n{artist}\n{album}";
            if (trackKey != artworkTrackKey)
            {
                artworkTrackKey = trackKey;
                artwork = null;
                artworkAttempts = 0;
            }
            if (artwork is null && properties.Thumbnail is not null && artworkAttempts < 5)
            {
                artworkAttempts++;
                artwork = await ReadAsync(properties.Thumbnail);
                if (disposed) return;
            }

            var now = DateTimeOffset.Now;
            var duration = timeline.EndTime - timeline.StartTime;
            var position = timeline.Position - timeline.StartTime;
            var reference = timeline.LastUpdatedTime;
            if (reference.Year < 2000 || reference > now) reference = now;
            var hasTimeline = duration > TimeSpan.Zero;

            var track = new NowPlaying(
                Title: title,
                Artist: artist,
                Album: album,
                IsPlaying: playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                Duration: hasTimeline ? duration : null,
                Position: hasTimeline && position >= TimeSpan.Zero ? position : null,
                ReferenceTime: reference,
                Rate: playback.PlaybackRate ?? 1,
                ArtworkKey: artwork is null ? null : $"{trackKey}\n{artwork.Length}",
                Source: session.SourceAppUserModelId);
            Publish(track, artwork);
        }

        /// <summary>優先選正在播放的 session；沒有的話用系統目前的 session。</summary>
        private GlobalSystemMediaTransportControlsSession? ChooseSession(GlobalSystemMediaTransportControlsSessionManager manager)
        {
            var current = manager.GetCurrentSession();
            if (IsPlaying(current)) return current;

            var sessions = manager.GetSessions().ToList();
            var playing = sessions.Where(IsPlaying).ToList();
            return playing.FirstOrDefault(s => s.SourceAppUserModelId == watchedId)
                ?? playing.FirstOrDefault()
                ?? current
                ?? sessions.FirstOrDefault();
        }

        private static bool IsPlaying(GlobalSystemMediaTransportControlsSession? session)
        {
            try
            {
                return session?.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void Watch(GlobalSystemMediaTransportControlsSession? session)
        {
            var id = session?.SourceAppUserModelId;
            if (id == watchedId && (session is null) == (watched is null)) return;

            Unwatch();
            watched = session;
            watchedId = id;
            if (session is null) return;
            session.MediaPropertiesChanged += OnMediaPropertiesChanged;
            session.PlaybackInfoChanged += OnPlaybackEvent;
            session.TimelinePropertiesChanged += OnPlaybackEvent;
        }

        private void Unwatch()
        {
            if (watched is null) return;
            try
            {
                watched.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                watched.PlaybackInfoChanged -= OnPlaybackEvent;
                watched.TimelinePropertiesChanged -= OnPlaybackEvent;
            }
            catch (Exception)
            {
                // Session 已結束，取消訂閱失敗無妨。
            }
            watched = null;
            watchedId = null;
        }

        private static async Task<byte[]?> ReadAsync(IRandomAccessStreamReference reference)
        {
            try
            {
                using var stream = await reference.OpenReadAsync();
                using var input = stream.AsStreamForRead();
                using var buffer = new MemoryStream();
                await input.CopyToAsync(buffer);
                return buffer.Length > 0 ? buffer.ToArray() : null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Artwork read failed: {ex.Message}");
                return null;
            }
        }

        private void Publish(NowPlaying? track, byte[]? art)
        {
            if (!disposed) Changed?.Invoke(track, art);
        }

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            pollTimer.Stop();
            Unwatch();
            if (manager is not null)
            {
                manager.CurrentSessionChanged -= OnSessionEvent;
                manager.SessionsChanged -= OnSessionEvent;
            }
        }
    }
}
