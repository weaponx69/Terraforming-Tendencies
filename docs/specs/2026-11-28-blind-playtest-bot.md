# Blind board playtest bot

**Goal:** Iterate full main runs using only what a player sees on the banner, hand affordances, and map — not internal `MainGameStep` routing.

## Code

| Piece | Role |
|--------|------|
| `MainGameBoardObservation` | Snapshot: objective text, suggested build, minerals, finished pads on map, construction flags |
| `MainGameBlindBot` | Hand card + End Week heuristics from that snapshot |
| `MainGameUiPlaythrough.BlindBoardOnly` | Switches bot policy in the existing step driver |

## Shell

```bash
# One run (blind policy)
SKIP_ENTER_PLAY=1 SKIP_RECOMPILE=1 ./tools/main-game-blind-playthrough.sh

# Loop until win (default max 12 attempts)
SKIP_ENTER_PLAY=1 ./tools/main-game-blind-until-win.sh

# No mouse/screenshots — requires Editor Play + pipeline eval (not Unity -batchmode)
HEADLESS_UI=1 SKIP_ENTER_PLAY=1 ./tools/main-game-blind-playthrough.sh
```

## Headless limits

This game is **UI-driven**. True headless Unity batch mode does not run the slice harness on this project ([`PROJECT_KNOWLEDGE.md`](../../PROJECT_KNOWLEDGE.md) §10). `HEADLESS_UI=1` means:

- Clicks go through **Editor playtest hooks** (`EditorPlaytestSelectHandCard`, `EditorPlaytestPlaceAtTile`, etc.)
- No **xdotool** / window screenshots
- A **connected Editor** in Play Mode is still required

For overnight win loops, use `main-game-blind-until-win.sh` with `HEADLESS_UI=1` and one Editor instance.