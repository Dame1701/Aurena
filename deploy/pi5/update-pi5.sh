#!/usr/bin/env bash
#
# Update Aurena on a running Pi 5 kiosk WITHOUT re-imaging.
# Builds the arm64 app, rsyncs it into /opt/aurena, and restarts the kiosk.
# User data (~/.local/share/Aurena: database, settings) is left untouched.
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
PUBLISH_DIR="$REPO_ROOT/Aurena.Linux/bin/Release/net10.0/linux-arm64/publish"

echo "==> Building (Linux-Pi5-Arm64)"
dotnet publish "$REPO_ROOT/Aurena.Linux/Aurena.Linux.csproj" -p:PublishProfile=Linux-Pi5-Arm64

if [ ! -x "$PUBLISH_DIR/Aurena" ]; then
    echo "Build did not produce $PUBLISH_DIR/Aurena" >&2
    exit 1
fi

echo "==> Uploading app to $TARGET:/tmp/aurena-new"
rsync -az --delete "$PUBLISH_DIR/" "$TARGET:/tmp/aurena-new/"

echo "==> Uploading kiosk scripts to $TARGET:/tmp/aurena-scripts"
rsync -az \
    "$SCRIPT_DIR/aurena-session" \
    "$SCRIPT_DIR/aurena-run" \
    "$SCRIPT_DIR/aurena-collect-logs" \
    "$SCRIPT_DIR/aurena-kiosk.desktop" \
    "$SCRIPT_DIR/aurena-power.rules" \
    "$SCRIPT_DIR/aurena-wifi.rules" \
    "$SCRIPT_DIR/force-hdmi.sh" \
    "$TARGET:/tmp/aurena-scripts/"

echo "==> Swapping into /opt/aurena, updating kiosk scripts, and restarting the kiosk (sudo on the Pi)"
ssh -t "$TARGET" 'sudo rsync -a --delete /tmp/aurena-new/ /opt/aurena/ \
    && sudo chmod +x /opt/aurena/Aurena \
    && sudo install -m 755 /tmp/aurena-scripts/aurena-session      /usr/local/bin/aurena-session \
    && sudo install -m 755 /tmp/aurena-scripts/aurena-run          /usr/local/bin/aurena-run \
    && sudo install -m 755 /tmp/aurena-scripts/aurena-collect-logs /usr/local/bin/aurena-collect-logs \
    && sudo install -m 644 /tmp/aurena-scripts/aurena-kiosk.desktop /usr/share/wayland-sessions/aurena-kiosk.desktop \
    && sudo install -d /etc/polkit-1/rules.d \
    && sudo install -m 644 /tmp/aurena-scripts/aurena-power.rules   /etc/polkit-1/rules.d/49-aurena-power.rules \
    && sudo install -m 644 /tmp/aurena-scripts/aurena-wifi.rules    /etc/polkit-1/rules.d/49-aurena-wifi.rules \
    && sudo bash /tmp/aurena-scripts/force-hdmi.sh \
    && rm -rf /tmp/aurena-new /tmp/aurena-scripts \
    && sudo systemctl restart sddm'

echo "==> Done. New build is live on $TARGET (data preserved)."
echo "    NOTE: if force-hdmi just added the video= parameter, headless boot needs a one-time reboot to take effect."
