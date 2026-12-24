# Shared Unity playthrough harness helpers (source from tools/*.sh; do not execute directly).
# Reduces main-thread eval pile-ups that freeze the Editor UI.

playthrough_eval_json() {
  local code="$1"
  local timeout="${2:-120}"
  local out
  out="$(unity command eval "$code" --json --timeout "$timeout" 2>&1)" || true
  if echo "$out" | grep -qiE 'timed out|Main thread operation'; then
    PLAYTHROUGH_EVAL_TIMEOUTS=$((PLAYTHROUGH_EVAL_TIMEOUTS + 1))
    if (( PLAYTHROUGH_EVAL_TIMEOUTS >= 2 )); then
      echo "Unity main thread busy (${PLAYTHROUGH_EVAL_TIMEOUTS} eval timeouts) — cooling down ${PLAYTHROUGH_COOLDOWN_SECS}s" >&2
      sleep "$PLAYTHROUGH_COOLDOWN_SECS"
      PLAYTHROUGH_EVAL_TIMEOUTS=0
    fi
  else
    PLAYTHROUGH_EVAL_TIMEOUTS=0
  fi
  printf '%s' "$out"
}

playthrough_extract_result_text() {
  python3 -c '
import sys, json
raw = sys.stdin.read()
try:
    d = json.loads(raw)
except Exception:
    print(raw)
    sys.exit(0)
if not d.get("success"):
    errs = d.get("errors") or []
    msg = errs[0].get("message") if errs else "eval failed"
    print(msg)
    sys.exit(0)
result = d.get("data", {}).get("result", {})
text = result.get("result")
if text is None:
    text = result.get("output")
if text is None:
    text = d
print(text)
'
}

playthrough_is_playing() {
  local raw
  raw="$(playthrough_eval_json 'return UnityEditor.EditorApplication.isPlaying;' "${PLAYTHROUGH_STATUS_TIMEOUT:-20}" 2>&1 || true)"
  python3 -c '
import sys, json
raw = sys.stdin.read()
try:
    d = json.loads(raw)
except json.JSONDecodeError:
    print("eval_error")
    sys.exit(0)
if not d.get("success"):
    print("eval_error")
    sys.exit(0)
r = d.get("data", {}).get("result", {}).get("result")
if r is True or str(r).lower() == "true":
    print("yes")
else:
    print("no")
' <<<"$raw"
}

playthrough_stop_play_mode() {
  playthrough_eval_json 'if(UnityEditor.EditorApplication.isPlaying) UnityEditor.EditorApplication.isPlaying=false; return "stopped";' \
    "${PLAYTHROUGH_STOP_TIMEOUT:-45}" >/dev/null 2>&1 || true
}

playthrough_kill_stale_harnesses() {
  pkill -f 'main-game-full-playthrough\.sh' 2>/dev/null || true
  pkill -f 'main-game-full-playthrough-record\.sh' 2>/dev/null || true
  pkill -f 'full-playthrough-stage-watcher\.py' 2>/dev/null || true
  sleep 1
}

playthrough_ensure_play_mode() {
  if [[ "$(playthrough_is_playing)" == "yes" ]]; then
    echo "Play Mode already active."
    return 0
  fi

  if [[ "${SKIP_ENTER_PLAY:-0}" == "1" ]]; then
    echo "SKIP_ENTER_PLAY=1 — waiting for Play in the Editor..."
    for i in $(seq 1 90); do
      if [[ "$(playthrough_is_playing)" == "yes" ]]; then
        echo "Play Mode active (~${i}×2s wait)."
        return 0
      fi
      if [[ $((i % 5)) -eq 0 ]]; then
        echo "  waiting for Play... ~$((i * 2))s"
      fi
      sleep 2
    done
    echo "Play Mode not active after ~3 minutes."
    return 1
  fi

  echo "Entering Play Mode (MainGame.unity — load can take several minutes)..."
  local req
  req="$(playthrough_eval_json '
var path = "Assets/MainGame.unity";
if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path != path)
    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path);
if (UnityEditor.EditorApplication.isCompiling || UnityEditor.EditorApplication.isUpdating)
    return "wait_compile";
UnityEditor.EditorApplication.isPlaying = true;
return "requested";
' 60 2>&1 || true)"
  local tag
  tag="$(playthrough_extract_result_text <<<"$req")"
  if [[ "$tag" == *timed* ]] || [[ "$tag" == *eval_failed* ]]; then
    echo "Play request: $tag (will keep polling)"
  else
    echo "Play request: $tag"
  fi

  for i in $(seq 1 180); do
    if [[ "$(playthrough_is_playing)" == "yes" ]]; then
      echo "Play Mode active (~${i}×2s wait)."
      return 0
    fi
    if [[ $((i % 10)) -eq 0 ]]; then
      echo "  still entering Play Mode... ~$((i * 2))s"
    fi
    sleep 2
  done

  echo "Could not enter Play Mode after ~6 minutes."
  return 1
}