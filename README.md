<div align="center">

<img src="Aurena.App/Assets/aurena-icon.png" alt="Aurena" width="128" />

# Aurena

**Own your music. Play it anywhere.**

**A modular, cross-platform plugin-based music player and library manager for serious listeners and collectors.**

_Free to use. Local-first. Built for people who care about their music._

[![Platform](https://img.shields.io/badge/platform-Linux%20%7C%20Windows%20%7C%20macOS-informational)](#-platforms)
[![Price](https://img.shields.io/badge/price-free-brightgreen)](#-download)
[![UI](https://img.shields.io/badge/UI-Avalonia-9B4DCA)](https://avaloniaui.net/)
[![Audio](https://img.shields.io/badge/audio-GStreamer-FF6C37)](https://gstreamer.freedesktop.org/)

</div>

---

Aurena is a cross-platform desktop music application for collectors. It manages your local library with real care — fingerprinting, sidecar metadata, multi-disc handling, and proper artwork management — and pairs it with a serious playback engine. The whole thing runs from your phone or any browser on the same network, exposes a Subsonic-compatible API for third-party clients, and scales all the way down to a Raspberry Pi hi-fi appliance.

> **Designed for collectors.** Local-first, format-obsessed, and built around real library hygiene rather than streaming-service convenience.

## ✨ Highlights

- 🎚️ **Serious playback** — high-quality audio engine, configurable crossfade, gapless advancement, VU/spectrum metering, and a smooth interpolated seek bar.
- 🎛️ **Smart 10-band EQ** — drive it by hand, pick a preset, or let **Auto mode** read the genres of what's playing and resolve the curve for you.
- 📚 **Library management** — Media Pools (multiple local/NAS roots), background incremental scanning, album grid/list with artwork, multi-disc support, and fast fuzzy full-text search.
- 🔎 **Metadata & fingerprinting** — Chromaprint → AcoustID → MusicBrainz lookup with confidence scoring, plus a per-track metadata system that survives tag rewrites.
- 💿 **Retro & chiptune** — full Commodore 64 SID emulation (HVSC/STIL aware) and 100+ tracker/module formats (MOD, XM, IT, S3M, AHX, TFMX…).
- 💽 **CD ripping & encoding** — MusicBrainz disc-ID lookup, a CD-Paranoia ripping pipeline, and FLAC/MP3/AAC/OGG/Opus/AIFF/WavPack encoding profiles.
- ✂️ **Track splitting** — silence detection plus a visual timeline editor for splitting album rips, DJ sets, and tape transfers.
- 🎙️ **Podcasts** — discovery via iTunes & PodcastIndex, RSS subscriptions, and offline episode downloads.
- 🤖 **AI playlists** — natural-language playlist generation from the actual sound of your tracks, backed by local Ollama or Google Gemini.
- 🌐 **Remote web UI & API** — built-in web app, real-time desktop⇄web sync, a guest **Jukebox** request queue, and a **Subsonic-compatible** endpoint for clients like Symfonium and DSub.

> 📖 **Want the full breakdown?** See the complete, current [feature list](docs/FEATURES.md).

## 📸 Screenshots

> _Screenshots coming soon._

<!--
<table>
  <tr>
    <td><img src="docs/screenshots/library.png" alt="Library" /></td>
    <td><img src="docs/screenshots/player.png" alt="Player" /></td>
  </tr>
</table>
-->

## 📥 Download

Aurena is **free**. Grab the latest build for your platform:

> **Downloads coming soon.** Builds for Linux, Windows, and macOS will be published here.

| Platform | Notes |
|----------|-------|
| **Linux** | Primary target. Requires GStreamer (see below). Also runs as a Raspberry Pi 5 hi-fi kiosk appliance. |
| **Windows** | The audio runtime and `fpcalc` are bundled — nothing extra to install. |
| **macOS** | Fully supported, on par with Linux. Uses your system's GStreamer. CD ripping is the one exception (not available on macOS). |

### Linux dependencies

On Linux, Aurena uses your system's GStreamer install for playback. On Ubuntu/Debian:

```bash
sudo apt update
sudo apt install \
    gstreamer1.0-plugins-base gstreamer1.0-plugins-good \
    gstreamer1.0-plugins-ugly gstreamer1.0-plugins-bad gstreamer1.0-tools \
    libchromaprint-tools       # acoustic fingerprinting (fpcalc) — source builds only
# Optional, for CD ripping:
sudo apt install cdparanoia libcdparanoia0
```

On **Windows**, the native audio runtime and `fpcalc` (acoustic fingerprinting) are bundled with
the app — no separate install needed.

### macOS dependencies

On macOS, Aurena uses your system's GStreamer (same model as Linux). Install via [Homebrew](https://brew.sh):

```bash
brew install gstreamer   # audio playback
brew install chromaprint # acoustic fingerprinting (fpcalc) — source builds only
```

> Release builds bundle `fpcalc`, so `chromaprint` is only needed when running from source.

> CD ripping currently uses Linux `ioctl` calls and is Linux-only.

## 🌐 Listen from anywhere on your network

While Aurena is running on your desktop, it also serves a web UI and APIs to the rest of your LAN:

- **Web UI** — open `http://<your-machine>.local:8989` from any phone, tablet, or browser.
- **Jukebox** — let guests queue requests with per-user cooldowns at a party.
- **Subsonic API** — point clients like Symfonium, DSub, or Ultrasonic at it and stream your collection on the go.

Everything stays on your hardware — your library never leaves your network.

## ⚙️ Under the hood

For the curious, Aurena is built on a modern, modular foundation:

**.NET 10** · **Avalonia** · **ReactiveUI** · **EF Core + SQLite** · **GStreamer** · **Lucene.NET** · **TagLibSharp** · **Chromaprint / AcoustID / MusicBrainz** · **Angular** web client

Internally it's a small host that loads independent **plugins** — library management, retro/chiptune playback, CD ripping, podcasts, the jukebox — as separate units rather than one monolith. That keeps features cleanly separated and the core lean.

## 🖥️ Platforms

| Platform | Status |
|----------|--------|
| **Linux** | ✅ Primary target (incl. Raspberry Pi 5 kiosk appliance) |
| **Windows** | ✅ Supported (self-contained audio bundle) |
| **macOS** | ✅ Fully supported (system GStreamer; no CD ripping) |

## 💬 Feedback

Found a bug or have a feature idea? Reports and suggestions are very welcome — they directly shape where Aurena goes next.

## 📄 License

Aurena is free software: you can redistribute it and/or modify it under the terms of the [GNU General Public License](LICENSE), version 3 or (at your option) any later version. It is distributed in the hope that it will be useful, but without any warranty; see the licence for details.

Bundled third-party components keep their own licences, listed in [docs/THIRD-PARTY-LICENSES.md](docs/THIRD-PARTY-LICENSES.md) and in the app's About box. The ASAP engine (Atari 8-bit playback) is GPL v2 or later, which is why Aurena as a whole is GPL.