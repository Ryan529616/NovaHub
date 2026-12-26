# Agent Hub

把 Claude Code、Codex 和你的私人 AI 放進同一個聊天視窗，也可以把 LINE、Instagram、Messenger、Threads 的來訊收在旁邊。Windows 桌面程式，資料都留在自己的電腦。

*Agent Hub is a Windows desktop app that puts Claude Code, Codex and your private AI chats in one window. The interface is in Traditional Chinese only for now.*

![在同一個房間問 Claude Code 和 Codex](docs/room.png)

## 可以做什麼

- 開一個房間，用 @ 決定問 Claude Code、Codex 還是 Neon。選「獨立回答」會分開問，等你按下才一起揭曉。
- 直接和 Dot、Duet、Muse 對話，也可以開共享頻道，讓他們看過彼此的回答再討論一輪（要自己開啟，見下方）。
- 把 LINE、Instagram、Messenger、Threads 的來訊收成一份清單，點一下打開原本的對話。LINE 可以逐則同步（要自己開啟，見下方）。
- 附圖片、PDF 和文字檔，每個房間可以分別決定 AI 能用哪些工具。
- 版面可以拉寬、收合、換位置，有亮色和暗色。每個 AI 的頭像都能換成自己的圖片。

## 安裝

需要 64 位元的 Windows 11，或 Windows 10 1809 以後的版本（目前只在 Windows 11 上測過）。

1. 從[最新版本](https://github.com/Ryan529616/agent-hub/releases/latest)下載 `Agent-Hub-0.1.0-setup.exe` 並執行，不需要系統管理員權限。
2. 安裝檔沒有數位簽章，Windows 可能會跳出藍色的警告。按「其他資訊」，再按「仍要執行」。
3. 第一次打開時填稱呼，選要先放進房間的 AI，就能開始聊。

Agent Hub 用的是你自己安裝、自己登入的官方程式，至少要有其中一個：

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

登入都在各平台自己的視窗完成，Agent Hub 不會要你把密碼填進自己的頁面。

## 資料放在哪裡

- 全部在 `%LOCALAPPDATA%\AgentHub`，沒有 Agent Hub 的伺服器，也沒有使用統計。
- 你送給某個 AI 的內容，會經由該公司的官方程式或網頁送到那家公司。
- 社群來訊和 LINE 的登入狀態用 Windows 帳號加密。聊天室的對話存在一般的 SQLite 檔案，沒有加密。
- 從 Windows 的「已安裝的應用程式」移除時，會問要不要一起刪掉資料，預設是保留。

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

成品在 `out`。`LineReader.exe` 換過之後，要把新的 SHA-256 填進 `HubDesktop\LineTiming.cs`，桌面程式只會執行它認得的那一個。

不打包也能直接跑：安裝 `requirements.txt` 的套件、建好頁面後執行 `python server.py`，再打開 `http://127.0.0.1:8780`。社群來訊需要桌面程式。

測試：

```powershell
python -m pip install pytest -r requirements.txt
python -m pytest
node --test "test_*.mjs"
```

`LineReader.exe` 裡另有一個要在文字視窗逐次確認才會送出的 `send` 指令，Agent Hub 沒有使用，只呼叫 `find`、`read` 和 `pair-ui`。

## 授權

[MIT](LICENSE)。用到的其他專案列在 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。Agent Hub 和 Anthropic、OpenAI、Google、Meta、LINE 都沒有關係。Dot、Duet、Muse 的預設頭像不在這個專案裡，是使用時從你電腦上的 ChatGPT App 和 Claude、Muse 的官方網頁讀出來的。
