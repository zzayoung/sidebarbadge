# SidebarBadge

**给 Windows 版 ChatGPT、Codex 和 Gemini 加上可点击的标题贴图，并自定义任务栏图标。**

[下载 Windows x64 版](https://github.com/zzayoung/sidebarbadge/releases/latest) · [项目主页](https://zzayoung.github.io/sidebarbadge/) · [English](README.md)

![侧栏贴图示例，上方是 WorkBuddy，下方是版本字样](docs/badge-preview.png)

浮层随窗口移动，失去焦点后仍留在可见的标题位置。点 ChatGPT 贴图即可打开原来的 ChatGPT / Codex 切换菜单。Gemini 展开侧栏时覆盖左上角链接，并用标题栏的背景色遮住单独的 Gemini 字样。收起侧栏时，贴图移到窗口标题栏。

任务栏按钮使用黄色文件夹遮罩，右下角的 **C、G、A** 分别代表 ChatGPT / Codex、Gemini 和 Antigravity。单击和右键由 Windows 原任务栏按钮处理。

## 使用方法

1. 在 [GitHub Releases](https://github.com/zzayoung/sidebarbadge/releases/latest) 下载 Windows ZIP，解压后运行 `SidebarBadge.exe`。
2. 打开 ChatGPT / Codex 或 Gemini。展开 ChatGPT 侧栏即可看到标题贴图，支持的任务栏按钮会自动显示文件夹。
3. 点击 SidebarBadge 的任务栏图标打开设置。点 × 后，设置窗口和对应的任务栏按钮会消失，程序继续在系统托盘运行。通过托盘菜单可以重新打开设置、暂停、退出或开启登录时启动。

在设置中开启「隐藏无影启动器任务栏图标」，即可自动隐藏联通云桌面（无影版）的红色启动器按钮。如果已经固定过该图标，请在 Windows 任务栏上取消固定一次。云桌面会话继续运行。关闭开关、暂停或退出 SidebarBadge 后，仍在运行的启动器按钮会恢复显示。

默认样式显示 `WorkBuddy` 和装饰性版本字样 `5.12.3`，背景取自客户端侧栏。要换图，把自己的 PNG 命名为 `cover.png`，放在程序旁边，再重启小工具。透明 PNG 可以保留侧栏底色，也可以直接编辑[示例素材](docs/workbuddy-badge.png)。

## 兼容性与源码

面向 Windows 11 x64。本次实测了微软商店版 ChatGPT / Codex `26.1212.4238.0`、本地安装的 Gemini `1.27.4` 和 Antigravity 的标准任务栏按钮。ChatGPT 定位覆盖简体中文和英语。客户端侧栏或 Windows 任务栏控件的无障碍标识发生变化时，小工具可能需要更新。

程序通过 Windows UI Automation 定位，使用 Win32 绘制浮层，点击由桌面客户端的原控件处理。退出托盘程序后即可删除便携版文件。若曾开启登录时启动，可以先在托盘关闭该选项。

在 Windows x64 的 PowerShell 中运行 `.\build.ps1`，使用系统的 64 位 .NET Framework 编译器生成 `dist\SidebarBadge.exe`。源码按 [MIT](LICENSE) 许可公开。
