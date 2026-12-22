# AXOLA Media Player (AMP)

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
![Platform: Windows 10/11 x64](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D6)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4)
![VLC 3.0.24](https://img.shields.io/badge/VLC-3.0.24-FF8800)

AXOLA is a free, open, native Windows media player with a Nothing OS 5.0-inspired look. It is written in C# on WPF (.NET 8, Windows x64) and plays media through VLC (LibVLC 3.0.24 via LibVLCSharp 0.1.3). It has no Electron, Chromium, WebView, HTML, CSS or JavaScript UI.

- **Free, private, offline:** no ads, accounts, subscriptions, network calls, or telemetry.
- **Native and small at idle:** VLC starts on the first play and is released 30 seconds after playback stops.

![AXOLA Media Player with the control center open](screenshots/08-audio-drawer.png)

## Get AXOLA

- **Microsoft Store:** [Axola Media Player](https://apps.microsoft.com/detail/9PCXNGN63QGW) (x64 MSIX; submitted and in certification).
- **From source:** build the self-contained folder (see [Build from source](#build-from-source)), then start `dist\AXOLA-win-x64\AXOLA.exe`. It bundles .NET 8 and VLC, needs no installation or admin rights, and requires 64-bit Windows 10 or 11.

You can pass files or folders on the command line, drag files/folders onto the window, or use **Open media** / **Open folder**.

## Features

- **Playback by VLC:** MP4, MKV, AVI, MOV, WebM, MP3, FLAC, WAV, OGG, M4A and the other formats VLC 3.0.24 opens. Local files only.
- **Queue, playlist and recent files:** add one or many files or a whole folder; drag items in the Up Next list to reorder; click an item to play; remove or clear queue items; save the queue as an M3U playlist and load M3U/M3U8 playlists into the queue (missing files and web links are skipped); recent list with All / Video / Audio filters; next/previous; repeat off / all / one; shuffle.
- **Resume playback:** AXOLA remembers the playback position of each file (up to 500 files) and continues near that position the next time you open the file. Resume positions are saved locally with the other settings.
- **Window memory and always on top:** window size, position and maximized state are restored on the next launch. A pin button in the title bar keeps the window above other windows, and the choice is saved.
- **Transport:** seek bar, volume slider, mute, 0.25×–2.0× speed presets, aspect ratio presets (Auto, 16:9, 4:3, 1:1, 21:9), fullscreen with auto-hiding controls. Hover over the seek bar to see a preview: the target time, plus a thumbnail from Windows or the file's embedded artwork when one is available.
- **Control center (`T`):** audio track picker, subtitle track picker, load external subtitle file, subtitle style (size, color, outline), subtitle delay (±0.25 s steps and reset), chapter list, equalizer (presets and Bass / Mid / Treble bands in dB), A–B loop (set A, set B, clear), sleep timer (Off, 15, 30, 45 or 60 minutes, or end of file; pause or stop playback), snapshot (saved to `Pictures\AXOLA Snapshots`), stop, mini player, shortcut sheet, jump to time, and media info. The drawer sits above the transport bar so the playback controls stay visible.
- **Subtitle style:** size (Small, Medium, Large, X-Large), color (White, Yellow, Cyan, Green) and outline (None, Thin, Thick) are passed to VLC and saved. Changing the style restarts the engine at the current time and keeps the pause state and loaded subtitle file. Subtitle delay resets when the app closes.
- **Chapters and media info:** the chapter list shows the chapters of the current file and lets you jump to one. The media info sheet shows file name, folder, format, size, duration, overall bitrate, chapter count, and audio/video track details read from VLC for the loaded local file.
- **Jump to time (`J`):** type a time like `1:30`, `0:45:10`, or `90` for seconds.
- **Mini player:** a small always-on-top window with cover, title, previous / play-pause / next and a return button. The main window hides while it is open. Space plays or pauses, N and P skip, and Esc returns to the main window.
- **Shortcut sheet (`?` or `F1`):** lists all keyboard shortcuts inside the app.
- **Audio view:** circular audio visual plus a dot-matrix background that moves with the beat. The dots fade in and out and grow and shrink from the app's own Windows audio-session peak (with a soft synthetic pulse if no meter is available). The animation runs only while audio is playing and pauses during resizing.
- **Cover art / icon:** for audio files, the stage tile shows the file's embedded cover art or Windows thumbnail when it has one, and falls back to the dot-matrix extension tile when it does not.
- **Nothing OS 5.0-inspired design:** Geist and Geist Mono typefaces, dot-matrix numerals and accents, Nothing red highlights, thin dividers. Two themes: **Dark** (default) and **Light**. Use the Theme button at the bottom left of the sidebar to switch theme or pick an accent color (Red, White, or Mono). Theme, accent, volume, speed, repeat, shuffle, always-on-top, window bounds, resume positions, subtitle style, equalizer and recent files are saved locally.
- **Clean stage and adaptive layout:** no status/format pills or privacy badges are drawn over the stage, inspector or status bar. Below 1240 px window width the inspector column folds away so the stage keeps the space; the window minimum is 900 × 720.
- **Resizing:** the WPF surface is software rendered for low memory and stable resizing; the overlay window follows the stage using native `SetWindowPos` in screen pixels; stage animations pause while a resize/move burst is in progress; the video surface uses a native `HwndHost` child window instead of WindowsFormsHost.

## Screenshots

All captures are 1440 × 900 from the current build (the mini player is its own window).

| | |
|:---:|:---:|
| ![Empty stage, Dark theme](screenshots/01-empty.png) Empty stage, Dark theme | ![Empty stage, Light theme](screenshots/07-light.png) Empty stage, Light theme |
| ![Audio playing with the control center open](screenshots/08-audio-drawer.png) Audio playing, control center open | ![Control center, quick actions](screenshots/09-drawer-quick.png) Control center, quick actions |
| ![Shortcut sheet](screenshots/10-shortcuts.png) Shortcut sheet | ![Jump to time](screenshots/11-jump.png) Jump to time |
| ![Media info](screenshots/12-mediainfo.png) Media info | ![Mini player](screenshots/13-mini.png) Mini player |
| ![Theme and accent picker](screenshots/14-theme-accent.png) Theme and accent picker | ![Light theme with the control center open](screenshots/15-light-drawer.png) Light theme, control center open |
| ![Seek bar hover preview](screenshots/16-seek-preview.png) Seek bar hover preview | |

## Keyboard shortcuts

| Keys | Action |
| --- | --- |
| `Space` / media Play-Pause | Play or pause |
| `F` | Enter or leave fullscreen |
| `Esc` | Close panel / popup; otherwise leave fullscreen |
| `O` | Open media files |
| `Shift+O` (or `Ctrl+Shift+O`) | Open a folder |
| `T` | Toggle control center (tracks, speed, subtitles, tools) |
| `M` | Mute / unmute |
| `S` | Stop playback |
| `N` / `P` (or media Next / Previous) | Next / previous item in queue |
| `Left` / `Right` | Seek back / forward 5 seconds |
| `Shift+Left` / `Shift+Right` | Seek back / forward 30 seconds |
| `Up` / `Down` | Volume up / down by 5 |
| `?` or `F1` | Open or close the shortcut sheet |
| `J` | Jump to time |
| `A` / `B` | Set A–B loop start / end |
| `Shift+A` / `Shift+B` | Clear the A–B loop |
| Mini player: `Space` / `N` / `P` | Play or pause / next / previous |
| Mini player: `Esc` | Return to the main window |

## Memory use

Measured on Windows 11 (build 10.0.26300, 1920×1080 display) with the self-contained x64 Release build, software rendering, default 1440×900 window, using `Process.WorkingSet64` and `Process.PrivateMemorySize64`.

| State | Working set | Private memory |
| --- | --- | --- |
| Idle after launch, window visible, before any playback | **102–119 MB** | **37–50 MB** |
| Audio playing (12 s WAV, beat animation active, VLC loaded) | 160.9–171.3 MB | 84–89 MB |
| Video playing (1280×720 MP4, VLC loaded with decoder) | 262.7–271.8 MB | 282.4–302.6 MB |
| 30 s after playback ends (VLC engine released, working set trimmed) | 14.7–20.3 MB right after release; 60–65 MB after resizing the window | 47.2–54.3 MB right after release; 62–65 MB after resizing |

- The under-120 MB idle target applies while nothing is playing. Fresh idle stayed under 120 MB in every run (102.4 MB working set / 37.3 MB private; 117.8–119.1 MB working set / 49.9 MB private in a later run with heavier desktop load). After playback stops, VLC is disposed after 30 seconds and the unused working set is trimmed with `EmptyWorkingSet`, giving ~15–20 MB working set / ~47–54 MB private at idle (pages are paged in again on next use).
- Peak working set while decoding video reached about 277–289 MB (VLC decoders and buffers); this is playback memory, not idle memory.
- For comparison, the earlier hardware-rendered framework-dependent build idled at 144.5–159.2 MB working set / 113–126 MB private. Switching WPF to software rendering and enabling invariant globalization brought fresh idle down to the numbers above and removed GPU-related resize flicker on this machine.
- Earlier memory investigation also confirmed no WinForms runtime modules are loaded at runtime.

## Build from source

Requirements: Windows x64 and the .NET 8 SDK (tested with 8.0.428). The first restore downloads `VideoLAN.LibVLC.Windows` 3.0.24 from NuGet; the built app itself never needs the network.

```powershell
# Debug or Release build of the solution
dotnet build AXOLA.sln -c Release -p:Platform=x64

# Self-contained distribution folder
dotnet publish src\AXOLA.App\AXOLA.App.csproj -c Release -p:Platform=x64 -o dist\AXOLA-win-x64
```

Start `dist\AXOLA-win-x64\AXOLA.exe`. The published folder is about 254 MB because it includes the .NET 8 desktop runtime and VLC's native libraries and plugins.

### Microsoft Store package

`store/` holds the files for an MSIX submission to the Microsoft Store:

- `AppxManifest.template.xml` — package manifest template with the Store identity placeholders.
- `Assets/` — tile images (`Square44x44Logo.png`, `Square150x150Logo.png`, `Wide310x150Logo.png`, `Square310x310Logo.png`, `StoreLogo.png`). `make-store-assets.py` rebuilds them from `Assets\AppIcon.png` with Pillow and also writes `listing\StoreIcon-300x300.png` (the 300 × 300 product page icon).
- `build-store-package.ps1` — publishes the app to a temporary payload, strips debug symbols, adds the tiles, fills in the manifest and packs the MSIX with `makeappx.exe` from the Windows SDK (10.0.19041.0 or newer).
- `listing/` — the Store listing icon and the notes for testers sent to Partner Center.

Build the package:

```powershell
powershell -ExecutionPolicy Bypass -File store\build-store-package.ps1
```

This writes `dist\store\AXOLA-Media-Player-1.0.0.0-x64.msix` (about 112 MB). The default identity (`AxolaInnovative.AXOLAMediaPlayer`, `CN=Axola Innovative`) is a placeholder.

Store submission checklist:

1. Reserve the app name in Partner Center. Open **Product management > Product identity** and copy the package **Name** and **Publisher** (and the display name).
2. Build the package with those values:

   ```powershell
   powershell -ExecutionPolicy Bypass -File store\build-store-package.ps1 `
     -IdentityName '<Package/Identity/Name>' `
     -Publisher '<Package/Identity/Publisher>' `
     -PublisherDisplayName '<Publisher display name>' `
     -DisplayName '<reserved app name>'
   ```

   `Name`, `Publisher` and `PublisherDisplayName` in the manifest must match Partner Center, or the upload fails. Increase `-Version` (four numbers, like `1.0.1.0`) for each new submission.
3. No code-signing certificate is needed. The Microsoft Store re-signs MSIX packages during publishing. A package signed with a self-signed test certificate is only for local testing; do not upload it as a release build.
4. Upload the `.msix` in Partner Center and complete the listing:
   - **Privacy policy:** describe that the app is offline, has no accounts, ads, or data collection, and stores its data only on the local PC.
   - **Description:** AXOLA Media Player (AMP) is a free, private, offline media player for Windows with a clean dot-matrix look. Play local audio and video files with VLC playback. No ads, accounts, network calls, or tracking. Includes playlists, resume, chapters, subtitles, an equalizer, A–B loop, sleep timer, mini player, and Dark / Light themes.
   - **Screenshots:** at least one desktop screenshot of 1366 × 768 or larger. Use the current-build captures: `screenshots\08-audio-drawer.png`, `10-shortcuts.png`, `11-jump.png`, `12-mediainfo.png`, `14-theme-accent.png`, `15-light-drawer.png`, `16-seek-preview.png`, plus `01-empty.png` and `07-light.png` (all 1440 × 900).
   - **Store icon:** `store\listing\StoreIcon-300x300.png`.
   - **Category, rating and declarations:** Music / Video, no ads, no in-app purchases, no account, no data collection, local files only.
   - **Languages:** English (en-US); the package declares `en-us`.
   - Keep third-party names (such as Nothing Technology Limited) out of Store listing text; the independence note is in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

### Project layout

- `src/AXOLA.App/` — WPF application (`AXOLA.exe`): window/UI, controls (`BeatField`, `AudioGroove`, `DotMatrixText`, `SeekBar`, `Icon`, `TimeInput`), services (`PlaybackService`, `AudioMeter`, `FileArtwork`, `SettingsService`, `ThemeManager`, `MediaCatalog`, `Interop`), models, themes, fonts, and license texts. `MiniPlayerWindow.xaml(.cs)` is the mini player. The app icon and manifest (PerMonitorV2 DPI, asInvoker) are here too.
- `src/LibVLCSharp/` — supplied LibVLCSharp 0.1.3 core, retargeted to .NET 8; includes the corrected LibVLC 3 `MediaTrack` marshalling (the native track union holds pointers, not inline structs) and the `TrackData` pointer field.
- `src/LibVLCSharp.WPF/` — modified WPF wrapper: `VideoView`, native `HwndHost` `VideoSurface`, `ForegroundWindow` overlay with bounds tracking and key relay.
- `src/AXOLA.App/Licenses/` — license and third-party notice texts copied into the published `Licenses` folder.
- `store/` — Microsoft Store manifest template, tile images, listing icon, tester notes and MSIX build script.
- `screenshots/` — captures of the current build (see [Screenshots](#screenshots)).
- `THIRD-PARTY-NOTICES.md` — summary of bundled components and licenses.

## Data and logs

AXOLA stores its data locally in `%LOCALAPPDATA%\AXOLA\` (the Store package keeps the same data in its private app data folder):

- `settings.json` — volume, mute, theme, accent, speed, repeat mode, shuffle, always-on-top, recent files (up to 50), last folder, window position/size/maximized, saved playback positions (up to 500 files), subtitle style, and equalizer preset and bands.
- `axola.log` — small diagnostic log (startup, renderer, play requests, engine idle release, errors).

For test runs, set the `AXOLA_DATA_DIR` environment variable to use a different folder for settings and log.

## Licenses

- AXOLA application code: MIT License (see [LICENSE](LICENSE)).
- LibVLCSharp 0.1.3 (modified copy): LGPL-2.1-or-later.
- VLC media player / LibVLC 3.0.24 native libraries: GPL-2.0-or-later with parts under LGPL-2.1-or-later (unmodified binaries from `VideoLAN.LibVLC.Windows`).
- Geist and Geist Mono: SIL Open Font License 1.1.
- Microsoft .NET 8 runtime: MIT License.

Full texts are in `src\AXOLA.App\Licenses\` and are summarized in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The app is independent and not affiliated with Nothing Technology Limited.
