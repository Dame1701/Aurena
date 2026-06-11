#!/usr/bin/env bash
# --------------------------------------------------------------
#  Runs the test suite with coverage collection and produces a merged HTML + text
#  report under coverage/. Usage: ./coverage.sh [optional `dotnet test` filter]
#
#  Examples:
#    ./coverage.sh                              # whole solution
#    ./coverage.sh AlbumRepository              # just matching tests
# --------------------------------------------------------------
set -euo pipefail
cd "$(dirname "$0")"

RESULTS_DIR="coverage/raw"
REPORT_DIR="coverage/report"
FILTER="${1:-}"

rm -rf "$RESULTS_DIR" "$REPORT_DIR"
mkdir -p "$RESULTS_DIR"

# Restore the local reportgenerator tool (no-op if already restored).
dotnet tool restore >/dev/null

TEST_ARGS=(test Audora.sln
  --collect:"XPlat Code Coverage"
  --results-directory "$RESULTS_DIR"
  --nologo)
if [[ -n "$FILTER" ]]; then
  TEST_ARGS+=(--filter "$FILTER")
fi

dotnet "${TEST_ARGS[@]}"

# Merge every per-project cobertura file into one report, scoped to Audora's own assemblies.
# Vendored NostalgicPlayer players (SidPlay/Tfmx/Xmp/Lib*) and generated EF code are excluded so the
# number reflects code we actually own and can test.
dotnet reportgenerator \
  -reports:"$RESULTS_DIR/**/coverage.cobertura.xml" \
  -targetdir:"$REPORT_DIR" \
  -reporttypes:"Html;TextSummary" \
  -title:"Audora coverage" \
  -assemblyfilters:"+Audora*;+Album.Plugin;+Jukebox.Plugin;+Podcast.Plugin;+RetroFormats.Plugin;+AudioTransformation.Plugin" \
  -classfilters:"-*.CompiledModels.*;-*.Migrations.*;-*.Data.Migrations.*"

echo
echo "==================== Coverage summary ===================="
cat "$REPORT_DIR/Summary.txt"
echo "=========================================================="
echo "HTML report: $REPORT_DIR/index.html"
