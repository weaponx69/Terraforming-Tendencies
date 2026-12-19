#!/usr/bin/env bash
# Loop blind playthrough until MainGame completes.
#
#   MAX_ATTEMPTS=24 HEADLESS_UI=1 ./tools/main-game-blind-until-win.sh
#
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export MAIN_GAME_BLIND_BOT=1
export PLAY="${ROOT}/tools/main-game-blind-playthrough.sh"
exec "$ROOT/tools/main-game-ui-playthrough-until-win.sh" "$@"