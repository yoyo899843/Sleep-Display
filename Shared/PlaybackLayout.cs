using System;

namespace CoolSleep.Core
{
    /// <summary>
    /// 版面尺寸，數值與 macOS 版一致。各平台用這些基準尺寸排版，
    /// 再依視窗大小整體縮小。
    /// </summary>
    public readonly record struct PlaybackLayout(double Cover, double Spacing, double DetailsWidth, double ClockSize)
    {
        public const double HorizontalInset = 40;
        public const double VerticalInset = 104;

        public double Width => Cover + Spacing + DetailsWidth;

        public static PlaybackLayout For(double viewportWidth, double viewportHeight)
        {
            var availableHeight = Math.Max(1, viewportHeight - VerticalInset);
            var cover = Math.Max(1, Math.Min(Math.Min(470, viewportWidth * 0.41), availableHeight));
            var spacing = Math.Max(32, cover * 0.15);
            var details = Math.Max(1, Math.Min(460, viewportWidth - 76 - cover - spacing));
            return new PlaybackLayout(cover, spacing, details, Math.Min(108, cover * 0.27));
        }

        /// <summary>待機時鐘的字級。</summary>
        public static double IdleClockSize(double viewportWidth, double viewportHeight) =>
            Math.Max(1, Math.Min(260, Math.Min(viewportWidth * 0.23, viewportHeight * 0.48)));

        /// <summary>內容放進可用空間所需的縮放比例，最大 1。</summary>
        public static double FitScale(double contentWidth, double contentHeight, double viewportWidth, double viewportHeight)
        {
            var availableWidth = Math.Max(1, viewportWidth - HorizontalInset);
            var availableHeight = Math.Max(1, viewportHeight - VerticalInset);
            return Math.Max(0.05, Math.Min(1, Math.Min(availableWidth / Math.Max(1, contentWidth), availableHeight / Math.Max(1, contentHeight))));
        }
    }
}
