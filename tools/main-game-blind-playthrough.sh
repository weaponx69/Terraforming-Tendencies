#!/usr/bin/env bash
# Blind-board bot: decisions from banner + map observation only (MainGameBlindBot), not MainGameStep cheats.
#
# HEADLESS_UI=1 — no screenshots, no xdotool (Editor-injected clicks only). Still needs a running Unity Editor in Play Mode.
#
# Usage:
#   Press Play, then:
#   SKIP_ENTER_PLAY=1 SKIP_RECOMPILE=1 ./tools/main-game-blind-playthrough.sh
#   HEADLESS_UI=1 SKIP_ENTER_PLAY=1 ./tools/main-game-blind-playthrough.sh
#
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export MAIN_GAME_BLIND_BOT=1
export HEADLESS_UI="${HEADLESS_UI:-0}"
exec "$ROOT/tools/main-game-ui-playthrough.sh" "$@"