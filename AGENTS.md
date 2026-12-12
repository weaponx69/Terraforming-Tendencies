# Agent instructions — Terraforming Tendencies

**Start here.** Cursor already loads [`.cursor/rules/`](.cursor/rules/) (`alwaysApply`), including [`main-game-not-module.mdc`](.cursor/rules/main-game-not-module.mdc): the main-scene run is **the game**, not a separate module—do not fork parallel mechanics without explicit direction.

**Wording:** In chat with the owner, frame tasks as **game / main run / vertical slice** work—not “prologue work.” Only say “prologue” when naming a file, type, or design step (0–6), and clarify that those names are legacy labels on the shipped loop. Do **not** read [`PROJECT_KNOWLEDGE.md`](PROJECT_KNOWLEDGE.md) cover to cover.

**Out of scope:** Summer Engine MCP/skills, Hostinger, and other global Cursor skills unless the workspace is explicitly that product.

## Authority

| Topic | Wins |
|--------|------|
| Mechanics, architecture, harnesses | [`PROJECT_KNOWLEDGE.md`](PROJECT_KNOWLEDGE.md) |
| Lore / tone / design intent | [`GDD.md`](GDD.md) (not run rules) |

If `PROJECT_KNOWLEDGE.md` and `plans/project_knowledge.md` disagree, follow **PROJECT_KNOWLEDGE.md**.

## Default read (most tasks)

1. **§0** — vertical slice run model + owner script table  
2. **§2** — code map / where logic lives  
3. **Prologue / main-run step order (LOCKED)** in this file and in [`PROJECT_KNOWLEDGE.md`](PROJECT_KNOWLEDGE.md) — do not reorder design steps 0–6  

Optional: **§4** (don't reintroduce), **§10** (Unity CLI), **§10.1** (UI bot).

Balance or narrative changes: add **GDD.md**.

## Task router

| You're working on… | Also use | Verify (if player-visible) |
|--------------------|----------|----------------------------|
| Main game gameplay, UI, survey, cards, perf | Rules: `main-game-not-module`, `player-verify`, `rts-perf-budget`, `survey-team-no-camera-fly` (Survey Team card only), `survey-team-snap-locked` (Survey Team card snap algorithm is frozen), `prologue-step-order-locked` (design steps 0–6 are frozen) | [`tools/main-game-ui-playthrough.sh`](tools/main-game-ui-playthrough.sh) or [`tools/click-order-diagnostic.sh`](tools/click-order-diagnostic.sh) for perf/input |
| Unity Editor / CLI / eval | PK **§10**, rule `unity-cli.mdc` | `unity status` → `ready` |
| Feature design (colonists, DEM, research…) | Matching `docs/specs/2026-11-*.md` only | Same as row 1 if it ships in slice |
| Archived Colony Acts | PK **§3**, §0.2–0.7 (reference) | [`tools/colony-acts-player-bot-cli.sh`](tools/colony-acts-player-bot-cli.sh) only if asked |
| Docs-only / comments / pure refactor | — | Build if C# touched; no Play required |

**Player verify (summary):** One Editor; real UI; evidence (screenshot, `steps.jsonl`, or observed outcome). Compile-only ≠ done. Full policy: [`docs/specs/2026-11-23-player-verification-policy.md`](docs/specs/2026-11-23-player-verification-policy.md). Harness detail: PK **§10.1**.

## Visible files for new work

Design → `docs/specs/`. Plans → `docs/plans/`. Do not add **new** owner-facing docs under dot-prefixed folders (`.summer/`, `.zoo/`). **Exception:** maintain existing [`.cursor/rules/`](.cursor/rules/) for agents.

## Prologue / main-run step order (LOCKED)

Owner request 2026-12-01: the Ice Aquifer step and the Habitat step keep breaking, and this order should be recorded as permanent so it does not keep getting changed. These design steps (0–6; “prologue” is the legacy label on the shipped loop) are **PERMANENT / LOCKED**.

**Do not reorder, remove, or merge steps.** New features must not change this step order, the step-advance announcements, or the second-ice hold. Any change needs Brian's explicit approval.

Canonical always-apply rule: [`.cursor/rules/prologue-step-order-locked.mdc`](.cursor/rules/prologue-step-order-locked.mdc). Canonical code (read; do not “simplify” advance, announcements, or the hold): [`MainGameColony.StoryCheck`](Assets/Scripts/MainGame/MainGameColony.cs) / `StepIsComplete` / `ShouldHoldSecondaryIce` / `ObjectiveText`; [`MainGameGuidance`](Assets/Scripts/MainGame/MainGameGuidance.cs) (`ActionHint`, `StepAdvancedNarration`, `SurveyCompleteHint`, `SurveyTeamHoldWarning`); [`MainGameController.StoryCheckAndAnnounce`](Assets/Scripts/MainGame/MainGameController.cs) and [`MainGameConstruction`](Assets/Scripts/MainGame/MainGameConstruction.cs) (must call `StoryCheckAndAnnounce`, never `StoryCheck(new List<string>())` on a path that can leave step 2).

Verified from current code (`MainGameData.MainGameSteps = 6`):

0. **Find first ice.** Completes when `AnyRevealedIce()` is true. On advance: record first-ice tiles if needed; unlock Ice Aquifer (`MainGameBuildingId.Aquifer`); go to step 1. Announcement: “Ice found. The corporation unlocked Ice Aquifer cards.”

1. **First Ice Aquifer.** Completes when `AnyCompleteAquiferReachingIce()` is true — a finished Ice Aquifer within `MainGameData.HarvestRange` (3) tiles of revealed ice. Building display name **Ice Aquifer** (hand card **Water Ice Aquifer**): 16 materials, 2 build weeks. On advance: unlock Atmosphere Processor (`MainGameBuildingId.Oxygen`); go to step 2. Announcement: “First drill online. Build and power the Atmosphere Processor, then a Deep-Core Mining Laser.”

2. **Atmosphere Processor, then the Deep-Core Mining Laser gate.** `StepIsComplete(2)` is `AnyPoweredOxygen()` (a finished, powered Atmosphere Processor). `StoryCheck` still does **not** leave step 2 until `HasFinishedMaterialsMine()` is also true. That Deep-Core gate stays on step 2; it is not a new step number and must not be turned into a step-number shuffle. `AsksForMaterialsMine()` is step 2 and a powered Atmosphere Processor and no finished materials mine. Atmosphere Processor: 14 materials, 1 build week. Deep-Core Mining Laser: `MineMineralCost` 12, `MineHarvestPerWeek` 8, placed on a surveyed Minerals pad. On advance (processor **and** a finished Deep-Core): unlock Habitat Domes (`MainGameBuildingId.Habitat`); if `ShuttleLandWeek < 0`, set `ShuttleLandWeek = Week + MainGameData.MainGameShuttleWeeks` (3); go to step 3. Announcement: “Deep-Core is online. Fit more bunks in the ship or place Habitat Domes until you have 30 beds for the shuttle crew. Second ice stays hidden until those beds are ready.” This note **must** appear when the Deep-Core finishes (`StoryCheckAndAnnounce` from construction complete and from `RefreshHandUnlocks`). Do not discard the `StoryCheck` log on that path. The shuttle countdown is not a separate step.

3. **Habitat Domes / ship bunks (30 beds) before the shuttle.** Completes when `BaseBeds() >= 30` (`MainGameData.BedsGoal`, Brian t89u; was 20). Habitat Domes: 10 beds each, 12 materials, 1 build week. The Starship starts with 12 bunks that count as beds (t84u); three Crew Quarters bays (+6 each) or two Domes also reach 30. Habitat upgrade bonuses do not count. Hand card: **Modular Habitat Dome**, or fit Crew Quarters in the cutaway. On advance: unlock Solar Array, Windmill, Solar Greenhouse, and Urban Green Commons; go to step 4; call `EnsureSecondIceSurveyTarget()` and `RefreshSecondIceTiles()`. Announcement: “Shuttle window handled. Survey and drill the second ice field.”

**Second-ice hold (while `MainGameStep < 4`):** `ShouldHoldSecondaryIce` keeps non-first ice/glacier pads hidden until step 4. Surveys must not reveal them. The aquifer ghost for that pad stays off (`ShouldShowAquiferGhost`). If a Survey Team is sent after first ice is already found and before step 4, `SurveyCompleteHint` / `SurveyTeamHoldWarning` must tell the player what to build first (Deep-Core Mining Laser and/or Habitat Domes). Do not fail silently with “keep exploring,” and do not claim “ice found” when the second pad was held.

4. **Second Ice Aquifer.** Completes when `SecondIceDrill()` is true — a finished Ice Aquifer that reaches non-first ice, placed within `HarvestRange` (3) tiles of the newly found ice. Leaving step 4 also requires `PowerBesideOxygen()` (Windmill or Solar Array within 2 hex of the Atmosphere Processor). If the second drill is done but storm power is impossible (`!ReadyForStormChapter()`), the contract is cancelled. If power can still be placed, stay on step 4. On advance: if needed, set `StormLandWeek = Week + MainGameData.MainGameStormWeeks` (2); go to step 5. Announcement: “Second drill done. Storm incoming: storm power, stock AIR, protect Faith.”

5. **Dust storm.** Completes when `StormLandWeek` is set, `Week >= StormLandWeek + MainGameStormWeeks` (2), and `Oxygen > 0`. On advance: `DustStormActive = false`; `MainGameStep = 6`. Announcement: “Storm survived. Contract complete.”

6. **Contract complete** (`MainGameStep >= MainGameData.MainGameSteps`).

### Regression checklist

- When the Deep-Core Mining Laser finishes, the step-advance note shows (place Habitat Domes or fit Crew Quarters; second ice stays hidden until 30 beds). Do not discard the `StoryCheck` log.
- The step 3 hint and objective tell the player to place Habitat Domes or fit Crew Quarters until beds reach 30, and that second ice stays hidden until then.
- Second ice stays held (`ShouldHoldSecondaryIce`) until `TotalBeds() >= 30` and the run is on step 4.
- A Survey Team sent early explains what to build first, instead of a silent fail or a false “ice found.”

### Tests that cover this

In [`Assets/Scripts/Tests/MainGameColonyTests.cs`](Assets/Scripts/Tests/MainGameColonyTests.cs):

- `Guidance_Step3_TellsPlayerToBuildHabitatsAndThatSecondIceIsHeld`
- `ShouldHoldSecondaryIce_StillHoldsOnStep3UntilBedsReady`
- `SurveyCompleteHint_WhileHabitatsNeeded_TellsPlayerToBuildDomes`
- `SurveyCompleteHint_WhileDeepCoreNeeded_TellsPlayerTheGate`
- `SurveyCompleteHint_AfterStep4_DoesNotClaimHold`
- `SurveyCompleteHint_OpeningIceHunt_DoesNotClaimSecondIceHold`
