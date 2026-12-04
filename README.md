# Self Coverflow · 唱片架

[简体中文](README.zh-CN.md) · [Releases](https://github.com/Flapflops3/Self-Coverflow/releases)

Self Coverflow is a white **Cover Flow desktop album widget**. On Windows and macOS, flip through your Apple Music library and double-click a cover to play the album. Pin the shelf above your workspace or stretch it across a second monitor. The **Linux preview** builds a shelf from albums you play in a local MPRIS player such as VLC.

**Beta 7 · Mini shelf.** Dock Classic at the bottom of your desktop and pull the top handle down. The frame meets the cover and folds into a compact player. Slide it along the bottom edge, tap the rail for lyrics where supported, or pull the three dots up to restore Classic.

![English Self Coverflow showing nine demo album jackets with Tidal Forms centered](docs/images/shelf-en.png)

## Local MP3 / FLAC player · Preview 1

Play your own music directly from the shelf. Choose **Add files…** at the top left, or **Add a folder…** in the menu to include its subfolders. Double-click a cover to play the album. The arrows move between tracks on that album. The shelf remembers the selected paths and scans them again at launch. Albums without embedded artwork get a music-note cover. Untagged files use the folder name as the album. This edition installs alongside the desktop-player integration and has its own library. Local lyrics are not supported in this preview.

| Platform | Language | GitHub download | Quark mirror | Access code |
| --- | --- | --- | --- | --- |
| Windows x64 | 简体中文 | [Download](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-local.1/Self-Coverflow-Local-Windows-x64-zh-Setup.exe) | [Quark](https://pan.quark.cn/s/33acceb9b058) | `a9L6` |
| Windows x64 | English | [Download](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-local.1/Self-Coverflow-Local-Windows-x64-en-Setup.exe) | [Quark](https://pan.quark.cn/s/a4e621403d88) | `Xsj6` |
| Debian / Ubuntu | 简体中文 | [Download](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-local.1/Self-Coverflow-Local-Linux-zh.deb) | [Quark](https://pan.quark.cn/s/8cf2b2484442) | `2kVj` |
| Debian / Ubuntu | English | [Download](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-local.1/Self-Coverflow-Local-Linux-en.deb) | [Quark](https://pan.quark.cn/s/96a5cee26aaa) | `jDkd` |

## Local music sources

With multiple supported players running, use the player button beside the pin to see the running apps and switch control. Your selection is remembered. For the three new sources, play a track in the desktop app first. The shelf follows the current album and keeps up to 16 album covers per source in memory for this session. The transport buttons control that player’s queue when it exposes the corresponding commands. Personal cloud libraries, starting a previously heard album and synchronized lyrics are available only through the Apple Music integration in this build.

Windows uses the player's system media controls. If KuGou is missing, enable system playback controls in KuGou settings. On Mac, make the selected player the system Now Playing app. The universal installer includes mediaremote-adapter 0.9.0. Neither platform needs a developer ID for local playback.

## Linux preview

[Download the Linux preview for Debian and Ubuntu (English and Simplified Chinese)](https://github.com/Flapflops3/Self-Coverflow/releases/tag/v1.0.0-beta.7)

On a Debian-family desktop with GTK 3 and WebKitGTK 4.1, install the English or Chinese package from the directory containing it, for example `sudo apt install ./Self-Coverflow-Linux-en.deb`. Launch **Self Coverflow** from the applications menu and start playback in an MPRIS player such as VLC. Each player has its own shelf of up to 16 recently heard albums. Search those covers, switch between running players, and control their queues. Repeat modes follow the player's queue and track settings. The pin depends on the window manager. Cloud library import and synchronized lyrics are unavailable in the Linux preview.

To build both editions from this branch, install `dpkg`, `python3-gi` and `gir1.2-gdkpixbuf-2.0`, then run `/usr/bin/python3 linux/build.py`. The packages are written to `dist/`. With the packages installed, the playback test uses VLC, FFmpeg, D-Bus and Xvfb: run `GDK_BACKEND=x11 dbus-run-session -- xvfb-run -a /usr/bin/python3 linux/test_playback.py en` and repeat with `zh`.

## Download (Beta 7)

Choose your system and language. English and Simplified Chinese are separate applications.

| System | English | 简体中文 |
| --- | --- | --- |
| Windows x64 | [Download for Windows · EN](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-Windows-x64-en-Setup.exe) | [下载 Windows 中文版](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-Windows-x64-zh-Setup.exe) |
| macOS 13+ · Apple silicon and Intel | [Download for Mac · EN](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-macOS-universal-en.pkg) | [下载 Mac 中文版](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-macOS-universal-zh.pkg) |
| Debian / Ubuntu · **Linux preview** | [Linux preview · EN (.deb)](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-Linux-en.deb) | [Linux 中文预览版 (.deb)](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.7/Self-Coverflow-Linux-zh.deb) |

**Windows 10 22H2 / Windows 11 (x64).** Run the downloaded `Setup.exe`. The wizard checks Apple Music and WebView2, opens the Microsoft Store if you need Music, and installs Microsoft's WebView2 Runtime if missing. You can choose a desktop shortcut and start-with-Music option. Open the installed edition from the Start menu. This beta installer is unsigned.

**Mac.** Open the downloaded `.pkg` and follow the system Installer. Launch the app from Applications, then allow it to control Music. Review permissions in System Settings → Privacy & Security → Automation. The beta package is unsigned, the app is ad-hoc signed, and Apple has not notarized it. [Apple’s guide to opening a trusted app](https://support.apple.com/guide/mac-help/mh40616/mac)

**Linux preview.** In the download folder, run `sudo apt install ./Self-Coverflow-Linux-en.deb` for the English edition. Open Self Coverflow and play a track in VLC to see its cover. The preview supports playback controls and recently played albums. Apple Music cloud library sync and synchronized lyrics are unavailable.

![Windows installation wizard with original record sleeves and English setup guidance](docs/images/setup-en.png)

**First Apple Music playback check (Windows and macOS).** Open Music, sign in and confirm you can play a track directly. In Self Coverflow, choose All Albums, double-click a record, and check the current song beneath the playback controls. Use **••• → Refresh library** after your first sync.

## Browse and play on Windows and macOS

![Search for Solar Hours, press Enter and watch its cover move to the center](docs/images/search.gif)

| Gesture | Result |
| --- | --- |
| Scroll or drag horizontally | Browse the covers. After ordinary browsing, the shelf rolls back to the playing album. |
| Click the magnifying glass, type, press Enter | Search album titles and artists. The result stays centered while you decide what to play. |
| Previous / Next | Play the previous or next track on the current album. |
| Repeat button beside Next | Cycle through repeat off → album repeat → repeat one → off. On Mac, album repeat uses a reusable Self Coverflow playlist in Music. |
| Double-click a cover | Start that album in the local Music app. |
| Drag a cover upward and release | Center the cover, request playback and open the lyrics panel. |
| Click the pin or open **•••** | Pin the shelf, choose Classic / Half / Full width, or turn off Simulation Effects. All widths keep the same height. |

**Lyrics vary by platform.** Windows follows lyrics exposed by the Apple Music client. macOS reads the track’s lyrics field in Music. Timestamped LRC lines support highlighting and click-to-seek. Some streaming tracks expose their synchronized lyrics only inside Music.

Self Coverflow reads library data locally. macOS caches artwork on this Mac. Playback uses your existing Music account. The screenshots use original demonstration artwork. Self Coverflow is an independent project.

## Build

Windows sources and WebView2 notices are under `windows/`. Build both setup programs with `tools/build-windows-installer.ps1 -ISCC "path/to/ISCC.exe"` and Inno Setup 6.6.1. macOS uses AppKit, WebKit and Music automation. On a Mac with Xcode command-line tools, run `bash mac/build.sh` to build both universal apps and their native installer packages. Output is under `dist/`.

The disc effect is adapted from “CD drive spin” by 607freesound, released under CC0. [Original recording](https://freesound.org/people/607freesound/sounds/550459/)

