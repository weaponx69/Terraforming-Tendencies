#!/usr/bin/env bash
# Tight Play verify: nearest deposit "?" → survey confirm → finish → fog reapply; JSON pass/fail.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
OUT_DIR="${OUT_DIR:-Assets/Playtest/survey-dismiss-$(date +%Y%m%d-%H%M%S)}"
mkdir -p "$OUT_DIR"

eval_result() {
  python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('data',{}).get('result',{}).get('result',''))" 2>/dev/null || true
}

eval_error() {
  python3 -c "import sys,json; d=json.load(sys.stdin); e=d.get('errors') or []; print(e[0].get('message','eval_failed') if e else '')" 2>/dev/null || true
}

command -v unity >/dev/null || { echo "unity CLI not found"; exit 1; }

unity_status="$(unity status --format json 2>/dev/null | python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('data',{}).get('instances',[{}])[0].get('state','none'))" || echo none)"
if [[ "$unity_status" != "ready" ]]; then
  echo "Editor not ready (state=$unity_status)"
  exit 1
fi

PLAY_SCENE="${PLAY_SCENE:-Assets/MainGame.unity}"

unity command eval "
var path = \"$PLAY_SCENE\";
if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path != path)
    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path);
if (UnityEditor.EditorApplication.isPlaying)
    UnityEditor.EditorApplication.isPlaying = false;
return \"scene\";
" --json --timeout 120 >/dev/null 2>&1 || true
sleep 2

while [[ "$(unity command eval 'return UnityEditor.EditorApplication.isCompiling ? "compiling" : "ready";' --json --timeout 60 2>/dev/null | eval_result || true)" == "compiling" ]]; do
  sleep 2
done

unity command eval 'UnityEditor.EditorApplication.isPlaying=true; return "play";' --json --timeout 120 >/dev/null || true
for _ in $(seq 1 120); do
  playing="$(unity command eval 'return UnityEditor.EditorApplication.isPlaying;' --json --timeout 60 2>/dev/null | eval_result || true)"
  [[ "$playing" == "True" ]] && break
  sleep 2
done
[[ "$playing" == "True" ]] || { echo "Failed to enter Play via CLI"; exit 2; }
sleep 10

for _ in $(seq 1 120); do
  st="$(unity command eval 'return GameDevTV.RTS.MainGame.MainGameController.IsActive ? "ready" : "wait";' --json --timeout 60 2>/dev/null | eval_result || true)"
  [[ "$st" == "ready" ]] && break
  sleep 2
done
[[ "$st" == "ready" ]] || { echo "MainGameController not active after Play (scene=$PLAY_SCENE)"; exit 3; }

unity command eval 'GameDevTV.RTS.MainGame.MainGameController.Instance.BeginNewMainGameRunForPlaytest(); return "boot";' --json --timeout 180 >/dev/null || true
sleep 4

probe_json="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.RunSurveyMysteryDismissProbe();' --json --timeout 180 2>/dev/null || true)"
probe="$(printf '%s' "$probe_json" | eval_result)"
if [[ -z "$probe" ]]; then
  err="$(printf '%s' "$probe_json" | eval_error)"
  echo "PROBE_EVAL_FAIL: ${err:-empty}"
  printf '%s\n' "$probe_json" >"$OUT_DIR/eval-error.json"
  exit 4
fi
echo "$probe" | tee "$OUT_DIR/probe.json"

python3 - "$probe" "$OUT_DIR" <<'PY'
import json, sys
raw = sys.argv[1]
out = sys.argv[2]
try:
    d = json.loads(raw)
except json.JSONDecodeError:
    print("PROBE_PARSE_FAIL:", raw[:400])
    sys.exit(4)
if not d.get("ok"):
    print("PROBE_FAIL:", d.get("error", raw))
    sys.exit(5)
if d.get("pass"):
    print(f"PASS markTile={d.get('markTile')} type={d.get('nodeType')} activeBefore={d.get('activeMysteryBefore')} activeAfter={d.get('activeMysteryAfter')}")
    sys.exit(0)
print("ASSERT_FAIL:", json.dumps(d, indent=2))
sys.exit(6)
PY