# NovaHub

**One Windows inbox for LINE, Instagram, Messenger and Threads.** Free, open source, and everything it receives is kept on your own PC.

**[Try it in your browser](https://ryan529616.github.io/NovaHub/)** · [Download for Windows](https://github.com/Ryan529616/NovaHub/releases/latest) · [36-second video](https://github.com/Ryan529616/NovaHub/raw/refs/heads/main/docs/novahub.mp4) · [繁體中文](README.zh-TW.md)

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/social-inbox.png">
  <img src="docs/inbox-tour.gif" alt="Open an invitation from Instagram, add it to Saturday ride and keep it in Follow up">
</picture>

*Made-up messages in Demo mode.*

## What you can do

- **Read everything in one list.** New messages show the app, the sender, their photo and the text. A chat you read in the original app is marked read here too.
- **Find a message without remembering the app.** One search covers all four and opens the result at its place in the conversation.
- **Come back later.** Pin, mute or set a reminder on any conversation.
- **Ask an AI about the messages you pick.** Select a few, check the exact prompt, then send it to Claude Code or Codex. Nothing is shared until you do.
- **Keep AI chats beside it.** Rooms for Claude Code and Codex have their own list, away from your friends.
- **Add more.** Discord, Telegram and [your own extensions](extensions/README.md) fit in the same window.

## Before you connect an account

**These connections are unofficial, and a platform could restrict your account.** LINE's terms forbid automation. Every source is off until you turn it on. Do not connect an account you cannot afford to lose.

| Source | How it is read | What you get |
| --- | --- | --- |
| LINE | Windows notifications and the LINE desktop app. No sign-in. | Previews. Optional pairing adds single messages, but uses a device slot and may sign out another device. |
| Instagram | The official site, after you sign in there | Single messages from recent chats |
| Messenger, Threads | The official site, after you sign in there | Previews, sometimes shortened |

Opening a chat in the original app may send a read receipt. Reading it in NovaHub does not. Most replies are still sent from the original app.

**On your PC.** Social messages are encrypted for your Windows account. AI chats are in a SQLite file that is **not encrypted**. [More about your data](docs/guide.md#manage-local-data)

## Install

You need 64-bit Windows 10 1809 or later. NovaHub is tested on Windows 11.

1. Download the installer from the [latest release](https://github.com/Ryan529616/NovaHub/releases/latest). It is **not code-signed yet**, so Windows will warn you. Compare it with `SHA256SUMS.txt` in the same release, or [verify the build](docs/guide.md#verify-the-windows-build).
2. Open NovaHub and choose **Try demo** to look around, or **Open social inbox** to start.
3. In **Social inbox → Sources**, turn on one app. LINE is the easiest to try first.

Coming from v0.7.0 or earlier? [Upgrade by hand once](docs/guide.md#get-started-on-windows). After that, NovaHub can update itself.

## Learn more

- [Guide](docs/guide.md): every feature, sync status, limits and updates
- [Write an extension](extensions/README.md)
- [Build it and contribute](CONTRIBUTING.md)
- [Report a security problem](SECURITY.md)

Which two apps do you switch between most? [Tell me in an issue](https://github.com/Ryan529616/NovaHub/issues/new/choose). Please use made-up messages, never real ones.

[MIT](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md). NovaHub is not affiliated with LINE, Meta, Anthropic, OpenAI or Google.
