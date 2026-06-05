#!/usr/bin/env bash
#
# Collect Audora kiosk diagnostics from a running Pi 5 and copy them to this machine.
# Pushes the collector to the Pi, runs it (sudo), and downloads the resulting tarball.
# Run BEFORE rebooting a misbehaving Pi — a reboot wipes the volatile journal, truncates
# kiosk.log, and clears a wedged (silent-output) pipeline you'd want captured live.
#
#     ./collect-logs.sh <user@host> [dest-dir]
#         e.g.  ./collect-logs.sh admin@192.168.4.201
#
# Default dest-dir is ./pi-logs. Unpack with:  tar xzf <dest-dir>/audora-logs-*.tar.gz
#
set -euo pipefail

TARGET="${1:-}"
DEST="${2:-./pi-logs}"
if [ -z "$TARGET" ]; then
    echo "Usage: $0 <user@host> [dest-dir]   e.g. $0 admin@192.168.4.201" >&2
    exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

echo "==> Uploading collector to $TARGET"
scp -q "$SCRIPT_DIR/audora-collect-logs" "$TARGET:/tmp/audora-collect-logs"

echo "==> Collecting on $TARGET (sudo — may prompt for a password)"
ssh -t "$TARGET" 'sudo bash /tmp/audora-collect-logs'

mkdir -p "$DEST"
LOCAL="$DEST/audora-logs-$(date +%Y%m%d-%H%M%S).tar.gz"
echo "==> Downloading -> $LOCAL"
scp -q "$TARGET:/tmp/audora-logs-latest.tar.gz" "$LOCAL"

echo "==> Done. Diagnostics saved to $LOCAL"
echo "    Unpack with: tar xzf '$LOCAL' -C '$DEST/unpacked'"
