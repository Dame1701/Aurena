#!/usr/bin/env bash
#
# Fetch + trim the official relocatable GStreamer.framework for macOS bundling (Phase 3).
#
# Produces Aurena.Mac/macOS/GStreamer.framework, which the osx publish stages into
# Aurena.app/Contents/Frameworks when built with -p:UseBundledGStreamer=true (see Aurena.Mac.csproj),
# and which Program.EnsureBundledGStreamer points DYLD + the GST_* vars at on launch.
#
# Steps: download the runtime .pkg (cached) -> extract without sudo -> keep only the plugins in our
# inventory (docs/multi-platform-bundling.md) -> thin fat Mach-O to one arch -> ad-hoc re-sign every
# modified binary (arm64 refuses to load an unsigned/edited dylib) -> verify every required element
# resolves against the trimmed framework. Phase 4 re-signs with a Developer ID and notarizes.
#
# Relocation note: the framework's install names are absolute (/Library/Frameworks/GStreamer.framework
# /...). That path is absent on a target that has no system GStreamer, so dyld falls back to
# DYLD_FALLBACK_LIBRARY_PATH (which the locator sets to the bundled lib dir) and resolves by leaf name.
# So no install_name_tool rewrite is needed — only the env wiring the locator already does.

set -euo pipefail

GST_VERSION="${GST_VERSION:-1.28.4}"
# Thin to a single arch to roughly halve the bundle (the shipped framework is universal). Matches the
# osx-arm64 publish RID. Set ARCH=universal to keep both slices (Intel support).
ARCH="${ARCH:-arm64}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
DEST="${DEST:-$REPO_ROOT/Aurena.Mac/macOS/GStreamer.framework}"
CACHE_DIR="${CACHE_DIR:-$HOME/.cache/aurena/gstreamer}"

PKG_NAME="gstreamer-1.0-${GST_VERSION}-universal.pkg"
PKG_URL="https://gstreamer.freedesktop.org/data/pkg/osx/${GST_VERSION}/${PKG_NAME}"
PKG_PATH="$CACHE_DIR/$PKG_NAME"

# Plugin dylibs to KEEP (leaf module name -> libgst<name>.dylib). Traced from every element this app
# creates (docs/multi-platform-bundling.md section D). Everything else — video, ugly/patent codecs,
# fdkaac, network, etc. — is dropped. The verify step below fails the build if this list is too tight.
KEEP_PLUGINS=(
    coreelements app typefindfunctions playback     # core graph: filesrc/sink, capsfilter, appsrc/sink, playbin/decodebin, typefind
    audioconvert audioresample volume               # raw-audio plumbing (playsink auto-plugs volume)
    autodetect osxaudio                             # autoaudiosink -> osxaudiosink
    ogg vorbis opus flac wavparse wavenc            # container/codec: ogg/vorbis/opus/flac/wav
    wavpack aiff                                    # WavPack decode; AIFF parse (24-bit AIFF, which gst-libav cannot map)
    isomp4 audioparsers id3demux apetag mpg123 lame # mp4/qt mux+demux, aac/mp3 parsers, id3 + APEv2 tag strip, mp3 decode/encode
    equalizer spectrum                              # DSP elements (equalizer-10bands, spectrum)
    replaygain                                      # rganalysis — deep loudness analysis (ReplayGain / EBU R128)
    soup                                            # souphttpsrc — podcast http(s) streaming
    libav                                           # avenc_aac encode + broad avdec_* decode coverage
)

# Shared libs to keep even though no kept *plugin* links them — so the otool-based orphan prune below
# can't reach them from a plugin. Two reasons a lib lands here:
#
#  1. The gstreamer-sharp-netcore managed binding P/Invokes a fixed set of core GStreamer libraries
#     by leaf name (e.g. gstwebrtc-1.0-0.dll -> libgstwebrtc-1.0.0.dylib) and loads them eagerly in
#     the Gst.Application static constructor — BEFORE any plugin/element is touched. None of our kept
#     plugins link gstcontroller/gstnet/gstrtsp/gstsdp/gstwebrtc, so the prune dropped them and
#     Application.Init() died with a DllNotFoundException. This is the binding's full DllImport set
#     (discover it with: strings gstreamer-sharp-netcore.dll | grep -oE '[a-z]+-1\.0-0\.dll').
#  2. The lib is dlopen'd at runtime, invisible to otool -L — e.g. the soup plugin g_module_open()s
#     libsoup, so it never appears in libgstsoup's link deps.
#
# Each entry is matched as a prefix and seeded into the closure, so the kept lib's own transitive
# deps are retained too.
# The gstreamer-sharp-netcore P/Invoke set — its own list so the verify step can assert all of it
# survived the prune (a missing one is a DllNotFoundException at Application.Init, not a missing
# element, so the element check below would not catch it).
BINDING_LIBS=(
    libgstreamer-1.0 libgstbase-1.0 libgstapp-1.0 libgstaudio-1.0 libgstvideo-1.0
    libgstpbutils-1.0 libgsttag-1.0 libgstfft-1.0 libgstrtp-1.0
    libgstcontroller-1.0 libgstnet-1.0 libgstrtsp-1.0 libgstsdp-1.0 libgstwebrtc-1.0
)

KEEP_LIBS=(
    "${BINDING_LIBS[@]}"
    # dlopen'd at runtime (not in any plugin's link deps)
    libsoup     # dlopen'd by the soup plugin (souphttpsrc)
)

# Element factories that MUST resolve against the trimmed framework, or the trim went too far.
REQUIRED_ELEMENTS=(
    appsrc appsink filesrc filesink fakesink capsfilter typefind queue
    playbin decodebin uridecodebin
    audioconvert audioresample volume
    autoaudiosink osxaudiosink
    oggdemux oggmux vorbisdec vorbisenc opusdec flacdec flacenc
    wavparse wavenc
    wavpackparse wavpackdec aiffparse
    qtdemux mp4mux qtmux
    aacparse mpegaudioparse id3demux mpg123audiodec lamemp3enc
    equalizer-10bands spectrum souphttpsrc rganalysis
    avdec_aac avenc_aac
    # TTA needs no plugin of its own — both come from libav, already kept for APE and Musepack — so
    # these are here to fail the build if a future trim narrows libav and takes TTA with it.
    avdemux_tta avdec_tta
)

log() { printf '\033[1;34m[fetch-gst]\033[0m %s\n' "$*"; }
die() { printf '\033[1;31m[fetch-gst] ERROR:\033[0m %s\n' "$*" >&2; exit 1; }

[[ "$(uname -s)" == "Darwin" ]] || die "macOS only (uses pkgutil/lipo/codesign)."

# --- 1. Download (cached) -------------------------------------------------------------------------
mkdir -p "$CACHE_DIR"
if [[ -f "$PKG_PATH" ]]; then
    log "Using cached $PKG_NAME"
else
    log "Downloading $PKG_URL"
    curl -fSL --progress-bar -o "$PKG_PATH.partial" "$PKG_URL"
    mv "$PKG_PATH.partial" "$PKG_PATH"
fi

# --- 2. Extract + assemble the framework from component payloads (no sudo) ------------------------
# The .pkg is a distribution of ~25 component packages. osx-framework's Payload IS the .framework
# skeleton; every other component's Payload overlays into Versions/1.0 (bin/lib/libexec/share). We
# skip whole components that are GPL/patent-restricted (their unique shared libs, e.g. x264, never
# ship) or that this audio app never uses — then the plugin allowlist below trims what remains.
SKIP_COMPONENTS=(
    gstreamer-1.0-codecs-gpl gstreamer-1.0-codecs-gpl-restricted
    gstreamer-1.0-codecs-restricted gstreamer-1.0-dvd-gpl gstreamer-1.0-net-restricted
    gstreamer-1.0-python gstreamer-1.0-devtools gstreamer-1.0-editing
    gstreamer-1.0-gtk gstreamer-1.0-visualizers gstreamer-1.0-capture
    gstreamer-1.0-analytics gstreamer-1.0-encoding
)

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
log "Expanding package (no install)…"
pkgutil --expand-full "$PKG_PATH" "$WORK/expanded"

STAGE="$WORK/GStreamer.framework"
VER="$STAGE/Versions/1.0"
suffix="-${GST_VERSION}-universal.pkg"

# osx-framework lays down the .framework root (Versions/, the Current symlink, top-level aliases).
FW_COMP="$WORK/expanded/osx-framework$suffix"
[[ -d "$FW_COMP/Payload" ]] || die "osx-framework component missing from package."
ditto "$FW_COMP/Payload" "$STAGE"

# Overlay the remaining (non-skipped) components into Versions/1.0.
for comp in "$WORK/expanded"/*"$suffix"; do
    name="$(basename "$comp")"; name="${name%$suffix}"
    [[ "$name" == "osx-framework" ]] && continue
    [[ -d "$comp/Payload" ]] || continue
    if printf '%s\n' "${SKIP_COMPONENTS[@]}" | grep -qxF "$name"; then
        continue
    fi
    ditto "$comp/Payload" "$VER"
done
[[ -d "$VER/lib" ]] || die "Assembly failed: $VER/lib missing."

# --- 3. Trim plugins to the allowlist -------------------------------------------------------------
PLUGIN_DIR="$VER/lib/gstreamer-1.0"
[[ -d "$PLUGIN_DIR" ]] || die "Plugin dir missing: $PLUGIN_DIR"

keep_re="$(printf 'libgst%s.dylib\n' "${KEEP_PLUGINS[@]}")"
removed=0; kept=0
for p in "$PLUGIN_DIR"/libgst*.dylib; do
    [[ -e "$p" ]] || continue
    if grep -qxF "$(basename "$p")" <<<"$keep_re"; then
        kept=$((kept+1))
    else
        rm -f "$p"; removed=$((removed+1))
    fi
done
log "Plugins: kept $kept, removed $removed"
# Surface any allowlisted plugin that wasn't actually present in this framework build.
for name in "${KEEP_PLUGINS[@]}"; do
    [[ -e "$PLUGIN_DIR/libgst${name}.dylib" ]] || log "WARNING: requested plugin '$name' not present in framework build"
done

# Drop dev-only cruft the runtime never loads (headers, static libs, pkgconfig, gtk-doc, share data).
rm -rf "$VER/include" "$VER/share/gtk-doc" "$VER/share/gst-validate-launcher" 2>/dev/null || true
find "$VER/lib" -maxdepth 1 -name '*.a' -delete 2>/dev/null || true
rm -rf "$VER/lib/pkgconfig" 2>/dev/null || true

# --- 3.5 Prune orphan top-level shared libs -------------------------------------------------------
# After dropping the video/graphics/extra-codec plugins, their shared libs (librsvg, libMoltenVK,
# libSvtAv1Enc, libvpx, …) are dead weight no kept plugin loads. Walk otool -L from the kept plugins,
# CLI tools, scanner and gio modules (dlopen roots) and remove any lib/*.dylib not in that closure.
# Anything libav actually links (libavcodec's own deps) stays reachable, so decode coverage is intact;
# the element verification below is the backstop if this prunes too far.
log "Pruning orphan shared libs…"
# macOS ships bash 3.2 (no associative arrays) — track the needed-leaf set in a file.
NEEDED_FILE="$WORK/needed.txt"; : > "$NEEDED_FILE"
QUEUE=()
enqueue() {
    local f="$1" b
    [[ -f "$f" ]] || return 0
    b="$(basename "$f")"
    grep -qxF "$b" "$NEEDED_FILE" && return 0
    echo "$b" >> "$NEEDED_FILE"
    QUEUE+=("$f")
}
for f in "$PLUGIN_DIR"/*.dylib "$VER"/bin/* "$VER"/libexec/gstreamer-1.0/* "$VER"/lib/gio/modules/*; do
    enqueue "$f"
done
for pat in "${KEEP_LIBS[@]}"; do
    for f in "$VER"/lib/${pat}*.dylib; do enqueue "$f"; done
done
while [[ ${#QUEUE[@]} -gt 0 ]]; do
    cur="${QUEUE[0]}"; QUEUE=("${QUEUE[@]:1}")
    while IFS= read -r dep; do
        enqueue "$VER/lib/$(basename "$dep")"
    done < <(otool -L "$cur" 2>/dev/null | awk 'NR>1{print $1}')
done
pruned=0
for lib in "$VER"/lib/*.dylib; do
    [[ -f "$lib" && ! -L "$lib" ]] || continue
    if ! grep -qxF "$(basename "$lib")" "$NEEDED_FILE"; then rm -f "$lib"; pruned=$((pruned+1)); fi
done
# Drop symlinks left dangling by the prune (e.g. libfoo.dylib -> removed libfoo.N.dylib).
find "$VER/lib" -maxdepth 1 -type l | while read -r l; do [[ -e "$l" ]] || rm -f "$l"; done
log "Pruned $pruned orphan shared libs"

# --- 4. Thin fat Mach-O to one arch ---------------------------------------------------------------
if [[ "$ARCH" != "universal" ]]; then
    log "Thinning Mach-O to ${ARCH}…"
    thinned=0
    while IFS= read -r -d '' f; do
        # Only touch true fat binaries that contain the target slice.
        if lipo -archs "$f" 2>/dev/null | tr ' ' '\n' | grep -qx "$ARCH" \
           && [[ "$(lipo -archs "$f" 2>/dev/null | wc -w)" -gt 1 ]]; then
            lipo "$f" -thin "$ARCH" -output "$f.thin" && mv "$f.thin" "$f"
            thinned=$((thinned+1))
        fi
    done < <(find "$VER" -type f \( -name '*.dylib' -o -name '*.so' -o -perm -u+x \) -print0)
    log "Thinned $thinned binaries"
fi

# --- 5. Ad-hoc re-sign every binary (arm64 won't load an edited/unsigned Mach-O) ------------------
# Phase 4 replaces these with a Developer ID signature + notarization.
log "Ad-hoc re-signing…"
while IFS= read -r -d '' f; do
    if file "$f" | grep -q 'Mach-O'; then
        codesign --remove-signature "$f" 2>/dev/null || true
        codesign --force --sign - "$f" 2>/dev/null || true
    fi
done < <(find "$VER" -type f \( -name '*.dylib' -o -name '*.so' -o -perm -u+x \) -print0)

# --- 6. Verify the binding's P/Invoke libs survived, then that required elements resolve -----------
# The binding libs are loaded by Gst.Application's static ctor before any element exists, so a
# missing one is a DllNotFoundException at startup — invisible to the element check below.
log "Verifying ${#BINDING_LIBS[@]} gstreamer-sharp P/Invoke libs…"
missing_libs=()
for lib in "${BINDING_LIBS[@]}"; do
    ls "$VER/lib/${lib}"*.dylib >/dev/null 2>&1 || missing_libs+=("$lib")
done
if [[ ${#missing_libs[@]} -gt 0 ]]; then
    die "Prune removed binding libs: ${missing_libs[*]} — these are P/Invoked by gstreamer-sharp at init."
fi

SCANNER="$VER/libexec/gstreamer-1.0/gst-plugin-scanner"
INSPECT="$VER/bin/gst-inspect-1.0"
[[ -x "$INSPECT" ]] || die "gst-inspect-1.0 missing from framework — cannot verify."
log "Verifying ${#REQUIRED_ELEMENTS[@]} required elements…"
export DYLD_FALLBACK_LIBRARY_PATH="$VER/lib"
export GST_PLUGIN_SYSTEM_PATH="$PLUGIN_DIR"
export GST_PLUGIN_SCANNER="$SCANNER"
export GST_REGISTRY="$WORK/registry.bin"
export GST_PLUGIN_PATH=""   # don't let a host install leak in
missing=()
for el in "${REQUIRED_ELEMENTS[@]}"; do
    "$INSPECT" "$el" >/dev/null 2>&1 || missing+=("$el")
done
if [[ ${#missing[@]} -gt 0 ]]; then
    die "Trim removed plugins still needed by: ${missing[*]} — add the owning module to KEEP_PLUGINS."
fi
log "All required elements resolved."

# --- 7. Install to DEST ---------------------------------------------------------------------------
rm -rf "$DEST"
mkdir -p "$(dirname "$DEST")"
ditto "$STAGE" "$DEST"
SIZE="$(du -sh "$DEST" | cut -f1)"
log "Done: $DEST ($SIZE, GStreamer $GST_VERSION, $ARCH)"
log "Build the bundle with:  dotnet publish Aurena.Mac/Aurena.Mac.csproj -c Release -r osx-arm64 --self-contained -p:UseBundledGStreamer=true"
