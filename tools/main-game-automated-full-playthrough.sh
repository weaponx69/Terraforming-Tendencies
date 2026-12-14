#!/usr/bin/env bash
# Fully automated full game: prologue (blind UI bot) -> Keep Playing -> terraform -> living planet win.
# No human steps. Requires Unity Editor on this project, DISPLAY for capture + xdotool clicks.
#
# Usage:
#   ./tools/main-game-automated-full-playthrough.sh
#
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

export DISPLAY="${DISPLAY:-:0}"
export COLD_START=1
export MAIN_GAME_BLIND_BOT=1
export SKIP_RECOMPILE=1
# Never wait for a human to press Play.
unset SKIP_ENTER_PLAY

exec "$ROOT/tools/main-game-full-playthrough-record.sh"