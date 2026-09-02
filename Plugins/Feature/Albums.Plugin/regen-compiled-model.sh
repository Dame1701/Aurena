#!/usr/bin/env bash
# Regenerates the AlbumContext EF compiled model.
#
# Re-run this whenever AlbumContext's model/entities/converters change — EF10 auto-discovers the
# compiled model and it is authoritative even in tests, so a column added without a regen is invisible
# at runtime.
#
# This used to sed two EF-generator bugs back out of the output; both are gone and the fixups with them:
#   - CS0118, where the entity type Album shared its simple name with a top-level `Album` namespace that
#     shadowed the using-imported type. The namespace is now `Albums.Plugin`, so `typeof(Album)` resolves
#     and the generated file compiles as emitted.
#   - CS0019, from EF emitting its own default List<string> comparer with an operator-precedence bug.
#     The model no longer has a List<string> property, so nothing generates that comparer.
# If either reappears after an EF upgrade, the fixups are in this file's git history.
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
cd "$REPO_ROOT"

EfTooling=true dotnet ef dbcontext optimize \
    --project Plugins/Feature/Albums.Plugin \
    --context AlbumContext \
    --output-dir CompiledModels \
    --namespace Albums.Plugin.CompiledModels

echo "AlbumContext compiled model regenerated."
