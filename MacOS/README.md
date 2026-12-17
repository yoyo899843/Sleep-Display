# Cool Sleep

Cool Sleep 是 macOS 的全螢幕播放資訊與時鐘 App。開啟 `Cool Sleep.app` 後，播放音樂即可看到專輯封面、歌名、藝人、專輯與歌曲進度。暫停或沒有播放時，視窗中央會單獨顯示時鐘。時鐘使用 Mac 的系統時區，點擊左上角的綠色按鈕即可進入全螢幕。

全螢幕時，Cool Sleep 會防止螢幕與 Mac 因閒置而休眠，退出全螢幕後會恢復原本的休眠設定。右上角的三條線選單可分別設定「時鐘字體」和「文字字體」。時鐘字體套用到大字時間，文字字體套用到日期、歌名、藝人、專輯及播放時間。選單也能切換深淺色外觀、選擇配色主題和編輯自訂主色。設定會自動儲存。

點擊右上角的三條線會開啟自訂設定面板。「顯示比例」滑桿會即時調整待機和播放畫面的字級與版面尺寸，範圍為原始大小的 40% 到 180%。視窗空間不足時，內容會自動縮小到適合的尺寸。點選「恢復原始大小」可回到 100%。

「時鐘字體」裡的「時鐘大小」滑桿可獨立調整待機與播放畫面的時間數字，也能單獨恢復到 100%。

「語言」可在繁體中文和 English 之間切換。App 介面和日期會立即更新，選擇會自動儲存。

從「畫面模式」選擇「音樂播放」或「照片待機」。可一次選擇多張照片，照片待機會依序循環播放。可在「換圖間隔」設定每張照片的停留秒數，範圍為 1 到 120 秒，預設 10 秒。照片和時鐘會在播放、暫停和換歌時持續顯示。App 會儲存照片的本機副本，可在同一選單更換整組照片。

Digital-7 使用 Style-7（Sizenko Alexander）的等寬版本，授權說明隨 App 附上。Retro Clock 的個人版可透過「字體簿」安裝，或放在 `~/Library/Application Support/local.coolsleep.app/Fonts/Retro Clock.ttf`。重新開啟 Cool Sleep 後，可在「文字字體」選擇 Retro Clock 顯示英文字母。個人版缺少數字和冒號，時鐘選單提供「復古圓體」作為搭配。[Digital-7](https://www.dafont.com/digital-7.font) · [Retro Clock](https://www.dafont.com/retro-clock.font)

「文字字體」也支援 Cheri、College Block 和 Simply Olive。這三款套用到歌名、藝人、專輯和其他顯示文字中的拉丁字母。個人版字型可透過「字體簿」安裝，或分別將 `Cheri.ttf`、`College Block.otf` 和 `Simply Olive DEMO.ttf` 放在 `~/Library/Application Support/local.coolsleep.app/Fonts/`，再重新開啟 App。

播放資訊在本機取自 Mac 的「播放中」。KKBOX 回傳縮圖時，App 會比對 KKBOX Mac 版的本機封面快取，再從 KKBOX 的圖片伺服器取得同一張封面的 1000 × 1000 版本。如果找不到或離線，App 會顯示現有的封面。其他播放器可用專輯名和藝人查詢 Cover Art Archive。可在設定面板的「畫面模式」關閉「線上高畫質封面」。[Cover Art Archive](https://musicbrainz.org/doc/Cover_Art_Archive/API)

## 從原始碼建置

需要 macOS 14 或更新版本、Swift 6（Xcode 或 Command Line Tools）和 CMake。

```sh
./Scripts/build-app.sh
open "dist/Cool Sleep.app"
```

建置腳本會取得固定版本的 adapter，把 framework 和 Perl 腳本一併打包到 App。App 透過 `/usr/bin/perl` 讀取 adapter 的 JSON 更新。MediaRemote 是 macOS 的私有框架，相容性會隨系統更新而變動。[mediaremote-adapter v0.9.1](https://github.com/ungive/mediaremote-adapter/tree/v0.9.1)

在 Xcode 工具鏈下使用 `swift test` 可驗證播放資訊更新、暫停、跳轉及換歌等情境。
