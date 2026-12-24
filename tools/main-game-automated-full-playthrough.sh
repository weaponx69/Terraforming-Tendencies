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
export FULL_GAME_AUTOMATED=1
export COLD_START=1
export SKIP_RECOMPILE=1
export HEADLESS_UI="${HEADLESS_UI:-1}"
export STOP_PLAY_ON_EXIT=1
export SKIP_ENTER_PLAY=0
# Unity cannot play in-progress mp4; slideshow from screenshots is the reliable review path.
export CAPTURE_VIDEO="${CAPTURE_VIDEO:-0}"
export STEP_EVAL_TIMEOUT="${STEP_EVAL_TIMEOUT:-30}"

exec "$ROOT/tools/main-game-full-playthrough-record.sh"