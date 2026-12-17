using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace CoolSleepApp
{
    // 啟動視窗由 App.xaml 的 StartupUri 建立；這裡不要再 new 一個 MainWindow，否則會出現兩個視窗。
    public partial class App : Application
    {
        public static string LogPath { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CoolSleep", "error.log");

        protected override void OnStartup(StartupEventArgs e)
        {
            DispatcherUnhandledException += OnUnhandledException;
            base.OnStartup(e);
        }

        /// <summary>未預期的錯誤寫進 %LOCALAPPDATA%\CoolSleep\error.log，並提示使用者，不直接閃退。</summary>
        private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                File.AppendAllText(LogPath, $"[{DateTime.Now:O}] {e.Exception}{Environment.NewLine}");
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            MessageBox.Show($"{e.Exception.Message}\n\n{LogPath}", "Cool Sleep", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;
        }
    }
}
