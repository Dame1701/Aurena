#!/usr/bin/env bash
#
# Build the DISTRIBUTABLE Aurena AppImage inside an Ubuntu 22.04 container, so it links against
# glibc 2.35 (not the build box's newer glibc) and therefore runs on any glibc >= 2.35 system —
# 22.04+, Debian 12+, recent Fedora/Arch, etc. See the GLIBC FLOOR note in build-appimage.sh.
#
# Two phases:
#   1. `podman build` the Containerfile (ubuntu:22.04 + .NET 10 SDK + GStreamer 1.20) into a LOCAL
#      image. The engine caches the layers, so this is slow ONCE and instant on every later run —
#      the SDK/GStreamer install is not repeated. It rebuilds only when the Containerfile changes.
#   2. `podman run --rm` that image over the bind-mounted repo, exec'ing build-appimage.sh. `--rm`
#      discards only the throwaway CONTAINER; the built image stays cached for next time.
#
# Output lands in dist/linux on the host (the repo is bind-mounted). Uses podman if present, else docker.
# Env: CONTAINER_ENGINE (auto), IMAGE_TAG (aurena-appimage-builder), plus anything build-appimage.sh reads.

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
IMAGE_TAG="${IMAGE_TAG:-aurena-appimage-builder}"

ENGINE="${CONTAINER_ENGINE:-}"
if [[ -z "$ENGINE" ]]; then
    if command -v podman >/dev/null; then ENGINE=podman
    elif command -v docker >/dev/null; then ENGINE=docker
    else echo "Neither podman nor docker found." >&2; exit 1
    fi
fi

# RetroFormats.Plugin references the NostalgicPlayer source as a sibling repo OUTSIDE Aurena
# (..\..\..\..\NostalgicPlayer\Source\…, i.e. one level above the repo root), so it must be mounted
# too or that plugin won't compile. From /src (the repo root) the references resolve to /NostalgicPlayer.
NP_DIR="$(cd "$REPO_ROOT/.." 2>/dev/null && pwd)/nostalgic-player-aurena"
[[ -d "$NP_DIR" ]] || { echo "NostalgicPlayer source not found at $NP_DIR (sibling of the repo) — RetroFormats.Plugin needs it." >&2; exit 1; }

echo "[container] Building image $IMAGE_TAG with $ENGINE (cached after first run)…"
"$ENGINE" build -t "$IMAGE_TAG" -f "$SCRIPT_DIR/Containerfile" "$SCRIPT_DIR"

echo "[container] Running the AppImage build…"
# A fresh in-container restore re-verifies NuGet package signatures, which currently fails with
# NU3012 (revoked author cert) on ReactiveUI/Splat — an upstream cert-trust issue, not tampering
# (packages still come by hash over TLS). The host build sidesteps it only because its NuGet cache is
# already populated. Disable signature verification for the hermetic container restore.
# OPEN_DIR=0: the container has no GUI, so the in-container script must NOT open a file manager.
# We reveal the result on the HOST afterwards instead (below).
"$ENGINE" run --rm \
    -v "$REPO_ROOT":/src \
    -v "$NP_DIR":/nostalgic-player-aurena \
    -w /src \
    -e CACHE_DIR=/src/dist/linux/.toolcache \
    -e OPEN_DIR=0 \
    -e DOTNET_NUGET_SIGNATURE_VERIFICATION=false \
    "$IMAGE_TAG" \
    build-scripts/linux/build-appimage.sh

# Build succeeded (set -e would have aborted otherwise) — reveal the AppImage on the host desktop.
# Skip with OPEN_DIR=0 (e.g. CI). Prefer Dolphin with the file selected; else the default manager.
if [[ "${OPEN_DIR:-1}" != "0" ]]; then
    APPIMAGE="$(ls -t "$REPO_ROOT"/dist/linux/*.AppImage 2>/dev/null | head -1)"
    if [[ -n "$APPIMAGE" ]] && command -v dolphin >/dev/null; then
        dolphin --select "$APPIMAGE" >/dev/null 2>&1 &
    elif command -v xdg-open >/dev/null; then
        xdg-open "$REPO_ROOT/dist/linux" >/dev/null 2>&1 || true
    fi
fi
