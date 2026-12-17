using System;

namespace CoolSleep.Core
{
    /// <summary>
    /// 某一刻的播放狀態。Position 是在 ReferenceTime 當下的進度，
    /// 播放中時用 Rate 往後推算，畫面就能每秒更新而不必一直詢問播放器。
    /// </summary>
    public sealed record NowPlaying(
        string Title,
        string? Artist,
        string? Album,
        bool IsPlaying,
        TimeSpan? Duration,
        TimeSpan? Position,
        DateTimeOffset ReferenceTime,
        double Rate = 1,
        string? ArtworkKey = null,
        string? Source = null)
    {
        public TimeSpan? Elapsed(DateTimeOffset now)
        {
            if (Position is not { } position) return null;

            var advancement = IsPlaying
                ? TimeSpan.FromTicks((long)(Math.Max(0, (now - ReferenceTime).Ticks) * SafeRate))
                : TimeSpan.Zero;
            var elapsed = position + advancement;
            if (elapsed < TimeSpan.Zero) return TimeSpan.Zero;
            if (Duration is { } duration && elapsed > duration) return duration;
            return elapsed;
        }

        /// <summary>0 到 1 之間的播放比例；沒有長度或進度時回傳 null。</summary>
        public double? Progress(DateTimeOffset now)
        {
            if (Duration is not { } duration || duration <= TimeSpan.Zero) return null;
            if (Elapsed(now) is not { } elapsed) return null;
            return Math.Clamp(elapsed.TotalSeconds / duration.TotalSeconds, 0, 1);
        }

        /// <summary>「藝人 · 專輯」，兩者都沒有時回傳空字串。</summary>
        public string Details
        {
            get
            {
                var artist = string.IsNullOrWhiteSpace(Artist) ? null : Artist.Trim();
                var album = string.IsNullOrWhiteSpace(Album) ? null : Album.Trim();
                return (artist, album) switch
                {
                    (null, null) => "",
                    (not null, null) => artist,
                    (null, not null) => album,
                    _ => $"{artist} · {album}",
                };
            }
        }

        private double SafeRate => double.IsFinite(Rate) && Rate > 0 ? Rate : 1;
    }
}
