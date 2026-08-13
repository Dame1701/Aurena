#!/usr/bin/env bash
# Usage: ./add-migration.sh <MigrationName>
# Adds a migration to every EF context in the solution.
# Run from the solution root.
#
# Uses EfTooling=true so each context's design-time build makes the shared Core/Infrastructure
# (and NuGet) deps copy-local — plugins are normally slim (Private=false / CopyLocalLockFileAssemblies=false).
# That lets every context build with its OWN project as the EF startup, so there's no copying plugin
# DLLs into the host bin, and the Aurena build (AurenaContext's migrations assembly) skips the Angular
# ng build (guarded by EfTooling in Aurena.Web.csproj). See the EfTooling switch in
# Plugins/Directory.Build.{props,targets} and Playlists.Plugin.csproj.

set -euo pipefail

if [ $# -eq 0 ]; then
    echo "Usage: $0 <MigrationName>"
    exit 1
fi

MIGRATION_NAME="$1"
export EfTooling=true

CONFIG="${CONFIG:-Debug}"
TFM="${TFM:-net10.0}"
HOST_BIN="Aurena/bin/$CONFIG/$TFM"

is_empty_migration() {
    local file="$1"
    # Empty if Up() and Down() contain no migrationBuilder calls
    ! grep -q "migrationBuilder\." "$file"
}

# The EfTooling build copies only a subset of Avalonia (and other shared) assemblies into a plugin's
# design-time output. EF's ContainsForeignMigrations reflects over every type in the migrations
# assembly and reads its Namespace, which forces the enclosing type's assembly to load — so a plugin
# whose types derive from Avalonia throws FileNotFoundException (Avalonia.Controls/Base) during
# scaffold. Top the plugin bin up with whatever the fully-resolved host bin already has.
#
# The host bin isn't always flat: a RID-specific restore/publish (e.g. after a self-contained
# DMG build) nests framework-dependent managed assemblies under RID subfolders like osx-arm64/
# or win-x64/, leaving the bin root missing DLLs a plugin still needs at design time. (This is
# how Podcast, which excludes the runtime asset of Configuration.Abstractions, lost its top-up.)
# So we search the bin root first and then any RID subfolders, root winning when both hold a DLL
# — the current-platform RID is tried ahead of foreign ones so a stray native win/linux DLL is
# only ever a last resort (managed framework assemblies are RID-identical, so this rarely matters).
host_bin_search_dirs() {
    echo "$HOST_BIN"
    # Prefer the RID matching this machine, then whatever else the host was restored for.
    local uname_s uname_m preferred=""
    uname_s=$(uname -s); uname_m=$(uname -m)
    case "$uname_s" in
        Darwin) case "$uname_m" in arm64) preferred="osx-arm64" ;; x86_64) preferred="osx-x64" ;; esac ;;
        Linux)  case "$uname_m" in aarch64|arm64) preferred="linux-arm64" ;; x86_64) preferred="linux-x64" ;; esac ;;
    esac
    [ -n "$preferred" ] && [ -d "$HOST_BIN/$preferred" ] && echo "$HOST_BIN/$preferred"
    local d
    for d in "$HOST_BIN"/*/; do
        [ -d "$d" ] || continue
        d="${d%/}"
        [ "$d" = "$HOST_BIN/$preferred" ] && continue        # already emitted
        # Only real RID folders — never tool-output dirs like BuildHost-net472, whose net472
        # framework assemblies would poison a net10 plugin bin. Match osx-/win-/linux- + arch.
        case "$(basename "$d")" in
            osx-*|win-*|linux-*) ;;
            *) continue ;;
        esac
        [ -n "$(find "$d" -maxdepth 1 -name '*.dll' -print -quit)" ] && echo "$d"
    done
}

stage_design_time_deps() {
    local dst="$1"
    [ -d "$HOST_BIN" ] || return 0
    mkdir -p "$dst"
    local count=0 src
    while IFS= read -r src; do
        for f in "$src"/*.dll; do
            [ -e "$f" ] || continue
            local name
            name=$(basename "$f")
            if [ ! -f "$dst/$name" ]; then
                cp "$f" "$dst/"
                count=$((count + 1))
            fi
        done
    done < <(host_bin_search_dirs)
    if [ "$count" -gt 0 ]; then
        echo "    staged $count design-time dep(s) from host bin"
    fi
}

# Pull the --project value out of the ef args so we can locate its design-time output dir.
project_dir_from_args() {
    local prev=""
    for a in "$@"; do
        if [ "$prev" = "--project" ]; then
            case "$a" in
                *.csproj) dirname "$a" ;;
                *) echo "$a" ;;
            esac
            return
        fi
        prev="$a"
    done
}

run_migration() {
    local label="$1"
    local migrations_dir="$2"
    shift 2
    echo "==> $label..."

    # No --startup-project: it defaults to --project, and EfTooling makes that project's deps
    # resolvable at design time. The host (Aurena) has a fully-resolved bin, so EF can build +
    # scaffold it in one shot. Plugins ship slim, so we build them explicitly and top their bin
    # up from the host bin (see stage_design_time_deps) BEFORE scaffolding — EF reflects over the
    # whole assembly and would otherwise fail to load Avalonia. EF's own (incremental, no-op)
    # build during `migrations add` leaves those staged DLLs in place.
    local project_dir
    project_dir=$(project_dir_from_args "$@")

    if [ -n "$project_dir" ] && [ "$project_dir" != "Aurena" ]; then
        if ! dotnet build "$project_dir" -c "$CONFIG" 2>&1; then
            echo "    FAILED (build)"
            FAILED=1
            return
        fi
        stage_design_time_deps "$project_dir/bin/$CONFIG/$TFM"
    fi

    if ! dotnet ef migrations add "$MIGRATION_NAME" "$@" 2>&1; then
        echo "    FAILED (see above)"
        FAILED=1
        return
    fi

    local migration_file
    migration_file=$(find "$migrations_dir" -maxdepth 1 -name "*_${MIGRATION_NAME}.cs" ! -name "*.Designer.cs" | head -1)

    if [ -n "$migration_file" ] && is_empty_migration "$migration_file"; then
        # Delete the files directly rather than `dotnet ef migrations remove`: the freshly-added
        # migration is on disk but not yet in the compiled assembly, so a --no-build remove would
        # target the WRONG (previous) migration. An empty migration made no model change, so the
        # snapshot is already correct — only the migration files need to go.
        echo "    empty — removing"
        rm -f "$migration_file" "${migration_file%.cs}.Designer.cs"
    else
        echo "    OK"
    fi
}

FAILED=0

run_migration "AurenaContext" "Aurena.Infrastructure/Data/Migrations" \
    --project Aurena.Infrastructure/Aurena.Infrastructure.csproj \
    --context AurenaContext \
    --output-dir Data/Migrations

run_migration "PlaylistContext" "Plugins/Core/Playlists.Plugin/Data/Migrations" \
    --project Plugins/Core/Playlists.Plugin \
    --context PlaylistContext \
    --output-dir Data/Migrations

run_migration "AlbumContext" "Plugins/Feature/Album.Plugin/Data/Migrations" \
    --project Plugins/Feature/Album.Plugin \
    --context AlbumContext \
    --output-dir Data/Migrations

run_migration "JukeboxContext" "Plugins/Feature/Jukebox.Plugin/Data/Migrations" \
    --project Plugins/Feature/Jukebox.Plugin \
    --context JukeboxContext \
    --output-dir Data/Migrations

run_migration "EncodingProfileContext" "Plugins/Feature/AudioTransformation.Plugin/Data/Migrations" \
    --project Plugins/Feature/AudioTransformation.Plugin \
    --context EncodingProfileContext \
    --output-dir Data/Migrations

run_migration "RetroContext" "Plugins/Feature/RetroFormats.Plugin/Data/Migrations" \
    --project Plugins/Feature/RetroFormats.Plugin \
    --context RetroContext \
    --output-dir Data/Migrations

run_migration "PodcastContext" "Plugins/Feature/Podcast.Plugin/Data/Migrations" \
    --project Plugins/Feature/Podcast.Plugin \
    --context PodcastContext \
    --output-dir Data/Migrations

run_migration "ScrobbleContext" "Plugins/Feature/Scrobbling.Plugin/Data/Migrations" \
    --project Plugins/Feature/Scrobbling.Plugin \
    --context ScrobbleContext \
    --output-dir Data/Migrations

if [ $FAILED -ne 0 ]; then
    echo ""
    echo "One or more migrations failed."
    exit 1
fi

echo ""
echo "All migrations added: $MIGRATION_NAME"
