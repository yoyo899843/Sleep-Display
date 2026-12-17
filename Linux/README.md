# Cool Sleep for Linux

Cool Sleep 是全螢幕播放資訊與時鐘 App。播放音樂時會顯示專輯封面、歌名、藝人、專輯與歌曲進度；暫停或沒有播放時，畫面中央只顯示時鐘。

- 播放資訊透過 D-Bus 的 MPRIS 介面取得。Spotify、Firefox、Chrome、VLC、Rhythmbox、Elisa，以及裝了 mpv-mpris 的 mpv 等播放器都支援。
- 按 F11、雙擊畫面，或從右上角選單進入全螢幕。按 Esc 離開。
- 全螢幕時會防止螢幕與電腦因閒置而休眠，離開全螢幕後恢復。依桌面環境依序嘗試 GNOME session manager／Flatpak portal、`org.freedesktop.ScreenSaver`（KDE Plasma、XFCE、Cinnamon、MATE 等），最後是 `systemd-inhibit`。全螢幕下滑鼠靜止 3 秒，游標和設定按鈕會自動隱藏。
- 右上角選單可切換語言（繁體中文／English）、外觀（深色／淺色）和配色主題。設定存在 `~/.config/coolsleep/settings.json`。

## 執行

需要 x64 Linux 與 GTK 3。一般桌面發行版都已內建 GTK 3，如果沒有：

```sh
sudo apt install libgtk-3-0      # Debian／Ubuntu
sudo dnf install gtk3            # Fedora
sudo pacman -S gtk3              # Arch
```

執行檔已內含 .NET runtime，不需另外安裝：

```sh
chmod +x CoolSleep
./CoolSleep
```

## 從原始碼建置

需要 .NET 10 SDK。在 repo 根目錄執行：

```sh
./build.sh linux
```

產出檔案在 `dist/linux-x64/CoolSleep`。
