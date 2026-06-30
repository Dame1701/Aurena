#!/usr/bin/env bash
#
# Shared file-manager reveal for the build scripts, so "show me the output" behaves identically on
# every host and lives in one place. Sourced (not executed) by build-dmg.sh / build-appimage.sh /
# build-zip.sh / build-all.sh.
#
# Both helpers honour OPEN_DIR (default 1; set 0 to skip — headless CI, or when build-all.sh drives a
# sub-script and reveals dist/builds once itself). Reveal is always best-effort: a missing or odd file
# manager must never fail a build, hence the trailing `|| true`.

# reveal_file <path>: open the containing folder with the file selected, where the platform supports it.
reveal_file() {
    [[ "${OPEN_DIR:-1}" == "0" ]] && return 0
    local f="$1"
    case "$(uname -s)" in
        Darwin)
            open -R "$f" >/dev/null 2>&1 || true ;;
        MINGW* | MSYS* | CYGWIN*)
            if command -v cygpath >/dev/null; then
                explorer.exe "/select,$(cygpath -w "$f")" >/dev/null 2>&1 || true
            else
                explorer.exe "$(dirname "$f")" >/dev/null 2>&1 || true
            fi ;;
        *)  # Linux: Dolphin can select the file; otherwise just open the folder.
            if command -v dolphin >/dev/null; then
                dolphin --select "$f" >/dev/null 2>&1 &
            else
                xdg-open "$(dirname "$f")" >/dev/null 2>&1 || true
            fi ;;
    esac
}

# reveal_dir <path>: open a folder (no per-file selection). Used when several artifacts are collected.
reveal_dir() {
    [[ "${OPEN_DIR:-1}" == "0" ]] && return 0
    local d="$1"
    case "$(uname -s)" in
        Darwin)
            open "$d" >/dev/null 2>&1 || true ;;
        MINGW* | MSYS* | CYGWIN*)
            if command -v cygpath >/dev/null; then
                explorer.exe "$(cygpath -w "$d")" >/dev/null 2>&1 || true
            else
                explorer.exe "$d" >/dev/null 2>&1 || true
            fi ;;
        *)
            xdg-open "$d" >/dev/null 2>&1 || true ;;
    esac
}
