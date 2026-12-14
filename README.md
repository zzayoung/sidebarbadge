# SidebarBadge

**A click-through sidebar title overlay for ChatGPT and Codex on Windows.**

[Download for Windows x64](https://github.com/zzayoung/sidebarbadge/releases/latest) · [Project site](https://zzayoung.github.io/sidebarbadge/) · [简体中文](README.zh-CN.md)

![SidebarBadge preview with a WorkBuddy label, version line, and down arrow](docs/badge-preview.png)

SidebarBadge replaces the visible label of the ChatGPT / Codex mode button with a custom badge. It follows the button as the window moves and stays visible wherever the button area remains on screen, even if another app has focus. One click opens the original mode menu.

## Quick start

1. Download `SidebarBadge.exe` from [Releases](https://github.com/zzayoung/sidebarbadge/releases/latest) and run it.
2. Show the sidebar in the Windows desktop app. The badge appears over the mode button.
3. Use the tray icon to pause the badge, exit, or opt in to launch at Windows sign-in.

The built-in design shows `WorkBuddy` and `5.12.3` as decorative text. Its background uses a sample from the adjacent sidebar. To use your own image, save it as `cover.png` beside the executable and restart SidebarBadge. A transparent PNG lets the sampled background show through. The [sample badge](docs/workbuddy-badge.png) is available for editing.

## Compatibility

This release targets the Windows x64 desktop app distributed as the Microsoft Store package `OpenAI.Codex`. The mode button lookup covers English and Simplified Chinese accessibility labels. This release was verified on Store build `26.1209.5187.0` with the Simplified Chinese interface. Changes to the client's sidebar structure or accessibility labels can require an update.

SidebarBadge runs as a separate Windows process using UI Automation to locate the mode button and Win32 to position the overlay. The original client handles the mouse click. To uninstall, quit SidebarBadge from the tray and delete the portable executable. If you enabled the tray's sign-in option, turn it off first.

## Build from source

On Windows x64, use PowerShell and the 64-bit Windows .NET Framework compiler. The script builds to `dist\SidebarBadge.exe`.

```powershell
.\build.ps1
```

## License

[MIT](LICENSE). SidebarBadge is an independent customization utility. Product names identify the compatible app and the example badge.
