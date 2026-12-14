# SidebarBadge

**给 Windows 版 ChatGPT 和 Codex 的侧栏模式按钮换一张可点击的标题贴图。**

[下载 Windows x64 版](https://github.com/zzayoung/sidebarbadge/releases/latest) · [项目主页](https://zzayoung.github.io/sidebarbadge/) · [English](README.md)

![侧栏贴图示例，上方是 WorkBuddy，下方是版本字样](docs/badge-preview.png)

浮层跟随模式按钮移动。切换到其他程序后，只要 ChatGPT 左上角仍然露在屏幕上，贴图就继续显示。点一下贴图即可打开客户端原来的 ChatGPT / Codex 切换菜单。

## 使用方法

1. 在 [GitHub Releases](https://github.com/zzayoung/sidebarbadge/releases/latest) 下载并运行 `SidebarBadge.exe`。
2. 打开客户端侧栏。贴图会盖住模式按钮的原始标题。
3. 在 Windows 系统托盘里可以暂停、退出或开启登录时启动。

默认样式显示 `WorkBuddy` 和装饰性版本字样 `5.12.3`，背景取自客户端侧栏。要换图，把自己的 PNG 命名为 `cover.png`，放在程序旁边，再重启小工具。透明 PNG 可以保留侧栏底色，也可以直接编辑[示例素材](docs/workbuddy-badge.png)。

## 兼容性与源码

面向 Windows x64 上的微软商店版 ChatGPT / Codex，应用包名为 `OpenAI.Codex`。模式按钮定位覆盖简体中文和英语，本次实测客户端为 `26.1209.5187.0` 简体中文版。客户端升级后如果变更侧栏结构或无障碍标签，小工具可能需要更新。

程序通过 Windows UI Automation 定位，使用 Win32 绘制浮层，点击由桌面客户端的原控件处理。退出托盘程序后即可删除便携版文件。若曾开启登录时启动，可以先在托盘关闭该选项。

在 Windows x64 的 PowerShell 中运行 `.\build.ps1`，使用系统的 64 位 .NET Framework 编译器生成 `dist\SidebarBadge.exe`。源码按 [MIT](LICENSE) 许可公开。
