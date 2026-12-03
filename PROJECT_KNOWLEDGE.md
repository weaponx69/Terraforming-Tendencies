### Terraforming Tendencies — Project Knowledge & Architecture Notes

**Agents:** Do not read this file end-to-end. Start at [`AGENTS.md`](AGENTS.md) (task router). Default skim: **§0** + **§2**, plus **How we change things**, **Current game**, **Open bugs**, and **Proposed changes**. Cursor rules (`vertical-slice`, `player-verify`, `rts-perf-budget`, `prologue-step-order-locked`, `survey-team-snap-locked`) load automatically.

**📚 Central Hub Documentation**
* **Agent entry:** [`AGENTS.md`](AGENTS.md)
* **Game Design Document (lore / mechanics intent):** [GDD.md](GDD.md) — lore only; **this file wins** on run rules
* **Visual Scripting & C# Refactoring:** [.zoo/rules/UnityVisualScripting-conversion.md](.zoo/rules/UnityVisualScripting-conversion.md)
* **AI Unity CLI Automation:** **§10** and [.zoo/rules/UnityCLI-Automation.md](.zoo/rules/UnityCLI-Automation.md)
* **RTS / main-thread FPS guardrails:** [`.cursor/rules/rts-perf-budget.mdc`](.cursor/rules/rts-perf-budget.mdc) (summary **§4.1**)

If this file and `plans/project_knowledge.md` disagree, follow **this file**.

**This file is the plan.** Do not create a new plan document (no `plans/GAME_PLAN.md` or similar). Leave `plans/project_knowledge.md` alone — it is an older copy. New work is a numbered item under **Proposed changes**; game code waits for Brian to mark that item approved. See **How we change things**.

**Visible files:** New designs go in `docs/specs/`. Do not add a second living plan. Do not write owner-facing docs under a folder or file whose name starts with `.` (`.summer/`, `.cursor/`, and the rest) except maintaining [`.cursor/rules/`](.cursor/rules/). See [`AGENTS.md`](AGENTS.md).

---

## 0. Authoritative Run Model — vertical slice (today: “MainGame”)

**The MainGame is not a separate mini-game or permanent “MainGame module.”** It is the **vertical slice** of Terraforming Tendencies: the same loop the full game will ship (planet surface, sector deposits, survey-as-puzzle, typed resources, cards, placement, build weeks, End Week, corporate pressure). Scripts and types still live under `MainGame/` and `MainGameController` because that slice shipped first — **new work should generalize those patterns**, not fork parallel “Acts-only” or “prologue-only” mechanics unless explicitly archiving legacy code.

**Agents:** [`AGENTS.md`](AGENTS.md) router; [`vertical-slice-not-module.mdc`](.cursor/rules/vertical-slice-not-module.mdc) (`alwaysApply`). In owner chat, call this **the game / main run**, not “prologue work”; `MainGame*` paths are legacy names for the authoritative run.

**One-sentence game:** Frostpunk 2–like opening contract on a flat hex board — find ice, drill it, power an Oxygen Processor, house the shuttle, survive the dust storm — via **cards** and **End Week** (O2 / beds / power pressure). Survey exploration should play as a **spatial puzzle** (Blue Prince–like), not casual fog-clear. **Future:** same run model widens (more sectors, planet pick at start); the slice is the prototype, not an isolated tutorial.

**Verification:** Player-style runs through this slice ([`docs/specs/2026-11-23-player-verification-policy.md`](docs/specs/2026-11-23-player-verification-policy.md), [`tools/main-game-ui-playthrough.sh`](tools/main-game-ui-playthrough.sh)) count as verifying **the game**, not a optional side quest. **Agents resuming automation:** read **§10.1** before changing the bot or claiming until-win is done.

**Source of truth:** Unreal `TerraformTendencies` MainGame (`TTStory` / `TTColony`). Spec: [`docs/specs/2026-11-18-unity-unreal-prologue-clone-design.md`](docs/specs/2026-11-18-unity-unreal-prologue-clone-design.md). Plan: [`docs/plans/2026-11-18-unity-unreal-prologue-clone.md`](docs/plans/2026-11-18-unity-unreal-prologue-clone.md).

**Colony Acts (Combolands Materials quotas / adjacency combos / Terra-Coins) is ARCHIVED** — code may remain but must not `BeginRun` when [`MainGameController`](Assets/Scripts/MainGame/MainGameController.cs) is active.

### Owner scripts (MainGame)
| Role | Script |
|------|--------|
| MainGame sim (week, O2, steps) | [`MainGameColony`](Assets/Scripts/MainGame/MainGameColony.cs) |
| Scene boot / board sync | [`MainGameController`](Assets/Scripts/MainGame/MainGameController.cs) |
| Constants / buildings | [`MainGameData`](Assets/Scripts/MainGame/MainGameData.cs) |
| Research projects (week costs / unlocks) | [`MainGameResearch`](Assets/Scripts/MainGame/MainGameResearch.cs) on `colony.Research` |
| Card ↔ building map | [`MainGameCardMap`](Assets/Scripts/MainGame/MainGameCardMap.cs) |
| Survey paint trail | [`MainGameDroneScan`](Assets/Scripts/MainGame/MainGameDroneScan.cs) |
| Survey Team day job + anim | [`MainGameSurveyMission`](Assets/Scripts/MainGame/MainGameSurveyMission.cs) |
| Typed resource stocks + mine harvest | [`MainGameResourceId`](Assets/Scripts/MainGame/MainGameResourceId.cs), [`MainGameMineExtractor`](Assets/Scripts/MainGame/MainGameMineExtractor.cs), [`MainGameHarvestDrones`](Assets/Scripts/MainGame/MainGameHarvestDrones.cs); extractors: Deep-Core / Basalt / **Gas Well** / **Iron Ore Extractor** |
| Objective / AIR / End Week HUD | [`MainGameHUD`](Assets/Scripts/UI/MainGameHUD.cs) |
| Hex snap (shared) | [`ColonyTileGrid`](Assets/Scripts/Player/ColonyTileGrid.cs) |
| MainGame-gated hand | [`CardDeckController.RebuildMainGameHand`](Assets/Scripts/Player/CardDeckController.cs) |

**v1 delta vs Unreal:** Steel/Concrete/builder pool not ported — builds spend **Materials** (the Minerals stock: `MainGameData.MineralCost` / `MineMineralCost`) and take **BuildWeeks** plus haul weeks from the nearest finished building (`MainGameData.HaulWeeks`, `TryPlace` + End Week). A closer finished building shortens a job already underway. Landing seeds `StartingMinerals` (**108**). Storm power is a **Windmill** or **Solar Array** within 2 hex of the Atmosphere Processor; Solar Arrays go dark in the dust storm, Windmills do not. Camp is a virtual energy source until the storm (`CampEnergyGeneration` 8 per End Week). During the storm, camp is dark and only non-solar generators count as sources. Needs-power buildings look for a finished-building path at most 2 tiles to a source (3 with Longer Power Reach). HUD shows camp/grid energy status. Mines are **ghost-placed** on deposits (never auto-build). The first Deep-Core Mining Laser is required at the end of step 2. See **Current game** for the building table, the Materials budget, food and beds, and the HUD layers.

**Planet surface (2026-11-22):** Easy shape is still `PlanetConfig.Heightmap`. Hills and valleys are the terrain photo `Albedo.jpg` plus `NormalFromDEM.png` (assigned, not the soft `GroundMacro` tint). Dust is the repeating regolith `DetailAlbedo` / `DetailNormal` at `DetailTiling` 32. The dust normal scale is 0.35 so grit does not replace those landforms. **Import cap 2048** on hero albedo/normal; **global texture streaming** on PC/Mobile quality (planet maps flagged in importer — see `Assets/Art/Planets/Easy/SOURCES.md`). Spec: [`docs/specs/2026-11-21-planet-surface-dem-design.md`](docs/specs/2026-11-21-planet-surface-dem-design.md). Plan: [`docs/plans/2026-11-21-planet-surface-dem.md`](docs/plans/2026-11-21-planet-surface-dem.md). Grounding: `ColonyTileGrid.SampleGroundY` / `ApplyGroundY` / `CellToWorldOnGround`.

**Playability (2026-11-18 blind playtest):** MainGame completes step 0→6 with End Week. HUD owns the top of the screen. The old Acts supplies bar, top resource strip, weeks panel, objectives panel, and center debug plate are gone from the scene. The hand-built card slots, menu button, and minimap frame stay in the scene because play still uses them, and they are saved inactive so they do not draw before Play. MainGame HUD is built in code. Board seeds ≥2 ice pads; step-4 aquifer must reach the *new* ice. Screenshots under `Assets/Playtest/` (visible folder; not under `.summer/`).

**Survey Team camera:** Playing the **Survey Team** card must **not** auto-pan the camera (player pans manually). Other cards unchanged. [`.cursor/rules/survey-team-no-camera-fly.mdc`](.cursor/rules/survey-team-no-camera-fly.mdc).

**Survey Team card snap (locked 2026-11-30):** Owner confirmed working. Do **not** change this algorithm. Canonical always-apply rule: [`.cursor/rules/survey-team-snap-locked.mdc`](.cursor/rules/survey-team-snap-locked.mdc). Code: [`MainGameDroneScan`](Assets/Scripts/MainGame/MainGameDroneScan.cs), [`MainGameIceMarkers`](Assets/Scripts/MainGame/MainGameIceMarkers.cs). Card click still calls `PulseAllUnrevealedSurveyMarks` then `PulseActiveSurveyObjectives` (order locked), but as of 2026-11-30 those highlight the **ground** under the snapped `?` (`ShowSurveySnapGround`, blue disc so the yellow `?` stays readable, no collider). Owner 2026-11-30 6:55 AM: **no `?` bounces at all**, including idle ice bob and Orbital Scan extra ping height. It draws a straight camp line (`widthMultiplier` 0.85, 2-point, full-alpha `pinColor`) at the nearest uncovered `?` as a **hover preview only** (`TryHoverSnapSurveyTile` + `DrawPinnedSurveyTargetLine`; no `BeginPaintTowardMark`, no warp). While awaiting commit, the line follows whichever uncovered `?` is nearest the cursor in screen pixels (`TryGetNearestUnrevealedSurveyTileToScreen`); it must not freeze on the first/closest one. A click while the line is snapped (`selectedMarkGoal >= 0`) **selects** that snapped `?`, not a different nearby `?`. Only if nothing is snapped yet does a `?` click test run. That click sets `surveyMarkLocked` and `pendingStartSearchOnSelectedMark`, does **not** call `BeginPaintTowardMark`, does **not** warp, and does **not** enter paint, so a later click does not add a trail lag. It does call `TrySendTeamToMark`; when the camp-to-`?` path is applied and the route contains that `?`, `ConfirmPaint(1)` starts the Survey Team search. Hover stops retargeting once locked. If the `?` cannot be reached, the lock clears and the player can snap to another `?`. Owner 7:30 AM 2026-11-30: the click must also start the team, not only select. `LateUpdate` must draw that line while `AwaitingMarkPick` **or** `ScanMode`. No camera fly, no per-frame warp, no xdotool in the game. Do not hide the pinned line on UI or after `ApplyMarkPath`.

**Autonomous colonists (2026-11-30):** 12 named colonists land (traits Builder/Engineer/Surveyor/Scientist/Grower/Hauler/Generalist), the shuttle adds 6; `Colonists` stays a count and Satisfaction is the average morale. A job board staffs pads all-or-nothing (pads wait and log why), and daily food/rest/waste settle on End Week. The Survey Team volunteer check (2 people + rations) runs in `MainGameSurveyMission.BeginFromCard` **before** the locked `ArmSurveyFromCard`; the locked snap/select/start-search click is unchanged. No operator gate on AP/aquifer production. Water is small (1 per colonist per week): Command Post reclaimer, recycled waste, then only ice left above next week's Atmosphere Processor ice, after the processor took this week's; thirsty colonists lose morale and can't volunteer. A Recycler is skipped. Early warnings (`ForecastAlerts`, once per week per warning unless worse) go to the week log as `Heads up: …`, the week briefing, one bottom-left corner note at a time, and the top of the stats panel (NEEDS / CREW / `!` lines above GUIDE, plus a JOBS block); the volunteer names are prepended to the locked arm's note. One map dot per colonist ([`MainGameColonistDots`](Assets/Scripts/MainGame/MainGameColonistDots.cs); not walking avatars) sits on their job tile, glides on the colony clock, snaps on End Week, and hides while the Survey card is armed. Colonists homed at the Command Post stay hidden inside the hull (not on the roof) and only appear when they leave; they disappear again when they arrive back. Code: [`MainGameColonists`](Assets/Scripts/MainGame/MainGameColonists.cs). Spec: [`docs/specs/2026-11-30-autonomous-colonists-design.md`](docs/specs/2026-11-30-autonomous-colonists-design.md).

**Time-lapse:** [`MainGameTimeLapse`](Assets/Scripts/MainGame/MainGameTimeLapse.cs) drives `Time.timeScale` (default **paused** = 0; 1× ≈ 20s/week) so anims/builds/weeks share one clock. Banner `II 0.5x 1x 2x 4x`; **Space** toggles pause. **Arming a hand card or placing a building never starts or resumes the clock** (Brian t647u, 2026-12-02; the old `ResumeForHandPlayUnlessBriefing` is gone). The clock runs only from Space, the speed buttons, the third-play day step, or a dismissed briefing that is not a day-step report. **There is no End Shift button** (removed, Brian t654u, 2026-12-02: it made the other time advances useless); a shift now ends only when the week bar completes. **A Survey ✓ does not start the clock** (Brian t654u): it is a normal play, so the search days move only when time moves. An automatic week-end report still resumes the speed you had, and a day-step report stays paused (t652u). **Pause menu:** `MainGame.unity` has no pause menu, so [`MainGamePauseMenuBootstrap`](Assets/Scripts/MainGame/MainGamePauseMenuBootstrap.cs) builds one at runtime: a **Menu (Esc)** button at the top right, and Esc opens a panel with the volume sliders, the research ladder, Resume and Quit. While it is open Space does not resume the clock. Esc still cancels a placement ghost first. **Survey Team** card: stays in the hand whenever the team is free (not only on step 0 / step 4). Play → paint up to **5** tiles → green ✓ → **3 colony days** tick, then reveal. While the team is searching the card leaves the hand; if time is paused the days do not move — hit **1x** or **Space**. Paint clicks use the player camera. A new stroke can start on the camp or on any tile of a path already surveyed, and the next tile of that stroke still has to touch the last one. **Orbital Scan** (company hire, **`OrbitalScanEnergyCost` energy** from the camp pool — not minerals) seats while unrevealed ice remains: it pings the nearest ice with a pulsing yellow ? and a direction from camp; it does not clear fog. **Research** card seats when no project is Active and a Tier‑2 id is still locked: play opens the pause **research ladder** to pick a project (week costs via `MainGameData.ResearchWeeks`); Tier‑1 Connected Power starts unlocked. Pause (Esc / Menu) always shows the ladder in MainGame — active + weeks remaining, locked Tier‑2+, and Begin when no Active. Completions tick on End Week (`Research.TickWeek`). Walking crew and harvest drones are hidden for now; the build-over-time and the dirt road stay. ([`MainGameSurveyMission`](Assets/Scripts/MainGame/MainGameSurveyMission.cs); spec [`docs/specs/2026-11-19-prologue-survey-team-design.md`](docs/specs/2026-11-19-prologue-survey-team-design.md)). Card stays in hand until ✓. Searched hexes stay dark; a dirt road runs from the Command Post along the trail ([`MainGameSearchedTiles`](Assets/Scripts/MainGame/MainGameSearchedTiles.cs)). Deposits stay **?** until searched ([`MainGameResourceFog`](Assets/Scripts/MainGame/MainGameResourceFog.cs)); a surveyed deposit then shows a see-through low-poly silhouette of the building card that belongs there (cached site mesh, not the full Tripo prefab), and that ghost leaves as soon as the building is placed (scaffolding stays until the weeks finish). The Oxygen Processor makes 12 air a week so the camp stays ahead of the 18 people after the shuttle (half a unit each) ([`MainGameRevealGhosts`](Assets/Scripts/MainGame/MainGameRevealGhosts.cs)). Playing that card builds it over its **BuildWeeks** on the colony clock ([`MainGameConstruction`](Assets/Scripts/MainGame/MainGameConstruction.cs)). **Every building uses scaffolding.** The mesh stays on the pad; orange scaffolding stands until the weeks (or the non-prologue build timer) finish, then comes down. Nothing rises out of the ground ([`ConstructionScaffold`](Assets/Scripts/Units/ConstructionScaffold.cs)). No construction crew walks out. Water Ice Aquifer keeps the drill-rig mesh ([`WaterIceAquiferMeshBuilder`](Assets/Scripts/Units/WaterIceAquiferMeshBuilder.cs)) when the build finishes, on the same pad it was placed. Command Post does **not** auto-spawn a gather drone. Aquifer places by ice range (not Acts WaterDeposit geology).

**Main menu and save slots (Brian t656u, 2026-12-02; uncommitted):** the game now opens on a main menu: navy and orange arcade look (starfield, a Mars-like planet, slanted buttons with hover, the Dogfish title font), with New Game, Continue and Quit. The menu is an **overlay built inside the game scene** by [`MainMenuUI`](Assets/Scripts/UI/MainMenuUI.cs) (art in `MainMenuArt.cs`), not a separate scene, because the game's helpers (controller, HUD, minimap, climate stages) create themselves once at startup and a separate Main-Menu scene would start the game without them. `Assets/MainGame.unity` is now build scene 0 (the old `Terraforming-Tendencies` scene that the old Start button loaded is not the game). **Save slots:** [`MainGameSaveSlots`](Assets/Scripts/MainGame/MainGameSaveSlots.cs), three JSON files in `Application.persistentDataPath/MainGameSlots`. New Game shows the slot picker (Empty, or colony name, shift, status, date) and asks before overwriting. **What a slot really stores is progress metadata only** (colony name, prologue step, shift, status, saved date), refreshed whenever a shift ends. **The colony itself is not saved**, so Continue cannot restore a game: it starts the prologue fresh in that slot and says so in a note. A full snapshot (buildings, crew, stock, fog, survey) is a separate, large job: see **item 16** (approved t659u, not built yet). The prologue-complete "Main Menu" button reloads the game scene and puts the menu back, replaying the startup helpers. **Editor:** Tools > Terraforming > Show Main Menu On Play (default on); the playtest scripts turn it off first (`EditorPrefs` key `TT_ShowMainMenuOnPlay`) or set `MainGameSaveSlots.SkipMenuOnBoot`. Space and Esc are ignored while the menu is open. Known gap: the in-game pause menu has no Main Menu button yet.

**Building meshes (2026-11-21):** Every themed building that was a Unity primitive (`Placeholder Visual`) now has a baked mesh on the prefab, under `Assets/Units/Buildings/Themed/SiteMeshes/`. The Deep-Core Mining Laser is a pit with a gantry, not a standing cylinder. The Command Post prefab uses that same low habitat mesh (`CommandPost.asset`); Building_02 is turned off. The Habitat card uses `HabitatDomes.asset`: a living dome joined to a smaller airlock, with cyan windows, a door, and an antenna, sized to one hex (about 3.7 m across) so a neighbor does not sit inside it. The old Tripo mesh on that prefab is turned off. The Habitat placement ghost uses that same dome mesh and a see-through material (`Habitat Ghost Variant`); the old solid Tripo ghost is turned off. The Oxygen Processor uses `OxygenProcessor.asset`: a plant hall, two cyan tanks, and a short stack, also inside one hex. Its placement ghost is that same mesh, see-through (`Oxygen Processor Ghost Variant`); the stretched Tripo monolith is turned off. Right-click or Escape puts a placement ghost away. Escape does not open pause while that ghost is up. [`ColonyGroundMesh`](Assets/Scripts/Units/ColonyGroundMesh.cs) leaves a child named `Building Mesh` alone.

**Colonist contract (2026-11-22):** Cards still aim a job at a tile. Colonists build it and run terraforming only while satisfaction is at least 40. The corporation cancels at satisfaction 0, faith 0, or a dust storm with no air. Faith falls on a week the current step does not advance. HUD shows satisfaction, whether the crew is working, and faith. A stats panel on the right lists the week's jobs and all six prologue goals, with beds, air, ice, and minerals on hand. A hand card that costs more minerals than are on hand stays visible and grey, and cannot be played, until the stock covers it. Aiming a card that can be paid shows whether that pad can be built and the mineral cost against the stock. A mine ghost locks to the surveyed deposit it is aimed at, and the click builds that same pad. At the start of the run Mara Voss comes on, names the first job, and the clock waits until Continue. After each End Week a person reports what moved and what is needed next, and the clock waits until Continue: Mara Voss when the crew worked, Ivo Pell when the week slipped, and Auditor Kline in a cutscene when the storm hits or the corporation cancels. Survey hints stay a corner note and do not bring that person back. Once the prologue is already complete, later weeks do not open the report again. A cancelled contract ends the run: the clock stays stopped, cards and End Week do nothing, and New game reloads the scene. Spec: [`docs/specs/2026-11-21-colonist-corp-contract-design.md`](docs/specs/2026-11-21-colonist-corp-contract-design.md).

**Design intent (2026-11-20):** Not casual — Frostpunk 2 tone. Survey Team ground capsules = **spacesuit people** (placeholder art). Survey = puzzle routing (Blue Prince–like). Resources stay **individual stocks**; **planet type** chooses which exist via `PlanetConfig` deny-list (`DenyMinerals` / `DenyGas` / `DenyIron` / `DenyRegolith`; missing = allow all); **future** pre-run planet select. Mine-on-deposit (`MainGameMineExtractor`) credits typed stocks on End Week (8/wk) + Survey-style harvest drones. Specs: [`docs/specs/2026-11-20-individual-resources-design.md`](docs/specs/2026-11-20-individual-resources-design.md), [`GDD.md`](GDD.md) § Current design decisions.

### Archived — Colony Acts (do not treat as run model)
| Role | Script |
|------|--------|
| Acts, weeks, score, win/fail | [`ColonyActManager`](Assets/Scripts/Player/ColonyActManager.cs) — **archived** |
| Tile grid / join snap | [`ColonyTileGrid`](Assets/Scripts/Player/ColonyTileGrid.cs) |
| Hand draw / consume card | [`CardDeckController`](Assets/Scripts/Player/CardDeckController.cs) |
| Free ground place (cards) | [`BuildBuildingCommand`](Assets/Scripts/Commands/BuildBuildingCommand.cs) + [`BottomBarActionsUI`](Assets/Scripts/UI/Containers/BottomBarActionsUI.cs) |
| Power place-gate | **Retired** — place freely; power raises production to full rate |
| Power efficiency | [`BaseBuilding.ProductionEfficiency`](Assets/Scripts/Units/BaseBuilding.cs) — unpowered **20%**, powered **100%** |
| Between-Act shop | [`BetweenActShopUI`](Assets/Scripts/UI/BetweenActShopUI.cs) — congratulatory Terra-Coin depot (exact large fonts) |
| Card disasters | [`ColonyActDisaster`](Assets/Scripts/Player/ColonyActDisaster.cs) + [`NaturalEventManager.TriggerStrike`](Assets/Scripts/Environment/NaturalEventManager.cs) — stronger plays roll for meteors; `DamageRules` on during Acts |
| Weeks left (left HUD) | [`WeeksLeftUI`](Assets/Scripts/UI/Containers/WeeksLeftUI.cs) |
| Colony Acts panel (right) | [`ActiveObjectivesUI`](Assets/Scripts/UI/Containers/ActiveObjectivesUI.cs) — scrollable (wheel while hovered; camera zoom yields); Corp quota + terraform lead |
| Dev full-run demo | [`ColonyActsDevDemo`](Assets/Scripts/Player/ColonyActsDevDemo.cs) — Editor / DEVELOPMENT **cheat** smoke (grants quota/climate) |
| Dev player bot | [`ColonyActsPlayerBot`](Assets/Scripts/Player/ColonyActsPlayerBot.cs) — **teach + edge-case** bot (Watch / Stress); narrates plays to Console + Acts banner; CLI [`tools/colony-acts-player-bot-cli.sh`](tools/colony-acts-player-bot-cli.sh) |
| Building nameplates | [`BuildingNameHoverLabel`](Assets/Scripts/UI/Components/BuildingNameHoverLabel.cs) — 14pt, hover only |
| Sector travel / names | [`SectorTravelUI`](Assets/Scripts/UI/Containers/SectorTravelUI.cs) (~18pt labels + Q/E) + **Q/E** in [`PlayerInput`](Assets/Scripts/Player/PlayerInput.cs) |
| Tile snap / place SFX | [`AudioManager`](Assets/Scripts/Audio/AudioManager.cs) (`PlayTileSnapSound` / `PlayPlaceClickSound`) |
| Pause Music / SFX sliders | [`PauseMenuUI`](Assets/Scripts/UI/PauseMenuUI.cs) (runtime under `Menu Panel`; prefs `tt_music_volume` / `tt_sfx_volume`) |

---

## Vertical slice (locked 2026-12-01)

Brian t618u (2026-12-01): "I think I'm happy with this vertical slice/MVP. We need to base the rest of the game based on it now." From this date the slice below is the **reference build**. The rest of the game grows from it. Nothing here changes without Brian's approval, and the locked step order and the Survey Team snap stay locked as before.

**What the slice is** (all built and bot-verified; Brian's Play checks are still listed under **Awaiting Brian's Play check**):
- **Prologue, locked steps 0–6:** find first ice, first Ice Aquifer, Atmosphere Processor then Deep-Core gate, Habitat Domes to 20 beds, second Ice Aquifer plus power, dust storm, contract complete. About 19 weeks in a bot run. `StoryCheckAndAnnounce` and the second-ice hold are part of the lock.
- **Colonists say exactly what they need** (approved design rule): food, beds, rest seats and overtime complaints each name the shortage and the fix, speak once per change, and wait behind briefings.
- **Overtime complaint:** level 1 at fatigue 65 with no relief; level 2 at fatigue 80 and still working.
- **Skill-based auto rotation:** at fatigue 65 a tired shift worker hands off to the best-skilled free colonist of the right type. A Generalist covers a Greenhouse at half yield. Notes say who swapped and how they will do.
- **Skills 1–4 (Rookie, Trained, Veteran, Expert):** yield is base × skill / 2; shift fatigue is 20 / 15 / 10 / 5 a week.
- **Request crew:** Command Post right-click after the shuttle lands. All 7 types, 8 Materials, 2 weeks, max 2 per type and 6 total, arrive as Veteran, need a free bed and 3 weeks of food.
- **XP and skill upgrades:** each colonist earns their own XP from work (2 for a matching shift, 1 for cover, building or surveying). Training costs 5 / 8 / 14 XP. The player picks who.
- **Upgrade screen at every juncture:** opens paused after each locked step from 1 on and after each terraform goal. `EnqueueUpgradeJuncture(id)` is the hook.
- **Building upgrades** (from step 3): two tiers, Materials plus one colonist's XP. Atmosphere Processor gets air only (ice use stays 4). Aquifer harvest and Command Post seats are not upgradable.
- **Terraform chapter** (after Keep Playing on the Prologue Complete panel): air 0.30 atm, then 0°C (plants need 5°C), then liquid water 5%, then first outdoor plants. Heat from powered Atmosphere Processors and Windmills. About 17–22 weeks. Meters show on the banner and GOALS list.
- **Click-to-dismiss speech bubbles,** queued with a count; deposit labels hide behind them.

**Core loops and systems the rest of the game must reuse and stay consistent with** (do not fork parallel mechanics):
1. **Shift loop** (was the week loop; Brian t627u, 2026-12-02): cards aim a job at a tile, colonists build and run it, **End Shift** settles food, beds, rest, power, climate and XP. The tick is still the same length and rules; only the player-facing name changed. The HUD shows something like "Shift 4 — Round 7" (or shift number alone during the prologue). The player can pause and speed up. Internal names such as `EndWeek` stay until a later rename is approved. The in-world calendar does not advance on each shift; it jumps at each terraform-round Upgrade screen (item 12, section J).
2. **Goal ladder → juncture:** a goal is a numeric or boolean check evaluated in End Shift. Finishing one gives a narration line (Mara briefing), one `EnqueueUpgradeJuncture(id)`, and a new objective. Goals complete in order; meters may move early. Today: locked steps 0–6, then `TerraformMilestone` 0–4.
3. **Colonist model:** 7 types (Builder, Engineer, Surveyor, Scientist, Grower, Hauler, Generalist), skill 1–4, personal XP, fatigue, hidden-in-hull when home. New roles slot into this model; they do not add a second crew system.
4. **Shortage voice:** every new shortage uses the complaint system (named colonist, specific need, once per change, forgotten when solved). No silent failure states.
5. **Upgrade economy:** XP is per colonist and is the scarce resource; Materials is the building currency. Only Materials pays for buildings; Iron, Gas and Regolith do not (item 2, undecided).
6. **Survey as puzzle:** `?` marks, Survey Team routing and reveal radius, deposits at least 2 hexes apart, one `?` per cluster. Locked files stay locked.
7. **Resource rules:** ice → Atmosphere Processor (4 a shift, never changed) → air; Aquifer harvest formula fixed; Command Post seats fixed. Climate is colony meters (air atm, °C, water %), not the old Acts Supplies.
8. **UI layers:** banner objective, yellow hint, white notes, complaint bubble, Upgrade panel, briefing cards. A new feature uses these layers. It must not cover them, and the hint must match the objective.
9. **Verification:** EditMode tests per rule, bot run to the win, screenshots in `Playtests/<date>/verifyN/`, then Brian's Play check. PK is the only plan.
10. **Prologue end (Brian t654u, 2026-12-02):** step 6 no longer reads as the end of the game. The overlay says **PROLOGUE COMPLETE** and offers **Keep Playing** (closes the panel, the terraform chapter begins, the clock stays **paused**) and **Main Menu** (loads the `Main-Menu` scene). No Restart or Quit there; a contract loss still shows the old Game Over with Restart/Quit. Later terraform rounds begin from Keep Playing.

## Prologue / main-run step order (LOCKED)

Owner request 2026-12-01: the Ice Aquifer step and the Habitat step keep breaking, and this order should be recorded as permanent so it does not keep getting changed. These design steps (0–6; “prologue” is the legacy label on the shipped loop) are **PERMANENT / LOCKED**.

**Do not reorder, remove, or merge steps.** New features must not change this step order, the step-advance announcements, or the second-ice hold. Any change needs Brian's explicit approval.

Canonical always-apply rule: [`.cursor/rules/prologue-step-order-locked.mdc`](.cursor/rules/prologue-step-order-locked.mdc). Canonical code (read; do not “simplify” advance, announcements, or the hold): [`MainGameColony.StoryCheck`](Assets/Scripts/MainGame/MainGameColony.cs) / `StepIsComplete` / `ShouldHoldSecondaryIce` / `ObjectiveText`; [`MainGameGuidance`](Assets/Scripts/MainGame/MainGameGuidance.cs) (`ActionHint`, `StepAdvancedNarration`, `SurveyCompleteHint`, `SurveyTeamHoldWarning`); [`MainGameController.StoryCheckAndAnnounce`](Assets/Scripts/MainGame/MainGameController.cs) and [`MainGameConstruction`](Assets/Scripts/MainGame/MainGameConstruction.cs) (must call `StoryCheckAndAnnounce`, never `StoryCheck(new List<string>())` on a path that can leave step 2).

Verified from current code (`MainGameData.MainGameSteps = 6`):

0. **Find first ice.** Completes when `AnyRevealedIce()` is true. On advance: record first-ice tiles if needed; unlock Ice Aquifer (`MainGameBuildingId.Aquifer`); go to step 1. Announcement: “Ice found. The corporation unlocked Ice Aquifer cards.”

1. **First Ice Aquifer.** Completes when `AnyCompleteAquiferReachingIce()` is true — a finished Ice Aquifer within `MainGameData.HarvestRange` (3) tiles of revealed ice. Building display name **Ice Aquifer** (hand card **Water Ice Aquifer**): 16 materials, 2 build weeks. On advance: unlock Atmosphere Processor (`MainGameBuildingId.Oxygen`); go to step 2. Announcement: “First drill online. Build and power the Atmosphere Processor, then a Deep-Core Mining Laser.”

2. **Atmosphere Processor, then the Deep-Core Mining Laser gate.** `StepIsComplete(2)` is `AnyPoweredOxygen()` (a finished, powered Atmosphere Processor). `StoryCheck` still does **not** leave step 2 until `HasFinishedMaterialsMine()` is also true. That Deep-Core gate stays on step 2; it is not a new step number and must not be turned into a step-number shuffle. `AsksForMaterialsMine()` is step 2 and a powered Atmosphere Processor and no finished materials mine. Atmosphere Processor: 14 materials, 1 build week. Deep-Core Mining Laser: `MineMineralCost` 12, `MineHarvestPerWeek` 8, placed on a surveyed Minerals pad. On advance (processor **and** a finished Deep-Core): unlock Habitat Domes (`MainGameBuildingId.Habitat`); if `ShuttleLandWeek < 0`, set `ShuttleLandWeek = Week + MainGameData.MainGameShuttleWeeks` (3); go to step 3. Announcement: “Deep-Core is online. Place Habitat Domes until you have 20 beds for the shuttle crew. Second ice stays hidden until those beds are ready.” This note **must** appear when the Deep-Core finishes (`StoryCheckAndAnnounce` from construction complete and from `RefreshHandUnlocks`). Do not discard the `StoryCheck` log on that path. The shuttle countdown is not a separate step.

3. **Habitat Domes (20 beds) before the shuttle.** Completes when `TotalBeds() >= 20`. Habitat Domes: 10 beds each, 12 materials, 1 build week; two domes make 20 beds. Hand card: **Modular Habitat Dome**. Command Post lander bunks are not counted as beds. On advance: unlock Solar Array, Windmill, Solar Greenhouse, and Urban Green Commons; go to step 4; call `EnsureSecondIceSurveyTarget()` and `RefreshSecondIceTiles()`. Announcement: “Shuttle window handled. Survey and drill the second ice field.”

**Second-ice hold (while `MainGameStep < 4`):** `ShouldHoldSecondaryIce` keeps non-first ice/glacier pads hidden until step 4. Surveys must not reveal them. The aquifer ghost for that pad stays off (`ShouldShowAquiferGhost`). If a Survey Team is sent after first ice is already found and before step 4, `SurveyCompleteHint` / `SurveyTeamHoldWarning` must tell the player what to build first (Deep-Core Mining Laser and/or Habitat Domes). Do not fail silently with “keep exploring,” and do not claim “ice found” when the second pad was held.

4. **Second Ice Aquifer.** Completes when `SecondIceDrill()` is true — a finished Ice Aquifer that reaches non-first ice, placed within `HarvestRange` (3) tiles of the newly found ice. Leaving step 4 also requires `PowerBesideOxygen()` (Windmill or Solar Array within 2 hex of the Atmosphere Processor). If the second drill is done but storm power is impossible (`!ReadyForStormChapter()`), the contract is cancelled. If power can still be placed, stay on step 4. On advance: if needed, set `StormLandWeek = Week + MainGameData.MainGameStormWeeks` (2); go to step 5. Announcement: “Second drill done. Storm incoming: storm power, stock AIR, protect Faith.”

5. **Dust storm.** Completes when `StormLandWeek` is set, `Week >= StormLandWeek + MainGameStormWeeks` (2), and `Oxygen > 0`. On advance: `DustStormActive = false`; `MainGameStep = 6`. Announcement: “Storm survived. Contract complete.”

6. **Contract complete** (`MainGameStep >= MainGameData.MainGameSteps`).

### Regression checklist

- When the Deep-Core Mining Laser finishes, the step-advance note shows (place Habitat Domes; second ice stays hidden until 20 beds). Do not discard the `StoryCheck` log.
- The step 3 hint and objective tell the player to place Habitat Domes until beds reach 20, and that second ice stays hidden until then.
- Second ice stays held (`ShouldHoldSecondaryIce`) until `TotalBeds() >= 20` and the run is on step 4.
- A Survey Team sent early explains what to build first, instead of a silent fail or a false “ice found.”

### Tests that cover this

In [`Assets/Scripts/Tests/MainGameColonyTests.cs`](Assets/Scripts/Tests/MainGameColonyTests.cs):

- `Guidance_Step3_TellsPlayerToBuildHabitatsAndThatSecondIceIsHeld`
- `ShouldHoldSecondaryIce_StillHoldsOnStep3UntilBedsReady`
- `SurveyCompleteHint_WhileHabitatsNeeded_TellsPlayerToBuildDomes`
- `SurveyCompleteHint_WhileDeepCoreNeeded_TellsPlayerTheGate`
- `SurveyCompleteHint_AfterStep4_DoesNotClaimHold`
- `SurveyCompleteHint_OpeningIceHunt_DoesNotClaimSecondIceHold`

## How we change things

This file is the plan. Do not create a new plan document (no `plans/GAME_PLAN.md` or similar). Leave `plans/project_knowledge.md` alone — it is an older copy.

1. Write or update a numbered item under **Proposed changes** below.
2. Wait until Brian marks that item `Approved: [x]`.
3. Then implement only that item.
4. Then run the tests that cover it.
5. Then Brian does a new Play.

No game-code change without that approval. A design idea is not permission. Bug reports he sends for fixing can be added here first and implemented only after he approves the item, unless he already asked for that specific fix in the same message.

---

## Current game (verified from code)

Numbers below come from the live code (`MainGameData`, `MainGameColony`, `MainGameCardMap`, card assets, `MainGameHUD`, `MainGameUiLayout`). The locked step order above is the authority for when buildings unlock and when second ice appears.

### Buildings and cards

Display name is what the sim uses; card name is what sits in the hand when it differs. Costs are **Materials** (the Minerals stock). Build weeks are the building's own weeks; haul from the nearest finished building can add more (`HaulWeeks`: first two hexes free, then one week per two hexes). `FasterBuild` research, once done, shortens a job by one week (not below 1).

| Building (hand card) | Materials | Weeks | What it does | Unlocks |
|---|---:|---:|---|---|
| Ice Aquifer (Water Ice Aquifer) | 16 | 2 | +8 ice a week if it sits within 3 tiles of revealed ice | After first ice is found (step 0) |
| Atmosphere Processor | 14 | 2 | Needs power. Uses 4 ice a week, makes 12 air a week | After the first Ice Aquifer (step 1) |
| Deep-Core Mining Laser | 12 | 1 | Place on a surveyed Minerals pad. +8 Materials a week | During step 2, after the Atmosphere Processor is powered. Required before step 3 |
| Habitat Domes (Modular Habitat Dome) | 12 | 2 | 10 beds. No day-off seats | After the Deep-Core is finished (step 2 ends) |
| Solar Array | 10 | 1 | Power 1. Goes dark in the dust storm | After 20 beds (step 3) |
| Windmill | 18 | 2 | Power 2. Keeps working in the dust storm | After 20 beds (step 3) |
| Solar Greenhouse | 10 | 1 | 70 meals a week with a Grower on shift (a Generalist grows half) | After 20 beds (step 3) |
| Urban Green Commons | 12 | 1 | +15 day-off seats | After 20 beds (step 3) |
| Command Post | — | pre-placed | 12 day-off seats, 4 rest bunks (not beds), 12 water a week, 12 waste a day | Landing |
| Gas Well / Iron Ore Extractor / Basalt Strip-Mine | 12 each | 1 | +8 Gas, Iron, or Regolith a week on the matching pad. Those stocks do **not** pay for buildings | When that deposit type is known |

Other hand cards: **Survey Team** (stays in the hand whenever the team is free; no Materials cost). **Orbital Scan** spends 5 camp energy, not Materials. **Research** opens the research ladder when no project is already running.

Power: camp is a virtual energy source until the dust storm (camp fills 8 energy each End Week). Needs-power buildings (the Atmosphere Processor) look for a path at most 2 tiles to a source (3 with Longer Power Reach). During the storm, camp and Solar Arrays go dark; a Windmill within 2 hex of the Atmosphere Processor is what keeps it running. Storm-ready also means Windmill or Solar Array within 2 hex before the storm starts (`PowerBesideOxygen`).

### Materials economy

Landing stock is `StartingMinerals` **108**, shown as Materials. Only this stock pays for buildings and mines. Demolish refunds **50%** of the Materials cost if the building is finished, **75%** if it is still under construction. The Command Post cannot be demolished.

A Deep-Core is required at the end of step 2 (after the Atmosphere Processor, before Habitat Domes). Pads are tagged "Minerals"; the HUD says "Materials"; both names count. Finished Deep-Cores are rebound on hand refresh or End Week, and any finished Deep-Core counts for the gate.

When the Atmosphere Processor comes online, `EnsureMaterialsSurveyTarget` turns on a Minerals-pad `?` within survey reach of camp if one is already on the map. It does not create a new pad if none exists.

Engineers warn once when Materials only cover **2 or fewer** still-needed buildings (`MaterialsWarnBuildingLimit`). Aiming a card that would leave the pile short of the 12 a Deep-Core costs also shows a warning.

**Where a typical run gets tight:** a planned spend is first Aquifer 16 + Processor 14 + Deep-Core 12 + two Habitats 24 + two Greenhouses 20 + Commons 12 + second Aquifer 16 + Windmill 18 = 132. The Deep-Core adds +8 the week it finishes and +8 the week the habitats finish (16). On hand at the food/rest unlock: 108 − 16 − 14 − 12 − 24 + 16 = **58**, which covers two Greenhouses and the Commons (32) and leaves **26** — enough for a Windmill (18) or the second Aquifer (16), with a small margin. Further +8 a week pays the rest. The squeeze is right after the two habitats, before more mine weeks roll in. That is why the Deep-Core has to come online before the habitats.

### Food, beds, and rest

12 named colonists land; the shuttle adds 6 (18 after it lands). Hunger, rest, and waste settle on **End Week**, not the moment a greenhouse finishes.

- Food: landing rations 1000; 1 meal per colonist per colony day (7 days a week). 12 people need 84 a week; 18 need 126. One Solar Greenhouse grows 70 with a Grower (35 with a Generalist), so 18 people need two greenhouses (140). If a greenhouse is finished but End Week has not run, harvest has not been counted yet — the refusal text says so. Hungry colonists will not volunteer for the Survey Team.
- Beds: Habitat Domes give 10 beds each. The shuttle needs 20 (two domes). Command Post bunks are not beds.
- Day-off seats: Command Post 12; Urban Green Commons +15. Habitats do not add seats.
- Fatigue rest can use a bed or one of the 4 Command Post bunks.
- Water is small (1 per colonist per week): Command Post reclaimer, recycled waste, then only ice left after the Atmosphere Processor took its weekly 4 ice.

Colonists homed at the Command Post stay **hidden inside the hull** (not on the roof). They appear when they leave and disappear when they arrive back. Dots also hide while the Survey Team card is armed.

### HUD text layers

Built in code by [`MainGameHUD`](Assets/Scripts/UI/MainGameHUD.cs), layout numbers in [`MainGameUiLayout`](Assets/Scripts/UI/MainGameUiLayout.cs). Reference resolution 1920×1080.

- **Top banner (white):** objective line (`objectiveText`, bold, 19 pt) — step number plus a short objective. Under it, the stats strip (`airText`, 14 pt) — satisfaction, faith, AIR, beds, power, Materials and other known stocks, and shuttle/storm countdowns.
- **Right stats panel (white):** week jobs, needs, crew, and the guide (`statsText`, 20 pt). End Week sits at the top of this panel. The panel's bottom is kept above the card dock (`StatsPanelBottomInset`).
- **Yellow hint above the cards (`hintText`):** the standing "what to do" line (`MainGameGuidance.ActionHint`), or Survey Team progress if a search is running. Bold yellow `(1, 0.96, 0.45)` with a black outline, 18 pt, on a dark bar (`HintBar`). The bar is anchored to the bottom of the screen, from `AboveCardDockY` (270) up to `AboveCardDockY + 76` (346). That is 6 px above the card dock (cards are 244 tall, plus 12 bottom margin and 8 dock padding).
- **White update / notes (`weekReportText`):** short corner notes — step-advance lines, engineer warnings, demolish receipts, survey volunteer or refusal lines, colonist complaints, and other `ShowNote` / `PrependNote` text. Bold white, 20 pt, black outline, on a dark backdrop (`WeekReportBackdrop`) sized to the text. Bottom-left aligned at `(16, AboveCardDockY + 84)` = `(16, 354)`, fully above the yellow hint bar; box `520 × 180`, lines grow upward. A note stays up for 8 seconds.
- **Colonist complaint bubble (`ColonistComplaint`):** cream speech bubble with an orange border, above the notes at `(22, AboveCardDockY + 286)`, `520` wide. Shows "NAME · Role says:", the quote (and a second complaint in smaller type) and "Click to dismiss". **Stays up until clicked** (Brian t613u, 2026-12-01; no timer). A click closes the lines it shows and brings up any still waiting ("· N more waiting"); newer complaints go to the front and replace an older line about the same thing; up to 6 wait. A line whose problem gets solved leaves the bubble on its own (stale advice); the bubble clears on the win. While a briefing card is up it is hidden and lets clicks through. The bubble is a `Button`, so `UiPlaythroughUtil.PointerBlocksWorldInteraction` is true over it and the click never selects, places or surveys anything behind it.
- **Building names (MainGame):** prefab nameplates are always on (no hover raycasts) and scaled by camera distance every 3 frames (`BuildingNameHoverLabel.TickMainGameNameplates`, called by the HUD): `0.022` canvas scale at 30 m, clamped `0.016`–`0.050`, 16 pt, no wrap. Deposit names drawn by `GatherableSupply.OnGUI` are skipped over the card dock / hint bar, right panel and banner, and over the colonist speech bubble and white notes backdrop (`MainGameHUD.OverlapsNotesOrComplaint`, label box 112 x 48 px).
- **Hand:** a yellow `+N more >>` / `<< +N back` button scrolls the strip one card per click. The hand also scrolls the card the objective asks for into view once per request (or when the hand changes): Survey Team, Ice Aquifer, Atmosphere, Deep-Core, Habitat, Windmill, Solar Array, Greenhouse, Commons.

Unrevealed `?` marks have a bright magenta ring framing the glyph itself (`MainGameWorldQuestionLabel` `QuestionRing`, a UI Image inside the billboarded world canvas, diameter 1.55 × font size, slight pulse). The old ground ring (`QuestionHalo`) is retired and kept hidden. The ring goes away when the mark is no longer `?`. It does not change `?` size or Survey Team snap.

### Colonist complaints (added 2026-12-01)

**How things should work (approved by Brian 2026-12-01):** colonists tell the player specifically what they need (food about to run out, too few beds for incoming people, no rest seats). Brian said this really helped him understand what to prioritize. Keep this behavior; any new shortage or need should be voiced by a colonist the same way, naming exactly what is missing.


Colonists speak up about what they are about to run out of. Code: `MainGameColony.ForecastComplaints` / `TakeNewComplaints` / `ComplaintStillActive` in [`MainGameColonists.cs`](Assets/Scripts/MainGame/MainGameColonists.cs); shown by `MainGameHUD.ShowComplaints` as a speech bubble plus a line at the top of the white notes (`Name (Role): "..."`). Read-only: no balance numbers change.

- **Food** (`food`): level 1 when rations last 3 weeks or less at current eating minus greenhouse yield ("We've got about 2.4 weeks of food left (200 rations, we eat 84 a week). Build a Solar Greenhouse."); level 2 when food runs out this week or is already 0 (meals short, with greenhouse yield). Speaker: a hungry colonist, else a Grower.
- **Beds** (`beds`): level 1 when the shuttle lands within 3 weeks and beds < people after it lands ("The shuttle lands in 3 weeks with 6 more people. We only have 0 beds for 18. Build another Modular Habitat Dome (+10 beds)."); level 2 when the shuttle has landed and people have no bed.
- **Rest** (`rest`): level 1 when more people need a day off than there are rest seats (uses `RestFix`).
- **Overtime / work rotation** (`overtime`, added 2026-12-01 for Brian t611u): the game has no separate overtime rule. Working colonists gain fatigue (+15 a week on a job, more when hungry, thirsty or skipping a day off) and rest a week at fatigue 80 if a bed or lander bunk is free; builders finish their build first; a shift (Atmosphere Processor: Engineer; Solar Greenhouse: Grower or Generalist; research: Scientist) only changes hands when a free colonist with that trait can take it. The complaint reads that, it does not change it (`OvertimeComplaint` in `MainGameColonists.cs`). Level 1: a shift worker is at fatigue 65+ (past the rest line after one more week) and no free, willing, fresh colonist with the shift's trait can take over ("After this week I'll be into overtime on the Atmosphere Processor shift (fatigue 70, we rest at 80), and there's no free Engineer to take over my shift. Keep another Engineer free for the rotation."). Level 2: someone is at fatigue 80+ and still working, either a builder who must finish ("I'm working overtime building the Ice Aquifer: fatigue 85, we rest at 80, but the build has to finish first. Give the next build to someone fresher so I can take a week off.") or a shift worker with every bed and bunk taken ("I'm working overtime on the Atmosphere Processor shift: fatigue 85, we rest at 80, but there's nowhere to rest: 4 of us fill all 4 beds and bunks. We need a free bed (another Modular Habitat Dome, +10 beds) and another Engineer for the Atmosphere Processor shift." When a relief exists it names them: "Free up a bed (...) so Kenji can take my shift."). Speaker: the most tired overtime worker; others in the same spot are named after. Survey crews out in the field never speak. Same once-per-change rule. Tests: `Complaints_Overtime_*`. Verified-by-bot 2026-12-01 with staged fatigue in Play (no overtime came up on its own in a full bot run that won at week 19, because a fresh relief was always free): `Playtests/2026-12-01/verify5/ot_01_w14_level1_no_engineer_relief.jpg`, `ot_02_w15_level2_builder_overtime.jpg`.
- Power: not added — there is no colony-level power shortage signal yet (only the LOW POWER tags; see Open bug 16).
- **No spam:** a condition speaks when it first appears or changes level, at most once a week unless it gets worse; when it is solved it is forgotten, so it can speak again later. It also marks the matching plain alert as shown so the note is not doubled. Not shown while a briefing card is up; the bubble waits.
- Tests: `Complaints_*` in [`MainGameColonyTests.cs`](Assets/Scripts/Tests/MainGameColonyTests.cs) (landing quiet, food low, food out, shuttle beds, landed beds, once/clear/again). All pass when run in the Editor (13 of 13 together with the `Alerts_*` tests).
- Verified-by-bot: bed complaint `Playtests/2026-12-01/verify2/w1_024_w04_s3_card_Habitat.jpg`, food complaint `Playtests/2026-12-01/verify2/w1_058_w10_s4_stuck_thinking_before_reframe.jpg`.

---

## Open bugs

1. **White update text is written over by the yellow hint above the cards** (Brian, 2026-12-01). The white `weekReportText` box sits at y 314–354. The yellow `HintBar` sits at y 270–346 and stretches across the same left side of the screen. They share 32 px of height (314–346), which is most of the 40 px white box. The yellow bar is dark and nearly solid, and the yellow type is larger and always on. White notes can also be several lines; the box is only 40 px and aligned to its bottom, so extra lines grow upward into the yellow bar. They overlap whenever a note is showing — after End Week, a step change, an engineer warning, a survey refusal, and similar updates. Proposed fix is item 1 under **Proposed changes**. Not implemented. **FIXED 2026-12-01 (cosmetic pass):** notes box moved to `AboveCardDockY + 84`, 560x150, bottom-aligned, black outline. Verified-by-bot: `Playtests/2026-12-01/verify/v1_038_w09_s3_card_Habitat.jpg`, `Playtests/2026-12-01/verify/v1_004_w00_s0_card_Survey.jpg`. **Readability pass 2026-12-01:** 20 pt bold white on a dark backdrop. Verified-by-bot: `Playtests/2026-12-01/verify2/w1_024_w04_s3_card_Habitat.jpg`.

### Bot playtest 2026-12-01 (screenshots in `Playtests/2026-12-01/`)

Four bot runs in the Editor (Game view 1210x636). r1 and r2 got stuck; r3 reached step 4 and was cancelled at week 20; r4 reached step 6 (contract complete, week 19), but only after manual help: reset the camera to the Command Post, pick the Minerals `?`, End Week while the Deep-Core built, and place 2 Solar Greenhouses, a Windmill, and the Commons at week 11-12. No exceptions in Editor.log. Nothing was fixed.

2. **CRITICAL - food runs out before the Solar Greenhouse can matter** (r2 wk 12 step 2; r3 wk 11-20 step 4). Landing food (1000) lasts about 12 weeks. The greenhouse card only unlocks when the beds goal is done (step 3 to 4, week 11 in these runs), and the week 11 briefing already says "Food runs out this week". Without greenhouses, hungry colonists refuse the Survey Team (r2 got stuck at week 12) and refuse jobs when morale drops under 40. In r3 the Windmill site sat at 0/1 for 4 weeks and the contract was cancelled at week 20. Even in r4, with 2 greenhouses placed the week they unlocked, food stayed at 0 and ran "21 meals short" every week through week 17 (one greenhouse had a Generalist, so 70 + 35). Shots: `r2_999_final_stuck.jpg`, `r3_060_w11_s4_end_week_build_after.jpg`, `r3_999_final_cancelled.jpg`, `r4_076_w17_s5_storm_end_week_after.jpg`.
3. **HIGH - opening camera leaves the board off-screen** (all runs, wk 0 step 0). After a new run, the camera sits about 7 m above the Gas deposit, looking at the horizon (pitch about 357). The board, the `?` marks, and the green [OK] checkmark are not on screen, so the survey can't be confirmed. In r1 the bot stayed stuck, the clock kept running, and the contract was cancelled at week 13. It got past this only after the camera was reset to the Command Post. Right after bootstrap the view is also washed-out pale orange. Shots: `r1_005_w00_s0_wait_thinking.jpg`, `r3_001_after_bootstrap.jpg`, `r3_006_w00_s0_stuck_thinking_before_reframe.jpg`, `r1_999_w13_game_over_contract_cancelled.png`. **FIXED 2026-12-01 (Brian t607u: "stop the game from panning down as soon as the game starts and as soon as I place a new building"):** Cause, all in `Assets/Scripts/Player/PlayerInput.cs` `SyncMainGameDirectCameraPose`: the MainGame camera has two looks. While the 20 s opening camp window or the hand-card placement window is open it looks at the pad (pitch about 26 at the opening zoom). Otherwise it used a "free" look that raised the eye up to 22 m and aimed 6-48 m past the focus, at every zoom. When the opening window ran out, or the moment a building was placed (`ClearGhostVisuals` zeroes the placement window), the camera snapped from the pad look to the free look: pitch 26 to 14, eye up 4.5 m, and the camp slid to the bottom of the screen or out of view. The playtest new-run path also ended with `ApplyMainGameDefaultZoom()` (about 16 m slant), which put the free look at ground level aimed at the horizon (pitch 357, the off-board camera). Fix: the free look now uses the pad look until the player zooms right in (zoom-in fraction 0.9), then eases into the old horizon look, so a player who zooms all the way in still gets the horizon. In a live MainGame `ApplyMainGameDefaultZoom` uses the opening camp zoom. Player pans (middle-mouse drag, WASD, trackpad/Shift scroll) and wheel zoom now end the 20 s opening re-centre so it no longer pulls the view back. Not changed: card-arm fly-to-site, Survey Team (no auto-pan), sector Q/E buttons, `MainGameDroneScan.cs`/`MainGameIceMarkers.cs`. Measured (driver with `NO_REFRAME=1`, no camera-reset intervention): before, start pitch 13.9 at +3/+13/+25 s with the camp off-frame, bootstrap pitch 62.9 then 357.4, placement 25.5 armed to 13.9 after placing. After, start 26.4/25.5/25.5, bootstrap 26.4 (+14 s same), placement 25.5 armed and 25.5 at +1 s and +4 s (Aquifer, Atmosphere Processor, Deep-Core). The bot won at week 19 with no reframe. Zoom sweep: 5 m to pitch 357, 30 m to 360, 60 m to 14, 127 m to 26, 300 m to 47. Before: `Playtests/2026-12-01/verify4/before_montage_start.jpg`, `before_montage_place.jpg` (frames `before_000*`, `before_001b*`, `before_005*`, `before_011*`/`012*`, `before_022*`/`023*`). After: `after_montage_start.jpg`, `after_montage_place.jpg` (frames `after_000*`, `after_001b*`, `after_009*`/`010*`, `after_020*`/`021*`, `after_030*`/`031*`), `final_000*`/`final_001b*`. Still open: the camera fly and zoom when a card is armed (by design, not reported), and the camp sitting under the opening Mara Voss briefing card.
4. **HIGH - camera sinks to a low, near-horizontal angle** (every run from wk 1). With no input, the pitch goes from 62 at the start to 26 after a reset, then 13.9 after placements. About two thirds of the view is far terrain, and the colony sits low, behind the card hand. After the Deep-Core is placed, the camera flies to the Minerals pad and leaves it under the cards. Shots: `r3_012_w01_s1_place_ghost.jpg`, `r3_033_w06_s2_place_ghost.jpg`, `r3_035_w06_s2_stuck_thinking_before_reframe.jpg`, `r4_073_w16_s5_end_week_build_after.jpg`.
5. **HIGH - the card the hint asks for is often off-screen in the hand** (wk 6, 9, 11, 16). The hand shows 5 cards (Survey Team, Orbital Scan, Research, Water Ice Aquifer, Atmosphere Processor) but holds up to 10. Deep-Core Mining Laser, Modular Habitat Dome, Windmill, and Solar Greenhouse sit off to the right. There is no arrow or "+N more", and the hand does not scroll to the card the step asks for (mouse-wheel scroll only). Shots: `r3_032_w06_s2_card_Deep-Core.jpg`, `r3_052_w09_s3_card_Habitat.jpg`, `r3_500_w16_s4_manual_windmill_placed.jpg`. **PARTLY FIXED 2026-12-01 (UI only):** a yellow "+N more >>" / "<< +N back" button now sits right of the hand and scrolls it one card per click. The hand still does not auto-scroll to the asked-for card. Verified-by-bot: `Playtests/2026-12-01/verify/v1_038_w09_s3_card_Habitat.jpg` (+4 more), `Playtests/2026-12-01/verify/v1_076_w17_s5_storm_end_week_after.jpg` (+8 more). **Auto-scroll added 2026-12-01:** the hand now scrolls the asked-for card into view. Verified-by-bot: `Playtests/2026-12-01/verify2/w1_024_w04_s3_card_Habitat.jpg` (Habitat), `Playtests/2026-12-01/verify2/w1_058_w10_s4_stuck_thinking_before_reframe.jpg` (Windmill/Solar).
6. **MEDIUM - bug 1 seen again in play** (white note under the yellow hint): "Deep-Core is online. Place Habitat Domes ..." (wk 9) and "Ava and Malik volunteered ..." (wk 0). Shots: `r3_052_w09_s3_card_Habitat.jpg`, `r1_004_w00_s0_card_Survey.jpg`. **FIXED 2026-12-01** with bug 1. Verified-by-bot: `Playtests/2026-12-01/verify/v1_038_w09_s3_card_Habitat.jpg`.
7. **MEDIUM - yellow hint disagrees with the objective.** At wk 16 step 4 the objective says to place a Windmill or Solar within 2 hex of the Atmosphere Processor, but the yellow hint still says "Second Ice Aquifer within 3 tiles of the new ice". At wk 6, after the Deep-Core is placed, the hint still says to play and place it while the objective says it is building. Shots: `r3_500_w16_s4_manual_windmill_placed.jpg`, `r3_033_w06_s2_place_ghost.jpg`.
8. **MEDIUM - win screen leftovers** (wk 19 step 6). On YOU WIN the time bar still reads "TIME CONTRACT CANCELLED" and "Coming up: Storm in 0 wk". The YOU WIN panel is stacked on top of the week 19 briefing card, and its Continue button shows behind. Shot: `r4_999_final_complete.jpg`. **FIXED 2026-12-01:** time label reads CONTRACT COMPLETE on a win, no Coming-up line after the run ends (and none for a storm that has passed), briefing card is hidden under YOU WIN. Verified-by-bot: `Playtests/2026-12-01/verify/v1_999_final_complete.jpg`.
9. **MEDIUM - Game Over stays up into the next run.** After a cancelled contract, `BeginNewMainGameRunForPlaytest` starts a new run, but the GAME OVER panel and the "CONTRACT CANCELLED" time label stay on screen the whole time (all of r2). This is the playtest restart path; the in-game Restart button was not tested. Shot: `r2_007_w00_s1_survey_confirm.jpg`. **FIXED 2026-12-01:** `BeginNewMainGameRunForPlaytest` now resets `GameOverManager`, hides every `GameOverUI` panel and clears the ended-run clock. Verified-by-bot: `Playtests/2026-12-01/verify/v2_gameover_forced_before_newrun.jpg` -> `Playtests/2026-12-01/verify/v2_gameover_after_newrun_bootstrap.jpg`. In-game Restart button still untested.
10. **MEDIUM - long Mara Voss briefings are cut off at the bottom** (wk 16-17 storm briefings: "Heads up: ... Food" is clipped). The right stats panel guide text is also cut at its bottom edge. Shots: `r4_073_w16_s5_end_week_build_after.jpg`, `r4_076_w17_s5_storm_end_week_after.jpg`. **FIXED 2026-12-01:** the briefing panel grows to fit the speech (capped under the banner; past the cap it scrolls) and starts at the top; stats panel measures text at the scrollbar width plus slack and the scrollbar is easier to see. Verified-by-bot: `Playtests/2026-12-01/verify/v1_073_w16_s5_end_week_build_after.jpg`, `Playtests/2026-12-01/verify/v1_076_w17_s5_storm_end_week_after.jpg`. The guide panel still scrolls rather than fitting everything at once.
11. **MEDIUM - `?` floats far above its magenta ring.** At the low camera angle, the `?` and its ring look like two separate things, with the ring 1-2 hexes in front of the `?`. Also, a `?` still floats over the first Water Ice Aquifer after that ice was surveyed (a `QuestionMark_Minerals` sits on the ice tile). Shots: `r3_007_w00_s1_survey_confirm.jpg`, `r3_051_w09_s2_briefing_continue.jpg`, `r3_500_w16_s4_manual_windmill_placed.jpg`. **RING FIXED 2026-12-01:** the ground ring (`QuestionHalo`) is retired; a bright magenta ring with dark rims now frames each `?` glyph inside its billboarded world canvas (UI Image, raycast off, no collider). `?` size and Survey snap unchanged. Verified-by-bot: `Playtests/2026-12-01/verify/v1_007_w00_s1_survey_confirm.jpg`, `Playtests/2026-12-01/verify/v1_038_w09_s3_card_Habitat.jpg`. **NOT FIXED:** the stale `?` over the first ice (logic, not a label issue; still seen in `Playtests/2026-12-01/verify/v2_windmill_label_cp_frame.jpg`). **Stale `?` traced 2026-12-01:** it is not a Minerals mark. It is `MainGameIceMarkers/IceMarker_?_5`, an unrevealed tile of the FIRST ice deposit (tile 5: Ice, Revealed=false, in `FirstIceTiles`) next to the finished first Aquifer. Fixing it means changing how first-ice tiles are revealed or marked, which lives in locked `MainGameIceMarkers.cs` / survey reveal logic, so it was not changed. Needs Brian's decision (reveal the whole first deposit on discovery, or hide its leftover marks).
12. **LOW - Windmill shows the label "GEOTHERMAL GENERATOR".** The text is in `Assets/Units/Buildings/Themed/Wind Turbine/Wind Turbine.prefab` (TMP text). Shot: `r4_049_w11_s4_helper_placed_Windmill.jpg`. **FIXED 2026-12-01:** prefab text is now WINDMILL. Verified-by-bot: `Playtests/2026-12-01/verify/v2_windmill_label_cp_frame.jpg`.
13. **LOW - world labels cover the UI.** Building name labels (WATER ICE AQUIFER, SOLAR GREENHOUSE, URBAN GREEN COMMONS) get very large near the camera and draw over the hand and stats panel. Deposit labels (Minerals, Iron) also draw over cards. Shots: `r3_032_w06_s2_card_Deep-Core.jpg`, `r4_068_w14_s4_place_ghost.jpg`. **FIXED 2026-12-01:** MainGame nameplates are capped (canvas scale 0.022, 16pt, no wrap, outline); deposit OnGUI labels (`GatherableSupply`) are skipped over the card dock / hint bar, right panel and banner. Verified-by-bot: `Playtests/2026-12-01/verify/v1_068_w14_s4_place_ghost.jpg`. Far-away nameplates are now small; may need a size bump after Brian's look. **Size pass 2026-12-01:** names now scale with camera distance (min 0.016, max 0.050) so far ones read and near ones stay small. Verified-by-bot: `Playtests/2026-12-01/verify2/w1_058_w10_s4_stuck_thinking_before_reframe.jpg`.
14. **LOW - engineer warning at step 5** says "materials for 0 more building (have 32/40)" when nothing more is needed. Shots: `r4_073_w16_s5_end_week_build_after.jpg`, `r4_076_w17_s5_storm_end_week_after.jpg`.
15. **LOW - card cost wraps as "material / s"** on hand cards. Shot: `r3_032_w06_s2_card_Deep-Core.jpg`. **FIXED 2026-12-01:** cost reads "16" / "materials" on two lines with auto-size 12-20pt. Verified-by-bot: `Playtests/2026-12-01/verify/v1_007_w00_s1_survey_confirm.jpg`.
16. **LOW - "LOW POWER" tags** show on the Aquifer, Atmosphere Processor, and Habitats from about wk 6 (energy 8). Nothing tells the player what to do about it before step 4. Not checked whether it changes output. Shot: `r3_500_w16_s4_manual_windmill_placed.jpg`.
17. **LOW - perf log noise.** `[MainGameTimeLapse] EndWeek loop exceeded 2ms` is logged as a Console error 12 times (up to 11 ms), plus 3 `[MainGameConstruction] TickAllFromTimeLapse exceeded` messages. No exceptions.
19. **HARNESS - `BeginNewMainGameRunForPlaytest` keeps the previous run's buildings** (found 2026-12-01, verify2 run w1). When Play started with an earlier colony on the board, the new run still had the old Deep-Core, aquifers, greenhouses and Commons standing, so step 2 went to 3 at week 3 without a new Deep-Core and the bot then stalled at step 4 (contract cancelled wk 18). Shots: `Playtests/2026-12-01/verify2/w1_024_w04_s3_card_Habitat.jpg`, `w1_999_final_cancelled.jpg`. Not fixed (needs planning: what a fresh run should clear). **Harness side fixed 2026-12-01 (playtest tooling only, no game code):** the screenshot driver (`~/.cache/grok-survey/playtest-driver.sh`) now always stops a running Play and enters a fresh one, then aborts (exit 8) if any building other than the Command Post is standing after bootstrap. verify3 runs `after`, `after2`, `v3`, `v4` all logged `leftover buildings after bootstrap: 0`. `BeginNewMainGameRunForPlaytest` itself still does not clear buildings.
20. **MEDIUM - survey `?` marks overlap near camp** (Brian t606u, 2026-12-01). Probe of a fresh Play (landing cell (343,120), `Playtests/2026-12-01/verify3/before_03_camp_marks_rt.png`, `before_04_vein_cluster_rt.png`, `before_05_camp_far_rt.png`): 8 `?` within 22 m of the Command Post. (a) **Same hex:** the second-ice `IceMarker_?_6` and a `QuestionMark_Minerals` both sat on hex (348,115), two glyphs stacked 2.5 m apart. Cause: `LandingSiteResourceLayout.Create` puts the second ice at ring hydrologyRing+1 on side hydrologySide+2, step 0, and the Minerals vein start at ring oreRing on the same side (oreSide = hydrologySide+2), step 0, so they share a hex whenever oreRing == hydrologyRing+1 (about 1 layout in 8). That Minerals pad was also on the held second-ice hex, so `MainGameResourceFog` refused to reveal it until habitats. (b) **One deposit, many `?`:** the Minerals vein is 3 adjacent hexes, each with its own `?`, and Iron sits on the hex next to the vein end, so 4 glyphs ran in a row 4.3 m apart and merged at low or far camera angles. (c) `LandingSiteResourceLayout.SnapGatherableNodes` snapped every Iron/Gas/Regolith/Feature node onto the one layout cell for its type, so extra near-camp deposits stacked on the same hex. Ice marks themselves were one per deposit at boot (5 and 6). **FIXED 2026-12-01 (outside the locked files):** `LandingSiteResourceLayout.cs` keeps the vein, Iron, Gas and Regolith at least `MinDepositGapHex` (2) from both ice hexes and Gas/Regolith 2 from every other deposit (re-rolls nothing; only clashing layouts move, ice cells never move); `SnapGatherableNodes` snaps one node per type. `MainGameWorldQuestionLabel.cs` shows one `?` per cluster: a deposit glyph within 2 hexes of a shown one (Minerals first, then nearest camp) hides its glyph, ring and pink pedestal, but the mark root, click capsule and `GroundPoint` stay live, so Survey Team snap/hover and clicks still reach every spot. One survey reveals all mysteries within 3 hexes (`SurveyRevealHexRadius`), so the cluster clears together and hidden glyphs come back if their leader goes away. A deposit glyph on an ice hex yields to the ice `?`. Ice marks are never touched. Test `LandingLayout_NoDepositStacksOnIceOrAnotherDeposit` (1600 landing cells). After (landing (337,122)): 4 `?` at camp, no stacks: `Playtests/2026-12-01/verify3/after_04_vein_cluster_rt.png`, `after_05_camp_far_rt.png`, `after_06_camp_close_rt.png`. Bot run `v4` (HELP=1) won at week 19 through every locked step, including the Minerals survey (wk 5) and second ice (wk 11): `Playtests/2026-12-01/verify3/v4_028_w05_s2_minerals_trail.jpg`, `v4_999_final_complete.jpg`. Note: the layout change moved the planet's landing pick for this seed. Still open: the leftover `?` on unrevealed first-ice tiles after the first survey (bug 11) is in locked `MainGameIceMarkers.cs`.
21. **LOW - deposit names draw over the speech bubble and white notes** (found GB-24 screenshots, Brian t612u "fix the cosmetic issue", 2026-12-01). `GatherableSupply.OnGUI` draws above every canvas and its HUD check did not include the bubble or notes. **FIXED 2026-12-01:** labels whose box touches the visible bubble or notes backdrop are skipped (`MainGameHUD.OverlapsNotesOrComplaint`). Verified-by-bot: before `Playtests/2026-12-01/verify6/before_crop_labels_over_bubble_and_notes.jpg`, after `verify6/after_crop_bubble_and_notes_clear.jpg` (probe: 4 Minerals/Iron labels behind the bubble hidden), labels back once the bubble closes `verify6/after_06_after_click_bubble_gone_labels_back.jpg`.
22. **LOW - speech bubble disappears on its own** (Brian t613u, 2026-12-01: "make the speech bubbles dismissable through a click instead of just disappearing"). **FIXED 2026-12-01:** stays until clicked; see HUD text layers. Verified-by-bot with a real mouse click: still up after 22 s and 30 s+ (`verify6/after_02_bubble_still_up_t22s.jpg`, `after_05_bubble_still_up_after_30s.jpg`), gone after one click with nothing selected, placed or surveyed behind it (`after_06_after_click_bubble_gone_labels_back.jpg`), a new complaint still shows after a dismiss (`after_07_new_complaint_after_dismiss.jpg`), and closes again on click (`after_08_second_dismiss_gone.jpg`).
18. **BOT GAPS (harness, not the game).** `MainGameUiPlaythrough` only surveys toward ice `?` marks, so it can't find the Minerals pad. It doesn't End Week while the Deep-Core builds, because that build isn't in `Board.Sites`. It only offers the Windmill at step 5, but the game asks for it at step 4. It never builds a Greenhouse or the Commons. r3 and r4 needed manual help for these; log lines with `intervention` are in `r3_steps.jsonl` and `r4_steps.jsonl`.

---

## Awaiting Brian's Play check

These are in the current build and still need a new Play from Brian:

- [ ] Bright magenta ring now framing each unrevealed `?` glyph (replaced the ground ring 2026-12-01; bot-verified, needs Brian's look). Old note: Bright magenta ground rings around unrevealed `?` marks - verified-by-bot 2026-12-01 (rings visible in all runs; pulse not checked; see Open bug 11 for the `?` floating above the ring)
- [x] Habitat prompt when the Deep-Core finishes - verified-by-bot 2026-12-01 (wk 9 objective and note, `r3_052_w09_s3_card_Habitat.jpg`). Not checked: the early-survey message (the bot never surveyed before 20 beds)
- [x] Deep-Core gate: a finished Deep-Core moved step 2 to 3 (wk 9, r3 and r4) - verified-by-bot 2026-12-01. Not checked separately: the Minerals/Materials name cases and the rebind on hand refresh
- [x] Colonist complaints (food, beds, rest bubble + note) - Brian confirmed in Play 2026-12-01 ("perfect"); verified-by-bot 2026-12-01 (`verify2/w1_024...`, `verify2/w1_058...`); needs Brian's look at wording and placement
- [ ] Overtime / work rotation complaint (GB-24) - verified-by-bot 2026-12-01 with staged fatigue (`verify5/ot_01_w14_level1_no_engineer_relief.jpg`, `verify5/ot_02_w15_level2_builder_overtime.jpg`); needs Brian's Play check of wording and whether it fires when he feels the crew is overworked
- [ ] Speech bubble stays until clicked; deposit names no longer draw over the bubble or notes (GB-25) - verified-by-bot 2026-12-01 (`verify6/after_*`); needs Brian's Play check that the click feels right and nothing behind the bubble reacts
- [ ] Automatic shift rotation and Request crew (items 8–9, GB-26) - needs Brian's Play check of hand-off notes (who, skill, output), the Command Post Request crew button, arrival, and blocked reasons. Cost is 8 Materials and can be changed after Play.
- [ ] Experience and upgrades (item 10, GB-27) - needs Brian's Play check of the Upgrade screen after a story step (from the first Ice Aquifer on), training a colonist, upgrading a finished building with Materials plus one colonist's XP, and the white notes. Building upgrades should only appear after 20 beds. Shots: `Playtests/2026-12-01/verify8/`.
- [ ] Post-contract terraforming milestones (item 11, GB-28) - **Goals superseded 2026-12-03 by item 18 phases 2–7 (22-goal real-threshold ladder); Continue and meters still apply.** needs Brian's Play check of the contract win screen's Continue button, the four goals (air 0.30 atm, warmth 0°C, liquid water 5%, first outdoor plants), the meters, a milestone completing, and the Upgrade screen after it. Thin-air and cold complaints were skipped and are not in this build. Shots: `Playtests/2026-12-01/verify9/`.
- Colonists hidden inside the Command Post (not on the roof) - partly checked by bot 2026-12-01: no dots were seen on the Command Post roof in wk 1-10 screenshots, but the camera was too far away to be sure. Still needs Brian's Play check
- [ ] Planet map and outpost camps (item 18 phase 1) - verified-by-bot 2026-12-02 (`Playtests/2026-12-02/planet-map/`, `Playtests/2026-12-02/outposts/`); needs Brian's Play check of the map after Keep Playing, founding a camp, going to an outpost and back, building there, recalling a colonist, the report line and the costs.
- [ ] Full terraform chapter (item 18 phases 2–7, A1 oxygen win) - verified-by-bot 2026-12-03 with shortcuts (`Playtests/2026-12-03/terraform-full/`); needs Brian's Play check of the Projects box, goal Upgrade screens with year skips, trade routes, the living-planet win, and real pacing without top-ups
- [x] Storm power message - verified-by-bot 2026-12-01 (wk 17: "camp power went out, but the Windmill is keeping the Atmosphere Processor running", `r4_076_w17_s5_storm_end_week_after.jpg`)

---

## Proposed changes (need Brian's approval)

1. **Fix the white notes and yellow hint overlapping above the cards.**
   - Problem: the white update/notes text and the yellow hint share the same band above the hand, so the yellow bar covers the white notes (see **Open bugs**).
   - Proposal: move `weekReportText` so its box sits fully above the yellow hint bar (`AboveCardDockY + 76` plus a small gap), and give it enough height for a few lines. Optionally add a dark background so the notes stay readable. Or hide or shrink the yellow hint while a white note is up. Adjust the stats panel bottom inset if the notes move up into it.
   - Likely files: [`MainGameHUD.cs`](Assets/Scripts/UI/MainGameHUD.cs), [`MainGameUiLayout.cs`](Assets/Scripts/UI/MainGameUiLayout.cs).
   - Risk: notes could then hit the stats panel or a briefing card; a Play has to confirm a long yellow hint and a multi-line white note can both be read.
   - Approved: [x] (Brian, 2026-12-01: fix the cosmetic bugs) - **done**, see Open bug 1.

2. **Let Iron, Gas, and Regolith (Basalt) help pay for buildings.** (Idea only — not scheduled.)
   - Problem: those mines add typed stocks, but buildings only spend Materials.
   - Proposal: decide whether and how those stocks can pay for buildings, then write the rule here before any code.
   - Likely files: `MainGameColony`, `MainGameCardMap`, spend/refund paths, HUD stock text.
   - Risk: the Materials budget and Deep-Core gate could become unclear if other stocks start paying.
   - Approved: [ ]

3. **Regenerate a Minerals pad if none is in range.** (Idea only — not scheduled.)
   - Problem: `EnsureMaterialsSurveyTarget` only lights an existing in-range Minerals `?`. If no pad is in range, the Deep-Core has nowhere to go.
   - Proposal: define when and where a replacement pad may appear, without touching ice or the second-ice hold.
   - Likely files: `MainGameController.EnsureMaterialsSurveyTarget`, deposit bootstrap.
   - Risk: a new pad in the wrong place could confuse Survey Team routing.
   - Approved: [ ]

4. **Shuttle Materials crate.** (Idea only — not scheduled.)
   - Problem: the mid-run Materials squeeze is still tight even with 108 starting Materials and the Deep-Core.
   - Proposal: if Brian wants a second income beat, add a one-time Materials crate when the shuttle lands, with the amount written here first.
   - Likely files: shuttle landing in `MainGameColony`, week briefing / notes.
   - Risk: too much stock would remove the need for the Deep-Core.
   - Approved: [ ]

5. **Delete the Pedestal block in IceMarkers.** (Idea only — not scheduled.)
   - Problem: leftover pedestal drawing may still sit under ice marks.
   - Proposal: only if Brian unlocks it. [`MainGameIceMarkers.cs`](Assets/Scripts/MainGame/MainGameIceMarkers.cs) is **LOCKED** by [`.cursor/rules/survey-team-snap-locked.mdc`](.cursor/rules/survey-team-snap-locked.mdc). Do not edit it for this without a clear unlock.
   - Likely files: `MainGameIceMarkers.cs` (locked).
   - Risk: any edit there can break the locked Survey Team snap.
   - Approved: [ ]

6. **Walking avatars.** (Idea only — not scheduled.)
   - Problem: colonists are dots, not walking people.
   - Proposal: only if Brian wants this later. Keep Command Post-homed people hidden inside the hull.
   - Likely files: `MainGameColonistDots`, related colonist visuals.
   - Risk: cost on the main thread; dots must stay hidden while the Survey Team card is armed so they are not mistaken for a `?`.
   - Approved: [ ]

7. **Camera zoom.** (Idea only — not scheduled.)
   - Problem: Brian has mentioned zoom as a later quality-of-life idea.
   - Proposal: only if Brian wants it. The Survey Team card must still not auto-pan the camera ([`.cursor/rules/survey-team-no-camera-fly.mdc`](.cursor/rules/survey-team-no-camera-fly.mdc)).
   - Likely files: player camera / `PlayerInput`.
   - Risk: zoom could fight hand scrolling or the locked Survey Team camera rule.
   - Approved: [ ]

8. **Rotate workers (shift hand-off).** Approved 2026-12-01 (Brian t613s2226, t614u). Built 2026-12-01.
   - **Decisions:** automatic only (no "Rotate shift" button) — "The colonists should handle it and be improved by upgrading." Hand off at fatigue 65, before overtime. A Generalist may cover a Greenhouse at half a Grower's output when no Grower is free, with a white note. Builders mid-build are not swapped. Survey crews are left alone. Hungry, thirsty, sick or resting colonists are not relief. A hand-off does not need a free bed. The overtime complaint stays, and now only fires when no one can take over.
   - **Skill rule (Brian t614u; there were no skill levels in code, only traits, so a small 1–3 skill was added):** every colonist has a shift skill of 1 Rookie, 2 Trained, or 3 Veteran. Landing and shuttle crew start Trained (2). Requested crew arrive Veteran (3), which is how upgrading improves the rotation. Hand-off picks the free, willing relief with the right trait (fatigue under 50, not hungry or thirsty) who has the highest skill, then a specialist before a Generalist, then the lowest fatigue. Shift output and fatigue scale with the incoming colonist's skill. A Trained Grower still grows 70 meals a week (unchanged). Yield is base × skill / 2, then half if a Generalist is covering: Grower 35 / 70 / 105, Generalist cover 17 / 35 / 52. On a shift (Atmosphere Processor, Greenhouse, research), weekly fatigue is 20 / 15 / 10 for Rookie / Trained / Veteran. Builds and surveys stay at 15. Atmosphere Processor air and ice numbers are unchanged. The white note names who took over, their skill, and the resulting output or fatigue: "Kenji (Veteran Engineer, skill 3) took over the Atmosphere Processor shift from Mara (fatigue 70). They tire more slowly (10 fatigue a week)."
   - **Code:** `RotateShifts` in [`MainGameColonists.cs`](Assets/Scripts/MainGame/MainGameColonists.cs), called from `SettleNeeds` after the harvest and before fatigue is added. Relief picker shared with the overtime complaint (`FindShiftRelief`). Constants in [`MainGameData.cs`](Assets/Scripts/MainGame/MainGameData.cs). Tests: `Rotation_*`, `Skill_*`.
   - Approved: [x] (Brian, 2026-12-01)

9. **Upgradable crew (add colonists of a chosen type).** Approved 2026-12-01 (Brian t613s2226). Built 2026-12-01.
   - **Decisions:** a **Request crew** button on the Command Post (right-click menu). All types can be requested: Builder, Engineer, Surveyor, Scientist, Grower, Hauler, Generalist. Cost starts at **8 Materials** (Brian skipped the number; noted as adjustable after Play). Arrival is a 2-week supply drop, one request at a time. Caps: 2 per type, 6 extra in total. Needs a free bed and food lasting at least 3 weeks after they arrive; otherwise the button shows a plain reason. Unlocks only after the shuttle lands — no prologue step is added or moved, and the second-ice hold is unchanged. Requested colonists arrive Veteran (skill 3) so they improve the rotation (see item 8). They count in food and bed complaints with the real new numbers.
   - **Code:** `TryRequestCrew` / `ArriveRequestedCrew` in `MainGameColonists.cs`, arrival from `EndWeek` in `MainGameColony.cs`, Command Post menu in [`BuildingContextMenuUI.cs`](Assets/Scripts/UI/Containers/BuildingContextMenuUI.cs). Cost constant `CrewRequestMaterialsCost`. Tests: `CrewRequest_*`.
   - Approved: [x] (Brian, 2026-12-01)

10. **Experience and upgrades (colonist skills and buildings).** Approved 2026-12-01 (Brian t615u, t615s2239, t615s2250). Built 2026-12-01.
   - **Superseded in part by item 13 (APPROVED 2026-12-02, Brian t643u):** training now spends Upgrade Points (on-the-job XP gives a discount) instead of the 5 / 8 / 14 XP costs, and building upgrades cost Upgrade Points plus Materials, with no colonist XP payer. The rest of this item still applies.
   - **Decisions:** each colonist earns their own experience. The player picks who to train; only those with enough XP can level. Expert (skill 4) is the cap. An Upgrade screen (paused, like a briefing) comes up after every locked prologue step from 1 on — after the existing step-advance announcement / Mara briefing is dismissed, never instead of it. No screen after finding the first ice (step 0). The old "every 4 weeks after the contract" idea was dropped; later junctures will come from post-contract story milestones (item 11) once approved. `EnqueueUpgradeJuncture` is the hook. Building upgrades cost **Materials and experience**, and first appear after step 3 (20 beds). Atmosphere Processor upgrades add air only; `IceConsumedPerWeek` stays 4. Ice Aquifer harvest and Command Post seats are not upgraded. The locked prologue order and `StoryCheckAndAnnounce` are unchanged. Request crew still arrives Veteran with 0 XP (item 9).
   - **Experience.** Awarded on End Week for work that week: **2 XP** on a matching-trait shift (Atmosphere Processor Engineer, Solar Greenhouse Grower, research Scientist); **1 XP** for a Generalist covering a Greenhouse, or a week spent building or surveying; none while idle, resting, or sick. Shown on the right-hand SKILLS list and on the Upgrade screen.
   - **Skill costs.** Rookie → Trained 5 XP; Trained → Veteran 8; Veteran → Expert 14. Expert Grower yield is 140; shift fatigue is 5 a week. Builds and surveys stay at 15.
   - **Building upgrades.** One finished copy at a time, two tiers (I and II). **Cost:** Materials from the colony pile (6 then 10) **and** XP from one colonist the player picks (4 then 8). Default investor: the colonist who works that building, otherwise the one with the most XP who can afford it. Effects: Greenhouse +20 meals at the Trained baseline (skill still scales); Habitat +4 beds (not Command Post seating); Commons +5 day-off seats; Solar or Windmill +1 power; Deep-Core +4 Materials a week; Atmosphere Processor +4 air a week (ice use stays 4). The step 3 bed gate uses un-upgraded bed counts (`BaseBeds`), so one dome cannot skip 20 beds.
   - **UI.** Colonist list (Select + Train) and, after step 3, a building list, plus Skip. A white note records each choice. Colonist complaints still name exactly what they need; they do not spam about XP.
   - **Code:** [`MainGameUpgrades.cs`](Assets/Scripts/MainGame/MainGameUpgrades.cs), [`MainGameUpgradePanel.cs`](Assets/Scripts/UI/MainGameUpgradePanel.cs), XP and skill 4 in `MainGameColonists.cs` / `MainGameData.cs`, juncture queue from `StoryCheck` after the briefing in `MainGameBriefingPanel` / `MainGameHUD`. Tests: `Upgrade_*`, `Skill_ExpertGrowerYields140_Fatigue5`.
   - **Balance risks (for Play).** Expert 140 meals, or a Greenhouse bonus on Veteran 105, can erase food pressure for 18 people (126 meals a week). Materials plus XP on buildings compete with new construction and with training. Expert fatigue 5 may make overtime rare. Numbers are starting values.
   - Approved: [x] (Brian, 2026-12-01)

11. **Post-contract story steps (terraforming milestones).** Approved 2026-12-01 (Brian t615s2260). Built 2026-12-01.
   - **Decisions:** four milestones in this order: air pressure **0.30 atm**, temperature **0°C** (plant-safe line 5°C), liquid water **5%**, then first outdoor plants. The contract win screen still plays at locked step 6; the terraform chapter starts after Keep Playing on the Prologue Complete panel (was Continue / YOU WIN before t654u). Heat comes from finished, powered Atmosphere Processors (+3°C a week each) and Windmills (+2°C a week each). A heater building is later, not in this build. Each milestone ends with the Upgrade screen (`EnqueueUpgradeJuncture`). Thin-air and cold colonist complaints were skipped — **not in this build**, noted as later. Locked prologue steps 0–6 and `StoryCheckAndAnnounce` are unchanged. `IceConsumedPerWeek` stays 4. Aquifer harvest amounts and Command Post seats are unchanged.
   - **Meters and goals.** The colony tracks air pressure, temperature, and surface water (drinking tanks are separate). After the contract, these show on the banner, the GOALS list, and the guide. Atmosphere Processor air output also raises pressure (0.002 atm per air unit, so 12 air ≈ 0.024 atm a week, about 12 weeks to 0.30 from 0.01). Ice harvest still adds the usual ice to stock; at or above 0°C, that same harvest also adds 0.0625% surface water per ice unit (8 ice ≈ 0.5% a week, about 10 weeks to 5% with one aquifer, or about 5 weeks with two). Plants appear near camp when all three plant-safe lines are met (0.30 atm, 5°C, 5% water).
   - **Pace (typical 1 Atmosphere Processor + 1 Windmill):** air and 0°C about 12 weeks after the contract, 5°C about a week later, then liquid water 5–10 weeks depending on aquifers, then plants. Whole chapter roughly **17–22 weeks**.
   - **Code:** [`MainGameTerraform.cs`](Assets/Scripts/MainGame/MainGameTerraform.cs), constants in `MainGameData.cs`, Keep Playing / Main Menu on the Prologue Complete panel in `GameOverUI.cs` / `MainGameController.ContinueTerraformChapter`. Tests: `Terraform_*`.
   - Approved: [x] (Brian, 2026-12-01)
   - **Later proposal:** item 18 (APPROVED 2026-12-02, Brian t678s2514) redesigns this chapter around real-life terraforming methods. Phase 1 (planet map and outpost camps) is built; item 11's goals and methods stay until phase 2.

## Full game roadmap (APPROVED 2026-12-02; moderate content list still proposed)

Proposed item 12, updated 2026-12-02 after Brian t635u. **Plan only: no code until Brian approves each remaining sub-proposal.** Every gameplay or balance item below still needs approval unless marked as Brian's decision or as APPROVED; items marked cosmetic or bug follow the usual rule (cosmetic needs no plan; the first-ice `?` fix needs Brian to unlock a locked file). All numbers in remaining sub-proposals are suggestions. Approved: [x] (Brian t635u, 2026-12-02: moderate content scope closed the last open key decision). The moderate content list, A3, A4, B-R1–B-R3, and the remaining balance items are still proposed.

**Brian's decision (2026-12-01, t619u, t620u):** no fixed chapters. After the locked prologue, the game is **roguelike rounds**. Each round is one small terraforming goal — a small step along the air, temperature, water and plant meters (and population). Each finished goal opens an upgrade juncture on the existing Upgrade screen. Rounds repeat until the planet is fully terraformed; that is the end and the win. The old Chapter 3 "Thaw" / 4 "Green" / 5 "Open Sky" structure is dropped.

**Brian's choices (2026-12-01, t620s2287):**
1. **Final line: longer.** Win at 1.00 atm, 15°C, 40% water, 70% plants, plus a required population. **Population 48, rounds at 24 / 36 / 48, 16 later rounds, and a raised crew cap are APPROVED 2026-12-02 (Brian t628u)** under A1–A2.
2. **Roguelike: everything plus meta-progression.** Choose-one-of-three next goals, a perk pick, a random event each later round, and unlocks that carry over between runs. **The Colony Ledger (earn/spend rules) is APPROVED 2026-12-02 (Brian t628u)** under B-R4.
3. **Fail state: hard failure.** After the contract, the corporation can cancel again. **The cancel triggers and warnings are APPROVED 2026-12-02 (Brian t628u)** under E5.
4. **Content scope: moderate.** **APPROVED 2026-12-02 (Brian t635u).** A handful of new buildings (Heater, Water Pump, Outdoor Farm, Seed Lab, Air Reservoir, Habitat Annex), new upgrade offers, and a few events and disasters; no new colonist type. The concrete list is the proposal under D (Approved: [ ] until Brian OKs the list).
5. **Shifts and time skips** (Brian t627u, 2026-12-02): the tick is renamed from week to an undated **shift**. End Week becomes End Shift. The in-world calendar only moves at each terraform round's Upgrade screen. **The 12-year skip (240 years, land 2184 / finish ~2424, next generation inherits taught skills, buildings and supplies carry over, skip never completes a goal) and the player-facing week-to-shift text rename are APPROVED 2026-12-02 (Brian t628u).** Details in section J.

The ten reuse systems in **Vertical slice (locked 2026-12-01)** still apply. The locked prologue (steps 0–6) and the first four terraform goals already built (air 0.30 atm, 0°C, liquid water 5%, first outdoor plants; plants also need 5°C) stay as they are. Those four are the first four rounds. Continue on the contract win screen still starts this ladder.

### A. Goal-round ladder

- **A1. Final "planet terraformed" line** (Brian, 2026-12-01, t620s2287; **breathable-oxygen win condition APPROVED 2026-12-03, Brian t680s2531**, see item 18: the win now also needs a breathable oxygen fraction, and item 18's staged real-threshold milestones replace the first four goals): all of these must be met to win: air **1.00 atm**, temperature **15°C**, liquid water **40%**, plant cover **70%**, and a required population. **Population number and extra steps (APPROVED 2026-12-02, Brian t628u):** final population **48**. Required population rounds at **24, 36, and 48**. The landing crew is 12 and the shuttle brings 6, so 18 is the post-prologue floor. The current Request crew cap (6 extra, 24 total) cannot reach 48, so later rounds also need a raised cap, a second shuttle, or immigration events (part of this same approved item).
- **A2. Step size** (APPROVED 2026-12-02, Brian t628u). After the first four rounds, each later round advances **one meter by one step** from this table:

  | Meter | First four (already built) | Later steps |
  |---|---|---|
  | Air (atm) | 0.30 | 0.50, 0.75, 1.00 |
  | Temperature (°C) | 0, then 5 (plant-safe) | 10, 15 |
  | Liquid water (%) | 5 | 10, 20, 30, 40 |
  | Plant cover (%) | first outdoor plants | 15, 30, 50, 70 |
  | Population (now required) | 18 after the shuttle | 24, 36, 48 |

  That is **16 required later rounds** (3 air, 2 temperature, 4 water, 4 plants, 3 population), plus the first four, for **20 rounds after the contract**. Prerequisites stay in force: water only melts at or above 0°C; plant-cover goals only after the first plants; the 10°C and 15°C goals wait until 5°C is done; population goals need beds and food for that count. Suggested pace is still **4–8 shifts per small goal**, typically about 5–7. The first four already take about 17–22 shifts; the 16 later rounds would be about 80–112 shifts. Whole terraform ladder: roughly **100–135 play shifts after the contract** (a long sitting at 4x, likely two sessions). Those are play ticks, not calendar weeks. The in-world date jumps at each Upgrade screen and covers a few centuries (section J). If meters run ahead, several thresholds can be crossed close together, so shifts may land on the low side, but each crossed step still queues its Upgrade screen. Heat after 5°C is currently fast (about 5°C a shift from one Atmosphere Processor and one Windmill), so later temperature rounds still need the Heater and/or a slower late-game heat rate (see E4).
- **A3. Goal-round generator** (proposal, awaiting approval). Replace the hard-coded `TerraformMilestone` 0–4 path with a list of goal definitions (id, meter, target, narration, juncture id, prerequisites). The first four definitions must play exactly as they do now. After that the generator offers the next eligible steps from the table. Tests: first four unchanged; later goals complete one at a time; juncture queued once; ice use, harvest and seats unchanged.
- **A4. How the next goal is chosen** (Brian chose choose-one-of-three, t620s2287). **Offer rules (proposal, awaiting approval):** after each Upgrade screen, offer **choose-one-of-three** eligible next steps (one per meter that still has room and meets its prerequisites). The player picks the next round. Every required meter, including population, must still reach the final line; only the order after the first four is chosen.

### B. What makes it roguelike

Brian chose everything plus meta-progression (2026-12-01, t620s2287). The four parts below are in. B-R1, B-R2 and B-R3 concrete rules are still proposals awaiting approval. **B-R4 (Colony Ledger) is APPROVED 2026-12-02 (Brian t628u).**
- **B-R1. Choose-one-of-three offers** (proposal, awaiting approval). (1) the next-goal offer in A4, and (2) a perk pick at the same Upgrade screen (examples: a free building tier, a temporary yield bonus, a one-time crew arrival, a disaster ward). Skills stay capped at Expert. Perks do not replace training or building upgrades.
- **B-R2. Random event or disaster each later round** (proposal, awaiting approval). After the first four, each new round can roll one event (cold snap, dust, melt flood, supply delay). Colonists voice it under the shortage-voice rule, and there is a counter-play building or card. The opening dust storm in the prologue stays as it is.
- **B-R3. Escalating difficulty** (proposal, awaiting approval). Later steps take more shifts or need more buildings. Events get harsher. Food and housing pressure rise as the population goals come in.
- **B-R4. Meta-progression across runs** (APPROVED 2026-12-02, Brian t628u). Between runs, a **Colony Ledger** persists. In-run colonist XP, skill levels, building tiers, climate meters, faith, satisfaction and stocks do **not** carry over (each landing starts a fresh crew and a fresh planet), unless a spent Ledger perk says otherwise.

  **How it is earned (APPROVED 2026-12-02, Brian t628u):** each finished terraform round in that run grants 1 Ledger Point. Reaching the contract (prologue win / Continue) grants 2, so a later cancel is not worth zero. Winning the full terraform (all of A1) grants a bonus of 5.

  **How it is spent (APPROVED 2026-12-02, Brian t628u):** a short "Next landing" screen before a new run. Spend points on one or more of: a starting perk (choose 1 of 3, cost 2–4) such as extra Materials, a Veteran already in the landing crew, a pre-placed Solar Array or Greenhouse, longer opening food, or first ice already revealed; a new landing site (cost 3–5); an earlier card in the opening pool (cost 3); or a Request crew cap increase of +2 (cost 4), which also helps later runs reach population 48.

### C. Deferred items
- **C1. Heater building** (needs approval): uses power, adds °C a shift (suggest +4), costs Materials. Unlocks when the first temperature goal above 5°C is offered, so the built 5°C line and Windmill heat stay as they are.
- **C2. Thin-air and cold complaints** (needs approval): Brian skipped these in item 11. Colonists name the problem and the fix (needs more air, needs heat) under the shortage-voice rule. They warn; they do not themselves cancel the contract. Cancel is only through the hard-failure triggers in E5.
- **C3. Power shortage complaint** (needs approval): the colony still has no power-shortage signal (Open bug 16).
- **C4. Bed complaint rewording** (needs approval): "X beds for Y people," spoken by a crew member, recounted in a clean run.
- **C5. Typed stocks paying for buildings** (item 2, undecided): Iron, Gas and Regolith as build costs for later buildings.

### D. New buildings and colonist types (scope: moderate, APPROVED 2026-12-02, Brian t635u; concrete list still proposed)
- **D1. Buildings:** the six in the moderate content list below: Heater (C1), Water Pump, Outdoor Farm, Seed Lab, Air Reservoir, Habitat Annex. Each has tier 1–2 upgrades through the existing screen.
- **D2. Third upgrade tier** for the Habitat Domes, Greenhouse and Atmosphere Processor (air only), unlocked after a midpoint goal (suggest air 0.50 or water 10%). Aquifer harvest and Command Post seats stay fixed. These three are also in the moderate upgrade-offer list.
- **D3. Colonist types:** **keep the 7** (moderate, t635u: no new colonist type). A Botanist or Medic is out of scope unless Brian later opens a larger pack; any new role would still have to use skill 1–4, XP, rotation and Request crew.

**Moderate content list (PROPOSED, awaiting approval). Approved: [ ]**

Brian chose moderate (t635u, 2026-12-02): a handful of new buildings, new upgrade offers, and a few events and disasters so later goal stretches feel different, all reused through the existing building, Upgrade, power, stock and shortage-voice systems. No new colonist type. No new landing-site pack (landing sites stay a Ledger spend, B-R4). Balance rates below are TBD unless noted. Plan only until this list is approved.

**Buildings (6).** Each is a new placeable with a hand card, Materials cost, build time and a crew job, like the existing Habitat Domes, Solar Greenhouse or Atmosphere Processor. Tier 1–2 upgrades go through the existing Upgrade screen. Aquifer harvest and Command Post seats stay fixed.
- **Heater:** uses power and adds planet heat each shift (rate TBD; C1 suggested +4). Unlocks when the first temperature goal above 5°C is offered (10°C band). Colonists in the cold name the Heater, or more power to run it.
- **Water Pump:** turns melt into progress on the liquid-water meter. Unlocks with the first water goal above 5% (10% band). Colonists name a Water Pump when melt is sitting unused.
- **Outdoor Farm:** grows meals from outdoor plant cover (a Grower or Generalist, same skill, XP and rotation as the Solar Greenhouse). Unlocks after the first outdoor plants. Used in plant-cover and population rounds (24–48). Colonists name an Outdoor Farm when the Greenhouses cannot feed the headcount.
- **Seed Lab:** speeds plant-cover progress (a Scientist can run it). Unlocks with the first plant-cover goal (15% band). Colonists name a Seed Lab when plant cover is stalling.
- **Air Reservoir:** stores colony Oxygen (the stock, not planet pressure) so later air or dust trouble has a longer runway before the two-shift cancel. Unlocks with the first later air goal (0.50 atm band). Colonists name stored air and an Air Reservoir when the runway is short.
- **Habitat Annex:** adds beds (count TBD) through the existing bed system; does not change Command Post seating or aquifer harvest. Unlocks with the first population goal (24). Colonists name how many beds they have and how many they need, and ask for a Habitat Annex.

**Upgrade offers (8).** Shown as choose-one-of-three picks or building-upgrade rows on the existing Upgrade screen at the end of a round. Perks do not replace training or building upgrades; skills stay capped at Expert.
- **Atmosphere Processor air tier 3:** more planet air per shift; ice use stays 4. Unlocks after a midpoint air goal (0.50 atm).
- **Habitat Domes tier 3:** more beds on existing domes. Unlocks when the population-24 goal is offered.
- **Solar Greenhouse tier 3:** more meals at the Trained baseline. Unlocks when population 24 or plant cover 15% is offered.
- **Heater upgrade (tier 2):** more heat per shift (rate TBD). Unlocks when the 15°C goal is offered.
- **Water Pump upgrade (tier 2):** faster liquid-water progress (rate TBD). Unlocks when a later water goal (20% or 30%) is offered.
- **Seed Lab upgrade (tier 2):** faster plant-cover progress (rate TBD). Unlocks when a later plant-cover goal (30% or 50%) is offered.
- **Disaster ward (perk):** the next later-round event is cancelled or weakened (exact effect TBD). Offered after the first four rounds, on any later Upgrade screen.
- **Veteran arrival (perk):** one Veteran of a chosen existing type lands, counting toward the crew cap. Offered when a population goal (24, 36 or 48) is in play.

**Events and disasters (5).** After the first four rounds, a later round can roll one event. Colonists voice it under the shortage-voice rule (named speaker, a specific need, once per change). None of these cancel the contract by themselves; cancel stays the E5 triggers. The prologue dust storm stays as it is.
- **Cold snap:** heat gain stalls or dips for a few shifts (amount TBD; cannot complete the next heat goal for free). Especially during the 10°C and 15°C rounds. Colonists name the cold and ask for a Heater or power to run it. Counter: Heater and power (Windmill or Solar).
- **Dust haze:** a later dust (not the prologue storm) darkens Solar and shortens the Oxygen runway (duration TBD). Especially during the 0.50–1.00 atm rounds. Colonists name stored air, a Windmill, or an Air Reservoir. Counter: Windmill power, Air Reservoir, keep Oxygen above zero.
- **Melt flood:** melt runs off unused; liquid-water progress stalls until a Water Pump is running (duration TBD). During the 10–40% water rounds. Colonists name a Water Pump. Counter: Water Pump.
- **Supply delay:** Materials income from the Deep-Core pauses for a few shifts (TBD), or a build waits on Materials. Any later building-heavy round. Colonists name Materials and the Deep-Core. Counter: a Materials stockpile, a second mine if a pad is free, or wait it out.
- **Crop wilt:** Greenhouse and Outdoor Farm yields drop, or plant-cover progress stalls (amount TBD). During the 15–70% plant rounds and the population food stretches. Colonists name a Seed Lab or another Greenhouse or Outdoor Farm. Counter: Seed Lab, extra food buildings.

### E. Difficulty and balance passes (needs approval)
- **E1. Crew cost:** 8 Materials is a placeholder and probably too cheap. Suggest 12 for Builder, Engineer and Surveyor, and 16 for Scientist and Grower, then a bot run.
- **E2. Grower food pressure:** a Veteran Grower makes 105 meals and an Expert 140, so one Grower nearly feeds the early colony, but 48 people need 336 meals a shift. Options: keep, cap yield per greenhouse, or grow food needs with population (Outdoor Farms in D1 would also help). Decide after Brian's Play.
- **E3. Food timing** (Open bug 2): food runs out before the greenhouse unlocks (landing food lasts about 12 shifts; greenhouse unlocks at 20 beds). Options: unlock the greenhouse at step 2, or raise landing food. Colonists already warn.
- **E4. Terraform pace and XP costs:** recheck 5 / 8 / 14 XP and the 0.002 atm per air, +3 and +2 °C and 0.0625% melt rates against a 4–8 shift round and the longer 100–135 shift ladder. Late-game heat may need to slow down (see A2).
- **E5. Hard failure after the contract** (Brian, 2026-12-01, t620s2287: the corporation can cancel again). **Triggers and warnings (APPROVED 2026-12-02, Brian t628u):** reuse the existing Faith and Satisfaction meters and `CancelContract` path, which today stop cancelling once step 6 is reached. After Continue, they work again, as follows:
  - **Cancel at End Shift** if Faith is 0 or Satisfaction is 0 (same instant rule as the prologue).
  - **Cancel at End Shift** if colony air (the Oxygen stock, not planet pressure) has been 0 for **two** consecutive End Shifts, or if Food has been 0 for two consecutive End Shifts. The extra shift is so a late-round event cannot end the run with no warning.
  - **Warnings, once per drop, through Mara and the shortage-voice rule:** at Faith or Satisfaction 20, a first "the corporation is watching" warning; at 10, a second, sharper warning. When Food or Oxygen first hits 0 after the contract, colonists already name the shortage, and Mara adds that one more shift like this will cancel the contract.
  - Thin air, cold, or a disaster (C2, B-R2) do not cancel by themselves; they only matter if they drive Faith, Satisfaction, Food or Oxygen into the triggers above.
  - A cancelled later run still awards the Ledger Points earned up to that point (B-R4), then returns to the Next landing screen.
- **E6. Bot and Brian pacing runs:** one full until-win run of the prologue, the first four rounds, and a stretch of later rounds. This needs an editor restart first, because Unity's memory stays near the 6G cap.

### F. Polish backlog already offered (cosmetic, no plan needed once Brian says go)
- **F1. Mara milestone line:** her shift card starts with the generic "crew held the camp, nothing moved the air" line; lead with the milestone line when a goal completes.
- **F2. Old storm goal line:** "[OK] Held air through the storm" still sits above the terraform goals after the contract; drop or collapse it.
- **F3. Plant visibility:** the first outdoor plants (green capsules) are hard to see at the default camera; make them readable.
- **F4. Cramped Upgrade panel:** the list scrolls in a small box; give it room and a clearer cost line. Later this is also where the choose-one-of-three offer would appear.
- **F5. Win-screen leftovers** (Open bug 8) and **Game Over stays into the next run** (Open bug 9).

### G. Open bugs to close (bug fixes; no plan needed unless they change gameplay)
- **G1. First-ice `?` marks** (Open bug 11): the leftover `?` over unrevealed first-ice tiles is in locked `MainGameIceMarkers.cs`. Needs Brian to unlock the file and pick a behavior.
- **G2. Eight failing colony tests**, verified by running every `MainGameColonyTests` method on 2026-12-01 (129 pass, 8 fail). Several look stale after the HUD and economy changes: `SecondIceDrill_TwoAquifersOnFirstPadOnly_IsFalse`, `SecondIceDrill_AquiferBesideSecondaryIce_IsTrue` and `RevealIceTilesForSurvey_Step4_RevealsHiddenIce` (the board has no hidden second ice); `EndWeek_MineSource_CreditsMineralsAndDepletesDeposit` (got 116, wanted 8); `EndWeek_QuietWeekLosesFaith_FinishedStepGainsFaith` (86 vs 72); `Stats_Landing_ShowsTheCrewAndTheFirstGoal`, `Stats_StoppedCrew_NamesTheWaitingJob` and `Stats_BedsGoal_ShowsHowManyAreReady` (the text layout changed). First check which are real bugs, because this ran by reflection; then fix the test or the code. This must not touch the locked step order.
- **G3. Hint disagrees with objective** (Open bug 7): the yellow hint must always match the banner objective, including terraform goals and later rounds.
- **G4. Engineer warning at step 5** (Open bug 14) and the **LOW POWER tag** meaning (Open bug 16).
- **G5. Bot gaps** (Open bug 18): the bot cannot reach Minerals, never builds a Greenhouse or Commons, and cannot play the terraform rounds by itself.

### H. Suggested build order (one milestone at a time, each needs approval and ends with tests, screenshots, and Brian's Play check)
1. **M0 Stabilize:** G2, G3, G4, F1–F5, then restart the editor and run the bot to the win once. No gameplay change.
2. **M0b Shifts and calendar HUD:** player-facing week → shift rename (section J) is **APPROVED 2026-12-02 (Brian t628u)** and is the first code step. Time-skip length and skip effects are also approved (t628u): then show the year and "12 years later" on terraform Upgrade screens. No identifier rename. Do not touch locked files.
3. **M1 Balance pass:** E1–E4 and C4, using the bot and Brian's Play notes. Update PK numbers.
4. **M2 Goal-round generator:** A3 as a refactor plus the later-step table (A1–A2). The first four rounds must play exactly the same; later rounds then continue from the table (fixed next-step, no offers yet).
5. **M3 Deferred systems:** C1, C2, C3, and the Heater only from D1. Re-enable hard failure after Continue (E5).
6. **M4 More buildings as later goals need them:** the approved moderate set (Water Pump, Outdoor Farm, Seed Lab, Air Reservoir, Habitat Annex, D2, and the population-cap path needed for 48 people), once the moderate content list is approved. The Heater is in M3 (C1).
7. **M5 Roguelike layer:** A4, B-R1, B-R2, B-R3 (choose-one-of-three, perks, events, escalating difficulty).
8. **M6 Final win and meta-progression:** win screen when all of A1 is met, plus the Colony Ledger and Next landing screen (B-R4).
9. **M7 Full-run tuning:** E6, bot until-win across later rounds, difficulty settings, final polish.


### J. Shifts and time skips (APPROVED 2026-12-02, Brian t627u; skip length, skip effects, and text rename APPROVED t628u)

Approved design decision, 2026-12-02. Brian asked whether we should move away from everything being based on weeks (t625u–t626u); no earlier note of that request was found in PROJECT_KNOWLEDGE.md or AGENTS.md. The design below is what he approved ("Let's do your idea," t627u). On t628u he approved the 12-year skip, skip effects, and the player-facing week-to-shift text rename. **The text rename is approved to start. Time-skip implementation (year display, generation handoff) is approved in design and waits to be scheduled after the rename.** The locked prologue step order does not change.

- **The tick is now a shift.** Same behavior as today's week: fatigue, rotation, food, air, XP, builds, haul, research and complaints all still settle on the same beat. Only the naming and the player-facing time change. End Week becomes **End Shift**. The HUD shows something like **Shift 4 — Round 7** instead of "Week 11". During the prologue it can show **Shift 4 — Opening contract** (or just the shift number), still with no calendar date. Player-facing text that says weeks — complaints such as "about 2 weeks of food", briefings, hints, Mara cards, build and research timers — becomes shifts ("about 2 shifts of food", "1 shift to build").
- **The prologue uses shifts too.** Its locked steps 0–6, announcements, and the second-ice hold stay as they are. The in-world date during the whole prologue is the **landing year** (**Year 2184**, APPROVED 2026-12-02, Brian t628u). The calendar does not jump after prologue Upgrade screens.
- **The calendar only moves at each terraform round's Upgrade screen**, with a time skip. Mara's briefing shows something like "Year 2184 — twelve years later," and the colony state carries forward into the next round. This starts with the first four already-built terraform goals and continues through the later rounds. After 20 post-contract rounds there have been 20 skips.

**Years per skip and what happens during it (APPROVED 2026-12-02, Brian t628u):**
- **Length:** **12 years** after each of the 20 post-contract rounds, for **240 in-world years** in total — about two and a half centuries, which matches a "few centuries" of warming and outdoor plants, not fully breathable air. Land in 2184, finish the last round around 2424. (An unused alternative was 8 years on the first four rounds and 14 on the later 16, still 256 years; the approved length is the flat 12-year skip.)
- **What carries forward, unchanged:** buildings, stocks, climate meters, beds, research, and the colony's layout. The next round starts at Shift 1 with fatigue settled (the skip is not simulated tick by tick).
- **What does not jump:** climate meters and population do **not** automatically advance during the skip, and they are capped so they cannot cross the next goal for free. The skip never completes a goal. The story is that the colony held what it had won; new progress is played out in the next round of shifts. Food and air can be topped up to a safe runway so the skip itself does not start a crisis.
- **Generations (needed because 240 years is longer than a lifetime):** the named landing crew cannot still be the same people at the end. After each skip the roster is the next generation of the same types, keeping the same headcount. Skills are inherited as "taught" at the current typical level (APPROVED 2026-12-02, t628u; the drop-one-step alternative is not used). Family names can persist; a title like chief engineer can stay even if the first name changes. Ledger perks that add a Veteran still apply to the new landing, not to a 200-year-old colonist.

**Rename work (APPROVED 2026-12-02, Brian t628u; player-facing MainGame text only. Do not rename identifiers. Leave the locked `MainGameIceMarkers.cs` week string as is):**
Scoped with `rg` / a string-and-identifier scan of `Assets` on 2026-12-02.
- **Player-facing text (do this first):** in the MainGame slice, excluding tests, the playthrough bot and diagnostics, there are **80 string literals** containing week/weeks, with **96** occurrences, in **12 files**. The busiest are `MainGameColonists.cs` (42), `MainGameGuidance.cs` (18), `MainGameColony.cs` (13), `MainGameHUD.cs` (6), `MainGameWeekBriefing.cs` (4) and `MainGameColonyTime.cs` (4). **18** of those slice literals are "End Week" button or label text. Across all game C# (including archived Colony Acts UI, still excluding tests/diagnostics), **133** literals / **154** occurrences in 28 files.
- **Leave internal identifiers alone unless Brian asks to rename them:** **543** identifier occurrences in **35** files, including `EndWeek` (66), `StormLandWeek`, `ShuttleLandWeek`, `BuildWeeks`, `HaulWeeks`, `IceConsumedPerWeek`, `DaysPerWeek`, `endWeekButton`, and `colony.Week`. A later identifier pass would be a large, risky refactor and is not required for the design to read correctly in play.
- **Also later, not first:** 169 comment occurrences of week/weeks; 29 test/diagnostic/json-ish string literals (36 occurrences), plus the playthrough bot. Prefab/scene TMP fields had no "week" UI text in this scan (the End Shift label is created in code).
- **Locked file:** `MainGameIceMarkers.cs` has **1** player-facing week string. Do not edit that file unless Brian unlocks it; leave that one string or get an unlock first.
- **Recommend:** rename only player-facing MainGame text and HUD labels first, then tests and the bot so they keep passing, and do not rename `EndWeek` or other identifiers in that pass.

### I. Key decisions
The chapter-count question is closed: there are no fixed chapters (Brian, 2026-12-01). Shifts and time skips are approved (Brian t627u, 2026-12-02). The 12-year skip, skip effects, population/rounds to 48, Colony Ledger, cancel triggers, and player-facing text rename are approved (Brian t628u, 2026-12-02). Content scope is **moderate** (Brian t635u, 2026-12-02). All five key decisions are chosen, so the overall item-12 Approved checkbox is checked. The concrete moderate content list under D is still proposed (Approved: [ ]).
1. **Final terraformed line and run length?** **Chosen: longer** (Brian, 2026-12-01, t620s2287): 1.00 atm, 15°C, 40% water, 70% plants, plus required population. **Sub-proposal APPROVED 2026-12-02 (Brian t628u):** population 48 with rounds at 24, 36, 48; 16 later rounds; about 100–135 shifts after the contract (A1–A2); crew cap raised to reach 48.
2. **Roguelike elements?** **Chosen: everything plus meta-progression** (Brian, 2026-12-01, t620s2287): choose-one-of-three next goals, perk pick, random events each later round, and unlocks that carry over between runs. **Colony Ledger (B-R4) APPROVED 2026-12-02 (Brian t628u).** B-R1, B-R2 and B-R3 concrete rules are still open.
3. **Fail state after the contract?** **Chosen: hard failure** (Brian, 2026-12-01, t620s2287): the corporation can cancel again. **Triggers and warnings in E5 APPROVED 2026-12-02 (Brian t628u).**
4. **Scope of new content?** **Chosen: moderate** (Brian t635u, 2026-12-02). A handful of new buildings, new upgrade offers, and a few events and disasters; no new colonist type and no extra landing-site pack. (a) minimal and (c) large are not used. **The concrete list under D is still proposed (Approved: [ ]).**
5. **Shifts and time skips?** **Chosen: shifts + calendar skip** (Brian t627u, 2026-12-02). The tick is an undated shift; End Week becomes End Shift; the calendar jumps only at terraform Upgrade screens. **12-year skip, skip effects, and player-facing text rename APPROVED 2026-12-02 (Brian t628u):** 12 years per skip (240 years over 20 rounds, 2184 to ~2424), hold meters and population so the next goal cannot complete for free, next generation inherits taught skills, buildings and supplies carry over (section J).

13. **Upgrade Points and colonist attributes.** APPROVED 2026-12-02 (Brian t643u). Proposed 2026-12-02 after Brian t641u (surprised that colonists pay XP for building upgrades) and t642u (Upgrade Points should be a reward for reaching the screen; everything is usually upgraded that way; colonists could have attributes that shape how they work, act, live and contribute). **Plan only: no code until approved.** If approved, this supersedes parts of approved item 10: the 5 / 8 / 14 personal-XP skill costs as the way you train, and XP from one colonist as a building-upgrade cost (the payer). It does not change item 10's other rules (Upgrade screen after locked prologue steps from 1 on and after each terraform goal; no screen after first ice; Expert cap; building upgrades first appear after 20 beds; Atmosphere Processor ice use stays 4; Aquifer harvest and Command Post seats stay unupgradable; juncture hook). **Item 10's text is left as approved until this item is approved.**

   - **Upgrade Points (the success reward).** Reaching an Upgrade screen awards **Upgrade Points** — a reward for making it, not something the crew pays out of their pockets. Awarded at every Upgrade screen already hooked by item 10: the five prologue junctures after the first Ice Aquifer, the Atmosphere Processor, 20 beds, the second ice, and the contract, plus each terraform goal round (the first four and the later 16). Suggested baseline (TBD, starting sketch only): **2 points** on each prologue screen, **3 points** on each terraform-round screen (about 10 + 60 = 70 over a full win). Optional bonus, flagged as optional and not required for the first pass: **+1** if that goal was met early (at or under the typical 5–7 shift pace) and **+1** if no one died in that stretch. Bonuses stay small so they cannot buy everything.

   - **One currency, spent on everything at the Upgrade screen:** colonist training steps, building upgrades, and later perks (B-R1). Unspent points **carry over** inside the run, so you can bank them for a later building or a late Expert. They do not carry over to the next landing unless a Ledger perk later says so.

   - **Building upgrades and Materials.** Upgrade Points **replace the colonist XP cost** on buildings (the answer to t641u: colonists no longer spend their own XP to improve a building). **Recommend keeping a Materials cost** (today's 6 then 10, TBD if retuned). Tradeoff: keeping Materials means a building upgrade still competes with new construction and the Deep-Core budget, so a full stockpile is still required to improve a plant; dropping Materials would make points the only scarce resource, and you could upgrade buildings even with an empty pile, which undercuts the construction economy. Training and perks stay points-only (no Materials).

   - **What happens to per-colonist XP.** **Recommend: on-the-job XP still exists, and it discounts training.** Work still awards 2 XP on a matching shift and 1 XP for labor or cover (item 10 rates unchanged until a later balance pass). XP no longer spends directly on a skill level or a building. At the Upgrade screen, raising that colonist's skill (or an attribute) costs Upgrade Points, cheaper if they have enough earned XP (exact discount TBD; e.g. 1 point off when they reach the old 5 / 8 / 14 thresholds). This keeps "work the right job" meaningful without making a colonist pay for a building. **Alternative:** drop spendable XP. Work slowly raises the matching attribute by itself, and Upgrade Points are the only way to buy a discrete training step, attribute bump, building tier or perk. Simpler, but the screen becomes the only place the player chooses growth.

   - **Fit with the Colony Ledger (B-R4).** The two currencies do not overlap. **Upgrade Points are in-run:** earned when you open an Upgrade screen, spent on this crew and these buildings, and gone when the run ends (except unspent points banked until the end of this run). **Ledger Points are meta, between runs:** earned 1 per finished terraform round, 2 for the contract, +5 for the win, and spent on the Next landing screen (starting perks, landing sites, earlier cards, crew cap). Neither converts into the other unless Brian later asks.

   - **Colonist attributes (6).** Each colonist also has a small set of attributes that shape how they work, act, live and contribute. Rolled at arrival with type-based leanings (an Engineer leans Skill, a Surveyor or Scientist leans Curiosity, a Grower or Generalist leans Temperament, a Hauler or Builder leans Endurance). Range TBD; suggest 1–5, start mostly at 2–3. Upgrade Points can raise one attribute one step at a cost TBD (suggest 1 point per step, maybe 2 at the top). Shown on the colonist row of the Upgrade screen and, in short, on the right-hand SKILLS / crew list (name, skill title, the two highest attributes).
     - **Skill** (work quality / speed): how well and how fast they do their job — meal or air output, build or haul time, research ticks. This is the existing skill 1–4 idea, now also raisable with points (Expert remains the cap).
     - **Endurance** (stamina): fatigue gained per worked shift, how soon they need a bed or a day off, how often overtime shows up.
     - **Temperament** (morale): how they move colony Faith and Satisfaction, and how quickly they complain or recover after a shortage or a rest.
     - **Sociability:** how well they share a Habitat Dome and a Commons; a low score means they need more personal space (housing pressure), a high score gets more from a day off in the Commons.
     - **Resilience:** resistance to sickness, cold, thin air and later-round events (dust, wilt). Does not cancel a run by itself; it changes how hard a hit is and how long they stay sick.
     - **Curiosity:** research speed, survey quality or reveal, noticing a useful pad. Leans Scientist and Surveyor.

   - **Colonist voice (unchanged rule):** colonists still say specifically what they need ("I need a free bed", "we need a Water Pump"), not a generic "my Endurance is low." An attribute may color who speaks or how urgent it feels, but the line names the concrete fix. No attribute spam.

   - **12-year generational skip (section J).** The next generation already inherits taught skills at the current typical level (approved). **Recommend partial attribute inheritance:** each child starts halfway between a fresh type-based roll and the parent's raised attributes, so a line of Engineers can stay good at the work without being carbon copies across 240 years. Taught skill level stays as approved (no drop). Unspent Upgrade Points remain with the colony, not with a person, so they survive the skip. **Alternative:** inherit attributes in full like skills, or reroll them cleanly each generation.

   - **UI on the current Upgrade screen** (the 2026-12-02 layout: per-colonist Train / Needs / Maxed rows, buildings only once unlocked, Done; no Select). If this item is approved:
     - Show **Upgrade Points** at the top: points just earned, plus the banked total, and a short "you earned these for finishing this goal."
     - Each colonist row keeps name, skill, XP (if XP is kept as a discount) and next cost, and adds a **+** (or Train) that spends points to raise the skill step, plus **+** on each attribute (or a compact "raise attribute" cycle) when the player can afford it.
     - Each building row drops the "Pays: name" XP picker. Upgrade spends points (and Materials, if kept). Disabled reasons name the missing resource ("Need 2 Upgrade Points" or "Need 6 Materials").
     - Later perks (B-R1), if approved, appear as choose-one rows paid with the same points.
     - **Done** stays and still closes the screen; unspent points carry forward. The hint tells the player they can train or upgrade several things, or save the points.

   - **Code (after approval only):** `MainGameUpgrades.cs`, `MainGameUpgradePanel.cs`, XP / skill in `MainGameColonists.cs` / `MainGameData.cs`. Do not touch locked files. Tests would cover award amounts, carry-over, Materials-plus-points building costs, no XP payer, attribute rolls, and inheritance at a skip.
   - Approved: [x] (Brian t643u, 2026-12-02: "Approved.")
   - **Built 2026-12-02** (needs Brian's Play check). Points: 2 per prologue screen, 3 per terraform round, added once when the screen is queued, banked, reset on a new landing. Training: Rookie→Trained 2, Trained→Veteran 3, Veteran→Expert 4 points; 1 off (min 1) when on-the-job XP has reached the old 5 / 8 / 14 line, and that XP is used up. Attributes 1–5 (3 = no effect): raise costs 1 point, 2 for the step to 5. Buildings: 2 then 3 points plus 6 then 10 Materials; no colonist XP payer. Effects (all TBD): Endurance ±1 work fatigue per point from 3; Temperament softens/sharpens a shift's morale loss by 1 per point; Sociability +1 morale per point above 3 on a Commons day off, −1 per point below 3 when the domes are full; Resilience counts 5 morale per point in the waste-sickness pick; Curiosity +25% research per point above 3 per researcher (each 100% takes a shift off, never the last). Rolls are deterministic per colonist (id, type, name). Leanings as above, except the Engineer's Skill lean is their Trained start (item 9 unchanged), so Engineers lean Resilience. Generational inheritance is a hook only (`NextGenerationOf`, not called) because the time skip is not built yet. Upgrade screen: points line at the top, per-colonist Train / attribute cycle / +1, building rows with points + Materials, Done. Crew list shows the two highest attributes. Code: `MainGameUpgrades.cs`, `MainGameUpgradePanel.cs`, `MainGameColonists.cs`, `MainGameData.cs`, `MainGameColony.cs`, `MainGameResearch.cs`. Tests: `Upgrade_TrainingSpendsPoints_*`, `Upgrade_EachColonistCanTrainOnTheSameScreen`, `Upgrade_PointsAwardedPerScreen_*`, `Attribute_*`, updated building/Deep-Core tests. Shots: `Playtests/2026-12-02/item13/`.

14. **Days off from the start; the Urban Green Commons makes them better.** APPROVED 2026-12-02 (Brian t647u: "Why can't the workers get a day off until I build an urban commons? Shouldn't that be something that increases faith or takes away stress?"; t653u: "Ok for the day off change").
   - **Current behavior (code, 2026-12-02).** Every shift, each colonist who is not resting, sick or on the survey needs a day-off seat. Seats are the Command Post's 12 plus 15 per finished Urban Green Commons (+5 per Commons upgrade tier; `CommandPostRestSeats`, `CommonsRestSeats`, `RestSeats`). The tired get seats first. The colonists left over get `MissedRest`: -10 morale (`MissedRestMoraleLoss`) and extra fatigue, and the log says "No rest space — N skipped their day off." A colonist who does get a seat gets nothing for it. The only reward is not being penalized. The Commons also unlocks the Sociability bonus (+1 morale per point above 3; `ApplyAttributeMoods`). The 12 landing colonists all fit, so the gate first bites when the shuttle lands (18 crew, 6 skipped) until a Commons is built. The Commons card unlocks with the beds goal, and the complaint says "will skip their day off" with no promise of a reward. Code: `MainGameColonists.cs` (SettleNeeds day-off block, `RestSeats`, forecast `rest` complaint, `RestFix`), `MainGameData.cs`, `MainGameUpgrades.cs`.
   - **Proposal.** (a) **Everyone gets a basic day off from shift 1, with no seat limit and no skipped-rest penalty.** It is a real benefit: stress relief (about +3 morale and the normal fatigue recovery) instead of "not punished." (b) **The Urban Green Commons amplifies it.** A colonist who spends the day off in a Commons seat gets a bigger lift: about +8 morale, double fatigue recovery, and a small Faith gain for the colony per full Commons shift (about +1 Faith, capped). Seats stay as capacity (15, +5 per tier), so the Commons still matters for a crew of 18 and more. (c) **Sociability (item 13)** scales the Commons day: +1 morale per point above 3, -1 per point below 3 (a low-Sociability colonist prefers the basic day off). Temperament and Resilience stay as built. (d) The complaint changes from a threat to an offer: "A Commons would make our days off count (+morale, +Faith)." (e) The Command Post's 12 seats and the lander bunks stay exactly as they are (Command Post seating is locked); the basic day off is a separate thing from seats, and only the Commons seats become the "better day off". All numbers are TBD for a balance pass. AP `IceConsumedPerWeek` and the aquifer formulas are untouched.
   - **Cost to build after approval:** a small change in `MainGameColonists.cs` (day-off settle and forecast), constants in `MainGameData.cs`, the Sociability hook in `MainGameUpgrades.cs`, and wording in the complaint and briefing text. Tests: basic day off with no Commons, Commons day bigger, Faith gain capped, Sociability sign, no skipped-rest penalty.
   - Approved: [x] (Brian t653u, 2026-12-02)
   - **Built 2026-12-02** (uncommitted). Everyone not resting, sick or on the survey gets a basic day off from shift 1: +3 morale (`DayOffMoraleGain`) and normal fatigue recovery (`DayOffFatigueRecovery`, same as an idle week), with no seat limit and no skipped-rest penalty. Urban Green Commons seats (15, +5 per tier; not the locked Command Post 12) are the better day off: the most tired fill them first, +8 morale, double fatigue recovery, and +1 colony Faith when the Commons is fully used that shift (capped at +1, `CommonsFaithGain`). Sociability adds or subtracts 1 morale per point from 3 on a Commons day only; a low-Sociability colonist still gets the Commons lift if they have a seat (8-2 is still better than 3). The rest complaint is now an offer: "A Commons would make our days off count." Command Post seating and lander bunks are unchanged. Tests: `DayOff_*` in MainGameColonyTests. Verified in Play: `Playtests/2026-12-02/day-off/`.

15. **A play budget before time moves, like the Survey Team.** APPROVED 2026-12-02 with changes (Brian t648u: "I think there should be a limit to how many plays you can make before time move like how the survey team works."; t649u: "3 is fine ... I didn't want time to automatically restart."; t650u: "After the third play, I wanted time to just advance a day like the survey team.").
   - **Survey Team today (unchanged, locked paint/snap).** Playing the card needs 2 volunteers and packed rations. You paint a trail (at least 2 tiles, **5 included** in the budget; `DefaultTileBudget` / `DefaultDays`). Longer trails are allowed: extra hexes charge overage days as you paint (`SurveyOverageDaysPerHex`, cheaper after research / Extended Survey), and after ✓ the search itself lasts about **3 colony days**, scaled by trail length (`SearchDaysForPath`). Confirm starts the clock (`ResumeAfterSurveyConfirm`); if time is paused the days do not move until 1x or Space. The card leaves the hand while they search, and only one team can be out at a time. Locked files stay locked.
   - **Clock today (after t647u).** Arming a card or placing a building no longer starts the clock. You can stack as many placements as you want while paused; construction weeks and survey days only advance when the clock runs (Space, speed buttons, a dismissed briefing, or the third-play day step; a Survey ✓ no longer starts it and there is no End Shift button, t654u). That is the hole this item fills.
   - **Proposal.** While the clock is paused you get a **play budget of 3** (approved). A visible **Plays 3/3** counter sits on the time banner, like the survey "Trail n/5".
     - **What counts (one play, on success only):** placing a building card (arm + place is one play; cancel or a failed tile is free), a successful Orbital Scan, and beginning a research project. Confirming a Survey Team search also spends one play, then the survey's own 3-day clock takes over (the 5-tile paint rules do not change).
     - **What does not count:** Upgrade screen spends (item 13 points, training, attributes, building upgrades), speed buttons, Esc / the pause menu, and arming a card without placing it.
     - **When it hits zero (approved, t650u):** after the 3rd play the clock advances **exactly one colony day** (the same length as one day on the bar, about 2.9 s at 1x), then **pauses again by itself**. It does **not** keep running at 1x and does not restart on its own. Plays are never blocked; the 3rd play simply costs a day. If that day crosses a shift end, the shift report shows and, when you dismiss it, the clock stays paused. If the Upgrade screen, a briefing or the pause menu is open at that moment, the day waits until it closes. Plays while the clock is already running (or during that day) stay free and do not spend the budget.
     - **Refill:** back to 3 when the one-day step finishes, when a shift ends (the week bar completes), or after the clock has run a full colony day. Pausing again right away does not refresh it.
     - **Later raises (hooks only):** a B-R1 perk or a Command Post / later building upgrade could add +1, paid with Upgrade Points. Extended Survey stays a survey-trail bonus, not a play-budget bonus. Curiosity does not raise the cap.
   - **Conflicts.** Complements t647u rather than undoing it: plays still do not start the clock until the budget is spent. Must not edit `MainGameDroneScan.cs` or `MainGameIceMarkers.cs`, or change the 5-tile / 3-day survey rules. Item 13 and proposed item 14 are unchanged if Upgrade spends and days off stay off the budget. The End Shift button is gone (t654u); the shift ends when the week bar completes. A Survey ✓ is a normal play and never starts the clock (t654u). Opening briefings and automatic week-end reports still resume as before, except after the Upgrade screen: t672u (2026-12-02) closing it (Done) leaves the clock paused so the report and upgrades can be read (`MainGameTimeLapse.ReleaseBriefingHoldStayPaused`), and the report's Continue hands the hold straight to a waiting Upgrade screen. Upgrade list wheel step 45 (was 1), status panel 60 (was 24). Verified: `Playtests/2026-12-02/endweek-scroll/`. Prologue step order is unchanged.
   - **Cost to build after approval:** a small budget on the colony or the time-lapse (`MainGameData` constant), charge on successful play, one-day step at 0, banner counter, refill after time moves, and tests for charge / cancel / refill / survey still starting the clock. No locked-file edits.
   - Approved: [x] (Brian t649u + t650u, 2026-12-02: 3 plays, then one colony day, then pause again)
   - **Built 2026-12-02** (uncommitted). `MainGamePlayBudget` (plain class, max 3) lives on `MainGameTimeLapse` (`NotePlay`, `RecordPlay`, day step, refills). Hooks: `CardDeckController.ConsumeCardAfterBuild` (building placed), `ConsumeResearchCardFromHand` (research begun), `ScoutingCardSO` (Orbital Scan success), `MainGameSurveyMission.StartSearch` (Survey confirm is a normal play and never starts the clock, t654u; no edit to the two locked files). The time banner shows `Plays n/3` while paused, `Plays free` while running. The day step runs the clock at 1x for exactly one colony day (2.86 s), then pauses; a shift end during it shows the report and stays paused after. A day that waits on the pause menu or a report starts when that closes. Tests: `PlayBudget_*` in MainGameColonyTests. Verified in Play: `Playtests/2026-12-02/play-limit/`. t654u (2026-12-02): End Shift button removed (hidden, not created active; `EndWeek()` stays for the clock and the playtest bot), the `endShift` / stay-paused plumbing is gone, Survey ✓ no longer starts the clock, and the prologue-complete panel and Keep Playing (paused) are built. Verified in Play: `Playtests/2026-12-02/t654/`. Opening briefings and automatic week-end reports still resume as before.

16. **Full save and load for a MainGame slot.** APPROVED 2026-12-02 (Brian t659u). Planned t657u. Phase 1 (colony, crew, board and sites, research, clock and plays, story flags, upgrade points, world buildings, autosaves, pause-menu Save and Main Menu) is built and Play-verified (2026-12-02). Phase 2 is built and Play-verified (2026-12-02, Playtests/2026-12-02/saveload-p2/). It covers revealed tiles and fog, Survey Team trails (the colony remembers walked tiles), "?" marks, sector node flags, pad discovery and amounts left, DiscoverySystem types and features, and a search still in progress, which resumes paused. Deposits are now placed on a per-scene seed (MainGameDepositSeed, which wraps PlanetGenerator.PlaceSectorResourceNodes and MainGameSectorDepositBootstrap.BootstrapSectorZero). The seed is saved, and Continue reloads the scene on it, so pads, "?" marks and a restored mine's deposit line up. Going back to the menu or Continue now drops the old PlanetManager that CampaignManager had been keeping across reloads, so there is no duplicate planet. Locked DroneScan and IceMarkers are untouched: ice "?" marks come back through their public calls. Saves made before phase 2 (seed 0) load on the scene's own layout. Code: MainGameSaveData.cs, MainGameColonySave.cs, MainGameDepositSeed.cs, MainGameSaveSlots.SaveNow, MainGameController.TryCaptureSnapshot / CaptureWorld / ApplyLoadedSnapshot, MainGameSurveyMission.RestoreSearchFromSave / RestoreSurveyedVisuals, MainMenuUI.ReloadForContinue. Phase 3 is built and Play-verified (2026-12-02, Playtests/2026-12-02/saveload-p3/): terraform chapter and meters (and the outdoor plants and Supplies climate values) come back on load; a waiting Upgrade screen, its queue and banked points come back and reopen; a colony saved on Prologue Complete gets Keep Playing / Main Menu again; a saved defeat shows the defeat screen again; a survey in progress resumes with its saved day count (MainGameSurveySave.dayAccum). The defeat screen's Restart now calls MainMenuUI.ReloadForRestart (fresh prologue in the same slot, same cleanup and startup replay as Main Menu: old planet removed, game-over manager and overlay reset, Upgrade screen closed), so it no longer reloads without the controller. The kept-across-loads Upgrade canvas now closes on reload and goes with its panel. Standalone-build fixes: MainGameHUD.HideBriefingForGameOver and PresentUpgradeIfPending are no longer inside #if UNITY_EDITOR, and the Dogfish title font moved to Assets/Resources/Fonts & Materials (GUID kept) and loads through Resources.Load. Orbital Scan state lives in locked MainGameDroneScan.cs and is NOT saved: a save taken mid-scan or while a '?' pick is armed comes back with the scan idle. Item 16 is complete apart from that.
   - **Today (t656u).** Three JSON files in `Application.persistentDataPath/MainGameSlots` (`MainGameSaveSlots`). Each stores only metadata: colony name, prologue step, shift, status, dates. Continue starts the prologue fresh in that slot and says so. The old Acts `SaveSystem` (materials / oxygen / a generation count, always slot 1 from the main menu) is a different, incomplete path and should not be mixed in.
   - **Format.** Keep one versioned JSON file per slot in that same folder (schema version on the root object). Bump the version when the shape changes; load migrates older files forward, never backward. A slot still shows name / shift / status / date on the picker, but the file also holds the colony snapshot. The Colony Ledger, when it is built (approved B-R4, not in code yet), should live in a separate file outside the slots, because it persists across landings.
   - **What a slot would save** (inventory from the live types, 2026-12-02):
     - **Colony and story:** `Week` (the shift counter), `MainGameStep`, `stepMarked`, `SecondIceObjectiveFound`, shuttle and storm week flags, `DustStormActive`, contract cancelled / message, `openingBriefingShown`, `prologueVictoryCelebrated`, pending and already-offered Upgrade juncture ids, `UpgradePoints`, `DeepCoreUpgradeTier`, unlocked building ids, known resource types, `DiscoverySystem` discovered types and features.
     - **Stocks and needs:** minerals / gas / iron / regolith, `Oxygen`, `IceStock`, `Energy`, rations (and reserved), water, waste backlog, last week's water/ice figures, `Satisfaction`, `Faith`.
     - **Board:** every synced tile (index, axial cell, feature, `DepositLeft`, revealed, lit, building, broken, upgrade tier), construction sites (`Tile`, id, weeks done/total, order), first- and second-ice tile sets, landing cell (`LandingSiteResourceLayout.ActiveLandingCell`), and the planet `TerrainSeed` (today it is fixed on the planet asset; save it anyway). Mine deposit amounts live on world `GatherableSupply` objects, not only on the board — those remaining amounts have to be saved too, or a load will refill every vein.
     - **Crew:** each `MainGameColonist` (id, name, traits, skill, XP, the five attributes, morale, pending morale, fatigue, state, job tile, last-worked tile, idle-since, rest/sick weeks, hungry / thirsty / missed rest / day-off flags, hungry days). Plus a pending crew request, extra-crew counts, and whether a survey team is reserved.
     - **Research:** unlocked ids, the active project, weeks remaining, and the private Curiosity progress toward a free shift.
     - **Time:** week-bar accumulator (`weekAccum` / `WeekProgress01`), play budget left, and whether a one-day step is pending or mid-day (plus time left). Load always leaves the clock **paused**.
     - **Terraform chapter (if started):** `TerraformChapterActive`, milestone index, planet atmosphere / temperature / water, outdoor plants, the last note. The 12-year calendar and Colony Ledger are approved but not built — reserve fields, do not invent them yet.
     - **In-progress Survey Team search (if any):** the confirmed path, days elapsed / required, and how far it has revealed. The search only ticks when time runs, so a paused mid-search is real progress.
   - **What is not saved:** a survey paint that has not been confirmed (that is `MainGameDroneScan` input, same as a placement ghost), the pause / upgrade / briefing / game-over overlays, HUD notes and already-shown complaints, the card hand (rebuild it from unlocks, step, and known resources, the way a landing does), construction meshes and "?" markers (rebuild from the board), and Unity `Random.state`.
   - **Save triggers (for Brian to weigh in on).** Recommended: autosave the active slot at each shift end (already the metadata hook), when opening the pause menu, and when leaving for the main menu. A manual **Save** on the pause menu is useful as well (the pause UI already has a Save hook, but it still talks to the old Acts `SaveSystem`, and the runtime MainGame pause menu does not even create that button). One snapshot per slot; autosave overwrites that slot. Do not autosave a mid-placement or mid-paint.
   - **Load flow.** Continue (or a used slot) loads the game scene, lets the planet and board sync as a new landing would, then applies the snapshot: restore the landing cell, re-apply tiles / sites / stocks / crew / research / flags, rebuild building visuals and scaffolding from the board and sites, rebuild surveyed roads from revealed tiles (`MainGameSearchedTiles.RefreshAll`), restore deposit amounts, re-register mine sources, hide still-unrevealed deposits, and if a search was in progress, resume it on the saved path. Then pause the clock, skip the opening briefing if it had already been shown, and show a short "Resumed, shift N" note. New Game into a used slot still asks to overwrite.
   - **Locked files.** Do not edit `MainGameDroneScan.cs` or `MainGameIceMarkers.cs`. Paint is not saved, so the scan script is not needed on load. Ice "?" marks and pulses should be rebuilt with the public `RebuildAll` / `Refresh` / `OnTileRevealed` / `EnsureMarkersForActiveObjectives` already on `MainGameIceMarkers`. If a Play check shows a mark that those calls cannot restore, stop and ask Brian to unlock that file — do not patch around it.
   - **Build phases and size.** This is a **medium-large** job (honestly on the order of a focused week, not an afternoon), because load has to reconstruct world objects, not only fill a data class. Suggested phases:
     1. **Core colony.** Serialize and restore stocks, crew, buildings and sites, research, time, play budget, story flags, upgrade points. Spawn or refresh building visuals after apply. Tests write a temp slot, mutate, load, and assert. After this, Continue already brings the colony back if you never surveyed or mined.
     2. **Map, fog, and survey.** Revealed / lit tiles, deposit amounts, `DiscoverySystem`, sector-node explored flags, surveyed roads, and a mid-search Survey Team. Play-check that "?" marks and ghosts come back without editing the locked files.
     3. **Story polish and menu follow-ups.** Terraform meters, Upgrade-screen queue, a real Save (and Main Menu) on the pause menu, and the defeat Restart path, which can currently reload the game scene without a controller (the same missing-helpers issue as the prologue Main Menu button, already fixed there). When the Ledger and the 12-year skip are built, add them in a later increment (Ledger outside the slot).
   - **Tests.** Round-trip fixtures in `MainGameColonyTests`: empty slot; a placed aquifer mid-build; a finished mine with a partly used deposit; a mid-search survey; step 4 with second ice found; a terraform-chapter flag; schema v1 file still loads after a v2 bump; no active slot writes nothing. Plus a Play pass with screenshots of Continue restoring a mid-prologue colony.
   - **Follow-ups from t656u (not part of save itself, but they block a clean load path):** the in-game pause menu still has no Main Menu button; defeat Restart may leave the game without a controller after a scene reload.
   - **Conflicts.** Complements t656u (same slots, same picker). Must not edit the two locked survey files, or change prologue step order / `StoryCheckAndAnnounce`. Must not change `IceConsumedPerWeek`, aquifer harvest, or Command Post seating. Autosave must not start the clock.
   - Approved: [x] (Brian t659u, 2026-12-02: "I approve." With the defaults: autosave at shift end, on opening the pause menu and on going back to the main menu; a manual Save and a Main Menu button on the pause menu; one snapshot per slot; 3 slots; load leaves the clock paused, skips briefings already seen, camera snaps to camp; an unconfirmed survey paint is not saved.)


17. **Longer base build times for the Atmosphere Processor, Habitat Domes, and Windmill.** APPROVED 2026-12-02 (Brian t672s2494, after t672u asked why the ice aquifer drill takes so much longer than everything else). Brian approved the proposed times: Atmosphere Processor 1→2, Habitat Domes 1→2, Windmill 1→2. Ice Aquifer stays 2. Solar Greenhouse, Solar Array, and Urban Green Commons stay 1. The haul rule (`HaulWeeks`) and Faster Build research are unchanged. `IceConsumedPerWeek`, aquifer harvest, Command Post seating, locked files, and prologue step order are unchanged. Built 2026-12-02 in `MainGameData.Get`. Tests that hard-coded a 1-shift Habitat were updated. Play-verified: `Playtests/2026-12-02/build-times/`.
   - **Pacing.** Step 3 (Domes to 20 beds) takes about one extra shift per dome when two crews can work in parallel (two shifts instead of one), or longer if only one crew is free. The Atmosphere Processor and Windmill similarly take two base shifts plus any haul.
   - Approved: [x] (Brian t672s2494, 2026-12-02)

18. **Base the post-prologue terraform chapter on how it would be done in real life.** **APPROVED 2026-12-02 (Brian t678s2514: "Yes, approve item 18 and start building the planet map and second sector").** Proposed 2026-12-02 (Brian t677u: "Let's base the game on how it would be done in real life?"). Follows t673u–t676u (what happens after the prologue; how to show a whole-planet change; how that maps to real Mars science). Phase 1 is built (see "Phase 1 as built" below); phases 2–7 are not. Arcade energy stays: you still play one camp at a time, on shifts, with visible payoffs, but the *methods*, *meters* and *milestones* should follow real proposals, with the timeline compressed into the already-approved 12-year skip (item 12 / section J).

   - **What this would change versus the current item.** Item 11 (built) and the first four rounds of item 12 raise planet air and heat mainly from the existing Atmosphere Processor and Windmills (Processor air also adds 0.002 atm per air unit; Processors and Windmills add +3°C and +2°C a shift), then melt ice into a surface-water percent, then spawn plants at 0.30 atm, 0°C (plants also need 5°C) and 5% water, in about 17–22 shifts, all in the one prologue camp. Item 12's later approved win line (A1) is 1.00 atm, 15°C, 40% water, 70% plants, plus population 48. This item would **keep the locked prologue (steps 0–6 and `StoryCheckAndAnnounce`)**, Keep Playing as the start of the terraform chapter, the Upgrade-screen hook after each milestone, `IceConsumedPerWeek` at 4, the aquifer harvest formulas, and Command Post seating. It would **replace the item 11 methods and first-four goal list**, split colony life support from planetary engineering, add planet-wide meters (including oxygen) and atmospheric loss, open a planet map and a second camp, and ask Brian, if he approves this, to **revise the already-approved A1/A2 later steps** so the win line includes breathable oxygen, not only total air pressure. Until this item is approved, item 11 and A1 stay as written.

   - **The planet is split into sectors.** Each sector is a hex map like the one you play now, with a specialty: ice-rich poles, a warmer equator good for later crops, mineral highlands, and lowland basins where meltwater would collect. After Keep Playing on the Prologue Complete panel, a planet map opens. The home sector is the prologue camp. You found a new camp by sending part of the crew and some supplies into a neighboring sector; the original camp keeps running on its own (slower, unless you return). You still play one sector at a time.

   - **Meters are planet-wide, with a compressed real scale.** Every camp contributes to the same meters each shift. Colony life support stays local and unchanged: Atmosphere Processors still spend 4 ice a shift and make air for the crew; aquifer harvest is unchanged; drinking tanks stay separate from the surface-water meter. Planetary engineering is a new layer on top, using the existing `PlanetAtmosphere`, `PlanetTemperature` and `PlanetWater` fields in [`MainGameTerraform.cs`](Assets/Scripts/MainGame/MainGameTerraform.cs) plus a new **oxygen** meter. Suggested starting values and real references (game numbers marked TBD if they differ from today's constants):
     - **Pressure.** Real Mars mean surface pressure is **6.36 mbar** (seasonally 4.0–8.7 mbar), and the atmosphere is about **95.1% CO₂, 2.59% N₂, 1.94% Ar, 0.16% O₂** ([NASA Mars Fact Sheet](https://nssdc.gsfc.nasa.gov/planetary/factsheet/marsfact.html)). NASA describes that as **around 0.6% of Earth's** pressure ([NASA, 2018](https://www.nasa.gov/news-release/mars-terraforming-not-possible-using-present-day-technology/)). Today's game starts at **0.01 atm**; this item would start closer to **0.006 atm**, or keep 0.01 as a slight arcade rounding and say so on the meter.
     - **Temperature.** The NASA Fact Sheet average is **about 214 K (−59°C)**. Today's game already starts at **−60°C**, which is close enough to keep.
     - **Liquid water.** Starts at 0%. Surface liquid water is a planet meter, not the camp's drinking tanks. Ice harvest still fills the tanks the way it does now.
     - **Oxygen.** New meter, starting near the real 0.16% of a very thin atmosphere (not breathable). This is what would eventually make 1 atm of "air" livable; a thick CO₂ atmosphere is not.
     - **Compression.** Real warming and thickening are discussed in terms of decades to centuries, and Earth-like oxygen in more than 100,000 years if a planet-wide biosphere were as efficient as Earth's ([McKay, Toon and Kasting, *Astrobiology*, 2001](https://ntrs.nasa.gov/citations/20040087967)). The already-approved 12-year skip at terraform Upgrade screens is how the game stays playable: big planetary steps advance across skips, not in a few shifts of local factory output.

   - **Each real method maps to a building or action.** Exact Materials costs and shift rates are TBD at approval. The Atmosphere Processor and Windmill stay as **camp life support and power**; they should no longer be the main way the planet's air and temperature rise (that is the biggest method change from item 11).
     - **Greenhouse-gas factory.** Makes long-lived artificial greenhouse gases, especially perfluorocarbons. McKay, Toon and Kasting (2001) call these "currently the most effective and practical way to warm Mars and thicken its atmosphere so that liquid water is stable on the surface," and estimate that process at **about 100 years** — with the important caveat below that later NASA work found there is not enough accessible CO₂ for the thickening part.
     - **Nanorod loft / "engineered dust".** A 2024 *Science Advances* paper (Ansari et al., [doi:10.1126/sciadv.adn4650](https://www.science.org/doi/10.1126/sciadv.adn4650)) models **~9 μm** conductive nanorods (aluminum or iron) that could warm Mars much more efficiently, per mass, than the best greenhouse gases. In their climate runs, **160 mg/m²** of aluminum nanorods produced conditions for extensive *summertime* liquid water where shallow ground ice exists, and a sustained release of **30 liters per second** for a **10-year** particle lifetime warmed Mars by **≳30 K** and began to melt ice. That is a modeled feasibility result, not a demonstrated plan. In game terms, this is a mid-game lofting facility that gives a large temperature jump, not an instant shirtsleeve climate. 30 K of warming from −59°C would reach about −29°C, so this alone does not hit 0°C.
     - **Orbital mirror.** A long-discussed way to add sunlight and help polar CO₂ and ice sublimate. No single consensus warming figure is used here; the in-game effect would be TBD and should not be treated as a measured real-world rate.
     - **Polar and soil CO₂ release.** Dusting or heating the polar caps, and later baking CO₂ out of dust and minerals, to put more of Mars's own carbon into the air. A NASA-sponsored inventory (Jakosky and Edwards, *Nature Astronomy*, 2018; [NASA news release](https://www.nasa.gov/news-release/mars-terraforming-not-possible-using-present-day-technology/)) finds this is **not enough**. The most accessible source, CO₂ in the polar ice, would only **double** today's pressure, to about **1.2% of Earth's**. Heating CO₂ attached to soil dust might add up to about **4%** of the pressure those authors say you would need, and shallow carbon minerals less than **5%**, and both would take enormous mining. They estimate a **CO₂ pressure similar to Earth's total atmospheric pressure (~1 bar)** would be needed to warm the planet enough for stable liquid water. So in the game, polar release is a real, limited first pressure bump (on the order of 0.012 atm), not a path to 1 atm.
     - **Comet or ammonia import.** To get past that CO₂ ceiling you have to bring volatiles in from outside. The same 2018 NASA study notes that redirecting comets and asteroids is an idea, but "many thousands would be required; again, not very practical." In the game this becomes a rare, expensive, repeatable action (a redirected comet or an ammonia shipment) that adds a chunk of pressure and water, compressed so it is a decision, not a thousand-click grind.
     - **Microbe and lichen seeding, then plants.** Only after there is meltwater and the air and temperature are high enough for hardy life. This is the start of the oxygen meter. McKay, Toon and Kasting (2001) estimate that if a planet-wide Martian biosphere converted CO₂ to oxygen with **Earth-like average efficiency**, it would take **more than 100,000 years** to reach Earth-like oxygen levels. In the game, seeding unlocks, then oxygen rises mainly across the 12-year skips, not from a single Greenhouse.
     - **Magnetic shield (later).** Mars has no global magnetic field, and the solar wind strips atmosphere to space. NASA's MAVEN mission measured a loss of about **100 grams per second**, higher during solar storms, mostly down the wake "tail" and a polar plume ([NASA, 2015](https://www.nasa.gov/news-release/nasa-mission-reveals-speed-of-solar-wind-stripping-martian-atmosphere/)). In 2017, NASA's James Green presented a concept for a large magnetic dipole at the Mars–Sun L1 point (about **673,920 miles**, or 320 Mars radii, from the planet) so Mars would sit in the artificial magnetotail; a simulated extreme solar storm then lost about **an order of magnitude less** atmosphere ([NASA Astrobiology write-up of the Planetary Science Vision 2050 talk](https://astrobiology.nasa.gov/news/how-to-give-mars-an-atmosphere-maybe/)). In the game, loss is a small ongoing drain on the planet meters; the shield is a late project that greatly reduces that drain so later gains stick.

   - **Staged milestones (suggested; TBD at approval).** Each completed stage still opens the Upgrade screen. Suggested real anchors, with arcade-sized steps between them:
     1. **First warming** — a clear rise from about −59°C toward, but not necessarily to, 0°C (nanorods, greenhouse-gas factory, mirrors). Unlocks polar-release work and makes summer melt possible in some hexes.
     2. **Polar CO₂ released** — pressure about doubles, to around 0.012 atm. Unlocks wider melt attempts; still far below human survival without a suit.
     3. **Imported volatiles / first thick-air step** — pressure climbs in chunks toward the **Armstrong limit**, about **0.062 atm (6.27 kPa)**, the point NASA gives for body fluids boiling at 37°C ([NASA OCHMO habitable-atmosphere brief](https://www.nasa.gov/wp-content/uploads/2023/12/ochmo-tb-003-habitable-atmosphere.pdf)). Crossing it is a big suit-design payoff (still need oxygen and cold protection; this is not shirtsleeves).
     4. **0°C with standing liquid water** — the existing 0°C line, but only once pressure is high enough that water does not just flash off. Unlocks microbe and lichen seeding. Low basin hexes can flood (a real placement risk).
     5. **5°C plant-safe line** — already in the game as `TerraformPlantTemperature`. Unlocks outdoor plants and the seed lab / farm buildings from the moderate content list, if those are approved.
     6. **Oxygen and biosphere steps** — oxygen and plant-cover meters climb across later rounds and 12-year skips, toward a breathable mix, not just 1 atm of CO₂.
     7. **Win.** A living planet: pressure near 1 atm **and** a breathable oxygen fraction, shirtsleeve temperatures (the approved 15°C can stay), standing seas (the approved 40% water can stay as a game cover fraction), plants growing on their own in most sectors (the approved 70% can stay), plus the approved population-48 line if item 12 remains. The change to A1 is the oxygen requirement and the methods, not those later cover and temperature targets, unless Brian wants those retuned too.

   - **What you would see.** As the meters rise, every sector updates together: the sky shifts from the dusty, hazy reddish tint NASA describes ([NASA Mars facts](https://science.nasa.gov/mars/facts/)) toward paler, then bluer; polar caps shrink; basins fill from puddles to shallow seas; plants spread outward from camps. Dust storms get rarer as the air thickens and the ground holds more moisture. Low camps can flood as seas form, so where you founded a second camp matters.

   - **Inter-sector trade.** Simple supply routes on the planet map: ice and water from the poles, metals from the highlands, later food from the warmer equator. This is the reason to found a second and third camp, not just a pretty map.

   - **Suggested build order (no code until approved).**
     1. Planet map after Keep Playing, and founding a second sector camp (crew and supplies).
     2. Planet-wide meters, including oxygen, and a small atmospheric-loss drain; greenhouse-gas factory and nanorod loft as the first planetary buildings. Atmosphere Processor and Windmill heat/air no longer drive the planet meters.
     3. Polar CO₂ release and the comet / ammonia import action, with the real CO₂ ceiling made visible on the pressure meter.
     4. Biology ladder (microbes, lichen, plants) and oxygen that advances mainly on 12-year skips.
     5. Magnetic shield project and the revised win line.
     6. Visible planet and sector changes, including flood risk in low camps.
     7. Inter-sector trade routes.

   - **Conflicts and locks.** Complements item 11 and item 12 rather than starting a new prologue. Must not change prologue steps 0–6 or `StoryCheckAndAnnounce`, `IceConsumedPerWeek` (4), aquifer harvest, or Command Post seating. Must not edit the two locked survey files. If approved, A1/A2 need an explicit follow-up approval for the oxygen meter and any new early milestones that replace "0.30 atm first."
   - Approved: [x] (Brian, 2026-12-02, t678s2514). **Phases 2–7 APPROVED 2026-12-03 (Brian t680s2531: "Yes, finish all of item 18 and approve the breathable-oxygen win condition").** The A1/A2 follow-up for the oxygen win line is approved in the same answer (see A1).

   - **Phase 1 as built (2026-12-02, uncommitted).** Planet map and outpost camps.
     - **How it plays.** Keep Playing on Prologue Complete starts the terraform chapter and opens the planet map (clock paused). Six sectors: Landing Basin (home camp), North Polar Cap and South Polar Cap (polar ice), Tharsis Highlands (mineral highlands), Equatorial Belt (warm equator), Hellas Lowland (lowland basin). You can found a camp only next to a sector you already hold (South Polar Cap needs the Equatorial Belt or Hellas first). **Found camp here** costs 3 idle colonists (Engineers stay home when possible), 20 Materials and 84 rations (four shifts of food), and the home camp must keep at least 6 people. The crew leave the home roster. **Send 42 rations** tops up an outpost. **Back to home camp** closes the map with the clock still paused. A **Planet Map** button sits under Menu (Esc) for the rest of the chapter.
     - **What camps add (item 11 methods, since phase 2 is not built).** Each fed outpost adds +2°C a shift (its Windmill, same rate as a home Windmill); the Equatorial Belt adds +1°C more. A polar camp adds 8 cap ice a shift as +0.50% liquid water, only once the planet is at 0°C or warmer. An outpost with no food stops and says so in the shift log. Highlands and Hellas have no extra effect yet (trade is phase 7, flooding phase 6). The home camp keeps its item 11 Processor/Windmill contributions unchanged.
     - **Oxygen meter.** New `PlanetOxygen`, starts at the real 0.16%, shown on the planet map and in `TerraformMetersLine` ("O2 0.16%"). Nothing raises it until the biology ladder (phase 4).
     - **Numbers are TBD** and live in `MainGamePlanetData` (camp crew 3, 20 Materials, 84 rations, home minimum 6, supply run 42, +2°C, equator +1°C, polar 8 ice).
     - **Save/load.** `MainGameColonySnapshot` gains `planetSaved`, `planetOxygen` and `planetSectors` (each with founded, week, food, stalled and the moved colonists as `MainGameColonistSave`). Older saves without them load with the default map (home camp only).
     - **Code.** [`MainGamePlanet.cs`](Assets/Scripts/MainGame/MainGamePlanet.cs) (sectors, `TryFoundCamp`, `TrySendSupplies`, `TickPlanetCamps`, capture/restore), [`MainGamePlanetMapUI.cs`](Assets/Scripts/UI/MainGamePlanetMapUI.cs) (runtime map and button), hooks in `MainGameTerraform.cs` (`TickPlanetCamps` in `TickTerraform`, reset, O2 in the meters line), `MainGameColonySave.cs`, `MainGameSaveData.cs`, `MainGameController.cs` (`ContinueTerraformChapter` opens the map; boot creates the button; load hides the map) and `MainGameHUD.cs` (map blocks world clicks; a waiting Upgrade screen shows after the map closes).
     - **Tests.** 9 EditMode tests in `MainGameColonyTests` (`Planet_*`, `SaveLoad_PlanetMapKeepsSecondCampCrewFoodAndOxygen`, `SaveLoad_OlderSaveWithoutPlanet_GetsDefaultMap`); all pass. Suite: 156 pass, 8 known failures unchanged.
     - **Verified by bot in Play 2026-12-02** with a temp slot folder (Brian's slots untouched): Prologue Complete → Keep Playing → map open and paused → founded Equatorial Belt (crew 12→9, Materials −20, rations −84) → back to camp, still paused → one shift: −60 → −57°C and the log line "+3.0°C from the Equatorial Belt camp" → saved, started a fresh run, loaded: camp, crew, food 63 and temperature restored. Shots: `Playtests/2026-12-02/planet-map/`.
     - **Playable outposts and camp switching (2026-12-02, Brian t678s2521, uncommitted).**
       - **How it plays.** On the planet map, pick a founded camp and press **Go to this camp** (or **Go home to this camp**). The game stores the camp you are at and loads the other camp's own hex map, clock paused, with a note "You are at the … camp". At an outpost the crew, stocks and buildings work like the home camp (cards, placement, construction, shifts, needs). The prologue does not re-run there: step stays complete, no opening briefing, no Prologue Complete screen. The Planet Map button shows the camp you are at ("Planet Map · Equatorial Belt"). **Recall 1 colonist home** brings one idle colonist from an outpost back to the home camp, from either side. **Send 42 rations** works for any camp you are not at, including home. Founding a camp takes crew and supplies from the camp you are at.
       - **How it works.** One full game snapshot per camp (the same one save/load uses), kept as JSON on the camp's sector while you are elsewhere. A switch captures the camp in view, builds the target (its stored snapshot, or for a first visit a fresh outpost: the scene's new board, prologue finished, home's unlocks, research and already-offered Upgrade screens, the camp's crew, 20 Materials, its rations), puts the shared planet meters and the map into it, and reloads the scene on that camp's deposit seed through the Continue path. A first visit lays its flavor once (`FreshCampPending`).
       - **Each camp's map.** Fixed per-sector deposit seed (`SeedForSector`, from the home seed). Flavor in `MainGameCampFlavor`: Tharsis Highlands keeps 10 deposits near camp, mostly Minerals and Iron; Hellas Lowland keeps 8, Gas/Regolith/Minerals, plus 1 extra ice pad; the polar caps get extra ice pads (4 wanted; 3 were laid in the Play check because only registered tiles 3–6 hexes out are used) and Regolith/Minerals extras; the Equatorial Belt keeps the home mix. The home camp's layout is unchanged (flavor HomeCamp leaves the scatter exactly as before). The Command Post landing cell and the landing-layout pads are the same on every map, so maps look alike near camp.
       - **Camps not in view.** Each eats from its own food (crew × 7 a shift; stops with a log line when empty) and adds what its buildings made when you left (heat, air, ice melted at 0°C or warmer). Outposts also add their landing kit (+2°C, equator +1°C, polar +0.50% water at 0°C) whether or not you are there.
       - **Shift report.** The report card ends with "Planet camps: Equatorial Belt camp: +3.0°C; …" (outpost heat, air and water, and any camp out of food).
       - **Save/load.** A slot saved at an outpost stores that outpost as the camp in view (`activeCamp`), every other camp's snapshot, seed, crew and food; Continue reloads on the outpost's seed and flavor (`MainGameSaveSlots.BeginContinue` sets `MainGameCampFlavor`).
       - **Not changed.** Prologue steps 0–6, `StoryCheckAndAnnounce`, the two locked survey files, `IceConsumedPerWeek`, aquifer formulas, Command Post seating. One outpost-only state flag: a new outpost starts with `secondIceObjectiveFound = true`, so the prologue's step-4 "find the new ice with Survey Team first" wait doesn't block its first Ice Aquifer (the rule itself is untouched).
       - **Code.** [`MainGamePlanetCamps.cs`](Assets/Scripts/MainGame/MainGamePlanetCamps.cs) (`PrepareCampSwitch`, `NewOutpostSnapshot`, `TryRecallColonist`, `MainGameCampFlavor`), `MainGamePlanet.cs` (sector seed/snapshot/background fields, `TickPlanetCamps`, `LastCampReport`), `MainGameController.SwitchToCamp` and `LayCampFlavorIce`, `MainMenuUI.ReloadForCampSwitch`, `MainGameSaveSlots` (flavor on Continue/New), `MainGameSectorDepositBootstrap` (flavor hooks), `MainGameWeekBriefing` (report line), `MainGamePlanetMapUI` (Go/Recall buttons, you-are-here).
       - **Tests.** 7 more EditMode tests (`Outpost_*`): first visit, switching back home, home eating in the background, recall both ways, save at an outpost, refusals, flavor. Suite: 163 pass, 8 known failures unchanged.
       - **Verified by bot in Play 2026-12-02** (temp slot folder; Brian's slots untouched; shots in `Playtests/2026-12-02/outposts/`): found Equatorial Belt → Go to this camp → its own map (3 crew, 20 Materials, 84 food, prologue done) → built an Ice Aquifer there over 3 shifts (+3°C a shift, report line shown) → recalled Ava (home 10) → went home (seed, crew, stocks back; home ate 63 a shift while away) → back to the outpost (aquifer still there) → saved there, went home, Continue loaded the outpost on its seed → founded North Polar Cap and visited (3 extra ice pads).
       - **Still left.** Distinct terrain look and landing site per sector (only deposits differ). Upgrade points and research stay with the camp that earned them. The background simulation is simple and its rates are TBD. Bot verification used debug shortcuts for unlocks and ice reveal at the outpost, because the debug-skipped prologue had none; a real prologue run gives them. Needs Brian's Play check.
     - **Phases 2–7 as built (2026-12-03, bot, uncommitted).** The game now plays from the prologue to a living-planet win.
       - **How it plays.** After Keep Playing, the planet map has a **Projects** box (right) with the next goal, ten project rows (cost, shifts, why it is blocked) and a **Trade route** button for the selected camp. Projects cost Materials from the camp in view and finish after their shifts. Each End Shift moves the planet; when a goal is met, the Upgrade screen opens titled "Upgrade - <goal> · Year N, 12 years later", and the calendar jumps 12 years. At most one goal per shift; the skip runs after the check, so a skip never completes a goal. The meters line reads Year · Air · O2 · Temp · Water · Plants.
       - **Calendar.** Landing year 2184. 22 goals × 12 years → year 2448 at the win.
       - **Start.** Air 0.006 atm (`TerraformAtmosphereStart`, was 0.01), −60°C, water 0%, O2 0.16%.
       - **Temperature.** Moves toward a target: −60 + 6 per GHG factory (max 5) + 30 for the nanorod loft + 5 per mirror (max 2) + 22 × min(air atm, 1.2). It closes 12% of the gap a shift and 90% at a skip. Atmosphere Processor and Windmill no longer move the planet (`TerraformHeatThisWeek` is a report figure only).
       - **Air.** Polar CO2 release: 2 stations per polar camp, 0.0004 atm a station a shift (×1.5 per mirror), 0.006 at a skip, only at −55°C or warmer, from a 0.0068 atm polar reservoir (real-world "doubling" ceiling). Comets/ammonia import: +0.09 atm and 1.5% frozen water each, needs the polar goal, one in flight. Loss: 0.2% of the air a shift, 2% a skip; the magnetic shield cuts loss tenfold.
       - **Water.** Stands only at 0°C or warmer and past the Armstrong limit (0.062 atm): (0.05 + 0.12 per working polar camp) a shift, plus 1% of harvested ice, plus 20% of the frozen reserve; ×10 at a skip; max 60%. Camp ice harvest and aquifer formulas unchanged; `IceConsumedPerWeek` still 4.
       - **Biology.** Microbes (needs 1% water) → lichen (microbes + 3% water) → plants (lichen + 5°C + 5% water). Cover grows 0.3 a shift / 6 a skip, max 85%. O2 per shift / per skip: microbes 0.003 / 0.15, lichen 0.006 / 0.3, plants 0.001 / 0.045 per % cover; max 21%.
       - **Projects (Materials / shifts).** GHG factory 30/3 (max 5); nanorod loft 60/4 (1); orbital mirror 50/4 (max 2, after the first goal); polar CO2 release 25/2 (needs a polar camp); comet 50/3; magnetic shield 120/6; microbes 15/2; lichen 20/2; plants 30/3; Hellas levee 20/2.
       - **Goals (22).** Warming −50°C; polar CO2 0.012 atm; Armstrong 0.062 atm; thaw 0°C with 1% water; first plants 5°C + seeded; then air 0.50, water 10%, O2 1%, plants 15%, temp 10°C, air 0.75, water 20%, O2 5%, plants 30%, temp 15°C, air 1.00, water 30%, plants 50%, O2 10%, water 40%, plants 70%, and **A living planet**.
       - **Win (A1 as approved 2026-12-03).** Air ≥ 1.00 atm, ≥ 15°C, water ≥ 40%, plants ≥ 70%, O2 ≥ 16% (breathable). Shows a once-only "A LIVING PLANET" victory screen; Keep Playing returns to the game. Population 48 is **not** in the win yet (no growth mechanism; see Still left).
       - **Trade.** Each background outpost ships its goods each shift: Highlands 6 Materials, Lowland 4 Materials, Equator 7 rations (21 at 5°C or warmer), Polar 8 ice. Default route is home; the Equator keeps its food. Goods for a camp not in view wait in its inbox and arrive on the visit.
       - **Flood.** At 20% water Hellas gets a warning; at 30% it floods unless the Lowland levee is built (rations halved, camp stalls 3 shifts, tile shows FLOODED).
       - **Visible change.** Map disc greens, polar caps fade, a sea band rises. In camp, sunlight whitens and ambient light shifts toward blue-green with progress (`ClimateVisualStages.PlanetLookOverride`), and outdoor plant capsules grow from 5 to 45 with cover. Ground texture colour does not change yet.
       - **Save/load.** All new state is saved (`worksSaved` block in `MainGameSaveData`: year, skips, cover, polar CO2 left, frozen water, win flags, flood flags, last skip note, built projects, running jobs, juncture years; sector route, inbox, flood shifts). Item 11 saves restart the new ladder at goal 0.
       - **Code.** New [`MainGamePlanetWorks.cs`](Assets/Scripts/MainGame/MainGamePlanetWorks.cs); changes in `MainGameTerraform.cs`, `MainGamePlanet.cs`, `MainGamePlanetCamps.cs`, `MainGameSaveData.cs`, `MainGameData.cs`, `MainGameUpgrades.cs`, `MainGameUpgradePanel.cs`, `MainGameController.cs` (`TryCelebrateLivingPlanet`), `GameOverUI.cs` (`NextVictoryHeadline`), `ClimateVisualStages.cs`, `MainGameColonySave.cs`, `MainGamePlanetMapUI.cs`. Backups `*.pre-phase2-7`.
       - **Tests.** Item 11 terraform tests replaced; 20 new or rewritten EditMode tests (`Terraform_*`, `Water_*`, `Project_*`, `Polar_*`, `Comet_*`, `Loss_*`, `Biology_*`, `Goals_*`, `Win_NeedsBreathableOxygen`, `Flood_*`, `Trade_*`, `SaveLoad_*`, `FullChapter_ReachesLivingPlanet_WithTwelveYearSkips`). The full-chapter test wins in 135 shifts, year 2448 (it tops up food, air and mood and adds 4 Materials a shift for the home mine). Suite: 176 pass, 8 known failures unchanged, 0 new.
       - **Verified by bot in Play 2026-12-03** (temp slot folder; Brian's slots untouched; shots `Playtests/2026-12-03/terraform-full/01`–`20`): prologue end → planet map year 2184 → founded camps and started projects by button → shift report → Upgrade "First warming" year 2196 → thaw and standing water → save/load at year 2232 identical → plants year → midgame map and camp sky → Upgrade "A living planet" year 2448 → win screen → Keep Playing → camp with 45 plants. End state 1.14 atm, 21% O2, 23.2°C, 60% water, 85% plants. **Shortcuts:** prologue skipped with `DebugSetProgress`, +340 Materials, food/water/air/mood topped up every shift, +4 Materials a shift, most later projects started by an auto-build script through the same `TryStartProject` the buttons use, shifts advanced and Upgrade screens skipped by code.
       - **Still left.** Population 48 in the win (needs a growth design); projects are map-panel actions, not hex buildings or cards; no generational crew turnover at skips (`NextGenerationOf` unused); upgrade points and research not shared across camps (not in item 18); ground colour unchanged; late goals tend to fall one per shift (pacing pass); flood seen only in tests, not in Play; Colony Ledger (B-R4) not built; real-play balance without top-ups unchecked. Needs Brian's Play check.
     - **Gaps pass (Brian t682u, 2026-12-03: "Can you fill in the gaps?").** Approved as one ask: fill every item on the Still-left list above. Design choices the bot made are marked **[design decision]** so Brian can review them.
       - **Population growth (design written before code).** Real colonies grow two ways: settlers arriving on ships at Earth–Mars transfer windows (about every 26 months) and children born on Mars. Both need beds and food.
         - **Population** = everyone at every camp (the camp in view plus every outpost crew).
         - **Supply ships [design decision].** During the terraform chapter a colony ship lands every **6 shifts** (a compressed transfer window) at the camp in view, with up to **3 Trained settlers**. Each settler needs a free bed there and the same 3-shift food runway the Request crew uses; no Materials cost (the corporation pays). The settler's type follows the colony's need: a Grower when food is short, a Builder when sites are waiting, otherwise Engineer, Generalist, Hauler and Scientist in turn. Settlers do not count toward the paid Request crew cap.
         - **Births [design decision].** At each 12-year skip, children raised during those years join the camp in view as Rookies: up to 15% of its crew (at least 1 when the crew is 6 or more, at most **4** per skip [design decision]), limited by free beds and the 3-shift food runway. The 18-year childhood is abstracted: the skip report says they were born and raised on Mars.
         - **Population goals (A1/A2 as approved t628u).** Three goals join the ladder: **population 24** (after liquid water 10%), **36** (after liquid water 20%), **48** (after plant cover 50%). The ladder is now 25 goals, so the win lands in **year 2484**. The living-planet win also needs **48 people**.
         - **Skips never cross a goal for free** (section J): births at a skip stop one person short of the next population goal.
         - **People the contract asks for [design decision, from the unassisted run].** Ships and births fill only up to the target of the next population goal still ahead (24, then 36, then 48; 48 after that). Without this the colony grew without limit (158 people in the first unassisted run), because Habitat Domes are also the waste processors and so beds always run ahead of people. A ship that comes when the target is met says so and lands no one.
         - Outposts that are not in view get no ships or births; ships and births happen at the camp you are at. Move people with founding and recall as before.
       - **Built in the gaps pass (all 10 items; no commit).**
         1. **Population growth.** New `MainGamePopulation.cs`: colony ships (`TickPopulation`), births and aging at each skip (`SkipPopulation`), `PopulationTotal`, `PopulationTarget`, `FreeBeds`, saved with the run. Goals `pop24` / `pop36` / `pop48` are in the ladder (25 goals). `living` also needs 48 people. The meters line and the planet map show People.
         2. **Projects as hand cards [design decision].** Up to 3 project cards sit in the hand (`PlanetProjectCardSO`, seated by `CardDeckController` from `SuggestedProjects(3)`): ones that can start now or only lack Materials, ordered for the current goal. The card shows shifts and Materials and plays at once, like the Research card. Hex buildings were not used: they would need new prefabs and ghosts for ten projects that are planet-wide works, not camp buildings. The Planet Map's Projects box stays as the overview.
         3. **Crew generations [design decision].** Every colonist has an age (24–42 at landing). Each 12-year skip adds 12 years at every camp. At 65 a colonist retires and their child takes the same job (PK `NextGenerationOf`): same colonist id and role, the family name, the taught skill, attributes halfway to the parent's, XP 0, age 20–28. Age is used instead of "the whole roster each skip" because 12 years is not a generation. Age is saved (old saves get a default age from the id).
         4. **Shared across camps [design decision].** Upgrade Points, finished research, waiting Upgrade screens and the award bookkeeping travel with you on every camp switch. Research still running stays at its camp (its scientists are there); if the same research finished elsewhere, that camp's run is dropped. Materials, food and ice stay per camp.
         5. **Ground colour.** `GroundTint()` darkens the rust once water stands, greys it with microbes and lichen, and greens it with plant cover. `MainGamePlanetLookFx.TintGround` applies it to the runtime terrain layers (never a TerrainLayer asset) and, through a property block, to the large distant ground meshes. Nothing on disk changes.
         6. **Pacing.** A goal counts only after `MinShiftsPerGoal` = **4** shifts since the last one (the note says "counts in N more shifts"). Each skip stops each meter short of its next goal by 25% of the gap (`SkipCap`, `SkipMarginShare`); held-back polar CO2 goes back to the caps and held-back water to the frozen reserve. Result: late goals come 4 shifts apart, not one per shift.
         7. **Hellas flood, Play check (2026-12-03).** With a Hellas camp and no levee, water 30.6% flooded it on End Shift: half its food lost, 3 shifts of no work or trade, the shift report says so, and the map shows the camp as FLOODED. The map's camp detail now also says it is flooded and for how many more shifts. Still left: when you are at Hellas, the camp view shows no water and the crew there keeps working.
         8. **Colony Ledger (B-R4) [design decision on the numbers].** A file `ledger.json` beside the save slots, shared by all runs. Points: 2 for taking the terraform contract, 1 per goal, 5 for the win, each once per run. On **New Game**, with 2 or more points, the **Next landing** screen offers one perk: +40 Materials (2 pts), +252 rations (2 pts) or a Veteran in the landing crew (3 pts), and optionally a Request crew cap +2 (4 pts). Points are paid when the run starts. Only a real run in a save slot (or a test folder) writes the Ledger; EditMode tests never touch it.
         9. **Item-11 and phase 2–7 saves [design decision].** Item-11 saves (no works data): life projects count as done if plants were already outdoors, the polar caps lose the CO2 already in the air, the warming works that hold today's temperature are credited, then every leading goal the saved meters already meet is skipped, with the year set to match (no Upgrade screens for them). Phase 2–7 saves (22 goals) keep their goal by key through `LadderV1Keys`. New saves store the goal key and the ladder version.
         10. **Unassisted balance (EditMode `Unassisted_FullChapter_WinsWithoutTopUps`).** No added food, air, water, mood or Materials. Start: the base a finished prologue leaves (Command Post, 2 Aquifers, Processor and Windmill, Deep-Core mine at 8 a shift on a finite 1200 deposit, 2 Habitats, 2 Greenhouses, Commons, 18 crew, 40 Materials). The player builds Greenhouses, Processors, Aquifers, Habitats and Commons by need, founds Tharsis Highlands (trade) and the North Polar Cap, sends supply runs, and starts projects (5 Greenhouse-gas factories). **Result: won in 141 shifts (year 2484, 48 people). No fail points**: no air, food or water shortage, crew never stopped, minimum satisfaction 95. Variations: 3 factories 162 shifts; mine deposit 700: 157; 4 factories, 7 ice pads, 1000 deposit: 148. The 8 ice pads on the map run dry near the end; ice from the polar camp's trade route covers it.
           - **Tuned from the run:** ships and births capped at the population target and 4 births per skip (above). Other numbers stayed (Comet 0.07 atm, melt 0.08 per polar camp, the O2 rates and the skip caps set earlier in this pass).
           - **Notes for Brian:** from about goal 8 on, goals are met before the 4-shift wait ends, so the late game is paced by the wait rather than by the planet. With 5 factories plus mirrors the planet ends near 34°C. The Deep-Core deposit size and the base above are assumptions.
         - **Tests (EditMode, 2026-12-03):** `MainGameColonyTests` 190 pass; the 8 known failures are unchanged; no new failures. New: ships land / turned away (beds, food), aging and births, retiree hand-over and age save, population goals and skip births, `SkipCap`, shared points and research on a camp switch, item-11 and phase 2–7 save mapping, Ledger award-once and perks, Ledger never written by EditMode, project-card suggestions, ground tint, the unassisted run. Updated for pacing and 48 people: comet, shield, goal pacing, plants goal, win, FullChapter (assisted, now 189 shifts).
         - **Screenshots:** `Playtests/2026-12-03/terraform-gaps/` 01–14 (project cards in the hand, a card played, map with people and Ledger, ship turned away and landed, a skip with a new generation and births, damp and green ground, the Hellas flood report, map and camp, shared Upgrade Points at an outpost, the Next landing screen).
         - **Still left after the gaps pass:** flood water and work stop in the Hellas camp view; project structures shown on the ground; the late-game pacing note above; Brian's review of every [design decision].

## 0.1 What is NOT the game (do not reintroduce)

| Retired idea | Status |
|--------------|--------|
| Win = Temp + Atmos + Water **alone** (no score/weeks) | **Retired** |
| Hamster MVP one-round climate victory | **Retired** |
| Sector unlock / colonization as Act progression | **Retired** — Acts ≠ sectors; CP expands map |
| Act count = sector count | **Retired** — fixed 5-Act ladder |
| Sector build lock / active-sector-only pads | **Retired** |
| Card play gated by Materials | **Retired** under Colony Acts — placement is free; **Terra-Coins** are shop-only |
| Free Materials shipments / Emergency Caches in Acts deck | **Excluded** — earn Mats via placement + week mining only |
| Starting Materials seed pile | **0** under Colony Acts |
| Realtime drone gather → Materials during Acts | **Retired** — mining ticks on **SpendWeeks** |
| Combat / hazard HP damage | **Active during Colony Acts** — card-tied disasters via [`ColonyActDisaster`](Assets/Scripts/Player/ColonyActDisaster.cs); wall-clock waves quiet while Acts run |
| Power required to place / hard-gate climate | **Retired** — unpowered still crawls at 20%; power restores full rate + score boost |
| Materials between-Act tile shop | **Retired** — shop is Terra-Coin **roguelike upgrades** |
| Card play gated by drones / reserved pads | **Retired** (cards self-construct) |
| Auto-discard “unplayable” hand cards | **Retired** |
| Force-seat Solar / climate / Mining Drone into hand | **Partial** — Solar always seated; Continue grants Solar only; climate seats when unmet; free Mining Drone is an **in-world unit** per CP sector |
| Continue grants Command Post for next sector | **Retired** — player plays CP when affordable |
| Climate soft-gates blocking card draw/select | **Retired** |
| Oxygen / Power / Pop as win primaries | **Retired** |
| Strategic fog / hex shroud | **Retired** — full planet visible (Combolands) |
| Mining / materials depletion as run loss | **Retired** (while Colony Acts are active) |
| Minimap Camera / live RT | **Never shipped** — only empty Bottom Bar shell; schematic [`MinimapUI`](Assets/Scripts/UI/Containers/MinimapUI.cs) is the implementation |
| Changing per-sector contribution share (1/N of reference deltas) | **Forbidden** — each sector may still add at most **reference Δ / N** (N = map sector count). Never switch to claimed-CP-only budgets. **Act clear climate need is also Δ/N** (one sector share) — more sectors → smaller Act climate bar. Reference constants stay +15°C / +0.25 atm / +5%; do not inflate a single sector's share to soft-lock-fix |

Climate tickers **do** count for Act clear (with Colony Score). They are not the *only* win meter.

---

## 0.2 Acts (milestones) — fixed ladder (≠ sectors)

**Five Acts** regardless of map size:

| Act | Name | Corp Quota (Mats) | Weeks |
|-----|------|------------------:|------:|
| 1 | Establish | 700 | 18 |
| 2 | Survive | 900 | 16 |
| 3 | Settle | 1100 | 16 |
| 4 | Expand | 1350 | 16 |
| 5 | Thrive | 1600 | 18 |

* **Act clear = Corp Materials quota (Materials bank) AND Temp/Atmos/Water gains** from Act baselines. On clear, **pay Corp** — deduct the full quota from the Materials bank (Combolands tax); leftover + ~25% of gross seeds the next Act. Need per Act climate = **one sector share**: reference (+15°C / +0.25 atm / +5%) **÷ N**. Each sector may contribute at most that same **1/N**. **Climate and mining produce on week spend** (not real-time): mines / Mining Drones yield ~25 Mats/week (deplete deposits); climate rates are **per week**, × power efficiency × adjacency combo.
* **Starting Materials = 0.** No shipment / Emergency Caches / Discovery bonus Mats during Acts.
* **Placement `+N`** awards **Materials** (bank + Act earned meter), not abstract score.
* **Oxygen** (flavor HUD) also capped at **100/N %** per sector.
* **Run win** = all Acts cleared **and** every planet sector terraformed (player CP + Heat/Air/Water trio in that sector).
* **Command Posts** claim the **sector you are viewing** (Q/E or minimap) — not the first free sector on the map. Ghost snaps to that sector's CP pad; already-claimed sectors toast an error.
* **Card disasters:** Playing cards during Acts rolls a strike chance (week cost / mines / climate / rarity). Prefer card `HazardEventPrefabs`, else fallback meteor. HP damage is **on** during Acts. Wall-clock NaturalEvent waves stay quiet while Acts run.
* **Card rarity (light hook):** reuses [`CardRarity`](Assets/Scripts/TechTree/CardRarity.cs) on [`BlueprintCardSO`](Assets/Scripts/Player/BlueprintCardSO.cs) — Common / Uncommon / Rare / Epic; multiplies disaster chance. Full weighted rare decks are follow-up.
* **Terra-Coins** earn on Act clear: `15 + floor(earnedMats/10) + floor(excess/5)` and **carry** for the run. Shop sells upgrades (+weeks, +score %, geology bonus, adjacency, power score, climate pack).
* **Geology hard locks** (red ghost + toast outside the feature):

| Card / building | Required feature |
|-----------------|------------------|
| Water Ice Aquifer | `WaterDeposit` |
| Subglacial Water Extractor | `Glacier` |
| Geothermal Generator | `Volcano` |
| Lava Tube Outpost / Subterranean Apartment | `LavaTube` |
| Magnetic Shield / Sector Command Center | `FaultLine` |
| Deep-Core Mining Laser | Minerals deposit tile |
| Gas Well | Gas deposit tile |
| Iron Ore Extractor | Iron deposit tile |
| Basalt Strip-Mine | Regolith deposit tile |

* **Mine deposits** show large colored discs + type labels once discovered (Minerals/Gas from start). A see-through building ghost marks the pad. Clicking that ghost places the matching mine on the pad. MainGame spends the mine's mineral stock for that place; it does not apply the Materials cost, which was painting every tile "Can't place".
* **Q / E** page sectors; on-screen sector names; **no FoW**.
* **Card week costs vary** (0–2). Spend via `SpendWeeks`.
* **Power** boosts production efficiency (and still grants placement score); not a place gate.
* On Act clear: **upgrade depot** (Terra-Coins) is mandatory; Continue grants **Solar**; ~**25%** score (+ excess) carries.
* Weeks hit 0 without Act requirements → **Act fail / run loss**.

### Permanent UX (do not regress)
| Feature | Rule |
|---------|------|
| Between-Act shop | Terra-Coin upgrades; [`BetweenActShopUI`](Assets/Scripts/UI/BetweenActShopUI.cs) |
| Act Continue bootstrap | Solar only via `GrantSectorTransitionBootstrap` |
| Free sector Mining Drone | In-world at Command Post via [`SectorMiningDroneBootstrap`](Assets/Scripts/Utilities/SectorMiningDroneBootstrap.cs) |
| Sector travel | **Q/E** + [`SectorTravelUI`](Assets/Scripts/UI/Containers/SectorTravelUI.cs) |
| Minimap | Schematic overlay in scene [`Minimap Container`](Assets/Scripts/UI/Containers/MinimapUI.cs) (user-placed); click to jump |
| No FoW | Hex shroud fully revealed on planet gen |
| Hand scroll | Offset preserved; ~2.5 cards/wheel-notch |
| Sector-filtered hand | Bottom bar shows only cards relevant to **focused sector** (Q/E / minimap): CP on unclaimed; geology/mines matching that sector; other tiles only when claimed |
| Top strip | Shows **Materials**; during Colony Acts shows **Mats/Coins** (`materials / terraCoins`) |
| Map score FX | [`PlacementScorePopup`](Assets/Scripts/UI/PlacementScorePopup.cs) |
| Emergency Caches | Excluded from Colony Acts deck |
| Pipeline Boost | Excluded from Colony Acts deck (retired exploration speed boost) |

---

## 0.3 Loop (how a play works)

1. **Hand** — place tiles freely (no Materials). Weeks spend on play. Hand strip filters to the sector you are viewing.
2. **Geology** — mines on deposit discs; Aquifer→WaterDeposit; Subglacial→Glacier; Geothermal→Volcano; Lava Tube/Subterranean→LavaTube; Magnetic Shield/Sector Command→FaultLine. Wrong place shows a toast + banner. Non-mines cannot place on **discovered** mineable deposits (**Command Posts exempt** — CP pad wins over a deposit on the same tile). Undiscovered Iron/Regolith do not reserve tiles. Deposits are sparse (~5/sector, snapped with spacing) so climate tiles have room.
3. **Score / climate** — low base score; adjacency/combos pay. Climate produces **on week spend** (config rates = per week) at **20%** unpowered / full when powered, then × adjacency climate combo (pair / same-tag / trio / power neighbor). Combo **card offers** require edge adjacency.
4. **Act clear** → Terra-Coins awarded → upgrade shop → next Act (or win).
5. **Q/E** between sectors; Command Posts expand the map.

**Power note:** Generators restore full production on connected tiles and still grant placement score. Nothing is blocked from placing or crawling unpowered.

**Build source:** cards / tiles only. Selecting a building does **not** open an RTS build/train panel.

---

## 0.4 Tile tags, base score, Habitability

| Tag | Examples | Base Score | Habitability |
|-----|----------|------------|--------------|
| Anchor | Command Post, housing | 6 / 5 | — |
| Power | Solar | 2 | — |
| Labor | Mining Drone (non-building card) | 2 | — |
| Industry | Mines | 3 | — |
| Heat | GHG / geothermal / heat buildings | 3 | +8 |
| Air | Condenser / import | 3 | +8 |
| Water | Aquifer / water buildings | 3 | +8 |
| Life | Oxygen Processor | 2 | +3 |
| Other | default | 2 | — |

Non-building cards grant a small flat score on play (no adjacency). **Most score comes from stacking.**

---

## 0.5 Adjacency (stacking)

**Grid:** card buildings snap to a **building-sized flat-top hex grid** ([`ColonyTileGrid`](Assets/Scripts/Player/ColonyTileGrid.cs) — outer radius 2.5 m ≈ **5 m across**). Edge-adjacent hexes count for joins/combos (6 neighbors). [`HexGridManager`](Assets/Scripts/Environment/HexGridManager.cs) uses the same spacing. Selection rings / ghost footprints match one hex.

### Placement feedback (ghost)
* Semi-transparent **tile footprint** under the ghost (locks to the snap cell immediately).
* Ghost mesh stays a stable blue/red valid tint (no green strobe on fresnel).
* **Green footprint + join lines** show adjacency; ghost is removed from `ActiveBuildings` so it cannot occupy its own cell.
* **Combo placement halo** ([`PlacementComboPreview`](Assets/Scripts/Player/PlacementComboPreview.cs) via `ColonyActManager.PreviewPlacement`): blue ring on empty edge hexes, role-colored discs/labels on combo partners (same-tag / climate / power / anchor / life / geology), yellow ghost ring, and a floating summary with **score**, **Temp/Atmos/Water per week** (`+°C/wk`, `+atm/wk`, `+%/wk` after power efficiency × adjacency combo), **on-place pulses**, and remaining sector climate headroom. Join lines tint to the link role.

### Score bonuses (per edge neighbor, soft-capped +36)
| Relationship | Bonus |
|--------------|------:|
| Any neighbor | +3 |
| Same tag | +6 |
| Power next to a consumer (upkeep &gt; 0) | +7 |
| Anchor next to anything | +5 |
| Climate pair Heat↔Air, Air↔Water, Water↔Heat | +8 |
| Life next to Water or Anchor | +6 |

### Climate rate combos (per-sector 1/N share unchanged)
| Neighbor situation | Rate multiplier |
|--------------------|----------------:|
| Same climate tag | 1.35× |
| Climate pair edge | 1.75× |
| Mini-trio (Heat+Air+Water adjacent) | 2.25× |
| + hex-edge Power | +0.25× |
| Cap | 2.5× |

First climate-pair join in a sector also pulses ~7% of remaining sector budget (still clamped by 1/N).

### Combo card offers (edge adjacency only, once per Act per goal)
| Pair | Offers |
|------|--------|
| Heat+Air / Air+Water / Water+Heat | Missing climate channel |
| Power+Industry | Life (Oxygen) |
| Anchor+Power | Industry (mine) if deposit in focus sector, else Heat |
| Life+Water | Housing / population |

---

## 0.6 Habitability & planet look

* Habitability accumulates from climate-tagged tiles (Heat / Air / Water / Life).
* [`ClimateVisualStages`](Assets/Scripts/Environment/ClimateVisualStages.cs): Barren → Thaw → Wet → Living from Habitability — **ground tint**, light **linear fog**, **ambient** (Exp² haze retired — was a dust wall when zoomed out).
* [`VegetationManager`](Assets/Scripts/Environment/VegetationManager.cs): flora density from Habitability (not Oxygen, not Atmos supplies).
* **Not** driven by Temp/Atmos/Water win deltas.

---

## 0.7 Board, power, sectors

* **Board:** whole planet open for tile placement; cards snap to [`ColonyTileGrid`](Assets/Scripts/Player/ColonyTileGrid.cs) (building-sized hexes, ~5 m). **Acts** advance sector-by-sector.
* **Power:** only hard **placement** gate for cards (`PowerGridManager.CanPlayBuildingForPower`). Hand may hold cards the player cannot place yet. **Adjacent tiles auto-link** on the power graph when construction completes (`BaseBuilding.AutoConnectAdjacentPowerNodes`) — no manual Connect Power.
* **Sectors:** map-gen count drives **Act count**. Each Act focuses terraforming on one sector (`SectorManager.BeginTerraformingOn`). No old unlock/pad lockdown.
* Reserved pads / drones may still exist in the scene for legacy systems; **card plays ignore them**.
* Non-card builds (legacy drone path) do **not** force the tile grid.

---

## 1. Status Board

| Piece | Status | Notes |
|-------|--------|-------|
| Colony Acts + week clock | **Done** | **1 Act per sector**; climate gated to focus sector |
| Free hand pick + consume on play | **Done** | Solar always seated; hand up to 10 + scroll |
| Card-only builds (no RTS build menus) | **Done** | Building production → next-hand offers |
| Free ground placement | **Done** | Click-to-place cards |
| Power-only place gate | **Done** | |
| Base score + adjacency (tile-edge) | **Done** | Ortho grid + §0.5 bonuses / soft cap |
| Tile snap + join ghost feedback | **Done** | Footprint, green tint, join lines |
| Objectives: Act / Score / Weeks | **Done** | Explicit WIN/LOSE + at-risk strip |
| Habitability → look + flora | **Done** | |
| Sector progression | **Retired** | |
| Climate-trio victory | **Retired** | |

**Next polish**
1. Placement +Score / +adj float text  
2. Soft-fail / extra weeks (Combolands-like)  
3. Retarget CLI bots to Colony Score Acts  
4. Optional stronger tile “seam” mesh between joined buildings

---

## 2. Code map (honest)

| Concern | Behavior |
|---------|----------|
| Win / lose Acts | `ColonyActManager` |
| Legacy `GenerationManager` | `MaxGenerations = 1` shell; victory via `NotifyColonyActVictory` — **not** climate progress |
| `DoesBuildingCountForActiveClimate` | True only for buildings in the **current Act focus sector** |
| Card UI | Lower-left hand (~5-card viewport + `RectMask2D`); hover lights the dock; wheel scrolls horizontally and **stays put** (no snap-back on hand seating); cost chip shows week cost |
| Instant card place | Completes immediately; week spent on consume; score deferred until after week when needed |

---

## 3. Support systems (keep, demoted)

### 3.1 UI chrome
* Hand lower-left; selection info far right; top resource strip for readability with **fixed-width** metric boxes (no digit jitter).
* Goal colors still tint Heat / Air / Water card accents — cosmetic.

### 3.2 Deck
* FIFO draw pile / discard; hand size 5.
* No climate force-seat; no purge for soft gates.

### 3.3 Colony integrity / UCC
* **UCC deleted from the play scene** (was `GlobalCommander` / Universal Command Center). Do not re-place it. Colony status lives in **Active Objectives** / top HUD; bases are **Command Posts**. Integrity still inactive until first real `(Clone)` building.

### 3.4 Prefabs / ghosts
* Prefer `BaseBuilding` variants; card ghost from command template when available.
* Site-marker ghosts must not steal pads or complete as real buildings.

---

## 4. Condensed fix memory (do not reintroduce)

* Survey Team card snap: auto-lock nearest `?` as a committed route on the card click; no line until a `?` click; freeze the line on the first/closest `?`; per-frame cursor warp; camera fly on the Survey Team card; `LateUpdate` requiring `ScanMode` before the hover line; `PulseActive` before `PulseAll` on the card click. Locked algorithm: [`.cursor/rules/survey-team-snap-locked.mdc`](.cursor/rules/survey-team-snap-locked.mdc).

* Prologue / main-run step order (Ice Aquifer, Atmosphere Processor, Deep-Core gate on step 2, Habitat Domes to 20 beds, second ice held until step 4): do not reorder, merge, or drop steps; do not discard the Deep-Core → Habitat step-advance note; do not let an early Survey Team fail silently. Locked order: [`.cursor/rules/prologue-step-order-locked.mdc`](.cursor/rules/prologue-step-order-locked.mdc) and **Prologue / main-run step order (LOCKED)** in this file.

* Climate-trio / `TriggerMvpVictory` as win  
* Sector lock or UnlockNextSector on Act clear  
* Selectable Universal Command Center (UCC / `GlobalCommander`) hub with health UI  
* Auto-discard hand for Materials / pads / climate gates  
* Force-seat Water / drone reshuffling the hand (Solar + Command Post **are** granted on between-Act Continue)  
* Materials or drone as card placement requirements  
* Hand power-budget trim that removes cards the player wanted to keep  
* Act length tied to sector count  
* Inflating one sector's climate share above 1/N (claimed-only budgets, etc.) to soft-lock-fix Acts  

---

## 4.1 RTS performance (summary)

**Canonical:** [`.cursor/rules/rts-perf-budget.mdc`](.cursor/rules/rts-perf-budget.mdc) (`alwaysApply`). Four traps: spatial index resets in loops, TMP glyph storms, synchronous survey/trail batches, unbounded time-lapse ticks.

**Verify:** `SKIP_ENTER_PLAY=1 ./tools/click-order-diagnostic.sh` — `maxDispatchSpikeMs` &lt; 2.0. Slice load: **§10.1** + [`MainGamePerformanceBudget`](Assets/Scripts/MainGame/MainGamePerformanceBudget.cs).

---

## 5. Backlog (after feel is right)

1. Placement popcorn (+base / +adj floats)  
2. Neighbor “echo” re-score (optional Combolands cascade lite)  
3. Soft-fail / extra weeks  
4. Guilds / heirlooms / councillors — **out of scope** until Acts + stacking feel good  
5. Retarget `./tools/sector-win-cli.sh` → Colony Act bot — **started**: [`tools/colony-acts-player-bot-cli.sh`](tools/colony-acts-player-bot-cli.sh) + [`ColonyActsPlayerBot`](Assets/Scripts/Player/ColonyActsPlayerBot.cs) (improve heuristics over time)  

---

## 10. Unity CLI

See [.zoo/rules/UnityCLI-Automation.md](.zoo/rules/UnityCLI-Automation.md). **Unity MCP deprecated — CLI only.**

Safe while Editor is open: `unity status`, `unity command …`, `unity menu`, `unity eval`.  
Avoid second-Editor paths (`unity test` / `unity build` / `unity run` / `-batchmode`) on this machine.

### 10.1 MainGame UI playthrough harness (agent handoff — 2026-11-23)

**In flight:** Drive the vertical slice to **prologue complete (steps 0→6)** via real UI (not eval cheats). Loop until exit **0**; abort if Editor RSS exceeds limit; notify the owner when stuck or OOM. **Evidence and logs** live under **`Assets/Playtest/`** (visible folder — do **not** write new playtest artifacts under `.summer/` or other dot paths).

| Script | Role |
|--------|------|
| [`tools/main-game-ui-playthrough.sh`](tools/main-game-ui-playthrough.sh) | One attempt: bootstrap (`BeginNewMainGameRunForPlaytest`), step through [`MainGameUiPlaythrough`](Assets/Scripts/MainGame/MainGameUiPlaythrough.cs), screenshots/metrics under `OUT_DIR` (default `Assets/Playtest/…`). **flock** on `/tmp/main-game-ui-playthrough.lock` — only one run at a time. Exit **6** = RAM over `PROLOGUE_RAM_LIMIT_MB` (default **12288** ≈ 12 GiB). |
| [`tools/main-game-ui-playthrough-until-win.sh`](tools/main-game-ui-playthrough-until-win.sh) | Retries until playthrough exits 0; logs to `/tmp/prologue-until-win.log`; optional notify every N failures. |
| [`tools/unity-editor-reset.sh`](tools/unity-editor-reset.sh) | Stop Play, open main scene, close extra **Game** views (fixes “no cameras rendering” when bot + recompile left 4 views open). |
| [`tools/notify-player-help.sh`](tools/notify-player-help.sh) | Appends `Assets/Playtest/player-help-inbox.txt`; desktop `notify-send`; **`GROK_HELP_CMD`** hook. **`NOTIFY_X_CHAT=1`** is **not fully wired** — still needs X plugin + `send_chat_message` to self-thread after `get_users_me` / Chat PIN. Owner handle: **`@HvnlyGamesBoss`**. If X tools show `needsAuth` in an old chat, start a **new Agent chat** (or Reload Window) and verify with `get_users_me`. |
| [`Assets/Scripts/Editor/MainGamePlaythroughMenu.cs`](Assets/Scripts/Editor/MainGamePlaythroughMenu.cs) | Editor menu entry → same shell script. |

**Recommended loop (Editor already in Play on slice scene, scripts compiled):**

```bash
SKIP_ENTER_PLAY=1 SKIP_RECOMPILE=1 ./tools/main-game-ui-playthrough-until-win.sh
```

Other env (see script headers): `OUT_DIR`, `MAX_ATTEMPTS`, `SKIP_ENTER_PLAY`, `SKIP_RECOMPILE`, `PROLOGUE_RAM_LIMIT_MB`. Stop runaway: `pkill -f main-game-ui-playthrough-until-win` and Unity **Stop Play**.

**Bot / editor hooks (recent fixes — do not regress):**

| Area | Change |
|------|--------|
| [`PlayerInput.EditorPlaytestPlaceAtTile`](Assets/Scripts/Player/PlayerInput.cs) | Sticky placement cell; refresh restrictions before commit; grounding via **`CellToWorldOnGround`** (not bare `CellToWorld`); **Water Ice Aquifer** beside ice pads, not on the deposit cell. |
| [`BuildBuildingCommand.CanHandle`](Assets/Scripts/Commands/BuildBuildingCommand.cs) | Skip Acts **Command Post** pad reservation when MainGame is active. |
| [`MainGameUiPlaythrough`](Assets/Scripts/MainGame/MainGameUiPlaythrough.cs) | End **construction** → **End Week** before replaying cards; mineral gates; briefing / `time_1x` / End Week editor paths; **`fps` / `heapMb`** in step JSON. |
| [`BottomBarActionsUI`](Assets/Scripts/UI/Containers/BottomBarActionsUI.cs) | `EditorPlaytestSelectHandCard`, public `PlayBuildingCard` for reliable Habitat/card plays vs flaky UI raycasts. |

**Bootstrap (required):** Every E2E run must call `MainGameController.BeginNewMainGameRunForPlaytest()` before UI steps — see player verification spec. Playthrough waits extended for prologue instance when Play load is slow (**~180×2s**).

**Known pain (Nov 2026):** Survey + Aquifer + Oxygen progressed after placement fixes; **Habitat** was flaky on pure UI clicks (partially mitigated by direct card play). Until-win had many attempts (contract cancel, faith, RAM). **`no_instance`** if Play did not finish loading — use reset script + single Game view. Until-win is **not** signed off until a clean exit **0** through step 6.

**Open work for next agent:**

1. **X:** `get_users_me` → unlock Chat PIN → wire [`notify-player-help.sh`](tools/notify-player-help.sh) to X `send_chat_message` (self DM via `get_chat_conversations` + `participant_query`).
2. **Until-win:** Finish Habitat → step **6** reliably; tune [`MainGameUiPlaythrough`](Assets/Scripts/MainGame/MainGameUiPlaythrough.cs) only with player-verification policy (real UI path).
3. Optional: move `/tmp/prologue-until-win.log` under `Assets/Playtest/logs/` if owner wants repo-visible logs.

**Longer narrative / session detail:** [`docs/plans/2026-11-23-main-game-playtest-agent-handoff.md`](docs/plans/2026-11-23-main-game-playtest-agent-handoff.md) (optional; **§10.1 is canonical** for agents).

---

## 11. Leave alone until Combolands loop is fun

Colonists/tubes as required systems, deep tech trees, combat, AI opponents, weather particles, lakes/oceans — do not expand unless they block Acts, free place, power gate, or adjacency.

---

*Last rewritten: 2026-09-13 — Act climate need = one sector share (Δ/N); ban is only on inflating per-sector 1/N contribution; building-sized hexes; sparse deposits; combo climate rates.*
*Plan pass: 2026-12-01 — current-game numbers, HUD layers, open bugs, and the change process were written into this file. The locked prologue step order was left unchanged.*
