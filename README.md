# Self Coverflow

[简体中文](README.zh-CN.md) · [Beta 8 release notes](https://github.com/Flapflops3/Self-Coverflow/releases/tag/v1.0.0-beta.8) · [All releases](https://github.com/Flapflops3/Self-Coverflow/releases)

Browse albums by their covers, double-click one to play it and pull up the lyrics without leaving your desktop

![Self Coverflow with Tidal Forms at the centre of the shelf](docs/images/shelf-en.png)

## Download Beta 8

Pick your operating system and interface language, then extract the ZIP. Each download includes the player installer, an interactive guide and two printable PDFs

| Desktop | Chinese | English | Installer |
| --- | --- | --- | --- |
| Windows 11 · x64 | [简体中文](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Windows-x64-zh-CN.zip) | [English](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Windows-x64-en.zip) | EXE |
| Windows 10 · x64 | [简体中文](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Beta8-Windows10-x64-zh-CN.zip) | [English](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Beta8-Windows10-x64-en.zip) | EXE |
| macOS · Universal test | [简体中文](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-macOS-Universal-Test-zh-CN.zip) | [English](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-macOS-Universal-Test-en.zip) | PKG |
| Debian / Ubuntu | [简体中文](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Linux-Debian-zh-CN.zip) | [English](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Linux-Debian-en.zip) | DEB |

**Mac test build** · Includes the updated interface and the Beta 7 universal executable for Intel and Apple silicon. The package is unsigned and unnotarized. Installation and playback have not been verified on a Mac. If macOS blocks it, leave your security settings in place

[SHA-256 checksums](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/SHA256SUMS.txt) · [Windows 10 SHA-256](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/SHA256SUMS-Windows10.txt) · Choose a named installer ZIP above. GitHub’s automatic archives contain documentation only

## Which installer do I open?

- **Player Edition** follows a supported music app. On Windows, open `Player Edition/Self-Coverflow-Windows-x64-en-Setup.exe` and follow the wizard. This unsigned beta needs WebView2 and may go online to install the runtime. Apple Music is optional
- **Local Files** plays MP3 and FLAC files directly on Windows and Linux. Install this separate Preview 2 edition and choose **Add files** or **Add a folder**. It remembers your paths and keeps its own library. Local lyrics are unavailable
- **Manual** contains the guide. On Windows you can run the reader directly or install it with `Self-Coverflow-Guide-Setup.exe`. Installing the reader alone gives you the guide only

On macOS, open the Player Edition package and grant access to Music if prompted. On Debian or Ubuntu, open your chosen DEB in the software installer. The Linux player edition uses MPRIS on GTK 3 and WebKitGTK 4.1 desktops, with X11 as the test environment

<details>
<summary>Preview the Windows setup wizard</summary>

![English Windows installer](docs/images/setup-en.png)

</details>

## Start with a record

Open your music app and start a track. Use the player menu beside the pin to select the source. Apple Music uses the account already signed in on your computer. On Linux, play a track in an MPRIS app such as VLC to start a shelf of recently played albums

![A search for Solar Hours rolls the album into view](docs/images/search.gif)

| On the shelf | What happens |
| --- | --- |
| Scroll or drag sideways | Browse covers, then glide back to the playing album |
| Search and press Enter | The result stays in the centre until you move on. Song search depends on the source |
| Double-click a cover | Start the album where the source supports direct playback |
| Pull a cover up and release | Select the album and open the lyrics. Click a timed line to seek when the source supports it |
| Open **•••** | Pick Classic, Half or Full to change the width while keeping the height |
| Dock Classic at the bottom and pull the top handle down | Fold into Mini. With Mini focused, press ↑ to reopen the shelf |

On **Windows 11**, press **−** to move into Bottom. Hover over the taskbar cover and move onto the white card. Click to play or pause, drag up for lyrics, or right-click the card to restore the shelf. You can also click the taskbar icon and use the expand button on the panel. Right-clicking the native icon opens the Windows menu

## Windows online sources

Choose a **Direct** source to sign in on the provider’s site or continue as a guest. A valid session loads your saved music when you return. Use **••• → My playlists** to switch lists. Each service has its own WebView2 profile. Sign out on the provider’s site to end that session

| Source | What to expect |
| --- | --- |
| NetEase Cloud Music | Liked tracks, playlists and saved albums. An unavailable stream opens the official song page |
| QQ Music | Music visible in your web account. Playback requires access to the selected recording |
| KuGou | Playlists exposed by the website. Playback opens the official search page |

Availability depends on the service, region and account. The Windows Direct and Bottom features are exclusive to Player Edition on Windows. Linux has no cloud library import or synced lyrics. On Mac, lyrics depend on the Music track’s lyrics field

[Accounts and playback](docs/windows-accounts.md) · [Taskbar controls](docs/windows-taskbar.md) · Both guides are in Chinese

## Open the paper guide

Open `Manual/Self-Coverflow-Guide.html` in a browser. Drag a page to turn it, double-click the footer to unfold the strip and click a crease to fold the two neighbouring pages. The guide demonstrates Windows Player Edition with Chinese and English instructions and six additional language summaries

![The double-sided accordion guide laid out in a single row](docs/images/manual.jpg)

The reading PDF has 16 square pages. For a physical copy, use the two-sided foldout PDF, flip on the short edge and alternate the folds along the seven creases

## Usage and credits

[Terms of use](NOTICE.md) · [Report an issue](https://github.com/Flapflops3/Self-Coverflow/issues)

Self Coverflow is an independent project. Screenshots use original demo artwork. The disc effect uses [CD drive spin by 607freesound](https://freesound.org/people/607freesound/sounds/550459/) under CC0. The Mac build includes [mediaremote-adapter](https://github.com/ungive/mediaremote-adapter). WebView2 notices are in [third-party notices](notices/webview2)

<p align="right"><a href="https://github.com/Flapflops3"><img src="./.github/flapflops-signature.png" width="128" alt="Flapflops"></a></p>
