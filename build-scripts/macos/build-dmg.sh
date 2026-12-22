#!/usr/bin/env bash
#
# Local macOS build: fetch GStreamer if missing, publish the signed .app, wrap it in a DMG, and collect
# the DMG in dist/builds. The real work lives in two places:
#   * `dotnet publish Aurena.Mac` (profile macOS-Arm64-R2R) builds, signs and seals Aurena.app.
#   * Aurena.Mac/dmg/build-dmg.sh makes the DMG (and notarises it).
# CI calls those two directly; this wrapper exists so build-all.sh and a developer can do it in one step.
#
# Env: CODESIGN_IDENTITY, NOTARY_PROFILE (see Aurena.Mac/dmg/build-dmg.sh), STYLED (1),
#      OPEN_DIR (1; 0 skips revealing dist/builds, e.g. headless CI or when build-all.sh drives this).

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
CSPROJ="$REPO_ROOT/Aurena.Mac/Aurena.Mac.csproj"
GST_FRAMEWORK="$REPO_ROOT/Aurena.Mac/macOS/GStreamer.framework"
APP="$REPO_ROOT/Aurena.Mac/bin/Release/net10.0/osx-arm64/publish-r2r/Aurena.app"
BUILDS_DIR="$REPO_ROOT/dist/builds"     # every OS's final distributable is collected here
source "$REPO_ROOT/build-scripts/lib/reveal.sh"
source "$REPO_ROOT/build-scripts/lib/version.sh"

[[ "$(uname -s)" == "Darwin" ]] || { echo "macOS only." >&2; exit 1; }

[[ -d "$GST_FRAMEWORK" ]] || "$SCRIPT_DIR/fetch-gstreamer-framework.sh"

dotnet publish "$CSPROJ" -p:PublishProfile=macOS-Arm64-R2R -p:UseBundledGStreamer=true \
    -p:CodesignIdentity="${CODESIGN_IDENTITY:-}" --nologo -v m

mkdir -p "$BUILDS_DIR"
DMG="$BUILDS_DIR/Aurena-$(read_version)-arm64.dmg"
"$REPO_ROOT/Aurena.Mac/dmg/build-dmg.sh" "$APP" "$DMG"
reveal_file "$DMG"
