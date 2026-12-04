# 唱片架 · Self Coverflow

[English](README.md) · [版本发布](https://github.com/Flapflops3/Self-Coverflow/releases)

唱片架是一个白色的 **Cover Flow 桌面插件**。在 Windows 和 macOS 上，可以翻看 Apple Music 资料库，双击封面播放专辑，也可以把唱片架置顶或铺满副屏。**Linux 预览版**会把你在 VLC 等支持 MPRIS 的本地播放器里听过的专辑陈列在架上。

**Beta 7 · 迷你唱片架。** 把 Classic 贴到桌面底边，向下拉顶部横线。边框碰到封面后，唱片架收成贴边的播放条。沿底边拖动可以换位置，点控制栏展开歌词，上拉三个点回到 Classic。同步歌词需要播放器提供相应支持。

![中文版唱片架界面，当前专辑居中，两侧唱片按透视排列](docs/images/shelf-zh.png)

## 本地 MP3 / FLAC 播放器 · 预览版 1

把自己的音乐文件放上唱片架。点击左上角「添加文件」选择 MP3 或 FLAC，也可以在右上角更多菜单中选择「添加文件夹」，连同子文件夹一起导入。双击封面即可播放，左右键切换同一张专辑里的歌曲。唱片架会记住文件位置，下次启动时重新扫描。没有内嵌封面的专辑会显示音符，没有专辑标签时使用文件夹名。这是独立安装的本地文件版，可与播放器联动版共存；此预览版尚未提供本地歌词。

| 平台 | 语言 | GitHub 直链 | 夸克网盘 | 提取码 |
| --- | --- | --- | --- | --- |
| Windows x64 | 简体中文 | [下载](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-local.1/Self-Coverflow-Local-Windows-x64-zh-Setup.exe) | [夸克下载](https://pan.quark.cn/s/33acceb9b058) | `a9L6` |
| Windows x64 | English | [下载](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-local.1/Self-Coverflow-Local-Windows-x64-en-Setup.exe) | [夸克下载](https://pan.quark.cn/s/a4e621403d88) | `Xsj6` |
| Debian / Ubuntu | 简体中文 | [下载](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-local.1/Self-Coverflow-Local-Linux-zh.deb) | [夸克下载](https://pan.quark.cn/s/8cf2b2484442) | `2kVj` |
| Debian / Ubuntu | English | [下载](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-local.1/Self-Coverflow-Local-Linux-en.deb) | [夸克下载](https://pan.quark.cn/s/96a5cee26aaa) | `jDkd` |

## 本地音乐来源

同时运行多个播放器时，点击图钉旁的播放器按钮，即可从正在运行的应用中选择控制对象。唱片架会记住你的选择。在 QQ 音乐、酷狗音乐或 Spotify 桌面客户端先播放一首歌，唱片架会跟随当前封面，并在本次运行中为每个来源保留最近遇到的 16 张专辑，供翻看和搜索。播放、暂停、上下首和循环由客户端报告的能力决定。当前测试版的账号收藏、点播历史专辑和同步歌词仍由 Apple Music 提供。

Windows 通过系统媒体控件连接。酷狗需要在「设置 → 常规设置 → 播放」中开启系统播放控件。Mac 请让所选播放器成为系统「正在播放」来源，安装包已包含 mediaremote-adapter 0.9.0。本地联动无需开发者凭据。

## Linux 预览版

[下载 Debian / Ubuntu 预览版（中文和英文独立安装包）](https://github.com/Flapflops3/Self-Coverflow/releases/tag/v1.0.0-beta.7)

支持提供 GTK 3 和 WebKitGTK 4.1 的 Debian 系桌面。从安装包所在目录运行 `sudo apt install ./Self-Coverflow-Linux-zh.deb`，从应用菜单打开「唱片架（中文版）」，再用 VLC 等支持 MPRIS 的播放器播放一首歌。唱片架会为每个播放器保留本次运行中最近听过的 16 张专辑，可搜索封面、切换播放器并控制队列。循环键控制队列循环和单曲循环，置顶效果由窗口管理器决定。Linux 预览版暂不支持导入云端收藏或显示同步歌词。

在此分支安装 `dpkg`、`python3-gi`、`gir1.2-gdkpixbuf-2.0` 后，运行 `/usr/bin/python3 linux/build.py`，中英文独立安装包会生成在 `dist/`。安装后可使用 VLC、FFmpeg、D-Bus 和 Xvfb 进行播放测试。运行 `GDK_BACKEND=x11 dbus-run-session -- xvfb-run -a /usr/bin/python3 linux/test_playback.py zh`，英文版将最后一个参数换为 `en`。

## 下载（Beta 7）

中文和英文分别打包，按系统选择即可。

| 系统 | 简体中文 | English |
| --- | --- | --- |
| Windows x64 | [下载 Windows 中文版](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-Windows-x64-zh-Setup.exe) | [Windows 英文版](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-Windows-x64-en-Setup.exe) |
| macOS 13 或更新版本，支持 Apple 芯片及 Intel | [下载 Mac 中文版](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-macOS-universal-zh.pkg) | [Mac 英文版](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-macOS-universal-en.pkg) |
| Debian / Ubuntu · **Linux 预览版** | [下载 Linux 中文预览版 (.deb)](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-Linux-zh.deb) | [Linux 英文预览版 (.deb)](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-Linux-en.deb) |

**Windows 10 22H2 / Windows 11（x64）。** 双击下载的 `Setup.exe`。向导会检查 Apple Music 和 WebView2，提供微软商店入口，并在缺少 WebView2 时联网安装微软官方运行时。可选桌面快捷方式、随 Apple Music 启动。完成后在开始菜单找到对应语言的 Self Coverflow。此测试版 Windows 安装程序未签名。

**Mac 用户**双击下载的 `.pkg`，跟随系统安装器完成安装。从「应用程序」打开 Self Coverflow，首次启动时允许它控制「音乐」。授权可在「系统设置 → 隐私与安全性 → 自动化」查看。此测试版安装包未签名，应用采用临时签名，未经 Apple 公证。[Apple 关于打开可信应用的说明](https://support.apple.com/zh-cn/guide/mac-help/mh40616/mac)

**Linux 预览版。** 在下载目录运行 `sudo apt install ./Self-Coverflow-Linux-zh.deb` 安装中文版。打开唱片架，在 VLC 中播放一首歌，封面就会出现在架上。预览版支持播放控制和最近播放的专辑，暂不支持 Apple Music 云端资料库同步和逐行歌词。

![Windows 图形安装向导，左侧为演示唱片，右侧为欢迎与安装说明](docs/images/setup-en.png)

**Windows 和 macOS 首次试播。** 先在 Apple Music 中登录并确认可以播放，再到唱片架切换「全部专辑」，双击一张封面。底部应显示正在播放的曲名。首次同步完成后，可在「•••」中点「刷新资料库」。

## Windows 和 macOS 操作指南

![搜索专辑后按回车，唱片架把结果滚到中央](docs/images/search.gif)

| 操作 | 效果 |
| --- | --- |
| 滚轮或横向拖动 | 翻看专辑，停一会儿后滚回当前正在播放的唱片 |
| 点放大镜，输入专辑或艺人，按回车 | 结果滚到中央并停住，可以从容双击播放 |
| 上一首 / 下一首 | 在当前专辑内切歌。 |
| 下一首右边的循环键 | 按「不循环 → 专辑循环 → 单曲循环 → 不循环」切换。在 Mac 上，专辑循环会在「音乐」中创建可复用的专辑播放列表。 |
| 双击封面 | 通过本机 Apple Music 开始播放 |
| 上滑封面并松手 | 选中这张唱片，后台请求播放并展开歌词 |
| 点图钉或右上角「•••」 | 置顶、切换三档宽度或开关仿真音效。调宽时高度固定 |

**歌词能力因平台而异。** Windows 跟随 Apple Music 客户端提供的歌词。Mac 读取曲目自带的歌词，有 LRC 时间戳时支持逐行高亮、点击跳转。一些流媒体歌曲的同步歌词只能在「音乐」App 内查看。

唱片架在本机读取资料库，使用现有 Apple Music 账号播放。Mac 会在本机缓存封面。上图使用专门制作的演示唱片。本项目由独立开发者维护。

## 构建

Windows 使用 Inno Setup 6.6.1，运行 `tools/build-windows-installer.ps1 -ISCC "ISCC.exe 的路径"` 生成两个安装程序。在装有 Xcode 命令行工具的 Mac 上运行 `bash mac/build.sh` 可生成两款通用应用及其原生安装包。输出位于 `dist/`。

仿真读盘声改编自 607freesound 发布的 CC0 录音。[原始声音](https://freesound.org/people/607freesound/sounds/550459/)

