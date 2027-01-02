# Security policy

[繁體中文](#安全回報)

## Report a vulnerability

Please [report it privately](https://github.com/Ryan529616/NovaHub/security/advisories/new) instead of opening a public issue. You need a GitHub account. Only you and the maintainers can see the report until an advisory is published.

Include the NovaHub version, your Windows version, the steps to reproduce it and what someone could do with it. Use made-up messages and names. Leave out real messages, contact photos, passwords, tokens, sign-in profiles and databases. Read log files before attaching them.

There is no guaranteed response time and no bug bounty.

## Supported versions

Only the [latest release](https://github.com/Ryan529616/NovaHub/releases/latest) gets security fixes. Please check that the problem still happens there.

## Good things to report

- A website or another device can read data from NovaHub or control it without permission.
- A phone or guest can see or do more than you allowed.
- The updater accepts a file that does not match the GitHub release.
- Saved social previews, drafts or sign-in data are stored or sent somewhere they should not be.
- An extension is installed or updated without the review step.

## Known limits

These are described in the [README](README.md) and do not need a private report:

- The installer has no Windows code signature. You can [verify the build](docs/guide.md#verify-the-windows-build) instead.
- Ordinary chat history is kept in an unencrypted SQLite database on your PC.
- Extensions are not sandboxed. They run with your Windows user privileges.
- NovaHub cannot protect its data from other software that already runs under your Windows account.

For problems in LINE, Instagram, Messenger, Threads or an AI provider, contact that company.

---

## 安全回報

發現安全漏洞時，請用 GitHub 的[私下回報](https://github.com/Ryan529616/NovaHub/security/advisories/new)，不要開公開的 Issue。你需要有 GitHub 帳號。在公告發布之前，只有你和維護者看得到內容。

請寫下 NovaHub 版本、Windows 版本、重現步驟，以及別人能利用它做什麼。訊息和名字請用虛構的，不要附上真實訊息、聯絡人照片、密碼、權杖、登入目錄或資料庫。附上記錄檔之前，請先自己看過一遍。

這裡不保證回覆時間，也沒有獎金。

**支援的版本**：只有[最新版](https://github.com/Ryan529616/NovaHub/releases/latest)會收到安全修正，請先確認問題在最新版仍會發生。

**適合回報的問題**

- 網站或其他裝置未經允許就能讀取 NovaHub 的資料，或操作 NovaHub。
- 手機或訪客能看到或做到的事，超過你允許的範圍。
- 更新程式接受了和 GitHub 發布內容不符的檔案。
- 社群來訊預覽、草稿或登入資料被存到或傳到不該去的地方。
- 擴充功能沒有經過檢視步驟就被安裝或更新。

**已知限制**（README 已說明，不需要私下回報）

- 安裝檔沒有 Windows 程式碼簽章，可以改用 [GitHub 的建置來源證明](docs/guide.md#verify-the-windows-build)核對。
- 一般聊天紀錄存在你電腦上未加密的 SQLite 資料庫。
- 擴充功能沒有沙盒，會以你的 Windows 使用者權限執行。
- 已經在你的 Windows 帳號下執行的其他軟體，NovaHub 無法防止它們讀取資料。

LINE、Instagram、Messenger、Threads 或 AI 服務本身的問題，請向該公司回報。
