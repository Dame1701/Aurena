#!/usr/bin/env bash
#
# Helper for iterating on the styled-DMG layout (build-dmg.sh).
#
# The distributable DMG is read-only, so you can't drag-arrange it and save. This builds a
# *writable* scratch image with the same contents, mounts it and opens the window. Arrange the
# icons / resize the window in Finder, then run `arrange.sh capture` — it asks Finder for the
# current window bounds + icon positions so you can paste them into build-dmg.sh.
#
# Usage:
#   arrange.sh           # build + mount the scratch image and open it
#   arrange.sh capture   # read back the current window bounds + icon positions
#   arrange.sh clean     # unmount + delete the scratch image
#
# Env: APP (path to a built Aurena.app, default the publish-r2r output)

set -euo pipefail

APP_NAME="Aurena"
VOLNAME="Aurena (arrange)"            # mount point: /Volumes/Aurena (arrange)
MOUNT="/Volumes/$VOLNAME"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
DIST="$REPO_ROOT/dist/macos"
APP="${APP:-$REPO_ROOT/Aurena.Mac/bin/Release/net10.0/osx-arm64/publish-r2r/$APP_NAME.app}"
README="$REPO_ROOT/Aurena.Mac/dmg/ReadMe.txt"
README_NAME="Read Me - First Launch.txt"
SCRATCH="$DIST/_arrange.dmg"

log() { printf '\033[1;34m[arrange]\033[0m %s\n' "$*"; }
die() { printf '\033[1;31m[arrange] ERROR:\033[0m %s\n' "$*" >&2; exit 1; }

[[ "$(uname -s)" == "Darwin" ]] || die "macOS only."

case "${1:-build}" in
  capture)
    [[ -d "$MOUNT" ]] || die "Scratch image not mounted — run arrange.sh first."
    osascript <<APPLESCRIPT
      tell application "Finder"
        tell window "$VOLNAME"
          set b to bounds
          set vo to icon view options of it
        end tell
        set isz to icon size of vo
        set p1 to position of item "$APP_NAME.app" of folder "$VOLNAME"
        set p2 to position of item "Applications" of folder "$VOLNAME"
        try
          set p3 to position of item "$README_NAME" of folder "$VOLNAME"
        on error
          set p3 to {-1, -1}
        end try
      end tell
      set AppleScript's text item delimiters to ", "
      return "window bounds (L T R B): " & (b as text) & linefeed & ¬
             "window size (W H): " & ((item 3 of b) - (item 1 of b)) & " " & ((item 4 of b) - (item 2 of b)) & linefeed & ¬
             "icon size: " & isz & linefeed & ¬
             "Aurena.app: " & (p1 as text) & linefeed & ¬
             "Applications: " & (p2 as text) & linefeed & ¬
             "Read Me: " & (p3 as text)
APPLESCRIPT
    ;;

  clean)
    [[ -d "$MOUNT" ]] && hdiutil detach "$MOUNT" -quiet || true
    rm -f "$SCRATCH"
    log "Cleaned."
    ;;

  build)
    [[ -d "$APP" ]] || die "No app at $APP — publish Aurena.Mac first, or set APP=…"
    [[ -d "$MOUNT" ]] && hdiutil detach "$MOUNT" -quiet || true

    STAGE="$(mktemp -d)"
    trap 'rm -rf "$STAGE"' EXIT
    ditto "$APP" "$STAGE/$APP_NAME.app"
    ln -s /Applications "$STAGE/Applications"
    [[ -f "$README" ]] && cp "$README" "$STAGE/$README_NAME"

    rm -f "$SCRATCH"
    log "Building writable scratch image…"
    hdiutil create -volname "$VOLNAME" -srcfolder "$STAGE" -ov -format UDRW -fs HFS+ "$SCRATCH" >/dev/null
    hdiutil attach "$SCRATCH" -quiet
    open "$MOUNT"
    log "Arrange the icons / resize the window in Finder, then run:"
    log "    build-scripts/macos/arrange.sh capture"
    ;;

  *) die "Unknown command '$1' — use build | capture | clean." ;;
esac
