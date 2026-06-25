# Aurena — Showcase Page Copy

> Ready-to-build copy for the single-page Aurena showcase site (Claude Design / GitHub Pages).
> Each section below is written to drop straight into a page builder. `[[ screenshot: … ]]`
> markers show where to place images. Tone: lively, confident, made for people who love music.

---

## 🦸 Hero

**Eyebrow:** Free · Local-first · Cross-platform

# Own your music. Play it anywhere.

### A modular music player and library manager for people who actually *care* about their collection — from lossless FLAC to Commodore 64 SID, on your desktop, your phone, and your hi-fi.

[ **Download free** ]  [ See the features ↓ ]

`[[ screenshot: hero — the album wall / now-playing view, full bleed ]]`

> **Not another streaming app.** Aurena lives on *your* hardware, manages *your* files, and answers to nobody's recommendation engine. Your library never leaves your network.

---

## ⚡ One app that does it all

Plenty of players nail one or two of these. Aurena's pitch is simpler: **you shouldn't
need five apps to manage one collection.** It pulls the things you'd normally chase across
a streaming app, a tagger, a chiptune player and a self-hosted server into a single,
local-first package — and does each one properly.

| | |
|---|---|
| 💿 **Retro formats as first-class citizens** | This is the one almost nobody does: cycle-accurate C64 SID *and* 100+ tracker/module formats, scanned, searchable and playlist-able right alongside your FLACs — not bolted on as a playback plugin. |
| 🥧 **A hi-fi appliance on a Raspberry Pi** | Boots a Pi 5 straight into Aurena — no desktop needed — for a dedicated music system you drive from the TV or your phone. The kind of thing you'd normally buy a £500 streamer for. |
| 🤖 **Playlists from a plain-English vibe** | Describe what you want and Aurena builds it from the *actual sound* of your tracks, not just tags — running fully private on a local Ollama, or on Gemini if you prefer. |
| 🎚️ **An EQ that drives itself** | A 10-band EQ that reads the *genre* of each track and resolves the curve for you on every change — hundreds of genres mapped to tuned presets. Set it and forget it. |
| 🛡️ **Metadata that survives** | A sidecar layer keeps your hard-won corrections *next to your files*, so they **don't get wiped** when tags are rewritten or a disc is re-ripped. |
| 📱 **The whole app, on every screen** | A built-in web UI *plus* a real Subsonic-compatible server, with live desktop ⇄ web sync — stream your collection on any phone, with the clients you already love. |
| 🎉 **A party jukebox built in** | Guests queue tracks from their own phones, with per-person cooldowns so nobody hogs the decks. |
| 🏠 **Local-first, no strings** | Your music, your metadata, your machine. No accounts, no cloud lock-in, no subscription — and free to use. |
| 🧩 **Modular by design** | A lean core that loads features as plugins — so it stays fast and focused instead of bloating. |

**Any one of these you can find elsewhere. All of them, working together, on hardware you
own? That's Aurena.**

---

## 🎚️ Sound you can trust

**It has to sound right first. Everything else is secondary.**

Aurena's playback chain is built on GStreamer and tuned for serious listening:

- **Gapless advancement** — live albums, DJ mixes and concept records flow track-to-track with no silence punched into the seams.
- **Configurable crossfade** — overlap one track into the next over a window you choose; behaves identically across normal albums *and* retro formats.
- **VU & spectrum metering** — real-time visuals for people who like to *watch* the music too.
- **Smooth interpolated seek** — scrubbing feels fluid, not steppy.
- **Plays everything** — lossless FLAC to everyday MP3/AAC/OGG, no fuss.

`[[ screenshot: now-playing with VU/spectrum meters and seek bar ]]`

### 🎛️ A 10-band EQ that can drive itself

Drag the bands live, pick a preset — or switch on **Auto mode** and let Aurena read the *genres* of what's playing and resolve the curve for you on every track change. A big alias table means "shoegaze", "madchester", "techno" and hundreds more all map to tuned curves. When a track spans genres, you choose how the curves blend.

`[[ screenshot: 10-band EQ with Auto mode badge ]]`

---

## 📚 A library built for real collections

**Multi-root. Multi-disc. Big. Fast.**

- **Media Pools** — register multiple roots (local drives, NAS shares, external disks); Aurena treats them as one unified library.
- **Background incremental scanning** — drop in new files and they're picked up automatically, with live status — no forced full rescans.
- **Album grid & list** — browse a wall of artwork or a dense, scannable list.
- **Multi-disc done right** — box sets are modelled properly, not flattened into one blob.
- **Proper artwork management** — folder-synced cover art and caching, not fragile embedded-only tags.
- **Fast fuzzy full-text search** — Lucene-backed, so typos and near-misses still find the track.
- **Album tools** — merge releases that scanned separately, fix bad durations, reveal files on disk.

`[[ screenshot: album grid / library view ]]`

---

## 🔎 Metadata that actually sticks

**This is where collectors live — and where Aurena shines.**

- **Acoustic fingerprinting** — Chromaprint generates a fingerprint of every track (Linux, Windows, macOS).
- **AcoustID → MusicBrainz lookup** — fingerprints resolve to full MusicBrainz metadata, with **confidence scoring** so you can see how sure a match is.
- **In-app status indicators** — icons and tooltips show fingerprint state, match confidence and last-scan date right in the track view.
- **Sidecar metadata system** — a per-track and per-album layer stored alongside your files. **Your edits survive tag rewrites** — re-tagging or re-ripping won't undo your work.
- **Dedicated editors** — clean, field-by-field track and album metadata editors.

`[[ screenshot: metadata editor with MusicBrainz confidence indicator ]]`

> **The killer detail:** dedicated taggers overwrite your files; library managers bury your edits in their own database. Aurena keeps corrections in a portable sidecar *next to the music* — human-readable, backed up when you back up the folder, and untouched when tags are rewritten.

---

## 💿 Retro & chiptune — emulated, not recorded

**Real emulation. Real formats. Treated like real music.**

- **Commodore 64 SID** — cycle-accurate playback that's **HVSC & STIL aware**, so the High Voltage SID Collection plays with its song-length and info metadata intact.
- **100+ tracker / module formats** — MOD, XM, IT, S3M and the wider libxmp family, plus **AHX/THX/HVL** and **TFMX**. If it came off an Amiga, Atari or a demoscene release, it probably plays.
- **First-class citizens** — retro tracks scan, browse, queue and go into **playlists** just like everything else. Mix a SID tune and a FLAC in the same playlist.

`[[ screenshot: retro formats browser / SID now-playing ]]`

---

## 💽 Get discs and long recordings in — cleanly

- **CD ripping** — MusicBrainz **disc-ID lookup** to identify the disc and pull its tracklist, fed through a CD-Paranoia-style pipeline for accurate reads. *(Linux-only.)*
- **Encoding profiles** — reusable encode settings for **FLAC, MP3, AAC and OGG**.
- **Track splitter** — break one long file (album rip, DJ set, tape/vinyl transfer) into tracks via **automatic silence detection** *and* a **visual timeline editor** for hand-placing split points.

`[[ screenshot: track splitter timeline editor ]]`

---

## 🎙️ Podcasts, built in

A full podcast client living right next to your music.

- **Discovery across two directories** — search both **iTunes** and **PodcastIndex**.
- **RSS subscriptions** — follow any standard podcast feed.
- **Offline downloads** — grab episodes for the commute.
- **Artwork & metadata** — handled with the same care as the music library.

`[[ screenshot: podcast subscriptions / episode list ]]`

---

## 📝 Playlists — hand-built or self-maintaining

- **Manual playlists** — curate by hand with drag-and-drop reordering.
- **Smart playlists** — define a playlist as a *query*: combine rules over name, album, artist, genre, duration, rating, play count, last played and date added — match **all** or **any**, sort, and cap the results.
- **They keep themselves current** — smart playlists re-run every time you open them, so "added in the last 14 days" and "not played in 6 months" roll forward on their own.
- **Live preview while editing** — see a running match count and sample tracks before you save.
- **Built-in sets** — Most Played, Recently Played, Never Played, Highest Rated, **Forgotten Favourites**, Recently Added.

### 🤖 …or just describe a vibe

**AI playlists** generate from the *actual sound* of your tracks (backed by AudioMuse), not just tags. Ask in plain English. Runs against a **local Ollama** server (fully private) or **Google Gemini** — your choice.

`[[ screenshot: smart playlist editor with live match count ]]`

---

## 📱 Your whole collection, on every screen

**Aurena keeps running on your desktop and serves the rest of your network.**

- **Built-in web UI** — open `http://your-machine.local:8989` from any phone, tablet or browser on the LAN. A modern Angular client.
- **Real-time desktop ⇄ web sync** — playback state, current track, volume and even the active theme are pushed live, so every screen stays in lockstep.
- **Subsonic-compatible server** — point **Symfonium, DSub, Ultrasonic** and friends at Aurena and stream your library with the apps you already use.
- **Everything stays on your hardware.** No cloud middleman.

`[[ screenshot: phone showing the remote web player next to the desktop ]]`

### 🎉 The Jukebox: turn any room into a request queue

Throwing a party? Let guests queue tracks from their own phones — they sign in with a name, and **per-user cooldowns** stop anyone hogging the queue. There's a dedicated "now playing" view for the room.

`[[ screenshot: jukebox guest request view on a phone ]]`

---

## 🥧 Raspberry Pi ready

**Turn a £60 board into a dedicated music system.**

Built for the Raspberry Pi 5 — turn an affordable single-board computer into a dedicated music system. It boots straight into Aurena, no desktop environment needed. Connect to your amp via HDMI, analogue, or Bluetooth, then drive it from your TV's kiosk interface or remotely from a phone, tablet, or laptop. Living-room centrepiece or fully headless — your call.

`[[ screenshot: Pi 5 hi-fi kiosk on a TV / now-playing on the big screen ]]`

---

## 🖥️ Runs where you do

| Platform | Status |
|---|---|
| **Linux** | ✅ Primary target — even runs as a Raspberry Pi 5 hi-fi kiosk appliance |
| **Windows** | ✅ Supported — audio runtime bundled, nothing extra to install |
| **macOS** | ✅ Fully supported, on par with Linux *(CD ripping is the one exception)* |

**Under the hood:** .NET 10 · Avalonia · ReactiveUI · EF Core + SQLite · GStreamer · Lucene.NET · TagLibSharp · Chromaprint / AcoustID / MusicBrainz · Angular web client.

---

## 🚀 Final call to action

# Stop renting your music library. Start owning it.

### Aurena is free. It's local-first. And it's built for people who give a damn about their collection.

[ **Download for Linux / Windows / macOS** ]  [ ⭐ Follow the project ]

_Found a bug or have an idea? Feedback directly shapes where Aurena goes next._
