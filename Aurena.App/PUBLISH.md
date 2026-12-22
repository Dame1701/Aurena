# Aurena — Publishing

All publishing is driven by the `.pubxml` profiles in `Aurena.Linux/Properties/PublishProfiles/`.
Run every command from the **solution root**:

```bash
cd /home/damien/Development/AurenaMusic/Aurena
```

A single `dotnet publish` of the host does everything: it builds and stages all 5 plugins,
copies the Angular web UI into `wwwroot/`, and (on the R2R profiles) crossgen-compiles each
plugin. You do **not** pass `R2RPluginPublish` yourself — it is internal to the build.

## Commands

```bash
# Linux — R2R (host + plugins crossgen'd)
dotnet publish Aurena.Linux/Aurena.Linux.csproj -p:PublishProfile=Linux-R2R

# Linux — plain IL (no crossgen)
dotnet publish Aurena.Linux/Aurena.Linux.csproj -p:PublishProfile=Linux

# Windows — R2R (host + plugins crossgen'd)
dotnet publish Aurena.Windows/Aurena.Windows.csproj -p:PublishProfile=Windows-R2R

# Windows — plain IL (no crossgen)
dotnet publish Aurena.Windows/Aurena.Windows.csproj -p:PublishProfile=Windows

# macOS Apple Silicon — R2R (host + plugins crossgen'd; build on an arm64 Mac)
dotnet publish Aurena.Mac/Aurena.Mac.csproj -p:PublishProfile=macOS-Arm64-R2R
```

## Profiles

| Profile           | RID         | ReadyToRun | Plugins    | Output dir (relative to `Aurena/`)           |
|-------------------|-------------|------------|------------|----------------------------------------------|
| `Linux-R2R`       | `linux-x64` | yes        | crossgen'd | `bin/Release/net10.0/linux-x64/publish-r2r/` |
| `Linux`           | `linux-x64` | no         | plain IL   | `bin/Release/net10.0/linux-x64/publish/`     |
| `Windows-R2R`     | `win-x64`   | yes        | crossgen'd | `bin/Release/net10.0-windows10.0.17763.0/win-x64/publish-r2r/`   |
| `Windows`         | `win-x64`   | no         | plain IL   | `bin/Release/net10.0-windows10.0.17763.0/win-x64/publish/`       |
| `macOS-Arm64-R2R` | `osx-arm64` | yes        | crossgen'd | `bin/Release/net10.0/osx-arm64/publish-r2r/` |

## Distributable bundles (macOS DMG, Linux AppImage)

The profiles above produce framework-dependent folders for the `.deb`/Flatpak/zip channels. Two
extra scripts wrap a publish into a **self-contained, portable single artifact** that bundles both
the .NET runtime and a trimmed GStreamer, so the user installs nothing:

```bash
# macOS — .app + .dmg (run on an arm64 Mac). The wrapper publishes Aurena.Mac (which signs and seals
# the .app) and then runs Aurena.Mac/dmg/build-dmg.sh; see its header.
build-scripts/macos/build-dmg.sh

# Linux — portable .AppImage built in an Ubuntu 22.04 container (glibc 2.35 floor → runs on
# 22.04+, Debian 12+, recent Fedora/Arch). Output: dist/linux/Aurena-<version>-x86_64.AppImage
build-scripts/linux/build-appimage-in-container.sh

# Linux — same script natively (FAST iteration only): glibc floor = THIS box's glibc, so the
# AppImage won't run on older systems. Don't ship this one.
build-scripts/linux/build-appimage.sh
```

The AppImage bundles GStreamer (unlike the `.deb`/Flatpak/Pi channels, which depend on system
GStreamer). It needs no code change: `Program.EnsureBundledGStreamer` is a no-op off macOS, so the
`linuxdeploy-plugin-gstreamer` AppRun hook setting `LD_LIBRARY_PATH` + `GST_*` before launch is all
that's required. The plugin set is trimmed to the app's element inventory and verified with
`gst-inspect-1.0` before the image is sealed. See `docs/multi-platform-bundling.md`.

## Notes

- **Framework-dependent.** All four profiles are `SelfContained=false`; the target machine needs
  the .NET 10 runtime installed (on Windows that means the **ASP.NET Core Runtime**, since the host
  references `Microsoft.AspNetCore.App`).
- **GStreamer is bundled on Windows, system-provided on Linux.** A Windows publish fetches the official
  GStreamer MSVC runtime (version and sha256 pinned in `Aurena.Windows.csproj`, `StageGStreamerRuntime`),
  trims it and stages it under `gstreamer/win-x64/`, so Windows users do **not** install GStreamer.
  Unpacking it needs a Windows host (innoextract 1.9 cannot read the installer; see
  `docs/multi-platform-bundling.md`). Linux
  uses the distro GStreamer — see `INSTALL.md`. Every OS goes through Aurena's own binding
  (`Aurena.Audio/GStreamer/Native`). AAC encoding via `fdkaacenc` is **not** in the
  bundle; on Windows it must fall back to `avenc_aac` (libav) or `mfaacenc` (Media Foundation).
- **`fpcalc` is bundled on every platform.** The `StageBundledFpcalc` target fetches the official
  Chromaprint release binary for the publish RID (the RID→asset table, version and per-asset SHA-256
  all live in `Aurena.Heads.targets`; the download is cached under `~/.cache/aurena/fpcalc`), verifies its
  checksum and drops `fpcalc` + `fpcalc-NOTICE.txt` into the publish root — so AcoustID fingerprinting
  works out of the box with no user install. `FpcalcService` already prefers a copy beside the
  executable over `PATH`, so nothing else is wired, and every downstream packaging script inherits it
  (the macOS `.app` move, the AppImage/Flatpak/Pi5 `cp -a` of the publish dir). On macOS
  `Aurena.Mac/macOS/seal-app.sh` re-signs it with the rest of the bundle's native code — upstream ships it ad-hoc
  "linker-signed", which runs but is not notarizable. A RID with no upstream build warns and publishes
  without it. The first publish for a given RID needs network access; `-p:BundleFpcalc=false` opts out.
  Source builds (`dotnet run`) stage nothing and still want a system `fpcalc` — see `INSTALL.md`.
- **Plugins are only R2R-compiled on the `-R2R` profiles.** The plain profiles deliberately stage
  plugins as plain IL.
- **Clean output is automatic.** The `CleanPublishDir` target (`Aurena.Heads.targets`) wipes the profile's
  `PublishDir` before each publish, so a removed/renamed assembly or dropped plugin never lingers.
  No manual `rm -rf` needed.
- **Stale RID build dirs are handled.** A `dotnet publish -r <rid>` leaves a RID-specific build dir
  (`win-x64`, `linux-x64`) under each plugin's own `bin/<Config>/<TF>/`. Two guards keep these out of
  the staged/published plugins: the `CopyPluginAfterBuild` glob (`Plugins/Directory.Build.targets`)
  **excludes** those RID subfolders when staging, and `CrossgenPluginsForPublish` **deletes** them
  (and the `obj/r2r-plugins/` temp) after copying the crossgen'd DLLs back. Note the legit
  `Plugins/<Plugin>/runtimes/win-*` NuGet native assets are unrelated and stay.
- **Windows builds work from Linux.** The `win-x64` crossgen cross-compiles fine on this machine, so
  all four profiles can be built from the Linux dev box.

> The R2R pipeline is wired into the host publish via the `CopyPluginsToPublishDir` and
> `CrossgenPluginsForPublish` targets in `Aurena.Heads.targets`. Each plugin is R2R-published to a throwaway
> `obj/r2r-plugins/` dir and only its own crossgen'd `.dll`s are copied back over the slim staged
> files — shared/host assemblies come from the host's own R2R closure.
