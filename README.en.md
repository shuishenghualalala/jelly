<p align="center">
  <img src="assets/jelly.png" width="76" alt="Jelly Logo" />
</p>

<h1 align="center">Jelly</h1>

<p align="center">
  A lightweight, distraction-free Windows desktop floating assistant — macOS-style File Tags, instant Snip & Pin, App Launcher, and Drop Inbox.
</p>

<p align="center">
  <a href="README.md">简体中文</a> · <strong>English</strong>
</p>

---

## Highlights

### 1. macOS-Style File Tags (Integrated with Windows Explorer)

Organize local files and folders with colored tag dots just like macOS Finder:

- **Unified Tag Manager**: Create custom colored tags, assign multiple tags per item, and filter or search tagged files in one place.
- **Explorer Integration**: Adds a **Tags** entry to Explorer's left navigation pane, a **Jelly Tags** context menu (`Show more options` / `Shift+Right-click` on Windows 11), and batch tagging via **Send To**.
- **Colorized Folder Icons**: Tagged folders automatically display colored badge dots or tinted folder icons, and cleanly restore their original icons when untagged or uninstalled.

<p align="center">
  <img src="assets/preview-tags.png" width="780" alt="Jelly File Tags Manager and Quick Tag Popup" />
</p>
<p align="center">
  <img src="assets/preview-explorer-tags.png" width="780" alt="Windows File Explorer Tags Sidebar, Colorized Folders, and Context Menu" />
</p>

---

### 2. Fast Region Screenshot, Annotation & Desktop Pin

Double-click the floating ball or press `Alt+A` to capture cleanly (Jelly automatically hides its own windows first), with full multi-monitor & mixed-DPI (`PerMonitorV2`) accuracy:

- **Built-in Annotations**: Add **Text (`T`)**, **Rectangle (`□`)**, or **Arrow (`↗`)** annotations and undo (`Ctrl+Z`) directly inside the selection.
- **Copy, Save, or Pin**: Press `Enter` or double-click to copy to the clipboard and save as PNG, or click **Pin** (`钉在桌面`) to keep multiple resizable, draggable screenshots floating on top.

<p align="center">
  <img src="assets/preview-screenshot.png" width="760" alt="Jelly Screenshot Selection and Annotation Toolbar" />
</p>

---

### 3. Floating Ball Utilities (Launcher, Drop Inbox & Settings)

- **Quiet Desktop Companion**: Fades to 40% opacity when idle, snaps smoothly to screen edges, and accepts dropped files/folders directly into your Inbox folder.
- **Instant App Launcher**: Click the ball or press `Alt+J` to search Start Menu shortcuts and UWP/Store apps, or pin portable `.exe` tools right from the panel or Settings.
- **Clean Preferences UI**: Configure autostart, ball size, storage folders, Explorer tag integration, and pinned apps in a macOS-inspired settings window.

<p align="center">
  <img src="assets/preview-launcher.png" width="405" alt="Jelly Floating Ball, Drop Inbox Toast, and Launcher Sidebar" />
  <img src="assets/preview-settings.png" width="435" alt="Jelly Settings Window" />
</p>

---

## Quick Controls

| Action                        | Behavior                                              |
| ----------------------------- | ----------------------------------------------------- |
| Single-click Ball / `Alt+J` | Toggle launcher sidebar                               |
| Double-click Ball / `Alt+A` | Region screenshot (with annotations & desktop pin)    |
| Drop files onto Ball          | Move into Inbox (`Documents\JellyInbox` by default) |
| Right-click Ball / Tray       | Open File Tags, Settings, Autostart, or Exit          |

---

## Install & Build

Supports **Windows 10 (2004+) / Windows 11 x64** — download from [Releases](https://github.com/shuishenghualalala/jelly/releases/latest) or directly below:

- **Standalone Portable (recommended)**: [Jelly-v0.2.0-win-x64-standalone.zip](https://github.com/shuishenghualalala/jelly/releases/download/v0.2.0/Jelly-v0.2.0-win-x64-standalone.zip) (~69 MB) — Zero dependencies; unzip and double-click `Jelly.exe`, or run `安装.cmd` to set up shortcuts and autostart.
- **Lite**: [Jelly-v0.2.0-win-x64-lite.zip](https://github.com/shuishenghualalala/jelly/releases/download/v0.2.0/Jelly-v0.2.0-win-x64-lite.zip) (~6.3 MB) — Requires [.NET 8+ Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (`安装.cmd` detects it automatically).
- **Uninstall**: Run `卸载.cmd` to cleanly remove shortcuts, autostart, and Explorer tag registrations (folder icons are automatically restored).

**Build release packages from source:**

```powershell
.\scripts\build-release.ps1
```

---

## TODO

- [ ] **Screenshot OCR**: Extract text directly from captured regions and copy it to the clipboard (powered by Windows built-in `Windows.Media.Ocr`, zero third-party dependencies).
- [ ] **Browser Extension — Jelly Markdown Copy (`extension/`, not yet released)**: Copy web selections (such as AI chat responses) as clean Markdown with LaTeX formulas, GFM tables, fenced code blocks, and embedded images. The `extension/` directory currently holds an early experimental prototype only.

---

## License

[MIT](LICENSE)
