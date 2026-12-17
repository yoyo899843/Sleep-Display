using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace CoolSleep.Core
{
    /// <summary>
    /// 解析 Linux MPRIS（org.mpris.MediaPlayer2.Player）屬性。放在共用專案裡，
    /// 這樣不需要 D-Bus 也能測試。
    /// </summary>
    public static class Mpris
    {
        public const string BusPrefix = "org.mpris.MediaPlayer2.";
        public const string ObjectPath = "/org/mpris/MediaPlayer2";
        public const string PlayerInterface = "org.mpris.MediaPlayer2.Player";

        /// <summary>playerctld 只是轉送其他播放器，略過以免重複。</summary>
        public static bool IsPlayerBusName(string name) =>
            name.StartsWith(BusPrefix, StringComparison.Ordinal) && name != BusPrefix + "playerctld";

        public sealed record PlayerState(string BusName, NowPlaying? Track, string? ArtUrl);

        public static PlayerState Parse(string busName, IDictionary<string, object> properties, DateTimeOffset receivedAt)
        {
            var status = Get(properties, "PlaybackStatus") as string;
            var metadata = Get(properties, "Metadata") as IDictionary<string, object>;
            if (metadata is null) return new PlayerState(busName, null, null);

            var title = Text(Get(metadata, "xesam:title"));
            var artUrl = Text(Get(metadata, "mpris:artUrl"));
            if (title is null)
            {
                // 部分播放器（例如瀏覽器播放本機檔案）只給網址，拿檔名當標題。
                title = FileNameTitle(Text(Get(metadata, "xesam:url")));
            }
            if (title is null) return new PlayerState(busName, null, artUrl);

            var length = Microseconds(Get(metadata, "mpris:length"));
            var position = Microseconds(Get(properties, "Position"));
            var rate = Number(Get(properties, "Rate")) ?? 1;

            var track = new NowPlaying(
                Title: title,
                Artist: JoinedText(Get(metadata, "xesam:artist")) ?? JoinedText(Get(metadata, "xesam:albumArtist")),
                Album: Text(Get(metadata, "xesam:album")),
                IsPlaying: string.Equals(status, "Playing", StringComparison.Ordinal),
                Duration: length is { } d && d > TimeSpan.Zero ? d : null,
                Position: position is { } p && p >= TimeSpan.Zero ? p : null,
                ReferenceTime: receivedAt,
                Rate: rate,
                ArtworkKey: artUrl,
                Source: busName);
            return new PlayerState(busName, track, artUrl);
        }

        /// <summary>
        /// 從多個播放器挑要顯示的那個：優先選正在播放的，
        /// 上一次選中的播放器若仍在播放就繼續用它，避免畫面在兩個播放器之間跳動。
        /// </summary>
        public static PlayerState? Choose(IReadOnlyList<PlayerState> players, string? previousBusName)
        {
            var playing = players.Where(p => p.Track?.IsPlaying == true).ToList();
            if (playing.Count > 0)
                return playing.FirstOrDefault(p => p.BusName == previousBusName) ?? playing[0];

            return players.FirstOrDefault(p => p.BusName == previousBusName && p.Track is not null)
                ?? players.FirstOrDefault(p => p.Track is not null);
        }

        private static object? Get(IDictionary<string, object> dictionary, string key) =>
            dictionary.TryGetValue(key, out var value) ? value : null;

        private static string? Text(object? value) => value switch
        {
            string s when !string.IsNullOrWhiteSpace(s) => s.Trim(),
            _ => null,
        };

        private static string? JoinedText(object? value)
        {
            if (value is string) return Text(value);
            if (value is IEnumerable items)
            {
                var parts = items.Cast<object?>().Select(Text).OfType<string>().ToList();
                return parts.Count > 0 ? string.Join(", ", parts) : null;
            }
            return null;
        }

        private static double? Number(object? value) => value switch
        {
            byte b => b,
            short s => s,
            ushort us => us,
            int i => i,
            uint ui => ui,
            long l => l,
            ulong ul => ul,
            double d when double.IsFinite(d) => d,
            float f when float.IsFinite(f) => f,
            _ => null,
        };

        private static TimeSpan? Microseconds(object? value)
        {
            if (Number(value) is not { } micros || micros < 0 || micros > TimeSpan.MaxValue.TotalMicroseconds) return null;
            return TimeSpan.FromTicks((long)(micros * 10));
        }

        private static string? FileNameTitle(string? url)
        {
            if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
            var name = System.IO.Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(uri.AbsolutePath));
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }
    }
}
