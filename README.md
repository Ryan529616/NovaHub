# Agent Hub

**One Windows inbox for LINE, Instagram, Messenger and Threads.**

See a change of plans on LINE and a café invite on Instagram in the same list. Set a reminder, or pick just those two messages for an AI draft. **Reply in the original app.**

**Try it without an account.** Choose **Try demo** on first launch. Already set up? Open **Settings → Chats & social → Demo mode**. Find the café invite, set a reminder, then pick two messages for a draft.

**[Download for Windows x64 · v0.6.0](https://github.com/Ryan529616/agent-hub/releases/download/v0.6.0/Agent-Hub-0.6.0-setup.exe)** · [Release notes and SHA-256](https://github.com/Ryan529616/agent-hub/releases/tag/v0.6.0) · [35-second demo (MP4)](https://github.com/Ryan529616/agent-hub/raw/refs/heads/main/docs/agent-hub.mp4) · [繁體中文](README.zh-TW.md)

The installer is unsigned. Social connections are optional and unofficial. Review the [account and data risks](#before-you-connect) before signing in.

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/social-inbox.png">
  <img src="docs/inbox-tour.gif" alt="Switching from a LINE conversation to an Instagram invitation, setting a one-hour reminder and finding it in Later">
</picture>

*Agent Hub v0.4.0. Fictional messages and simulated connections.* [Full screenshot](docs/social-inbox.png)

<details>
<summary>See the new first-run screen and what Demo mode does</summary>

![Choose the social inbox, a sample workspace or AI chats](docs/start.png)

Demo mode uses fictional messages. Try search, pinning, muting, Later, an editable prompt, the sample chat and a separate light or dark theme. Changes stay in memory and disappear on **Reset** or **Exit demo**. Demo actions never connect accounts, send messages, change real settings or call AI. An existing workspace continues its own background activity.

</details>

## One Saturday ride, four conversations

Mina moved the meeting point on LINE. Leo found a café on Instagram. June has a spare helmet on Messenger, and Ren suggested a route on Threads.

1. **Catch up.** Search by name or text across available previews. Open a row to see what Hub received. Marking it read in Hub changes the local count. Opening the original app may send a read receipt.
2. **Come back later.** Choose **Remind → In 1 hour** on the café invitation. Find it in **Later**. Reminders appear while Hub runs. Overdue ones stay until dismissed or cleared. You can also pin a conversation or mute its Hub alerts while keeping unread counts.
3. **Pick what to share.** For help planning the ride, use the sparkle button and select just the meeting point and the invitation. Review the draft before sharing it. You decide if anything goes to an AI provider.

<details>
<summary>See the two selected messages and how sharing works</summary>

![Two previews selected across LINE and Instagram with sender names unchecked](docs/review.png)

In the live inbox, choose **Summarize**, **Draft a reply** or **Find plans**, then **Preview draft**. Nothing is selected by default. Choose up to ten text previews. Names are optional, and a message can still identify someone.

- **Copy draft** puts the reviewed prompt on the system clipboard.
- **Prepare for AI** lets you fill an empty composer in an eligible private AI chat or a single-agent room without guests, invitations or Hub tool permissions. This draft stays in memory. Pressing **Send** in the AI chat shares it with the provider and saves it in chat history.
- **New event** exports a local `.ics` file for you to import. Enter the details yourself. No invitations are sent.

</details>

## Get started on Windows

1. Use **64-bit Windows 10 1809 or later**. Tested on Windows 11. Browser connections use Microsoft Edge WebView2. Compare the installer hash with [SHA256SUMS.txt](https://github.com/Ryan529616/agent-hub/releases/download/v0.6.0/SHA256SUMS.txt).

   ```powershell
   Get-FileHash .\Agent-Hub-0.6.0-setup.exe -Algorithm SHA256
   ```

2. Choose **Open social inbox**, **Try demo** or **Set up AI chats**. Choosing the inbox sets your start screen. You still decide separately whether to grant notification access. Existing installations keep their previous start behavior.
3. To try a real source, open **Social inbox → Sources** and enable one app. Keep LINE running with desktop notifications enabled. Notification previews need no extra LINE pairing. For Instagram, Messenger or Threads, use the official sign-in window. If interrupted, choose **Resume sign-in**.
4. Select **Sources** to compare the last successful list check with the last received message. A fresh list check with no new messages is normal. An offline or stale list may show older previews. Use **Retry** when available. Turning a source off clears its saved Hub history, reminders and avatar cache.

<details>
<summary>How to read sync status and change your start screen</summary>

![Successful checks, latest receipts and one simulated connection failure](docs/sources.png)

A check only covers the list loaded on this PC. It cannot prove that the platform delivered every message. A ready list without another successful check for 45 seconds is marked potentially out of date. The last successful check is tracked for the current session. Choose **Start in the social inbox** in this panel to change what opens next time.

Change language, appearance and sounds in **Settings → General**. Some advanced options remain in Traditional Chinese.

</details>

<details>
<summary>Upgrading from 0.2.0 or enabling automatic updates</summary>

The original 0.2.0 installer needs one manual upgrade. Save your work, exit Hub from the tray and install 0.6.0 in the same location.

Since 0.3.0, right-click the Windows tray icon and open **軟體更新**. Select **立即檢查更新** for a one-time check or **閒置時自動更新** to opt in. When enabled, Hub checks GitHub on startup and every six hours. Installation waits for two minutes in the tray and an idle service. Jobs, uploads, drafts, sign-ins and other connected clients can delay it.

The updater checks the stable release, filenames, GitHub asset digests and checksum file. These checks rely on the same GitHub release and cannot independently establish publisher identity. A failed installation blocks automatic retries for that version.

</details>

## Find a message across four inboxes

Search for a name, a phrase or multiple words. Try **bike** in Demo mode. Choose the Instagram message about bike racks, then use the arrows to jump to the Threads route suggestion. Results point to individual messages. Narrow the search by app, conversation, unread status or date. Ignored notifications only appear under **Ignored**.

![Agent Hub 0.6.0 Demo mode showing a search across apps and a highlighted Instagram message](docs/search.png)

Read from oldest to newest. Open a chat at its first unread message, scroll back without losing your place when a new message arrives, or jump to **Latest**. Reading saved messages in Hub does not open the platform or send read receipts.

**Coverage** is limited to what this PC has seen. Hub keeps up to 512 entries per platform, including read previews. Older read snapshots are evicted first. Unread, pinned and scheduled messages are also subject to the limit. The upgrade cannot restore previously discarded data. A LINE list caption with an unverified sender is labeled separately and excluded from AI drafts.

Open **Sources & sync status → Sync diagnostics** for the last attempt, successful check, interruptions, recovery, capacity and count-only notifications. Preview the diagnostic summary before copying it. It includes sources, times and counts, with no message text, names or account identifiers.

## Manage local data

Open **Settings → Files & storage → Manage data** on the desktop to see the chat database, attachments and each social source. Choose a source before taking an action.

- **Select previews to export** lets you review up to 50 incoming previews and their times. Display names are off by default. The JSON file is plain text. Messages can contain personal details, previews can be incomplete and times can be approximate.
- **Clear read previews** shows a count before permanent removal. Unread, pinned, muted, scheduled, ignored and explicitly kept entries are protected.
- **Clear photo cache** leaves text and sign-ins in place. Sync may restore photos or previews still on the platform. Storage estimates exclude sign-in profiles and browser caches.

Temporary failures, missing lists and offline connections retry per source with a delay that grows from about 3 seconds to one minute. Check **Sources & sync status** for sign-in prompts, changes of account or navigation away from the inbox. Reconnecting cannot guarantee that all missed messages are recovered.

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

## Verify the Windows build

The v0.6.0 installer is **unsigned on Windows**. The [Actions workflow](.github/workflows/windows.yml) tests, builds and checks the package on Windows. A separate job creates GitHub artifact attestations on version tag pushes. To verify the workflow and tag before installing, use the GitHub CLI.

```powershell
gh attestation verify .\Agent-Hub-0.6.0-setup.exe -R Ryan529616/agent-hub --signer-workflow Ryan529616/agent-hub/.github/workflows/windows.yml --source-ref refs/tags/v0.6.0 --deny-self-hosted-runners
```

This is a manual check. The built-in updater checks GitHub asset digests and the SHA-256 file. Publishers with a trusted code-signing certificate in the current user's Windows My store can run `python installer\pack.py --sign-thumbprint <40-hex-digit-thumbprint>` locally. Windows SDK SignTool signs the desktop app, embedded updater, background helpers, history reader and installer. Missing signatures or timestamps fail the signing build. The hash-pinned LINE reader and third-party files keep their original bytes.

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
