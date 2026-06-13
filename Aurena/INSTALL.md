# Aurena CD Ripper — Installation Requirements

## Linux (primary platform)

### Ubuntu / Debian / Linux Mint

```bash
sudo apt update
sudo apt install \
    gstreamer1.0-plugins-base \
    gstreamer1.0-plugins-good \
    gstreamer1.0-plugins-ugly \
    gstreamer1.0-plugins-bad \
    gstreamer1.0-tools \
    libcdparanoia0 \
    cdparanoia
```

**KDE Plasma / Dolphin users** — also install:

```bash
sudo apt install kio-audiocd
```

> Without `kio-audiocd`, the cdparanoia GStreamer element may not be able to access the
> drive correctly on KDE systems, even if the other packages are present.

### Fedora / RHEL / Rocky

```bash
sudo dnf install \
    gstreamer1-plugins-base \
    gstreamer1-plugins-good \
    gstreamer1-plugins-ugly \
    gstreamer1-plugins-bad-free \
    cdparanoia-libs \
    cdparanoia
```

KDE users:

```bash
sudo dnf install kio-extras
```

### openSUSE

```bash
sudo zypper install \
    gstreamer-plugins-base \
    gstreamer-plugins-good \
    gstreamer-plugins-ugly \
    gstreamer-plugins-bad \
    libcdparanoia0 \
    cdparanoia
```

KDE users:

```bash
sudo zypper install kio-extras
```

---

## Acoustic Fingerprinting (AcoustID / MusicBrainz)

The Album plugin identifies tracks by acoustic fingerprint. It shells out to the `fpcalc`
command-line tool (part of Chromaprint), so the `fpcalc` binary must be on your `PATH`.

### Ubuntu / Debian / Linux Mint

```bash
sudo apt install libchromaprint-tools
```

### Fedora / RHEL / Rocky

```bash
sudo dnf install chromaprint-tools
```

### openSUSE

Install your distribution's Chromaprint command-line tools package (the one that provides
`fpcalc`). Verify with:

```bash
fpcalc -version
```

> Without `fpcalc` on the `PATH`, fingerprinting will fail at runtime.
> You will also need an AcoustID API key (free, register at https://acoustid.org) which
> is entered in the application's AcoustID settings.

---

## Optional: AAC VBR encoding (fdkaacenc)

AAC VBR mode requires the `fdkaacenc` GStreamer element, which wraps the Fraunhofer FDK AAC
library. Due to patent licensing, this is not always included in the default packages above.
If it is not available, AAC encoding falls back to CBR-only mode and the VBR option will be
disabled in the UI.

### Ubuntu / Debian / Linux Mint

Ubuntu's official `gstreamer1.0-plugins-bad` package is not compiled with FDK AAC support,
even if `libfdk-aac2` is installed. **fdkaacenc is not practically available on Ubuntu without
building GStreamer from source.** AAC encoding will work in CBR mode via `avenc_aac`
(`gstreamer1.0-libav`, already installed above), and VBR will simply remain disabled in the UI.

### Fedora / RHEL / Rocky

`fdkaacenc` is not included in the free variant. Enable RPM Fusion non-free first:

```bash
sudo dnf install \
    https://mirrors.rpmfusion.org/nonfree/fedora/rpmfusion-nonfree-release-$(rpm -E %fedora).noarch.rpm
sudo dnf install gstreamer1-plugins-bad-nonfree
```

### openSUSE

`fdkaacenc` is available via the Packman repository:

```bash
sudo zypper addrepo -cfp 90 https://ftp.gwdg.de/pub/linux/misc/packman/suse/openSUSE_Tumbleweed/ Packman
sudo zypper refresh
sudo zypper install --from Packman gstreamer-plugins-bad
```

### Verifying

```bash
gst-inspect-1.0 fdkaacenc
```

If this returns `No such element or plugin`, fdkaacenc is not available on your system and
AAC VBR will remain disabled in the UI.

---

## Device permissions

Your user account must have read access to the CD drive. If you get a permission error,
add yourself to the `cdrom` (or `optical`) group and log out and back in:

```bash
sudo usermod -aG cdrom $USER
# log out and back in, then verify:
groups | grep cdrom
```

On some systems the device is `/dev/sr0` rather than `/dev/cdrom`. The ripper tries both
automatically.

---

## Verifying GStreamer can see the CD element

```bash
gst-inspect-1.0 cdparanoiasrc
```

If this returns `No such element or plugin`, the `gstreamer1.0-plugins-base` package (or
`kio-audiocd` on KDE) is not installed correctly.

---

## Troubleshooting

### `gstwebrtc-1.0-0.dll not found` (or similar GStreamer plugin errors)

This means the GStreamer WebRTC plugin is missing. It is provided by `gstreamer1.0-plugins-bad`:

```bash
# Ubuntu / Debian / Linux Mint
sudo apt install gstreamer1.0-plugins-bad

# Fedora / RHEL / Rocky
sudo dnf install gstreamer1-plugins-bad-free

# openSUSE
sudo zypper install gstreamer-plugins-bad
```

---

## Windows / macOS

Not yet supported. The ripper currently uses Linux `ioctl` calls to read the disc table
of contents. Cross-platform support is planned for a future release.
