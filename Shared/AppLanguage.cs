using System;
using System.Collections.Generic;

namespace CoolSleep.Core
{
    public enum AppLanguage
    {
        TraditionalChinese,
        English,
    }

    /// <summary>
    /// 介面文字與日期。日期自己組字串，不依賴系統的 ICU／地區資料，
    /// 所以在精簡的 Linux 環境也能正確顯示。
    /// </summary>
    public static class Strings
    {
        private static readonly Dictionary<string, (string Zh, string En)> Table = new()
        {
            ["app.title"] = ("Cool Sleep", "Cool Sleep"),
            ["settings.title"] = ("顯示設定", "Display Settings"),
            ["language.title"] = ("語言", "Language"),
            ["appearance.title"] = ("外觀", "Appearance"),
            ["appearance.dark"] = ("深色", "Dark"),
            ["appearance.light"] = ("淺色", "Light"),
            ["theme.title"] = ("配色主題", "Color Theme"),
            ["theme.mint"] = ("薄荷", "Mint"),
            ["theme.ocean"] = ("海藍", "Ocean"),
            ["theme.lavender"] = ("薰衣草", "Lavender"),
            ["theme.amber"] = ("琥珀", "Amber"),
            ["theme.graphite"] = ("石墨", "Graphite"),
            ["fullscreen.enter"] = ("進入全螢幕", "Enter Full Screen"),
            ["fullscreen.exit"] = ("離開全螢幕", "Exit Full Screen"),
            ["fullscreen.hint"] = ("全螢幕時會防止螢幕與電腦因閒置而休眠", "Prevents idle sleep while in full screen"),
            ["app.quit"] = ("結束", "Quit"),
            ["playback.nowPlaying"] = ("播放中", "Now Playing"),
            ["artwork.album"] = ("專輯封面", "Album Artwork"),
        };

        private static readonly string[] ZhWeekdays = { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };
        private static readonly string[] EnWeekdays = { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
        private static readonly string[] EnMonths =
        {
            "January", "February", "March", "April", "May", "June",
            "July", "August", "September", "October", "November", "December",
        };

        public static string Text(this AppLanguage language, string key)
        {
            if (!Table.TryGetValue(key, out var entry)) return key;
            return language == AppLanguage.TraditionalChinese ? entry.Zh : entry.En;
        }

        public static string LanguageName(this AppLanguage language) =>
            language == AppLanguage.TraditionalChinese ? "繁體中文" : "English";

        /// <summary>繁中：「12月14日 星期一」；英文：「Monday, December 14」。</summary>
        public static string Date(this AppLanguage language, DateTime date)
        {
            var weekday = (int)date.DayOfWeek;
            return language == AppLanguage.TraditionalChinese
                ? $"{date.Month}月{date.Day}日 {ZhWeekdays[weekday]}"
                : $"{EnWeekdays[weekday]}, {EnMonths[date.Month - 1]} {date.Day}";
        }

        /// <summary>依系統語言決定預設值：中文環境用繁中，其餘用英文。</summary>
        public static AppLanguage SystemDefault()
        {
            var candidates = new[]
            {
                System.Globalization.CultureInfo.CurrentUICulture.Name,
                Environment.GetEnvironmentVariable("LC_ALL"),
                Environment.GetEnvironmentVariable("LC_MESSAGES"),
                Environment.GetEnvironmentVariable("LANG"),
            };
            foreach (var name in candidates)
            {
                if (string.IsNullOrEmpty(name)) continue;
                return name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
                    ? AppLanguage.TraditionalChinese
                    : AppLanguage.English;
            }
            return AppLanguage.English;
        }
    }
}
