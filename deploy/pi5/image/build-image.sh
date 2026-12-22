#!/usr/bin/env bash
#
# Build the Aurena Pi 5 kiosk SD-card image with pi-gen (Docker build).
#
#     ./build-image.sh            # fresh build
#     ./build-image.sh --resume   # continue a build that stopped part-way
#     ./build-image.sh --clean    # discard a stopped build, then build fresh
#
# WHY --resume exists: a cold build spends ~1h emulating arm64 on x86 (debootstrap
# + base packages). If it dies part-way — most often a transient QEMU emulation
# crash in a package's post-install (exit 139 / SIGSEGV), not our code — pi-gen has
# already done that expensive work inside the `pigen_work` container. --resume reuses
# it (CONTINUE=1) and picks up where it stopped, so you don't repeat the hour.
#
# Judgement call when a build fails: look at WHERE it died in the log.
#   - Base/emulation hiccup (a stageN package postinst segfault, a network blip):
#     refresh the emulator once, then --resume:
#         docker run --privileged --rm tonistiigi/binfmt:latest --install arm64
#         ./build-image.sh --resume
#     (newer QEMU fixes many emulation segfaults; --resume retries just the failed step.)
#   - You changed stage-aurena / the app and want those changes: the container is a
#     snapshot and won't see them — do a fresh build (--clean discards the old one).
#
# Prereqs: Docker, and host binfmt registered for arm64 emulation (the binfmt line above).
#
set -euo pipefail

MODE=fresh
for arg in "$@"; do
	case "$arg" in
		--resume) MODE=resume ;;
		--clean)  MODE=clean ;;
		-h|--help)
			sed -n '2,20p' "$0" | sed 's/^# \{0,1\}//'
			exit 0 ;;
		*) echo "Unknown option: $arg (use --resume, --clean, or --help)" >&2; exit 2 ;;
	esac
done

IMAGE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PIGEN="$IMAGE_DIR/pi-gen"
CONFIG="$IMAGE_DIR/config"
REPO_ROOT="$(cd "$IMAGE_DIR/../../.." && pwd)"
DEPLOY_PI5="$REPO_ROOT/deploy/pi5"
PUBLISH_DIR="$REPO_ROOT/Aurena.Linux/bin/Release/net10.0/linux-arm64/publish"
STAGE_FILES="$IMAGE_DIR/stage-aurena/00-aurena-install/files"
CONTAINER_NAME=pigen_work

if [ ! -e "$PIGEN/build-docker.sh" ]; then
	echo "pi-gen submodule missing. Initialise it with:" >&2
	echo "    git submodule update --init deploy/pi5/image/pi-gen" >&2
	exit 1
fi

container_exists() { [ -n "$(docker ps -a --filter name="^${CONTAINER_NAME}\$" -q)" ]; }

# Decide what to do about any leftover build container up front, so the intent is
# explicit and we never silently reuse or silently destroy an hour of work.
case "$MODE" in
	resume)
		container_exists || {
			echo "Nothing to resume — no '${CONTAINER_NAME}' container exists. Run a fresh build first." >&2
			exit 1
		}
		echo "==> Resuming the previous build (CONTINUE=1) — reusing everything already built in ${CONTAINER_NAME}."
		echo "    Note: the container is a snapshot; local edits to stage-aurena/the app are NOT picked up on resume."
		;;
	clean)
		if container_exists; then
			echo "==> Discarding previous build container ${CONTAINER_NAME}"
			docker rm -v "${CONTAINER_NAME}" >/dev/null
		fi
		MODE=fresh
		;;
	fresh)
		if container_exists; then
			echo "A previous build container '${CONTAINER_NAME}' already exists." >&2
			echo "  Resume it (keep the ~1h already spent):  $0 --resume" >&2
			echo "  Discard it and rebuild from scratch:     $0 --clean" >&2
			exit 1
		fi
		;;
esac

# pi-gen's build-docker.sh has a host-side precheck (`which qemu-aarch64`) that
# gates the build, even though the pi-gen container ships its own static qemu and
# registers binfmt itself under --privileged. The kernel binfmt handler we rely on
# (registered via `tonistiigi/binfmt --install arm64`, fix-binary flag) leaves no
# binary on the host PATH, so that gate fails. Satisfy it with a local static
# qemu-aarch64 — used ONLY to pass the check; emulation runs via the container.
QEMU_DIR="$IMAGE_DIR/.qemu"
if [ ! -x "$QEMU_DIR/qemu-aarch64" ]; then
	echo "==> Fetching a static qemu-aarch64 shim (satisfies build-docker.sh's host precheck)"
	mkdir -p "$QEMU_DIR"
	cid="$(docker create multiarch/qemu-user-static:latest)"
	docker cp "$cid:/usr/bin/qemu-aarch64-static" "$QEMU_DIR/qemu-aarch64"
	docker rm "$cid" >/dev/null
fi
export PATH="$QEMU_DIR:$PATH"

# A fresh build re-publishes + re-stages the app and syncs stage-aurena into the
# pi-gen tree. A resume skips all of that: the container already baked those inputs
# in when it was created, and (being a snapshot) would ignore changes anyway.
if [ "$MODE" = fresh ]; then
	# Publish the self-contained linux-arm64 app and stage it (plus the kiosk config
	# files, whose single source of truth stays deploy/pi5/) into the stage's files/
	# dir. These are build artifacts (gitignored), regenerated each build.
	echo "==> Publishing linux-arm64 app (Linux-Pi5-Arm64)"
	dotnet publish "$REPO_ROOT/Aurena.Linux/Aurena.Linux.csproj" -p:PublishProfile=Linux-Pi5-Arm64
	if [ ! -x "$PUBLISH_DIR/Aurena" ]; then
		echo "Publish did not produce $PUBLISH_DIR/Aurena" >&2
		exit 1
	fi

	echo "==> Staging app + kiosk config into stage-aurena/00-aurena-install/files"
	rm -rf "$STAGE_FILES/app"
	mkdir -p "$STAGE_FILES/app"
	cp -a "$PUBLISH_DIR/." "$STAGE_FILES/app/"
	for f in aurena-session aurena-run aurena-collect-logs \
	         aurena-power.rules aurena-wifi.rules aurena-kiosk.desktop \
	         kdeglobals kscreenlockerrc sddm-autologin.conf smb.conf; do
		cp "$DEPLOY_PI5/$f" "$STAGE_FILES/$f"
	done

	# Harden the SHIPPED appsettings.json (only the staged copy — the source repo file is
	# untouched). A public image must carry NO baked credentials (the whole point of building
	# with pi-gen instead of cloning): blank every secret-bearing field, and set the turnkey
	# default media-pool root so the appliance boots into a usable library (DefaultMediaPoolSeeder
	# creates the pool on first run). This is a fail-closed allowlist — if a secret field is ever
	# added, add it here too.
	echo "==> Hardening staged appsettings.json (strip secrets, set default media pool)"
	command -v python3 >/dev/null 2>&1 || { echo "python3 required to sanitise appsettings.json" >&2; exit 1; }
	python3 - "$STAGE_FILES/app/appsettings.json" <<'PY'
import json, sys

path = sys.argv[1]
with open(path) as f:
    cfg = json.load(f)

def blank(section, *keys):
    node = cfg.get(section)
    if isinstance(node, dict):
        for k in keys:
            if k in node:
                node[k] = ""

# Secrets that must never ship in a public image.
blank("AudioMuse", "ApiToken")
blank("Subsonic.Plugin", "Username", "Password")
blank("Smtp", "Username", "Password")
acoustid = cfg.get("Album.Plugin", {}).get("AcoustId")
if isinstance(acoustid, dict) and "ApiKey" in acoustid:
    acoustid["ApiKey"] = ""

# Turnkey default media pool = the Samba music share.
cfg.setdefault("MediaPools", {})["DefaultRootPath"] = "/srv/aurena/music"

# Ship dark theme by default — the appliance look. Source ships "System", which resolves to light on
# the minimal KWin kiosk (no full Plasma/portal for reliable system-theme detection).
cfg.setdefault("Theme", {})["Mode"] = "Dark"

with open(path, "w") as f:
    json.dump(cfg, f, indent=2)
    f.write("\n")
PY

	# stage-aurena is version-controlled here in our repo. Sync it INTO the pi-gen
	# tree so it sits inside the Docker build mount (build-docker.sh only mounts the
	# pi-gen directory). The synced copy is a build artifact, never committed.
	echo "==> Syncing stage-aurena into pi-gen tree"
	rsync -a --delete "$IMAGE_DIR/stage-aurena/" "$PIGEN/stage-aurena/"

	# Only our final stage should export an image; suppress the intermediate Lite one.
	touch "$PIGEN/stage2/SKIP_IMAGES"
fi

# Print resume guidance whenever the pi-gen build itself doesn't finish, so the
# operator can judge from the log where it died and pick --resume vs --clean.
resume_hint() {
	echo
	echo "==> The pi-gen build did not complete." >&2
	echo "    Check the log above for WHERE it stopped, then:" >&2
	echo "      transient/emulation failure (e.g. a package postinst exit 139/SIGSEGV):" >&2
	echo "        docker run --privileged --rm tonistiigi/binfmt:latest --install arm64  # refresh QEMU" >&2
	echo "        $0 --resume                                                            # continue where it stopped" >&2
	echo "      you changed stage-aurena/the app, or want a clean slate:" >&2
	echo "        $0 --clean" >&2
}

echo "==> Building image (pi-gen, Docker) with config: $CONFIG  [mode: ${MODE}$([ "$MODE" = fresh ] && echo '' || echo '')]"
cd "$PIGEN"
if [ "$MODE" = resume ]; then
	CONTINUE=1 ./build-docker.sh -c "$CONFIG" || { resume_hint; exit 1; }
else
	./build-docker.sh -c "$CONFIG" || { resume_hint; exit 1; }
fi

echo
echo "==> Build complete. Artefacts in: $PIGEN/deploy/"
ls -lh "$PIGEN/deploy/" 2>/dev/null || true
