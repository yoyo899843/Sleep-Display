using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using CoolSleep.Linux.DBus;
using Tmds.DBus;

namespace CoolSleep.Linux
{
    /// <summary>
    /// 全螢幕時防止螢幕關閉與系統閒置休眠。桌面環境各有不同做法，依序嘗試：
    /// 1. GTK 的 Application.Inhibit：GNOME（gnome-session）與 Flatpak portal。
    /// 2. org.freedesktop.ScreenSaver.Inhibit：KDE Plasma、XFCE、Cinnamon、MATE 等。
    /// 3. systemd-inhibit：至少擋住系統閒置休眠。
    /// </summary>
    internal sealed class SleepInhibitor : IDisposable
    {
        private const string Reason = "Cool Sleep is in full screen";

        private readonly Gtk.Application app;
        private readonly Gtk.Window window;
        private readonly object gate = new();
        private uint gtkCookie;
        private uint? screenSaverCookie;
        private Process? systemdInhibit;
        private int generation;

        public bool IsActive { get; private set; }

        public SleepInhibitor(Gtk.Application app, Gtk.Window window)
        {
            this.app = app;
            this.window = window;
        }

        public void SetActive(bool active)
        {
            if (active == IsActive) return;
            IsActive = active;
            if (active) Acquire();
            else Release();
        }

        private void Acquire()
        {
            try
            {
                gtkCookie = app.Inhibit(window, Gtk.ApplicationInhibitFlags.Idle | Gtk.ApplicationInhibitFlags.Suspend, Reason);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Cool Sleep: GTK inhibit failed: {ex.Message}");
                gtkCookie = 0;
            }
            if (gtkCookie != 0) return;

            int current;
            lock (gate) current = ++generation;
            _ = Task.Run(() => AcquireScreenSaverAsync(current));
            StartSystemdInhibit();
        }

        private async Task AcquireScreenSaverAsync(int requestGeneration)
        {
            try
            {
                var proxy = Connection.Session.CreateProxy<IScreenSaver>("org.freedesktop.ScreenSaver", "/org/freedesktop/ScreenSaver");
                var cookie = await proxy.InhibitAsync("Cool Sleep", Reason);
                bool keep;
                lock (gate)
                {
                    keep = requestGeneration == generation && IsActive;
                    if (keep) screenSaverCookie = cookie;
                }
                // 取得前已經離開全螢幕：馬上還回去。
                if (!keep) await proxy.UnInhibitAsync(cookie);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Cool Sleep: org.freedesktop.ScreenSaver unavailable: {ex.Message}");
            }
        }

        private void StartSystemdInhibit()
        {
            try
            {
                // tail --pid 會在 Cool Sleep 結束時一起結束，就算 App 當掉也不會一直擋住休眠。
                var info = new ProcessStartInfo("systemd-inhibit")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                foreach (var argument in new[]
                {
                    "--what=idle:sleep", "--who=Cool Sleep", "--why=" + Reason, "--mode=block",
                    "tail", "--pid=" + Environment.ProcessId, "-f", "/dev/null",
                })
                {
                    info.ArgumentList.Add(argument);
                }
                systemdInhibit = Process.Start(info);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                systemdInhibit = null;
            }
        }

        private void Release()
        {
            if (gtkCookie != 0)
            {
                app.Uninhibit(gtkCookie);
                gtkCookie = 0;
            }

            uint? cookie;
            lock (gate)
            {
                generation++;
                cookie = screenSaverCookie;
                screenSaverCookie = null;
            }
            if (cookie is { } value)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var proxy = Connection.Session.CreateProxy<IScreenSaver>("org.freedesktop.ScreenSaver", "/org/freedesktop/ScreenSaver");
                        await proxy.UnInhibitAsync(value);
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"Cool Sleep: UnInhibit failed: {ex.Message}");
                    }
                });
            }

            if (systemdInhibit is { } process)
            {
                try
                {
                    if (!process.HasExited) process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                }
                process.Dispose();
                systemdInhibit = null;
            }
        }

        public void Dispose() => SetActive(false);
    }
}
