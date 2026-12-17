namespace CoolSleep.Core
{
    public enum Appearance
    {
        Dark,
        Light,
    }

    public enum ColorTheme
    {
        Mint,
        Ocean,
        Lavender,
        Amber,
        Graphite,
    }

    /// <summary>sRGB 顏色，各元件 0–255。</summary>
    public readonly record struct Rgb(byte R, byte G, byte B)
    {
        public static Rgb FromHex(int rgb) => new((byte)(rgb >> 16 & 0xFF), (byte)(rgb >> 8 & 0xFF), (byte)(rgb & 0xFF));

        public double Rd => R / 255.0;
        public double Gd => G / 255.0;
        public double Bd => B / 255.0;
    }

    /// <summary>與 macOS 版相同的配色。</summary>
    public static class Palette
    {
        public static Rgb Accent(ColorTheme theme, Appearance appearance)
        {
            var dark = appearance == Appearance.Dark;
            return Rgb.FromHex(theme switch
            {
                ColorTheme.Mint => dark ? 0xA6E8CC : 0x196454,
                ColorTheme.Ocean => dark ? 0xA4CBFF : 0x234D90,
                ColorTheme.Lavender => dark ? 0xD8BCFF : 0x613991,
                ColorTheme.Amber => dark ? 0xF4C37C : 0x75430B,
                _ => dark ? 0xCED3DA : 0x414B5B,
            });
        }

        public static Rgb Background(Appearance appearance) =>
            appearance == Appearance.Dark ? Rgb.FromHex(0x0B0F11) : Rgb.FromHex(0xF5FAF7);

        /// <summary>主要文字色；次要文字、分隔線等用它加上透明度。</summary>
        public static Rgb Foreground(Appearance appearance) =>
            appearance == Appearance.Dark ? Rgb.FromHex(0xF2F4F5) : Rgb.FromHex(0x111416);

        public const double SecondaryOpacity = 0.62;
        public const double HairlineOpacity = 0.13;

        public static double GlowOpacity(Appearance appearance) => appearance == Appearance.Dark ? 0.15 : 0.17;
        public static double BackdropOpacity(Appearance appearance) => appearance == Appearance.Dark ? 0.16 : 0.12;
        public static double ShadowOpacity(Appearance appearance) => appearance == Appearance.Dark ? 0.30 : 0.16;

        public static string Key(this ColorTheme theme) => "theme." + theme.ToString().ToLowerInvariant();
    }
}
