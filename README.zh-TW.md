# NovaHub

**在 Windows 一次看完 LINE、Instagram、Messenger 和 Threads 的來訊。** 免費、開源，收到的訊息存在你自己的電腦。

**[直接在瀏覽器試用](https://ryan529616.github.io/NovaHub/)** · [下載 Windows 版](https://github.com/Ryan529616/NovaHub/releases/latest) · [36 秒影片](https://github.com/Ryan529616/NovaHub/raw/refs/heads/main/docs/novahub-zh-TW.mp4) · [English](README.md)

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/social-inbox-zh-TW.png">
  <img src="docs/inbox-tour-zh-TW.gif" alt="打開 Instagram 咖啡邀約，加入週六單車行並標為等我回覆">
</picture>

*示範模式，訊息都是虛構的。*

## 可以做什麼

- **四個平台，一份清單。** 新訊息會顯示平台、傳送者、頭貼和內容。在原本的 App 讀過，這裡也會跟著標為已讀。
- **忘了在哪個 App 也找得到。** 搜尋一次就找遍四個平台，點結果會回到它在對話裡的位置。
- **現在沒空，晚點再回。** 任何對話都可以釘選、靜音或設提醒。
- **自己挑訊息問 AI。** 勾選幾則，看過完整的提問內容，再送給 Claude Code 或 Codex。你沒按送出，就不會分享任何東西。
- **AI 聊天室放在旁邊。** Claude Code 和 Codex 有自己的清單，不會和朋友的訊息混在一起。
- **還能再加。** Discord、Telegram 和[自己寫的擴充](extensions/README.md)都能放進同一個視窗。

## 連接帳號之前

**這些都不是官方提供的連接方式，平台可能限制你的帳號。** LINE 的條款禁止用程式操作。四個來源預設都關閉，由你逐一開啟。重要的帳號建議不要連接。

| 來源 | 怎麼讀取 | 看得到什麼 |
| --- | --- | --- |
| LINE | Windows 通知和 LINE 桌面版，不用登入 | 預覽。另外配對可以逐則同步，但會占用一台裝置，也可能讓其他裝置登出。 |
| Instagram | 你登入後的官方網頁 | 近期對話的逐則訊息 |
| Messenger、Threads | 你登入後的官方網頁 | 預覽，有時會被截短 |

在 NovaHub 裡看訊息不會送出已讀，打開原本的 App 則可能會。大部分回覆仍要在原本的 App 送出。

**資料都在你的電腦。** 社群訊息用 Windows 帳號加密。AI 聊天室的對話存在 SQLite 檔，**沒有加密**。[資料放在哪裡](docs/guide.zh-TW.md#資料放在哪裡)

## 安裝

需要 64 位元的 Windows 10 1809 以上，目前在 Windows 11 測試過。

1. 從[最新版本](https://github.com/Ryan529616/NovaHub/releases/latest)下載安裝檔。它**還沒有程式碼簽章**，Windows 會跳出警告。請和同一頁的 `SHA256SUMS.txt` 比對，或[驗證建置來源](docs/guide.zh-TW.md#驗證-windows-建置來源)。
2. 打開 NovaHub，選「先用範例試試」隨便逛，或直接打開社群收件匣。
3. 在「社群收件匣 → 來源狀態」開啟一個平台。第一次建議從 LINE 開始，最簡單。

還在用 v0.7.0 或更早版本？請[手動升級一次](docs/guide.zh-TW.md#windows-自動更新)，之後就能自動更新。

## 更多說明

- [使用說明](docs/guide.zh-TW.md)：所有功能、同步狀態、限制、手機連線和更新
- [寫擴充](extensions/README.md)（英文）
- [從原始碼建置](docs/guide.zh-TW.md#從原始碼建置)
- [回報安全問題](SECURITY.md)

你最常在哪兩個 App 之間切換？[開個 issue 告訴我](https://github.com/Ryan529616/NovaHub/issues/new/choose)。請用虛構的訊息，不要貼真實對話。

[MIT](LICENSE) · [第三方授權](THIRD_PARTY_NOTICES.md)。NovaHub 和 LINE、Meta、Anthropic、OpenAI、Google 都沒有關係。
