# Aurena — Competitive Feature Review

**Date:** 2026-09-12
**Method:** Read from the codebase directly, not from `README.md`, `docs/FEATURES.md` or any planning
document. Where this review disagrees with those, the code is the authority and the discrepancy is
called out below.
**Version reviewed:** `1.1.0` (`Directory.Build.props`), branch `main` at `3bb4c5f1`.

---

## 1. Measured state of the repository

| Measure | Value |
| --- | --- |
| First-party C# | ~144,400 lines (excludes the vendored Avalonia fork, the NostalgicPlayer agents/ports, compiled EF models and migrations) |
| Test methods | 2,314 `[Fact]`/`[Theory]` across 360 test files |
| XAML views/controls | 141 |
| Commits | 1,712 total; 157 in the last 60 days |
| Full-solution build | **0 errors**, 167 warnings, ~30s |

## 2. Architecture as built

A genuine plugin host. `Aurena/Plugins/PluginManager.cs` enumerates a plugins directory, does
`Assembly.LoadFrom` per directory, finds the single `IPluginRegistration` implementation and composes it
into one `ServiceCollection`. The UI half is a separate optional contract (`IPluginViewRegistration`) so a
headless host never loads Avalonia.

Eleven plugins ship:

- **Core:** Playlists, Subsonic, RemoteWeb, Assistant, Kiosk
- **Feature:** Albums, RetroFormats, Podcast, AudioTransformation, Jukebox, Scrobbling

Each owns its own EF Core `DbContext` over a single SQLite file, with compiled models. Cross-plugin
contribution contracts live in `Aurena.Extensibility` and carry no behaviour: `IGlobalSearchProvider`,
`IPostScanContributor`, `IBadgeCatalogContributor`, `IOnboardingStep`, `ICollectionExportContributor`,
`IAlbumIngestionContributor`, `IPoolContentContributor`.

The boundaries are machine-enforced, not just documented — `AUREVT001` (bus payload immutability),
`AURBUS001`/`AURBUS002` (bus lane ownership), `AURID001` (typed ids), plus a UI-thread marshalling
analyzer and an event-classification assert run from every test project.

## 3. Verified feature surface

### Library management
Media Pools as multiple roots, including network pools — `MacShareMounter`, `WindowsShareMounter` and
`LinuxShareMounter` build real `mount_smbfs` / `net use` / `mount -t cifs|nfs` invocations, with a
reachability model that defers offline pools rather than erroring them. Incremental scanning keyed on a
per-file signature. Lucene.NET full-text index (`LuceneTextIndex`). Badge/facet filtering contributed per
plugin. Multi-disc grouping. Scan concurrency derived from real physical core counts per OS.

### Metadata
Chromaprint `fpcalc` → AcoustID → MusicBrainz, with release matching and a confidence dialog
(`FingerprintMatchDialog`). JSON sidecars (`AlbumSidecar`, `TrackSidecar`) that survive tag rewrites.
Artwork from MusicBrainz, Deezer and Apple iTunes. Library tools: album merge, duration fix, filename
sync, tag writeback as a workflow node.

### Playback
GStreamer. Ten-band EQ with a genre-driven auto mode (`GenrePresetResolver` + `PresetGainBlender`).
`CrossfadeOrchestrator`. Loudness normalisation with a provenance ladder (Deep > ReplayGain > Sound
Check) and album-vs-track modes driving `IPcmBridge.LoudnessGain` pre-EQ. Spectrum and VU metering.
Persisted play queue with shuffle/repeat/queue navigator decorators.

### Playlists
Manual and smart. The smart-playlist rule model (`QueryNode`/`RuleGroup`/`Rule`) supports arbitrary
AND/OR nesting and serialises polymorphically; 9 queryable properties; 6 built-ins (Most Played, Recently
Played, Never Played, Highest Rated, Forgotten Favourites, Recently Added). M3U import as *linked*
playlists. AI generation via an external AudioMuse-AI server.

### Workflow engine
Persisted, resumable, crash-recovering, reflection-discovered. 13 nodes:
`file-copy`, `verify-sources`, and the pool/scoped loudness analysis nodes in the engine; `cd-rip`,
`encode`, `write-playlist`, `zip-bundle`, `write-tags`, `artwork-scan`, `retro-render`,
`album-cleanup`/`album-db-store`/`album-finalise`/`album-pointer-flip`, `podcast-cleanup`/
`podcast-pointer-flip` contributed by plugins. Scheduler plus `WorkflowRecoveryService`.

### Remote surface
40 Subsonic methods, twin-routed (`/rest/x` and `/rest/x.view`), advertising the OpenSubsonic
`apiKeyAuthentication` and `transcodeOffset` extensions. Transcode-on-stream with a seekable cache
(`SubsonicTranscodeCache`, `AudioStreamTranscoder`). Angular web UI (player, search, jukebox) driven over
SSE. QR pairing. Optional HTTPS with self-generated certificates.

### Retro / chiptune
47 registered agents (`RetroAgentRegistry`) — libxmp alone covers ~90 module formats. Full SID emulation
via LibSidPlayFp/reSID-fp, ASAP for Atari POKEY, HVSC/STIL detection, per-machine artwork tiles,
subsong handling, loudness analysis over rendered PCM.

### Appliance mode
A complete Raspberry Pi 5 kiosk: `NmcliWifiService`, `PactlAudioOutputService`, `BluetoothService`,
`KscreenDisplayService`, `SystemctlPowerService`, plus provisioning, install, update and log-collection
scripts and an autologin session under `deploy/pi5`.

### Operations
Automatic SQLite backups on a 6-hour `PeriodicTimer` with restart-based restore. All secrets in the OS
keychain (`OsSecretStore`). Packaging for AppImage, Flatpak, macOS DMG (with a notarisation path, itself
caveated in the script), Windows zip and a Pi image.

---

## 4. Gaps

Ordered by how much they cost the product.

1. **The audio pipeline is hard-coded to 44.1 kHz / S16LE stereo.** `AlbumPcmProvider` fixes its appsink
   caps at `audio/x-raw,format=S16LE,rate=44100,channels=2`, and the bridge is constructed as
   `Create(44100, 2)`. Every 24/96 file is resampled and truncated to CD quality. There is no exclusive /
   WASAPI / ASIO / CoreAudio-hog path, no DSD. This is the one place the code contradicts the product's
   own "serious playback / for serious listeners" positioning, and it is architectural — everything
   downstream assumes S16.
2. **Nine audio extensions** (`FileTypes.MusicExtensions`): mp3, ogg, wav, mp4, m4a, aac, flac, wma,
   opus. No APE, WavPack, AIFF, DSD, Musepack or TTA — several of which the stated collector audience
   holds.
3. **No artist-centric browse.** The desktop library is an album grid sorted by artist/album/year/date-
   added with badge filters and search. There is no artist page, artist image, bio or discography view,
   and `getArtistInfo`/`getArtistInfo2` return an empty stub over Subsonic.
4. **No lyrics.** No references anywhere in first-party code.
5. **Smart playlists are v1 in the UI.** Nine fields, and the editor only builds a single flat group even
   though the model supports nesting. Competitors expose 50+ fields.
6. **No file watcher and no scheduled rescan.** Backups are scheduled; library scans are not. The only
   `FileSystemWatcher` in the tree watches the skins folder.
7. **Subsonic is single-user** — one username/password in `SubsonicSettings`.
8. **Remote control endpoints are credential-free.** Stated explicitly at
   `Plugins/Core/RemoteWeb.Plugin/RemoteWebService.cs:163`. A deliberate LAN-trust model, but it has no
   opt-out.
9. **CD ripping is Linux-only.** `IDiscService` is a clean seam but only `LinuxDiscService` exists; the
   tab and its settings are not contributed on other platforms.
10. **No duplicate finder.**

### Documentation claims the code does not support

- **Gemini.** `README.md` states AI playlists are "backed by local Ollama or Google Gemini". There is no
  Gemini client in the codebase. The Assistant is Ollama-only, and AI playlist generation requires a
  *separate* AudioMuse-AI service to be running and to have already analysed the library through
  Aurena's own Subsonic endpoint.
- **Subsonic `startScan`.** It is mapped to the `getScanStatus` handler
  (`SubsonicSystemEndpoints.cs:31`), so it reports status without starting a scan.
- A comment at `SubsonicSystemEndpoints.cs:16` claims "we never transcode", which is stale — the
  transcode-on-stream path exists and works.

---

## 5. Competitive position

**Where Aurena is ahead of everyone:**

- **Retro/chiptune as a first-class library citizen.** Nothing mainstream does this. MusicBee and
  foobar2000 need plugins and treat modules as second-class; Navidrome and Plex don't handle them at all.
  Aurena scans them into a real library with subsongs, per-machine badges, loudness analysis and Subsonic
  streaming. No competitor can copy this cheaply.
- **The workflow engine.** Rip → encode → tag → copy → playlist → zip as persisted, resumable,
  crash-recoverable nodes. MusicBee's converter and dBpoweramp's batch ripper are fixed pipelines; this
  is composable.
- **Desktop app *and* Subsonic server *and* web remote *and* Pi appliance in one binary.** The usual
  arrangement is MusicBee on the desktop plus Navidrome in Docker. Aurena collapses that. The Jukebox —
  a guest request queue with cooldown and fairness policy — is a party-mode feature nobody else ships.
- **Metadata hygiene.** Fingerprint → AcoustID → MusicBrainz with sidecars that survive tag rewrites is
  Picard-grade thinking, built in rather than bolted on.

**Head-to-head:**

| Competitor | Aurena wins on | Aurena loses on |
| --- | --- | --- |
| **MusicBee** | Cross-platform, retro formats, built-in server, workflow engine | Artist views, smart-playlist depth, format breadth, lyrics, hi-res |
| **foobar2000** | Library curation UI, server, metadata pipeline, cross-platform | Hi-res/bit-perfect output, DSP depth, format breadth |
| **Navidrome / Jellyfin** | First-class desktop app, real metadata write path, retro | Multi-user, scheduled scanning, ecosystem maturity |
| **Plex / Plexamp, Roon** | — (different game) | Polish, recommendation engine, hi-res chain, staffed development |

---

## 6. Verdict

**A strong contender for a specific listener, not yet for the general one.**

The honest positioning: *the best music app in existence for someone with a large tagged local collection
that includes tracker/chiptune music, who wants one thing that runs on Linux, serves their phone, and can
be driven from a Pi in the hi-fi rack.* That is a real audience and nobody serves it today.

It is not yet the app for the audiophile with a DAC and a 24/192 library, and not yet the app for a
household that wants five accounts.

### What closes the gap fastest

1. **Make the PCM pipeline negotiate sample rate and depth** rather than fixing them. It is the one thing
   that contradicts the product's own pitch, and it gets harder to change the longer it sits.
2. **An artist page.** It is the navigation primitive every competitor has, and Aurena already holds all
   the data for it.
3. **Scheduled or watched rescan.** Cheap, and removes a daily papercut.
4. **Lyrics** and **smart-playlist field expansion** — roughly a weekend each, and they buy a lot of
   perceived parity.
5. **Correct the README's Gemini claim** and either implement or remove Subsonic `startScan`.

### Engineering note

The quality-per-feature ratio is unusually high. Analyzer-enforced event immutability, bus lane ownership,
UI-thread marshalling, typed ids, red-first bug tests, compiled EF models and 2,300 tests on a solo
project is not normal. Every gap listed above is a product-scope gap, not a quality gap.
