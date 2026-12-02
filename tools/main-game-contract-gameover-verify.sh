#!/usr/bin/env bash
# CLI Play: bootstrap, zero satisfaction → End Week → contract cancel → GAME OVER overlay.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
OUT_DIR="${OUT_DIR:-Assets/Playtest/contract-gameover-$(date +%Y%m%d-%H%M%S)}"
mkdir -p "$OUT_DIR"
PLAY_SCENE="${PLAY_SCENE:-Assets/MainGame.unity}"

eval_result() {
  python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('data',{}).get('result',{}).get('result',''))" 2>/dev/null || true
}

unity status --format json 2>/dev/null | python3 -c "import sys,json; d=json.load(sys.stdin); s=d.get('data',{}).get('instances',[{}])[0].get('state',''); exit(0 if s=='ready' else 1)" || { echo "Editor not ready"; exit 1; }

unity command eval "
var path = \"$PLAY_SCENE\";
if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path != path)
    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path);
if (UnityEditor.EditorApplication.isPlaying)
    UnityEditor.EditorApplication.isPlaying = false;
return \"scene\";
" --json --timeout 120 >/dev/null 2>&1 || true
sleep 2
unity command eval 'UnityEditor.EditorApplication.isPlaying=true;' --json --timeout 120 >/dev/null || true
for _ in $(seq 1 90); do
  playing="$(unity command eval 'return UnityEditor.EditorApplication.isPlaying;' --json --timeout 60 2>/dev/null | eval_result || true)"
  [[ "$playing" == "True" ]] && break
  sleep 2
done
[[ "$playing" == "True" ]] || { echo "Play failed"; exit 2; }
sleep 8
for _ in $(seq 1 90); do
  st="$(unity command eval 'return GameDevTV.RTS.MainGame.MainGameController.IsActive ? "ready" : "wait";' --json --timeout 60 2>/dev/null | eval_result || true)"
  [[ "$st" == "ready" ]] && break
  sleep 2
done
[[ "$st" == "ready" ]] || { echo "MainGame not active"; exit 3; }

unity command eval 'GameDevTV.RTS.MainGame.MainGameController.Instance.BeginNewMainGameRunForPlaytest(); return "boot";' --json --timeout 180 >/dev/null || true
sleep 3

probe="$(unity command eval 'return GameDevTV.RTS.Diagnostics.MainGameGroundVisualQc.RunContractGameOverProbe();' --json --timeout 180 2>/dev/null | eval_result)"
echo "$probe" | tee "$OUT_DIR/probe.json"
python3 -c "import json,sys; d=json.loads(sys.argv[1]); sys.exit(0 if d.get('pass') else 6)" "$probe" && echo "PASS contract game over"