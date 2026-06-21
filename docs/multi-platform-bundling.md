# Multi-platform bundling — GStreamer & native deps

Status: **in progress (macOS).** This document captures the strategy and the
foundational GStreamer plugin inventory so the macOS bundle, the Windows bundle, and the
Linux (Flatpak/distro) manifests can all be built from one source of truth.

### Implementation progress — macOS

- **Phase 1 — startup locator: done.** `Program.EnsureBundledGStreamer` (was
  `EnsureMacGStreamerLibraryPath`) prefers a `GStreamer.framework` bundled at
  `Aurena.app/Contents/Frameworks` and points `DYLD_FALLBACK_LIBRARY_PATH` +
  `GST_PLUGIN_SYSTEM_PATH` + `GST_PLUGIN_SCANNER` + `GST_REGISTRY` (writable temp) at it via the
  existing re-exec; falls back to the system (Homebrew) install when no framework is bundled.
- **Phase 2 — MSBuild staging: done.** `UseBundledGStreamer=true` makes the `osx` publish copy
  `$(GStreamerFrameworkPath)` (default `Aurena/macOS/GStreamer.framework`, git-ignored) into
  `Contents/Frameworks` via `ditto` (preserves the framework's symlinks). Off by default — the
  unbundled "depend on system GStreamer" path is unchanged. Errors clearly if the switch is on but
  the framework is absent.
- **Phase 3 — framework fetch/trim: done.** `scripts/macos/fetch-gstreamer-framework.sh` downloads
  the official 1.28.4 universal `.pkg` (cached), assembles the framework from its component payloads
  (skipping the GPL/patent-restricted and non-audio components), trims plugins to a 24-module
  allowlist, prunes orphan shared libs via an `otool -L` dependency closure (keeping dlopen'd libs
  like `libsoup` explicitly), thins to arm64, ad-hoc re-signs, and **verifies all 38 required
  elements resolve**. Output: `Aurena/macOS/GStreamer.framework`, **63 MB** (from ~600 MB installed).
  Relocation works purely via the locator's env (absolute install names fall back by leaf name when
  `/Library/Frameworks/GStreamer.framework` is absent) — no `install_name_tool` rewrite needed.
- **Phase 4 — DMG + signing: TODO.** `hdiutil` DMG; Developer ID `codesign` (inside-out:
  Frameworks first) + `xcrun notarytool`, gated on an identity being present (ad-hoc/unsigned DMG
  with the quarantine note otherwise — no signing identity on the dev machine yet).

## Goal

Run Aurena on any system with **no `brew`/`apt` install step** for the user, by pinning the
GStreamer version we ship rather than inheriting the host's. This also removes the dependency
on the third-party single-maintainer preview NuGet `GstSharpBundle` (`1.24.3-preview6`).

## Distribution strategy (per channel)

| Channel | GStreamer strategy | Code/env impact |
|---------|--------------------|-----------------|
| **Windows** | **Bundle** — own runtime, DLLs on `PATH` (DLLs are position-independent, no relocation) | `UseBundledGStreamer` + win-x64 source. Easy; replaces the NuGet. |
| **macOS** | **Bundle** — official *relocatable* `GStreamer.framework` into `Aurena.app/Contents/Frameworks`, env via the existing re-exec, **sign + notarize** | `UseBundledGStreamer` + osx-arm64 source. The real work; do first. |
| **Linux — Flatpak / .deb / .rpm / Snap** | **Depend** — declare GStreamer via the freedesktop runtime / distro deps (idiomatic; do NOT hand-bundle) | ~no code change; keeps current `gstreamer-sharp-netcore` against provided GStreamer |
| **Linux — Pi 5 kiosk** | **Depend** — apt via existing `deploy/pi5/*` provisioning | **unchanged** |

Bundling is scoped to **Windows + macOS only**. All Linux channels (Pi included) keep
depending on a provided GStreamer — which is exactly the current "system GStreamer" path.

### Why not fork `GstSharpBundle`?

The repo (`aligungr/GstSharpBundle`) is **data-only**: zero `.cs` files, no binding source,
no `Initialize()` — just a ~10-line content csproj plus a checked-in folder of Windows GStreamer
binaries shipped as `contentFiles`. The core binding is published from elsewhere. So there is
nothing meaningful to "build on top of" for macOS. We already have a working macOS binding via
`gstreamer-sharp-netcore` (P/Invokes by leaf name). Replicate the trivial staging *pattern*;
the real work (relocatable framework, staging, env wiring, signing) is ours regardless.

## Target architecture

One `UseBundledGStreamer` MSBuild switch → a per-RID content source → one cross-platform
startup locator that points GStreamer at the bundled dir for the current OS:

- **Windows**: prepend bundled `gstreamer/win-x64/bin` to `PATH` (current model).
- **macOS**: generalize the existing `Program.cs` `EnsureMacGStreamerLibraryPath` re-exec into
  `EnsureBundledGStreamer` — point `DYLD_FALLBACK_LIBRARY_PATH` at `Contents/Frameworks`, plus
  `GST_PLUGIN_SYSTEM_PATH` (bundled plugin dir), `GST_PLUGIN_SCANNER` (bundled scanner),
  `GST_REGISTRY` (writable temp).
- **Linux**: switch **off** — fall through to default system loading (Flatpak runtime / distro).

## Cross-cutting requirements

- **Signing/notarization (macOS):** every bundled dylib must be signed under the hardened
  runtime and the app notarized, or Gatekeeper blocks it. Needs a paid Apple Developer ID.
  (An unsigned DMG also needs a one-time right-click-Open / `xattr -dr com.apple.quarantine`.)
- **Maintenance cost:** every GStreamer security update = re-bundle + re-sign + re-test on
  Windows and macOS.
- **Codec licensing:** once *we* ship the binaries, redistribution licensing is ours (see flags).

---

## GStreamer plugin inventory

Traced from every `ElementFactory.Make`, `Parse.Launch`, `new AppSrc/AppSink`, and
`ElementFactory.Find` in the host + plugins.

### A. Explicitly created elements

| Element | Where | Plugin | Module |
|---------|-------|--------|--------|
| `appsrc` | `GStreamerPcmBridge.cs:70` | app | base |
| `audioconvert` | PcmBridge, CdRipper, TrackSplitter (×5) | audioconvert | base |
| `audioresample` | PcmBridge, CdRipper, TrackSplitter (×5) | audioresample | base |
| `equalizer-10bands` | `GStreamerPcmBridge.cs:79` | equalizer | good |
| `spectrum` | `GStreamerPcmBridge.cs:700` | spectrum | good |
| `pulsesink` | `GStreamerPcmBridge.cs:593` | pulseaudio | good *(Linux only)* |
| `autoaudiosink` | PcmBridge, CdRipper, TrackPreview | autodetect | good |
| `alsasink` | `LinuxDiscService.cs:297` | alsa | base *(Linux only)* |
| `playbin` | `AlbumPcmProvider.cs:39`, `DurationFixService.cs:93` | playback | base |
| `decodebin` | TrackSplitter (×3) | playback | base |
| `appsink` (`new AppSink`) | AlbumPcmProvider, SilenceDetection, Waveform | app | base |
| `filesrc` / `filesink` | CdRipper, TrackSplitter | coreelements | core |
| `fakesink` | `DurationFixService.cs:106` | coreelements | core |
| `capsfilter` | SilenceDetection, Waveform | coreelements | core |
| `wavparse` | `LinuxDiscService.cs:482` | wavparse | good |
| `wavenc` | `LinuxDiscService.cs:577` | wavenc | good |
| `cdparanoiasrc` | `LinuxDiscService.cs:286` | cdparanoia | base *(build-optional)* |
| `flacenc` | `FlacFormatDescriptor.cs:56` | flac | good |
| `lamemp3enc` | `Mp3FormatDescriptor.cs:64` | lame | good *(historically ugly — verify per build)* |
| `vorbisenc` | `OggFormatDescriptor.cs:59` | vorbis | base |
| `oggmux` | `OggFormatDescriptor.cs:63` | ogg | base |
| `fdkaacenc` | `AacFormatDescriptor.cs:59`, `AacSettingsViewModel.cs:31` | fdkaac | **bad** ⚠️ |
| `avenc_aac` | `AacFormatDescriptor.cs:82` (fallback) | libav | **gst-libav** ⚠️ |
| `mp4mux` / `qtmux` | `AacFormatDescriptor.cs:93-94` | isomp4 | good |

`Parse.Launch` strings (`TrackExtractionService.cs:139/241`) =
`filesrc ! decodebin ! audioconvert ! audioresample ! {encoderDesc} ! filesink` — all covered above.

### B. Implicit decode closure (required by playbin/decodebin, not in code)

| Format | Needs (plugin / module) |
|--------|--------------------------|
| type detection | typefindfunctions (base) — required by every decodebin |
| MP3 | mpg123 decode (good) + audioparsers (good) + id3demux (good) |
| FLAC | flac (good) |
| Ogg Vorbis / Opus | ogg + vorbis + opus (base) |
| WAV | wavparse (good) |
| AAC / M4A | isomp4 (good, qtdemux) + audioparsers (good, aacparse) + decoder: libav (`avdec_aac`) or faad (bad) |
| catch-all | gst-libav (`avdec_*`) |

### C. Platform output sinks (auto-selected by `autoaudiosink`)

| OS | Sink plugin / module | Note |
|----|----------------------|------|
| macOS | osxaudio (good) | must ship in bundle |
| Windows | wasapi2 / wasapi / directsound (good) | must ship in bundle |
| Linux | pulseaudio / alsa | provided by runtime/distro |

`pulsesink`-then-`autoaudiosink` fallback is correct: `pulsesink` is null on Win/mac → falls to
`autoaudiosink` → platform sink above.

### D. Module set — ship (Windows + macOS) / declare (Flatpak)

- **gstreamer core** — coreelements
- **gst-plugins-base** — app, audioconvert, audioresample, playback, typefindfunctions, vorbis,
  ogg, opus *(+ alsa, cdparanoia on Linux only)*
- **gst-plugins-good** — autodetect, flac, wavparse, wavenc, isomp4, audioparsers, id3demux,
  equalizer, spectrum, mpg123, lame, **osxaudio** (mac), **wasapi2/directsound** (win),
  pulseaudio (linux)
- **gst-libav** — `avenc_aac` + broad `avdec_*` decode coverage (ship an **LGPL/decode-focused**
  ffmpeg build)
- **gst-plugins-bad** — *only* for `fdkaacenc` (optional; we fall back to `avenc_aac`)
- **gst-plugins-ugly** — **not needed** ✅ (MP3 path uses mpg123/lame from -good)

### E. Caveats & licensing decisions ⚠️

1. **Don't bundle `fdkaac`** on Win/mac (restrictive redistribution license). Ship `avenc_aac`
   (libav) only — already gated by `AacSettingsViewModel.IsFdkAacAvailable` with a working fallback.
2. **`gst-libav`** — bundle an LGPL/decode-focused ffmpeg; avoid patent-encumbered encoders.
   On Flatpak this is the `ffmpeg-full` extension (Flathub policy applies).
3. **`cdparanoiasrc`** is typically **absent from the official GStreamer macOS framework**
   (build-optional). Bundling won't enable CD ripping on macOS — and `LinuxDiscService` is the
   only ripper today. macOS CD ripping is a separate project (mac disc service + libcdio). See
   platform-support-status memory.
4. **`lamemp3enc`** module (good vs ugly) varies by GStreamer version — verify in the exact build.

### Net

Ship **core + base + good + gst-libav** on Windows/macOS (skip ugly entirely, skip fdkaac), plus
the platform sink. On Flatpak, declare the freedesktop runtime + an ffmpeg extension; bundle nothing.

## Other native deps (same bundling story, smaller)

- **fpcalc / Chromaprint** — standalone binary; `FpcalcService` already resolves by path/override.
  Trivial to drop into `Contents/MacOS`.
- **libcdio / cd-paranoia** — only relevant once a macOS CD ripper exists; relocatable with
  `dylibbundler`/`install_name_tool`.
