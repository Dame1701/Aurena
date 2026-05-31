#!/usr/bin/env bash
# Usage: ./add-migration.sh <MigrationName>
# Adds a migration to every EF context in the solution.
# Run from the solution root.
#
# Uses EfTooling=true so each context's design-time build makes the shared Core/Infrastructure
# (and NuGet) deps copy-local — plugins are normally slim (Private=false / CopyLocalLockFileAssemblies=false).
# That lets every context build with its OWN project as the EF startup, so there's no copying plugin
# DLLs into the host bin, and the Audora build (AudoraContext's migrations assembly) skips the Angular
# ng build (guarded by EfTooling in Audora.Web.csproj). See the EfTooling switch in
# Plugins/Directory.Build.{props,targets} and Audora.Playlists.csproj.

set -euo pipefail

if [ $# -eq 0 ]; then
    echo "Usage: $0 <MigrationName>"
    exit 1
fi

MIGRATION_NAME="$1"
export EfTooling=true

is_empty_migration() {
    local file="$1"
    # Empty if Up() and Down() contain no migrationBuilder calls
    ! grep -q "migrationBuilder\." "$file"
}

run_migration() {
    local label="$1"
    local migrations_dir="$2"
    shift 2
    echo "==> $label..."
    # No --startup-project: it defaults to --project, and EfTooling makes that project's deps
    # resolvable at design time. No --no-build: EF builds the project (with EfTooling active).
    if ! dotnet ef migrations add "$MIGRATION_NAME" "$@" 2>&1; then
        echo "    FAILED (see above)"
        FAILED=1
        return
    fi

    local migration_file
    migration_file=$(find "$migrations_dir" -maxdepth 1 -name "*_${MIGRATION_NAME}.cs" ! -name "*.Designer.cs" | head -1)

    if [ -n "$migration_file" ] && is_empty_migration "$migration_file"; then
        echo "    empty — removing"
        dotnet ef migrations remove "$@" --no-build --force 2>&1
    else
        echo "    OK"
    fi
}

FAILED=0

run_migration "AudoraContext" "Audora/Migrations" \
    --project Audora/Audora.csproj \
    --context AudoraContext

run_migration "PlaylistContext" "Audora.Playlists/Migrations" \
    --project Audora.Playlists \
    --context PlaylistContext

run_migration "AlbumContext" "Plugins/Album.Plugin/Data/Migrations" \
    --project Plugins/Album.Plugin \
    --context AlbumContext \
    --output-dir Data/Migrations

run_migration "JukeboxContext" "Plugins/Jukebox.Plugin/Data/Migrations" \
    --project Plugins/Jukebox.Plugin \
    --context JukeboxContext \
    --output-dir Data/Migrations

run_migration "EncodingProfileContext" "Plugins/AudioTransformation.Plugin/Data/Migrations" \
    --project Plugins/AudioTransformation.Plugin \
    --context EncodingProfileContext \
    --output-dir Data/Migrations

run_migration "RetroContext" "Plugins/RetroFormats.Plugin/Data/Migrations" \
    --project Plugins/RetroFormats.Plugin \
    --context RetroContext \
    --output-dir Data/Migrations

if [ $FAILED -ne 0 ]; then
    echo ""
    echo "One or more migrations failed."
    exit 1
fi

echo ""
echo "All migrations added: $MIGRATION_NAME"
