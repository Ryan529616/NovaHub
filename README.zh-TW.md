# Agent Hub

**在 Windows 一次看完 LINE、Instagram、Messenger 和 Threads 的來訊。**

朋友在 LINE 改了集合地點，另一個人在 IG 約咖啡。兩則來訊放在同一份清單，晚點再回的先設提醒，需要整理時才挑給 AI。**回覆時再開原平台。**

**不必登入就能試。** 第一次開啟選「先用範例試試」。已經用過 Agent Hub 的人，到「設定 → 聊天與社群 → 示範模式」。先找出咖啡邀約，設個提醒，再挑兩則訊息試著整理行程。

**[下載 Windows x64 版 · v0.6.0](https://github.com/Ryan529616/agent-hub/releases/download/v0.6.0/Agent-Hub-0.6.0-setup.exe)** · [版本說明與 SHA-256](https://github.com/Ryan529616/agent-hub/releases/tag/v0.6.0) · [35 秒繁中示範影片（MP4）](https://github.com/Ryan529616/agent-hub/raw/refs/heads/main/docs/agent-hub-zh-TW.mp4) · [English](README.md)

安裝檔尚未簽章。社群連線預設關閉，採非官方方式連接，可能影響帳號使用。登入前請先看[連線風險](#兩個預設關閉的功能)與[資料保存方式](#資料放在哪裡)。

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/social-inbox-zh-TW.png">
  <img src="docs/inbox-tour-zh-TW.gif" alt="從 LINE 的集合通知切到 Instagram 的咖啡邀約，設好一小時後提醒，再到稍後清單查看">
</picture>

*使用 v0.4.0 介面、虛構對話與模擬連線。* [看完整靜態畫面](docs/social-inbox-zh-TW.png)

<details>
<summary>查看初次設定和示範模式的操作範圍</summary>

![初次使用可選社群收件匣、範例體驗或 AI 聊天室](docs/start-zh-TW.png)

示範模式使用虛構訊息。可以試搜尋、置頂、靜音、稍後提醒、提問草稿、示範聊天室和深淺色外觀。示範操作不會連接帳號、呼叫 AI、傳訊息或修改正式設定。重設或離開就會清空。如果原工作區已連線，原有的背景同步仍會照常執行。

</details>

## 週六約騎，四個人用四種 App

出發前，除了集合地點和咖啡邀約，小君在 Messenger 說可以多帶一頂安全帽，小任也在 Threads 推薦了回程路線。

1. **先看哪裡有變動。** 用姓名、訊息片段或平台篩選。點對話可以看 Hub 已收到的內容。在 Hub 標為已讀只會改本機的未讀數，開啟原平台則可能送出已讀。
2. **現在沒空回，就先設提醒。** 在 IG 邀約按「提醒 → 1 小時後」，之後到「稍後」找回來。提醒會在 Hub 執行時出現，逾時仍會保留到你按「完成」或清除紀錄。也可以釘選、靜音，靜音後仍會保留未讀數。
3. **需要整理行程時，自己挑內容。** 在收件匣按星光圖示，勾選集合地點和咖啡邀約，先檢查提問草稿，再決定是否交給 AI。

<details>
<summary>看看如何只用兩則訊息整理行程</summary>

![只勾選 LINE 與 Instagram 各一則來訊，顯示名稱維持關閉](docs/review-zh-TW.png)

「整理重點」、「擬回覆」和「找約定」都會先產生可編輯的提問。預設不勾選任何來訊，每次最多 10 則。只有數量的通知無法選取。顯示名稱可以省略，內文本身仍可能包含個資。

在正式收件匣，你可以複製草稿，或把它帶到已連接的私人 AI、沒有訪客與邀請且未授權工具的單一 AI 聊天室。確認後只填入空白輸入框，草稿僅留在記憶體。按下送出後，AI 服務才會收到內容，Hub 也會留下對話紀錄。

「建立行程」可依本機時區手動填寫資料，下載 `.ics` 檔後自行匯入，不會寄出邀請。

</details>

## 安裝與第一次使用

支援 64 位元 Windows 10 1809 以上與 Windows 11，目前已在 Windows 11 測試。網頁連線需要 Microsoft Edge WebView2。

1. 下載[安裝檔](https://github.com/Ryan529616/agent-hub/releases/download/v0.6.0/Agent-Hub-0.6.0-setup.exe)與 [SHA256SUMS.txt](https://github.com/Ryan529616/agent-hub/releases/download/v0.6.0/SHA256SUMS.txt)。安裝檔尚未簽章，請先在 PowerShell 比對雜湊，無法確認來源時請勿執行。

   ```powershell
   Get-FileHash .\Agent-Hub-0.6.0-setup.exe -Algorithm SHA256
   ```

2. 首次啟動可以打開社群收件匣、試用範例，或設定 AI 聊天室。選社群後，下次會優先開啟收件匣。是否允許讀取通知會另外詢問。升級使用者保留原本的啟動方式。
3. 在「社群收件匣 → 來源狀態」開啟想試的平台。啟動 LINE 桌面程式並允許通知即可先看預覽，不必另外配對。其他三個平台請在官方視窗登入。中斷時可選「繼續登入」。
4. 點「來源狀態」查看上次成功讀取列表的時間與最近收件。列表正常但沒有新來訊時可以繼續等。離線或列表過期時，看到的可能是先前的預覽。可依狀態按「重試」。**關閉來源會清除該平台在 Hub 的紀錄、提醒和頭像快取。**

<details>
<summary>如何判讀同步狀態、變更啟動畫面</summary>

![各來源的列表檢查與最近收件時間，包含一個模擬連線失敗的來源](docs/sources-zh-TW.png)

成功檢查只代表 Hub 讀到了這台電腦上已載入的收件列表，不保證訊息完整。先前正常的列表超過 45 秒未再確認，會標示可能過期。成功檢查時間從本次啟動起計算。要變更啟動畫面，可在這裡切換「啟動時先打開社群收件匣」。

到「設定 → 一般」切換語言、外觀和提示音。部分進階選項仍使用繁體中文。

</details>

從原版 0.2.0 升級，需要先儲存工作、從系統匣退出，再安裝到原本的位置。0.3.0 起可以選擇開啟[閒置時自動更新](#windows-自動更新)。

<details>
<summary>查看新版設定畫面</summary>

![設定的一般分頁可直接調整語言、外觀與訊息提示音](docs/settings-zh-TW.png)

</details>

## 從四個收件匣找回一則訊息

在「社群收件匣」搜尋姓名、訊息或多個關鍵字。例如在示範模式搜尋「車」，選中 Instagram 的停車資訊，再用上下箭頭跳到 Threads 的路線建議。每筆結果都能回到它在對話中的位置。可限縮到單一平台、單一對話、未讀或特定期間。已忽略的通知只在「已忽略」中出現。

![v0.6.0 繁中示範模式，跨平台搜尋後定位到 IG 的停車資訊](docs/search-zh-TW.png)

訊息由舊到新排列。開啟對話會定位第一則未讀，往上翻閱時收到新訊息，可按「回到最新」。瀏覽本機紀錄不會打開原平台或送出已讀。

**可搜尋的範圍**是這台電腦保留的社群來訊。每個平台最多 512 筆，包含已讀預覽。超額時優先移除較舊的已讀列表預覽。未讀、釘選和提醒也受容量上限約束。已移除的舊資料不會因升級自動復原。LINE 未確認發話者的列表文字會另行標示，不會當作收到的訊息交給 AI。

在「通知來源與同步狀態 → 同步診斷」查看最近嘗試、上次成功、中斷與恢復、保存量及僅有數量的通知。診斷摘要可以先預覽再複製，含來源、時間和統計，不含姓名、訊息或帳號識別碼。

## 管理這台電腦上的資料

在桌面版開啟「設定 → 檔案與儲存 → 資料管理」，查看聊天資料庫、附件和四個社群來源的用量。選一個來源再決定要做什麼。

- **選取來訊匯出**每次最多 50 筆。下載前先核對原文和時間，顯示名稱預設關閉。JSON 沒有加密，文字本身仍可能包含個人資訊。這些是預覽，時間可能是估計值。
- **清理已讀預覽**保留未讀、釘選、靜音、有提醒、已忽略和手動保留的項目。確認前先看筆數，清理後無法復原。
- **清理頭像快取**保留文字和登入。原平台仍提供的預覽或頭像可能在同步時重新出現。用量不包含登入環境和瀏覽器快取。

單一來源暫時離線、讀取失敗或找不到列表時，Hub 會自動重試，間隔從約 3 秒逐步延長到 1 分鐘。登入提示、帳號不符或離開收件匣時，請到「通知來源與同步狀態」確認。重新連線不保證補齊所有漏訊。

## AI 聊天室有自己的清單

看完社群來訊後，原來的草稿和閱讀位置都還在。聊天室右上角可以搜尋這段對話。訊息支援右鍵選單和觸控滑動回覆，往上翻之後也能一鍵回到最新訊息。附件、工具和回答方式都在輸入框的「＋」。

![獨立的 AI 聊天室與尚未送出的單車行程草稿](docs/room-zh-TW.png)

- 開一個房間，用 @ 決定問 Claude Code、Codex 還是 Neon。選「獨立回答」會分開問，等你按下才一起揭曉。
- 直接和 Dot、Duet、Muse 對話，也可以開共享頻道，讓他們看過彼此的回答再討論一輪（要自己開啟，見下方）。
- 附圖片、PDF 和文字檔，每個房間可以分別決定 AI 能用哪些工具，也能接上自己的 MCP 伺服器（見下方）。
- 在左側加上自己的頁面（見下方）。
- 把常用的 AI、工具和回答方式存成範本，開新房間時直接套用。
- 用手機打開同一個 Agent Hub，或邀請朋友進某一個房間（要自己開啟，見下方）。
- 版面可以拉寬、收合、換位置，有亮色和暗色。每個 AI 的頭像都能換成自己的圖片。

要在聊天室請以下 AI 回答，請先安裝並登入對應的官方程式。

| 名稱 | 需要 | 用量算在 |
| --- | --- | --- |
| Claude Code | [安裝 Claude Code](https://code.claude.com/docs/en/setup) | 你的 Claude 訂閱 |
| Codex | [安裝 Codex](https://developers.openai.com/codex/cli) | 你的 ChatGPT 方案 |
| Neon | [安裝 Antigravity CLI](https://antigravity.google/docs/getting-started?tab=cli) | 你的 Google 帳號 |

偵測到用 API key 登入的 Claude Code 或 Codex 時不會送出，避免另外計費。

## 兩個預設關閉的功能

這兩個功能都不是平台官方提供的連接方式，**帳號可能因此被限制或停用**。第一次開啟時會再說明一次，同意後才會運作，隨時可以關掉。請自己決定要不要用，重要的帳號建議不要開。

**直接和 Dot、Duet、Muse 對話**：在背景開啟 ChatGPT、Claude 和 Muse 的官方網頁，用你登入的帳號送出訊息、讀回回答。連接後每五分鐘也會讀取這台電腦上官方 App 裡的同一段對話，把你在那邊聊的補進來。OpenAI 和 Anthropic 的條款都限制用程式操作網頁。

**收 LINE、Instagram、Messenger、Threads 的來訊**：讀取 Windows 通知，並在背景開啟 Instagram、Messenger 和 Threads 的官方網頁查看收件匣。LINE 逐則同步要另外配對，會占用一台裝置。LINE 的條款禁止用程式操作。這部分只收不回，要回覆請到原本的 App。

LINE 桌面列表中已讀的個人對話，經穩定比對後也能更新既有對話的預覽。發話者不明時只作預覽，不會加入收到的訊息紀錄或帶入 AI 草稿。選用逐則配對會占用一台裝置，也可能讓其他裝置登出。

Instagram 的逐則同步只涵蓋已載入且可核對的來訊，最近 24 小時的漏訊只能補回一部分。Messenger 等平台可能只提供截短或彙整的預覽。

登入都在各平台自己的視窗完成，Agent Hub 不會要你把密碼填進自己的頁面。

## 接上自己的工具（MCP）

到「設定 → AI 與工具 → 工具與權限 → 自己接的工具」，貼上 MCP 伺服器的網址、啟動指令，或說明文件裡的 `mcpServers` 設定。

- 按「接上」之前會先列出要執行的指令或要連的網址，以及會交給它哪些金鑰。這時還沒有執行任何東西。
- 以指令啟動的伺服器會用你的 Windows 帳號執行，只接你信任的程式。網址必須是 `https`，本機位址除外。
- 每個房間預設都是「先詢問」，可以改成自動或禁止。沒有標明只讀的工具每次都會問。房間裡的朋友提問時，一定要你同意才會用到你的工具。
- Claude Code、Codex 和 Neon 能用這些工具。Dot、Duet、Muse 不行。
- 目前不支援需要在瀏覽器登入（OAuth）的伺服器。

## 加上自己的頁面

到「設定 → AI 與工具 → 自訂頁面」，貼上擴充資料夾的位置，或 [MCP Apps](https://modelcontextprotocol.io/extensions/apps/overview) 伺服器的網址、啟動指令。加入後會出現在左側，也可以隨時隱藏或移除。

- 按「加入」之前會先列出要執行的指令，以及作者說它會讀取和改動什麼。這時還沒有執行任何東西。Agent Hub 沒辦法檢查作者說的是不是真的，擴充的程式會用你的 Windows 帳號執行，只加你信任的。
- 頁面放在隔離的框架裡，看不到你的對話、設定和其他頁面，只能找自己的程式，以及它事先列出的網站。
- 頁面不能自己開啟連結，要你點了才會開。

自己做一個：

1. 寫一個 MCP 伺服器，讓其中一個不需要參數的工具用 `_meta.ui.resourceUri` 指到 `ui://` 開頭的頁面。頁面的格式和溝通方式照 MCP Apps，要做成單一個 HTML。
2. 在資料夾裡放一份 [MCPB](https://github.com/modelcontextprotocol/mcpb/blob/main/MANIFEST.md) 的 `manifest.json`，啟動指令寫在 `server.mcp_config`，路徑可以用 `${__dirname}`。圖示用 `icon` 指到 SVG 或 PNG。

Agent Hub 另外認得三個寫在 `io.github.ryan529616.agent-hub` 底下的欄位，都可以不寫：

| 位置 | 內容 | 用途 |
|---|---|---|
| `manifest.json` 的 `_meta` | `{"reads": ["…"], "changes": ["…"]}` | 加入前顯示的說明 |
| 工具結果的 `_meta` | `{"unread": 3}` | 左側按鈕上的未讀數。有給過一次之後，Agent Hub 每 30 秒會再呼叫開啟頁面的工具 |
| 頁面收到的 `hostContext` | `{"shown": false}` | 切到別的地方時頁面不會關掉，用這個判斷現在有沒有顯示 |

## 聊天室範本和回答方式

新增或管理聊天室時，可以寫一段「回答方式」，例如「你是英文老師，先指出錯誤，再給改寫」。Claude Code、Codex 和 Neon 會照做，Dot、Duet、Muse 不會。

到「設定 → 聊天與社群 → 聊天室範本」可以新增範本，或把目前的聊天室存成範本。範本會記住 AI、工具權限、模型和回答方式，不含朋友和對話。有範本之後，新增聊天室的最上面就會出現。

## 用手機打開

在「設定 → 裝置與分享 → 手機連線」開啟，預設關閉。連線走 [Tailscale](https://tailscale.com/download) 的私人網路，電腦和手機都要安裝，並登入同一個帳號。

- 只有你在電腦上選的 iPhone、iPad 或 Android 裝置進得來。每個要求都會核對是哪一台裝置、哪一個帳號。
- 登入、換頭像、接工具，以及手機和邀請這兩頁的設定，只能在電腦上改。社群來訊也只在電腦上看得到。
- 電腦要開著，Agent Hub 要在執行。
- 第一次使用時，Tailscale 可能會要你到它的網頁同意開啟 HTTPS。這台電腦在 Tailscale 上的名稱會列入公開的憑證紀錄。

## 邀請朋友

在「設定 → 裝置與分享 → 邀請朋友」開啟，預設關閉。朋友用瀏覽器打開邀請連結就能進到那一個房間，只看得到加入之後的訊息。

- 網址有兩種來源：Tailscale 的 Funnel，朋友不用裝 Tailscale；或是你自己的 `https` 網址，把它轉到 `http://127.0.0.1:8781`，轉送時要保留原本的 `Host`。
- 開啟後，網路上的人都連得到這個網址，沒有邀請連結就進不了房間。
- Funnel 只能用 443、8443、10000 三個連接埠。Agent Hub 會挑沒有人用的，不會改動你原本的 Tailscale 設定。
- 關閉時，朋友會離開，所有邀請連結都作廢。只是關掉 Agent Hub 不會影響邀請，下次打開會繼續。

## 資料放在哪裡

- 預設資料目錄是 `%LOCALAPPDATA%\AgentHub`。若在本機明確選用既有的 Relay 登入環境，兩邊會共用該登入狀態。解除連接時會保留該外部環境。
- 社群來訊、提醒和頭像快取使用 Windows 帳號加密，停用個別來源會清除該來源的 Hub 紀錄。複製的提問和下載的行事曆檔案不受此保護。
- 你送給某個 AI 的內容，會經由該公司的官方程式或網頁送到那家公司。
- LINE 的登入狀態和自己接的工具的金鑰，都用 Windows 帳號加密。聊天室的對話存在一般的 SQLite 檔案，沒有加密。
- 從 Windows 的「已安裝的應用程式」移除時，會問要不要一起刪掉資料，預設是保留。

## Windows 自動更新

原始 v0.2.0 安裝檔尚未包含自動更新。從 v0.3.0 起，可在 Windows 右下角的 Agent Hub 圖示按右鍵，選「軟體更新」。可按「立即檢查更新」，或勾選「閒置時自動更新」。取消勾選即可停用，設定只影響目前的 Windows 使用者。

啟用後，程式在啟動時及執行中每 6 小時查詢一次本專案的 GitHub 正式版。收回系統匣滿兩分鐘後，仍須等背景工作、待確認操作、登入和上傳結束，並確認沒有待送草稿。其他連線或未完成編輯也可能延後更新。安裝後會在背景重開。若安裝失敗，會嘗試回復原程式並暫停該版本。

更新會核對 GitHub 提供的檔案摘要和同次發布的 `SHA256SUMS.txt`，信任來源為本專案 GitHub 發行權限持有人。這些摘要不能獨立證明發行者身分。

## 驗證 Windows 建置來源

v0.6.0 安裝檔尚未經 Windows Authenticode 簽章。GitHub 的[建置流程](.github/workflows/windows.yml)會在 Windows 執行測試、建置並核對安裝檔。推送版本標籤時，獨立工作會建立 GitHub 來源證明。安裝前可用 GitHub CLI 核對工作流程及標籤。

```powershell
gh attestation verify .\Agent-Hub-0.6.0-setup.exe -R Ryan529616/agent-hub --signer-workflow Ryan529616/agent-hub/.github/workflows/windows.yml --source-ref refs/tags/v0.6.0 --deny-self-hosted-runners
```

這項驗證由使用者執行。內建更新程式仍核對 GitHub 檔案摘要及 SHA-256。發行者若已有受信任的程式碼簽署憑證，可在本機使用 `python installer\pack.py --sign-thumbprint <40位十六進位指紋>`。流程透過 Windows SDK SignTool 選用目前使用者的 My 憑證庫，簽署桌面程式、內嵌更新程式、背景助手、歷史讀取程式和安裝檔，要求有效時間戳記。驗證失敗時停止。雜湊鎖定的 LINE 讀取程式與第三方檔案保留原樣。

## 從原始碼建置

需要 Windows、[python.org](https://www.python.org/downloads/windows/) 的 Python 3.14、Node.js、Go、.NET Framework 4.8 的開發工具、Windows SDK 10.0.22621、NuGet 套件 `Microsoft.Web.WebView2` 1.0.3719.77 和 Inno Setup 6。

```powershell
git clone https://github.com/Ryan529616/agent-hub
cd agent-hub
npm ci
npm run build
git clone https://github.com/beeper/line ..\line
git -C ..\line checkout 0b3e569368023ea1e27dedc1f5943fef7ac72323
.\LineReader\build.ps1 -Upstream ..\line
python installer\pack.py
```

成品在 `out`。發版時請同步 `server.py`、`package.json` 和鎖定檔中的版本，把 `Agent-Hub-X.Y.Z-setup.exe` 與建置產生的 `SHA256SUMS.txt` 一起上傳至對應的 `vX.Y.Z` 正式版，並標為 Latest。更新程式略過草稿與預發版。`LineReader.exe` 換過之後，要把新的 SHA-256 填進 `HubDesktop\LineTiming.cs`，桌面程式只會執行它認得的那一個。

不打包也能直接跑：安裝 `requirements.txt` 的套件、建好頁面後執行 `python server.py`，再打開 `http://127.0.0.1:8780`。社群來訊需要桌面程式。

測試：

```powershell
python -m pip install pytest -r requirements.txt
python -m pytest --ignore=out --ignore=node_modules
node --test "test_*.mjs"
```

`LineReader.exe` 裡另有一個要在文字視窗逐次確認才會送出的 `send` 指令，Agent Hub 沒有使用，只呼叫 `find`、`read` 和 `pair-ui`。

## 回報問題或分享用法

你最常在哪兩個 App 之間來回切換？歡迎在 [GitHub Issues](https://github.com/Ryan529616/agent-hub/issues/new) 描述希望一次做完的事。回報錯誤時，請附 Windows 與 Agent Hub 版本、平台和能重現問題的虛構範例。請勿上傳真實訊息、聯絡人照片、憑證、登入目錄或資料庫。

## 授權

[MIT](LICENSE)。用到的其他專案列在 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。Agent Hub 和 Anthropic、OpenAI、Google、Meta、LINE 都沒有關係。Dot、Duet、Muse 的預設頭像不在這個專案裡，是使用時從你電腦上的 ChatGPT App 和 Claude、Muse 的官方網頁讀出來的。
