#!/usr/bin/env bash
#
# Build every distributable Aurena artifact this host can produce and collect them in dist/builds/.
#
# One machine cannot build all three targets: the macOS .dmg needs macOS (codesign + create-dmg) and
# the Linux .AppImage needs Linux (linuxdeploy + a system GStreamer), while the Windows win-x64 .zip
# cross-builds from any host. So this runs the targets the current host supports and skips the rest
# with a warning — run it on both a Mac and a Linux box (or a CI matrix) to fill dist/builds with all
# three. Each sub-script already copies its own artifact into dist/builds; this just drives them (with
# their individual reveals suppressed via OPEN_DIR=0) and reveals the folder once at the end.
#
# dist/builds is NOT wiped between runs, so a .dmg built on a Mac and an .AppImage built on Linux
# accumulate side by side. (A version bump leaves the previous version's files behind — clear them by
# hand if you want a clean folder.)
#
# Env: OPEN_DIR (1; 0 skips the final reveal — headless CI).

set -uo pipefail   # deliberately not -e: attempt every target and summarise, don't abort on the first

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
BUILDS_DIR="$REPO_ROOT/dist/builds"
source "$SCRIPT_DIR/lib/reveal.sh"

log()  { printf '\033[1;34m[build-all]\033[0m %s\n' "$*" >&2; }
warn() { printf '\033[1;33m[build-all] WARN:\033[0m %s\n' "$*" >&2; }

# run <label> <script…>: run a sub-build with its own reveal suppressed; record the outcome.
results=()
run() {
    local label="$1"; shift
    log "── building: $label ──────────────────────────────"
    if OPEN_DIR=0 "$@"; then
        results+=("ok    $label")
    else
        results+=("FAIL  $label")
        warn "$label failed (continuing with the other targets)."
    fi
}

mkdir -p "$BUILDS_DIR"

case "$(uname -s)" in
    Darwin)
        run "macOS .dmg"      "$SCRIPT_DIR/macos/build-dmg.sh"
        run "Windows .zip"    "$SCRIPT_DIR/windows/build-zip.sh"
        warn "Linux .AppImage skipped — needs a Linux host (run build-all.sh there to add it)."
        ;;
    Linux)
        run "Linux .AppImage" "$SCRIPT_DIR/linux/build-appimage.sh"
        run "Linux .flatpak"  "$SCRIPT_DIR/linux/build-flatpak.sh"
        run "Windows .zip"    "$SCRIPT_DIR/windows/build-zip.sh"
        warn "macOS .dmg skipped — needs a macOS host (run build-all.sh there to add it)."
        ;;
    MINGW* | MSYS* | CYGWIN*)
        run "Windows .zip"    "$SCRIPT_DIR/windows/build-zip.sh"
        warn "macOS .dmg and Linux .AppImage skipped — each needs its own host."
        ;;
    *)
        warn "Unrecognised host '$(uname -s)' — attempting only the Windows .zip (cross-builds anywhere)."
        run "Windows .zip"    "$SCRIPT_DIR/windows/build-zip.sh"
        ;;
esac

# --- Summary --------------------------------------------------------------------------------------
log "────────── build-all summary ──────────"
[[ ${#results[@]} -gt 0 ]] && for r in "${results[@]}"; do log "  $r"; done
if compgen -G "$BUILDS_DIR/*" >/dev/null; then
    log "dist/builds now contains:"
    while IFS= read -r f; do log "  $(basename "$f")  ($(du -sh "$f" | cut -f1))"; done \
        < <(find "$BUILDS_DIR" -maxdepth 1 -type f | sort)
else
    warn "dist/builds is empty — every target failed or was skipped."
fi

reveal_dir "$BUILDS_DIR"

# Non-zero exit if any attempted target failed, so CI notices.
[[ ${#results[@]} -gt 0 ]] && for r in "${results[@]}"; do [[ "$r" == FAIL* ]] && exit 1; done
exit 0
