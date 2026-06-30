#!/usr/bin/env bash
#
# Build the distributable Windows zip for Aurena — the Windows analogue of build-scripts/macos/build-dmg.sh
# and build-scripts/linux/build-appimage.sh.
#
# Unlike those two, most of the work lives in the build, not here: publishing with the Windows-R2R
# profile (self-contained win-x64, ReadyToRun) triggers the csproj's ZipWindowsPublish target, which
# crossgen's the plugins and zips the publish folder to Aurena-win-x64.zip beside publish-r2r/ (with
# an AV-retry loop in zip-publish.ps1). This script preflights the tooling, runs that publish, then
# collects the zip into dist/builds/ and reveals it — the same shape as the macOS/Linux scripts.
#
# win-x64 cross-compiles fine from macOS/Linux (crossgen2 is a cross-compiler), which is the common
# case here — so the zip step shells out to PowerShell Core (pwsh), checked for below. On a Windows
# host the target uses the built-in powershell.exe instead and no pwsh is needed.
#
# Env: OPEN_DIR (1; set 0 on headless CI, or when build-all.sh drives this, to skip the reveal).
# Output: the .zip is copied to dist/builds/ (the shared collection folder for every OS's build).

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
CSPROJ="$REPO_ROOT/Aurena/Aurena.csproj"
PLIST="$REPO_ROOT/Aurena/macOS/Info.plist"   # single source of truth for the version (as macos/linux)
BUILDS_DIR="$REPO_ROOT/dist/builds"          # every OS's final distributable is collected here
source "$REPO_ROOT/build-scripts/lib/reveal.sh"

# Match the csproj's zip name, Aurena-<version>-win-x64.zip — both read the same Info.plist, so they
# agree without one telling the other.
VERSION="$(awk '/CFBundleShortVersionString/{getline; gsub(/.*<string>|<\/string>.*/,""); print; exit}' "$PLIST" 2>/dev/null || true)"
VERSION="${VERSION:-0.0.0}"
ZIP_SRC="$REPO_ROOT/Aurena/bin/Release/net10.0/win-x64/Aurena-${VERSION}-win-x64.zip"

log() { printf '\033[1;34m[build-zip]\033[0m %s\n' "$*" >&2; }
die() { printf '\033[1;31m[build-zip] ERROR:\033[0m %s\n' "$*" >&2; exit 1; }

command -v dotnet >/dev/null || die "dotnet not found on PATH."

# The zip step (zip-publish.ps1) runs under PowerShell. On Windows the target uses powershell.exe;
# everywhere else it needs PowerShell Core, or the zip is silently never produced.
case "$(uname -s)" in
    MINGW* | MSYS* | CYGWIN*) ;;  # Windows host — powershell.exe is built in
    *) command -v pwsh >/dev/null || die "pwsh (PowerShell Core) not found — needed to zip the publish output when cross-publishing for win-x64. Install with: brew install --cask powershell" ;;
esac

# The csproj target builds the zip in bin/ and has its own file-manager reveal; suppress that
# (OpenPublishFolder=false) because this script collects the zip into dist/builds and reveals there.
log "Publishing Windows-R2R (self-contained win-x64)…"
dotnet publish "$CSPROJ" -p:PublishProfile=Windows-R2R -p:OpenPublishFolder=false --nologo -v m

[[ -f "$ZIP_SRC" ]] || die "Publish completed but $ZIP_SRC was not produced (is pwsh on PATH?)."

mkdir -p "$BUILDS_DIR"
cp -f "$ZIP_SRC" "$BUILDS_DIR/"
ZIP="$BUILDS_DIR/$(basename "$ZIP_SRC")"
log "Collected: $ZIP ($(du -sh "$ZIP" | cut -f1))"
reveal_file "$ZIP"
