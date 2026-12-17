using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CoolSleep.Core;
using CoolSleep.Linux.DBus;
using Tmds.DBus;

namespace CoolSleep.Linux
{
    /// <summary>
    /// 透過 D-Bus 的 MPRIS 介面讀取播放資訊。Spotify、Firefox、Chrome、VLC、Rhythmbox、
    /// mpv（mpv-mpris）等播放器都支援。MPRIS 不會主動通知播放進度，所以每秒查詢一次。
    /// 查詢在背景執行，結果轉回 GTK 主執行緒。
    /// </summary>
    internal sealed class MediaMonitor : IDisposable
    {
        private const long MaxArtworkBytes = 20 * 1024 * 1024;

        private readonly CancellationTokenSource stop = new();
        private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(10) };
        private readonly Dictionary<string, IMprisPlayer> proxies = new();
        private string? currentBusName;
        private string? artworkUrl;
        private byte[]? artwork;

        /// <summary>播放狀態更新（在 GTK 主執行緒觸發）。</summary>
        public event Action<NowPlaying?, byte[]?>? Changed;

        public MediaMonitor()
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd("CoolSleep/1.0");
        }

        public void Start() => Task.Run(() => RunAsync(stop.Token));

        private async Task RunAsync(CancellationToken token)
        {
            var reportedError = false;
            while (!token.IsCancellationRequested)
            {
                NowPlaying? track = null;
                byte[]? art = null;
                try
                {
                    (track, art) = await QueryAsync(token);
                    reportedError = false;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (!reportedError) Console.Error.WriteLine($"Cool Sleep: cannot read media players: {ex.Message}");
                    reportedError = true;
                    proxies.Clear();
                }

                Post(track, art);
                try
                {
                    await Task.Delay(reportedError ? 5000 : 1000, token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private async Task<(NowPlaying?, byte[]?)> QueryAsync(CancellationToken token)
        {
            var bus = Connection.Session;
            var names = (await bus.ListServicesAsync()).Where(Mpris.IsPlayerBusName).ToList();
            foreach (var gone in proxies.Keys.Except(names).ToList()) proxies.Remove(gone);

            var players = new List<Mpris.PlayerState>();
            foreach (var name in names)
            {
                if (!proxies.TryGetValue(name, out var proxy))
                    proxies[name] = proxy = bus.CreateProxy<IMprisPlayer>(name, Mpris.ObjectPath);
                try
                {
                    var properties = await proxy.GetAllAsync().WaitAsync(TimeSpan.FromSeconds(2), token);
                    players.Add(Mpris.Parse(name, properties, DateTimeOffset.Now));
                }
                catch (Exception ex) when (ex is DBusException or TimeoutException)
                {
                    // 單一播放器沒有回應時略過它，不影響其他播放器。
                }
            }

            var chosen = Mpris.Choose(players, currentBusName);
            currentBusName = chosen?.BusName;
            var art = chosen?.Track is null ? null : await ArtworkAsync(chosen.ArtUrl, token);
            return (chosen?.Track, art);
        }

        private async Task<byte[]?> ArtworkAsync(string? url, CancellationToken token)
        {
            if (url == artworkUrl) return artwork;
            artworkUrl = url;
            artwork = null;
            if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;

            try
            {
                if (uri.IsFile)
                {
                    var file = new FileInfo(uri.LocalPath);
                    if (file.Exists && file.Length <= MaxArtworkBytes)
                        artwork = await File.ReadAllBytesAsync(file.FullName, token);
                }
                else if (uri.Scheme is "http" or "https")
                {
                    using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);
                    if (response.IsSuccessStatusCode && (response.Content.Headers.ContentLength ?? 0) <= MaxArtworkBytes)
                        artwork = await response.Content.ReadAsByteArrayAsync(token);
                }
                else if (uri.Scheme == "data")
                {
                    var comma = url.IndexOf(',');
                    if (comma > 0 && url[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
                        artwork = Convert.FromBase64String(url[(comma + 1)..]);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
            {
                Console.Error.WriteLine($"Cool Sleep: cannot load artwork: {ex.Message}");
                artwork = null;
            }
            return artwork;
        }

        private void Post(NowPlaying? track, byte[]? art)
        {
            GLib.Idle.Add(() =>
            {
                if (!stop.IsCancellationRequested) Changed?.Invoke(track, art);
                return false;
            });
        }

        public void Dispose()
        {
            stop.Cancel();
            http.Dispose();
        }
    }
}
