#!/usr/bin/env bash
# Usage: ./add-migration.sh <MigrationName>
# Adds a migration to every EF context in the solution.
# Run from the solution root.

set -euo pipefail

if [ $# -eq 0 ]; then
    echo "Usage: $0 <MigrationName>"
    exit 1
fi

MIGRATION_NAME="$1"
STARTUP="Audora/Audora.csproj"
STARTUP_BIN="Audora/bin/Debug/net10.0"

echo "==> Building solution..."
dotnet build "$STARTUP" -q

# Plugins declared with ReferenceOutputAssembly="false" don't land in the startup
# bin root, but the EF tool looks for the DLL there. Copy each fresh build output.
echo "==> Syncing plugin DLLs to startup bin..."
for plugin_dll in Plugins/*/bin/Debug/net10.0/*.dll; do
    dll_name=$(basename "$plugin_dll")
    dest="$STARTUP_BIN/$dll_name"
    if [ ! -f "$dest" ] || [ "$plugin_dll" -nt "$dest" ]; then
        cp "$plugin_dll" "$dest"
        echo "    copied $dll_name"
    fi
done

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
    if ! dotnet ef migrations add "$MIGRATION_NAME" "$@" --no-build 2>&1; then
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
    --startup-project "$STARTUP" \
    --context AudoraContext

run_migration "PlaylistContext" "Audora.Playlists/Migrations" \
    --project Audora.Playlists \
    --startup-project "$STARTUP" \
    --context PlaylistContext

run_migration "AlbumContext" "Plugins/Album.Plugin/Data/Migrations" \
    --project Plugins/Album.Plugin \
    --startup-project "$STARTUP" \
    --context AlbumContext \
    --output-dir Data/Migrations

run_migration "JukeboxContext" "Plugins/Jukebox.Plugin/Data/Migrations" \
    --project Plugins/Jukebox.Plugin \
    --startup-project "$STARTUP" \
    --context JukeboxContext \
    --output-dir Data/Migrations

run_migration "EncodingProfileContext" "Plugins/AudioTransformation.Plugin/Data/Migrations" \
    --project Plugins/AudioTransformation.Plugin \
    --startup-project "$STARTUP" \
    --context EncodingProfileContext \
    --output-dir Data/Migrations

run_migration "RetroContext" "Plugins/RetroFormats.Plugin/Data/Migrations" \
    --project Plugins/RetroFormats.Plugin \
    --startup-project "$STARTUP" \
    --context RetroContext \
    --output-dir Data/Migrations

if [ $FAILED -ne 0 ]; then
    echo ""
    echo "One or more migrations failed."
    exit 1
fi

echo ""
echo "All migrations added: $MIGRATION_NAME"
