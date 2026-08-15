#!/usr/bin/env bash
#
# Shared product-version lookup for the build scripts, so every distributable is named — and reports —
# the same version as the assemblies inside it. Sourced (not executed) by build-dmg.sh /
# build-appimage.sh / build-flatpak.sh / build-zip.sh.
#
# The single source of truth is <Version> in the repo-root Directory.Build.props: the one line that
# stamps AssemblyVersion/FileVersion/InformationalVersion on every Aurena assembly. Bumping it must be
# enough to cut a release, so the packaging scripts read it rather than keeping their own copy — the
# failure mode we had was macOS/Info.plist holding a second "source of truth" that nobody bumped, so
# the 1.1.0 binaries shipped in a flatpak/AppImage/zip named 1.0.0. Info.plist is now a consumer too:
# the csproj substitutes @VERSION@ into it when it builds the .app bundle.

# read_version: echo the product version, e.g. 1.1.0. Reads $REPO_ROOT, which every build script sets
# before sourcing this (same contract as reveal.sh). Fails loudly rather than defaulting — a build
# silently labelled 0.0.0 is worse than a build that stops and tells you the props file changed shape.
read_version() {
    local props="${REPO_ROOT:?REPO_ROOT must be set before calling read_version}/Directory.Build.props" version
    version="$(sed -n 's:.*<Version>\([^<]*\)</Version>.*:\1:p' "$props" | head -n1)"
    if [[ -z "$version" ]]; then
        printf '\033[1;31mERROR:\033[0m no <Version> element found in %s\n' "$props" >&2
        return 1
    fi
    printf '%s\n' "$version"
}
