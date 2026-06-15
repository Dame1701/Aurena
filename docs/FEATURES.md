<div align="center">

<img src="../Aurena/Assets/aurena-icon.png" alt="Aurena" width="96" />

# Aurena — Features

**Own your music. Play it anywhere.**

_A modular, cross-platform music player and library manager for serious listeners and collectors._

</div>

---

Aurena is a local-first desktop music application built around the things collectors actually care about: clean metadata, proper artwork, real format coverage, and a playback chain you can trust. Underneath the friendly surface is a modular plugin host — each capability below is a self-contained unit, so the app stays lean and the features stay cleanly separated.

This document is the full, current feature list. For the short version, see the [README](../README.md).

---

## 🎚️ Playback & the sound engine

The part that matters most: how it actually sounds.

- **High-quality playback engine** — built on GStreamer, with the native runtime bundled on Windows and driven from your system install on Linux/macOS. Plays everything from lossless FLAC to everyday MP3/AAC/OGG without fuss.
- **Gapless advancement** — live albums, DJ mixes, and concept records run track-to-track with no silence punched into the seams.
- **Configurable crossfade** — overlap one track into the next over a window you choose (default 3 s), with the outgoing track fading down as the incoming one fades up. Tuned to behave identically across regular albums and retro/chiptune formats.
- **VU & spectrum metering** — real-time visual feedback on what's leaving the engine, for the people who like to *watch* the music as well as hear it.
- **Smooth interpolated seek bar** — position updates are interpolated between engine ticks, so scrubbing and progress feel fluid rather than steppy.
- **Per-track ratings** — rate tracks 1–5; ratings are cached in memory for instant response and persisted in the background.
- **A pluggable engine model** — albums, retro formats, and other sources each contribute their own playback engine behind one routing layer, so every source gets the same crossfade, metering, and EQ treatment.

## 🎛️ Equaliser & audio processing

A 10-band EQ that you can drive by hand — or let the music drive for you.

- **10-band real-time graphic EQ** — drag the bands live; changes apply to the running stream immediately.
- **Three EQ modes:**
  - **Off** — true bypass, flat response regardless of saved gains.
  - **Manual** — your saved curve, or any preset you pick.
  - **Auto** — Aurena reads the genres of what's playing and resolves an EQ curve for you on every track change.
- **Genre-aware Auto-EQ** — a curated preset catalogue maps genres (with a large alias table — "britpop", "shoegaze", "madchester", "house", "techno" and many more all resolve correctly) to tuned curves.
- **Blend strategies** — when a track spans several genres, choose how the curves combine: take the single best match, average the top two band-by-band, or average them all.
- **Built-in presets** — Flat, Rock, Pop, Punk and more, ready to apply or use as a starting point for your own curve.

## 📚 Library & collection management

Designed for real collections — multi-root, multi-disc, and big.

- **Media Pools** — register multiple library roots (local drives, NAS shares, external disks) and Aurena treats them as one unified library. Default pool sorts first, the rest alphabetically.
- **Background incremental scanning** — add or change files and Aurena picks them up incrementally in the background, with live scan status, rather than forcing a full rescan.
- **Album grid & list views** — browse a wall of artwork or a dense list, whichever suits the moment.
- **Multi-disc support** — box sets and multi-disc releases are modelled properly instead of being flattened into one blob.
- **Proper artwork management** — dedicated cover-art handling and caching, with folder-synced artwork rather than fragile embedded-only tags.
- **Fast fuzzy full-text search** — Lucene.NET-backed search across the library, with fuzzy matching so near-misses and typos still find the track.
- **Reveal in file manager** — jump straight from a track or podcast file to its location on disk.
- **Album tools** — merge albums that scanned as separate releases, and fix incorrect track durations, without leaving the app.

## 🔎 Metadata, tagging & fingerprinting

Identify what you have, and keep your edits even when tags get rewritten.

- **Acoustic fingerprinting** — Chromaprint (`fpcalc`) generates an acoustic fingerprint of each track. Works on Linux, Windows, and macOS.
- **AcoustID → MusicBrainz lookup** — fingerprints resolve to AcoustID and then to full MusicBrainz metadata, with **confidence scoring** so you can see how sure a match is.
- **In-app confidence & status indicators** — icons and tooltips show fingerprint state, match confidence, and last-scan date right in the track view.
- **Sidecar metadata system** — a per-track (and per-album) metadata layer stored alongside your files. Your corrections **survive tag rewrites** — re-tagging or re-ripping won't wipe the work you've put in.
- **Sidecar editors** — dedicated editors for track and album metadata, field by field.

## 💿 Retro & chiptune

Proper emulation, not lossy recordings of it.

- **Commodore 64 SID emulation** — cycle-accurate SID playback that's **HVSC and STIL aware**, so the High Voltage SID Collection plays with its song-length and info metadata intact. Handles `.sid`, `.c64`, `.mus`, `.str`, `.prg`.
- **100+ tracker / module formats** — powered by a NostalgicPlayer agent stack: MOD, XM, IT, S3M and the wider libxmp family, plus **AHX/THX/HVL** and **TFMX**. If it came off an Amiga, Atari, or a demoscene release, it probably plays.
- **First-class library citizens** — retro tracks scan, browse, queue, and now support **playlists** just like the rest of your collection.
- **Configurable SID engine** — dedicated settings for the SID emulation behaviour.

## 💽 CD ripping, encoding & track splitting

Get discs and long recordings into your library, cleanly.

- **CD ripping pipeline** — MusicBrainz **disc-ID lookup** to identify the disc and pull its tracklist, fed through a CD-Paranoia-style ripping pipeline for accurate reads. _(Ripping is Linux-only — it uses low-level `ioctl` drive access. Not available on macOS or Windows.)_
- **Encoding profiles** — define reusable encode settings for **FLAC, MP3, AAC, and OGG**, and apply them to rips and conversions. Profile settings appear only when a format is selected, so the UI stays clean.
- **Track splitter** — break a single long file (album rip, DJ set, tape or vinyl transfer) into individual tracks via:
  - **Automatic silence detection**, and
  - a **visual timeline editor** for placing and nudging split points by hand.

## 🎙️ Podcasts

A full podcast client, built in.

- **Discovery across two directories** — search both the **iTunes** directory and **PodcastIndex** for shows.
- **RSS feed reader** — subscribe to any standard podcast RSS feed.
- **Subscriptions & episode browsing** — manage the shows you follow and drill into episode detail.
- **Episode downloads** — download episodes for offline listening, managed by a dedicated download service.
- **Artwork & metadata** — show and episode artwork handled the same careful way as the music library.

## 🤖 AI playlists

Describe a vibe; get a playlist built from the actual sound of your tracks.

- **Natural-language playlist generation** — ask for what you want in plain English and Aurena builds a playlist from your own library.
- **Sound-aware** — generation is backed by AudioMuse, working from the actual sonic characteristics of your tracks rather than tags alone.
- **Your choice of model provider** — run it against a **local Ollama** server (fully private, nothing leaves your machine) or **Google Gemini**, configurable in settings with a built-in connection verifier.

## 📝 Playlists

Hand-built or rule-driven — and the rule-driven ones keep themselves current.

- **Manual playlists** — build and curate playlists by hand with drag-and-drop reordering.
- **Smart playlists** — define a playlist as a *query* instead of a fixed list. Combine rules over **track name, album, artist, genre, duration, rating, play count, last played, and date added**, matching **all** rules (AND) or **any** of them (OR), then **sort** by one or more of those properties and **cap** the result (50/100/500 or unlimited).
- **Auto-refreshing membership** — a smart playlist re-runs its query every time it's opened or selected, so it always reflects the current library: newly added tracks appear, play counts and ratings update, and relative date windows ("added in the last 14 days", "not played in 6 months") roll forward on their own.
- **Live preview while editing** — the editor tests a definition as you build it, showing a running **match count** and a sample of the tracks it selects before you save.
- **Built-in smart playlists** — ready-to-use, read-only sets that work out of the box: **Most Played**, **Recently Played**, **Never Played**, **Highest Rated**, **Forgotten Favourites** (loved but not heard in a while), and **Recently Added**.
- **Convert to a static playlist** — snapshot a smart (or built-in) playlist's current tracks into an ordinary manual playlist you can reorder and prune.
- **Copy any playlist** — duplicate a manual playlist's tracks, or a smart playlist's query, as an editable starting point.
- **Automatic play history** — play counts and last-played times are recorded as you listen and feed the play-count and last-played rules, with no manual upkeep.
- **Mixed-source** — combine regular library tracks and retro/chiptune tracks in the same playlist.
- **Exposed remotely** — playlists are available over the web UI and the Subsonic API, not just on the desktop.

> Looking for natural-language, sound-aware generation? See **🤖 AI playlists** above.

## 🌐 Remote, web & streaming

Aurena keeps running on your desktop and serves the rest of your network.

- **Built-in web UI** — open `http://<your-machine>.local:8989` from any phone, tablet, or browser on the LAN. Built as a modern Angular client.
- **Real-time desktop ⇄ web sync** — playback state, the current track, volume, and even the active theme are pushed live over Server-Sent Events, so the web UI and desktop stay in lockstep.
- **Jukebox — the party feature** — let guests queue requests from their own phones. Guests sign in with a name and email, and **per-user cooldowns** (configurable; on by default) stop any one person from hogging the queue. There's a dedicated "now playing" view for the room.
- **Subsonic-compatible API** — point standard Subsonic clients (Symfonium, DSub, Ultrasonic, and friends) at Aurena and stream your collection on the go. Covers library browsing and playlists.
- **Email/SMTP integration** — configurable SMTP for jukebox-related notifications, with an in-app connection test.
- **Everything stays on your hardware** — the web UI, jukebox, and Subsonic endpoint all serve from your machine. Your library never leaves your network.

## 🎨 Personalisation

- **Light & dark themes** — switch the whole app between light and dark.
- **Custom accent colour** — set the accent colour to taste.
- **Smooth UI transitions** — editors and tabs fade in and out as panels open and close, for a calmer, more polished feel.

## 🧱 Architecture & platform

For the technically curious — why it's built the way it is.

- **Modular plugin host** — a small core host loads independent plugins (library/albums, retro formats, CD ripping & encoding, podcasts, jukebox, playlists) as separate units sharing one DI container. Features stay cleanly separated; the core stays lean.
- **Per-plugin data isolation** — each plugin owns its own EF Core context over a single shared SQLite file, with **compiled models** for fast startup.
- **Modern stack** — **.NET 10**, **Avalonia** UI with **ReactiveUI**, **EF Core + SQLite**, **GStreamer** audio, **Lucene.NET** search, **TagLibSharp** tagging, **Chromaprint / AcoustID / MusicBrainz** identification, and an **Angular** web client.
- **Cross-platform:**

  | Platform | Status |
  |----------|--------|
  | **Linux** | ✅ Primary target (incl. Raspberry Pi 5 hi-fi kiosk appliance) |
  | **Windows** | ✅ Supported (self-contained audio bundle) |
  | **macOS** | ✅ Fully supported, on par with Linux (system GStreamer; no CD ripping) |

- **Local-first & free** — Aurena is free to use. Your collection, your metadata, your hardware.

---

<div align="center">

_Found a bug or have a feature idea? Reports and suggestions directly shape where Aurena goes next._

</div>
