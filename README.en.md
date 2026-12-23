# Claude Usage Tray

[Tiếng Việt](README.md) · **English**

Shows how much of your Claude **5-hour session** and **weekly** limits you've used, right on the Windows taskbar: a small bar next to the system tray with an animated mascot, colors that change as you approach the limit, and seasonal decorations.

- Written in C# 5 (WinForms + GDI+) and built with the `csc.exe` that ships with .NET Framework 4.x. No Visual Studio or .NET SDK needed.
- Reads usage from the Claude Code sign-in on your PC, or from a claude.ai `sessionKey`.
- Your data stays on your PC, in `%APPDATA%\ClaudeUsageTray`.

> [!WARNING]
> This app relies on **internal, unofficial** Anthropic endpoints. If Anthropic changes them, the app may stop working until the code is updated. This is not an Anthropic product.

## Install

1. Download or clone the repo to a permanent folder, such as `C:\Tools\ClaudeUsageTray`. Windows starts the app from this path, so don't move or delete it later.
2. Double-click `build.cmd`. It builds `ClaudeUsageTray.exe` and starts it. (The script's own messages are in Vietnamese.)
3. On first run, the app turns on **Start with Windows**. You can turn it off in Settings → System.

Prefer not to build? Download the `.zip` from **Releases** when one is available, extract it, and run `ClaudeUsageTray.exe`.

**Language:** new installs follow your Windows language. To change it, open Settings → System → **Ngôn ngữ · Language**.

## Use

**Taskbar bar**

- The clock is your 5-hour session and the calendar is your week. Each ring fills as you use more.
- Colors go from the base color to yellow, orange, and red, by default at 50 / 75 / 90%. You get a notification at orange and another at red.
- **Left-click** opens the popup. **Right-click** opens settings.
- **Drag the middle** to move the bar. **Drag an edge**, or hold Ctrl and scroll, to resize it.
- The bar hides when an app is full screen.
- Every few minutes, the mascot hops off for a walk along the taskbar. Clicks pass through it. Click the paw prints on the bar to call it back.

**Popup**

- Shows both limits, when they reset, and the time left. Press F5 to refresh and Esc to close.
- **CPU** and **GPU** cards show temperatures with a live graph while the popup is open. Click a card for a larger graph of up to 5 minutes, with the lowest and highest values.
  - CPU: read through the ASUS ATKACPI driver on ASUS laptops (read-only). Other PCs use the general Windows thermal zone, and the card is labeled **System**.
  - GPU: read from the GPU driver through Windows.
  - If no reading is available, the card shows "—".

**Settings**

| Section | What's there |
| --- | --- |
| Display | Taskbar bar, tray icons, reset position and size |
| Mascot | Turn the mascot and its walks on or off, pick one of 5, preview reactions |
| Decorations | Automatic by date, off, or a theme you choose |
| Effects | Animations, the Claude Code activity dot, the limit reset effect |
| Color levels | 4 presets with a live preview |
| Data | Update interval, data source, token refresh, sessionKey |
| System | Language, start with Windows, diagnostics, exit |

## Data sources

**Claude Code (recommended).** If you're signed in to Claude Code, the app reads the token in `%USERPROFILE%\.claude\.credentials.json`. When the token expires, the app refreshes it and saves the new one to the same file. You can turn this off in Settings → Data.

**claude.ai.** Go to Settings → Data → **Enter…** and paste your `sessionKey`. To find it, open claude.ai in Chrome or Edge → F12 → Application → Cookies → `https://claude.ai` → `sessionKey`. The key is encrypted with DPAPI and stored only on your PC.

> [!CAUTION]
> A `sessionKey` works like your password. Don't share it, and don't commit `config.json`.

The usage endpoint has a strict rate limit, so the app updates every 10 minutes by default (5 at minimum). After an HTTP 429 it waits longer between tries and keeps showing the last numbers.

## Develop

- Run `build.cmd` to build and start the app, or `build.cmd /ci` to build only. Code must stay within C# 5 syntax.
- Interface text is written in Vietnamese as `L.T("…")`, with English translations in `src\Lang.cs`.
- The [Vietnamese README](README.md) covers the folder structure, mascot images, and release steps in more detail.

## Uninstall

Settings → System → turn off **Start with Windows** → **Exit**. Then delete the app folder and `%APPDATA%\ClaudeUsageTray`.
