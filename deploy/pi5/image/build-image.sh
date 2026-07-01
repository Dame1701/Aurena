#!/usr/bin/env bash
#
# Build the Aurena Pi 5 kiosk SD-card image with pi-gen (Docker build).
#
#     ./build-image.sh
#
# Phase 1 builds the Lite base + an almost-empty stage-aurena to prove the
# pipeline. Phase 2+ fills stage-aurena with the real appliance install and
# stages the published linux-arm64 app into stage-aurena/files/ first.
#
# Prereqs: Docker, and host binfmt registered for arm64 emulation. If the build
# fails early on an exec-format / qemu error, register it once:
#     docker run --privileged --rm tonistiigi/binfmt --install arm64
#
set -euo pipefail

IMAGE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PIGEN="$IMAGE_DIR/pi-gen"
CONFIG="$IMAGE_DIR/config"
REPO_ROOT="$(cd "$IMAGE_DIR/../../.." && pwd)"
DEPLOY_PI5="$REPO_ROOT/deploy/pi5"
PUBLISH_DIR="$REPO_ROOT/Aurena/bin/Release/net10.0/linux-arm64/publish"
STAGE_FILES="$IMAGE_DIR/stage-aurena/00-aurena-install/files"

if [ ! -e "$PIGEN/build-docker.sh" ]; then
	echo "pi-gen submodule missing. Initialise it with:" >&2
	echo "    git submodule update --init deploy/pi5/image/pi-gen" >&2
	exit 1
fi

# pi-gen's build-docker.sh has a host-side precheck (`which qemu-aarch64`) that
# gates the build, even though the pi-gen container ships its own static qemu and
# registers binfmt itself under --privileged. The kernel binfmt handler we rely on
# (registered via `tonistiigi/binfmt --install arm64`, fix-binary flag) leaves no
# binary on the host PATH, so that gate fails. Satisfy it with a local static
# qemu-aarch64 — used ONLY to pass the check; emulation runs via the container.
QEMU_DIR="$IMAGE_DIR/.qemu"
if [ ! -x "$QEMU_DIR/qemu-aarch64" ]; then
	echo "==> Fetching a static qemu-aarch64 shim (satisfies build-docker.sh's host precheck)"
	mkdir -p "$QEMU_DIR"
	cid="$(docker create multiarch/qemu-user-static:latest)"
	docker cp "$cid:/usr/bin/qemu-aarch64-static" "$QEMU_DIR/qemu-aarch64"
	docker rm "$cid" >/dev/null
fi
export PATH="$QEMU_DIR:$PATH"

# Publish the self-contained linux-arm64 app and stage it (plus the kiosk config
# files, whose single source of truth stays deploy/pi5/) into the stage's files/
# dir. These are build artifacts (gitignored), regenerated each build.
echo "==> Publishing linux-arm64 app (Linux-Pi5-Arm64)"
dotnet publish "$REPO_ROOT/Aurena/Aurena.csproj" -p:PublishProfile=Linux-Pi5-Arm64
if [ ! -x "$PUBLISH_DIR/Aurena" ]; then
	echo "Publish did not produce $PUBLISH_DIR/Aurena" >&2
	exit 1
fi

echo "==> Staging app + kiosk config into stage-aurena/00-aurena-install/files"
rm -rf "$STAGE_FILES/app"
mkdir -p "$STAGE_FILES/app"
cp -a "$PUBLISH_DIR/." "$STAGE_FILES/app/"
for f in aurena-session aurena-run aurena-collect-logs \
         aurena-power.rules aurena-wifi.rules aurena-kiosk.desktop \
         kdeglobals kscreenlockerrc sddm-autologin.conf smb.conf; do
	cp "$DEPLOY_PI5/$f" "$STAGE_FILES/$f"
done

# Harden the SHIPPED appsettings.json (only the staged copy — the source repo file is
# untouched). A public image must carry NO baked credentials (the whole point of building
# with pi-gen instead of cloning): blank every secret-bearing field, and set the turnkey
# default media-pool root so the appliance boots into a usable library (DefaultMediaPoolSeeder
# creates the pool on first run). This is a fail-closed allowlist — if a secret field is ever
# added, add it here too.
echo "==> Hardening staged appsettings.json (strip secrets, set default media pool)"
command -v python3 >/dev/null 2>&1 || { echo "python3 required to sanitise appsettings.json" >&2; exit 1; }
python3 - "$STAGE_FILES/app/appsettings.json" <<'PY'
import json, sys

path = sys.argv[1]
with open(path) as f:
    cfg = json.load(f)

def blank(section, *keys):
    node = cfg.get(section)
    if isinstance(node, dict):
        for k in keys:
            if k in node:
                node[k] = ""

# Secrets that must never ship in a public image.
blank("AudioMuse", "ApiToken")
blank("Subsonic.Plugin", "Username", "Password")
blank("Smtp", "Username", "Password")
acoustid = cfg.get("Album.Plugin", {}).get("AcoustId")
if isinstance(acoustid, dict) and "ApiKey" in acoustid:
    acoustid["ApiKey"] = ""

# Turnkey default media pool = the Samba music share.
cfg.setdefault("MediaPools", {})["DefaultRootPath"] = "/srv/aurena/music"

with open(path, "w") as f:
    json.dump(cfg, f, indent=2)
    f.write("\n")
PY

# stage-aurena is version-controlled here in our repo. Sync it INTO the pi-gen
# tree so it sits inside the Docker build mount (build-docker.sh only mounts the
# pi-gen directory). The synced copy is a build artifact, never committed.
echo "==> Syncing stage-aurena into pi-gen tree"
rsync -a --delete "$IMAGE_DIR/stage-aurena/" "$PIGEN/stage-aurena/"

# Only our final stage should export an image; suppress the intermediate Lite one.
touch "$PIGEN/stage2/SKIP_IMAGES"

echo "==> Building image (pi-gen, Docker) with config: $CONFIG"
cd "$PIGEN"
./build-docker.sh -c "$CONFIG"

echo
echo "==> Build complete. Artefacts in: $PIGEN/deploy/"
ls -lh "$PIGEN/deploy/" 2>/dev/null || true
