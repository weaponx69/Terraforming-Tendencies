# Full-game player playthrough harness (Editor)

**Goal:** One automation path from **New Game bootstrap** through **prologue (real UI)** → **Keep Playing** → **terraform chapter** → **living planet win**, without debug cheats.

## Entry points

| Tool | What it runs |
|------|----------------|
| [`tools/main-game-full-playthrough.sh`](../../tools/main-game-full-playthrough.sh) | Single attempt (~8500 poll steps max) |
| [`tools/main-game-full-playthrough-until-win.sh`](../../tools/main-game-full-playthrough-until-win.sh) | Retries until exit 0 (default 3 attempts) |

Same env vars as prologue harness: `SKIP_ENTER_PLAY`, `SKIP_RECOMPILE`, `SKIP_BOOTSTRAP`, `HEADLESS_UI`, `OUT_DIR`, `PROLOGUE_RAM_LIMIT_MB`.

Recommended:

```bash
SKIP_ENTER_PLAY=1 SKIP_RECOMPILE=1 ./tools/main-game-full-playthrough.sh
```

Evidence: `Assets/Playtest/full-game-*` (`steps.jsonl`, screenshots, `metrics.jsonl`).

## Code

- [`MainGameFullPlaythrough.cs`](../../Assets/Scripts/MainGame/MainGameFullPlaythrough.cs) — phases: Prologue → Handoff (Keep Playing) → Terraform → Won; logs **GAP** lines when handoff stalls.
- [`MainGameUiPlaythrough.cs`](../../Assets/Scripts/MainGame/MainGameUiPlaythrough.cs) — prologue only ends with `done/complete` when **not** in full-run mode.
- [`MainGameChapterBot.cs`](../../Assets/Scripts/MainGame/MainGameChapterBot.cs) — terraform: UI `onClick` + editor placement helpers (no resource injection).

## Known gaps (track in run log)

Prologue bot (PK): Minerals deposit survey, Deep-Core build wait, step-4 storm power, greenhouse/commons, 30 beds — see `PROJECT_KNOWLEDGE.md` GB-46 bot gaps.

When a run fails, read `StatusLog()` output and lines containing `[MainGameFullPlaythrough] GAP`.

## Runtime

Expect **hours** wall-clock (prologue UI + ~100–200+ terraform shifts at 4×). Not for CI by default.