<div align="center">

<img src="Aurena/Assets/aurena-icon.png" alt="Aurena" width="128" />

# Aurena

**Own your music. Play it anywhere.**

**A modular, cross-platform plugin-based music player and library manager for serious listeners and collectors.**

[![Platform](https://img.shields.io/badge/platform-Linux%20%7C%20Windows%20%7C%20macOS-informational)](#platforms)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![UI](https://img.shields.io/badge/UI-Avalonia%2012-9B4DCA)](https://avaloniaui.net/)
[![Audio](https://img.shields.io/badge/audio-GStreamer-FF6C37)](https://gstreamer.freedesktop.org/)
[![Web](https://img.shields.io/badge/web-Angular%2019-DD0031?logo=angular&logoColor=white)](https://angular.dev/)

</div>

---

Aurena is a cross-platform desktop music application built on **.NET 10** and **Avalonia UI**. A small host loads independent plugins into a shared DI container, so library management, retro/chiptune playback, CD ripping, AI playlists, and a remote web UI are all separate, loadable units rather than one monolith. The whole thing runs from a phone or browser on the same network, exposes a Subsonic-compatible API, and scales down to a Raspberry Pi hi-fi appliance.

> **Designed for collectors.** Local-first, format-obsessed, and built around real library hygiene — fingerprinting, sidecar metadata, multi-disc handling, and proper artwork management.

## ✨ Highlights

- 🎚️ **Serious playback** — GStreamer audio engine, 10-band real-time EQ, configurable crossfade, gapless advancement, VU/spectrum metering, and a 60 FPS interpolated seek bar.
- 📚 **Library management** — Media Pools (multiple local/NAS roots), background incremental scanning, album grid/list with artwork, multi-disc support, and fuzzy full-text search via Lucene.NET.
- 🔎 **Metadata & fingerprinting** — Chromaprint → AcoustID → MusicBrainz lookup with confidence scoring, plus a per-track JSON sidecar system that survives tag rewrites.
- 💿 **Retro & chiptune** — Full Commodore 64 SID emulation (HVSC/STIL aware) and 100+ tracker/module formats (MOD, XM, IT, S3M, AHX, TFMX…).
- 💽 **CD ripping & encoding** — MusicBrainz disc-ID lookup, a CD-Paranoia GStreamer pipeline, and FLAC/MP3/AAC/OGG/WAV encoding profiles.
- ✂️ **Track splitting** — Silence-detection plus a visual timeline editor for splitting album rips, DJ sets, and tape transfers.
- 🤖 **AI playlists** — Natural-language playlist generation via AudioMuse using CLAP audio embeddings, backed by local Ollama or Google Gemini.
- 🌐 **Remote web UI & API** — Embedded Angular 19 web app, real-time desktop⇄web sync over Server-Sent Events, a public **Jukebox** request queue, and a **Subsonic-compatible** endpoint for clients like Symfonium and DSub.

See [`Aurena/FEATURES.md`](Aurena/FEATURES.md) for the exhaustive feature list.

## 📸 Screenshots

> _Screenshots coming soon._ Add images under `docs/screenshots/` and reference them here.

<!--
<table>
  <tr>
    <td><img src="docs/screenshots/library.png" alt="Library" /></td>
    <td><img src="docs/screenshots/player.png" alt="Player" /></td>
  </tr>
</table>
-->

## 🧩 Plugins

Plugins live under [`Plugins/`](Plugins/) and are discovered and loaded at runtime — there is no compile-time coupling to the host.

| Plugin | What it does |
|--------|--------------|
| **Album** | Library management, scanning, metadata/fingerprinting, search, album tools (merge, fix durations) |
| **RetroFormats** | SID emulation and tracker/module playback |
| **AudioTransformation** | CD ripping, encoding profiles, track splitter |
| **Jukebox** | Public request queue with per-user cooldown |
| **Podcast** | Podcast subscriptions, episode downloads, streaming |
| **Aurena.Playlists** | Playlist creation, reordering, and cross-plugin track sourcing (in-tree, not a loadable plugin) |

## 🏗️ Architecture

- **Host + plugins, one DI container.** The host (`Aurena/`) composes shared services; each plugin registers into the same container via `IPluginRegistration`.
- **EF Core, per-plugin contexts on one SQLite file.** Each plugin owns its schema and migrations; cross-plugin links are soft `Guid` references (no hard FKs), keeping a Postgres target open.
- **Reactive, event-driven UI.** Avalonia + ReactiveUI with an in-memory message bus for domain events — no polling.
- **Typed IDs throughout** (`AlbumId`, `TrackId`, `PlaylistId`) via EF value converters over plain `TEXT` columns.
- **`internal` by default.** Types are public only when an out-of-assembly consumer (host, another plugin, serialization, or XAML) genuinely needs them.

The engineering rules the codebase is held to live in [`CLAUDE.md`](CLAUDE.md).

```
Aurena/                 Desktop host app (entry point, main window, hosting)
Aurena.Core/            Shared contracts: events, DI, ITrack, typed IDs
Aurena.Audio/           Audio engines and PCM pipeline
Aurena.Infrastructure/  EF Core infrastructure, repositories, unit of work
Aurena.UI/              Shared Avalonia controls, view models, theming
Aurena.Remote/          Embedded Kestrel server, SSE, Subsonic API
Aurena.Web/             Angular 19 web client (built into Aurena.Remote/wwwroot)
Aurena.Playlists/       Cross-plugin playlists
Aurena.FileManager/     File browser / media-pool plumbing
Plugins/                Loadable plugins (Album, RetroFormats, AudioTransformation, Jukebox, Podcast)
deploy/pi5/             Raspberry Pi 5 kiosk appliance deployment
```

## 🚀 Getting Started

### Prerequisites

- **[.NET 10 SDK](https://dotnet.microsoft.com/download)**
- **GStreamer** runtime and plugins (Linux/macOS use the system install; Windows bundles its own — see below)
- **Node.js** (only needed if you build the Angular web client separately; the main build does it for you)

On **Linux**, install GStreamer and the optional ripping/fingerprinting dependencies. For Ubuntu/Debian:

```bash
sudo apt update
sudo apt install \
    gstreamer1.0-plugins-base gstreamer1.0-plugins-good \
    gstreamer1.0-plugins-ugly gstreamer1.0-plugins-bad gstreamer1.0-tools \
    libchromaprint-tools       # acoustic fingerprinting (fpcalc)
# Optional, for CD ripping:
sudo apt install cdparanoia libcdparanoia0
```

Full per-distro instructions (Fedora, openSUSE, CD-drive permissions, AAC/FDK notes) are in [`Aurena/INSTALL.md`](Aurena/INSTALL.md).

On **Windows**, the native GStreamer runtime is bundled automatically via `GstSharpBundle` — no separate install needed.

### Build & Run

```bash
git clone git@github.com:Dame1701/Aurena.git
cd Aurena

# Restore, build, and run the desktop app (the build also compiles the
# plugins and the Angular web client and copies them into place).
dotnet run --project Aurena
```

### Tests

```bash
dotnet test                 # run the full suite
./coverage.sh               # run with coverage collection
```

### Remote web UI

When Aurena is running, the embedded web UI is served from the desktop app:

- **Web UI / API** — `http://<host>:8989` (default, configurable; supports HTTPS)
- **Subsonic API** — port `4533` (default, configurable) for clients like Symfonium, DSub, Ultrasonic
- **Discovery** — mDNS/Avahi means `http://<machine>.local:8989` works on the LAN

## 🖥️ Platforms

| Platform | Status |
|----------|--------|
| **Linux** | ✅ Primary target (incl. Raspberry Pi 5 kiosk appliance — see [`deploy/pi5/`](deploy/pi5/)) |
| **Windows** | ✅ Supported (self-contained GStreamer bundle) |
| **macOS** | ⚠️ Capable; less tested |

> CD ripping currently uses Linux `ioctl` calls and is Linux-only.

## ⚙️ Tech Stack

**.NET 10** · **Avalonia 12** · **ReactiveUI** · **EF Core + SQLite** · **GStreamer** (gstreamer-sharp) · **Lucene.NET** · **TagLibSharp** · **Chromaprint / AcoustID / MusicBrainz** · **Serilog** · **Angular 19** · **AudioMuse** (Ollama / Gemini)

## 🤝 Contributing

Contributions are welcome. A few things worth knowing before you open a PR:

- Read [`CLAUDE.md`](CLAUDE.md) — the project has firm rules on visibility (`internal` by default), change hygiene (prefer changes that make the codebase *smaller*), and the staging/commit repository pattern.
- Keep changes scoped to one responsibility, and delete what a change orphans in the same commit.
- Run `dotnet test` before submitting.

Bug reports and feature requests via [GitHub Issues](https://github.com/Dame1701/Aurena/issues).

## 📄 License

No license has been declared yet. Until a `LICENSE` file is added, all rights are reserved by the author. _(If you intend this to be open source, add a license — MIT or GPL-3.0 are common choices for a project like this.)_
