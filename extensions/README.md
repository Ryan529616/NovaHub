# NovaHub extension SDK v1.2 (v0.8.2)

The desktop app keeps social inbox connectors separate from agent conversations. It does not need Beeper Desktop, a hosted extension registry or an MCP server. Existing MCP tools and pages are unchanged.

## Personal web panels on Windows

Under **Extensions → Manage → Personal messaging** add Discord or Telegram to the sidebar. The bundled [Discord](discord/manifest.json) and [Telegram](telegram/manifest.json) packages contain one manifest and no executable code. The host checks the built-in site name, URL and digest. Only these bundled entries may request `openOfficial`. The desktop accepts an enabled site key and loads its fixed HTTPS origin in a separate WebView2 profile. Changes to a manifest require reinstallation. Local scripts cannot register a web origin or claim these IDs.

The host opens a page only after a click. Switching sites or folding keeps the live views. Closing a page releases it and keeps its browser session. Sign out on the official site first if you want to end the session. Disabling or removing closes that site and keeps its profile. Open panels defer automatic updates. Notifications, camera, microphone, popups and downloads are restricted. Use the browser arrow for the full site in your default browser.

Web packages cannot run workers or register arbitrary origins. A separate owner action can add a trusted HTTPS site with a name and short text icon. Its top-level navigation is limited to that host. Each profile is separate. `webPanels` returns enabled keys and custom descriptors, never session data. Title counts are hints only. Official pages may mark messages read.

The owner can preview Discord ZIP and Telegram JSON files locally and select direct text conversations to add to the encrypted workspace. Import accepts 32 MiB per file, 100 chats per selection and up to 200 chats or 10,000 messages in total, subject to workspace size. Reimport skips existing IDs. People links use the exact source and archived conversation, including future imports. Removing an archive removes the corresponding links. Disabling a site hides its archive. No personal site is polled for messages. Only text the owner reviews and approves goes to the selected agent. A returned draft requires the original live tab and an unused selection ticket. It stays outside the website's input.

Nova Deck → Extension catalog can inspect a local directory containing one package per child folder. The preview reads manifests and fingerprints scripts without running them. Installation reviews the selected folder again. Per-extension invocation counts and durations reset when the service restarts. The local catalog does not download any code.

## Try the six offline examples

Open **Extensions → Manage** (繁中「擴充中心 → 管理」). Inspect a package, check its source and fingerprint, and approve only code you trust. Installing does not execute it. The sample workers are offline. No accounts are connected and no external message is sent.

- **Lagoon** demonstrates inline images, quotes, an outgoing read status and an offline simulated submission. It has no real recipient.
- Install **Postcard** and **Pocket**, open each in Chats and press **Sync**. Under People, create a contact, pick one Sam, then link the other Sam manually. You can unlink either chat without deleting it.
- Sending starts disabled. Enable it for a connector, compose a message, review the exact account, recipient and text, and confirm. The samples simulate acceptance only. A second identical message within five minutes requires an extra confirmation.
- **Notebook** converts input into a checklist. Try `/last` to retrieve your last prompt to that agent. **Echo JS** needs a separate local Node.js installation. In the agent tab, “Use as draft” lets the owner choose a send-enabled inbox with an empty draft. The agent receives no destination list.
- A native social link is a selection of saved receipt keys. For LINE and Threads, select the same conversation again to refresh the selection. Additional Instagram and Messenger messages appear only when the current account, a retained anchor and the newer receipts pass the identity checks. If the anchor expires, relink. Pick a route or a message to compose directly in People. Drafts and reply IDs remain scoped to that original chat. **Original** jumps to the source message, when retained. The SDK has no access to the built-in social accounts.

## Create a package

From the source folder, run `python service/hub_sdk.py init my-inbox --id local.my-inbox`. In an installed copy, `hub_sdk.py` is in the program folder itself. To start with an agent, use `python service/hub_sdk.py init my-agent --id local.my-agent --kind agent`. The starter is offline. A messaging starter initially requests sync only. Install through the desktop after reviewing the code. Existing folders are never overwritten.

Use a dedicated local folder. Add a UTF-8 `manifest.json` and a single `main.py` or `main.mjs`. Keep the folder in place. No package manager, download or install script runs. Changing the entry or manifest invalidates the approval. In this preview, removing and reinstalling clears the extension's Hub history and contact links. Use a fresh ID for experiments.

```json
{
  "schema": 1,
  "id": "example.outline",
  "name": "Outline",
  "version": "1.0.0",
  "kind": "agent",
  "description": "A local outline helper",
  "runtime": "python",
  "capabilities": ["reply"]
}
```

```python
from hub_sdk import AgentProvider, serve

class Outline(AgentProvider):
    def reply(self, *, text, history):
        return {"text": "\n".join("- " + s for s in text.splitlines())[:4000]}

serve(Outline())
```

Use the folder's absolute path in **Manage → Inspect**. Python uses the Python interpreter and standard library shipped with Hub and [hub_sdk.py](../service/hub_sdk.py). For a connector, start with [Postcard](postcard/main.py). For the language-independent protocol, see [Echo JS](node-echo/main.mjs).

## Wire contract

One process handles one JSON-RPC 2.0 request from stdin and writes one newline-terminated response to stdout. Use UTF-8, the same request ID and only `jsonrpc`, `id`, `result` in the response. Each call is limited to 12 seconds and 1 MiB per line. No unsolicited events, persistent worker or automatic background sends. A working directory lasts one call.

| Kind | Capability | Method | Required input and result |
| --- | --- | --- | --- |
| agent | reply | agent.reply | Input has text and up to 12 history entries from this one extension. Return a text field of 1–4,000 characters. |
| messaging | sync | messaging.sync | Input is empty. Return accountId, account (display name), chats. Each chat has id, title, direct (boolean), messages. Each message has id, text, at (Unix milliseconds), mine (boolean). Only direct chats are shown. |
| messaging | sendText (optional) | messaging.sendText | Input has accountId, chatId, requestId, text. Verify the target and deduplicate by requestId before sending. Only on acceptance return those three IDs, messageId and status "accepted". |
| messaging | sendRich (optional, also requires sendText) | messaging.sendRich | Same identity, confirmation and acknowledgement rules as sendText. Optional image and replyTo. An image may have empty text. |
| messaging | sendFiles (optional, requires sendRich) | messaging.sendRich | Add a file object with name and data. Use at most one file or image per message. |

Try **Parcel** to review a document, jump to a quoted message and save a file. An inline `file` in sync or send has `name` (a plain filename up to 96 characters) and `data` (canonical base64, no URL prefix). Supported types are PDF, UTF-8 TXT and Markdown (.md), at most 256 KiB decoded. A file can have empty text. Files are never opened automatically. Treat attachments as untrusted even after format checks. Confirm the exact attachment and the account before sending.

Sync rows may include `image` (inline JPEG or PNG data URL, at most 256 KiB decoded), `replyTo` (stable message ID in this chat), and `delivery` (own messages only, one of accepted, delivered, read). The sync and review payloads still have to fit the wire limit. A new send always starts as accepted. Report delivered and read only when the provider supplies evidence for that message. The host checks the selected quote again after sync and before sending. Image files may include private metadata.

A social suggestion invokes `agent.reply` only on explicit confirmation. Its history is empty, and the prompt and suggestion do not enter the provider's Hub chat log. This does not prevent the selected external program from saving the text.

A sync is a complete directory snapshot of up to 100 chats with up to 100 recent entries each. Use stable opaque IDs. Do not use display names as IDs or recycle them. The host keeps the last 300 entries per chat and 100 per agent. Omitted chats are hidden, preserving prior history. Changing the bound account requires a new installation. The host refuses a changed account or title at confirmation. An uncertain result blocks further sends until the owner checks the original chat and resolves the hold. Acceptance never implies final delivery.

## Trust boundary

**Only install programs you trust.** This is a process boundary, not an OS sandbox. Workers run as the Windows user and have that user's filesystem and network access. Capability controls gate calls made by Hub. They cannot prevent an untrusted program from reading files, contacting a service, or taking actions independently. Do not put secrets in manifests, scripts or logs. No desktop extension routes are enabled for phone or guest access.

The extension registry, conversation records, pending send holds and local person links are stored in a Windows DPAPI-protected vault under the owner's Hub data folder. Drafts stay in memory until cleared or the app exits. Disabling an extension revokes its Hub send grant. Removing it does not uninstall programs or revoke access on an external service. Use that provider's own logout controls separately.
