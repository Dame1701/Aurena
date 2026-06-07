#!/usr/bin/env bash
#
# Update Audora on a running Pi 5 kiosk WITHOUT re-imaging.
# Builds the arm64 app, rsyncs it into /opt/audora, and restarts the kiosk.
# User data (~/.local/share/Audora: database, settings) is left untouched.
#
#     ./update-pi5.sh <user@host>      e.g.  ./update-pi5.sh admin@192.168.4.201
#
set -euo pipefail

TARGET="${1:-}"
if [ -z "$TARGET" ]; then
    echo "Usage: $0 <user@host>   e.g. $0 admin@192.168.4.201" >&2
    exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
PUBLISH_DIR="$REPO_ROOT/Audora/bin/Release/net10.0/linux-arm64/publish"

echo "==> Building (Linux-Pi5-Arm64)"
dotnet publish "$REPO_ROOT/Audora/Audora.csproj" -p:PublishProfile=Linux-Pi5-Arm64

if [ ! -x "$PUBLISH_DIR/Audora" ]; then
    echo "Build did not produce $PUBLISH_DIR/Audora" >&2
    exit 1
fi

echo "==> Uploading app to $TARGET:/tmp/audora-new"
rsync -az --delete "$PUBLISH_DIR/" "$TARGET:/tmp/audora-new/"

echo "==> Uploading kiosk scripts to $TARGET:/tmp/audora-scripts"
rsync -az \
    "$SCRIPT_DIR/audora-session" \
    "$SCRIPT_DIR/audora-run" \
    "$SCRIPT_DIR/audora-collect-logs" \
    "$SCRIPT_DIR/audora-kiosk.desktop" \
    "$SCRIPT_DIR/audora-power.rules" \
    "$SCRIPT_DIR/audora-wifi.rules" \
    "$SCRIPT_DIR/force-hdmi.sh" \
    "$TARGET:/tmp/audora-scripts/"

echo "==> Swapping into /opt/audora, updating kiosk scripts, and restarting the kiosk (sudo on the Pi)"
ssh -t "$TARGET" 'sudo rsync -a --delete /tmp/audora-new/ /opt/audora/ \
    && sudo chmod +x /opt/audora/Audora \
    && sudo install -m 755 /tmp/audora-scripts/audora-session      /usr/local/bin/audora-session \
    && sudo install -m 755 /tmp/audora-scripts/audora-run          /usr/local/bin/audora-run \
    && sudo install -m 755 /tmp/audora-scripts/audora-collect-logs /usr/local/bin/audora-collect-logs \
    && sudo install -m 644 /tmp/audora-scripts/audora-kiosk.desktop /usr/share/wayland-sessions/audora-kiosk.desktop \
    && sudo install -d /etc/polkit-1/rules.d \
    && sudo install -m 644 /tmp/audora-scripts/audora-power.rules   /etc/polkit-1/rules.d/49-audora-power.rules \
    && sudo install -m 644 /tmp/audora-scripts/audora-wifi.rules    /etc/polkit-1/rules.d/49-audora-wifi.rules \
    && sudo bash /tmp/audora-scripts/force-hdmi.sh \
    && rm -rf /tmp/audora-new /tmp/audora-scripts \
    && sudo systemctl restart sddm'

echo "==> Done. New build is live on $TARGET (data preserved)."
echo "    NOTE: if force-hdmi just added the video= parameter, headless boot needs a one-time reboot to take effect."
