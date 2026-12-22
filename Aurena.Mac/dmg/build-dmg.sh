#!/usr/bin/env bash
#
# Wrap a finished Aurena.app in a drag-to-Applications DMG, then optionally notarise it.
#
# Usage: build-dmg.sh <path/to/Aurena.app> <output.dmg>
#
# The .app is the output of `dotnet publish Aurena.Mac -p:PublishProfile=macOS-Arm64-R2R
# -p:UseBundledGStreamer=true`, which already signs and seals it (macOS/seal-app.sh). This script does
# not touch the bundle; it only packages it.
#
# The DMG window is styled (background, icon layout, volume icon) via create-dmg
# (`brew install create-dmg`), which drives Finder and so needs a GUI session. Set STYLED=0 on a
# headless runner to fall back to a plain hdiutil image. Re-tune the layout with arrange.sh.
#
# Env:
#   CODESIGN_IDENTITY  Developer ID to sign the DMG with. Empty -> unsigned DMG, and the first-launch
#                      Read Me is added, because an ad-hoc app is quarantined when downloaded.
#   NOTARY_PROFILE     notarytool keychain profile; with an identity, submits and staples the DMG.
#   STYLED             1 (default) = create-dmg; 0 = plain hdiutil.
#   BACKGROUND         Path to the @2x background png.

set -euo pipefail

APP="${1:?usage: build-dmg.sh <Aurena.app> <output.dmg>}"
DMG="${2:?usage: build-dmg.sh <Aurena.app> <output.dmg>}"
APP_NAME="$(basename "$APP" .app)"
IDENTITY="${CODESIGN_IDENTITY:-}"
NOTARY_PROFILE="${NOTARY_PROFILE:-}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
VOLICON="$SCRIPT_DIR/../Aurena.icns"
BACKGROUND="${BACKGROUND:-$SCRIPT_DIR/background@2x.png}"
README_SRC="$SCRIPT_DIR/ReadMe.txt"
README_NAME="Read Me - First Launch.txt"

log()  { printf '\033[1;34m[build-dmg]\033[0m %s\n' "$*"; }
warn() { printf '\033[1;33m[build-dmg] WARN:\033[0m %s\n' "$*" >&2; }
die()  { printf '\033[1;31m[build-dmg] ERROR:\033[0m %s\n' "$*" >&2; exit 1; }

[[ "$(uname -s)" == "Darwin" ]] || die "macOS only."
[[ -d "$APP" ]] || die "No app at $APP."
codesign --verify --deep --strict "$APP" || die "$APP is not validly sealed; publish it with Aurena.Mac first."

# Stage what should land in the window: the app + (ad-hoc only) the first-launch note. The styled
# path lets create-dmg add the Applications drop-link; the plain path adds a symlink itself.
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
STAGE="$WORK/stage"
mkdir -p "$STAGE"
ditto "$APP" "$STAGE/$APP_NAME.app"
# Ad-hoc builds need the quarantine workaround, so ship the instructions in the DMG. A notarized
# build opens cleanly, so the Read Me would only confuse; include it only when unsigned.
[[ -z "$IDENTITY" && -f "$README_SRC" ]] && cp "$README_SRC" "$STAGE/$README_NAME"
mkdir -p "$(dirname "$DMG")"
rm -f "$DMG"

if [[ "${STYLED:-1}" != "0" ]]; then
    command -v create-dmg >/dev/null || die "create-dmg not found: brew install create-dmg (or STYLED=0 for a plain image)."
    log "Building styled DMG..."

    # Window/icon layout captured from a hand-arranged window via arrange.sh. Re-capture and update
    # these if the background art changes.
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
    log "Building plain DMG (STYLED=0)..."
    ln -s /Applications "$STAGE/Applications"      # drag-to-install affordance
    hdiutil create -volname "$APP_NAME" -srcfolder "$STAGE" -ov -format UDZO "$DMG" >/dev/null
fi
[[ -n "$IDENTITY" ]] && codesign --force --timestamp --sign "$IDENTITY" "$DMG"

# Notarize + staple, gated on credentials.
if [[ -n "$IDENTITY" && -n "$NOTARY_PROFILE" ]]; then
    log "Submitting to notary service (profile: $NOTARY_PROFILE)..."
    xcrun notarytool submit "$DMG" --keychain-profile "$NOTARY_PROFILE" --wait
    xcrun stapler staple "$DMG" && xcrun stapler validate "$DMG" && log "Notarized + stapled."
elif [[ -n "$IDENTITY" ]]; then
    warn "Signed but NOT notarized (NOTARY_PROFILE unset)."
fi

log "Done: $DMG ($(du -sh "$DMG" | cut -f1))"
if [[ -z "$IDENTITY" ]]; then
    cat >&2 <<'NOTE'

  Ad-hoc signed and sealed (no Apple Developer ID). The signature is valid but untrusted, so a
  downloaded copy is quarantined and opens with right-click the app > Open.

  Verify that on a SECOND Mac, from the downloaded DMG: a copy built here is not quarantined, so it
  cannot show what a user actually sees. Expect "Apple could not verify..."; if it says "damaged",
  the seal has regressed and the build should not ship.
NOTE
fi
