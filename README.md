<div align="center">

![Vinylight](docs/banner.png)

[![Download](https://img.shields.io/badge/Download-for_Windows-ff2d8f?style=for-the-badge)](https://github.com/Lunakart-dot/Vinylight/releases/latest)

[![Build](https://github.com/Lunakart-dot/Vinylight/actions/workflows/build.yml/badge.svg)](https://github.com/Lunakart-dot/Vinylight/actions/workflows/build.yml)
[![Licence: GPL v3](https://img.shields.io/badge/licence-GPLv3-6d4dff)](LICENSE)

</div>

Play a song in Spotify and its lyrics light up word by word on your desktop or in full screen, while the edges of your screen glow in the album's colours and pulse to the beat. It is free, with no account, no ads and no tracking.

![Lyrics, live background and the music widget on the desktop](docs/desktop.png)

## What it does

- **Word by word lyrics** in eight styles, on the desktop or in full screen.
- **A live background** in the colours of the cover, behind your icons and apps. Your real wallpaper is never changed.
- **An edge glow** that pulses to the beat.
- **Song controls** that slide in when the song changes.
- **A music widget** for your desktop that you can drag anywhere and turn to any angle.

| Vinyl | Neon | Poster |
| --- | --- | --- |
| ![Vinyl style: a turning record beside the lyrics](docs/vinyl.png) | ![Neon style: glowing sign text](docs/neon.png) | ![Poster style: stacked bold capitals](docs/poster.png) |
| **Thread** | **Flash** | **App window** |
| ![Thread style: lyrics as chat bubbles](docs/thread.png) | ![Flash style: one big word at a time](docs/flash.png) | ![The app window with the current song and settings](docs/app-window.png) |

## Install

1. Download `Vinylight-win-x64.zip` from the [latest release](https://github.com/Lunakart-dot/Vinylight/releases/latest) and unzip it.
2. Open `Vinylight.exe`. Windows may say it doesn't recognise the app, because it isn't signed. Choose **More info**, then **Run anyway**.
3. Play a song in the Spotify desktop app. There is no login.
4. All settings are in the app window. "Demo song" shows everything without Spotify.

You need a 64-bit PC with Windows 10 (1809 or later) or Windows 11. To remove the app, delete the exe and the folder `%LocalAppData%\Vinylight`.

## Use it

**Styles:** Vinyl (a turning record with the album cover), Thread (chat bubbles), Sing, Poster, Flash, Neon, Scroll and Pill. In full screen, keys 1 to 8 pick a style, and Esc or a double-click closes it. "Mix" changes the style every few lines.

**Background:** fills the whole desktop behind your icons and apps: the blurred cover, preset colours, your own hex code, a picture from your PC, or your normal wallpaper. Your real wallpaper is never changed. **Neon colours** colour the edge glow and the coloured text. They follow the album cover unless you pick a preset or your own hex codes.

**Song controls:** a small card with the cover, shuffle, previous, play, next, repeat and a timeline you can drag. It slides in when the song changes. Click the icon next to the clock to open it at any time, or double-click the icon for the app window.

<img src="docs/widget.png" alt="The music widget, slightly turned, with cover and play buttons" width="360">

**Music widget:** a small square player with the album cover that stays on the desktop, behind your other apps. Drag it anywhere and double-click it to open the app window. Right-click it to straighten or close it, or to show the round button that turns it. You choose its size, colour, opacity and blur in the app window.

| Shortcut | Does |
| --- | --- |
| Ctrl+Alt+F | Full screen on or off |
| Ctrl+Alt+L | Show or hide the lyrics |
| Ctrl+Alt+G | Turn the glow on or off |
| Ctrl+Alt+M | Song controls |
| Ctrl+Alt+. | Lyrics 0.1 s earlier |
| Ctrl+Alt+, | Lyrics 0.1 s later |

If another program already uses Ctrl+Alt+F, G or M, the app picks another letter and shows it in its window.

## Good to know

- Lyrics come from [LRCLIB](https://lrclib.net) and the [AMLL TTML database](https://github.com/amll-dev/amll-ttml-db). The app sends LRCLIB the song's title, artist, album and length, and nothing else.
- Only some songs have real word times. For the rest the app knows when each line starts and estimates the words in between. "Now playing" says which one you are seeing.
- The beat pulse follows everything the PC plays, not only Spotify. The sound is never recorded.
- On the desktop the lyrics sit behind other apps, and only the glow is in front. "Keep lyrics in front of other apps" changes that.
- The overlay can't draw over games in exclusive full-screen mode.
- Settings, saved lyrics and `log.txt` are in `%LocalAppData%\Vinylight`.

## Build it

Needs the .NET 10 SDK, on Windows or Linux.

    dotnet test tests/Vinylight.Tests
    dotnet publish src/Vinylight -c Release -o publish

## Help out

Bug reports and ideas are welcome in [Issues](https://github.com/Lunakart-dot/Vinylight/issues). This is an early version, so expect some rough edges. So far it has only been tested on one Windows 10 PC, so reports from Windows 11 help a lot.

## Licence

Vinylight is free software under the [GNU GPL v3](LICENSE): anyone can use, change and share it, and shared versions must stay open too. Bundled fonts and libraries are listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

Vinylight is not affiliated with or endorsed by Spotify, LRCLIB or the AMLL project. Lyrics belong to their owners and are not included in this repository.

Made by @<span></span>aniketz_2310
