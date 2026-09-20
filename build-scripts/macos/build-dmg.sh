#!/usr/bin/env bash
#
# Build a distributable macOS .app + .dmg for Aurena (Phase 4).
#
# Publishes a self-contained osx-arm64 bundle with the trimmed GStreamer.framework staged inside
# (Phase 2/3), code-signs the native code, and wraps it in a drag-to-Applications DMG.
#
# Signing is gated on a Developer ID:
#   * CODESIGN_IDENTITY empty (default) -> ad-hoc signature. The app runs locally; a *downloaded*
#     copy is quarantined by Gatekeeper until the user clears it (see the printed note). No
#     hardened runtime, so the DYLD re-exec that loads the bundled framework still works.
#   * CODESIGN_IDENTITY set (e.g. "Developer ID Application: Name (TEAMID)") -> hardened-runtime
#     Developer ID signature on all Mach-O + the framework, with macOS/Aurena.entitlements, then
#     (if NOTARY_PROFILE is set) submit to the notary service + staple.
#
#     Both paths now produce a *sealed* bundle. That seal is what makes the signature valid rather
#     than merely untrusted, and it is what the earlier "Contents/MacOS layout" caveat blocked: a
#     self-contained .NET publish drops the managed assemblies, the apphost's json files and the
#     Plugins/Skins trees into Contents/MacOS, where codesign counts every one of them as nested
#     code. The unsealed result was reported by Gatekeeper as "Aurena is damaged" — worse than
#     unsigned, because right-click → Open cannot clear it. Step 3b moves the two directories to
#     Contents/Resources (the app finds them via AurenaPaths.BundledPayloadDirectory) and step 4
#     signs every remaining file in Contents/MacOS, after which the seal passes. Notarization is
#     still unexercised — it needs a real Developer ID — but the layout no longer stands in its way.
#     See docs/multi-platform-bundling.md "macOS signing".
#
# The DMG window is styled (background, icon layout, volume icon) via create-dmg
# (`brew install create-dmg`), which drives Finder and so needs a GUI session — set STYLED=0 on a
# headless runner to fall back to a plain hdiutil image. Re-tune the layout with dmg-arrange.sh.
#
# Env: CODESIGN_IDENTITY, NOTARY_PROFILE, CONFIGURATION (Release), PUBLISH_READY_TO_RUN (true),
#      GST_FRAMEWORK (path; auto-fetched if absent), STYLED (1), BACKGROUND (path to @2x png),
#      OPEN_DIR (1; 0 skips revealing dist/builds — headless CI, or when build-all.sh drives this).
# Output: the .dmg is copied to dist/builds/ (the shared collection folder for every OS's build).

set -euo pipefail

RID="osx-arm64"
APP_NAME="Aurena"
CONFIGURATION="${CONFIGURATION:-Release}"
PUBLISH_READY_TO_RUN="${PUBLISH_READY_TO_RUN:-true}"
IDENTITY="${CODESIGN_IDENTITY:-}"
NOTARY_PROFILE="${NOTARY_PROFILE:-}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
CSPROJ="$REPO_ROOT/Aurena/Aurena.csproj"
ENTITLEMENTS="$REPO_ROOT/Aurena/macOS/Aurena.entitlements"
GST_FRAMEWORK="${GST_FRAMEWORK:-$REPO_ROOT/Aurena/macOS/GStreamer.framework}"
DIST="$REPO_ROOT/dist/macos"
PUBLISH_DIR="$DIST/publish"
BUILDS_DIR="$REPO_ROOT/dist/builds"     # every OS's final distributable is collected here
source "$REPO_ROOT/build-scripts/lib/reveal.sh"
source "$REPO_ROOT/build-scripts/lib/version.sh"

log()  { printf '\033[1;34m[build-dmg]\033[0m %s\n' "$*"; }
warn() { printf '\033[1;33m[build-dmg] WARN:\033[0m %s\n' "$*" >&2; }
die()  { printf '\033[1;31m[build-dmg] ERROR:\033[0m %s\n' "$*" >&2; exit 1; }

[[ "$(uname -s)" == "Darwin" ]] || die "macOS only."

# --- 1. Ensure the bundled framework exists -------------------------------------------------------
if [[ ! -d "$GST_FRAMEWORK" ]]; then
    log "GStreamer.framework not found — running fetch-gstreamer-framework.sh…"
    "$SCRIPT_DIR/fetch-gstreamer-framework.sh"
fi

# --- 2. Publish the self-contained, bundled .app --------------------------------------------------
log "Publishing $APP_NAME ($CONFIGURATION, $RID, R2R=$PUBLISH_READY_TO_RUN)…"
rm -rf "$PUBLISH_DIR"
dotnet publish "$CSPROJ" \
    -c "$CONFIGURATION" -r "$RID" --self-contained true \
    -p:PublishReadyToRun="$PUBLISH_READY_TO_RUN" \
    -p:UseBundledGStreamer=true \
    -p:GStreamerFrameworkPath="$GST_FRAMEWORK" \
    -p:PublishDir="$PUBLISH_DIR/" \
    --nologo -v m

APP="$PUBLISH_DIR/$APP_NAME.app"
[[ -d "$APP" ]] || die "Publish did not produce $APP."
# From Directory.Build.props (see lib/version.sh) — the same value the assemblies are stamped with,
# and the one the csproj substituted into the bundle's Info.plist a moment ago.
VERSION="$(read_version)"
FW="$APP/Contents/Frameworks/GStreamer.framework"

# --- 3. Bundle hygiene ----------------------------------------------------------------------------
# Debug symbols never belong in a release bundle (and they confuse codesign's nested-code scan).
find "$APP" -name '*.pdb' -delete
# The framework ships a stray .gitignore in its root that breaks "embedded framework" signing.
rm -f "$FW/.gitignore"

# --- 3b. Stage the read-only payload into Contents/Resources --------------------------------------
# codesign treats EVERY file under Contents/MacOS as nested code, so anything there that is not a
# signable code object fails the whole-bundle seal — and a bundle shipped with a failed seal is
# reported by Gatekeeper as "Aurena is damaged" rather than the ordinary unsigned-app prompt, which
# costs the user a terminal command instead of a right-click → Open.
#
# Plugins/ is the case that cannot be signed in place at all: its subdirectories are named
# "<Name>.Plugin", which codesign reads as a plugin *bundle* and then rejects for having no
# Info.plist ("bundle format unrecognized"). Skins/ is ordinary data. Both are read-only payload, so
# Contents/Resources is where they belong; the app finds them there via
# AurenaPaths.BundledPayloadDirectory, which falls back to the executable directory everywhere else.
#
# What deliberately stays in Contents/MacOS: the apphost, the managed assemblies, the native
# dylibs, fpcalc/createdump, and the two .NET json files the apphost must find beside itself. All of
# those are flat files codesign can sign individually (step 4), which a directory is not.
log "Staging read-only payload into Contents/Resources…"
mkdir -p "$APP/Contents/Resources"
for payload in Plugins Skins; do
    if [[ -d "$APP/Contents/MacOS/$payload" ]]; then
        rm -rf "${APP:?}/Contents/Resources/${payload:?}"
        mv "$APP/Contents/MacOS/$payload" "$APP/Contents/Resources/$payload"
    fi
done

# --- 4. Code-sign ---------------------------------------------------------------------------------
sign() {  # sign <path> [extra codesign args…]
    local f="$1"; shift
    if [[ -n "$IDENTITY" ]]; then
        codesign --force --timestamp --options runtime "$@" --sign "$IDENTITY" "$f"
    else
        codesign --force "$@" --sign - "$f"   # ad-hoc: no hardened runtime, no timestamp
    fi
}

if [[ -n "$IDENTITY" ]]; then
    log "Signing with Developer ID: $IDENTITY"
else
    log "No CODESIGN_IDENTITY — ad-hoc signing (runs locally; not notarizable)."
fi

# Every Mach-O outside Contents/MacOS — the bundled GStreamer dylibs and plugins under Frameworks.
log "Signing Mach-O…"
while IFS= read -r -d '' f; do
    sign "$f"
done < <(find "$APP/Contents/Frameworks" \( -name '*.dylib' -o -name '*.so' \) -type f -print0)
# The plugin scanner is re-exec'd as its own (hardened) process and needs the entitlements.
[[ -f "$FW/Versions/1.0/libexec/gstreamer-1.0/gst-plugin-scanner" ]] \
    && sign "$FW/Versions/1.0/libexec/gstreamer-1.0/gst-plugin-scanner" --entitlements "$ENTITLEMENTS"
sign "$FW"                                              # re-seal the framework bundle

# Any native library that travelled into Resources with a plugin folder. Sealing would hash these
# either way, but a dylib loaded under the hardened runtime must carry a signature from the same
# team — so on the Developer ID path an unsigned one here would fail at load, not at build.
# Usually matches nothing: the publish de-duplicates plugin natives against the app's own copies.
while IFS= read -r -d '' f; do
    sign "$f"
done < <(find "$APP/Contents/Resources" \( -name '*.dylib' -o -name '*.so' \) -type f -print0)

# Everything in Contents/MacOS, whatever its type. codesign counts every file there as nested code
# and refuses to seal the bundle while any one of them is unsigned — including the two .NET json
# files and fpcalc's licence text, which are only "code" by virtue of sitting in that directory.
# Signing them is harmless: for a non-Mach-O file codesign stores the signature beside the file
# rather than rewriting it, so the managed assemblies the runtime loads are untouched.
#
# The main executable is signed last: it is signed again by the bundle seal below, and signing it
# before its siblings makes codesign evaluate a bundle that is not yet ready.
log "Signing Contents/MacOS ($(find "$APP/Contents/MacOS" -type f ! -name "$APP_NAME" | wc -l | tr -d ' ') files)…"
while IFS= read -r -d '' f; do
    sign "$f"
done < <(find "$APP/Contents/MacOS" -type f ! -name "$APP_NAME" -print0)

# Seal the bundle — for ad-hoc as well as Developer ID. This is what makes the signature *valid*
# rather than merely untrusted, and it is the difference between Gatekeeper reporting the download
# as damaged (terminal command required) and offering the normal right-click → Open. It is also the
# prerequisite for notarization if a Developer ID is ever added.
log "Sealing app bundle…"
if [[ -n "$IDENTITY" ]]; then
    sign "$APP" --entitlements "$ENTITLEMENTS"
else
    sign "$APP"
fi

# The seal is the whole point of the two steps above, so a failure here is worth stopping for: it
# means something new has landed in Contents/MacOS that codesign will not accept, and shipping the
# DMG anyway would quietly reintroduce the "damaged" dialogue.
log "Verifying signature…"
codesign --verify --deep --strict "$APP" || die "Bundle seal is invalid — see the codesign output above."

# --- 5. Build the DMG -----------------------------------------------------------------------------
DMG="$DIST/${APP_NAME}-${VERSION}-arm64.dmg"
VOLICON="$REPO_ROOT/Aurena/Assets/Aurena.icns"
BACKGROUND="${BACKGROUND:-$REPO_ROOT/Aurena/macOS/aurena-dmg-background@2x.png}"
README_SRC="$REPO_ROOT/Aurena/macOS/DMG-ReadMe.txt"
README_NAME="Read Me - First Launch.txt"

# Stage what should land in the window: the app + (ad-hoc only) the first-launch note. The styled
# path lets create-dmg add the Applications drop-link; the plain path adds a symlink itself.
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
STAGE="$WORK/stage"
mkdir -p "$STAGE"
ditto "$APP" "$STAGE/$APP_NAME.app"
# Ad-hoc builds need the quarantine workaround — ship the instructions in the DMG. A notarized
# build opens cleanly, so the Read Me would only confuse; include it only when unsigned.
[[ -z "$IDENTITY" && -f "$README_SRC" ]] && cp "$README_SRC" "$STAGE/$README_NAME"
rm -f "$DMG"

if [[ "${STYLED:-1}" != "0" ]]; then
    command -v create-dmg >/dev/null || die "create-dmg not found — brew install create-dmg (or STYLED=0 for a plain image)."
    log "Building styled DMG…"

    # Window/icon layout captured from a hand-arranged window via dmg-arrange.sh — re-capture and
    # update these if the background art changes.
    WIN_W=987; WIN_H=458; ICON=128
    APP_X=92;     APP_Y=269
    APPS_X=508;   APPS_Y=268
    README_X=848; README_Y=268

    # Tag the @2x background 144 dpi so Finder draws it at point (window) size, retina-crisp,
    # instead of full 1974x916. Work on a copy so the committed asset is left untouched.
    BG_TAGGED=""
    if [[ -f "$BACKGROUND" ]]; then
        BG_TAGGED="$WORK/background.png"
        cp "$BACKGROUND" "$BG_TAGGED"
        sips -s dpiHeight 144 -s dpiWidth 144 "$BG_TAGGED" >/dev/null
    fi

    args=(
        --volname "$APP_NAME"
        --window-pos 200 120
        --window-size "$WIN_W" "$WIN_H"
        --icon-size "$ICON"
        --icon "$APP_NAME.app" "$APP_X" "$APP_Y"
        --app-drop-link "$APPS_X" "$APPS_Y"
        --hide-extension "$APP_NAME.app"
    )
    [[ -f "$VOLICON" ]]            && args+=(--volicon "$VOLICON")
    [[ -n "$BG_TAGGED" ]]         && args+=(--background "$BG_TAGGED")
    [[ -f "$STAGE/$README_NAME" ]] && args+=(--icon "$README_NAME" "$README_X" "$README_Y")

    create-dmg "${args[@]}" "$DMG" "$STAGE"
else
    log "Building plain DMG (STYLED=0)…"
    ln -s /Applications "$STAGE/Applications"      # drag-to-install affordance
    hdiutil create -volname "$APP_NAME" -srcfolder "$STAGE" -ov -format UDZO "$DMG" >/dev/null
fi
[[ -n "$IDENTITY" ]] && sign "$DMG"

# --- 6. Notarize + staple (gated on credentials) --------------------------------------------------
if [[ -n "$IDENTITY" && -n "$NOTARY_PROFILE" ]]; then
    log "Submitting to notary service (profile: $NOTARY_PROFILE)…"
    xcrun notarytool submit "$DMG" --keychain-profile "$NOTARY_PROFILE" --wait
    xcrun stapler staple "$DMG" && xcrun stapler validate "$DMG" && log "Notarized + stapled."
elif [[ -n "$IDENTITY" ]]; then
    warn "Signed but NOT notarized (NOTARY_PROFILE unset)."
fi

# --- 7. Report ------------------------------------------------------------------------------------
log "Done: $DMG ($(du -sh "$DMG" | cut -f1))"
if [[ -z "$IDENTITY" ]]; then
    cat >&2 <<'NOTE'

  Ad-hoc signed and sealed (no Apple Developer ID on this machine). The signature is valid but
  untrusted, so a downloaded copy is quarantined and opens with right-click the app > Open.

  Verify that on a SECOND Mac, from the downloaded DMG — a copy built here is not quarantined, so
  it cannot show what a user actually sees. Expect "Apple could not verify..."; if it still says
  "damaged", the seal has regressed and the build should not ship.

  For a Gatekeeper-clean build, set CODESIGN_IDENTITY (+ NOTARY_PROFILE).
NOTE
fi

# --- 8. Collect into dist/builds + reveal ---------------------------------------------------------
# Every OS's build script drops its final artifact in dist/builds so a release is one folder. Reveal
# it in Finder with the DMG selected. Skip with OPEN_DIR=0 — a headless runner, or when build-all.sh
# drives this and reveals the folder once at the end.
mkdir -p "$BUILDS_DIR"
cp -f "$DMG" "$BUILDS_DIR/"
log "Collected: $BUILDS_DIR/$(basename "$DMG")"
reveal_file "$BUILDS_DIR/$(basename "$DMG")"
