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

Output lands in `deploy/pi5/image/pi-gen/deploy/` as `image_<date>-Aurena-Pi5.zip`
(the `.zip` contains the flashable `.img`). A cold build on x86 is slow (~70 min —
it debootstraps a Trixie arm64 rootfs under emulation) and needs several GB of
free disk. Building on a native arm64 machine is much faster (no emulation), if
you have one.

## Publishing a release

Images are cut occasionally and uploaded **by hand** — there's no CI build (a
native-arm64 build farm isn't worth it for a private repo / infrequent releases).
After `build-image.sh` finishes:

```bash
cd deploy/pi5/image/pi-gen/deploy
sha256sum image_*-Aurena-Pi5.zip > SHA256SUMS.txt
```

Create a **GitHub Release** and attach both the `.zip` and `SHA256SUMS.txt`.
End users follow [`FLASHING.md`](FLASHING.md) (download → verify → flash). Note
most updates don't need a whole new image — see the update paths in
`Aurena.App/RASPBERRY-PI.md` (the app in `/opt/aurena` is separate from user data).

## Status

Phases 1-3 done: scaffold + full appliance install + first-run seeding/hardening
(open Samba trimmed to a file share, secrets stripped from the shipped
appsettings, default media pool pre-seeded). Build + release = local build →
manual Release upload (above). Next: Phase 5 — validate on real hardware. See
`.claude/memory/pi-gen-image-release-plan.md`.
