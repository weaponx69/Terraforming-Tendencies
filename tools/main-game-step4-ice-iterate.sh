#!/usr/bin/env bash
# Step 4 ice: JSON audit + screenshots before/after synthetic second-ice reveal (CLI Play).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
OUT_DIR="${OUT_DIR:-Assets/Playtest/step4-ice-$(date +%Y%m%d-%H%M%S)}"
mkdir -p "$OUT_DIR"
PLAY_SCENE="${PLAY_SCENE:-Assets/MainGame.unity}"

eval_result() {
  python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('data',{}).get('result',{}).get('result',''))" 2>/dev/null || true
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
unity command eval 'UnityEditor.EditorApplication.isPlaying=true;' --json --timeout 120 >/dev/null || true
for _ in $(seq 1 90); do
  [[ "$(unity command eval 'return UnityEditor.EditorApplication.isPlaying;' --json --timeout 60 2>/dev/null | eval_result)" == "True" ]] && break
  sleep 2
done
sleep 10
for _ in $(seq 1 60); do
  [[ "$(unity command eval 'return GameDevTV.RTS.MainGame.MainGameController.IsActive ? "y" : "n";' --json --timeout 60 2>/dev/null | eval_result)" == "y" ]] && break
  sleep 2
done

unity command eval 'GameDevTV.RTS.MainGame.MainGameController.Instance.BeginNewMainGameRunForPlaytest(); return "boot";' --json --timeout 180 >/dev/null || true
sleep 4

snap="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.OpeningSnapshot();' --json --timeout 120 2>/dev/null | eval_result)"
echo "$snap" | tee "$OUT_DIR/opening.json"
shot "01-after-boot.png"

probe="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.RunStep4IceSurveyAudit();' --json --timeout 180 2>/dev/null | eval_result)"
echo "$probe" | tee "$OUT_DIR/step4-audit.json"
shot "02-after-step4-reveal.png"

python3 -c "
import json,sys
d=json.loads(open(sys.argv[1]).read())
print('PASS step4 ice audit' if d.get('pass') else 'FAIL', d)
sys.exit(0 if d.get('pass') else 6)
" "$OUT_DIR/step4-audit.json"