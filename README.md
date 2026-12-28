# Agent Hub

**One Windows inbox for LINE, Instagram, Messenger and Threads.**

See a change of plans on LINE and a café invite on Instagram in the same list. Set a reminder, or pick just those two messages for an AI draft. **Reply in the original app.**

Start with LINE notification previews on your PC. No extra LINE pairing or AI account is required for that first step.

**[Download for Windows x64 · v0.3.0](https://github.com/Ryan529616/agent-hub/releases/download/v0.3.0/Agent-Hub-0.3.0-setup.exe)** · [Release notes and SHA-256](https://github.com/Ryan529616/agent-hub/releases/tag/v0.3.0) · [35-second demo (MP4)](https://github.com/Ryan529616/agent-hub/raw/refs/heads/main/docs/agent-hub.mp4) · [繁體中文](README.zh-TW.md)

The installer is unsigned. Social connections are optional and unofficial. Review the [account and data risks](#before-you-connect) before signing in.

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/social-inbox.png">
  <img src="docs/inbox-tour.gif" alt="Switching from a LINE conversation to an Instagram invitation, setting a one-hour reminder and finding it in Later">
</picture>

*Agent Hub v0.3.0. Fictional messages and simulated connections.* [Full screenshot](docs/social-inbox.png)

## One Saturday ride, four conversations

Mina moved the meeting point on LINE. Leo found a café on Instagram. June has a spare helmet on Messenger, and Ren suggested a route on Threads.

1. **Catch up.** Search by name or text across available previews. Open a row to see what Hub received. Marking it read in Hub changes the local count. Opening the original app may send a read receipt.
2. **Come back later.** Choose **Remind → In 1 hour** on the café invitation. Find it in **Later**. Reminders appear while Hub runs. Overdue ones stay until dismissed or cleared. You can also pin a conversation or mute its Hub alerts while keeping unread counts.
3. **Pick what to share.** For help planning the ride, use the sparkle button and select just the meeting point and the invitation. Review the draft before sharing it. You decide if anything goes to an AI provider.

<details>
<summary>See the two selected messages and how sharing works</summary>

![Two previews selected across LINE and Instagram with sender names unchecked](docs/review.png)

Choose **Summarize**, **Draft a reply** or **Find plans**, then **Preview draft**. Nothing is selected by default. Choose up to ten text previews. Names are optional, and a message can still identify someone.

- **Copy draft** puts the reviewed prompt on the system clipboard.
- **Prepare for AI** lets you fill an empty composer in an eligible private AI chat or a single-agent room without guests, invitations or Hub tool permissions. This draft stays in memory. Pressing **Send** in the AI chat shares it with the provider and saves it in chat history.
- **New event** exports a local `.ics` file for you to import. Enter the details yourself. No invitations are sent.

</details>

## Get started on Windows

1. Use **64-bit Windows 10 1809 or later**. Tested on Windows 11. Browser connections use Microsoft Edge WebView2. Compare the installer hash with [SHA256SUMS.txt](https://github.com/Ryan529616/agent-hub/releases/download/v0.3.0/SHA256SUMS.txt).

   ```powershell
   Get-FileHash .\Agent-Hub-0.3.0-setup.exe -Algorithm SHA256
   ```

2. Run the installer. On first launch, you can skip all connections. Change language, appearance or sounds in **Settings → General**. Some advanced options still appear in Traditional Chinese.
3. Open **Social inbox** on the left. Read the notice, then decide whether to enable social connections. Under **Sources**, turn on the app you want to try. For LINE, keep the desktop app running with notifications enabled. For the other three, sign in through the official window.
4. Wait for a new notification or an available inbox preview. If a sign-in was interrupted, use **Resume sign-in**. Turning off a source clears its saved Hub previews, reminders and avatar cache.

<details>
<summary>Upgrading from 0.2.0 or enabling automatic updates</summary>

The original 0.2.0 installer needs one manual upgrade. Save your work, exit Hub from the tray and install 0.3.0 in the same location.

In 0.3.0, right-click the Windows tray icon and open **軟體更新**. Select **立即檢查更新** for a one-time check or **閒置時自動更新** to opt in. When enabled, Hub checks GitHub on startup and every six hours. Installation waits for two minutes in the tray and an idle service. Jobs, uploads, drafts, sign-ins and other connected clients can delay it.

The updater checks the stable release, filenames, GitHub asset digests and checksum file. These checks rely on the same GitHub release and cannot independently establish publisher identity. A failed installation blocks automatic retries for that version.

</details>

## Before you connect

**Social integrations are unofficial and may put your account at risk.** Hub reads Windows notifications and can load official inboxes in the background. Platforms may change how these work. The inbox is available on the owner's Windows desktop only.

| Source | What you can expect |
| --- | --- |
| LINE | Notifications and desktop list previews. A stable list preview can refresh a direct conversation even when the sender is unclear. These unconfirmed previews stay out of incoming history and AI drafts. Optional pairing for individual messages uses a device slot and may sign out another device. |
| Instagram | Notifications and loaded inbox previews. Hub may recover some messages from the last 24 hours when it can verify the conversation. |
| Messenger and Threads | Notifications and available inbox previews. Messages may be truncated or grouped. |

**Preview coverage varies.** Check the original conversation for complete context or to reply. Hub cannot reliably tell whether you already replied elsewhere.

**On your PC.** Data lives under `%LOCALAPPDATA%\AgentHub` by default. Hub encrypts saved social previews, reminders and cached avatars for your Windows account. Ordinary chat history uses an **unencrypted SQLite database**. Clipboard contents and exported calendar files are outside the encrypted inbox. If you explicitly use shared Relay profiles, disconnecting preserves those external profiles.

## A separate workspace for AI chats

Switch back to your draft without losing your place. Search the current chat, right-click a message, swipe to reply on touchscreens or jump to the latest message. Open **+** for attachments, tools and reply modes.

![A separate chat with Codex and Claude Code, with an unsent draft still in the composer](docs/room.png)

<details>
<summary>AI connections, language and appearance</summary>

![General settings with language, appearance and message sounds](docs/settings.png)

For AI rooms, install and sign in to [Claude Code](https://code.claude.com/docs/en/setup), [Codex](https://developers.openai.com/codex/cli) or [Antigravity CLI](https://antigravity.google/docs/getting-started?tab=cli) for Neon. Mention an agent with `@` or compare independent answers. Direct web chats with Dot, Duet and Muse require separate consent and carry account risk.

The [Traditional Chinese guide](README.zh-TW.md) also covers tool permissions, custom pages, templates, guest invitations and phone access. Phone and guest access are off by default.

</details>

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

Which two apps do you switch between most? [Open an issue](https://github.com/Ryan529616/agent-hub/issues/new) with the workflow you want to finish in one place. For a bug, include your Windows and Hub versions, the platform and a fictional example. Keep real messages, contact photos, credentials, profile folders and databases private.

[MIT](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md). Agent Hub is independent of the supported platforms and AI providers.
