# Cool Sleep for Windows

Cool Sleep 是全螢幕播放資訊與時鐘 App。播放音樂時會顯示專輯封面、歌名、藝人、專輯與歌曲進度；暫停或沒有播放時，畫面中央只顯示時鐘。

- 播放資訊取自 Windows 的系統媒體控制，也就是調整音量時跳出的媒體浮動視窗。Spotify、Edge、Chrome、Firefox、媒體播放器、KKBOX 等會出現在那裡的 App 都支援。
- 按 F11、雙擊畫面，或從右上角選單進入全螢幕。按 Esc 離開。
- 全螢幕時會防止螢幕與電腦因閒置而休眠，離開全螢幕後恢復。全螢幕下滑鼠靜止 3 秒，游標和設定按鈕會自動隱藏。
- 右上角選單可切換語言（繁體中文／English）、外觀（深色／淺色）和配色主題。設定存在 `%APPDATA%\CoolSleep\settings.json`。

## 執行

需要 Windows 10 1809 以上的 x64 電腦。執行 `CoolSleep.exe` 即可，已內含 .NET runtime，不需另外安裝。

這個執行檔沒有數位簽章，第一次開啟時 SmartScreen 可能會警告。請點「其他資訊」→「仍要執行」。

發生未預期的錯誤時，詳細內容會寫在 `%LOCALAPPDATA%\CoolSleep\error.log`。

## 從原始碼建置

需要 .NET 10 SDK。在 repo 根目錄執行：

```powershell
.\build.ps1 -Target windows      # Windows
./build.sh windows               # macOS／Linux 也能交叉編譯
```

產出檔案在 `dist/windows-x64/CoolSleep.exe`。
