#!/usr/bin/env bash
set -euo pipefail

# Dual-target build driver.
#
# Usage:
#   ./tools/build.sh [enhanced|legacy] [deploy-dir]
#
#   edition     Enhanced (default) or Legacy. Selects which reference assemblies in
#               libs/ are used and which output folder is produced.
#   deploy-dir  Optional. If omitted, no files are deployed.
#
# Environment overrides (used when deploy-dir is not passed):
#   GTA5_ENHANCED_SCRIPTS_DIR  scripts folder for the Enhanced edition
#   GTA5_LEGACY_SCRIPTS_DIR    scripts folder for the Legacy edition
#
# Examples:
#   ./tools/build.sh                          # Enhanced, no deploy
#   ./tools/build.sh legacy                   # Legacy, no deploy
#   ./tools/build.sh enhanced "/path/scripts" # Enhanced + deploy
#   ./tools/build.sh legacy   "/path/scripts" # Legacy + deploy

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SLN_FILE="$REPO_ROOT/EvoV.sln"
TEST_PROJECT="$REPO_ROOT/tests/EvoV.Tests/EvoV.Tests.csproj"
MAIN_PROJECT="$REPO_ROOT/src/EvoV/EvoV.csproj"
MAIN_ASSETS="$REPO_ROOT/src/EvoV/obj/project.assets.json"
TEST_ASSETS="$REPO_ROOT/tests/EvoV.Tests/obj/project.assets.json"

# --- Parse arguments ---------------------------------------------------------
# First positional may be the edition ("enhanced"/"legacy"). For convenience, a
# bare directory is still treated as a deploy dir with the default edition.
EDITION="enhanced"
if [[ $# -gt 0 ]]; then
  case "$1" in
    enhanced|Enhanced|ENHANCED) EDITION="enhanced"; shift ;;
    legacy|Legacy|LEGACY)       EDITION="legacy";   shift ;;
    *)                          EDITION="enhanced" ;; # $1 is a deploy dir
  esac
fi

if [[ "$EDITION" == "enhanced" ]]; then
  EDITION_PROP="Enhanced"
  DEFAULT_DEPLOY_DIR="${GTA5_ENHANCED_SCRIPTS_DIR:-}"
  CONFIG_LABEL="Release-Enhanced"
else
  EDITION_PROP="Legacy"
  DEFAULT_DEPLOY_DIR="${GTA5_LEGACY_SCRIPTS_DIR:-}"
  CONFIG_LABEL="Release-Legacy"
fi

TARGET_SCRIPTS_DIR="${1:-$DEFAULT_DEPLOY_DIR}"
OUTPUT_DLL="$REPO_ROOT/src/EvoV/bin/$CONFIG_LABEL/EvoV.dll"

# --- Restore / test / build --------------------------------------------------
if [[ -f "$MAIN_ASSETS" && -f "$TEST_ASSETS" ]]; then
  echo "[EvoV] Using existing NuGet restore assets (--no-restore)."
else
  echo "[EvoV] Restoring NuGet packages for EvoV.sln..."
  dotnet restore "$SLN_FILE"
fi

echo "[EvoV] Running unit tests..."
dotnet test "$TEST_PROJECT" --no-restore --verbosity normal

echo "[EvoV] Building EvoV.dll ($CONFIG_LABEL, net48/x64, Edition=$EDITION_PROP)..."
dotnet build "$MAIN_PROJECT" -c Release -p:Edition="$EDITION_PROP" --no-restore

if [[ ! -f "$OUTPUT_DLL" ]]; then
  echo "[EvoV] ERROR: Expected build artifact not found at $OUTPUT_DLL" >&2
  echo "[EvoV]        (Edition=$EDITION_PROP, output folder bin/$CONFIG_LABEL/)" >&2
  exit 1
fi

echo "[EvoV] Build succeeded [$EDITION_PROP]: $OUTPUT_DLL"

if [[ -n "$TARGET_SCRIPTS_DIR" ]]; then
  mkdir -p "$TARGET_SCRIPTS_DIR"
  cp "$OUTPUT_DLL" "$TARGET_SCRIPTS_DIR/EvoV.dll"
  echo "[EvoV] Deployed $EDITION_PROP EvoV.dll to $TARGET_SCRIPTS_DIR/EvoV.dll"

  # Seed/refresh the default item catalog next to the DLL (EvoV/inventory/items.json).
  mkdir -p "$TARGET_SCRIPTS_DIR/EvoV/inventory"
  cp "$REPO_ROOT/src/EvoV/Inventory/items.json" "$TARGET_SCRIPTS_DIR/EvoV/inventory/items.json"
  echo "[EvoV] Deployed default item catalog to $TARGET_SCRIPTS_DIR/EvoV/inventory/items.json"

  # Refresh item icon PNGs next to the catalog (EvoV/inventory/icons/<IconName>.png).
  mkdir -p "$TARGET_SCRIPTS_DIR/EvoV/inventory/icons"
  cp "$REPO_ROOT"/src/EvoV/Inventory/icons/*.png "$TARGET_SCRIPTS_DIR/EvoV/inventory/icons/"
  echo "[EvoV] Deployed item icon PNGs to $TARGET_SCRIPTS_DIR/EvoV/inventory/icons/"

  # Refresh minigame ring PNG assets (EvoV/minigames/assets/*.png).
  mkdir -p "$TARGET_SCRIPTS_DIR/EvoV/minigames/assets"
  cp "$REPO_ROOT"/src/EvoV/Minigames/assets/*.png "$TARGET_SCRIPTS_DIR/EvoV/minigames/assets/"
  echo "[EvoV] Deployed minigame PNG assets to $TARGET_SCRIPTS_DIR/EvoV/minigames/assets/"

  # Refresh phone app icon PNG sprites (EvoV/phone/icons/*.png).
  mkdir -p "$TARGET_SCRIPTS_DIR/EvoV/phone/icons"
  cp "$REPO_ROOT"/src/EvoV/Phone/icons/*.png "$TARGET_SCRIPTS_DIR/EvoV/phone/icons/"
  echo "[EvoV] Deployed phone app icon PNGs to $TARGET_SCRIPTS_DIR/EvoV/phone/icons/"

  # Refresh HUD radial ring and icon PNG sprites (EvoV/hud/icons/*.png).
  mkdir -p "$TARGET_SCRIPTS_DIR/EvoV/hud/icons"
  cp "$REPO_ROOT"/src/EvoV/UI/Hud/assets/*.png "$TARGET_SCRIPTS_DIR/EvoV/hud/icons/"
  echo "[EvoV] Deployed HUD radial icon PNGs to $TARGET_SCRIPTS_DIR/EvoV/hud/icons/"
else
  echo "[EvoV] Skipping deploy (pass a scripts directory as second arg, or set GTA5_ENHANCED_SCRIPTS_DIR / GTA5_LEGACY_SCRIPTS_DIR)."
fi
