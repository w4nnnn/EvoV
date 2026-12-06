#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
TEST_PROJECT="$REPO_ROOT/tests/EvoV.Tests/EvoV.Tests.csproj"
MAIN_PROJECT="$REPO_ROOT/src/EvoV/EvoV.csproj"
OUTPUT_DLL="$REPO_ROOT/src/EvoV/bin/Release/EvoV.dll"
TARGET_SCRIPTS_DIR="${1:-${GTA5_ENHANCED_SCRIPTS_DIR:-}}"

echo "[EvoV] Running unit tests..."
dotnet test "$TEST_PROJECT" --no-restore --verbosity normal

echo "[EvoV] Building EvoV.dll (Release, net48/x64)..."
dotnet build "$MAIN_PROJECT" -c Release --no-restore

if [[ ! -f "$OUTPUT_DLL" ]]; then
  echo "[EvoV] ERROR: Expected build artifact not found at $OUTPUT_DLL" >&2
  exit 1
fi

echo "[EvoV] Build succeeded: $OUTPUT_DLL"

if [[ -n "$TARGET_SCRIPTS_DIR" ]]; then
  mkdir -p "$TARGET_SCRIPTS_DIR"
  cp "$OUTPUT_DLL" "$TARGET_SCRIPTS_DIR/EvoV.dll"
  echo "[EvoV] Deployed EvoV.dll to $TARGET_SCRIPTS_DIR/EvoV.dll"
else
  echo "[EvoV] Skipping deploy (pass scripts directory as \$1 or set GTA5_ENHANCED_SCRIPTS_DIR)."
fi
