# Audio Format Support — Reference & Plan

> How a file format becomes playable in Aurena, what is supported today, and what each of the
> requested additions (AIFF, WavPack, APE, Musepack, DSD/DSF, CUE sheets) actually costs.
> **Step 1 — AIFF, WavPack, APE, Musepack — is BUILT** (2026-09-27; see the "As built" block in §4 for
> the three things this plan got wrong). **TTA is BUILT too** (§8) — and §8 is the section to read first,
> because the thing that made it cost a day rather than a line is the gate this document keeps
> under-weighting. DSD and CUE are scoped but deliberately deferred, each for a stated reason.
>
> Every claim about decoder availability in this document was **measured against the framework this
> repo ships** (`Aurena.Mac/macOS/GStreamer.framework`), not read off a feature matrix. The commands
> that produced each result are in §3 so any of it can be re-checked after a GStreamer bump.

## 1. The mechanism — what makes a format supported

Five things, in the order a file meets them.

1. **The scan filter.** `FileTypes.MusicExtensions` (`Aurena.Core/FileTypes.cs:18`) is what
   `IsMusicFile`/`IsSupportedFile` test, and so decides whether the shared directory walk hands a
   file to the Albums plugin at all. `AlbumMediaLibrary.FileExtensions` (`AlbumMediaLibrary.cs:123`)
   returns it to the scan coordinator.
2. **The engine routing key.** `AlbumEngineContributor.SupportedExtensions`
   (`AlbumEngineContributor.cs:21`) is the set of extensions the Albums engine advertises;
   `RoutingMediaPlayerEngine` (`Aurena.Audio/Engines/RoutingMediaPlayerEngine.cs:67`) flattens every
   contributor's set into one extension → engine dictionary. These two lists **were** separate and
   already disagreed — Core carried `mp4`, the engine did not — so an `.mp4` file was scanned into the
   library and then had no engine to play it. *Fixed:* the contributor now returns the Core set itself.
3. **Tags and duration.** `TrackScanService` reads everything through TagLib# 2.3's unified `Tag`, so
   it is format-agnostic *provided TagLib knows the extension*. It does for `aif`/`aiff`, `wv`, `ape`,
   `mpc`/`mpp`, `dsf` (checked against `TagLibSharp.dll` 2.3.0) — but **not `aifc`**, and its AIFF
   reader rejects an AIFF-C body under any extension; see §4's "As built". **No scan-pipeline code
   change is needed** for the rest, including ReplayGain tags, which TagLib surfaces from APEv2 on
   WavPack/Musepack/APE the same way it does from Vorbis comments on FLAC.
4. **A decoder in the bundled GStreamer.** Playback is `playbin` (`AlbumPcmProvider.cs:68`), so the
   decode chain is auto-plugged and the app knows nothing about codecs. What decides a format is
   therefore *packaging*: three hand-maintained plugin allowlists, each with a build-time assertion
   that every named element still resolves after the trim.
   - macOS — `build-scripts/macos/fetch-gstreamer-framework.sh:38` (`KEEP_PLUGINS`) and `:80`
     (`REQUIRED_ELEMENTS`)
   - Windows — `build-scripts/windows/trim-gstreamer.ps1:79` (`$keepPlugins`) and `:112`
     (`$requiredElements`)
   - Linux AppImage — `build-scripts/linux/build-appimage.sh:63` and `:97`
   - Flatpak — no allowlist: it *declares* a dependency on the runtime's GStreamer plus the
     `ffmpeg-full` extension (`build-scripts/linux/flatpak/io.github.damiencgreen.Aurena.yml`)
   - The shared inventory these four project is `docs/multi-platform-bundling.md` §D.
5. **Cosmetics — four maps that each name a codec.** None of them break a format, but all four are
   how it reads once it plays:
   - `PipelineSourceFormat.CodecName` + `CarriesBitDepth`
     (`Plugins/Feature/Albums.Plugin/Engine/PipelineSourceFormat.cs`) — the transport signal-chain
     strip, driven by the pipeline's own `audio-codec` **prose tag**.
   - `AudioFileProbe.FormatContainer` / `FormatCodec` / `CarriesBitDepth`
     (`Plugins/Feature/Albums.Plugin/Tracks/AudioFileProbe.cs:116/135/132`) — the track-info dialog,
     driven by Discoverer **caps names**. (Two maps because they consume two different descriptions
     of the same fact; worth remembering when adding one, easy to forget the other.)
   - `SubsonicFormat.ContentTypeFor` (`Plugins/Core/Subsonic.Plugin/SubsonicFormat.cs:33`) — falls to
     `application/octet-stream`, which some clients refuse outright.
   - `MediaBadgeToBrushConverter.Curated` (`Aurena.UI/ValueConverters/MediaBadgeToBrushConverter.cs:40`)
     — badge colour; an unlisted key hashes to an arbitrary hue.

Badges themselves need no work: `AlbumBadgeContributor` derives one `FileFormat` badge per supported
extension from the engine's set, so the badge vocabulary and the search filters follow automatically.

### The one trap in the mechanism

`RoutingMediaPlayerEngine.cs:67` built its map with a plain `ToDictionary`, so **an extension claimed
by two contributors was an unhandled `ArgumentException` during DI construction** — the app failed to
start, with nothing in the UI to say why. Nothing collides today. `.dsf` was the one to watch: it is
also *Dreamcast Sound Format*, so a future retro agent for it would have turned DSD support into a
launch crash. *Fixed:* a grouped add keeps the first claim and logs the loser, so §5 no longer has to
add that guard first.

## 2. Supported today

| | Extensions | Decoder |
|---|---|---|
| Album library | `mp3 ogg wav mp4 m4a aac flac wma opus aiff aif wv ape mpc mpp` (one set, Core's) | mpg123, flac, vorbis, opus, wavparse, isomp4, wavpack, aiff + `avdec_aac`/`avdec_alac`/`avdec_ape`/`avdec_mpc{7,8}` |
| Retro | ~46 NostalgicPlayer/ASAP/SidPlay agents, extensions from `RetroAgentRegistry` | in-process synthesis, no GStreamer |
| Podcast | http(s) enclosures | souphttpsrc + the above |
| Encoding *(out)* | FLAC, MP3, AAC, OGG | flacenc, lamemp3enc, `avenc_aac`, vorbisenc |

## 3. Findings for the five requested formats

Measured against the shipped trimmed framework. Reproduce with:

```sh
FW=Aurena.Mac/macOS/GStreamer.framework/Versions/1.0
export DYLD_FALLBACK_LIBRARY_PATH=$FW/lib GST_PLUGIN_SYSTEM_PATH=$FW/lib/gstreamer-1.0 \
       GST_PLUGIN_PATH="" GST_PLUGIN_SCANNER=$FW/libexec/gstreamer-1.0/gst-plugin-scanner \
       GST_REGISTRY=$(mktemp).bin
$FW/bin/gst-inspect-1.0 avdec_ape            # element present?
$FW/bin/gst-discoverer-1.0 /path/to/file     # whole chain, typefind → demux → decode
```

| Format | Result | Why |
|---|---|---|
| **APE** (Monkey's Audio) | **plays today** | `avdemux_ape` + `avdec_ape` both resolve, and the `application/x-ape` typefinder in `typefindfunctions` matches the demuxer's sink caps exactly |
| **Musepack** (SV7 + SV8) | **plays today** | `avdemux_mpc`/`avdemux_mpc8` + `avdec_mpc7`/`avdec_mpc8`; typefinder emits `audio/x-musepack, streamversion={7,8}`, which is what the demuxers accept |
| **AIFF 16-bit** | **plays today** | `avdemux_aiff` handles it; verified by discovering a generated 16-bit AIFF (`container #0: AIFF`, `audio #1: Raw 16-bit PCM`) |
| **AIFF 24-bit** | **fails** — `Internal data stream error` | ffmpeg's demuxer emits `pcm_s24be`, which gst-libav has no mapping for. The same file discovers cleanly against a GStreamer that has `aiffparse` ⇒ **the `aiff` plugin is the fix, not app code** |
| **WavPack** | **fails** — `Missing plugins … Wavpack decoder` | `wavpackdec` is absent and `avdec_wavpack` is blacklisted by gst-libav (GStreamer has a native plugin, so libav declines to wrap it) ⇒ **the `wavpack` plugin is required** |
| **DSD / DSF** | decodes, **but at 2 822 400 Hz** | `avdemux_dsf` + `avdec_dsd_msbf`/`_lsbf` all resolve. ffmpeg's DSD decoders emit PCM at the DSD rate — see §5 |

Availability of the two missing plugins in the packages we already download:

- **macOS** — the official `gstreamer-1.0-1.28.4-universal.pkg` carries `libgstwavpack.dylib`
  (component `gstreamer-1.0-codecs`) and `libgstaiff.dylib` (component `gstreamer-1.0-effects`).
  Neither component is in the script's `SKIP_COMPONENTS`, so both are present before the trim and are
  simply being deleted by the allowlist.
- **Windows** — `gstwavpack.dll` and `gstaiff.dll` are both in the official runtime and on the trim allowlist.
- **Linux** — `wavpack` ships in `gstreamer1.0-plugins-good`, `aiff` in `gstreamer1.0-plugins-bad`
  (already a build prerequisite for the binding's `libgstwebrtc`).
- **Licensing** — `wavpack` is LGPL over a BSD library, `aiff` is LGPL and not patent-encumbered; the
  APE/Musepack/DSD decoders come from the ffmpeg build already bundled. Nothing here pulls in
  `gst-plugins-ugly` or anything GPL, so the §E licensing position is unchanged.

**~~Adjacent freebie~~:** TTA (`.tta`) was described here as "resolving end to end today, one extension
entry away". **That was wrong, and it is worth understanding why** — it checked the decoder half of §1
and none of the others. See §8: TTA is now supported, and it cost a TagLib reader.

## 4. Step 1 — AIFF, WavPack, APE, Musepack

Four commits. Roughly half a day of work, of which the bundling commit is the only part that has to
be proved on three platforms.

### As built (2026-09-27) — and three things this plan got wrong

Built in five commits (the fifth was forced by the third finding below). The plan below is left as
written, because its reasoning is still the reasoning; these are the corrections measurement forced.

1. **`aifc` is not a usable extension** and is not in the set. §1 said TagLib knows all five formats,
   which is true of `aif`/`aiff` but not of `aifc`: TagLib 2.3 registers no handler for the extension
   (`UnsupportedFormatException … (taglib/aifc)`) *and* its AIFF reader rejects an AIFF-C body under
   any name (`CorruptFileException: File form type is not AIFF`). An AIFF-C file can therefore only
   ever be a scan error, so §4.3's "AIFF-C … `sowt` is covered by `aiffparse`" is true of the decoder
   and irrelevant: nothing gets that far. The scan reports it per file and imports the rest of the
   album, which is now pinned by a test.
2. **Linux needs the `gstreamer1.0-plugins-bad` package, not just the plugin.** The build container
   deliberately installed only the -bad *shared library* (for the binding's `libgstwebrtc`) with a
   comment saying the plugin set's "only relevance, fdkaac, is excluded". `aiff` lives there too, so
   the package is now installed and that comment is corrected.
3. **AIFF needed code after all.** §4's commit 2 said "AIFF needs nothing: it decodes to PCM and the
   existing `PCM`/`Uncompressed` arm catches it." There is no arm to catch, because there is no tag:
   an AIFF holds raw PCM, so nothing decodes it and **no element posts an `audio-codec` tag at all**
   — `aiffparse` posts only `container-format`, where `wavparse` posts "Uncompressed 16-bit PCM
   audio". The strip showed an empty codec and no bit depth. `AlbumPcmProvider` now keeps the
   container tag as a fallback, used only when there is no codec tag and only for a container known
   to hold raw PCM (a WavPack file reports "APE tag" for its APEv2 block; reading that as the codec
   would name the wrapper). The dialog had the same gap from the other side: `aiffparse` is a parser,
   not a decoder, so the Discoverer reports no container stream and `audio/x-aiff` arrives as the
   *audio* caps name — both now read `PCM`.

Measured against the trimmed framework after the bundling commit: a `.wv` reports `audio codec:
Wavpack` (so the prose match is right) and `audio/x-wavpack` with `depth=16`; a 16- and a 24-bit AIFF
both discover cleanly, the 24-bit one having previously failed with `Internal data stream error`.
`libwavpack` survived the orphan-prune walk. Still unverified: APE and Musepack against real files
(no encoder available here), Windows and Linux bundles on their own OS, and Flatpak's runtime.

### Commit 1 — one extension list (a deletion)

The duplication is the bug: `FileTypes.MusicExtensions` and
`AlbumEngineContributor.SupportedExtensions` are two spellings of one claim ("the Albums plugin
handles these"), and they have already drifted over `mp4`.

- Keep the set in Core (`FileTypes.MusicExtensions`) — the host's `IPoolAudioProbe` consumes
  `IsMusicFile` and must not reference a plugin — and **delete** the plugin's copy, pointing
  `AlbumEngineContributor.Extensions` at it. `AlbumBadgeContributor` keeps deriving from
  `AlbumEngineContributor.SupportedExtensions`, which is now the Core set.
- **Red first:** a test asserting that every extension the album scanner claims resolves to an engine
  in `RoutingMediaPlayerEngine`. It fails today on `mp4` — that is the latent bug this commit fixes,
  so it is a genuine red-first fix rather than a tidy-up with a test bolted on.
- While in `RoutingMediaPlayerEngine`, replace the `ToDictionary` with a grouped lookup that keeps the
  first contributor and logs the collision (see §1). Test: two contributors claiming one extension
  construct successfully and the first wins.

### Commit 2 — the four formats, and the four maps that name them

- `FileTypes.MusicExtensions` += `aiff`, `aif`, `aifc`, `wv`, `ape`, `mpc`, `mpp`.
- `PipelineSourceFormat.CodecName` — the `audio-codec` tag is prose, so match on it:
  `Monkey's Audio` → `APE`, `Musepack` → `Musepack`, `WavPack`/`Wavpack` → `WavPack`. AIFF needs
  nothing: it decodes to PCM and the existing `PCM`/`Uncompressed` arm catches it.
  `CarriesBitDepth` += `APE`, `WavPack` (both lossless; **not** Musepack, which is lossy and whose
  decoder width would read as a property of the file).
- `AudioFileProbe` — these are caps names, and they are not the obvious ones:
  container `application/x-ape` → `APE`, `audio/x-musepack` → `Musepack`, `audio/x-wavpack` →
  `WavPack`, `audio/x-aiff` → `AIFF`; codec `audio/x-ffmpeg-parsed-ape` → `APE`,
  `audio/x-ffmpeg-parsed-musepack` → `Musepack`, `audio/x-wavpack` → `WavPack`. `CarriesBitDepth` +=
  the same two lossless names.
- `SubsonicFormat.ContentTypeFor` += `.aiff`/`.aif` → `audio/aiff`, `.wv` → `audio/x-wavpack`,
  `.ape` → `audio/x-ape`, `.mpc`/`.mpp` → `audio/x-musepack`.
- `MediaBadgeToBrushConverter.Curated` += `wv`, `ape`, `mpc` (`aiff` is already curated). Keep the
  lossless family in the greens/teals per the comment there.
- **Tests.** The pure maps are the testable surface and need no fixtures: extension-set membership,
  both codec-name maps, `CarriesBitDepth` for each new name, the MIME map, and the badge key →
  brush resolution. Add an `AiffFixture` beside `WavFixture` (16-bit, 24-bit and an AIFF-C `sowt`
  variant, written by hand so no binary fixtures and no ffmpeg dependency) and run the existing
  scan-pipeline tests over it — that covers the one format whose bytes we can synthesise honestly.
  APE/Musepack/WavPack have no encoder available in-process, so they are verified manually in §4.2
  rather than pretended at in a unit test.

### Commit 3 — bundling, three scripts and the inventory doc

- **macOS** `fetch-gstreamer-framework.sh`: `KEEP_PLUGINS` += `wavpack aiff`; `REQUIRED_ELEMENTS` +=
  `wavpackparse wavpackdec aiffparse`.
- **Windows** `trim-gstreamer.ps1`: `$keepPlugins` += `'wavpack','aiff'`; `$requiredElements` += the
  same three element names.
- **Linux** `build-appimage.sh`: `KEEP_PLUGINS` += `wavpack aiff`; `REQUIRED_ELEMENTS` += the same
  three. Note in the comment that `aiff` comes from `-bad` on Linux, as `libgstwebrtc` already does.
- **Flatpak**: nothing to add if the freedesktop 24.08 runtime carries both — **verify** with
  `flatpak run --command=gst-inspect-1.0 org.freedesktop.Platform//24.08 wavpackdec aiffparse`. If
  `wavpack` is absent there, WavPack is a Flatpak-only gap to state in the release notes rather than
  something to work around.
- `docs/multi-platform-bundling.md` §D: add `wavpack` to the `-good` line and `aiff` to the `-bad`
  line, which today reads *"only for fdkaacenc"* and stops being true with this commit.
- Size cost is negligible (both plugins are ~100–200 KB); no new shared library enters the closure,
  since `libwavpack` is linked by the plugin and picked up by the existing orphan-prune walk — worth
  confirming in the macOS script's output, as it is exactly the kind of thing that walk gets wrong.

### Commit 4 — say so

`docs/FEATURES.md:25` currently promises "lossless FLAC to everyday MP3/AAC/OGG". Name the lossless
family properly there and in the UserGuide. `README.md:33` is about *encoding* profiles and should
**not** change — these four are decode-only, and claiming otherwise would be a lie about the rip path.

### 4.1 Cold start — the commands

```sh
# Tests. The DYLD var matters for anything that opens a real pipeline (AudioFileProbe's Discoverer,
# the loudness analyser): without it those tests return green in ~20 ms having asserted nothing.
DYLD_FALLBACK_LIBRARY_PATH=/opt/homebrew/lib dotnet test Plugins/Feature/Albums.Plugin.Tests/Albums.Plugin.Tests.csproj
DYLD_FALLBACK_LIBRARY_PATH=/opt/homebrew/lib dotnet test Aurena.Tests/Aurena.Tests.csproj
./coverage.sh                      # whole solution, with a report, when the change is done

# macOS bundle: re-fetch and re-trim, which runs the REQUIRED_ELEMENTS assertions.
build-scripts/macos/fetch-gstreamer-framework.sh    # the .pkg is cached in ~/.cache/aurena/gstreamer

# Probe the trimmed framework directly (how every claim in §3 was measured).
FW=Aurena.Mac/macOS/GStreamer.framework/Versions/1.0
export DYLD_FALLBACK_LIBRARY_PATH=$FW/lib GST_PLUGIN_SYSTEM_PATH=$FW/lib/gstreamer-1.0 \
       GST_PLUGIN_PATH="" GST_PLUGIN_SCANNER=$FW/libexec/gstreamer-1.0/gst-plugin-scanner \
       GST_REGISTRY=$(mktemp).bin
$FW/bin/gst-inspect-1.0 wavpackdec && $FW/bin/gst-inspect-1.0 aiffparse
```

Nothing in Step 1 touches the schema, so there is **no migration and no compiled-model regeneration**.
No new `AppEvent` either, so `EventClassificationAssert` has nothing to classify.

### 4.2 Verification checklist

1. The two test projects above — the pure maps and the AIFF fixture.
2. Build each bundle and let the `REQUIRED_ELEMENTS` assertions run: macOS
   `build-scripts/macos/fetch-gstreamer-framework.sh`, Linux `build-appimage.sh`, Windows
   `trim-gstreamer.ps1` (its element check only runs *on* Windows — cross-published builds defer it to
   the first Windows run, so a Windows smoke run is part of this step, not optional).
3. Real files, one per format, played in the app: 16- and 24-bit AIFF, a `.wv`, a `.ape`, an `.mpc`.
   **A dev run cannot play the `.wv`**: it uses Homebrew's GStreamer, which ships no `wavpack` plugin, so
   this step needs the built `.app` (or the Debug binary pointed at the framework — see
   `docs/building-macos.md`). `wavpackparse` comes from `audioparsers`, which Homebrew *does* have, so the
   failure reads as a bare "Internal data stream error" with `Missing decoder: Wavpack` only in the log.
   Check the transport strip names the codec and shows a bit depth for AIFF/WavPack/APE and none for
   Musepack, the track-info dialog agrees, the badge colour is sane, and seeking works.
   `ffmpeg -f lavfi -i "sine=duration=3" -c:a wavpack t.wv` makes the WavPack file; APE and Musepack
   have no ffmpeg encoder, so those two need real-world files.
4. Deep loudness analysis over one file of each format (`rganalysis` works on decoded PCM, so this is
   expected to be free — but it is the one path that decodes a whole file at speed and would surface
   a flaky decoder).
5. Subsonic: with a streaming profile configured, a `.wv`/`.ape`/`.mpc` track transcodes; with none,
   passthrough serves bytes almost no client can play. That is the existing design, and adding these
   formats makes the "configure a streaming profile" advice materially more important — a release-note
   line, not a code change.
6. Acoustic fingerprinting uses `fpcalc`'s own ffmpeg, so it is expected to handle all four; unverified.

### 4.3 Known limits to state, not fix

- **WavPack hybrid**: a `.wvc` correction file is not picked up, so a hybrid pair plays at its lossy
  core quality. `.wvc` is deliberately *not* in the extension list — if it were, it would import as a
  phantom track.
- **APE at Insane/Extra-High** compression is CPU-hungry to decode; fine on a modern Mac, worth a
  thought for the Pi 5.
- **Musepack SV7 vs SV8** are both covered, but SV7 files with a `.mp+`/`.mpp` extension are the ones
  most likely to be mis-tagged in the wild.
- **AIFF-C** with a real compressor (not `sowt`) is untested; `sowt` (little-endian PCM, what Logic
  writes) is covered by `aiffparse`.

## 5. Step 2 — DSD / DSF (deferred; one design decision to take first)

The decoders are already in the bundle, so DSF would "work" the moment `dsf` joined the extension
list — and that is exactly the trap. ffmpeg's DSD decoders emit PCM **at the DSD rate**: 2 822 400 Hz
for DSD64. The appsink caps deliberately leave rate free (`AlbumPcmProvider.cs:333`) so the bus
follows the file, which is load-bearing for the bit-perfect story. Consequences, in order of severity:

1. In bit-perfect the bus reconfigures to 2 822 400 Hz and asks CoreAudio for a rate no DAC
   advertises. In a pinned-rate mode, `audioresample` runs from 2.8 MHz — correct, but expensive.
2. `AudioSourceFormat` would print "2822.4 kHz / 32-bit" in the signal-chain strip, which is
   meaningless: DSD is 1-bit, and the number a listener wants is "DSD64".
3. There is no DSD-direct or DoP output path through `osxaudiosink`, so bit-perfect cannot mean
   "untouched" for DSD however the conversion is done. That is a promise to word carefully.

The work is therefore: choose a decimation target per family (÷16 → 176.4 kHz for the 44.1 family,
192 kHz for the 48 family; clamp at 352.8 kHz), express it as a capsfilter/resample in playbin's
`audio-filter` so the free-rate rule survives for everything else, give `AudioSourceFormat` a DSD
label, and **listen to the result** — none of this is verifiable by inspection. Add the `.dsf`
collision guard from §1 first. Half a day of code, plus real listening time. Also note: DSDIFF
(`.dff`) has no demuxer anywhere in the stack and DST-compressed DSD is out; DSD support means
`.dsf` only.

## 6. Step 3 — CUE sheets (a feature, not a format)

A CUE sheet makes one file back many tracks, which is a second track-identity model. What already
helps: `ITrack.SubsongIndex` exists and is persisted end to end (play queue, snapshots);
`RetroTrack` already keys on `(pool, path, subsong)`; there is no unique index on
`AlbumTrack.FilePath`; and the Track Splitter already extracts segments with GStreamer. What is still
needed:

- a CUE parser (`FILE`/`TRACK`/`INDEX`, multi-`FILE` sheets, `REM` tags), with `cue` added as a
  scanned extension whose presence **suppresses** the backing audio file as a track of its own;
- `AlbumTrack` gains a start offset and a real `SubsongIndex` column (today `Ignore`d,
  `TrackEntityConfiguration.cs:20`, so a migration **and** a regenerated compiled model), and the
  rescan identity at `TrackScanService.cs:302` changes from `FilePath ==` to `(FilePath, index)`;
- segment playback in `AlbumPcmProvider`: a segment seek with a stop time, offset-corrected
  position/seek reporting, and segment-end wired into the existing crossfade/preload logic;
- and then the long tail that all assumes one track per file — per-file sidecars collide
  (`SidecarPaths.ForTrack`), `AlbumTagWriter` and the filename sync must refuse cue-backed tracks,
  `ILoudnessAnalyser.AnalyseFileAsync` would measure the whole disc, fingerprinting likewise, and
  Subsonic would serve the entire image for one track.

**The cheaper 80%:** parse a CUE into `TrackExtractionService.SegmentInfo[]` and let the existing
Track Splitter write real per-track files. About a day, no model change, no permanent commitment to
multi-track-per-file — and it leaves the invasive version available later if single-file-per-disc
libraries turn out to matter.

## 7. Sequencing

1. **Step 1** (§4) — self-contained, no schema change, no playback-path risk, and it fixes the
   `mp4`-without-an-engine bug on the way past.
2. **Step 2** (§5) — only once the decimation decision is taken and there is time to listen.
3. **Step 3** (§6) — splitter import first; virtual cue playback only on real demand.

## 8. TTA (True Audio) — DONE, and the one that was mis-scoped

**Supported as of this branch.** The point worth keeping: this was scoped in §4 as "one extension entry"
because `avdemux_tta` and `avdec_tta` really are in the bundled framework, from the `libav` plugin that
APE and Musepack already need. Both halves of that were true. The conclusion was still wrong, because
§1 has *five* gates and only gate 4 had been checked.

**Gate 3 was the blocker: TagLibSharp 2.3 ships no TTA reader.** It registers 74 extensions and `tta` is
not among them, so `TagLib.File.Create` throws `UnsupportedFormatException … (taglib/tta)`. The scan
reads every file through that call and nothing else — `AudioFileProbe`'s GStreamer Discoverer is used
only by the track-info dialog, on demand — so every `.tta` would have been a per-file scan error,
exactly as an AIFF-C is. Never imported, so never played, however well GStreamer decodes it. Adding the
extension *without* the reader would have been strictly worse than leaving TTA alone: unscanned and
invisible became a visible error.

C++ taglib has a TrueAudio reader; the .NET port never gained one. So `Albums.Plugin` provides one:

- `TrueAudioFile : TagLib.NonContainer.File` — that base already models "a stream with an optional tag
  at each end" (ID3v2 at the front, APEv2/ID3v1 at the back), which is exactly TTA's layout, so the
  format-specific part is only the header. Built to the same shape as the sibling `TagLib.WavPack.File`.
- `TrueAudioStreamHeader` — the 22-byte TTA1 header, little-endian: magic, format, channels, bits, rate,
  sample count, CRC32. TTA stores the sample count, so **the duration is exact**, not estimated from a
  bitrate. The CRC is deliberately *not* verified: a bad header CRC still decodes, and refusing the file
  would refuse one GStreamer goes on to play.
- `TrueAudioTagSupport.Ensure()` — one guarded registration, called from `AddMetadataServices`.
  `FileTypes.Register` adds to a plain dictionary and **throws on a duplicate key**, so a second call
  would take the app down; `Lazy` gives idempotence and thread safety together, which xUnit's parallel
  collections need.

Three things measured here that are not guessable:

| Fact | Value |
|---|---|
| Container caps name | `audio/x-ttafile` — *not* `audio/x-tta` |
| Audio caps name | `audio/x-tta` (libav's demuxer does **not** rename it `…ffmpeg-parsed…`, unlike APE and Musepack) |
| `audio-codec` tag | `TTA (True Audio)` |

The type stays `internal`: TagLib builds it through `Activator.CreateInstance`, which needs public
*constructors*, not a public type — checked, not assumed. A `[DynamicDependency]` keeps those
constructors under trimming, this project being `IsAotCompatible`.

**The generalisable lesson.** §1's five gates are a checklist, not a narrative: "the decoder exists"
answers one of them. Gate 3 (TagLib knows the extension) is the one that silently decides whether a
format can exist in the library at all, and it is the gate that has now caught **two** formats — `aifc`
in Step 1 and `tta` here. Check it *first* for any future format, against the `taglib/<ext>` list in
`TagLibSharp.dll`, before costing anything else.

## 9. Encoding profiles for the new formats

Decode and encode are separate questions, and the answer differs per format. Measured against the
bundled framework:

| Format | Encoder | Verdict |
|---|---|---|
| Opus | `opusenc` → `oggmux` | **Added.** Bitrate, rate control, complexity |
| AIFF | `capsfilter` → `aiffmux` | **Added.** No encoder at all — uncompressed, so 16 vs 24-bit is the only setting |
| WavPack | `wavpackenc` | **Added.** Lossless only; compression mode + extra processing |
| TTA | `avenc_tta` → `avmux_tta` | Possible, not added — no quality settings exist, and nothing asked for it |
| APE | — | **Impossible.** `avenc_ape` does not exist, and no APE encoder exists anywhere outside Monkey's Audio's own binary |
| Musepack | — | **Impossible.** `mpcenc` is a standalone tool that never had a GStreamer element |

Two traps worth recording:

- **`wavpackenc` does not exist in Homebrew's GStreamer** (no `wavpack` plugin, no `libwavpack`), so a
  WavPack *encode* test skips on a dev Mac exactly as a WavPack *decode* test does. It can only be
  verified against the bundled framework — which is how it was verified.
- **AIFF is big-endian.** `aiffmux` accepts only `S8/S16BE/S24BE/S32BE`; the LE spelling produces a
  pipeline that will not link at all.

Adding these also exposed a pre-existing bug in the **Track Splitter**, which named its own encoder
elements (`flacenc`, `lamemp3enc ! xingmux`, `_ => flacenc`) and so had always written FLAC for an Ogg
or AAC profile. It now asks `IEncodingProfileService` for the extension and the shared `IAudioEncoder`
for the encode, which is also the only reason the new formats work there.
