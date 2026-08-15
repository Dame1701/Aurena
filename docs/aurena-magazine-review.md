# Aurena — reviewed

*A code-based, first-impressions review written as if for a computer music magazine — judged only on what the source actually implements, having never used the app.*

*A desktop music player that thinks it's also a server, a ripper, a synth-chip emulator and an AI assistant. Remarkably, it mostly is.*

Every so often a music application lands on the test bench that refuses to sit in a category. Aurena is one of those. On the surface it's a cross-platform desktop player (Avalonia UI, so Windows/macOS/Linux from one codebase). But crack the lid — 11 first-party plugins, ~2,000 source files, a GStreamer audio core hand-wired for gapless crossfade — and what you actually find is a *media platform* wearing a player's clothes. I went in blind, judged only by what the code does, and came away genuinely surprised more than once.

---

## The audio engine — ★★★★★ (9/10)

This is the part that earns respect fastest. Aurena doesn't lean on GStreamer's off-the-shelf playbin and call it a day. It runs a custom PCM bridge (`GStreamerPcmBridge`) with a hand-built sample-accurate crossfade mixer, its own PTS sample counter, discontinuity flagging, and a recovery path for pipeline stalls. There's a 10-band equaliser, a spectrum processor feeding a VU meter, and — the bit I didn't expect — **loudness normalisation done properly**: ReplayGain-style analysis with a provenance ladder (Deep analysis › ReplayGain tags › iTunes Sound Check), album-vs-track gain applied pre-EQ. That's Roon/Audirvana territory, and very few free players get within a mile of it.

The crossfade code in particular is real DSP engineering, not a fade-out/fade-in fudge — providers are pulled sample-aligned across block boundaries with carry-over buffers. It's the kind of thing that's invisible when it works and horrible when it doesn't, and someone clearly cared.

**Docked a point** only because it's GStreamer-bound, so audio quality is ultimately at the mercy of the platform's GStreamer build, and there's no sign of bit-perfect/exclusive-mode WASAPI/ASIO/CoreAudio routing that the audiophile crowd will ask about.

## Library & metadata management — ★★★★½ (9/10)

Serious stuff. AcoustID acoustic fingerprinting (via `fpcalc`), MusicBrainz lookups, and artwork fetched from *three* sources (Apple iTunes, Deezer, MusicBrainz) with a caching layer. Editable per-track and per-album "sidecar" metadata that survives re-scans. Full-text search is backed by **Lucene.Net** — an actual search index, not a `LIKE '%...%'` query — which is a level of engineering most players skip.

Storage is EF Core over a single SQLite file, per-plugin contexts. Clean and tidy, and there's even an automatic database backup/restore feature. The only caveat: single-file SQLite is a pragmatic choice that may sweat under *very* large (100k+ track) libraries the way Roon's purpose-built store wouldn't. For everyone else it's ideal.

## Format & retro support — ★★★★★ (9/10) — *the standout*

Standard formats via TagLib and GStreamer, fine. But Aurena also plays **chiptunes** — SID (C64), AY (ZX Spectrum/Amstrad), and ASAP/POKEY (Atari 8-bit) — through an embedded NostalgicPlayer-derived engine with its own PCM mixer and per-machine emulation (there's a literal Z80 in there for the AY driver). It treats a subsong-laden `.sid` as a first-class library citizen, right down to loudness analysis.

I cannot name a mainstream music player that ships this. It's a love letter to the demoscene bolted onto a modern library manager, and it's wonderful. If you have a folder of HVSC SIDs you've been babysitting in a separate emulator for 20 years, this alone is worth the download.

## The AI assistant — ★★★★ (8/10) — *ahead of the curve*

Aurena exposes its own **MCP (Model Context Protocol) server** and drives a **local LLM via Ollama** through a proper agent loop — bounded iteration cap, real tool execution, and (nicely) it reports what *actually* ran rather than trusting the model's narration. The tool surface is sensible and music-shaped: `play`, `play_artist`, `play_genre`, `browse_genres`, volume, transport. The system prompt shows real thought about intent-routing ("play some Pink Floyd" → artist mix; "put on some jazz" → genre).

This is genuinely more modern than what Plex or Roon offer today. **Marked down** on two honest points: it's entirely dependent on you running a local Ollama model (setup friction, and quality is only as good as the small model you can run), and a 6-turn history window is deliberately modest. It's a brilliant foundation more than a finished Alexa-killer — but it's the right architecture, built the right way.

## Server, streaming & remote control — ★★★★ (8/10)

Here's where "player" undersells it. Aurena is *also* a **Subsonic-compatible server** — a full endpoint suite (browsing, albums, playlists, search, genres, streaming with on-the-fly transcoding and seekable cache). That means it federates with the entire existing ecosystem of Subsonic mobile apps (DSub, play:Sub, Symfonium, etc.), which is a smart move: it gets a mobile story for free rather than shipping a half-baked companion app. There's also an Angular-based web remote (prerendered, SSE for live updates) and QR-code pairing.

So one install is desktop player + streaming server + web client. That convergence is unusual and, frankly, clever. Scrobbling to both Last.fm *and* ListenBrainz is wired in.

## Ripping, encoding & transformation — ★★★★ (7.5/10)

A proper built-in **CD ripper** with **silence-detection track splitting** and waveform display, plus multi-format encoding (MP3/AAC/FLAC/OGG) with per-format settings profiles, and a collection exporter. This is Exact-Audio-Copy-meets-a-CUE-splitter living inside your player. Excellent scope.

**The honest asterisk:** the disc service is implemented for **Linux only** (`LinuxDiscService`; Windows/macOS fall back to a `NullDiscService`). So the headline ripping feature — as the code stands — is a Linux privilege. Encoding and splitting are cross-platform; physical ripping is not (yet).

## Plugin architecture & code quality — ★★★★½ (9/10)

Under the bonnet this is disciplined work. A strict plugin boundary model (plugins never reference each other; shared vocabulary sinks below), an event bus with build-enforced immutability and threading analyzers (custom Roslyn analyzers actually *fail the build* if you put a mutable payload on the bus or write UI state off the UI thread), and typed IDs via source generators. There are **~1,850 test methods across 317 test files** — this is not a weekend prototype's test culture.

The engineering *rigour* here outclasses most commercial media software I've reviewed. It reads like a team codebase, even though the copyright says one name.

---

## How it stacks up against the competition

**Better than the field at:**

- **Breadth of convergence** — nothing else is simultaneously a DSP-grade player, a Subsonic server, a ripper and an AI-controlled assistant in one process.
- **Retro/chiptune** — essentially uncontested.
- **AI control** — architecturally ahead of Roon and Plex right now.
- **Loudness/metadata depth** — punches at Roon/Audirvana level for free.

**Where it's weaker:**

- **Streaming services** — no Spotify/Tidal/Qobuz integration visible. This is a local-first / self-hosted world, like Navidrome or foobar2000, not a Roon-with-Tidal replacement.
- **Multiroom** — no sign of Roon-style synchronised RAAT zones.
- **Platform parity** — CD ripping and the kiosk mode (which shells out to `pactl`/`nmcli`) are Linux-centric; the experience is uneven across OSes.
- **Maturity/polish risk** — the ambition is enormous and the surface area vast for what looks like a solo (heavily AI-assisted) effort. Breadth that wide is hard to keep uniformly bug-free, and it lacks the QA army behind a Plex or Roon.
- **Assistant setup** — the Ollama dependency is a real barrier for non-technical users.

---

## Verdict — ★★★★½ (8.5/10)

> **Aurena is the most ambitious music application I've reviewed in a long time, and one of the most technically impressive.** It is, in the same breath, an audiophile-grade local player, a self-hosted streaming server, a CD-ripping metadata workshop, a chiptune museum and an AI-driven jukebox — and the code backing all of it is unusually rigorous. It won't replace Roon-plus-Tidal for the streaming crowd, its rougher platform edges betray a young project spread very thin, and the AI needs a technical owner to shine. But for the self-hoster, the tinkerer, the demoscene romantic, or anyone who has ever wished foobar2000 also ran a server and understood plain English — there is nothing quite like it.
>
> **Run it for:** the retro engine, the loudness/metadata depth, the sheer "it does *that* too?" factor.
> **Wait if:** you need streaming services, synchronised multiroom, or one-click polish across all three OSes.

*A rough-edged, wildly over-delivering labour of love — and easily the most interesting thing on the bench this issue.*

---

### Reviewer's caveats

Features were judged from what the code *implements*, so a few limitations noted above (Linux-only ripping/kiosk) are current-state observations that may already have roadmap fixes. Real-world *stability and UX feel* can't be judged from source alone — that needs the app running.

### Ratings at a glance

| Area | Score |
|------|-------|
| Audio engine | 9/10 |
| Library & metadata | 9/10 |
| Format & retro support | 9/10 |
| AI assistant | 8/10 |
| Server, streaming & remote | 8/10 |
| Ripping, encoding & transformation | 7.5/10 |
| Plugin architecture & code quality | 9/10 |
| **Overall** | **8.5/10** |
