#!/usr/bin/env bash
# LOCKED 2026-11-30: Survey Team hover-snap algorithm is frozen.
# See .cursor/rules/survey-team-snap-locked.mdc and PROJECT_KNOWLEDGE.md (Survey Team card snap).
# Do not change MainGameDroneScan.cs / MainGameIceMarkers.cs snap behavior to make this harness pass.
# Survey snap proof loop: live Game View shots every 2s while you Play, per-frame snap analysis.
# Pass: 5 consecutive armed frames with pointer within settle px of nearest ?.
# Stop: Assets/Playtest/screenshots/STOP, Ctrl+C, or Play ends.
#
#   INTERVAL_SEC=2 ./tools/main-game-survey-snap-play-watch-loop.sh
#
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

INTERVAL_SEC="${INTERVAL_SEC:-2}"
WAIT_PLAY_SEC="${WAIT_PLAY_SEC:-900}"
OUT_DIR="${OUT_DIR:-Assets/Playtest/screenshots}"
SETTLE_PX="${SETTLE_PX:-3.0}"
PASS_CONSECUTIVE="${PASS_CONSECUTIVE:-5}"

mkdir -p "$OUT_DIR"
command -v unity >/dev/null || { echo "unity CLI required"; exit 1; }

eval_result() {
  python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('data',{}).get('result',{}).get('result',''))" 2>/dev/null || true
}

is_playing() {
  [[ "$(unity command eval 'return UnityEditor.EditorApplication.isPlaying;' --json --timeout 45 2>/dev/null | eval_result || true)" == "True" ]]
}

unity_status="$(unity status --format json 2>/dev/null | python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('data',{}).get('instances',[{}])[0].get('state','none'))" || echo none)"
[[ "$unity_status" == "ready" ]] || { echo "Editor not ready ($unity_status)"; exit 1; }

echo "Survey snap watch → $OUT_DIR (every ${INTERVAL_SEC}s, settle<=${SETTLE_PX}px, pass=${PASS_CONSECUTIVE} consec armed)"
echo "Press Play, play Survey Team, move near ? marks. Touch $OUT_DIR/STOP to end."
rm -f "$OUT_DIR/STOP" "$OUT_DIR/snap_analysis_summary.json"

elapsed=0
until is_playing; do
  sleep 2
  elapsed=$((elapsed + 2))
  [[ "$elapsed" -ge "$WAIT_PLAY_SEC" ]] && { echo "Timed out waiting for Play."; exit 2; }
done
echo "Play active — capturing."

INDEX="$OUT_DIR/index.jsonl"
ANALYSIS="$OUT_DIR/snap_analysis.jsonl"
: >"$INDEX"
: >"$ANALYSIS"
frame=0
consec_landed=0
armed_frames=0
landed_frames=0

analyze_probe() {
  python3 - "$1" "$SETTLE_PX" <<'PY'
import json, sys
probe = json.loads(sys.argv[1])
settle = float(sys.argv[2])
awaiting = probe.get("awaitingMark") is True
dist = float(probe.get("distToMarkPx", -1))
landed = awaiting and dist >= 0 and dist <= settle
print(json.dumps({
    "landed": landed,
    "awaiting": awaiting,
    "distPx": dist,
    "snapWarped": probe.get("snapWarped"),
    "snapAfterDistPx": probe.get("snapAfterDistPx"),
}))
PY
}

while true; do
  [[ -f "$OUT_DIR/STOP" ]] && { echo "STOP file — done."; break; }
  if ! is_playing; then
    echo "Play ended."
    break
  fi

  frame=$((frame + 1))
  ts="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  name="shot_$(date +%Y%m%d-%H%M%S)_$(printf '%04d' "$frame").png"
  path="$OUT_DIR/$name"

  probe="$(unity command eval '
var scan = GameDevTV.RTS.MainGame.MainGameDroneScan.Instance;
bool await = scan != null && scan.AwaitingMarkPick;
bool scanM = scan != null && scan.ScanMode;
int step = GameDevTV.RTS.MainGame.MainGameController.Instance?.Colony?.MainGameStep ?? -1;
float mx = UnityEngine.InputSystem.Mouse.current != null ? UnityEngine.InputSystem.Mouse.current.position.ReadValue().x : -1f;
float my = UnityEngine.InputSystem.Mouse.current != null ? UnityEngine.InputSystem.Mouse.current.position.ReadValue().y : -1f;
float dist = -1f;
if (scan != null && scan.TryGetActiveSurveyMarkScreen(out UnityEngine.Vector2 mk)) {
  dist = UnityEngine.Vector2.Distance(new UnityEngine.Vector2(mx,my), mk);
}
var snap = GameDevTV.RTS.MainGame.MainGameDroneScan.LastSnapProbe;
return $"{{\"awaitingMark\":{(await?"true":"false")},\"scanMode\":{(scanM?"true":"false")},\"step\":{step},\"mouseX\":{mx:0.#},\"mouseY\":{my:0.#},\"distToMarkPx\":{dist:0.#},\"snapWarped\":{(snap.Warped?"true":"false")},\"snapAfterDistPx\":{snap.CursorDistToMarkAfterPx:0.#}}}";
' --json --timeout 90 2>/dev/null | eval_result || true)"

  unity command screenshot --output "$path" --width 1920 --height 1080 2>/dev/null || true
  printf '{"t":"%s","frame":%d,"file":"%s","probe":%s}\n' "$ts" "$frame" "$name" "${probe:-null}" >>"$INDEX"

  verdict="$(analyze_probe "${probe:-{}}" 2>/dev/null || echo '{"landed":false}')"
  printf '{"t":"%s","frame":%d,"file":"%s","verdict":%s}\n' "$ts" "$frame" "$name" "$verdict" >>"$ANALYSIS"

  landed="$(python3 -c "import json,sys; print('1' if json.loads(sys.argv[1]).get('landed') else '0')" "$verdict")"
  awaiting="$(python3 -c "import json,sys; print('1' if json.loads(sys.argv[1]).get('awaiting') else '0')" "$verdict")"
  dist="$(python3 -c "import json,sys; print(json.loads(sys.argv[1]).get('distPx',-1))" "$verdict")"

  if [[ "$awaiting" == "1" ]]; then
    armed_frames=$((armed_frames + 1))
    if [[ "$landed" == "1" ]]; then
      landed_frames=$((landed_frames + 1))
      consec_landed=$((consec_landed + 1))
    else
      consec_landed=0
      if python3 -c "import sys; d=float(sys.argv[1]); sys.exit(0 if d>=0 and d<120 else 1)" "$dist" 2>/dev/null; then
        echo "[$frame] FAIL near ? without snap: $name dist=${dist}px (need<=${SETTLE_PX})"
      fi
    fi
  else
    consec_landed=0
  fi

  echo "[$frame] $name dist=${dist}px consec_landed=$consec_landed/$PASS_CONSECUTIVE"

  if [[ "$consec_landed" -ge "$PASS_CONSECUTIVE" ]]; then
    python3 - "$armed_frames" "$landed_frames" "$PASS_CONSECUTIVE" "$SETTLE_PX" "$OUT_DIR/snap_analysis_summary.json" <<'PY'
import json, sys
armed, landed, need, settle, out = int(sys.argv[1]), int(sys.argv[2]), int(sys.argv[3]), float(sys.argv[4]), sys.argv[5]
json.dump({
    "status": "PASS",
    "message": f"{need} consecutive armed frames within {settle}px of ?",
    "armedFrames": armed,
    "landedFrames": landed,
}, open(out, "w"), indent=2)
print("SNAP_PASS:", open(out).read())
PY
    touch "$OUT_DIR/STOP"
    break
  fi

  sleep "$INTERVAL_SEC"
done

if [[ ! -f "$OUT_DIR/snap_analysis_summary.json" ]]; then
  python3 - "$armed_frames" "$landed_frames" "$PASS_CONSECUTIVE" "$SETTLE_PX" "$OUT_DIR/snap_analysis_summary.json" <<'PY'
import json, sys
armed, landed, need, settle, out = int(sys.argv[1]), int(sys.argv[2]), int(sys.argv[3]), float(sys.argv[4]), sys.argv[5]
json.dump({
    "status": "INCOMPLETE",
    "message": f"Need {need} consecutive armed frames within {settle}px (got max streak before stop)",
    "armedFrames": armed,
    "landedFrames": landed,
}, open(out, "w"), indent=2)
print("SNAP_INCOMPLETE:", open(out).read())
PY
fi

echo "Captured $frame frames. index: $INDEX analysis: $ANALYSIS"