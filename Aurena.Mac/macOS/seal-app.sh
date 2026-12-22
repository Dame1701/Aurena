#!/usr/bin/env bash
#
# Sign and seal a published Aurena.app. Run by the SealMacApp target in Aurena.Mac.csproj at the end of
# `dotnet publish`, so the .app that publish leaves behind is finished: nothing after it touches the bundle.
#
# Usage: seal-app.sh <Aurena.app> <entitlements.plist> [codesign-identity]
#   No identity -> ad-hoc signature. The app runs locally; a downloaded copy is quarantined by Gatekeeper
#   until the user clears it. No hardened runtime, so the DYLD re-exec that loads the bundled framework
#   still works.
#   Identity (e.g. "Developer ID Application: Name (TEAMID)") -> hardened-runtime signature on all
#   Mach-O and the framework, with the entitlements file.
#
# Both paths produce a *sealed* bundle. The seal is what makes the signature valid rather than merely
# untrusted. A self-contained .NET publish drops the managed assemblies, the apphost's json files and the
# Plugins/Skins trees into Contents/MacOS, where codesign counts every one of them as nested code. An
# unsealed result is reported by Gatekeeper as "Aurena is damaged", which is worse than unsigned because
# right-click > Open cannot clear it. Step 2 moves the two directories to Contents/Resources (the app
# finds them via AurenaPaths.BundledPayloadDirectory) and step 3 signs every remaining file in
# Contents/MacOS. See docs/multi-platform-bundling.md "macOS signing".
#
# Exits non-zero if the final `codesign --verify --deep --strict` fails, which fails the publish.

set -euo pipefail

APP="${1:?usage: seal-app.sh <Aurena.app> <entitlements.plist> [identity]}"
ENTITLEMENTS="${2:?usage: seal-app.sh <Aurena.app> <entitlements.plist> [identity]}"
IDENTITY="${3:-}"
APP_NAME="$(basename "$APP" .app)"
FW="$APP/Contents/Frameworks/GStreamer.framework"

log() { printf '[seal-app] %s\n' "$*"; }
die() { printf '[seal-app] ERROR: %s\n' "$*" >&2; exit 1; }

[[ -d "$APP/Contents/MacOS" ]] || die "$APP is not a bundle."

# --- 1. Bundle hygiene ----------------------------------------------------------------------------
# Debug symbols never belong in a release bundle (and they confuse codesign's nested-code scan).
find "$APP" -name '*.pdb' -delete
# The framework ships a stray .gitignore in its root that breaks "embedded framework" signing.
rm -f "$FW/.gitignore"

# --- 2. Stage the read-only payload into Contents/Resources ---------------------------------------
# codesign treats EVERY file under Contents/MacOS as nested code, so anything there that is not a
# signable code object fails the whole-bundle seal. A bundle shipped with a failed seal is reported by
# Gatekeeper as "Aurena is damaged" rather than the ordinary unsigned-app prompt, which costs the user
# a terminal command instead of a right-click > Open.
#
# Plugins/ cannot be signed in place at all: its subdirectories are named "<Name>.Plugin", which
# codesign reads as a plugin *bundle* and then rejects for having no Info.plist ("bundle format
# unrecognized"). Skins/ is ordinary data. Both are read-only payload, so Contents/Resources is where
# they belong; the app finds them there via AurenaPaths.BundledPayloadDirectory, which falls back to the
# executable directory everywhere else.
#
# What deliberately stays in Contents/MacOS: the apphost, the managed assemblies, the native dylibs,
# fpcalc/createdump, and the two .NET json files the apphost must find beside itself. All of those are
# flat files codesign can sign individually (step 3), which a directory is not.
mkdir -p "$APP/Contents/Resources"
for payload in Plugins Skins; do
    if [[ -d "$APP/Contents/MacOS/$payload" ]]; then
        rm -rf "${APP:?}/Contents/Resources/${payload:?}"
        mv "$APP/Contents/MacOS/$payload" "$APP/Contents/Resources/$payload"
    fi
done

# --- 3. Code-sign ---------------------------------------------------------------------------------
sign() {  # sign <path> [extra codesign args...]
    local f="$1"; shift
    local args=(--force "$@")
    [[ -n "$IDENTITY" ]] && args+=(--timestamp --options runtime --sign "$IDENTITY") || args+=(--sign -)   # ad-hoc: no hardened runtime, no timestamp
    # libclrgc.dylib reliably fails its FIRST signature on a fresh publish with "timestamps differ by
    # ~180 seconds - check your system clock" and signs cleanly when asked again. The cause is not
    # known, so one retry is allowed; a second failure is a real one.
    codesign "${args[@]}" "$f" 2>/dev/null || codesign "${args[@]}" "$f" || die "codesign failed on $f"
}

if [[ -n "$IDENTITY" ]]; then
    log "Signing with Developer ID: $IDENTITY"
else
    log "No identity: ad-hoc signing (runs locally; not notarizable)."
fi

# Every Mach-O outside Contents/MacOS: the bundled GStreamer dylibs and plugins under Frameworks.
if [[ -d "$FW" ]]; then
    while IFS= read -r -d '' f; do
        sign "$f"
    done < <(find "$APP/Contents/Frameworks" \( -name '*.dylib' -o -name '*.so' \) -type f -print0)
    # The plugin scanner is re-exec'd as its own (hardened) process and needs the entitlements.
    [[ -f "$FW/Versions/1.0/libexec/gstreamer-1.0/gst-plugin-scanner" ]] \
        && sign "$FW/Versions/1.0/libexec/gstreamer-1.0/gst-plugin-scanner" --entitlements "$ENTITLEMENTS"
    sign "$FW"                                          # re-seal the framework bundle
fi

# Any native library that travelled into Resources with a plugin folder. Sealing would hash these
# either way, but a dylib loaded under the hardened runtime must carry a signature from the same team,
# so on the Developer ID path an unsigned one here would fail at load, not at build. Usually matches
# nothing: the publish de-duplicates plugin natives against the app's own copies.
while IFS= read -r -d '' f; do
    sign "$f"
done < <(find "$APP/Contents/Resources" \( -name '*.dylib' -o -name '*.so' \) -type f -print0)

# Everything in Contents/MacOS, whatever its type. codesign counts every file there as nested code and
# refuses to seal the bundle while any one of them is unsigned, including the two .NET json files and
# fpcalc's licence text, which are only "code" by virtue of sitting in that directory. Signing them is
# harmless: for a non-Mach-O file codesign stores the signature beside the file rather than rewriting
# it, so the managed assemblies the runtime loads are untouched.
#
# The main executable is signed last: it is signed again by the bundle seal below, and signing it
# before its siblings makes codesign evaluate a bundle that is not yet ready.
log "Signing Contents/MacOS ($(find "$APP/Contents/MacOS" -type f ! -name "$APP_NAME" | wc -l | tr -d ' ') files)"
while IFS= read -r -d '' f; do
    sign "$f"
done < <(find "$APP/Contents/MacOS" -type f ! -name "$APP_NAME" -print0)

# Seal the bundle, for ad-hoc as well as Developer ID. This is the difference between Gatekeeper
# reporting the download as damaged (terminal command required) and offering the normal right-click >
# Open. It is also the prerequisite for notarization.
log "Sealing app bundle"
if [[ -n "$IDENTITY" ]]; then
    sign "$APP" --entitlements "$ENTITLEMENTS"
else
    sign "$APP"
fi

# A failure here means something new has landed in Contents/MacOS that codesign will not accept.
# Failing the publish is the point: shipping the DMG anyway would quietly reintroduce the "damaged"
# dialogue.
log "Verifying signature"
codesign --verify --deep --strict "$APP" || die "Bundle seal is invalid; see the codesign output above."
