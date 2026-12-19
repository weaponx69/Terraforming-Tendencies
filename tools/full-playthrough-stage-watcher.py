#!/usr/bin/env python3
"""Append stage milestones to stages.jsonl while steps.jsonl grows."""
import json
import os
import sys
import time
from datetime import datetime

steps_path = sys.argv[1]
stages_path = sys.argv[2]

def milestone(d):
    ph = d.get("phase") or ""
    st = d.get("status")
    if ph == "prologue_done_handoff" or ph.endswith("_handoff"):
        return "PROLOGUE_HANDOFF"
    if ph == "terraform_start" or ph == "handoff_terraform_start":
        return "TERRAFORM_START"
    if st == "done" and ph == "living_planet":
        return "LIVING_PLANET_WIN"
    if st == "done" and "cancelled" in ph:
        return "CANCELLED"
    if st == "done" and ph in ("complete", "won"):
        return "COMPLETE"
    if d.get("screenshot") and "goal" in ph:
        return "TERRAFORM_GOAL_SHOT:" + ph
    if ph == "VICTORY_SCREEN" or "contract_keep_playing" in ph:
        return "VICTORY_KEEP_PLAYING"
    return None

last_phase = None
last_mark = set()
while not os.path.isfile(steps_path):
    time.sleep(1)

with open(steps_path, "r", encoding="utf-8") as f:
    while True:
        line = f.readline()
        if not line:
            time.sleep(0.5)
            continue
        line = line.strip()
        if not line:
            continue
        try:
            d = json.loads(line)
        except json.JSONDecodeError:
            continue
        ph = d.get("phase") or ""
        mark = milestone(d)
        keys = []
        if ph != last_phase:
            keys.append(("phase", ph))
            last_phase = ph
        if mark and mark not in last_mark:
            keys.append(("mark", mark))
            last_mark.add(mark)
        for kind, val in keys:
            row = {
                "t": datetime.now().isoformat(timespec="seconds"),
                "kind": kind,
                "value": val,
                "status": d.get("status"),
                "week": d.get("week"),
                "colonyStep": d.get("colonyStep"),
                "terraform": d.get("terraform"),
                "terraformMilestone": d.get("terraformMilestone"),
                "chapterShifts": d.get("chapterShifts"),
            }
            with open(stages_path, "a", encoding="utf-8") as out:
                out.write(json.dumps(row) + "\n")
            print(json.dumps(row), flush=True)