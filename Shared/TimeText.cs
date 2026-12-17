using System;

namespace CoolSleep.Core
{
    public static class TimeText
    {
        public const string Unknown = "–:––";

        /// <summary>歌曲時間：未滿一小時為 m:ss，超過一小時為 h:mm:ss。</summary>
        public static string Duration(TimeSpan? time)
        {
            if (time is not { } value || value < TimeSpan.Zero) return Unknown;

            var seconds = (long)Math.Floor(value.TotalSeconds);
            return seconds >= 3600
                ? $"{seconds / 3600}:{seconds / 60 % 60:D2}:{seconds % 60:D2}"
                : $"{seconds / 60}:{seconds % 60:D2}";
        }

        /// <summary>24 小時制 HH:mm，與 macOS 版相同。</summary>
        public static string Clock(DateTime localTime) => $"{localTime.Hour:D2}:{localTime.Minute:D2}";
    }
}
