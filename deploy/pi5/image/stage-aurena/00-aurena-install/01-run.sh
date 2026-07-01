#!/bin/bash -e
#
# Install Aurena as a KWin-only fullscreen kiosk into the image rootfs.
#
# Ported from deploy/pi5/install-pi5-kiosk.sh (the live-Pi SSH installer). The
# apt dependencies live in the sibling `00-packages` file (pi-gen installs them
# before this script). Differences from the live installer, by design:
#   - hostname/`/etc/hosts` are handled by pi-gen `config` (TARGET_HOSTNAME=aurena)
#   - services are `enable`d only (never started — they come up on first boot)
#   - HDMI is forced by editing the image's cmdline.txt directly (no runtime script)
#   - the app + config files are staged into ./files by build-image.sh
#
# `files/` is populated by deploy/pi5/image/build-image.sh:
#   files/app/                     the linux-arm64 publish (-> /opt/aurena)
#   files/aurena-session|run|...   the kiosk scripts + config (copied from deploy/pi5/)

KIOSK_USER=aurena
APP_DIR=/opt/aurena
MUSIC_DIR=/srv/aurena/music
USER_HOME="/home/${KIOSK_USER}"

# --- Application -> /opt/aurena -----------------------------------------------
install -d "${ROOTFS_DIR}${APP_DIR}"
cp -a files/app/. "${ROOTFS_DIR}${APP_DIR}/"

# --- Kiosk session scripts -> /usr/local/bin ----------------------------------
install -m 755 files/aurena-session      "${ROOTFS_DIR}/usr/local/bin/aurena-session"
install -m 755 files/aurena-run          "${ROOTFS_DIR}/usr/local/bin/aurena-run"
install -m 755 files/aurena-collect-logs "${ROOTFS_DIR}/usr/local/bin/aurena-collect-logs"

# --- polkit rules (power + wifi) ----------------------------------------------
install -d "${ROOTFS_DIR}/etc/polkit-1/rules.d"
install -m 644 files/aurena-power.rules "${ROOTFS_DIR}/etc/polkit-1/rules.d/49-aurena-power.rules"
install -m 644 files/aurena-wifi.rules  "${ROOTFS_DIR}/etc/polkit-1/rules.d/49-aurena-wifi.rules"

# --- Wayland session entry + SDDM autologin -----------------------------------
install -d "${ROOTFS_DIR}/usr/share/wayland-sessions"
install -m 644 files/aurena-kiosk.desktop "${ROOTFS_DIR}/usr/share/wayland-sessions/aurena-kiosk.desktop"
install -d "${ROOTFS_DIR}/etc/sddm.conf.d"
install -m 644 files/sddm-autologin.conf "${ROOTFS_DIR}/etc/sddm.conf.d/10-aurena-kiosk.conf"

# --- Samba share config -------------------------------------------------------
install -m 644 files/smb.conf "${ROOTFS_DIR}/etc/samba/smb.conf"

# --- Stage kiosk-user config for in-chroot install (owner set after useradd) --
install -d "${ROOTFS_DIR}/tmp/aurena-seed"
install -m 644 files/kdeglobals       "${ROOTFS_DIR}/tmp/aurena-seed/kdeglobals"
install -m 644 files/kscreenlockerrc  "${ROOTFS_DIR}/tmp/aurena-seed/kscreenlockerrc"

# --- Force HDMI on (Pi 5 full-KMS uses a kernel video= param with the "D" flag;
#     the legacy config.txt hdmi_force_hotplug is a no-op here) ----------------
CMDLINE="${ROOTFS_DIR}/boot/firmware/cmdline.txt"
[ -f "${CMDLINE}" ] || CMDLINE="${ROOTFS_DIR}/boot/cmdline.txt"
if [ -f "${CMDLINE}" ] && ! grep -qE 'video=HDMI' "${CMDLINE}"; then
	# cmdline.txt must stay a single line.
	content="$(tr -d '\n' < "${CMDLINE}")"
	printf '%s video=%s\n' "${content}" "HDMI-A-1:1920x1080@60D" > "${CMDLINE}"
fi

# --- In-chroot: kiosk user, ownership, dirs, services -------------------------
on_chroot << 'EOF'
set -e
KIOSK_USER=aurena
APP_DIR=/opt/aurena
MUSIC_DIR=/srv/aurena/music
USER_HOME="/home/${KIOSK_USER}"

chmod +x "${APP_DIR}/Aurena"
chown -R root:root "${APP_DIR}"

# Kiosk user: passwordless, autologin-only (NOT an SSH login).
if ! id -u "${KIOSK_USER}" >/dev/null 2>&1; then
	useradd -m -s /bin/bash -G audio,video,render,input,plugdev,netdev,cdrom,bluetooth "${KIOSK_USER}"
	passwd -d "${KIOSK_USER}"
else
	usermod -aG audio,video,render,input,plugdev,netdev,cdrom,bluetooth "${KIOSK_USER}"
fi

# Kiosk user config + data dirs.
install -d -o "${KIOSK_USER}" -g "${KIOSK_USER}" "${USER_HOME}/.config"
install -o "${KIOSK_USER}" -g "${KIOSK_USER}" -m 644 /tmp/aurena-seed/kdeglobals      "${USER_HOME}/.config/kdeglobals"
install -o "${KIOSK_USER}" -g "${KIOSK_USER}" -m 644 /tmp/aurena-seed/kscreenlockerrc "${USER_HOME}/.config/kscreenlockerrc"
install -d -o "${KIOSK_USER}" -g "${KIOSK_USER}" "${USER_HOME}/.local/share/Aurena"
install -d -o "${KIOSK_USER}" -g "${KIOSK_USER}" "${USER_HOME}/.local/share/sddm"
rm -rf /tmp/aurena-seed

# Network music share directory.
install -d -o "${KIOSK_USER}" -g "${KIOSK_USER}" -m 0775 "${MUSIC_DIR}"

# Windows (WSD) discovery is best-effort and absent on Trixie — never fail for it.
if apt-get install -y wsdd >/dev/null 2>&1; then
	systemctl enable wsdd || true
elif apt-get install -y wsdd2 >/dev/null 2>&1; then
	systemctl enable wsdd2 || true
fi

# Enable services (enable only; they start on first real boot).
systemctl enable avahi-daemon
systemctl enable smbd nmbd
systemctl enable bluetooth
systemctl enable sddm

# Boot to the graphical target (SDDM -> Aurena kiosk). `systemctl set-default`
# silently no-ops in the build chroot (leaving the base Lite default of
# multi-user.target, which drops you at a console login), so create the symlink
# it would have made directly — this is what makes the appliance boot into the UI.
ln -sf /lib/systemd/system/graphical.target /etc/systemd/system/default.target

# Traceability marker.
install -d /etc/aurena
printf 'AURENA_IMAGE=Aurena-Pi5\nBUILT_AT=%s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" > /etc/aurena/image-release
EOF
