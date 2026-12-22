<div align="center">

<img src="../Aurena.App/Assets/aurena-icon.png" alt="Aurena" width="96" />

# Aurena — Feature Summary (competitive comparison)

**Own your music. Play it anywhere.**

</div>

---

This is a condensed, **significance-ordered** view of Aurena's features, written for
comparing Aurena against other players and library managers on the market
(Plex/Plexamp, Roon, foobar2000, MusicBee, Navidrome / Subsonic servers, Kodi, Jellyfin).
Features are grouped most → least significant as market differentiators; each note says how
Aurena stacks up. For the full, prose feature list see [FEATURES.md](FEATURES.md).

---

## Tier 1 — Core differentiators (lead with these)

1. **Local-first, own-your-library model** — no cloud dependency, no subscription, no account. Your files, metadata, and hardware. *(vs. streaming services and Plex's cloud-tethered model.)*
2. **Serious playback engine** — GStreamer-based; gapless advancement, configurable crossfade (default 3 s), independent **Shuffle** and tri-state **Repeat** (off → stop / all / one), true lossless→lossy coverage (FLAC, ALAC, WavPack, APE, TTA, AIFF, WAV → MP3, AAC, OGG, Opus, Musepack, WMA). *(Matches audiophile players; beats most server apps.)*
3. **Genre-aware Auto-EQ** — 10-band real-time graphic EQ with an **Auto mode** that reads the genres of what's playing and resolves a curve per track change, with a large genre alias table and blend strategies. *(Genuinely rare — most players offer only a static manual EQ.)*
4. **Loudness / ReplayGain normalisation** — per-track and per-album loudness analysis with playback gain (track vs. album mode), provenance-aware (Deep analysis › ReplayGain tags › Sound Check). *(Matches foobar2000/Roon-tier volume levelling.)*
5. **Retro & chiptune as first-class citizens** — cycle-accurate **C64 SID** (HVSC/STIL aware), **100+ tracker/module formats** (MOD/XM/IT/S3M/AHX/TFMX…), and **AY-3-8910** (ZX Spectrum/Amstrad CPC via bundled Z80 emulator). They scan, browse, queue, and go in playlists like any track. *(No mainstream player does this — a category-defining feature.)*
6. **Acoustic fingerprinting + MusicBrainz identification** — Chromaprint → AcoustID → MusicBrainz with **confidence scoring** and in-app status indicators. *(Comparable to MusicBrainz Picard, but built into the player.)*
7. **Sidecar metadata that survives tag rewrites** — per-track/album metadata layer stored alongside files; corrections persist through re-tagging or re-ripping. *(A real collector pain-point most tools ignore.)*

## Tier 2 — Strong, comparison-winning features

8. **Remote web UI (mobile-first PWA)** — installable full-screen web app at `http://<machine>.local:8989`, real-time desktop⇄web sync over SSE (playback, track, volume, theme). *(Comparable to Plexamp/Navidrome web clients.)*
9. **Subsonic-compatible API** — works with Symfonium, DSub, Ultrasonic, etc. for streaming on the go, incl. on-the-fly transcoding and cross-device queue resume (`savePlayQueue`/`getPlayQueue`). *(Direct parity with Navidrome/Airsonic ecosystem.)*
10. **Outbound scrobbling — Last.fm + ListenBrainz** — both services at once, from desktop *and* phone plays, over a durable per-target SQLite outbox with backoff + dead-lettering that survives outages and restarts. Last.fm connects with a password-free in-app browser handshake. *(Matches the scrobbling MusicBee/foobar bolt on via plugins — built in here, and desktop + Subsonic plays flow through one stream.)*
11. **Jukebox / party mode** — guests queue requests from their phones with sign-in and configurable per-user cooldowns; dedicated "now playing" room view. *(Distinctive social feature; few competitors have it.)*
12. **AI natural-language playlists** — describe a vibe, get a playlist built from the *actual sound* of your tracks (AudioMuse), via local Ollama or Google Gemini. *(Plexamp "Sonic Sage" is the closest analogue — but Aurena runs fully local/private.)*
13. **Conversational AI assistant + MCP server** — local-Ollama agent that drives real transport/discovery/library controls; exposes the same over a loopback Model Context Protocol endpoint for external MCP clients. *(Essentially unique in this product category.)*
14. **Smart (rule-driven) playlists** — query-based playlists over name/album/artist/genre/duration/rating/play-count/last-played/date-added; AND/OR, multi-sort, caps, live-preview match count, auto-refreshing membership, plus built-in sets (Most Played, Forgotten Favourites, etc.). *(Matches MusicBee/foobar; beats server apps.)*
15. **CD ripping & encoding pipeline** — MusicBrainz disc-ID lookup + CD-Paranoia-style ripping, reusable FLAC/MP3/AAC/OGG/Opus/AIFF/WavPack encode profiles. *(Linux-only ripping; matches dedicated rippers like EAC/dbPoweramp in intent.)*
16. **Track splitter** — split long files (album rips, DJ sets, tape/vinyl transfers) via automatic silence detection **and** a visual timeline editor.
17. **Full podcast client** — iTunes + PodcastIndex discovery, RSS subscriptions, episode browsing, offline downloads.

## Tier 3 — Solid supporting features

18. **Dynamic "Up Next" play queue** — Play Next / Add to Queue on any track row across Albums, Playlists and Retro; an editable queue that drains, then resumes the active collection exactly where it left off; transport flyout with per-item remove/clear, and it survives relaunch. *(The queue model Plexamp/foobar users expect.)*
19. **Playlist import & export** — import an `.m3u8` as a *linked* playlist (no copy, tracks referenced in place), and export any collection as a portable, self-contained folder (relative-path `.m3u8` + media, optional `.zip` bundle) that foobar2000/VLC/MusicBee/Plex open cleanly.
20. **Favourites ("love")** — a first-class favourite concept alongside ratings, with a desktop heart toggle on album/retro/playlist rows, live phone⇄desktop sync, and Subsonic `star`/`unstar`/`getStarred`.
21. **Media Pools** — multiple library roots (local/NAS/external) unified into one library, with background incremental scanning and live scan status.
22. **Multi-disc / box-set support** — modelled properly, not flattened.
23. **Fast fuzzy full-text search** — Lucene.NET-backed, typo-tolerant, across the whole library, with a recent-searches flyout.
24. **Proper artwork management** — folder-synced cover art with caching, not fragile embedded-only tags.
25. **Album tools** — merge mis-split albums, fix incorrect durations, reveal-in-file-manager, and "Open source" to jump from a queued/playlist/search row back to its owning collection.
26. **Tag write-back** — push corrected sidecar metadata back into real file tags on demand.
27. **Per-track ratings & automatic play history** — 1–5 ratings, play counts, last-played, all feeding smart playlists.
28. **VU & spectrum metering + smooth interpolated seek bar.**

## Tier 4 — Personalisation & platform

29. **Full skinning system** — user `.skin` packs restyling colours, surfaces (images/translucency), fonts, ornament borders, and layout; import a skin from anywhere, live-reload authoring, hot folder-watch, light/dark variants, custom accent. *(Far deeper than the theme support in most competitors.)*
30. **Light/dark themes + custom accent colour**, smooth UI cross-fade transitions.
31. **Raspberry Pi hi-fi kiosk / appliance mode** — dedicated boot mode with Wi-Fi setup, Bluetooth audio pairing, audio-output device selection, display/resolution and power control. *(A distinct hardware-appliance play; comparable to moOde/Volumio territory but integrated.)*
32. **Cross-platform** — Linux (primary, incl. Pi kiosk), Windows (bundled audio runtime), macOS (system GStreamer; no CD ripping).
33. **Email/SMTP integration** — for jukebox notifications, with in-app connection test.

## Tier 5 — Architecture (for technical / reviewer audiences)

34. **Modular plugin host** — small core loads independent plugins sharing one DI container; features cleanly isolated, core stays lean.
35. **Modern stack** — .NET 10, Avalonia + ReactiveUI, EF Core + SQLite (per-plugin contexts, compiled models), GStreamer, Lucene.NET, TagLibSharp, Angular web client.
36. **Node-based workflow engine** — composable pipelines (scan, fingerprint, rip, encode, export, loudness-analyse) underpinning the library operations.

---

## Competitive summary

Aurena's standout, hard-to-match features are **#3 Auto-EQ**, **#5 retro/chiptune first-class
support**, **#12–13 local AI playlists + MCP assistant**, **#7 tag-surviving sidecar metadata**,
and **#11 jukebox** — that cluster is what no single competitor (Plexamp, Roon, MusicBee,
Navidrome) offers together.

Where Aurena is at **parity** rather than ahead: Subsonic API, scrobbling, podcasts, smart
playlists, the Up Next queue, and CD ripping.
