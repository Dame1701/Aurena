# Building Aurena for macOS

How to build the macOS `.app` and `.dmg`. The build bundles a trimmed GStreamer runtime inside the
app so users need **no `brew install`** step. For the strategy and design behind this, see
[multi-platform-bundling.md](multi-platform-bundling.md); this doc is the practical how-to.

## Prerequisites

- macOS on **Apple Silicon** (arm64). The default build targets `osx-arm64`.
- The **.NET SDK** (version per `global.json` / the repo's target framework).
- Xcode Command Line Tools (`xcode-select --install`) — provides `codesign`, `hdiutil`, `lipo`,
  `pkgutil`, `ditto`.
- **`create-dmg`** (`brew install create-dmg`) — styles the DMG window. Only needed for the default
  styled build; set `STYLED=0` to fall back to a plain image without it (e.g. on headless CI, where
  create-dmg's Finder scripting can't run).
- ~1 GB free disk for the GStreamer download + cache + publish output.
- No Apple Developer ID is required for a local build (it ad-hoc signs). See
  [Signing & notarization](#signing--notarization) for distribution.

## Quick start

From the repo root:

```sh
./build-scripts/macos/build-dmg.sh
```

That's it. The script:

1. Fetches + trims the GStreamer framework if it isn't already present (runs
   `fetch-gstreamer-framework.sh` for you the first time).
2. Publishes a self-contained `osx-arm64` build with the framework bundled inside the `.app`.
3. Ad-hoc signs every native binary.
4. Builds `dist/macos/Aurena-<version>-arm64.dmg` — a styled window (background art, laid-out icons,
   volume icon) via `create-dmg` — and opens it in Finder.

The first run downloads ~146 MB of GStreamer (cached afterwards), so it takes a few minutes;
later runs are much faster.

### Faster iteration

The default is a Release build with ReadyToRun (crossgen), which is slow. For a quick test build,
turn R2R off:

```sh
PUBLISH_READY_TO_RUN=false ./build-scripts/macos/build-dmg.sh
```

### Useful environment variables

| Variable | Default | Purpose |
|----------|---------|---------|
| `PUBLISH_READY_TO_RUN` | `true` | Set `false` to skip crossgen for a much faster build. |
| `CONFIGURATION` | `Release` | Build configuration. |
| `OPEN_DMG` | `1` | Set `0` to not open the DMG in Finder (e.g. on CI). |
| `CODESIGN_IDENTITY` | _(empty)_ | Developer ID for a distributable signed build — see below. |
| `NOTARY_PROFILE` | _(empty)_ | `notarytool` keychain profile to notarize after signing. |
| `GST_FRAMEWORK` | `Aurena/macOS/GStreamer.framework` | Path to the bundled framework. |
| `STYLED` | `1` | Set `0` to build a plain (unstyled) DMG without `create-dmg` (headless CI). |
| `BACKGROUND` | `Aurena/macOS/aurena-dmg-background@2x.png` | DMG window background (authored @2x). |

## The scripts

All live in `build-scripts/macos/`.

- **`fetch-gstreamer-framework.sh`** — downloads the official GStreamer macOS `.pkg`, assembles a
  relocatable `GStreamer.framework` from its component payloads, trims it to just the plugins and
  libraries Aurena needs (~64 MB, down from ~600 MB installed), ad-hoc signs it, and verifies it.
  Output: `Aurena/macOS/GStreamer.framework` (git-ignored — too large to check in).
- **`build-dmg.sh`** — publishes the app, stages the framework into `Aurena.app/Contents/Frameworks`,
  signs, and packages the styled DMG. Calls the fetch script automatically if the framework is
  missing.
- **`dmg-arrange.sh`** — helper for re-tuning the DMG window layout when the background art changes.
  `build` mounts a writable scratch volume so you can drag the icons / resize the window in Finder,
  `capture` reads the new window size + icon positions back out (paste them into `build-dmg.sh`'s
  layout block), and `clean` unmounts + deletes the scratch image.

You normally only run `build-dmg.sh`. Run `fetch-gstreamer-framework.sh` directly only when bumping
the GStreamer version (below) or to force a clean re-fetch, and `dmg-arrange.sh` only when reworking
the window styling.

## Bumping the GStreamer version

The pinned version lives in **one place**: `GST_VERSION` near the top of
`build-scripts/macos/fetch-gstreamer-framework.sh` (currently `1.28.4`). To bump it:

1. **Pick a stable version.** List what's published:

   ```sh
   curl -fsSL https://gstreamer.freedesktop.org/data/pkg/osx/ | grep -oE '1\.[0-9]+\.[0-9]+/'
   ```

   Use a stable release (even minor: `1.26.x`, `1.28.x`). Avoid odd-minor dev releases (`1.29.x`).

2. **Set the version.** Either edit `GST_VERSION` in the script, or pass it for a one-off:

   ```sh
   GST_VERSION=1.28.5 ./build-scripts/macos/fetch-gstreamer-framework.sh
   ```

3. **Let the script verify.** It re-downloads, re-trims, and runs two checks that fail the build if
   the new version breaks an assumption:
   - **Binding libraries** — the 14 core libs the `gstreamer-sharp-netcore` binding P/Invokes at
     startup (incl. `gstwebrtc`) must all survive the trim. A miss here would be a
     `DllNotFoundException` at launch, not a missing element, so it is checked separately.
   - **Required elements** — all 38 elements Aurena uses (`playbin`, `avdec_aac`, `osxaudiosink`,
     `lamemp3enc`, `souphttpsrc`, …) must resolve against the trimmed framework.

   If either fails, the script tells you exactly which lib/element went missing and which list to
   add it to (`BINDING_LIBS`, `KEEP_PLUGINS`, or `KEEP_LIBS`).

4. **If a check fails after the bump**, the GStreamer project moved something between versions
   (renamed a plugin, split a library). Fix it by editing the relevant list in the script:
   - A missing **element** → its plugin module was dropped. Add the module to `KEEP_PLUGINS`.
   - A missing **binding lib** → add it to `BINDING_LIBS`. Re-derive the full set if needed:
     `strings <publish>/gstreamer-sharp-netcore.dll | grep -oE '[a-z]+-1\.0-0\.dll' | sort -u`.
   - A library that is **`dlopen`'d** (not linked, so the prune can't see it — e.g. `libsoup`) →
     add it to `KEEP_LIBS`.

5. **Rebuild the DMG** and smoke-test playback (see [Verifying](#verifying-a-build)):

   ```sh
   ./build-scripts/macos/build-dmg.sh
   ```

6. **Commit the script change** (the `GST_VERSION` bump and any list edits). The framework binary
   itself is git-ignored and regenerated by the script, so it is never committed.

## Verifying a build

After building, confirm GStreamer initialises and playback works — the trim is the main risk:

1. Mount the DMG, drag `Aurena.app` to `/Applications`.
2. Because the build is ad-hoc signed, clear the download quarantine once (the DMG's *Read Me*
   explains this for end users):

   ```sh
   xattr -dr com.apple.quarantine /Applications/Aurena.app
   ```

3. Launch it and play a track. If GStreamer init fails you'll see a
   `TypeInitializationException` for `Gst.Application` in the logs (under
   `~/Library/Application Support/Aurena/logs/`) — almost always a trimmed-too-far library; see
   step 4 of the version-bump section.

## Signing & notarization

Without `CODESIGN_IDENTITY`, the build is **ad-hoc signed**: it runs locally and on machines where
the user clears the quarantine flag (the DMG ships a *Read Me* with the one-line command). This is
the supported path today.

For a build that opens with no warnings on other people's Macs you need a paid **Apple Developer
ID** to sign and notarize:

```sh
CODESIGN_IDENTITY="Developer ID Application: Your Name (TEAMID)" \
NOTARY_PROFILE="aurena-notary" \
./build-scripts/macos/build-dmg.sh
```

⚠️ **Notarization is not yet working** — it is blocked by the bundle layout (everything lives in
`Contents/MacOS`, which `codesign` cannot whole-bundle-seal for a .NET self-contained app). The
entitlements and the signing/notarize steps are wired up, but the layout fix must be done and
iterated against a real Developer ID first. See the "macOS signing" section of
[multi-platform-bundling.md](multi-platform-bundling.md) for the full explanation and the planned
fix.
