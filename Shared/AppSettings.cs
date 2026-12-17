using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CoolSleep.Core
{
    /// <summary>
    /// 使用者設定，存成 JSON：
    /// Windows 在 %APPDATA%\CoolSleep\settings.json，
    /// Linux 在 $XDG_CONFIG_HOME/coolsleep/settings.json（預設 ~/.config）。
    /// </summary>
    public sealed class AppSettings
    {
        public AppLanguage Language { get; set; } = Strings.SystemDefault();
        public Appearance Appearance { get; set; } = Appearance.Dark;
        public ColorTheme Theme { get; set; } = ColorTheme.Mint;

        [JsonIgnore]
        public string? FilePath { get; private set; }

        public static string DefaultPath()
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(root))
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            var folder = OperatingSystem.IsWindows() ? "CoolSleep" : "coolsleep";
            return Path.Combine(root, folder, "settings.json");
        }

        public static AppSettings Load(string? path = null)
        {
            path ??= DefaultPath();
            AppSettings settings;
            try
            {
                settings = File.Exists(path)
                    ? JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJsonContext.Default.AppSettings) ?? new AppSettings()
                    : new AppSettings();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // 檔案毀損或無法讀取時用預設值，不讓 App 開不起來。
                settings = new AppSettings();
            }

            if (!Enum.IsDefined(settings.Language)) settings.Language = Strings.SystemDefault();
            if (!Enum.IsDefined(settings.Appearance)) settings.Appearance = Appearance.Dark;
            if (!Enum.IsDefined(settings.Theme)) settings.Theme = ColorTheme.Mint;
            settings.FilePath = path;
            return settings;
        }

        /// <summary>儲存設定；失敗時回傳 false，不丟例外。</summary>
        public bool Save()
        {
            var path = FilePath ?? DefaultPath();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var temp = path + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(this, SettingsJsonContext.Default.AppSettings));
                File.Move(temp, path, overwrite: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    [JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
    [JsonSerializable(typeof(AppSettings))]
    internal partial class SettingsJsonContext : JsonSerializerContext
    {
    }
}
