# AXOLA Media Player (AMP) — Third-party notices

AXOLA is an independent app. It is not made by, endorsed by, or connected to Nothing Technology Limited. "Nothing" and "Nothing OS" are trademarks of their owner. AXOLA copies only a general dark, dot-matrix-inspired visual style and uses no Nothing proprietary fonts, logos, or system files.

## AXOLA application code

Copyright (c) 2026 AXOLA Media Player contributors. Licensed under the MIT License. See [LICENSE](LICENSE) and `Licenses/LICENSE-MIT-AXOLA.txt` in the published app.

## LibVLCSharp 0.1.3

Copyright (c) VideoLAN and LibVLCSharp contributors. Licensed under the GNU Lesser General Public License, version 2.1 or later. Source: https://code.videolan.org/videolan/LibVLCSharp

AXOLA uses a copy of LibVLCSharp 0.1.3, retargeted to .NET 8 for Windows x64 and modified for this app (native `HwndHost` video surface, overlay bounds tracking, keyboard relay, track marshalling fix). The modified source is in `src/LibVLCSharp` and `src/LibVLCSharp.WPF`. License text: `Licenses/LICENSE-LibVLCSharp.txt`.

## VLC media player / LibVLC native libraries (VideoLAN.LibVLC.Windows 3.0.24)

Copyright (c) VideoLAN and VLC contributors. VLC is free software, licensed under the GNU General Public License version 2 or later, with parts under the GNU Lesser General Public License version 2.1 or later. Source: https://www.videolan.org/vlc/

AXOLA loads LibVLC lazily, only when playback starts. Native binaries are redistributed unmodified from the `VideoLAN.LibVLC.Windows` NuGet package. License and author texts: `Licenses/LICENSE-VLC.txt`, `Licenses/AUTHORS-VLC.txt`.

## Geist and Geist Mono typefaces

Copyright (c) The Geist Project Authors (https://github.com/vercel/geist-font). Licensed under the SIL Open Font License, Version 1.1. License text: `Licenses/OFL-Geist.txt`.

## Microsoft .NET 8 and WPF

The self-contained release includes Microsoft .NET runtime files. Copyright (c) Microsoft Corporation. Licensed under the MIT License. See https://github.com/dotnet/runtime/blob/main/LICENSE.TXT.

## Full license folder

The complete texts that ship with the app are in `src/AXOLA.App/Licenses/` in the source tree and in `dist/AXOLA-win-x64/Licenses/` in the published build.
