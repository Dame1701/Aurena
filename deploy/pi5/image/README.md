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

## Layout

```
deploy/pi5/image/
  pi-gen/            git submodule, pinned to the `arm64` branch (64-bit, RELEASE=trixie)
  config             our pi-gen config (IMG_NAME, RELEASE=trixie, hostname, first-run policy)
  stage-aurena/      OUR appliance stage (source of truth) — synced into pi-gen/ at build time
    prerun.sh        seeds the rootfs from the previous (Lite) stage
    EXPORT_IMAGE     marks this as the image-exporting stage
    00-aurena-base/  Phase 1: a marker step; Phase 2 ports install-pi5-kiosk.sh here
  build-image.sh     wrapper: sync stage in, suppress the intermediate Lite image, run pi-gen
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
`.sha256`). First build is slow (debootstraps a Trixie arm64 rootfs under
emulation) and needs several GB of free disk.

## Status

**Phase 1 (scaffold).** Proves the pipeline: Lite base + a stage-aurena that only
writes `/etc/aurena/image-release`. The real install (packages, kiosk user, app,
services, HDMI) arrives in Phase 2.
