# Multi-platform bundling — GStreamer & native deps

Status: **in progress (macOS).** This document captures the strategy and the
foundational GStreamer plugin inventory so the macOS bundle, the Windows bundle, and the
Linux (Flatpak/distro) manifests can all be built from one source of truth.

> **Just want to build the macOS app/DMG?** See [building-macos.md](building-macos.md) for the
> practical how-to (running the scripts, bumping the GStreamer version). This doc is the design.

### Implementation progress — macOS

- **Phase 1 — startup locator: done.** `Program.EnsureBundledGStreamer` (was
  `EnsureMacGStreamerLibraryPath`) prefers a `GStreamer.framework` bundled at
  `Aurena.app/Contents/Frameworks` and points `DYLD_FALLBACK_LIBRARY_PATH` +
  `GST_PLUGIN_SYSTEM_PATH` + `GST_PLUGIN_SCANNER` + `GST_REGISTRY` (writable temp) at it via the
  existing re-exec; falls back to the system (Homebrew) install when no framework is bundled.
- **Phase 2 — MSBuild staging: done.** `UseBundledGStreamer=true` makes the `osx` publish copy
  `$(GStreamerFrameworkPath)` (default `Aurena.Mac/macOS/GStreamer.framework`, git-ignored) into
  `Contents/Frameworks` via `ditto` (preserves the framework's symlinks). Off by default — the
  unbundled "depend on system GStreamer" path is unchanged. Errors clearly if the switch is on but
  the framework is absent.
- **Phase 3 — framework fetch/trim: done.** `build-scripts/macos/fetch-gstreamer-framework.sh` downloads
  the official 1.28.4 universal `.pkg` (cached), assembles the framework from its component payloads
  (skipping the GPL/patent-restricted and non-audio components), trims plugins to a 24-module
  allowlist, prunes orphan shared libs via an `otool -L` dependency closure (keeping dlopen'd libs
  like `libsoup` explicitly), thins to arm64, ad-hoc re-signs, and **verifies all 38 required
  elements resolve**. Output: `Aurena.Mac/macOS/GStreamer.framework`, **63 MB** (from ~600 MB installed).
  Relocation works purely via the locator's env (absolute install names fall back by leaf name when
  `/Library/Frameworks/GStreamer.framework` is absent) — no `install_name_tool` rewrite needed.
- **Phase 4 — DMG: ad-hoc done; notarization blocked on a layout change.**
  `dotnet publish Aurena.Mac` (profile `macOS-Arm64-R2R`) produces the self-contained bundled `.app`,
  strips `.pdb`s, and signs every Mach-O + the framework and seals the bundle (`Aurena.Mac/macOS/seal-app.sh`);
  `Aurena.Mac/dmg/build-dmg.sh <app> <dmg>` builds a styled drag-to-Applications DMG. The window styling
  (background art, icon layout, volume icon) is applied with `create-dmg` — a `brew` dependency that
  drives Finder, so `STYLED=0` falls back to a plain `hdiutil` image for headless CI. The background
  is authored @2x (`Aurena.Mac/dmg/background@2x.png`) and DPI-tagged to 144 at build time
  so it renders at the window's point size; re-tune the layout with `Aurena.Mac/dmg/arrange.sh`.
  With no `CODESIGN_IDENTITY` it produces a working **ad-hoc** DMG (`Aurena-1.0.0-arm64.dmg`) that
  runs locally — verified to mount, launch, and load the bundled framework. Entitlements live in
  `Aurena.Mac/macOS/Aurena.entitlements` (JIT + unsigned-exec-memory for CoreCLR, disable-library-
  validation for the unsigned GStreamer dylibs, **allow-dyld-environment-variables** — the hardened
  runtime would otherwise strip the `DYLD_*` the locator sets). Developer ID signing + `notarytool`
  are wired but gated (no identity on the dev machine) **and** blocked by the signing issue below.

### macOS signing — the Contents/MacOS layout (resolved 2026-09-20)

`codesign` treats **every file in `Contents/MacOS` as nested code**, and the `CreateMacAppBundle`
task puts the whole self-contained payload there: ~670 managed PE assemblies, non-code files
(`appsettings.json`, `*.runtimeconfig.json`, fpcalc's licence text) and code-bearing subdirectories
(`Plugins/<X>.Plugin/`, `Skins/`). The whole-bundle seal therefore failed — "code object is not
signed at all" on a `.json`, then "bundle format unrecognized" on a `.Plugin` directory, whose
suffix collides with the macOS `.plugin` bundle extension.

The cost of shipping unsealed was worse than it looked. An unsealed bundle is not merely *unsigned*:
its main executable carries the SDK's ad-hoc signature, which references resources that the bundle
has no seal for, so `spctl` reports `code has no resources but signature indicates they must be
present`. Gatekeeper renders that as **"Aurena is damaged and can't be opened"**, which
right-click → Open cannot clear — the user is pushed to a terminal command. A *valid* but untrusted
signature gets the ordinary "Apple could not verify…" prompt and the right-click → Open escape
hatch. The seal, not the Developer ID, is what separates those two experiences.

**The fix** (`Aurena.Mac/macOS/seal-app.sh` steps 2 and 3, run at the end of publish):

1. Move `Plugins/` and `Skins/` to `Contents/Resources`, where they are sealed as resources rather
   than scanned as code. A directory cannot be signed as a flat file, so this is the only option for
   those two; everything else in `Contents/MacOS` can be signed individually.
2. Sign every remaining file in `Contents/MacOS` regardless of type, main executable last. For a
   non-Mach-O file codesign stores the signature beside the file instead of rewriting it, so the
   managed assemblies the runtime loads are byte-identical.
3. Seal the bundle on the ad-hoc path too, not only for Developer ID, then `codesign --verify
   --deep --strict` and fail the build if it does not hold.

The app finds the relocated payload through `AurenaPaths.BundledPayloadDirectory`, which returns
`Contents/Resources` when `AppContext.BaseDirectory` is a bundle's `Contents/MacOS` and the
directory exists, and the base directory everywhere else — so Linux and Windows are unaffected and a
bundle built before the move still starts. `RemoteWeb.Plugin`'s `wwwroot` needed no change: it
already resolves relative to its own assembly, so it travels with the plugin folder.

Result: `codesign --verify --deep --strict` passes, `Sealed Resources version=2`, and the bundle
identifier is the real `com.damiencgreen.aurena` rather than `apphost`. `spctl` still reports
`rejected` — correct for an ad-hoc build with no Developer ID, and the "Apple could not verify"
path rather than the "damaged" one.

**Still unexercised:** notarization itself, which needs a real Developer ID. The layout no longer
blocks it. The user-visible dialogue should be confirmed from a downloaded DMG on a second Mac — a
locally built copy carries no quarantine attribute and cannot show what a user sees.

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
| **Linux — AppImage** | **Bundle** — portable single file; `linuxdeploy-plugin-gstreamer` bundles the trimmed plugin set + transitive `.so`s and wires the env via an AppRun hook | **no code change** — `EnsureBundledGStreamer` is a no-op off macOS, so the AppRun env (`LD_LIBRARY_PATH` + `GST_*`, set before launch) is sufficient. See `build-scripts/linux/build-appimage.sh`. |
| **Linux — Pi 5 kiosk** | **Depend** — apt via existing `deploy/pi5/*` provisioning | **unchanged** |

Bundling covers **Windows + macOS + the Linux AppImage**. The *other* Linux channels (Flatpak,
`.deb`/`.rpm`, Snap, Pi) keep depending on a provided GStreamer — the current "system GStreamer"
path. The AppImage is the exception: its whole premise is "double-click on a bare desktop", so it
bundles GStreamer like the Win/mac artifacts do.

### Implementation progress — Linux AppImage

- **`build-scripts/linux/build-appimage.sh`** publishes a self-contained `linux-x64` (R2R) payload into an
  AppDir, stages a **trimmed** GStreamer plugin set (the §D inventory projected to Linux: core +
  base + good + gst-libav, plus the Linux-only `pulseaudio`/`alsa`/`cdparanoia` sinks; `fdkaac` +
  -ugly excluded), runs `linuxdeploy --plugin gstreamer` to bundle those plugins + every transitive
  dep and install the env-setting AppRun hook, then **verifies all required elements resolve** with
  `gst-inspect-1.0` against the bundled set before sealing. No `install_name`/`patchelf` rewrite of
  GStreamer is needed — the AppRun's `LD_LIBRARY_PATH` resolves the binding's by-leaf-name P/Invoke.
- **glibc floor.** An AppImage links the *target's* glibc but bundles the *build host's* libs, so its
  floor = the build host's glibc. `build-scripts/linux/build-appimage-in-container.sh` runs the build in an
  Ubuntu 22.04 container (glibc 2.35, GStreamer 1.20) so the artifact runs on 22.04+/Debian 12+/recent
  Fedora/Arch. Microsoft publishes **no** 22.04 (.NET 10) SDK image (only noble/2.39, Debian
  bookworm/2.36, Azure Linux, Alpine — none at 2.35), so `build-scripts/linux/Containerfile` starts from
  plain `ubuntu:22.04` and installs the .NET 10 SDK via `dotnet-install.sh`. The wrapper `podman
  build`s that into a cached local image (built once, reused per run), then runs it over the bind-
  mounted repo. Running the script natively is fast-iteration only; its floor is the dev box's glibc.
- **No signing.** Linux has no Gatekeeper equivalent — none of the DMG's sign/notarize complexity.

### Implementation progress — Windows trim

- **`build-scripts/windows/trim-gstreamer.ps1`** brings the Windows bundle into line with macOS/Linux.
  The `GstSharpBundle.Windows.X64` contentFiles copy the **entire untrimmed** runtime into publish
  (243 plugins, plus video/graphics libs like `libx264`/`libsrt`), which is why the Windows zip was
  ~2x the mac/Linux size. The `TrimBundledGStreamer` MSBuild target (in `Aurena.Windows.csproj`, last in
  `ZipWindowsPublish`'s `DependsOnTargets`, so it runs before the zip) invokes the script on the
  published `gstreamer/win-x64` tree: it (1) deletes every plugin not on the §D allowlist (the Windows
  projection — mac's `osxaudio` sink swapped for `directsound`/`wasapi`/`wasapi2`), (2) drops dev cruft
  (headers, mingw `*.a`, pkgconfig, locales), and (3) prunes orphaned `bin\*.dll` via a **PE-import
  dependency-closure walk** seeded from the kept plugins, the plugin scanner, the binding's P/Invoke
  libs and the dlopen'd `gioopenssl` TLS module — dropping `libx264`/`libsrt`/the video codec
  libs while keeping `avcodec`/`avformat`/`avutil` (libav), `orc`, and `libssl`/`libcrypto` (https).
  Runs under the same PowerShell as the zip (`powershell.exe` on Windows, `pwsh` cross-publishing).
  Measured on `1.24.3-preview6`: **270.7 MB → 50.5 MB** (28 plugins kept, 215 removed; 83 orphaned
  bin dlls pruned). Escape hatch: `-p:KeepAllGStreamerPlugins=true` ships the untrimmed runtime.
- **The Windows binding is not `gstreamer-sharp-netcore`.** `UseBundledWindowsGStreamer` swaps it for
  `GstSharpBundle`, whose DllImport set is a **superset**: it also P/Invokes `gstrtspserver-1.0-0`.
  Nothing in the kept plugin graph imports that lib, so seeding the closure with the macOS/Linux
  `BINDING_LIBS` list pruned it — and the binding's `ObjectManager.Initialize()` resolves *every*
  DllImport target eagerly on first touch of any wrapped type, so the first trimmed Windows run died
  with `TypeInitializationException` → `DllNotFoundException: gstrtspserver-1.0-0.dll` at
  `new Gst.App.AppSrc(...)`, before a single element was looked up. Fixed by seeding from
  `GstSharpBundle.dll`'s actual DllImport set. When the binding package is bumped, re-derive the list
  from the assembly rather than assuming parity with mac.
- **Verification safety net.** Two checks, in order:
  1. **Binding libs present** — asserted directly after the prune, on every host (no Windows needed),
     and fails the build if one went missing. `gst-inspect` cannot catch this class: the libs are
     loaded by the binding before any element lookup happens. Mirrors the macOS script's check.
  2. **Required elements resolve** — runs `gst-inspect-1.0.exe` against the required element list and
     fails the build if the trim removed something needed. That exe is a Windows PE, so it only runs
     on a Windows host; cross-publishing from macOS/Linux skips it with a warning and defers to the
     first Windows run.
  **Smoke-tested on Windows hardware:** first run surfaced the `gstrtspserver` prune above; the
  binding-lib assertion was added so that failure mode is caught at build time from now on.

### Implementation progress — Linux Flatpak

- **Done — `build-scripts/linux/flatpak/`.** The Flatpak realizes the *depend* strategy above: it does
  **not** bundle GStreamer. `org.freedesktop.Platform//24.08` provides GStreamer core+base+good and
  every P/Invoke lib the `gstreamer-sharp` binding loads eagerly (incl. `libgstwebrtc`/`libgstrtsp` —
  the ones the AppImage must bundle explicitly); the `org.freedesktop.Platform.ffmpeg-full` extension
  (mounted at `/app/lib/ffmpeg`) supplies `avdec_mp3`/`avdec_aac`. **No app code change** —
  `Program.EnsureBundledGStreamer` is a no-op off macOS, so the runtime's GStreamer looks like the
  system one. Verified in-sandbox: all required elements resolve and the app boots (plugins load, EF
  migrates into the sandboxed data dir).
- **No compile in the sandbox.** `flatpak-builder` runs each module network-less, but `dotnet restore`
  needs the network. So `build-flatpak.sh` runs `dotnet publish --self-contained` on the **host**,
  stages the payload, and the manifest's `simple` module just copies that tree into `/app` — the same
  self-contained payload the AppImage uses, minus the GStreamer bundling. No glibc-floor container is
  needed: the runtime, not the host, provides glibc.
- **Sandbox holes (`io.github.damiencgreen.Aurena.yml` `finish-args`).** `--share=network` covers every
  networked feature in one hole — RemoteWeb's inbound `0.0.0.0` LAN server + Subsonic/AudioMuseAI
  outbound + the loopback Assistant MCP server; `--filesystem=host` so a library can live anywhere
  (external drives / NAS mounts), chosen over `--filesystem=home`; `--socket=x11` (Avalonia's X11
  backend needs the real X socket — **not** `fallback-x11`, which withholds X11 on a Wayland host and
  leaves it with no display), plus `wayland`/`pulseaudio`/`--device=dri`. The `LocalApplicationData`
  data dir (`AurenaPaths`) is auto-remapped by Flatpak into `~/.var/app/<id>/data`, so no path change.
- **App ID `io.github.damiencgreen.Aurena`** (Flathub-standard rDNS for a domainless hobby app). Output
  is a single `.flatpak` bundle in `dist/builds/`; `INSTALL=1` also installs it for the current user.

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
| `rganalysis` | `GStreamerLoudnessAnalyser.cs` (deep loudness analysis, file + PCM) | replaygain | good |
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
- **gst-plugins-good** — autodetect, flac, wavparse, wavenc, wavpack, isomp4, audioparsers, id3demux,
  apetag, equalizer, spectrum, mpg123, lame, **osxaudio** (mac), **wasapi2/directsound** (win),
  pulseaudio (linux)
- **gst-libav** — `avenc_aac` + broad `avdec_*` decode coverage (ship an **LGPL/decode-focused**
  ffmpeg build). Also what decodes APE, Musepack and 16-bit AIFF, with no plugin of their own
- **gst-plugins-bad** — **aiff** (`aiffparse`, the only thing in the stack that reads a 24-bit AIFF —
  gst-libav's demuxer emits `pcm_s24be`, which it has no mapping for), plus `fdkaacenc` which stays
  excluded (optional; we fall back to `avenc_aac`). On Linux this is `gstreamer1.0-plugins-bad`, whose
  shared library the binding's `libgstwebrtc` already required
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
5. **`wavpack` and `aiff`** change nothing here: `wavpack` is LGPL over a BSD library and `aiff` is LGPL
   and not patent-encumbered, so taking one plugin out of -bad pulls in no new licence obligation and
   nothing from -ugly. Both are ~100–200 KB and add no shared library to the closure that is not already
   in it (`libwavpack` is linked by the plugin, so the orphan-prune walk keeps it).

### Net

Ship **core + base + good + gst-libav + the `aiff` plugin from -bad** on Windows/macOS (skip ugly
entirely, skip fdkaac), plus the platform sink. On Flatpak, declare the freedesktop runtime + an ffmpeg
extension; bundle nothing.

## Other native deps (same bundling story, smaller)

- **fpcalc / Chromaprint** — ✅ **done, all platforms.** The `StageBundledFpcalc` target
  (`Aurena.csproj`) fetches the official upstream release binary for the publish RID, checksum-verifies
  it and stages it into `PublishDir` — which is `Contents/MacOS` after the `.app` move, `usr/bin` in
  the AppImage, and the app root on Windows. `FpcalcService` already resolves a copy beside the
  executable ahead of `PATH`, so no code changed. Unlike GStreamer this bundles on **every** channel,
  Flatpak and Pi included: the binaries are single self-contained executables (the Linux ones fully
  static, so no glibc floor), which makes "depend on the distro package" the weaker option. LGPL
  redistribution is covered by `build/fpcalc-NOTICE.txt` + `build/fpcalc-LICENSE.txt`, both staged
  alongside the binary. macOS re-signing happens in `seal-app.sh` (upstream's ad-hoc linker signature
  is not notarizable). ⚠️ **Flathub caveat:** a *submitted* Flatpak should build Chromaprint from source
  as a manifest module (as libcdio/libsecret already are) rather than ship the prebuilt binary — publish
  that build with `-p:BundleFpcalc=false`. Irrelevant to the locally-built `.flatpak` bundle.
- **libcdio / cd-paranoia** — only relevant once a macOS CD ripper exists; relocatable with
  `dylibbundler`/`install_name_tool`.
