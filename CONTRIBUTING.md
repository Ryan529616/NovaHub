# Contributing

Bug reports and ideas are welcome as [issues](https://github.com/Ryan529616/NovaHub/issues/new/choose), in English or 中文. Use made-up messages. Report security problems [privately](SECURITY.md).

## Where things are

| Folder | What is in it |
| --- | --- |
| `web/` | The pages, in Vue. `web/site/` is the public website with the browser demo. |
| `service/` | The local web service, in Python. `server.py` starts it. |
| `HubDesktop/` | The Windows app: window, tray, notifications, social inboxes and updates, in C#. |
| `NativeHistory/`, `LineReader/`, `DotBackground/`, `DotBridge/` | Helper programs that the desktop app starts |
| `extensions/` | Sample extensions and the [SDK guide](extensions/README.md) |
| `tests/` | Tests for the pages and the service. The desktop app's tests are in `HubDesktop/SocialNotificationsTest.cs`. |
| `installer/` | Packaging and the CI script |

The installed program has the `service/` files beside `HubDesktop`. Keep that layout: the updater in every released version checks for it.

## Change a page

This works on any system with Node.js.

```sh
npm ci
npm run site      # the website and its demo, in site-dist/
npm run build     # the program's own pages, in dist/ and guest-dist/
npm test
```

## Run and test the service

You need Windows and Python 3.14. Build the pages first.

```powershell
python -m pip install pytest -r requirements.txt
python service/server.py      # http://127.0.0.1:8780
python -m pytest tests
```

The social inbox needs the desktop app.

## Build the installer

You also need Go, the .NET Framework 4.8 developer tools, Windows SDK 10.0.22621, the NuGet package `Microsoft.Web.WebView2` 1.0.3719.77 and Inno Setup 6.

```powershell
git clone https://github.com/beeper/line ..\line
git -C ..\line checkout 0b3e569368023ea1e27dedc1f5943fef7ac72323
.\LineReader\build.ps1 -Upstream ..\line
python installer\pack.py
```

The result is in `out`. After replacing `LineReader.exe`, put its new SHA-256 in `HubDesktop\LineTiming.cs`. The desktop app only runs the one it knows.

[GitHub Actions](.github/workflows/windows.yml) runs all of this for pull requests and `build/**` branches.

## Release

1. Set the same version in `service/server.py`, `package.json` and `package-lock.json`.
2. Push a `vX.Y.Z` tag. Actions builds the installer and attests it.
3. Publish `NovaHub-X.Y.Z-setup.exe` and `SHA256SUMS.txt` on the matching release and mark it Latest. The updater skips drafts and prereleases.
