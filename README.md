# NovaHub

**One Windows inbox for LINE, Instagram, Messenger and Threads.**

Mina moves the meeting point on LINE. Leo offers to save you a café seat on Instagram. Find both messages in one window, save the invitation to a Space and remember who still needs a reply. Your AI conversations have their own list.

**[Download NovaHub v0.8.2 for Windows x64](https://github.com/Ryan529616/NovaHub/releases/download/v0.8.2/NovaHub-0.8.2-setup.exe)** · [Release notes and checksum](https://github.com/Ryan529616/NovaHub/releases/tag/v0.8.2) · [36-second demo](https://github.com/Ryan529616/NovaHub/raw/refs/heads/main/docs/novahub.mp4) · [繁體中文](README.zh-TW.md)

**Try it without signing in.** Pick **Try demo** on first launch, open the Instagram invite and click the bookmark. Choose **Saturday ride** and **My turn**. Open **Nova Deck → Catch up** to select two messages and preview a prompt. The sample never contacts an AI provider.

**On v0.7.0 or earlier?** [Upgrade by hand once](#get-started-on-windows). The old updater cannot find this release.

The installer is unsigned. Social connections are optional and unofficial. Review the [account and data risks](#before-you-connect) before signing in.

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/social-inbox.png">
  <img src="docs/inbox-tour.gif" alt="Open an invitation from Instagram, add it to Saturday ride and keep it in Follow up">
</picture>

*v0.8.0 · Fictional messages in Demo mode.* [Full screenshot](docs/social-inbox.png) · [Nova Deck](docs/desk.png) · [Catch up](docs/catch-up.png)

<details>
<summary>See the new first-run screen and what Demo mode does</summary>

![Choose the social inbox, a sample workspace or AI chats](docs/start.png)

Demo mode uses fictional messages. Try search, pinning, muting, Later, an editable prompt, the sample chat and a separate light or dark theme. Changes stay in memory and disappear on **Reset** or **Exit demo**. Demo actions never connect accounts, send messages, change real settings or call AI. An existing workspace continues its own background activity.

</details>

## One Saturday ride, four conversations

Mina moved the meeting point on LINE. Leo found a café on Instagram. June has a spare helmet on Messenger, and Ren suggested a route on Threads.

1. **Catch up.** Search by name or text across available previews. Open a row to see what Hub received, with your own text messages from the original app on the right. LINE one-to-one chats and recent Instagram chats show them one by one. Messenger and Threads only reveal your latest one while Hub runs. Marking it read in Hub changes the local count. Opening the original app may send a read receipt. Chats you read in the original app are marked read in Hub too. Tips for new messages show the app, the sender, their photo and the text. On a locked screen they only show the app and how many.
2. **Come back later.** Choose **Remind → In 1 hour** on the café invitation. Find it in **Later**. Reminders appear while Hub runs. Overdue ones stay until dismissed or cleared. You can also pin a conversation or mute its Hub alerts while keeping unread counts.
3. **Pick what to share.** For help planning the ride, choose **Select messages** below the list and pick just the meeting point and the invitation. Review the draft before sharing it. You decide if anything goes to an AI provider.

<details>
<summary>See the two selected messages and how sharing works</summary>

![Review two selected messages in the sample AI prompt](docs/review.png)

In the live inbox, choose **Summarize**, **Draft a reply** or **Find plans**, then **Preview draft**. When only one entry is available, it starts selected. Review the selection before sharing. Choose up to ten text previews. Names are optional, and a message can still identify someone.

- **Copy draft** puts the reviewed prompt on the system clipboard.
- **Prepare for AI** lets you fill an empty composer in an eligible private AI chat or a single-agent room without guests, invitations or Hub tool permissions. This draft stays in memory. Pressing **Send** in the AI chat shares it with the provider and saves it in chat history.
- **New event** exports a local `.ics` file for you to import. Enter the details yourself. No invitations are sent.

</details>

## Get started on Windows

1. Use **64-bit Windows 10 1809 or later**. Tested on Windows 11. Browser connections use Microsoft Edge WebView2. Compare the installer hash with [SHA256SUMS.txt](https://github.com/Ryan529616/NovaHub/releases/download/v0.8.2/SHA256SUMS.txt).

   ```powershell
   Get-FileHash .\NovaHub-0.8.2-setup.exe -Algorithm SHA256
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
<summary>Upgrading from an earlier version or enabling automatic updates</summary>

Versions through v0.7.0 need a one-time manual upgrade, because the repository and installer have new names. Save your work, exit from the tray and run `NovaHub-0.8.2-setup.exe` in the same location. Do not uninstall first. Your sign-ins, settings and data stay in place.

In v0.7.1 or later, right-click the Windows tray icon and open **軟體更新**. **立即更新** (Update now) checks for a new version, installs it and reopens NovaHub, even while its window is open. Saved text drafts are kept. If a file is unsent, a window is open or an AI is still working, it lists them and asks first. In v0.8.1 and earlier this item is **立即檢查更新**, which only checks.

**閒置時自動更新** opts in to automatic updates. NovaHub then checks GitHub on startup and every six hours. It asks once per version whether to update now, or shows a notification you can click when its window is not in front. Otherwise installation waits until the window has been closed to the tray with X for two minutes and the service is idle. Jobs, uploads, drafts, sign-ins and other connected clients can delay it.

The updater checks the stable release, filenames, GitHub asset digests and checksum file. These checks rely on the same GitHub release and cannot independently establish publisher identity. A failed installation blocks automatic retries for that version. **立即更新** can still retry it.

</details>

## Find a message across four inboxes

Search for a name, a phrase or multiple words. Try **bike** in Demo mode. Choose the Instagram message about bike racks, then use the arrows to jump to the Threads route suggestion. Results point to individual messages. Narrow the search by app, conversation, unread status or date. Ignored notifications only appear under **Ignored**.

![Searching retained messages and jumping to the original in Demo mode](docs/search.png)

Read from oldest to newest. Open a chat at its first unread message, scroll back without losing your place when a new message arrives, or jump to **Latest**. Reading saved messages in Hub does not open the platform or send read receipts.

**Coverage** is limited to what this PC has seen. Hub keeps up to 512 entries per platform, including read previews. Older read snapshots are evicted first. Unread, pinned and scheduled messages are also subject to the limit. The upgrade cannot restore previously discarded data. A LINE list caption with an unverified sender is labeled separately and excluded from AI drafts.

Open **Sources & sync status → Sync diagnostics** for the last attempt, successful check, interruptions, recovery, capacity and count-only notifications. Preview the diagnostic summary before copying it. It includes sources, times and counts, with no message text, names or account identifiers.

### Nova Deck, People and optional extensions

**Personalize the sidebar.** Drag an entry, or focus it and use Alt+Up or Alt+Down. Esc cancels a drag. Settings stays at the bottom. The global shortcut opens Nova Deck from the tray. Windows may reserve some combinations.

**Try an extension.** Browse the local catalog in Nova Deck. Review permissions and code before installing. Community code runs with your Windows user privileges and can make network requests. It is not sandboxed. Additional accounts open in separate web profiles. No extra sites are added automatically.

Open **Nova Deck** with Ctrl+Shift+K in NovaHub or the Windows default Ctrl+Alt+K. Search with `@person`, `#text`, `/action`, `>site or room` or `?prompt`. Catch up uses timed previews and defaults to the past 24 hours on first use. Review pending replies manually. Reminders require the app to be running.

- Save independent copies with the bookmark beside a message. Deleting a source leaves those copies in Saved. Use Spaces for projects, files and tasks. The Windows account protects up to 800 cards, 1.5 MB per attachment and 16 MiB of encrypted data. Portable JSON is plaintext and includes space names, extension IDs, site domains and custom prompts.
- Preferences lets you disable global hotkeys. Use Ctrl+Alt with P for privacy, M for compact always-on-top, U for next unread, B to save the current item and period to switch sites. Shield and focus controls apply only to NovaHub.
- Check sensitive information before sharing. Recipes change instructions, never runtime permissions. Review each install and update separately. Additional web profiles keep their sign-ins separate from inbox sync.

**Discord and Telegram personal accounts** are available under **Extensions → Manage → Personal messaging**. Sign in on the official site, use Ctrl+Tab to switch and drag the divider to resize. Folding keeps tabs alive. Badges depend on a count in the site title. You can add trusted HTTPS sites with separate sign-ins. Sign out on each site if needed. Close all tabs for idle updates. Use ↗ for cross-site sign-in, calls or downloads.

- Choose **Import** and preview a [Discord data ZIP](https://support.discord.com/hc/en-us/articles/360004957991-Your-Discord-Data-Package) (only your own sent DMs) or a [Telegram Desktop result.json](https://core.telegram.org/import-export). Select the direct chats to save locally, search in the social inbox and link under People. Files up to 32 MiB. Text only, no groups or live sync.
- Review selected text from the context menu, or use **AI** to paste it. Saving an excerpt and sharing text with an agent are separate actions. Returned drafts appear alongside the website for you to review, copy and send yourself.

Type below the chat or use the reply arrow beside a particular message. Each incoming preview can have one draft. Use **Drafts** to find conversations and a highlighted arrow to resume a specific draft. Enter does what the main button below the text says: for Instagram and Messenger it opens the official chat, where you check and send, and for other apps it copies the draft for you to paste. Shift+Enter adds a line break. Up to 64 drafts per app, each up to 2,000 UTF-16 units, are encrypted with the previews for your Windows account. Demo drafts disappear on exit.

Recently verified personal Instagram and Messenger chats open in a docked official panel using the inbox sign-in. Collapse it to keep the page open, or close it to resume sync. Verify again after folding. Use the platform's own attachment or reply controls for media and native quotes. Hub's one-click confirmation is text only. Opening the page may send a read receipt. Check the account, chat and text, then approve one submission in the desktop window. This experimental integration depends on the site's UI and has been tested with fictional conversations. Sync resumes on close. A chat left collapsed, or behind a minimized window, closes by itself after 10 minutes. If it holds something unsent it stays open and the source says **Paused**.

A click alone cannot confirm delivery. The app looks for a new matching outgoing message and an explicit status. If uncertain, it retains the draft and blocks retries. Open **Review** and check the original chat and composer. Choose **Check result** and confirm **Sent** or **Not sent**. The first clears the matching draft, the second keeps it. Neither sends a message. A later import can update the status when the same outgoing message ID and text match.

- Explicitly import up to 24 identifiable messages from the visible page, including quotes and readable thumbnails when available. Search saved messages and quotes by direction. **Sent** excludes unresolved and unsent attempts. At 480 saved chat rows per app or the thumbnail size limit, new imports may be skipped. Check the counts after saving. LINE's optional two-sided view shows up to 50 recent texts until you leave. Threads remains preview-only. Check the original site for gaps.
- **People** links chats only by explicit choice. Rename a card or set a preferred reply route. A verified Instagram or Messenger anchor can include later verified entries. Refresh other selections manually. Reply in the contact view by picking a route or a message. Drafts stay on their original route. **Insert text quote** adds a visible excerpt to the draft. Choose **Original** to jump to the saved chat. A quoted message can be located only when a matching ID remains in that chat.
- Review selected text before sharing with a private AI chat or an enabled agent extension. Extensions can use the network. Suggestions can fill an empty draft in the original chat with your approval.
- Try **Parcel** for local file and quote tests. Supporting connectors accept one JPEG, PNG, PDF, UTF-8 TXT or Markdown file up to 256 KiB. Check the recipient and file before confirming. Extension drafts stay in memory until you exit.
- Local imports and send records are encrypted with the original preview and removed with it. Turning off the source clears its drafts. See the [connector SDK](extensions/README.md).

## Manage local data

Open **Settings → Files & storage → Manage data** on the desktop to see the chat database, attachments and each social source. Choose a source before taking an action.

- **Select previews to export** lets you review up to 50 incoming previews and their times. Display names are off by default. The JSON file is plain text. Messages can contain personal details, previews can be incomplete and times can be approximate.
- **Clear read previews** shows a count before permanent removal. Entries with drafts, saved chats or send records, and unread, pinned, muted, scheduled, ignored or explicitly kept entries are protected.
- **Clear photo cache** leaves text and sign-ins in place. Sync may restore photos or previews still on the platform. Storage estimates exclude sign-in profiles and browser caches.

Temporary failures, missing lists and offline connections retry per source with a delay that grows from about 3 seconds to one minute. Check **Sources & sync status** for sign-in prompts, changes of account or navigation away from the inbox. Reconnecting cannot guarantee that all missed messages are recovered.

## Before you connect

**Social integrations are unofficial and may put your account at risk.** Hub reads Windows notifications and can load official inboxes in the background. Platforms may change how these work. The inbox is available on the owner's Windows desktop only.

| Source | What you can expect |
| --- | --- |
| LINE | Notifications and desktop list previews. A stable list preview can refresh a direct conversation even when the sender is unclear. These unconfirmed previews stay out of incoming history and AI drafts. Optional pairing for individual messages uses a device slot and may sign out another device. |
| Instagram | Notifications and loaded inbox previews. Hub may recover some messages from the last 24 hours when it can verify the conversation. |
| Messenger and Threads | Notifications and available inbox previews. Messages may be truncated or grouped. |

**Preview coverage varies.** Check the original conversation for complete context or to reply. Hub can miss replies you sent elsewhere, so it cannot reliably tell whether a chat still needs one.

**On your PC.** Data lives under `%LOCALAPPDATA%\AgentHub` by default. Hub encrypts saved social previews, your own messages beside them, reminders and cached avatars for your Windows account. Ordinary chat history uses an **unencrypted SQLite database**. Clipboard contents and exported calendar files are outside the encrypted inbox. If you explicitly use shared Relay profiles, disconnecting preserves those external profiles.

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

The installer is **unsigned on Windows**. The [Actions workflow](.github/workflows/windows.yml) tests, builds and checks the package on Windows. A separate job creates GitHub artifact attestations on version tag pushes. To verify the workflow and tag before installing, use the GitHub CLI.

```powershell
gh attestation verify .\NovaHub-0.8.2-setup.exe -R Ryan529616/NovaHub --signer-workflow Ryan529616/NovaHub/.github/workflows/windows.yml --source-ref refs/tags/v0.8.2 --deny-self-hosted-runners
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

Which two apps do you switch between most? [Open an issue](https://github.com/Ryan529616/NovaHub/issues/new) with the workflow you want to finish in one place. For a bug, include your Windows and NovaHub versions, the platform and a fictional example. Keep real messages, contact photos, credentials, profile folders and databases private.

[MIT](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md). NovaHub is independent of the supported platforms and AI providers.
