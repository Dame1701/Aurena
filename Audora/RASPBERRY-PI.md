# Audora on Raspberry Pi 5 — Kiosk Appliance Guide

Turn a Raspberry Pi 5 into a dedicated Audora music appliance: it boots straight
into **fullscreen Audora** with no desktop, exposes a **network music share** you
can drop files into, and plays out over **HDMI audio**.

The deployment scripts referenced here live in `deploy/pi5/`. Run all dev-box
commands from the repo root (`/home/damien/Development/AudoraMusic/Audora`).

---

## Contents

1. [What you get](#what-you-get)
2. [Why Raspberry Pi OS (not Fedora)](#why-raspberry-pi-os)
3. [Prerequisites](#prerequisites)
4. [Step 1 — Flash Raspberry Pi OS](#step-1--flash-raspberry-pi-os)
5. [Step 2 — First boot & sanity checks](#step-2--first-boot--sanity-checks)
6. [Step 3 — Build the app](#step-3--build-the-app)
7. [Step 4 — Package & install](#step-4--package--install)
8. [Step 5 — Configure Audora](#step-5--configure-audora)
9. [The network music share](#the-network-music-share)
10. [Updating without re-imaging](#updating-without-re-imaging)
11. [Reboot, shutdown & volume](#reboot-shutdown--volume)
12. [Audio output & Bluetooth (in-app)](#audio-output--bluetooth-in-app)
13. [Making a golden image](#making-a-golden-image)
14. [How it works (architecture)](#how-it-works)
15. [Collecting logs & diagnostics](#collecting-logs--diagnostics)
16. [Troubleshooting](#troubleshooting)
17. [File reference](#file-reference)

---

## What you get

- Boots directly into borderless-fullscreen Audora — **KWin-only** Wayland session, no Plasma desktop/panels.
- **HDMI audio**, default sink forced to 100% on launch.
- **Samba share** `\\audora\Music` → `/srv/audora/music`, discoverable on the network like Lakka.
- Crash-relaunch: if Audora exits abnormally it restarts automatically.
- Self-contained .NET — **the Pi needs no .NET runtime installed**.

## Why Raspberry Pi OS

Fedora's Pi 5 kernel has **no working audio** (`aplay -l` finds no soundcards). Raspberry
Pi OS uses the **Raspberry Pi vendor kernel**, which has full Pi 5 HDMI audio out of the
box — non-negotiable for a music player. Pi OS is Debian, so the installer uses `apt`.

## Prerequisites

- **Dev box** (x64 Linux, e.g. Ubuntu): .NET 10 SDK, `ssh`, `rsync`, `tar`.
- **Pi 5** + microSD card (16 GB+), HDMI display, network.
- **Raspberry Pi Imager** (`sudo apt install rpi-imager`).

---

## Step 1 — Flash Raspberry Pi OS

Use **Raspberry Pi Imager**:

1. **Device:** Raspberry Pi 5
2. **OS:** Raspberry Pi OS **Lite (64-bit)** — *Lite*, because the installer adds KWin itself
3. **Storage:** your SD card
4. **⚙️ Edit settings** (important for headless):
    - Set a **username/password** (this guide assumes user `admin`)
    - **Enable SSH** (password auth is fine)
    - Set **Wi-Fi** (if not wired) and locale
5. Write, then put the card in the Pi and power on.

> The installer later sets the Pi's hostname to `audora` regardless of what you set here.

## Step 2 — First boot & sanity checks

SSH in from the dev box (replace IP with yours):

```bash
ssh admin@192.168.4.201
```

If you get **`Connection refused`**, SSH wasn't enabled — enable it on the Pi
(`sudo systemctl enable --now ssh`) or re-flash with SSH ticked.

**Confirm audio hardware is present** (the whole reason for Pi OS):

```bash
aplay -l        # should list vc4-hdmi cards
```

## Step 3 — Build the app

On the dev box:

```bash
dotnet publish Audora/Audora.csproj -p:PublishProfile=Linux-Pi5-Arm64
```

Output: `Audora/bin/Release/net10.0/linux-arm64/publish/` (~265 MB, self-contained
linux-arm64, no R2R). The publish auto-prunes each plugin's `runtimes/` to the
target RID.

## Step 4 — Package & install

**Package a tarball** (dev box):

```bash
cp -a Audora/bin/Release/net10.0/linux-arm64/publish deploy/pi5/app
tar czf deploy/pi5/audora-pi5.tar.gz --exclude='pi5/audora-pi5.tar.gz' -C deploy pi5
```

**Copy to the Pi and install:**

```bash
scp deploy/pi5/audora-pi5.tar.gz admin@192.168.4.201:~
ssh admin@192.168.4.201
# on the Pi:
tar xzf audora-pi5.tar.gz
cd pi5
sudo ./install-pi5-kiosk.sh      # uses ./app, or pass an explicit path
sudo reboot
```

The first install pulls KDE/KWin, GStreamer, Samba etc. via `apt` (a few minutes).
After reboot the Pi comes up in fullscreen Audora.

## Step 5 — Configure Audora

Once it's running, in the Audora UI set the **default media pool** to:

```
/srv/audora/music
```

That points the library at the network share, so anything dropped over the network
is scanned and playable. (One-time; stored in the Pi's database.)

---

## The network music share

The installer serves `/srv/audora/music` as an **open guest** Samba share named
**Music** (no login, Lakka-style), and sets the hostname to `audora`:

- **Windows** — Explorer → Network → `AUDORA`, or type `\\audora\Music`
- **macOS / Linux** — `smb://audora.local/Music` (via avahi/mDNS)

Files dropped here are owned by the kiosk user, so Audora reads them immediately.

> The share is wide open on the LAN. Anyone on the network can read/write/delete.
> Lock it down in `smb.conf` if needed. Windows auto-discovery needs `wsdd`, which
> isn't in Debian Trixie — you can still open `\\audora\Music` directly.

---

## Updating without re-imaging

The app (`/opt/audora`) and your data (`~/.local/share/Audora`: database, settings)
are separate, so you can ship new builds freely.

**One command** (build + push + restart, data preserved):

```bash
deploy/pi5/update-pi5.sh admin@192.168.4.201
```

It builds `Linux-Pi5-Arm64`, rsyncs to `/opt/audora`, and restarts the kiosk
(`systemctl restart sddm`) — no reboot needed.

**When the installer itself changed** (new apt deps, user groups, or services — e.g. the
Bluetooth bits), `update-pi5.sh` is not enough; it only touches the app + scripts, not
system packages/groups/services. Re-run the installer instead. It needs a published app
staged at `deploy/pi5/app/`, and once staged it deploys that build too — so staging the
latest makes the installer run a full redeploy in one pass.

The quickest way is the all-in-one wrapper, which does all four steps below (build +
stage + upload + install + reboot) in one command:

```bash
deploy/pi5/provision-pi5.sh admin@192.168.4.201
```

Or run the steps individually if you want more control:

```bash
# On the dev box, from the repo root:
# 1) Build the latest arm64 app and stage it where the installer expects it
dotnet publish Audora/Audora.csproj -p:PublishProfile=Linux-Pi5-Arm64
rm -rf deploy/pi5/app && mkdir -p deploy/pi5/app
cp -a Audora/bin/Release/net10.0/linux-arm64/publish/. deploy/pi5/app/

# 2) Copy the deploy folder (installer + staged app + scripts) to the Pi
rsync -az deploy/pi5/ admin@192.168.4.201:/tmp/audora-deploy/

# 3) Run the installer — applies system bits AND deploys the staged latest app
ssh -t admin@192.168.4.201 'cd /tmp/audora-deploy && sudo ./install-pi5-kiosk.sh'

# 4) Reboot so new group membership (e.g. 'bluetooth') takes effect
ssh admin@192.168.4.201 sudo reboot
```

A reboot is only required when **group membership** changed (a session re-login is needed);
for app/script-only changes `update-pi5.sh`'s `systemctl restart sddm` is enough.

To redeploy a single edited script quickly:

```bash
scp deploy/pi5/audora-run admin@192.168.4.201:~/pi5/
ssh admin@192.168.4.201 'sudo install -m 755 ~/pi5/audora-run /usr/local/bin/audora-run && sudo systemctl restart sddm'
```

---

## Reboot, shutdown & volume

There's no desktop UI, so:

**Reboot / shutdown:**

```bash
ssh admin@192.168.4.201 sudo reboot      # restart
ssh admin@192.168.4.201 sudo poweroff    # shut down
```

The Pi 5's **power button**: short press = clean shutdown; press again = power on;
long press (~10 s) = hard cut (avoid — risks SD corruption). The button can't reboot.

**Volume** (system/PipeWire sink, separate from Audora's own volume) — set live:

```bash
ssh admin@192.168.4.201 'sudo -u audora XDG_RUNTIME_DIR=/run/user/$(id -u audora) pactl set-sink-volume @DEFAULT_SINK@ 100%'
```

`audora-run` already forces the HDMI sink to unmuted/100% on every launch. For more
than unity gain, PipeWire accepts up to ~150% (may distort). Also check the
display/TV/receiver's own volume — HDMI is at its mercy. Day-to-day there's no need for
SSH — see the in-app **Audio Output** section below.

---

## Audio output & Bluetooth (in-app)

The hidden system menu (tap the top-left hot corner) has an **Audio Output** section below
Resolution. It lists every system output (HDMI, USB DAC, Bluetooth), switches the default on
tap — playback follows immediately because Audora's `autoaudiosink` tracks the default sink —
and has a **master volume slider** for the selected device (this is the system/PipeWire sink
volume, the same one the SSH command above sets; it's separate from and multiplies with
Audora's own in-app volume).

**Bluetooth speakers:** tap the Bluetooth icon in that section to scan, then tap a discovered
device to pair + connect. Once connected it appears as a selectable output. Under the hood this
shells out to `pactl` (outputs/volume) and `bluetoothctl` (scan/pair/connect).

Installer requirements (all handled by `install-pi5-kiosk.sh`):

- **`bluez`** — provides `bluetoothctl`.
- **`libspa-0.2-bluetooth`** — PipeWire's BlueZ plugin; **required** or a paired speaker never
  appears as a PipeWire sink (it'll connect but produce no selectable output).
- The `audora` user is in the **`bluetooth`** group (so `bluetoothctl` needs no sudo), and
  **`bluetooth.service`** is enabled.

On an already-deployed Pi, re-run the installer, or apply manually then re-login the kiosk
session so the new group membership takes effect:

```bash
sudo apt install -y bluez libspa-0.2-bluetooth
sudo usermod -aG bluetooth audora
sudo systemctl enable --now bluetooth
sudo systemctl restart sddm
```

---

## Making a golden image

Once everything works, clone the card to a reusable image:

1. **Shut down** the Pi and move the card to the dev box's reader. Find its device
   with `lsblk` (e.g. `/dev/sdX`) — **double-check this; the next step is destructive
   to read but you must target the right device.**
2. **Clone + compress** (read-only on the card):
   ```bash
   sudo dd if=/dev/sdX bs=4M status=progress | zstd -T0 -o audora-pi5.img.zst
   ```
3. **Restore to a new card:**
   ```bash
   zstd -dc audora-pi5.img.zst | sudo dd of=/dev/sdY bs=4M conv=fsync status=progress
   ```

> Pi OS root is **ext4**, so you can optionally run `pishrink.sh` on a raw `.img`
> to shrink the rootfs and re-enable first-boot auto-expand before compressing —
> handy if you want a small image that fits any card size.

---

## How it works

| Piece                             | Role                                                                                                                                                                                |
|-----------------------------------|-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Linux-Pi5-Arm64` publish profile | self-contained `linux-arm64` build (no .NET on the Pi)                                                                                                                              |
| `--kiosk` / `AUDORA_KIOSK=1`      | Audora opens borderless fullscreen, and drops blurred shadows for flat panel borders (`App.axaml.cs`) — see [shadows note](#shadows--rendering)                                     |
| `AUDORA_RENDER`                   | Optional X11 backend override: `glx` / `egl` / `software`. Unset = the default `[glx, egl, software]` fallback chain. Set in `audora-run` if a machine needs pinning (`Program.cs`) |
| `install-pi5-kiosk.sh`            | apt deps, creates `audora` user, deploys app, wires share + autologin                                                                                                               |
| `audora-kiosk.desktop`            | the Wayland session SDDM logs into (`/usr/share/wayland-sessions/`)                                                                                                                 |
| `audora-session`                  | `kwin_wayland --xwayland --exit-with-session=audora-run` (KWin hosts only Audora)                                                                                                   |
| `audora-run`                      | seeds config, sets `DISPLAY` from Xwayland's socket, forces HDMI 100%, runs Audora, relaunches on crash                                                                             |
| `sddm-autologin.conf`             | autologin straight into the kiosk session                                                                                                                                           |
| `kdeglobals`                      | seeds the KDE accent colour so Audora's accent matches without Plasma                                                                                                               |
| `smb.conf`                        | the open-guest Samba `Music` share                                                                                                                                                  |

**The display chain (the fiddly bit):** Avalonia only has an X11 backend, so under a
Wayland compositor it needs Xwayland. KWin must be told to start it (`--xwayland`)
and does **not** export `DISPLAY` to the session command — so `audora-run` waits for
KWin's `/tmp/.X11-unix/X*` socket and exports `DISPLAY` itself before launching.

### Shadows & rendering

The Pi's V3D GPU (under Xwayland) can't render Skia's `BoxShadow` blur on a GL backend —
EGL draws shadows as hard black rectangles, GLX isn't viable here, and software rendering
is correct but too slow. So **kiosk mode drops blurred shadows in favour of flat panel
borders** (`App.axaml.cs` empties `AudoraDialogShadow`; desktop keeps the blur via GLX).
The Pi runs the default GL chain, which lands on EGL — fast, and with no shadows to
mis-render there are no black rectangles. The startup line `[Audora] X11 rendering mode: …`
in `kiosk.log` shows the active backend. If a future Mesa/OS upgrade makes GLX work on the
Pi, set `AUDORA_RENDER=glx` in `audora-run` to test whether real blur comes back with it.

---

## Collecting logs & diagnostics

When something misbehaves (a crash, or audio that stops until reboot), grab a full
diagnostic bundle **before rebooting** — a reboot wipes the volatile systemd journal,
truncates `kiosk.log`, and clears a wedged audio pipeline you'd want captured live.

**From your dev box — one command:**

```bash
deploy/pi5/collect-logs.sh admin@192.168.4.201
```

It pushes the collector to the Pi, runs it (prompts for the sudo password), and downloads
a tarball to `./pi-logs/`. Unpack with `tar xzf pi-logs/audora-logs-*.tar.gz`.

**On the Pi directly** (e.g. over SSH, or for the future in-app "submit logs" flow):

```bash
sudo audora-collect-logs        # writes /tmp/audora-logs-<host>-<timestamp>.tar.gz
```

**What's in the bundle and why it matters:**
| File | What it tells you |
|---|---|
| `logs/audora-*.log` | the app's own rolling Serilog logs (daily, kept 7 days) — survive a crash/relaunch; the
`PCM bridge diag` line ticks ~1×/s while audio flows, so a gap = the audio pipeline wedged |
| `kiosk.log` | the app's stdout/stderr for the current session — native GStreamer faults print here, not to Serilog (
truncated each session, so it only has the crash if you grab it before reboot) |
| `journal-thisboot.txt` / `journal-prevboot.txt` | the systemd journal; the *previous* boot is only present if the
journal is persistent (see below) |
| `coredumps.txt` | native crash post-mortems, if `systemd-coredump` is installed |
| `pw-sinks.txt` / `pw-inputs.txt` | live PipeWire state — a **`Corked`** stream or **`SUSPENDED`** sink is the
fingerprint of the "plays but silent" wedge |
| `threads.txt` / `gdb-backtrace.txt` | a live thread snapshot (and full backtraces if `gdb` is installed) of the
running app — pinpoints a deadlock |
| `system.txt` | host/kernel/`aplay -l` snapshot |

The bundle deliberately **omits `appsettings.json`** (it can hold API keys / credentials).

**To make hard native crashes diagnosable** (so the backtrace survives a reboot), enable
persistent journald + coredumps once on the Pi:

```bash
sudo mkdir -p /var/log/journal
sudo sed -i 's/^#\?Storage=.*/Storage=persistent/' /etc/systemd/journald.conf
sudo apt-get install -y systemd-coredump gdb
sudo systemctl restart systemd-journald
```

> **Future:** the plan is to add an in-app "Submit logs" action to Audora that bundles
> these same files and emails them out, so a non-technical kiosk user can report a problem
> without touching SSH. `audora-collect-logs` is the building block for that.

---

## Troubleshooting

**Primary log:** `audora-run` writes each session to
`/home/audora/.local/share/Audora/kiosk.log` (truncated per session). For a full bundle
(this plus the rolling app logs, journal, audio state and thread dumps), use
`audora-collect-logs` — see [Collecting logs & diagnostics](#collecting-logs--diagnostics).
Read the session log directly with:

```bash
sudo cat /home/audora/.local/share/Audora/kiosk.log
```

| Symptom                                                          | Cause / Fix                                                                                                                                                                                                                                                                       |
|------------------------------------------------------------------|-----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Black screen + mouse cursor, no Audora                           | Audora crash-looping — read `kiosk.log`                                                                                                                                                                                                                                           |
| Panel/dialog shadows show as hard black rectangles               | A GL backend that can't render Skia blur is active. Kiosk already drops blur for flat borders; if you see this, something is forcing shadows on — check `AUDORA_RENDER` and the `[Audora] X11 rendering mode` line in `kiosk.log`. See [Shadows & rendering](#shadows--rendering) |
| `XOpenDisplay failed` in kiosk.log, `DISPLAY=unset`              | KWin not starting Xwayland or not exporting DISPLAY. Ensure `audora-session` has `--xwayland` and the `xwayland` package is installed; `audora-run` detects the socket                                                                                                            |
| Session dies instantly, `sddm-helper exited with 1`              | Missing `~/.local/share/sddm/` dir (SDDM can't open its session log) — the installer now creates it                                                                                                                                                                               |
| `wayland-session.log` shows "This installer must be run as root" | `/usr/local/bin/audora-session` got overwritten with the installer — reinstall the real `audora-session`                                                                                                                                                                          |
| `Package 'wsdd' has no installation candidate`                   | wsdd isn't in Debian Trixie — installer makes it best-effort; ignore                                                                                                                                                                                                              |
| `sudo: unable to resolve host audora`                            | hostname not in `/etc/hosts` — installer adds `127.0.1.1 audora`                                                                                                                                                                                                                  |
| Audio too quiet                                                  | system sink below 100% — see [volume](#reboot-shutdown--volume); check TV/receiver too                                                                                                                                                                                            |
| No soundcards (`aplay -l`)                                       | You're on the wrong OS/kernel — must be Raspberry Pi OS (vendor kernel)                                                                                                                                                                                                           |
| Inspect the session                                              | `systemctl status sddm`, `journalctl -b -u sddm`, `pgrep -af kwin_wayland`, `wpctl status` (as the `audora` user with `XDG_RUNTIME_DIR=/run/user/$(id -u audora)`)                                                                                                                |

---

## File reference

```
deploy/pi5/
  install-pi5-kiosk.sh   root installer (apt deps, user, app, share, autologin)
  provision-pi5.sh       all-in-one: build + stage + upload + run installer + reboot
  update-pi5.sh          build + rsync a new app build to a running Pi (no re-image)
  collect-logs.sh        dev-box helper: run the collector on a Pi and download the bundle
  audora-collect-logs    on-Pi diagnostics collector (-> /tmp/audora-logs-*.tar.gz)
  audora-session         Wayland session: kwin_wayland --xwayland --exit-with-session
  audora-run             launch wrapper: DISPLAY/audio/config + crash-relaunch loop
  audora-kiosk.desktop   SDDM Wayland session entry
  sddm-autologin.conf    SDDM autologin drop-in (/etc/sddm.conf.d/)
  kdeglobals             seeds the KDE accent colour
  smb.conf               open-guest Samba Music share
  RASPBERRY-PI.md        this guide
  app/                   (gitignored) the published app, staged for packaging
```
