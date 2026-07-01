# Aurena Pi 5 downloadable image (pi-gen)

Builds the **publicly downloadable** Aurena Pi 5 kiosk SD-card image reproducibly
with [pi-gen](https://github.com/RPi-Distro/pi-gen) — the Raspberry Pi project's
own image builder (the same tool behind Lakka / RetroPie / DietPi images). Flash
the result with Raspberry Pi Imager and it boots straight into fullscreen Aurena
with an empty library; add music over the `\\aurena\Music` network share.

This replaces card-cloning for any shared/distributed image — a clone leaks the
master's secrets (Wi-Fi PSK, SSH host keys, `appsettings.json`). See the full
rationale and phase plan in
`.claude/memory/pi-gen-image-release-plan.md`.

**End users flashing a released image** want [`FLASHING.md`](FLASHING.md), not this
file — that's the non-technical download-and-flash guide. This README is for
*building* the image.

## Layout

```
deploy/pi5/image/
  pi-gen/            git submodule, pinned to the `arm64` branch (64-bit, RELEASE=trixie)
  config             our pi-gen config (IMG_NAME, RELEASE=trixie, hostname, first-run policy)
  stage-aurena/      OUR appliance stage (source of truth) — synced into pi-gen/ at build time
    prerun.sh        seeds the rootfs from the previous (Lite) stage
    EXPORT_IMAGE     marks this as the image-exporting stage
    00-aurena-install/
      00-packages      apt deps (with recommends)
      00-packages-nr   apt deps installed --no-install-recommends (samba, minus the AD-DC bloat)
      01-run.sh        ports install-pi5-kiosk.sh into the chroot (user, app, services, HDMI)
  build-image.sh     wrapper: publish+stage the app, strip secrets, sync stage in, run pi-gen
```

`stage-aurena/` is kept here (version-controlled); `build-image.sh` rsyncs it into
the pi-gen submodule before building, because `build-docker.sh` only mounts the
pi-gen directory into the build container.

## Build

Prereqs: **Docker**, and host **binfmt** registered for arm64 emulation.

```bash
# one-time: initialise the pinned pi-gen submodule
git submodule update --init deploy/pi5/image/pi-gen

# one-time (if the build fails early with an exec-format / qemu error):
docker run --privileged --rm tonistiigi/binfmt --install arm64

# build
deploy/pi5/image/build-image.sh
```

Output lands in `deploy/pi5/image/pi-gen/deploy/` (an `.img`/`.img.zip` plus a
`.sha256`). A cold local build on x86 is slow (~70 min — it debootstraps a Trixie
arm64 rootfs under emulation) and needs several GB of free disk.

## Continuous integration

`.github/workflows/pi5-image.yml` builds the image on a **native arm64** hosted
runner (`ubuntu-24.04-arm`), so pi-gen runs without emulation — a cold build is
~10-15 min instead of ~70. It's not a per-push build (the image is a release
artifact): trigger it manually via **workflow_dispatch**, or push a **`pi5-v*`**
tag to build and attach the image to a GitHub Release. The `.img` + a
`SHA256SUMS.txt` are always uploaded as a workflow artifact. arm64 hosted runners
are free for public repos; a private repo needs a paid plan or a self-hosted
arm64 runner.

## Status

Phases 1-3 done: scaffold + full appliance install + first-run seeding/hardening
(open Samba trimmed to a file share, secrets stripped from the shipped
appsettings, default media pool pre-seeded). Phase 4 (this arm64 CI workflow) in.
Next: Phase 5 — validate on real hardware and write the user flashing guide. See
`.claude/memory/pi-gen-image-release-plan.md`.
