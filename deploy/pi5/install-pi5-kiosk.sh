#!/usr/bin/env bash
#
# Aurena — Raspberry Pi 5 kiosk installer (Raspberry Pi OS 64-bit + KDE/KWin).
#
# Installs Aurena as a borderless-fullscreen KWin-only Wayland kiosk that boots
# straight into the app with no desktop shell. Run on the Pi as root:
#
#     sudo ./install-pi5-kiosk.sh [path-to-published-app]
#
# The published app defaults to ./app (the linux-arm64 self-contained output of
# the Linux-Pi5-Arm64 publish profile). See README.md.
#
# Raspberry Pi OS is used (not Fedora) because its Raspberry Pi vendor kernel has
# working Pi 5 HDMI audio out of the box; Fedora's Pi 5 kernel has none yet.
#
set -euo pipefail

if [ "$(id -u)" -ne 0 ]; then
    echo "This installer must be run as root (use sudo)." >&2
    exit 1
fi

if ! command -v apt-get >/dev/null 2>&1; then
    echo "apt-get not found — this installer targets Raspberry Pi OS / Debian. Aborting." >&2
    exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_SRC="${1:-$SCRIPT_DIR/app}"

KIOSK_USER=aurena
APP_DIR=/opt/aurena
USER_HOME="/home/$KIOSK_USER"
MUSIC_DIR=/srv/aurena/music

if [ ! -x "$APP_SRC/Aurena" ]; then
    echo "No published Aurena found at '$APP_SRC' (expected an executable 'Aurena')." >&2
    echo "Build it with: dotnet publish Aurena.Linux/Aurena.Linux.csproj -p:PublishProfile=Linux-Pi5-Arm64" >&2
    echo "then copy the publish output to '$SCRIPT_DIR/app' (or pass its path as an argument)." >&2
    exit 1
fi

echo "==> Installing system dependencies (GStreamer + KWin + audio + Samba)"
export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y \
    gstreamer1.0-plugins-base gstreamer1.0-plugins-good gstreamer1.0-plugins-bad \
    gstreamer1.0-plugins-ugly gstreamer1.0-libav \
    gstreamer1.0-alsa gstreamer1.0-pipewire gstreamer1.0-tools \
    libcdparanoia0 cdparanoia \
    libchromaprint1 libchromaprint-tools \
    libgdiplus \
    kwin-wayland sddm xwayland libkscreen-bin \
    libgl1-mesa-dri mesa-vulkan-drivers \
    pipewire pipewire-pulse wireplumber pipewire-alsa pulseaudio-utils \
    bluez libspa-0.2-bluetooth \
    samba avahi-daemon avahi-utils \
    network-manager \
    rsync

# WSD (Windows network discovery) is a nice-to-have and its package name varies by
# release (absent on Debian Trixie). Best-effort: the share + avahi work without it.
echo "==> Enabling Windows (WSD) discovery (best-effort)"
WSD_SERVICE=""
if apt-get install -y wsdd; then
    WSD_SERVICE=wsdd
elif apt-get install -y wsdd2; then
    WSD_SERVICE=wsdd2
else
    echo "    No WSD daemon available — Windows users can still open \\\\aurena\\Music directly."
fi

echo "==> Creating kiosk user '$KIOSK_USER'"
if ! id -u "$KIOSK_USER" >/dev/null 2>&1; then
    useradd -m -s /bin/bash -G audio,video,render,input,plugdev,netdev,cdrom,bluetooth "$KIOSK_USER"
    passwd -d "$KIOSK_USER"
else
    usermod -aG audio,video,render,input,plugdev,netdev,cdrom,bluetooth "$KIOSK_USER"
fi

echo "==> Deploying application to $APP_DIR"
rm -rf "$APP_DIR"
mkdir -p "$APP_DIR"
cp -a "$APP_SRC"/. "$APP_DIR"/
chmod +x "$APP_DIR/Aurena"
chown -R root:root "$APP_DIR"

echo "==> Installing kiosk session scripts"
install -m 755 "$SCRIPT_DIR/aurena-session"      /usr/local/bin/aurena-session
install -m 755 "$SCRIPT_DIR/aurena-run"          /usr/local/bin/aurena-run
install -m 755 "$SCRIPT_DIR/aurena-collect-logs" /usr/local/bin/aurena-collect-logs
install -d /etc/polkit-1/rules.d
install -m 644 "$SCRIPT_DIR/aurena-power.rules" /etc/polkit-1/rules.d/49-aurena-power.rules
install -m 644 "$SCRIPT_DIR/aurena-wifi.rules"  /etc/polkit-1/rules.d/49-aurena-wifi.rules
install -d /usr/share/wayland-sessions
install -m 644 "$SCRIPT_DIR/aurena-kiosk.desktop" /usr/share/wayland-sessions/aurena-kiosk.desktop

echo "==> Seeding kiosk user config (kdeglobals accent)"
install -d -o "$KIOSK_USER" -g "$KIOSK_USER" "$USER_HOME/.config"
if [ ! -f "$USER_HOME/.config/kdeglobals" ]; then
    install -o "$KIOSK_USER" -g "$KIOSK_USER" -m 644 \
        "$SCRIPT_DIR/kdeglobals" "$USER_HOME/.config/kdeglobals"
fi
install -o "$KIOSK_USER" -g "$KIOSK_USER" -m 644 \
    "$SCRIPT_DIR/kscreenlockerrc" "$USER_HOME/.config/kscreenlockerrc"
install -d -o "$KIOSK_USER" -g "$KIOSK_USER" "$USER_HOME/.local/share/Aurena"
install -d -o "$KIOSK_USER" -g "$KIOSK_USER" "$USER_HOME/.local/share/sddm"

echo "==> Setting up the discoverable network music share"
hostnamectl set-hostname aurena
if ! grep -qw aurena /etc/hosts; then
    echo "127.0.1.1 aurena" >> /etc/hosts
fi
install -d -o "$KIOSK_USER" -g "$KIOSK_USER" -m 0775 "$MUSIC_DIR"
install -m 644 "$SCRIPT_DIR/smb.conf" /etc/samba/smb.conf

systemctl enable --now avahi-daemon
systemctl enable --now smbd nmbd
systemctl enable --now bluetooth
if [ -n "$WSD_SERVICE" ]; then
    systemctl enable --now "$WSD_SERVICE"
fi

echo "==> Configuring SDDM autologin into the Aurena kiosk session"
install -d /etc/sddm.conf.d
install -m 644 "$SCRIPT_DIR/sddm-autologin.conf" /etc/sddm.conf.d/10-aurena-kiosk.conf
systemctl enable sddm
systemctl set-default graphical.target

echo "==> Forcing HDMI on so the kiosk boots with no display attached"
"$SCRIPT_DIR/force-hdmi.sh"

echo
echo "==> Done. Reboot to launch the Aurena kiosk:  sudo reboot"
echo "    Music share:  \\\\aurena\\Music  (smb://aurena.local/Music) -> $MUSIC_DIR"
echo "    In Aurena, set the default media pool to:  $MUSIC_DIR"
echo "    Logs (as the kiosk user):  ~/.local/share/Aurena/"
    echo "    Collect diagnostics:       sudo aurena-collect-logs   (-> /tmp/aurena-logs-*.tar.gz)"
