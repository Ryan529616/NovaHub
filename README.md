# Agent Hub

[繁體中文](README.zh-TW.md) · [Get Agent Hub 0.3.0 for Windows](https://github.com/Ryan529616/agent-hub/releases/tag/v0.3.0) · [Watch the 30-second demo](docs/agent-hub.mp4)

**One Windows inbox for LINE, Instagram, Messenger and Threads.**

Book club moved to Thursday on LINE. A friend on Instagram wants to know if Saturday works. Catch up on both, set a reminder, and get back to the draft you left open. Your AI chats have their own list.

> **Before connecting an account** — Social connections are optional and unofficial. They can put an account at risk. Replies happen in the original app. The demo shows a preview build with fictional conversations.

[![Agent Hub showing messages from four apps and a local preview of one LINE conversation](docs/social-inbox.png)](docs/agent-hub.mp4)

## Try the inbox

1. Open **Inbox** in the Windows desktop app. Read the connection notice before enabling anything. Use **Sources** to check each connection and sign in where needed.
2. Filter by app or search by name or message. Selecting a conversation previews what Hub has already received. Marking it read in Hub only changes the local count. Opening the original app may send a read receipt.
3. Pin a conversation, mute its Hub alerts without losing unread counts, or set a reminder. **Later** keeps follow-ups together. Reminders appear in Hub while it runs. Overdue items stay until dismissed or their saved history is cleared.
4. Return to your workspace. Switching views keeps your draft and reading position. Use the language button at first launch or **Settings → General → Language** to switch between English and Traditional Chinese. Some advanced settings and status messages are still in Chinese.

## Ask for help on your terms

Select **Summarize or draft** to prepare a prompt for a summary, a reply or a list of plans. Start with nothing selected. Choose up to ten incoming previews, check the text, and edit out sensitive details. Display names are optional. A message can still identify someone.

- **Copy draft** puts your reviewed prompt on the system clipboard.
- **Prepare for AI** offers a connected private AI chat or a single-agent room with no guests, invites or Hub tool permissions. Confirm the destination to fill an empty composer. The draft stays in memory. Pressing Send in that chat shares it with the provider and saves it in chat history.
- **New event** lets you enter a title and local times and download an `.ics` file. Import it yourself. No invitations are sent.

![Selecting just one incoming message to prepare a reply prompt](docs/review.png)

## What the inbox can see

| Source | Available information |
| --- | --- |
| LINE | Windows notifications and desktop list previews. When the sender is unclear, a stable preview can update an existing direct conversation without adding a new message. Optional pairing can add individual incoming texts and uses a device slot. |
| Instagram | Notifications and inbox previews. Individual sync can recover some messages from the previous 24 hours when the inbox has loaded them and Hub can verify the conversation. |
| Messenger and Threads | Notifications and available inbox previews. The platform may combine messages or cut off text. |

The inbox runs on the owner’s Windows desktop. Hub reads notifications and can load official web inboxes in the background. Integrations can break when platforms change. Previews can be incomplete, and they cannot tell you whether you have already replied elsewhere. There is no automatic social reply.

Hub stores data under `%LOCALAPPDATA%\AgentHub` by default. Saved social previews, cached contact images and reminder settings are encrypted for the Windows account. Turning off a source clears its saved Hub data. Shared Relay profiles, if explicitly configured on the PC, keep their sign-in when disconnected. Standard chat history uses an **unencrypted SQLite database**. Clipboard content and exported calendar files are outside the encrypted inbox.

## Run on Windows

Download `Agent-Hub-0.3.0-setup.exe` and `SHA256SUMS.txt` from the [v0.3.0 release](https://github.com/Ryan529616/agent-hub/releases/tag/v0.3.0). The installer is unsigned. Check its source and compare `Get-FileHash .\Agent-Hub-0.3.0-setup.exe -Algorithm SHA256` with the published checksum. Save your work and exit Hub before updating. The desktop target is 64-bit Windows 10 1809 or later, tested on Windows 11. Optional web connections use Microsoft Edge WebView2.

You can skip every connection at first launch. If a sign-in is interrupted, choose **Resume sign-in** in Sources. Disconnecting or disabling a source can clear its saved Hub data.

For AI rooms, install and sign in to [Claude Code](https://code.claude.com/docs/en/setup), [Codex](https://developers.openai.com/codex/cli) or [Antigravity CLI](https://antigravity.google/docs/getting-started?tab=cli) for Neon. Mention an agent with `@` to choose who answers. You can also compare independent answers. Direct web chats with Dot, Duet and Muse require separate consent and carry account risk.

The [Traditional Chinese guide](README.zh-TW.md) covers tool permissions, custom pages, room templates, guest invitations, phone access and building the Windows installer. Phone and guest access are off by default. The social inbox is desktop-only.

## Automatic updates on Windows

The original v0.2.0 installer predates the updater. Starting with v0.3.0, right-click the Windows tray icon and open **軟體更新**. **立即檢查更新** checks once. **閒置時自動更新** opts this Windows user in or out. Once enabled, the app checks on startup and every six hours while running. It waits for two minutes in the tray, an idle service and no unsaved work. Open private drafts, uploads, sign-ins or other connected clients can delay installation.

The updater trusts this project's public GitHub Releases. It requires a newer stable `vX.Y.Z`, the exact Windows installer and `SHA256SUMS.txt`, with matching GitHub asset digests. These checks detect changed files. They do not establish independent publisher identity. A failed installation blocks automated retries for that version. No Windows administrator access, GitHub token or scheduled task is required.

## Build and test

Building the Windows installer requires Python 3.14, Node.js, Go, .NET Framework 4.8 development tools, Windows SDK 10.0.22621, Microsoft.Web.WebView2 1.0.3719.77 and Inno Setup 6. See the [build guide](README.zh-TW.md#從原始碼建置) for the pinned LINE dependency and packaging steps.

```powershell
npm ci
npm run build
node --test "test_*.mjs"
python -m pip install pytest -r requirements.txt
python -m pytest --ignore=out --ignore=node_modules
```

Running `python server.py` serves the web interface at `http://127.0.0.1:8780`. Desktop inbox connections need the Windows host.

For a release, match the version in `server.py`, `package.json` and the lockfile. Publish both files produced by `installer/pack.py` on the matching stable GitHub release, then mark it Latest. The updater skips drafts and prereleases.

## Feedback

[Report an issue](https://github.com/Ryan529616/agent-hub/issues) with the app version, Windows version, platform and steps to reproduce using fictional messages. Leave out real conversations, contact photos, credentials, profile folders and database files.

[MIT](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md). Agent Hub is independent of the supported platforms and AI providers.
