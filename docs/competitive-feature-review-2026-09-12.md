# Aurena — Competitive Feature Review

**Date:** 2026-09-12
**Revised:** 2026-09-20 — the original review's headline gap ("the audio pipeline is hard-coded to
44.1 kHz / S16LE stereo") has been closed by PR 190 and PR 192. §1, §3 Playback, §4, §5 and §6 are
rewritten; everything else stands as reviewed. Revisions are marked **[2026-09-20]**.
**Method:** Read from the codebase directly, not from `README.md`, `docs/FEATURES.md` or any planning
document. Where this review disagrees with those, the code is the authority and the discrepancy is
called out below.
**Version reviewed:** `1.1.0` (`Directory.Build.props`); originally `main` at `3bb4c5f1`, revised at
`main` `09227508` plus branch `feature/exclusive-output-device-volume` (PR 192, open).

---

## 1. Measured state of the repository

**[2026-09-20]** Re-measured. The line counts use a different exclusion set from the original — they are
now stated so they can be reproduced, and the jump from the original's "~144,400" is a change of method,
not eight days of growth.

| Measure | Value |
| --- | --- |
| First-party C#, production | ~130,600 lines |
| First-party C#, tests | ~63,600 lines |
| Test methods | 2,541 `[Fact]`/`[Theory]` across 381 test files |
| XAML views/controls | 144 |
| Commits | 1,724 total; 157 in the last 60 days |
| Full-solution rebuild | **0 errors, 2 warnings** (both `CA2255`), ~29s |

Counting method: `*.cs` excluding `obj`/`bin`, the vendored Avalonia fork, EF migrations and compiled
models, and the generated `Asap`/NostalgicPlayer ports; "tests" is everything under a `*Tests*` path.
Build measured with `dotnet build -t:Rebuild`. The original's "167 warnings" was measured at a different
verbosity or scope and could not be reproduced.

## 2. Architecture as built

A genuine plugin host. `Aurena.App/Plugins/PluginManager.cs` enumerates a plugins directory, does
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

### Playback and output **[2026-09-20 — rewritten]**
GStreamer, with a PCM chain whose membership is decided by a pure function (`PcmChainPlan`) rather than
assembled ad hoc.

**Format negotiation.** The pipeline no longer fixes its format. `PcmFormat` carries rate, channel count
and sample format across `S16LE / S24LE / S24_32LE / S32LE / F32LE / F64LE`; `AlbumPcmProvider` names only
the fields it intends to constrain, so in bit-perfect mode it requests `audio/x-raw,layout=interleaved`
and playbin resolves every other field to the decoder's own output — a 24/96 file reaches the bus at
24/96, a mono file stays mono, a multichannel file keeps its channels.

**Bit-perfect output** (`AudioOutputSettings.BitPerfect`, merged as PR 190). The chain links *nothing*
between appsrc and sink — not "everything left in passthrough", which is a property of negotiated caps
rather than a promise — so the equaliser, resampler, crossfade and volume stages are absent, not bypassed.
The device is re-clocked to each file's rate. Proven by `GStreamerPcmBridgeBitPerfectTests`, which runs the
real pipeline into a `fakesink` and compares bytes out against bytes in at 16-bit, 24-bit, mono and 6ch
with the fader and loudness gain set; the test is mutation-checked (flipping `bitPerfect: false` makes it
fail).

**Exclusive device hold**, per platform, behind one `IAudioSinkFactory` seam: macOS takes
`kAudioDevicePropertyHogMode` and pins `osxaudiosink` to the held device id (`MacHeldOutputDevice` —
hogging moves the *system default* off the device, so every rate/volume/sink question must address the
device taken, never "the default"); Windows opens `wasapisink` with `exclusive`; Linux goes around
PipeWire/PulseAudio to `alsasink` on the card behind the default sink. Each falls back to the shared sink
rather than refusing to play. On macOS the rate is a property write and exclusivity is therefore the
user's choice; on Windows and Linux it is the only mechanism, and the editor forces it on and says why.

**Reported, not claimed.** `BitPerfectState` is computed from what each stage *answered* —
`Off` / `SystemConverting` (device refused the rate) / `Unaltered` (chain alters nothing, device shared) /
`BitPerfect` (chain alters nothing, device on the file's rate, and Aurena holds it). The transport's
`SignalChainViewModel` prints the bus format the pipeline adopted, the source the engine opened and the
loudness gain actually applied, never the settings that requested them.

**Sample width** (added 2026-09-20). The nominal rate is only half of what the device does to a file:
`MacOutputDeviceRate` also writes the output stream's `kAudioStreamPropertyPhysicalFormat`, choosing via
the pure `CoreAudioPhysicalFormats.Best` the narrowest format that carries every bit — never narrower than
the file, integer preferred over float at equal width — and restoring it with the rate on the way out. A
device that can only go narrower is reported as converting rather than bit-perfect.

**Volume under exclusive hold** (PR 192). Bit-perfect drops Aurena's own volume stage, and hog mode locks
out the macOS slider and media keys, so in that mode the fader drives the *device's* own volume
(`IOutputDeviceVolume` → `MacOutputDeviceVolume` over `kAudioDevicePropertyVolumeScalar`; a null
implementation on Windows and Linux, which report no control). `OutputVolumeController` owns the single
routing rule so the transport, remote API and assistant are all covered. The level the device was found on
is restored on exit and **persisted** (`DeviceVolumeBeforeAurena`), so a killed or crashed run is undone by
the next launch.

**Everything else in the chain.** Ten-band EQ with a genre-driven auto mode (`GenrePresetResolver` +
`PresetGainBlender`). `CrossfadeOrchestrator`, with gapless advancement by preload for tracks shorter than
the fade. Loudness normalisation with a provenance ladder (Deep > ReplayGain > Sound Check) and
album-vs-track modes driving `IPcmBridge.LoudnessGain` pre-EQ. VU and spectrum metering via
`VuAnalysisProbe` — a pad probe feeding pure managed maths, which replaced the `spectrum` element and
therefore reads `S24_32LE`, works inside bit-perfect mode, and negotiates nothing. Persisted play queue
with shuffle/repeat/queue navigator decorators.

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

## 4. Gaps **[2026-09-20 — renumbered]**

Ordered by how much they cost the product. The original #1 — the fixed 44.1/S16 pipeline — is **closed**;
what replaced it at the top of the list is not the pipeline but everything built on top of it.

1. **DSP depth is one graphic EQ.** Ten peaking bands with a genre auto-mode, plus loudness levelling.
   `docs/dsp-plan.md` scopes Tier 1 (real parametric EQ with filter types and per-band Q, crossfeed,
   headroom management) and Tier 2 (convolution, exposed resampler quality) against Roon's DSP engine as
   the benchmark; none of it is built. The listener won by bit-perfect output is the same listener who
   bought Roon for the *other* half of its audio story.
2. **No DSD.** Not in `FileTypes.MusicExtensions`, not in `PcmSampleFormat`, and no DoP packing path. It
   is table stakes in the tier Aurena has just entered.
3. **No ASIO on Windows.** `WindowsAudioSinkFactory` is WASAPI-exclusive only. Whether or not WASAPI
   exclusive is technically sufficient, ASIO is the first thing a Windows DAC owner looks for and its
   absence reads as "not serious".
4. ~~**macOS physical stream format is still unset.**~~ **[2026-09-20 — closed.]**
   `kAudioStreamPropertyPhysicalFormat` is now written: the device's output stream is put in the narrowest
   format that carries every bit of the file, restored on the way out, and a device that can only go
   narrower reports `SystemConverting` instead of `BitPerfect`. Two subtleties came out of probing real
   hardware — a 32-bit float format carries integers only to its 24-bit mantissa, and a float bus (any
   decoded lossy stream) has no quantised width to preserve at all. **The residual gap: the write path
   itself has not fired on hardware here.** The only Mac available offers nothing but 32-bit float, so the
   code always takes its "already wide enough" early return; a 16-bit-capable DAC would be the first device
   to exercise the actual write.
5. **The exclusive path is verified on one Mac and one DAC.** The Windows WASAPI and Linux ALSA factories
   have never been run on hardware; neither has a DAC with no volume control (the `None` path) nor a device
   swap while held.
6. **Nine audio extensions** (`FileTypes.MusicExtensions`): mp3, ogg, wav, mp4, m4a, aac, flac, wma,
   opus. No APE, WavPack, AIFF, DSD, Musepack or TTA — several of which the stated collector audience
   holds.
7. **No network render targets.** No AirPlay, Chromecast, UPnP/DLNA renderer and no multi-zone sync;
   output is the local device only. (The Subsonic/web stream is a different thing — a server, not a
   synchronised zone.) This is structural rather than a checkbox, and it is the whole of Roon's model.
8. **Gapless is advancement, not sample-accurate gapless.** Preload-driven track advance, with no
   encoder-delay/padding handling anywhere in the tree (no LAME tag, no `iTunSMPB`). On a continuous-mix
   album this is audible, and foobar2000 and MusicBee both handle it.
9. **No artist-centric browse.** The desktop library is an album grid sorted by artist/album/year/date-
   added with badge filters and search. There is no artist page, artist image, bio or discography view,
   and `getArtistInfo`/`getArtistInfo2` return an empty stub over Subsonic.
10. **No lyrics.** No references anywhere in first-party code.
11. **Smart playlists are v1 in the UI.** Nine fields, and the editor only builds a single flat group even
    though the model supports nesting. Competitors expose 50+ fields.
12. **No file watcher and no scheduled rescan.** Backups are scheduled; library scans are not. The only
    `FileSystemWatcher` in the tree watches the skins folder.
13. **Subsonic is single-user** — one username/password in `SubsonicSettings`.
14. **Remote control endpoints are credential-free.** Stated explicitly at
    `Plugins/Core/RemoteWeb.Plugin/RemoteWebService.cs`. A deliberate LAN-trust model, but it has no
    opt-out.
15. **CD ripping is Linux-only.** `IDiscService` is a clean seam but only `LinuxDiscService` exists; the
    tab and its settings are not contributed on other platforms.
16. **No duplicate finder.**

### Documentation claims the code does not support

- **Gemini.** **[2026-09-20 — sharpened]** `README.md` states AI playlists are "backed by local Ollama or
  Google Gemini". There is no Gemini client in Aurena; what exists is `AudioMuseSettings.AiProvider`, a
  string (`OLLAMA`/`GEMINI`/`OPENAI`/`MISTRAL`) passed through to a *separate* AudioMuse-AI service, which
  must be running and must already have analysed the library through Aurena's own Subsonic endpoint. The
  claim is defensible only if read as "the server Aurena talks to can use Gemini"; the Assistant itself is
  Ollama-only.
- **Subsonic `startScan`.** Still mapped to the `getScanStatus` handler
  (`SubsonicSystemEndpoints.Map`), so it reports status without starting a scan.
- A comment in `SubsonicSystemEndpoints` still claims "we never transcode", which is stale — the
  transcode-on-stream path exists and works.

---

## 5. Competitive position **[2026-09-20 — revised]**

**Where Aurena is ahead of everyone:**

- **Retro/chiptune as a first-class library citizen.** Nothing mainstream does this. MusicBee and
  foobar2000 need plugins and treat modules as second-class; Navidrome and Plex don't handle them at all.
  Aurena scans them into a real library with subsongs, per-machine badges, loudness analysis and Subsonic
  streaming. No competitor can copy this cheaply.
- **An output readout that reports the outcome rather than the request.** `BitPerfectState` distinguishes
  "I altered nothing and the device took the rate and I hold it" from "I altered nothing and the system is
  resampling anyway" — a distinction every competitor collapses into one "exclusive mode: on" indicator.
  Roon's signal path is the nearest comparable thing and still reports intent per stage rather than whether
  the device granted the request. This is the strongest audio story Aurena has, and it is an architectural
  stance rather than a feature.
- **Bit-perfect proven in CI.** A byte-for-byte comparison through the real pipeline, mutation-checked.
  Competitors assert bit-perfection in marketing copy.
- **Exclusive output on all three platforms from one codebase.** foobar2000 and MusicBee are Windows;
  Audirvana is Mac/Win; Strawberry and Clementine have Linux and no bit-perfect story worth the name.
  Nobody else covers the matrix — and on macOS the rate can be reached *without* taking the device, so the
  cost is the user's to accept rather than the mechanism's to impose.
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
| **MusicBee** | Cross-platform, retro formats, built-in server, workflow engine, honest output reporting | Artist views, smart-playlist depth, format breadth, lyrics, sample-accurate gapless |
| **foobar2000** | Library curation UI, server, metadata pipeline, cross-platform, exclusive output on Mac/Linux too | ASIO, DSP/plugin ecosystem, format breadth, sample-accurate gapless |
| **Audirvana** | Linux, retro formats, server + remote, workflow engine, restore-device-state hygiene | DSD, upsampling, macOS physical stream format, network renderers (AirPlay/Chromecast/UPnP) |
| **Navidrome / Jellyfin** | First-class desktop app, real metadata write path, retro, bit-perfect local output | Multi-user, scheduled scanning, ecosystem maturity |
| **Roon** | Cost, no server requirement, retro, workflow engine | DSP engine (parametric/convolution/crossfeed/headroom), multi-zone RAAT, recommendations, staffed development |
| **Plex / Plexamp** | — (different game) | Polish, recommendation engine, ecosystem |

---

## 6. Verdict **[2026-09-20 — revised]**

**Still a strong contender for a specific listener, but the specific listener has widened.**

The original verdict said Aurena was "not yet the app for the audiophile with a DAC and a 24/192 library".
On the output path, it now is: files reach the hardware at their own rate and width, the device can be
taken exclusively on every platform, the fader still works while it is held, the machine is left as it was
found, and the UI says which of those four things actually happened. That is further than most of the
field and it is backed by a test rather than a claim.

What it is not yet is the app for someone who wants to *shape* what they hear — no parametric EQ, no
convolution, no crossfeed — or for someone with DSD, or with speakers in more than one room, or with a
household that wants five accounts.

The honest positioning: *the best music app in existence for someone with a large tagged local collection
that includes tracker/chiptune music, who wants one thing that runs on Linux, plays bit-perfect to their
DAC, serves their phone, and can be driven from a Pi in the hi-fi rack.*

### What closes the gap fastest

1. ~~Set `kAudioStreamPropertyPhysicalFormat` on macOS.~~ **Done 2026-09-20** — see gap 4.
2. **Run the Windows and Linux exclusive paths on real hardware**, and the macOS format write against a
   DAC that is not already 32-bit float. They are written and untested; a
   shipped bit-perfect mode that has never opened a Windows endpoint is a support burden waiting.
3. **DSP Tier 1 as one feature** — parametric EQ + crossfeed + headroom, per `docs/dsp-plan.md`. It is the
   other half of the audio story for the audience bit-perfect output just attracted.
4. **An artist page.** It is the navigation primitive every competitor has, and Aurena already holds all
   the data for it.
5. **Scheduled or watched rescan.** Cheap, and removes a daily papercut.
6. **Lyrics** and **smart-playlist field expansion** — roughly a weekend each, and they buy a lot of
   perceived parity.
7. **Correct the README's Gemini claim**, either implement or remove Subsonic `startScan`, and delete the
   stale "we never transcode" comment.

### Engineering note

The quality-per-feature ratio is unusually high. Analyzer-enforced event immutability, bus lane ownership,
UI-thread marshalling, typed ids, red-first bug tests, compiled EF models and 2,500 tests on a solo
project is not normal. Every gap listed above is a product-scope gap, not a quality gap — and the
bit-perfect work is the clearest example yet of the house style paying off: the hard part was not making
the samples survive the chain, it was refusing to say they had when they hadn't.
