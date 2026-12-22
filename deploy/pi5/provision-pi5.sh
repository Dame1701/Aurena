#!/usr/bin/env bash
#
# Full Aurena Pi 5 kiosk provision in one shot.
# Builds the arm64 app, stages it into deploy/pi5/app, rsyncs the whole deploy
# folder to the Pi, runs the installer (system bits + app deploy), and reboots.
#
# This is the all-in-one alternative to running the individual steps by hand.
# For a quick app-only refresh of an already-provisioned Pi, use update-pi5.sh.
#
#     ./provision-pi5.sh <user@host>   e.g.  ./provision-pi5.sh admin@192.168.4.201
#
set -euo pipefail

TARGET="${1:-}"
if [ -z "$TARGET" ]; then
    echo "Usage: $0 <user@host>   e.g. $0 admin@192.168.4.201" >&2
    exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
PUBLISH_DIR="$REPO_ROOT/Aurena.Linux/bin/Release/net10.0/linux-arm64/publish"
STAGE_DIR="$SCRIPT_DIR/app"

# 1) Build the latest arm64 app and stage it where the installer expects it
echo "==> Building (Linux-Pi5-Arm64)"
dotnet publish "$REPO_ROOT/Aurena.Linux/Aurena.Linux.csproj" -p:PublishProfile=Linux-Pi5-Arm64

if [ ! -x "$PUBLISH_DIR/Aurena" ]; then
    echo "Build did not produce $PUBLISH_DIR/Aurena" >&2
    exit 1
fi

echo "==> Staging app into $STAGE_DIR"
rm -rf "$STAGE_DIR"
mkdir -p "$STAGE_DIR"
cp -a "$PUBLISH_DIR/." "$STAGE_DIR/"

# 2) Copy the deploy folder (installer + staged app + scripts) to the Pi
echo "==> Uploading deploy folder to $TARGET:/tmp/aurena-deploy"
rsync -az --delete "$SCRIPT_DIR/" "$TARGET:/tmp/aurena-deploy/"

# 3) Run the installer — applies system bits AND deploys the staged latest app
echo "==> Running installer on $TARGET (sudo on the Pi)"
ssh -t "$TARGET" 'cd /tmp/aurena-deploy && sudo ./install-pi5-kiosk.sh'

# 4) Reboot so new group membership (e.g. 'bluetooth') takes effect
echo "==> Rebooting $TARGET"
ssh "$TARGET" sudo reboot || true

echo "==> Done. $TARGET is provisioning and rebooting into the Aurena kiosk."
