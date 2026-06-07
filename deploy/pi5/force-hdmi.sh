#!/usr/bin/env bash
#
# Force the Pi 5 HDMI connector permanently enabled so the kiosk boots with no
# display attached. Headless, the KMS driver reads no EDID, reports the connector
# "disconnected", and KWin comes up with no output — the kiosk has no screen to
# draw on. The Pi 5 uses the full-KMS driver, where the legacy config.txt
# hdmi_force_hotplug does nothing; the connector is forced on via a kernel video=
# parameter with the "D" (force digital output enabled) flag instead.
#
# Idempotent: a no-op if a video=HDMI parameter is already present. Run as root.
#
#   sudo ./force-hdmi.sh [video-param]
#       default video-param: HDMI-A-1:1920x1080@60D
#       (HDMI-A-1 is the port nearest the USB-C power jack; use HDMI-A-2 for the other)
#
set -euo pipefail

VIDEO_PARAM="${1:-HDMI-A-1:1920x1080@60D}"

CMDLINE=/boot/firmware/cmdline.txt
[ -f "$CMDLINE" ] || CMDLINE=/boot/cmdline.txt
if [ ! -f "$CMDLINE" ]; then
    echo "force-hdmi: no cmdline.txt found (looked in /boot/firmware and /boot) — skipping." >&2
    exit 0
fi

if grep -qE 'video=HDMI' "$CMDLINE"; then
    echo "force-hdmi: a video=HDMI parameter is already set in $CMDLINE — leaving it as-is."
    exit 0
fi

# cmdline.txt must stay a single line; collapse any newlines, append the param, end with one newline.
content="$(tr -d '\n' < "$CMDLINE")"
printf '%s video=%s\n' "$content" "$VIDEO_PARAM" > "$CMDLINE"
echo "force-hdmi: added 'video=$VIDEO_PARAM' to $CMDLINE (takes effect on next reboot)."
