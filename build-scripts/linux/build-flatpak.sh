#!/usr/bin/env bash
#
# Build a distributable Linux Flatpak for Aurena — the Flatpak analogue of build-appimage.sh.
#
# ── How this differs from the AppImage ────────────────────────────────────────────────────────────
# The AppImage is a portable single file that BUNDLES a trimmed GStreamer + the .NET runtime so it
# runs on a bare desktop. The Flatpak instead DEPENDS on the freedesktop runtime's GStreamer (the
# idiomatic Linux path — see docs/multi-platform-bundling.md), so there is no plugin trim / linuxdeploy
# / glibc-floor container dance here. The runtime provides GStreamer + GL + audio; the ffmpeg-full
# extension provides mp3/aac decode. See io.github.damiencgreen.Aurena.yml.
#
# ── Why we pre-publish on the host ────────────────────────────────────────────────────────────────
# flatpak-builder runs each module in a NETWORK-LESS sandbox, but `dotnet restore` needs the network.
# So we run `dotnet publish --self-contained` on the HOST, stage the result, and the manifest's module
# just copies that prebuilt tree into /app (buildsystem: simple). No .NET SDK is needed in the sandbox.
#
# Env: CONFIGURATION (Release), PUBLISH_READY_TO_RUN (true), REUSE_PUBLISH (0),
#      RUNTIME_VERSION (24.08), OPEN_DIR (1; 0 on headless/CI), INSTALL (0; 1 = install from the remote),
#      REMOTE_NAME (aurena).
# Output: io.github.damiencgreen.Aurena-<version>.flatpak, copied into dist/builds/ — plus the persistent
#         OSTree repo at dist/linux/flatpak-repo, which the 'aurena' user remote serves (this is what gives
#         Discover the icon and author; a bundle install cannot).

set -euo pipefail

APP_ID="io.github.damiencgreen.Aurena"
APP_NAME="Aurena"
RID="linux-x64"
CONFIGURATION="${CONFIGURATION:-Release}"
PUBLISH_READY_TO_RUN="${PUBLISH_READY_TO_RUN:-true}"
RUNTIME_VERSION="${RUNTIME_VERSION:-24.08}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
FLATPAK_DIR="$SCRIPT_DIR/flatpak"
CSPROJ="$REPO_ROOT/Aurena.Linux/Aurena.Linux.csproj"
ICON_SRC="$REPO_ROOT/Aurena.App/Assets/aurena-icon.png"   # 388x386 source; scaled to square PNGs below

DIST="${OUTPUT_DIR:-$REPO_ROOT/dist/linux}"
PUBLISH_DIR="$DIST/flatpak-publish"
WORK_DIR="$DIST/flatpak-build"                        # manifest + staging + builder scratch live here
STAGING="$WORK_DIR/staging"
# The OSTree repo deliberately lives OUTSIDE $WORK_DIR, which is wiped on every run: an install has to keep
# resolving its origin (and pick up later builds as updates), so the repo has to outlive the build that
# made it. It also carries the AppStream catalogue — see the remote step below.
REPO="$DIST/flatpak-repo"
REMOTE="${REMOTE_NAME:-aurena}"                       # user remote pointing at $REPO
BUILDS_DIR="$REPO_ROOT/dist/builds"                   # every OS's final distributable is collected here
source "$REPO_ROOT/build-scripts/lib/reveal.sh"
source "$REPO_ROOT/build-scripts/lib/version.sh"

log()  { printf '\033[1;34m[build-flatpak]\033[0m %s\n' "$*" >&2; }
warn() { printf '\033[1;33m[build-flatpak] WARN:\033[0m %s\n' "$*" >&2; }
die()  { printf '\033[1;31m[build-flatpak] ERROR:\033[0m %s\n' "$*" >&2; exit 1; }

[[ "$(uname -s)" == "Linux" ]] || die "Linux only."

# --- 0. Tooling ------------------------------------------------------------------------------------
# flatpak-builder ships either as a host binary or as the org.flatpak.Builder flatpak (`flatpak run
# org.flatpak.Builder`). Prefer the host binary; fall back to the flatpak. `flatpak` + `magick` (icons)
# are required either way.
command -v dotnet  >/dev/null || die "dotnet not found."
command -v flatpak >/dev/null || die "flatpak not found — install flatpak."
command -v magick  >/dev/null || die "magick (ImageMagick) not found — needed to generate icon sizes."
if command -v flatpak-builder >/dev/null; then
    FB=(flatpak-builder)
elif flatpak info org.flatpak.Builder >/dev/null 2>&1; then
    FB=(flatpak run org.flatpak.Builder)
else
    die "flatpak-builder not found. Install it: flatpak install -y flathub org.flatpak.Builder"
fi

# The manifest pins these — fail early with an actionable message rather than deep inside the builder.
for ref in "org.freedesktop.Platform//$RUNTIME_VERSION" "org.freedesktop.Sdk//$RUNTIME_VERSION" \
           "org.freedesktop.Platform.ffmpeg-full//$RUNTIME_VERSION"; do
    flatpak info "$ref" >/dev/null 2>&1 || \
        die "missing runtime '$ref' — install: flatpak install -y flathub $ref"
done

# --- 1. Version ------------------------------------------------------------------------------------
# From Directory.Build.props (see lib/version.sh) — the same value the assemblies are stamped with.
# Names the bundle and fills @VERSION@ in the metainfo <release>, which is what software centres show.
VERSION="$(read_version)"
log "Aurena $VERSION ($RID) → Flatpak $APP_ID (runtime $RUNTIME_VERSION)"

# --- 2. Publish the self-contained payload ---------------------------------------------------------
# REUSE_PUBLISH=1 reuses an existing publish (dev iteration on the packaging steps). Never for release.
APPHOST="$PUBLISH_DIR/$APP_NAME"
if [[ "${REUSE_PUBLISH:-0}" == "1" && -x "$APPHOST" ]]; then
    log "REUSE_PUBLISH=1 — reusing existing payload at $PUBLISH_DIR"
else
    log "Publishing self-contained $RID…"
    rm -rf "$PUBLISH_DIR"
    dotnet publish "$CSPROJ" \
        -c "$CONFIGURATION" -r "$RID" --self-contained true \
        -p:PublishReadyToRun="$PUBLISH_READY_TO_RUN" \
        -p:PublishDir="$PUBLISH_DIR/" \
        --nologo -v m
    [[ -x "$APPHOST" ]] || die "Publish did not produce an executable apphost at $APPHOST."
fi

# CoreCLR's LTTng trace provider links liblttng-ust — absent in the runtime and never loaded by the
# app. Drop it so nothing tries to dlopen it (mirrors the AppImage build).
rm -f "$PUBLISH_DIR/libcoreclrtraceptprovider.so"

# --- 3. Assemble the staging dir the manifest consumes ---------------------------------------------
# staging/ holds everything the manifest's single `type: dir` source installs: the payload plus the
# desktop, metainfo and icon files. The manifest is copied beside it so `path: staging` resolves.
log "Assembling staging dir…"
rm -rf "$WORK_DIR"
mkdir -p "$STAGING/app" "$STAGING/icons/128x128" "$STAGING/icons/256x256"
cp -a "$PUBLISH_DIR/." "$STAGING/app/"

cp "$FLATPAK_DIR/$APP_ID.yml" "$WORK_DIR/$APP_ID.yml"
cp "$FLATPAK_DIR/$APP_ID.desktop" "$STAGING/$APP_ID.desktop"

# metainfo: substitute the version + release date the manifest can't know statically.
sed -e "s/@VERSION@/$VERSION/g" -e "s/@DATE@/$(date -u +%Y-%m-%d)/g" \
    "$FLATPAK_DIR/$APP_ID.metainfo.xml" > "$STAGING/$APP_ID.metainfo.xml"

# Icons: the source is 388x386. Pad to a centred square (transparent) then downscale — flatpak/AppStream
# want exact square sizes named by app-id.
for size in 128 256; do
    magick "$ICON_SRC" -background none -gravity center -extent 388x388 \
        -resize "${size}x${size}" "$STAGING/icons/${size}x${size}/$APP_ID.png"
done

# --- 4. Build + export + bundle --------------------------------------------------------------------
# flatpak-builder builds the manifest into the OSTree repo (and composes the AppStream catalogue into it
# from the staged metainfo + icons); `flatpak build-bundle` then packs that ref into a single
# distributable .flatpak file (install with `flatpak install --user ./Aurena.flatpak`).
BUILD="$WORK_DIR/build"
log "Running flatpak-builder (${FB[*]})…"
( cd "$WORK_DIR" && "${FB[@]}" --force-clean --disable-rofiles-fuse \
    --repo="$REPO" "$BUILD" "$APP_ID.yml" )

OUT="$DIST/$APP_ID-$VERSION.flatpak"
log "Bundling → $(basename "$OUT")…"
flatpak build-bundle "$REPO" "$OUT" "$APP_ID"
[[ -f "$OUT" ]] || die "build-bundle did not produce $OUT."

# --- 5. Point a user remote at the repo -------------------------------------------------------------
# Installing the .flatpak bundle gives the app a 'disabled,no-enumerate' origin, which carries no AppStream
# catalogue — so Discover (and GNOME Software) show a placeholder icon and "Unknown author" however good
# the metainfo is. A real remote hands them the icon, developer, summary and screenshots flatpak-builder
# already composed into $REPO. The URL is refreshed every run in case $DIST moved.
log "Pointing remote '$REMOTE' at $REPO…"
flatpak remote-add --user --no-gpg-verify --if-not-exists "$REMOTE" "file://$REPO"
flatpak remote-modify --user --no-gpg-verify --url="file://$REPO" "$REMOTE"
flatpak update --user --appstream "$REMOTE" >/dev/null 2>&1 || \
    warn "AppStream refresh for '$REMOTE' failed — Discover may still show a placeholder icon."

# --- 6. Optionally install, then collect + report --------------------------------------------------
if [[ "${INSTALL:-0}" == "1" ]]; then
    # Origin is fixed at install time, so an app installed from the bundle (or an older remote name) has to
    # go before it can come back from '$REMOTE'. Uninstall keeps ~/.var/app — settings, database, secrets —
    # because --delete-data is not passed.
    ORIGIN="$(flatpak info --user -o "$APP_ID" 2>/dev/null || true)"
    if [[ -n "$ORIGIN" && "$ORIGIN" != "$REMOTE" ]]; then
        log "Replacing the '$ORIGIN' install with one from '$REMOTE' (app data is kept)…"
        flatpak uninstall -y --user "$APP_ID"
    fi
    log "INSTALL=1 — installing from '$REMOTE' for the current user…"
    flatpak install -y --user --reinstall "$REMOTE" "$APP_ID"
    log "Installed. Run with: flatpak run $APP_ID"
fi

mkdir -p "$BUILDS_DIR"
cp -f "$OUT" "$BUILDS_DIR/"
log "Done: $OUT ($(du -sh "$OUT" | cut -f1))"
log "Collected: $BUILDS_DIR/$(basename "$OUT")"
log "Install:   flatpak install --user $BUILDS_DIR/$(basename "$OUT")"
log "Run:       flatpak run $APP_ID"
reveal_file "$BUILDS_DIR/$(basename "$OUT")"
