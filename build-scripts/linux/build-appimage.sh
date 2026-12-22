#!/usr/bin/env bash
#
# Build a distributable Linux .AppImage for Aurena — the Linux analogue of build-scripts/macos/build-dmg.sh.
#
# Unlike Aurena's other Linux channels (.deb / Flatpak / Pi), which DEPEND on a system GStreamer
# (see docs/multi-platform-bundling.md), the AppImage is a *portable single file*: it bundles both
# the self-contained .NET 10 runtime AND a trimmed GStreamer, so a user can double-click it on a bare
# desktop with nothing pre-installed. GStreamer is bundled by `linuxdeploy-plugin-gstreamer`, which
# copies our plugin allowlist + every transitive .so dep and installs an AppRun hook that wires
# LD_LIBRARY_PATH + GST_PLUGIN_SYSTEM_PATH + GST_PLUGIN_SCANNER before the app starts. The app needs no
# code change for this: Program.EnsureBundledGStreamer is a no-op off macOS, so on Linux the bundled
# GStreamer simply looks like the system one once the AppRun env is in place.
#
# ── GLIBC FLOOR ──────────────────────────────────────────────────────────────────────────────────
# An AppImage links against the TARGET's glibc but bundles libs from the BUILD host, so its floor =
# the build host's glibc. Built natively on a modern distro, it only runs on that-or-newer systems.
# For a *distributable* build, run this inside the Ubuntu 22.04 container (glibc 2.35, GStreamer 1.20,
# .NET 10's own supported floor) — see build-appimage-in-container.sh, which apt-installs the GStreamer
# plugin set and then execs this script. Run directly only for quick local iteration.
#
# Env: CONFIGURATION (Release), PUBLISH_READY_TO_RUN (true), OUTPUT_DIR (dist/linux),
#      OPEN_DIR (1; 0 on headless CI), KEEP_ALL_PLUGINS (0; 1 = skip the trim).
# Output: the .AppImage is copied to dist/builds/ (the shared collection folder for every OS's build).

set -euo pipefail

APP_NAME="Aurena"
RID="linux-x64"
CONFIGURATION="${CONFIGURATION:-Release}"
PUBLISH_READY_TO_RUN="${PUBLISH_READY_TO_RUN:-true}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
CSPROJ="$REPO_ROOT/Aurena.Linux/Aurena.Linux.csproj"
# A pre-sized 256x256 square PNG — linuxdeploy rejects non-square / non-standard icon sizes, and the
# source Assets/aurena-icon.png is 388x386. Regenerate with: magick Aurena.App/Assets/aurena-icon.png
# -background none -gravity center -extent 388x388 -resize 256x256 build-scripts/linux/aurena.png
ICON_SRC="$SCRIPT_DIR/aurena.png"
DESKTOP_SRC="$SCRIPT_DIR/aurena.desktop"

DIST="${OUTPUT_DIR:-$REPO_ROOT/dist/linux}"
PUBLISH_DIR="$DIST/publish"
BUILDS_DIR="$REPO_ROOT/dist/builds"     # every OS's final distributable is collected here
source "$REPO_ROOT/build-scripts/lib/reveal.sh"
source "$REPO_ROOT/build-scripts/lib/version.sh"
APPDIR="$DIST/AppDir"
CACHE_DIR="${CACHE_DIR:-$HOME/.cache/aurena/appimage}"

# appimagetool/linuxdeploy need FUSE to self-mount; containers and many CI runners have none. This
# tells them to extract-and-run instead, which works everywhere.
export APPIMAGE_EXTRACT_AND_RUN=1

# All diagnostics go to stderr so stdout stays clean for command-substitution returns (fetch_tool).
log()  { printf '\033[1;34m[build-appimage]\033[0m %s\n' "$*" >&2; }
warn() { printf '\033[1;33m[build-appimage] WARN:\033[0m %s\n' "$*" >&2; }
die()  { printf '\033[1;31m[build-appimage] ERROR:\033[0m %s\n' "$*" >&2; exit 1; }

[[ "$(uname -s)" == "Linux" ]] || die "Linux only."

# GStreamer plugin allowlist — the Linux projection of docs/multi-platform-bundling.md §D (core + base
# + good + gst-libav), minus the Windows/macOS-only sinks, plus the Linux-only pulse/alsa/cdparanoia.
# Each entry is a module name -> libgst<module>.so. fdkaac and -ugly are deliberately excluded.
KEEP_PLUGINS=(
    coreelements app typefindfunctions playback         # core graph + type detection
    audioconvert audioresample volume                   # raw-audio plumbing (playsink auto-plugs volume)
    autodetect                                          # autoaudiosink
    ogg vorbis opus flac wavparse wavenc                 # ogg/vorbis/opus/flac/wav containers+codecs
    wavpack aiff                                        # WavPack decode (-good); AIFF parse (-bad, the package libgstwebrtc already needs)
    isomp4 audioparsers id3demux mpg123 lame             # mp4 mux/demux, aac/mp3 parsers, id3, mp3 dec/enc
    equalizer spectrum                                  # DSP elements (equalizer-10bands, spectrum)
    replaygain                                          # rganalysis — deep loudness analysis (ReplayGain / EBU R128)
    soup                                                # souphttpsrc — podcast http(s) streaming
    libav                                               # avenc_aac + broad avdec_* decode coverage
    pulseaudio alsa cdparanoia                          # Linux output sinks + CD ripping (alsa/cdparanoia optional)
)

# Core GStreamer shared libraries the gstreamer-sharp-netcore binding P/Invokes by leaf name and loads
# EAGERLY in Gst.Application's static ctor — before any plugin/element exists. None of the kept audio
# plugins link gstwebrtc/gstcontroller/gstnet/gstrtsp/gstsdp/gstrtp/gstfft/gstvideo, so linuxdeploy's
# plugin-dep walk never bundles them and Application.Init() dies with DllNotFoundException (e.g.
# 'gstwebrtc-1.0-0.dll'). Fed to linuxdeploy as --library so they (and their deps) are bundled anyway.
# This is the binding's full DllImport set — mirrors fetch-gstreamer-framework.sh's BINDING_LIBS.
BINDING_LIBS=(
    libgstreamer-1.0.so.0 libgstbase-1.0.so.0 libgstapp-1.0.so.0 libgstaudio-1.0.so.0
    libgstvideo-1.0.so.0 libgstpbutils-1.0.so.0 libgsttag-1.0.so.0 libgstfft-1.0.so.0
    libgstrtp-1.0.so.0 libgstcontroller-1.0.so.0 libgstnet-1.0.so.0 libgstrtsp-1.0.so.0
    libgstsdp-1.0.so.0 libgstwebrtc-1.0.so.0
)

# Aurena's ISecretStore reaches the desktop keyring through SecretServiceStore, which P/Invokes
# libsecret by leaf name — nothing links it, so linuxdeploy's dependency walk never finds it. Its other
# two P/Invoke targets (libglib/libgobject) arrive transitively with GStreamer. A miss is not fatal:
# OsSecretStore then falls back to unencrypted plaintext storage, so the app still runs.
SECRET_LIBS=(libsecret-1.so.0)

# Element factories that MUST resolve against the bundled, trimmed plugin set — the backstop that fails
# the build if the trim went too far. Mirrors fetch-gstreamer-framework.sh's REQUIRED_ELEMENTS.
REQUIRED_ELEMENTS=(
    appsrc appsink filesrc filesink fakesink capsfilter typefind queue
    playbin decodebin uridecodebin
    audioconvert audioresample volume autoaudiosink
    oggdemux oggmux vorbisdec vorbisenc opusdec flacdec flacenc
    wavparse wavenc wavpackparse wavpackdec aiffparse qtdemux mp4mux qtmux
    aacparse mpegaudioparse id3demux mpg123audiodec lamemp3enc
    equalizer-10bands spectrum souphttpsrc rganalysis
    avdec_aac avenc_aac pulsesink
    # TTA needs no plugin of its own — both come from libav, already kept for APE and Musepack — so
    # these are here to fail the build if a future trim narrows libav and takes TTA with it.
    avdemux_tta avdec_tta
)

# --- 1. Resolve version + host GStreamer layout ---------------------------------------------------
# From Directory.Build.props (see lib/version.sh) — the same value the assemblies are stamped with.
VERSION="$(read_version)"

ARCH_TRIPLET="$(gcc -dumpmachine 2>/dev/null || cc -dumpmachine 2>/dev/null || echo x86_64-linux-gnu)"
GST_PLUGIN_DIR="$(ls -d /usr/lib/$ARCH_TRIPLET/gstreamer-1.0 /usr/lib/gstreamer-1.0 2>/dev/null | head -1 || true)"
[[ -n "$GST_PLUGIN_DIR" && -d "$GST_PLUGIN_DIR" ]] || die "No system GStreamer plugin dir found — install gstreamer1.0-plugins-base & friends."
# The scanner + helper libs live in a sibling 'gstreamer1.0/gstreamer-1.0' on Debian/Ubuntu.
GST_HELPERS_DIR="$(ls -d /usr/lib/$ARCH_TRIPLET/gstreamer1.0/gstreamer-1.0 2>/dev/null | head -1 || echo "$GST_PLUGIN_DIR")"

# Host tools. patchelf/file are used by linuxdeploy + its gstreamer plugin to rewrite rpaths; curl
# fetches the AppImage tooling; gst-inspect-1.0 backs the verify step. The container path apt-installs
# all of these — a native run needs them present (Debian/Ubuntu: patchelf file curl gstreamer1.0-tools).
missing_tools=()
for t in dotnet curl file patchelf gst-inspect-1.0; do
    command -v "$t" >/dev/null || missing_tools+=("$t")
done
[[ ${#missing_tools[@]} -eq 0 ]] || die "missing host tools: ${missing_tools[*]} — install them (e.g. apt install patchelf file curl gstreamer1.0-tools)."

log "Aurena $VERSION ($RID, R2R=$PUBLISH_READY_TO_RUN), GStreamer plugins: $GST_PLUGIN_DIR"

# --- 2. Fetch the build tooling (cached) ----------------------------------------------------------
mkdir -p "$CACHE_DIR"
fetch_tool() {  # fetch_tool <name> <url>
    local name="$1" url="$2" dest="$CACHE_DIR/$1"
    if [[ ! -x "$dest" ]]; then
        log "Downloading $name…"
        curl -fSL --progress-bar -o "$dest.partial" "$url"
        chmod +x "$dest.partial"
        mv "$dest.partial" "$dest"
    fi
    printf '%s' "$dest"
}
LINUXDEPLOY="$(fetch_tool linuxdeploy-x86_64.AppImage \
    https://github.com/linuxdeploy/linuxdeploy/releases/download/continuous/linuxdeploy-x86_64.AppImage)"
GST_PLUGIN="$(fetch_tool linuxdeploy-plugin-gstreamer.sh \
    https://raw.githubusercontent.com/linuxdeploy/linuxdeploy-plugin-gstreamer/master/linuxdeploy-plugin-gstreamer.sh)"

# --- 3. Publish the self-contained payload --------------------------------------------------------
# REUSE_PUBLISH=1 reuses an existing publish (dev iteration on the AppDir/linuxdeploy steps) instead
# of re-crossgen'ing every plugin. Never set it for a release build.
APPHOST="$PUBLISH_DIR/$APP_NAME"
if [[ "${REUSE_PUBLISH:-0}" == "1" && -x "$APPHOST" ]]; then
    log "REUSE_PUBLISH=1 — reusing existing payload at $PUBLISH_DIR"
    rm -rf "$APPDIR"
else
    log "Publishing self-contained $RID…"
    rm -rf "$PUBLISH_DIR" "$APPDIR"
    dotnet publish "$CSPROJ" \
        -c "$CONFIGURATION" -r "$RID" --self-contained true \
        -p:PublishReadyToRun="$PUBLISH_READY_TO_RUN" \
        -p:PublishDir="$PUBLISH_DIR/" \
        --nologo -v m
    [[ -x "$APPHOST" ]] || die "Publish did not produce an executable apphost at $APPHOST."
fi

# --- 4. Lay out the AppDir ------------------------------------------------------------------------
# The whole self-contained payload (apphost + managed dlls + libcoreclr.so + Plugins/ + wwwroot/)
# rides in usr/bin so AppContext.BaseDirectory — and the Plugins folder resolved off it — stay valid.
log "Assembling AppDir…"
mkdir -p "$APPDIR/usr/bin"
cp -a "$PUBLISH_DIR/." "$APPDIR/usr/bin/"

# CoreCLR's LTTng trace-event provider links liblttng-ust.so.0 — a kernel-tracing library absent on
# normal desktops and in the build container. It's optional diagnostics the app never loads, so drop
# it; otherwise linuxdeploy aborts trying (and failing) to bundle liblttng-ust for it.
rm -f "$APPDIR/usr/bin/libcoreclrtraceptprovider.so"

ICON_DIR="$APPDIR/usr/share/icons/hicolor/256x256/apps"
mkdir -p "$ICON_DIR" "$APPDIR/usr/share/applications"
cp "$ICON_SRC" "$ICON_DIR/aurena.png"
cp "$ICON_SRC" "$APPDIR/aurena.png"                         # top-level icon (appimagetool convention)
cp "$DESKTOP_SRC" "$APPDIR/usr/share/applications/aurena.desktop"

# --- 5. Stage the trimmed GStreamer plugin set ----------------------------------------------------
# linuxdeploy-plugin-gstreamer bundles every plugin in GSTREAMER_PLUGINS_DIR (+ their transitive deps).
# To trim, point it at a staging dir holding only the allowlist, rather than the host's full set.
if [[ "${KEEP_ALL_PLUGINS:-0}" == "1" ]]; then
    warn "KEEP_ALL_PLUGINS=1 — bundling the host's full plugin set (no trim)."
    export GSTREAMER_PLUGINS_DIR="$GST_PLUGIN_DIR"
else
    TRIM_DIR="$DIST/gst-plugins-trimmed"
    rm -rf "$TRIM_DIR"; mkdir -p "$TRIM_DIR"
    kept=0; missing=()
    for m in "${KEEP_PLUGINS[@]}"; do
        if [[ -e "$GST_PLUGIN_DIR/libgst${m}.so" ]]; then
            cp "$GST_PLUGIN_DIR/libgst${m}.so" "$TRIM_DIR/"; kept=$((kept+1))
        else
            missing+=("$m")
        fi
    done
    log "Trimmed plugin set: kept $kept of ${#KEEP_PLUGINS[@]}"
    # alsa/cdparanoia are genuinely optional (CD ripping); anything else missing is a packaging gap.
    [[ ${#missing[@]} -gt 0 ]] && warn "plugins absent on this build host: ${missing[*]} (install the matching gstreamer1.0-* package; alsa/cdparanoia only affect CD ripping)"
    export GSTREAMER_PLUGINS_DIR="$TRIM_DIR"
fi
export GSTREAMER_HELPERS_DIR="$GST_HELPERS_DIR"             # where gst-plugin-scanner is copied from
export GSTREAMER_VERSION=1.0

# Resolve the binding's eagerly-loaded core libs (live in the arch lib dir beside the plugin dir, not
# in it) and hand each to linuxdeploy as --library so it bundles them + their transitive deps.
LIB_ARCH_DIR="$(dirname "$GST_PLUGIN_DIR")"
extra_lib_args=(); missing_binding=()
for lib in "${BINDING_LIBS[@]}"; do
    if [[ -e "$LIB_ARCH_DIR/$lib" ]]; then
        extra_lib_args+=(--library "$LIB_ARCH_DIR/$lib")
    else
        missing_binding+=("$lib")
    fi
done
# A missing binding lib is fatal-at-runtime (DllNotFoundException in Application.Init), not a missing
# element, so the §7 element check won't catch it — fail the build here instead.
[[ ${#missing_binding[@]} -eq 0 ]] || die "gstreamer-sharp binding libs absent from $LIB_ARCH_DIR: ${missing_binding[*]} — install the owning package (libgstwebrtc → libgstreamer-plugins-bad1.0-0)."

# Same --library mechanism for libsecret, but a miss only degrades secret storage (see SECRET_LIBS).
for lib in "${SECRET_LIBS[@]}"; do
    if [[ -e "$LIB_ARCH_DIR/$lib" ]]; then
        extra_lib_args+=(--library "$LIB_ARCH_DIR/$lib")
    else
        warn "$lib absent from $LIB_ARCH_DIR — the AppImage will store secrets in plaintext (apt install libsecret-1-0)."
    fi
done

# --- 6. Build the AppImage ------------------------------------------------------------------------
log "Running linuxdeploy + gstreamer plugin (+$((${#extra_lib_args[@]} / 2)) extra libs)…"
mkdir -p "$DIST"
( cd "$DIST" && OUTPUT="$APP_NAME-$VERSION-x86_64.AppImage" \
    "$LINUXDEPLOY" \
        --appdir "$APPDIR" \
        --executable "$APPHOST" \
        --desktop-file "$APPDIR/usr/share/applications/aurena.desktop" \
        --icon-file "$APPDIR/aurena.png" \
        "${extra_lib_args[@]}" \
        --plugin gstreamer \
        --output appimage )
APPIMAGE="$DIST/$APP_NAME-$VERSION-x86_64.AppImage"
[[ -f "$APPIMAGE" ]] || die "linuxdeploy did not produce $APPIMAGE."

# --- 7. Verify the bundle --------------------------------------------------------------------------
# 7a. Every binding P/Invoke lib actually landed in usr/lib (a miss = DllNotFoundException at startup,
# invisible to the element check below).
log "Verifying ${#BINDING_LIBS[@]} binding libs are bundled…"
missing_b=()
for lib in "${BINDING_LIBS[@]}"; do
    [[ -e "$APPDIR/usr/lib/$lib" ]] || missing_b+=("$lib")
done
[[ ${#missing_b[@]} -eq 0 ]] || die "binding libs not bundled into usr/lib: ${missing_b[*]} — linuxdeploy --library did not place them."

# libsecret is a soft dependency (plaintext fallback), so report rather than fail — but do report, or
# the downgrade to unencrypted secret storage ships silently.
for lib in "${SECRET_LIBS[@]}"; do
    [[ -e "$APPDIR/usr/lib/$lib" ]] || warn "$lib not bundled — this AppImage will store secrets in plaintext."
done

# 7b. Every required element resolves against the bundled, trimmed plugin set — the backstop that
# fails the build if the trim went too far.
log "Verifying ${#REQUIRED_ELEMENTS[@]} required elements against the bundled plugins…"
VERIFY_REG="$(mktemp)"
trap 'rm -f "$VERIFY_REG"' EXIT
missing=()
for el in "${REQUIRED_ELEMENTS[@]}"; do
    GST_PLUGIN_SYSTEM_PATH="$APPDIR/usr/lib/gstreamer-1.0" \
    GST_PLUGIN_PATH="" \
    GST_REGISTRY="$VERIFY_REG" \
    LD_LIBRARY_PATH="$APPDIR/usr/lib" \
        gst-inspect-1.0 "$el" >/dev/null 2>&1 || missing+=("$el")
done
if [[ ${#missing[@]} -gt 0 ]]; then
    die "Bundled plugin set is missing elements: ${missing[*]} — add the owning module to KEEP_PLUGINS (or its gstreamer1.0-* package to the build host)."
fi
log "All required elements resolved."

# --- 8. Report ------------------------------------------------------------------------------------
log "Done: $APPIMAGE ($(du -sh "$APPIMAGE" | cut -f1))"
GLIBC_VER="$(ldd --version 2>/dev/null | awk 'NR==1{print $NF}')"
warn "Built against this host's glibc ($GLIBC_VER) — the AppImage needs glibc >= that to run. For a"
warn "portable build, use build-appimage-in-container.sh (Ubuntu 22.04 / glibc 2.35)."
# Collect into dist/builds so every OS's build lands in one folder, then reveal it (skip with
# OPEN_DIR=0 — headless/container, or when build-all.sh drives this and reveals once at the end).
mkdir -p "$BUILDS_DIR"
cp -f "$APPIMAGE" "$BUILDS_DIR/"
log "Collected: $BUILDS_DIR/$(basename "$APPIMAGE")"
reveal_file "$BUILDS_DIR/$(basename "$APPIMAGE")"
