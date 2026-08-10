#!/usr/bin/env bash
# Regenerates the AlbumContext EF compiled model.
#
# Two AlbumContext-specific EF generator bugs are patched here (see native_aot_roadmap memory):
#   1. CS0118 — the entity type Album.Plugin.Data.Models.Album shares its simple
#      name with the top-level `Album` namespace. That namespace is always in scope
#      and shadows the using-imported type, so EF's emitted `typeof(Album)` won't
#      compile. EF has no option to fully-qualify, so we sed it to global:: form.
#   2. CS0019 — EF generates its own default List<string> comparer (it ignores the
#      one in AlbumEntityConfiguration) and emits it with an operator-precedence bug:
#      `a ?? new List<string>().SequenceEqual(...)` parses as List<string> ?? bool.
#      We sed the missing parens back in.
#
# Re-run this whenever AlbumContext's model/entities/converters change.
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$REPO_ROOT"

EfTooling=true dotnet ef dbcontext optimize \
    --project Plugins/Feature/Album.Plugin \
    --context AlbumContext \
    --output-dir CompiledModels \
    --namespace Album.Plugin.CompiledModels

GEN_DIR="Plugins/Feature/Album.Plugin/CompiledModels"
sed -i 's/typeof(Album)/typeof(global::Album.Plugin.Data.Models.Album)/g' \
    "$GEN_DIR/AlbumEntityType.cs" \
    "$GEN_DIR/AlbumTrackEntityType.cs"
sed -i 's/=> a ?? new List<string>()\.SequenceEqual(/=> (a ?? new List<string>()).SequenceEqual(/' \
    "$GEN_DIR/AlbumEntityType.cs"

echo "AlbumContext compiled model regenerated and CS0118 + CS0019 fixups applied."
