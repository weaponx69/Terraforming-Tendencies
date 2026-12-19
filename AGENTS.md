# Agent instructions — Terraforming Tendencies

**Start here.** Cursor loads [`.cursor/rules/`](.cursor/rules/) (`alwaysApply`). The main run is **the game** ([`main-game-not-module.mdc`](.cursor/rules/main-game-not-module.mdc)) — not a side module.

**Do not read [`PROJECT_KNOWLEDGE.md`](PROJECT_KNOWLEDGE.md) cover to cover.** Use this router, then skim only the sections you need.

**Out of scope unless the user names it:** Hostinger, Summer Engine, unrelated global plugins.

## Authority

| Topic | Wins |
|--------|------|
| Plan, milestones, run rules, architecture | [`PROJECT_KNOWLEDGE.md`](PROJECT_KNOWLEDGE.md) — **the only plan/GDD doc** |
| Lore / tone | [`GDD.md`](GDD.md) |

Do **not** create `plans/GAME_PLAN.md`, `docs/ROADMAP.md`, or any second living plan. New design detail → `docs/specs/`; numbered work → **Proposed changes** in PK.

## Default read (pick sections)

| Task | Read in PK |
|------|------------|
| Any gameplay / UI change | **Mars 4X vision** + **Implementation baseline (`80cd35f4`)** + **§0** + **§2** + **Current game** |
| Balance / new building | Above + matching **Proposed changes** / **Mars 4X phased roadmap** row |
| Docs-only | **How we change things** + touched section |
| Unity CLI / bot | **§10** + **§10.1** |
| Perf | **§4.1** + [`rts-perf-budget.mdc`](.cursor/rules/rts-perf-budget.mdc) |

Locked orders (never change without Brian): **Prologue steps 0–6** ([`prologue-step-order-locked.mdc`](.cursor/rules/prologue-step-order-locked.mdc)), **Survey Team snap** ([`survey-team-snap-locked.mdc`](.cursor/rules/survey-team-snap-locked.mdc)).

## Repo architecture (entry points)

```
Assets/
  MainGame.unity              # Gameplay scene
  Scenes/Boot.unity           # WebGL boot
  Scripts/
    MainGame/                 # Authoritative sim (~120 types) — colony, planet, power, hazards…
    UI/                       # HUD, planet map, menus, timeline
    Player/                   # Input, card deck, tile grid
    Tests/                    # EditMode — MainGameColonyTests.cs is the main suite
  Editor/                     # TTFellowshipBuilds, TTWebGLFastBoot, PlayModeTestRunner
tools/
  main-game-ui-playthrough.sh # Player-style verify bot
```

**Orchestration:** [`MainGameController`](Assets/Scripts/MainGame/MainGameController.cs) boots the run and owns camp switches. **Simulation:** [`MainGameColony`](Assets/Scripts/MainGame/MainGameColony.cs). **Hand / cards:** [`CardDeckController`](Assets/Scripts/Player/CardDeckController.cs). Full tables: PK **§2**.

## Standing studio rules

1. **Single plan doc:** Only [`PROJECT_KNOWLEDGE.md`](PROJECT_KNOWLEDGE.md) holds the GDD + roadmap. No parallel plan markdown in the repo.
2. **Approval before gameplay/balance:** Add a numbered item under PK **Proposed changes** (or promote an **M74+** roadmap row). Implement **only** after `Approved: [x]`. Cosmetic fixes Brian names in chat can ship without a new item unless they change balance.
3. **One milestone at a time:** One approved slice per PR; do not bundle unrelated systems.
4. **Unity Play mode:** Never edit `.cs` while the Editor is in **Play** (stale domain reload / lost changes).
5. **Save files:** Never delete or edit the user’s slot JSON under `Application.persistentDataPath` / real `MainGameSlots` paths. Tests use temp folders (`RootOverride`, bot slots).
6. **Compile clean:** After C# changes, `dotnet build MainGame.csproj` and `dotnet build Assembly-CSharp-Editor.csproj` — **0 errors** before you call the task done.
7. **Git:** Do **not** `commit` or `push` unless Brian or the task explicitly asks.
8. **Player surface:** Preserve guided objectives, colonist complaints, and Frostpunk-style clarity (PK **Mars 4X vision**). Deep sim is fine; exposing it as required micro is not.
9. **MainGame only:** Do not revive Colony Acts win paths or fork “prologue-only” mechanics.
10. **Player verify:** Player-visible work needs real UI evidence per [`docs/specs/2026-11-23-player-verification-policy.md`](docs/specs/2026-11-23-player-verification-policy.md) — not compile-only.

## Task router

| You're working on… | Also use | Verify |
|--------------------|----------|--------|
| Gameplay, UI, survey, cards | `player-verify`, `survey-team-no-camera-fly`, `survey-team-snap-locked`, `prologue-step-order-locked`, `rts-perf-budget` | [`tools/main-game-ui-playthrough.sh`](tools/main-game-ui-playthrough.sh) or Brian Play |
| Unity Editor / CLI | PK §10, `unity-cli.mdc` | `unity status` → ready |
| Feature spec | `docs/specs/2026-11-*.md` if one exists | Same as above if shipped |
| Desktop ship | `Assets/Editor/TTFellowshipBuilds.cs` | Produce Win/Mac/Linux binary smoke |
| Pure refactor / comments | — | Build if C# touched |

## How to pick up, implement, and check off work

### 1. Pick up

- Find an **Approved: [x]** item in PK **Proposed changes**, or an **M74+** row Brian has approved in chat.
- Re-read **Conflicts / locks** in that item (prologue order, `IceConsumedPerWeek` = 4, aquifer formulas, locked survey files).
- Skim PK **§2** for files you will touch.

### 2. Implement

- Branch: `cursor/<short-name>-e008` off the branch you were given.
- Change the **smallest** diff that satisfies the acceptance criteria.
- No drive-by refactors; match existing naming and patterns in `MainGame/`.

### 3. Verify

- `dotnet build` both csproj targets — 0 errors.
- Run targeted EditMode tests (usually [`MainGameColonyTests.cs`](Assets/Scripts/Tests/MainGameColonyTests.cs)); add tests if the item lists them.
- If player-visible: Play or the UI bot; capture screenshots under `Assets/Playtest/` when useful.
- Respect perf: `SKIP_ENTER_PLAY=1 ./tools/click-order-diagnostic.sh` when touching input/time-lapse hot paths.

### 4. Check off in PK (after Brian Play or explicit sign-off)

- In the **Proposed changes** item: note **DONE / SHIPPED** + commit hash + test/bot path.
- If the item was an **M74+** roadmap row, mirror the same one-line status under **Current game** or the roadmap table.
- Do **not** check off on compile-only.

## Prologue / main-run step order (LOCKED)

Owner 2026-12-01: steps **0–6** are permanent. **Do not reorder, remove, or merge.** New features must not change step-advance announcements or the second-ice hold without Brian’s explicit approval.

Canonical rule: [`.cursor/rules/prologue-step-order-locked.mdc`](.cursor/rules/prologue-step-order-locked.mdc). Code anchors: [`MainGameColony.StoryCheck`](Assets/Scripts/MainGame/MainGameColony.cs), [`MainGameGuidance`](Assets/Scripts/MainGame/MainGameGuidance.cs), [`MainGameController.StoryCheckAndAnnounce`](Assets/Scripts/MainGame/MainGameController.cs).

**Verified from code (`MainGameData.MainGameSteps = 6`, `BedsGoal = 20`):**

0. **Find first ice** → unlock Ice Aquifer.  
1. **First Ice Aquifer** → unlock Atmosphere Processor.  
2. **Powered Atmosphere Processor + finished Deep-Core** (gate stays on step 2) → unlock Habitat; shuttle timer.  
3. **`BaseBeds() >= BedsGoal` (20)** → unlock power/food/rest; second ice unhold at step 4.  
4. **Second drill + storm power** → storm timer.  
5. **Dust storm survived** with O₂ > 0.  
6. **Contract complete** → Prologue Complete overlay; Keep Playing starts terraform chapter.

**Second-ice hold:** `ShouldHoldSecondaryIce` until step 4 / beds ready. Early survey must explain the gate (`SurveyCompleteHint`).

**Regression tests:** `Guidance_Step3_*`, `ShouldHoldSecondaryIce_*`, `SurveyCompleteHint_*` in [`MainGameColonyTests.cs`](Assets/Scripts/Tests/MainGameColonyTests.cs).

## Wording in chat

Call it **the game / main run / vertical slice**, not “prologue work.” Use “prologue” only for step labels 0–6 or legacy type names (`MainGame*`).