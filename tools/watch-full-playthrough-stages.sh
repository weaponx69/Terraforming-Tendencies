#!/usr/bin/env bash
# Pretty-print stage changes from a full playthrough OUT_DIR.
# Usage: ./tools/watch-full-playthrough-stages.sh Assets/Playtest/full-game-record-...
set -euo pipefail
DIR="${1:-}"
if [[ -z "$DIR" || ! -d "$DIR" ]]; then
  echo "Usage: $0 <OUT_DIR>"
  exit 1
fi
STEPS="$DIR/steps.jsonl"
[[ -f "$STEPS" ]] || { echo "No steps.jsonl in $DIR"; exit 1; }

python3 <<PY
import json, sys
path = "$STEPS"
last_phase = None
marks = set()
with open(path) as f:
    for i, line in enumerate(f, 1):
        line = line.strip()
        if not line: continue
        try: d = json.loads(line)
        except: continue
        ph = d.get("phase") or ""
        st = d.get("status")
        w = d.get("week", -1)
        tm = d.get("terraform")
        ms = d.get("terraformMilestone", -1)
        if ph != last_phase and (st in ("click","act","wait","done") or "handoff" in ph or "terraform" in ph):
            tag = ""
            if ph == "prologue_done_handoff": tag = " >>> PROLOGUE DONE — handoff"
            elif ph == "terraform_start": tag = " >>> TERRAFORM CHAPTER"
            elif st == "done" and ph == "living_planet": tag = " >>> LIVING PLANET WIN"
            elif "goal" in ph and d.get("screenshot"): tag = " [goal screenshot]"
            print(f"step {i:5d}  week {w:4d}  {st:6s}  {ph[:50]:50s}{tag}  terraform={tm} milestone={ms}")
            last_phase = ph
PY