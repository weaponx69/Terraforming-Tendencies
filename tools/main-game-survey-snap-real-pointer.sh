#!/usr/bin/env bash
# LOCKED 2026-11-30: Survey Team hover-snap algorithm is frozen.
# See .cursor/rules/survey-team-snap-locked.mdc and PROJECT_KNOWLEDGE.md (Survey Team card snap).
# Do not change MainGameDroneScan.cs / MainGameIceMarkers.cs snap behavior to make this harness pass.
# Survey Team: real OS pointer (xdotool) — card arms, pointer must stay on ? marks (no PlaceNear / no PlaytestCursor).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
OUT_DIR="${OUT_DIR:-Assets/Playtest/survey-snap-real-$(date +%Y%m%d-%H%M%S)}"
mkdir -p "$OUT_DIR"
PLAY_SCENE="${PLAY_SCENE:-Assets/MainGame.unity}"

eval_result() {
  python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('data',{}).get('result',{}).get('result',''))" 2>/dev/null || true
}

wait_for_clean_compile() {
  if [[ "${SKIP_RECOMPILE:-0}" == "1" ]]; then
    echo "== recompile trigger skipped (SKIP_RECOMPILE=1); still checking recompile_status =="
  else
    echo "== recompile =="
    unity command recompile --json >/dev/null || true
  fi
  for _ in $(seq 1 120); do
    RS="$(unity command recompile_status --json 2>/dev/null || true)"
    parse_rc=0
    printf '%s' "$RS" | python3 -c "
import json, sys
raw = sys.stdin.read().strip()
if not raw: sys.exit(10)
d = json.loads(raw)
inner = (d.get('data') or {}).get('result')
r = json.loads(inner) if isinstance(inner, str) else (inner or {})
if r.get('status') not in ('completed','up_to_date'): sys.exit(10)
if r.get('failed') or r.get('compilationFailed'): sys.exit(20)
" || parse_rc=$?
    [[ "$parse_rc" -eq 0 ]] && { echo "recompile completed (no errors)"; return 0; }
    [[ "$parse_rc" -eq 20 ]] && { echo "Compile errors block Play"; exit 1; }
    sleep 1
  done
  exit 1
}

command -v xdotool >/dev/null || { echo "xdotool required"; exit 1; }
command -v unity >/dev/null || { echo "unity CLI required"; exit 1; }

unity status --format json 2>/dev/null | python3 -c "import sys,json; d=json.load(sys.stdin); exit(0 if d.get('data',{}).get('instances',[{}])[0].get('state')=='ready' else 1)" || exit 1

wait_for_clean_compile

unity command eval "
var path = \"$PLAY_SCENE\";
if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path != path)
    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path);
if (UnityEditor.EditorApplication.isPlaying) UnityEditor.EditorApplication.isPlaying=false;
return \"scene\";
" --json --timeout 120 >/dev/null 2>&1 || true
sleep 2

unity command eval 'UnityEditor.EditorApplication.isPlaying=true;' --json --timeout 120 >/dev/null || true
playing="False"
for _ in $(seq 1 120); do
  playing="$(unity command eval 'return UnityEditor.EditorApplication.isPlaying;' --json --timeout 60 2>/dev/null | eval_result || true)"
  [[ "$playing" == "True" ]] && break
  sleep 2
done
[[ "$playing" == "True" ]] || { echo "Failed to enter Play"; exit 2; }
sleep 8

for _ in $(seq 1 120); do
  st="$(unity command eval 'return GameDevTV.RTS.MainGame.MainGameController.IsActive ? "ready" : "wait";' --json --timeout 60 2>/dev/null | eval_result || true)"
  [[ "$st" == "ready" ]] && break
  sleep 2
done
[[ "$st" == "ready" ]] || { echo "MainGameController not active"; exit 3; }

unity command eval 'GameDevTV.RTS.MainGame.MainGameController.Instance.BeginNewMainGameRunForPlaytest(); return "boot";' --json --timeout 180 >/dev/null || true
sleep 3
unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveyCursorSnapProbePrepareView();' --json --timeout 180 2>/dev/null | eval_result | tee "$OUT_DIR/view-prep.json"
sleep 2

WIN_ID=""
for pattern in "Terraforming Tendencies" "Unity Editor" "Unity 6" "Unity"; do
  WIN_ID="$(xdotool search --name "$pattern" 2>/dev/null | head -1 || true)"
  [[ -n "$WIN_ID" ]] && break
done
[[ -n "$WIN_ID" ]] || { echo "Unity window not found"; exit 4; }
xdotool windowactivate --sync "$WIN_ID" 2>/dev/null || true
sleep 0.5

play_card="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveySnapPlayTeamCardFromHand();' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$play_card" | tee "$OUT_DIR/play-card.json"
[[ "$play_card" == *'"ok":true'* ]] || exit 5
after_play="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveySnapFlushAfterPointerMove(12);' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$after_play" | tee "$OUT_DIR/after-play.json"
unity command screenshot --output "$OUT_DIR/after-play.png" --width 1920 --height 1080 2>/dev/null || true

far_json="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveySnapFarCornerUnityScreen();' --json --timeout 60 2>/dev/null | eval_result || true)"
echo "$far_json" | tee "$OUT_DIR/far-corner.json"
read -r X Y <<<"$(printf '%s' "$far_json" | python3 -c "import sys,json; d=json.load(sys.stdin); print(d['x'], d['y'])")"
xdotool mousemove --sync "$X" "$Y"
after_far="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveySnapFlushAfterPointerMove(12);' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$after_far" | tee "$OUT_DIR/after-far-move.json"
unity command screenshot --output "$OUT_DIR/after-far-move.png" --width 1920 --height 1080 2>/dev/null || true

# Stepwise real pointer drift across the map — should re-snap each move.
for step in 1 2 3 4 5; do
  step_json="$(unity command eval "return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveySnapUnityScreenToXdotool(UnityEngine.Screen.width * (0.72f + $step * 0.03f), UnityEngine.Screen.height * 0.5f);" --json --timeout 60 2>/dev/null | eval_result || true)"
  [[ -n "$step_json" ]] || continue
  sx="$(printf '%s' "$step_json" | python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('x',0))" 2>/dev/null || echo 0)"
  sy="$(printf '%s' "$step_json" | python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('y',0))" 2>/dev/null || echo 0)"
  xdotool mousemove --sync "$sx" "$sy"
  sleep 0.25
done

after_steps="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveySnapFlushAfterPointerMove(14);' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$after_steps" | tee "$OUT_DIR/after-steps.json"
unity command screenshot --output "$OUT_DIR/after-steps.png" --width 1920 --height 1080 2>/dev/null || true

summary="$(python3 - "$after_play" "$after_far" "$after_steps" <<'PY'
import json, sys

def on_mark(s):
    try:
        d = json.loads(s)
        return d.get("ok") and d.get("onMark")
    except Exception:
        return False

a, f, t = sys.argv[1], sys.argv[2], sys.argv[3]
out = {
    "ok": True,
    "passAfterPlay": on_mark(a),
    "passAfterFarMove": on_mark(f),
    "passAfterSteps": on_mark(t),
    "pass": on_mark(a) and on_mark(f) and on_mark(t),
}
print(json.dumps(out))
PY
)"
echo "$summary" | tee "$OUT_DIR/summary.json"

python3 - "$OUT_DIR/summary.json" <<'PY'
import json, sys
d = json.load(open(sys.argv[1]))
if d.get("pass"):
    print("PASS survey snap (real pointer) —", sys.argv[1])
    sys.exit(0)
print("FAIL", d)
sys.exit(1)
PY