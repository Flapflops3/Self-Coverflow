<p align="center"><a href="README.zh-CN.md">简体中文</a>　·　<a href="README.ja.md">日本語</a>　·　<strong>English</strong></p>

![Self Coverflow · A vinyl record wearing headphones](.github/cover.png)

**Self Coverflow** puts your albums on a desktop shelf. Scroll until you recognize a cover, double-click to play, then pull up the lyrics. On Windows 11, the whole shelf can tuck into a single taskbar icon

**[Beta 8 · Stable](https://github.com/Flapflops3/Self-Coverflow/releases/tag/v1.0.0-beta.8)**　·　[Beta 9 · Preview](https://github.com/Flapflops3/Self-Coverflow/releases/tag/v1.0.0-beta.9-p1)　·　[Watch the 52-second demo](https://youtu.be/A26_zEa_ttM)　·　[Release notes](https://github.com/Flapflops3/Self-Coverflow/releases/tag/v1.0.0-beta.9-p1)　·　[All versions](https://github.com/Flapflops3/Self-Coverflow/releases)

[![Album shelf in the English edition](docs/images/shelf-en.png)](https://youtu.be/A26_zEa_ttM)

## Download Beta 8 stable

Choose your system and language, then extract the ZIP before running the player installer. Windows 10 has its own package

| Desktop | English | 简体中文 |
| --- | --- | --- |
| Windows 11 · x64 | [English](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Windows-x64-en.zip) | [简体中文](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Windows-x64-zh-CN.zip) |
| Windows 10 · x64 | [English](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Beta8-Windows10-x64-en.zip) | [简体中文](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Beta8-Windows10-x64-zh-CN.zip) |
| macOS · Universal test | [English](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-macOS-Universal-Test-en.zip) | [简体中文](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-macOS-Universal-Test-zh-CN.zip) |
| Debian / Ubuntu | [English](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Linux-Debian-en.zip) | [简体中文](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.8/Self-Coverflow-Linux-Debian-zh-CN.zip) |

Windows installers are unsigned. The macOS test package is unsigned and unnotarized. Keep your security settings in place if the system blocks it

## Beta 9 preview · Browse one artist at a time

In Windows Player Edition, type an artist’s name and click the matching suggestion to browse their records. For a song or album, press Enter to check your library first. Supported services search the wider catalog if nothing matches. Press Esc to return to your spot

![Search suggestions and green library dots on album covers](docs/images/beta9-search.png)

In Apple Music search results, a green dot marks an album in your library. Hold the right mouse button on a cover for 1.5 seconds to add it or request removal. Check the album before confirming removal as it can affect playlists and synced devices

## Download Beta 9 preview

**[Windows P1 · Preview](https://github.com/Flapflops3/Self-Coverflow/releases/tag/v1.0.0-beta.9-p1)** · P1 adjusts the shelf to each display’s scaling and preloads covers to reduce flicker when scrolling stops. If Bottom cannot find its icon after Windows 11 rebuilds the taskbar, the shelf returns to its previous layout

For everyday use, choose [Beta 8 stable](https://github.com/Flapflops3/Self-Coverflow/releases/tag/v1.0.0-beta.8). On Windows 10, use its dedicated Windows10 package. The table below is for testing Beta 9

Pick your operating system and interface language, then extract the ZIP. Each download includes the player installer, an interactive guide and two printable PDFs

| Desktop | English | Chinese | Installer |
| --- | --- | --- | --- |
| Windows 10 (1809+) / 11 · x64 · P1 | [English](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.9-p1/Self-Coverflow-Beta9-P1-Windows-x64-en.zip) | [Chinese](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.9-p1/Self-Coverflow-Beta9-P1-Windows-x64-zh-CN.zip) | EXE |
| macOS · Universal test | [English](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.9/Self-Coverflow-Beta9-macOS-Universal-Test-en.zip) | [Chinese](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.9/Self-Coverflow-Beta9-macOS-Universal-Test-zh-CN.zip) | PKG |
| Debian / Ubuntu | [English](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.9/Self-Coverflow-Beta9-Linux-Debian-en.zip) | [Chinese](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.9/Self-Coverflow-Beta9-Linux-Debian-zh-CN.zip) | DEB |

**Mac test build** · macOS 13 or later, Intel and Apple silicon. The PKG is unsigned and unnotarized. Keep your security settings in place if macOS blocks it

[Windows P1 SHA-256](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.9-p1/SHA256SUMS.txt) · [macOS / Linux SHA-256](https://github.com/Flapflops3/Self-Coverflow/releases/download/v1.0.0-beta.9/SHA256SUMS.txt) · Choose a named installer ZIP above. GitHub’s automatic archives contain documentation only

## Which installer do I open?

- **Player Edition** follows a supported music app. On Windows, open `Player Edition/Self-Coverflow-Windows-x64-en-Setup.exe` and follow the wizard. This unsigned beta needs WebView2 and may go online to install the runtime. Apple Music is optional
- **Local Files** plays MP3 and FLAC files directly on Windows and Linux. Install this separate Preview 3 edition and choose **Add files** or **Add a folder**. It remembers your paths and keeps its own library. Embedded lyrics appear when available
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
| Pull a cover up and release | Open the current track’s lyrics without changing playback or layout. Click a timed line to seek when the source supports it |
| Open **•••** | Pick Classic, Half or Full to change the width while keeping the height |
| Dock Classic at the bottom and pull the top handle down | Fold into Mini. With Mini focused, press ↑ to reopen the shelf |

On **Windows 11**, press **−** to move into Bottom. Hover over the taskbar cover and move onto the white card. Click to play or pause, drag up for lyrics, or right-click the card to restore the shelf. You can also click the taskbar icon and use the expand button on the panel. Right-clicking the native icon opens the Windows menu

<details>
<summary>Preview gallery · Half, Full, Mini and taskbar lyrics</summary>

![Classic, Half & Full](docs/images/beta9-shelf.png)

![Mini](docs/images/beta9-mini.png)

![Bottom](docs/images/beta9-bottom.png)

</details>

## Windows online sources

Choose a **Direct** source to sign in on the provider’s site or continue as a guest. A valid session loads your saved music when you return. Use **••• → My playlists** to switch lists. Each service has its own WebView2 profile. Sign out on the provider’s site to end that session

| Source | What to expect |
| --- | --- |
| NetEase Cloud Music | Liked tracks, playlists and saved albums. An unavailable stream opens the official song page |
| QQ Music | Music visible in your web account. Playback requires access to the selected recording |
| KuGou | Playlists exposed by the website. Playback opens the official search page |

Availability depends on the service, region and account. The Windows Direct and Bottom features are exclusive to Player Edition on Windows. Linux Player Edition relies on MPRIS metadata and has no Direct catalog. On Mac, lyrics depend on the Music track’s lyrics field

[Accounts and playback](docs/windows-accounts.md) · [Taskbar controls](docs/windows-taskbar.md) · Both guides are in Chinese

## Open the paper guide

Open `Manual/Self-Coverflow-Guide.html` in a browser. Drag a page to turn it, double-click the footer to unfold the strip and click a crease to fold the two neighbouring pages. The guide demonstrates Windows Player Edition with Chinese and English instructions and six additional language summaries

[See the full sheet](docs/images/manual.jpg) · [Make your own manual with Paperfold](https://github.com/Flapflops3/Paperfold)

The reading PDF has 16 square pages. For a physical copy, use the two-sided foldout PDF, flip on the short edge and alternate the folds along the seven creases

## Usage and credits

[Terms of use](NOTICE.md) · [Report an issue](https://github.com/Flapflops3/Self-Coverflow/issues)

Self Coverflow is an independent project. Screenshots use original demo artwork. The disc effect uses [CD drive spin by 607freesound](https://freesound.org/people/607freesound/sounds/550459/) under CC0. The Mac build includes [mediaremote-adapter](https://github.com/ungive/mediaremote-adapter). WebView2 notices are in [third-party notices](notices/webview2)

<p align="right"><a href="https://github.com/Flapflops3"><img src="./.github/flapflops-signature.png" width="128" alt="Flapflops"></a></p>
