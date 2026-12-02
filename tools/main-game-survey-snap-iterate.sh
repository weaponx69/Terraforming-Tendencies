#!/usr/bin/env bash
# LOCKED 2026-11-30: Survey Team hover-snap algorithm is frozen.
# See .cursor/rules/survey-team-snap-locked.mdc and PROJECT_KNOWLEDGE.md (Survey Team card snap).
# Do not change MainGameDroneScan.cs / MainGameIceMarkers.cs snap behavior to make this harness pass.
# Survey Team card: cursor snap near ? — CLI Play + stepped screenshots + JSON pass/fail.
set -euo pipefail
shopt -s inherit_errexit 2>/dev/null || true
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
OUT_DIR="${OUT_DIR:-Assets/Playtest/survey-snap-$(date +%Y%m%d-%H%M%S)}"
mkdir -p "$OUT_DIR"
PLAY_SCENE="${PLAY_SCENE:-Assets/MainGame.unity}"

eval_result() {
  python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('data',{}).get('result',{}).get('result',''))" 2>/dev/null || true
}

# Block Play until script compile finished with zero errors (see main-game-ui-playthrough.sh).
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
if not raw:
    sys.exit(10)
try:
    d = json.loads(raw)
except json.JSONDecodeError:
    sys.exit(10)
res = d.get('data', {}) or {}
inner = res.get('result')
if isinstance(inner, str):
    try:
        r = json.loads(inner)
    except json.JSONDecodeError:
        sys.exit(10)
elif isinstance(inner, dict):
    r = inner
else:
    r = d if 'status' in d else {}
st = r.get('status')
if st not in ('completed', 'up_to_date'):
    sys.exit(10)
if r.get('failed') or r.get('compilationFailed'):
    for e in r.get('errors') or []:
        msg = e if isinstance(e, str) else json.dumps(e)
        print(msg, file=sys.stderr)
    sys.exit(20)
" || parse_rc=$?
    if [[ "$parse_rc" -eq 0 ]]; then
      echo "recompile completed (no errors)"
      return 0
    fi
    if [[ "$parse_rc" -eq 20 ]]; then
      echo "Compile errors block Play — fix C# and re-run."
      printf '%s\n' "$RS" | tee "$OUT_DIR/recompile-failed.json" >/dev/null
      exit 1
    fi
    sleep 1
  done
  echo "Recompile status poll timed out after 120s"
  exit 1
}

shot() {
  local name="$1"
  unity command screenshot --output "$OUT_DIR/$name" --width 1920 --height 1080 2>/dev/null || true
  echo "screenshot: $OUT_DIR/$name"
}

unity status --format json 2>/dev/null | python3 -c "import sys,json; d=json.load(sys.stdin); exit(0 if d.get('data',{}).get('instances',[{}])[0].get('state')=='ready' else 1)" || exit 1

unity command eval "
var path = \"$PLAY_SCENE\";
if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path != path)
    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path);
if (UnityEditor.EditorApplication.isPlaying) UnityEditor.EditorApplication.isPlaying=false;
return \"scene\";
" --json --timeout 120 >/dev/null 2>&1 || true
sleep 2

wait_for_clean_compile

unity command eval 'UnityEditor.EditorApplication.isPlaying=true;' --json --timeout 120 >/dev/null || true
playing="False"
for _ in $(seq 1 120); do
  playing="$(unity command eval 'return UnityEditor.EditorApplication.isPlaying;' --json --timeout 60 2>/dev/null | eval_result || true)"
  [[ "$playing" == "True" ]] && break
  sleep 2
done
[[ "$playing" == "True" ]] || {
  echo "Failed to enter Play via CLI (compile was clean — check Editor console / domain reload)"
  exit 2
}
sleep 10

st="wait"
for _ in $(seq 1 120); do
  st="$(unity command eval 'return GameDevTV.RTS.MainGame.MainGameController.IsActive ? "ready" : "wait";' --json --timeout 60 2>/dev/null | eval_result || true)"
  [[ "$st" == "ready" ]] && break
  sleep 2
done
[[ "$st" == "ready" ]] || { echo "MainGameController not active after Play (scene=$PLAY_SCENE)"; exit 3; }

unity command eval 'GameDevTV.RTS.MainGame.MainGameController.Instance.BeginNewMainGameRunForPlaytest(); return "boot";' --json --timeout 180 >/dev/null || true
sleep 4

view_prep="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveyCursorSnapProbePrepareView();' --json --timeout 180 2>/dev/null | eval_result || true)"
echo "$view_prep" | tee "$OUT_DIR/view-prep.json"
sleep 2

shot "00-after-boot.png"

eval_error() {
  python3 -c "import sys,json; d=json.load(sys.stdin); e=d.get('errors') or []; print(e[0].get('message','eval_failed') if e else '')" 2>/dev/null || true
}

near_place="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveyCursorSnapProbePlaceNear(95f);' --json --timeout 120 2>/dev/null | eval_result || true)"
if [[ -z "$near_place" ]] || [[ "$near_place" == *'"ok":false'* ]]; then
  echo "near_place probe failed: ${near_place:-empty}"
  echo "$near_place" | tee "$OUT_DIR/near-place-error.txt"
  exit 4
fi
echo "$near_place" | tee "$OUT_DIR/near-place.json"
shot "01-mouse-near-before-arm.png"

near_arm="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveyCursorSnapProbeArmCard();' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$near_arm" | tee "$OUT_DIR/near-arm.json"
shot "02-after-arm-near-snap.png"

near_meas="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveyCursorSnapProbeMeasureAfterFrames();' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$near_meas" | tee "$OUT_DIR/near-measure.json"

far_place="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveyCursorSnapProbePlaceFar(420f);' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$far_place" | tee "$OUT_DIR/far-place.json"
shot "03-mouse-far-before-arm.png"

far_arm="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveyCursorSnapProbeArmCard();' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$far_arm" | tee "$OUT_DIR/far-arm.json"
shot "04-after-arm-far-snap.png"

far_meas="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveyCursorSnapProbeMeasureFar();' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$far_meas" | tee "$OUT_DIR/far-measure.json"

hand_place="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveyCursorSnapProbePlaceHandBar();' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$hand_place" | tee "$OUT_DIR/hand-place.json"
shot "05-hand-bar-before-arm.png"

unity command eval 'if(GameDevTV.RTS.MainGame.MainGameSurveyMission.Instance!=null&&GameDevTV.RTS.MainGame.MainGameSurveyMission.Instance.IsSearching) GameDevTV.RTS.MainGame.MainGameSurveyMission.Instance.AbortForPlaytest(); if(GameDevTV.RTS.MainGame.MainGameDroneScan.Instance!=null){GameDevTV.RTS.MainGame.MainGameDroneScan.Instance.SetScanMode(false);} return "reset";' --json --timeout 120 >/dev/null || true
hand_arm="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveyCursorSnapProbeArmCard();' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$hand_arm" | tee "$OUT_DIR/hand-arm.json"
shot "06-after-arm-hand-snap.png"

hand_meas="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.SurveyCursorSnapProbeMeasureHandBar();' --json --timeout 120 2>/dev/null | eval_result || true)"
echo "$hand_meas" | tee "$OUT_DIR/hand-measure.json"

summary="$(python3 - "$near_meas" "$far_meas" "$hand_meas" <<'PY'
import json, sys
near, far, hand = sys.argv[1], sys.argv[2], sys.argv[3]
near_ok = '"passNear":true' in near
far_ok = '"passFar":true' in far
hand_ok = '"passHand":true' in hand
print(json.dumps({"ok": True, "pass": near_ok and far_ok and hand_ok, "nearOk": near_ok, "farOk": far_ok, "handOk": hand_ok}))
PY
)"
echo "$summary" | tee "$OUT_DIR/summary.json"

python3 - "$OUT_DIR/summary.json" <<'PY'
import json, sys
d = json.load(open(sys.argv[1]))
if d.get("pass"):
    print("PASS survey cursor snap iterate —", sys.argv[1])
    sys.exit(0)
print("FAIL survey cursor snap —", d)
sys.exit(1)
PY