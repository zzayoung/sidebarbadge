# SidebarBadge

**Click-through title badges and taskbar icon covers for Windows.**

[Download for Windows x64](https://github.com/zzayoung/sidebarbadge/releases/latest) · [Project site](https://zzayoung.github.io/sidebarbadge/) · [简体中文](README.zh-CN.md)

![SidebarBadge preview with a WorkBuddy label, version line, and down arrow](docs/badge-preview.png)

SidebarBadge adds a custom title over ChatGPT / Codex and Google Gemini. It follows the window as it moves and stays visible wherever the title remains on screen. Clicking the ChatGPT badge opens the native mode menu. On Gemini the badge follows the sidebar link and covers the separate title text with the current background color. If the sidebar is collapsed, the badge moves to the window caption.

The Windows taskbar shows yellow folders with **C** for ChatGPT / Codex, **G** for Gemini, and **A** for Antigravity. The original taskbar buttons handle clicks and right-clicks.

## Quick start

1. Download `SidebarBadge.exe` from [Releases](https://github.com/zzayoung/sidebarbadge/releases/latest) and run it.
2. Open ChatGPT / Codex or Gemini. Showing the ChatGPT sidebar reveals its title badge. Supported taskbar buttons receive the folder covers automatically.
3. Use the tray icon to pause the badge, exit, or opt in to launch at Windows sign-in.

The built-in design shows `WorkBuddy` and `5.12.3` as decorative text. Its background uses a sample from the adjacent sidebar. To use your own image, save it as `cover.png` beside the executable and restart SidebarBadge. A transparent PNG lets the sampled background show through. The [sample badge](docs/workbuddy-badge.png) is available for editing.

## Compatibility

This release targets Windows 11 x64. It was tested with ChatGPT Store build `26.1212.4238.0` (`OpenAI.Codex`), the local Google Gemini desktop app `1.27.4`, and the standard Antigravity taskbar button. The ChatGPT lookup supports English and Simplified Chinese accessibility labels. Changes to the app layouts or Windows taskbar accessibility identifiers can require an update.

SidebarBadge runs as a separate Windows process using UI Automation to locate the mode button and Win32 to position the overlay. The original client handles the mouse click. To uninstall, quit SidebarBadge from the tray and delete the portable executable. If you enabled the tray's sign-in option, turn it off first.

## Build from source

On Windows x64, use PowerShell and the 64-bit Windows .NET Framework compiler. The script builds to `dist\SidebarBadge.exe`.

```powershell
.\build.ps1
```

## License

[MIT](LICENSE). SidebarBadge is an independent customization utility. Product names identify the compatible app and the example badge.
