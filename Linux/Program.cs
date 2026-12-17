using System;
using CoolSleep.Core;

namespace CoolSleep.Linux
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // 單一事件處理錯誤只寫進 log，不讓整個 App 結束。
            GLib.ExceptionManager.UnhandledException += e =>
            {
                Console.Error.WriteLine($"Cool Sleep: {e.ExceptionObject}");
                e.ExitApplication = false;
            };

            Gtk.Application.Init();

            // 需要 Gtk.Application 實例才能向桌面環境要求「不要閒置休眠」。
            var app = new Gtk.Application("local.coolsleep.linux", GLib.ApplicationFlags.NonUnique);
            app.Register(GLib.Cancellable.Current);

            var window = new MainWindow(app, AppSettings.Load());
            app.AddWindow(window);
            window.ShowAll();

            // 先進入主迴圈，播放資訊在背景更新；不要在這之前 await。
            Gtk.Application.Run();
            return 0;
        }
    }
}
