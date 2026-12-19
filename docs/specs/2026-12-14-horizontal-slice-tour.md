# Horizontal slice tour (Editor)

**Purpose:** Let Brian sample the **full game arc** in one sitting without playing every prologue step and every terraform goal.

## Chapters (6)

| # | Enum | What you see |
|---|------|----------------|
| 1 | `Opening` | Fresh contract hunt (real Survey / build loop). |
| 2 | `MidPrologue` | Mid-contract: air, mine, habitats-before-shuttle beat. |
| 3 | `ContractWon` | Prologue victory overlay (contract held). |
| 4 | `TerraformStart` | Post-contract terraform + planet map. |
| 5 | `TerraformMid` | Thawed meters, polar camp, early biosphere. |
| 6 | `LivingPlanet` | Living-planet win tease. |

## What should look different

| Chapter | Banner / UI | World |
|---------|-------------|--------|
| 2 Mid-contract | `PROLOGUE - Step 3`, shuttle countdown | Aquifer, processor, solar, habitat, mine meshes at camp |
| 3 Contract won | Victory overlay → Keep Playing | Same camp, richer build |
| 4 Terraform start | `TERRAFORMING` + planet meters line | Planet map opens; sky still early Mars |
| 5 Terraform mid | `TERRAFORMING` + warmer meters | Greener/brighter sky; founded polar camps on map |
| 6 Living planet | `A LIVING PLANET` victory | Blue-sky end-state look at camp zoom |

Console should log `[MainGameHorizontalSlice] Applied chapter …` once per chapter load.

## How to run

- **Editor:** `Tools > Terraforming > Horizontal slice tour > …` (chapter is stored in EditorPrefs + env so it survives Enter Play Mode domain reload).
- **In Play:** while `MainGameHorizontalSlice.TourActive`, **F10** loads the next chapter (re-bootstraps the run).
- **Harness:** `TT_HORIZONTAL_SLICE=TerraformMid` before play (see `MainGameHorizontalSlice.EnvVar`).

Not shipped in WebGL builds; F10 advance is Editor-only.

## Code

- `MainGameHorizontalSlice.cs` — chapter snapshots after `StartMainGame`
- `MainGameHorizontalSliceMenu.cs` — Editor menus
- Hook: `MainGameController` after `MainGamePerfScenario` apply