# Autonomous colonists ("hamster farm") — Phase 1

Date: 2026-11-30 · Owner request 9:30 AM ET: "Ok, let's implement all the new changes that make sense."

This spec **supersedes §9 "Out" of [`2026-11-21-colonist-corp-contract-design.md`](2026-11-21-colonist-corp-contract-design.md) for this mechanic only**: colonists now have names, skills (traits), and a shuttle that adds named people. They still do not choose the building or the tile, and there are still no colonist agents walking the map. Everything else in the 2026-11-21 spec (satisfaction/faith, work gate at 40, contract loss) stands.

## 1. What was built

Code: [`MainGameColonists.cs`](../../Assets/Scripts/MainGame/MainGameColonists.cs) (new, `partial class MainGameColony`) plus small hooks in `MainGameColony`, `MainGameData`, `MainGameBuildingId`, `MainGameBoardState`, `MainGameCardMap`, `MainGameSurveyMission`, `MainGameConstruction`, `CardDeckController`, `PlayerInput`.

### 1.1 Named roster

- `Colonists` is still an int (`Roster.Count`). Landing = 12 named people, the shuttle adds 6 named people (18 total, as before).
- Traits (`[Flags] ColonistTrait`): Builder, Engineer, Surveyor, Scientist, Grower, Hauler, Generalist.
- Each `MainGameColonist` has Morale (0–100), Fatigue (0–100), need flags (Hungry, Thirsty, MissedRest), and a state machine: Idle, Building, Operating, Surveying, Researching, Resting, Sick, SuitingUp. Transitions go through `TrySetState`.
- Landing crew: Mara Voss (Builder+Engineer), Kenji Sato (Engineer), Ava Reyes (Surveyor+Generalist), Tomas Okafor (Builder), Lena Petrova (Builder), Ruiz Delgado (Hauler+Builder), Priya Nair (Scientist), Jonah Becker (Grower), Sofia Lindqvist (Grower+Generalist), Malik Haddad (Surveyor), Hana Kim (Generalist), Owen Brandt (Hauler+Generalist).
- Shuttle: Iris Moreau (Builder), Dev Patel (Engineer), Nadia Kowalski (Grower), Leo Santos (Surveyor), Yuki Tanaka (Scientist), Ben Adeyemi (Hauler+Generalist).

### 1.2 Job board (`AssignJobs`)

Runs on place, on site completion, and on End Week. Priority: life support (Atmosphere Processor operator) → water (Command Post reclaimer, no operator; see §1.5) → food (Greenhouse operator) → waste (Command Post / Habitat Domes, no operator) → the player's latest order (newest pad first, `MainGameSite.Order`) → older construction → research (1 Scientist while a project is Active).

- A working colonist is never pulled off a job.
- Crew per pad is all-or-nothing: Atmosphere Processor = 1 Engineer + 1 Builder/Generalist; every other building = 2 Builders/Generalists; Command Post = none.
- Fatigue ≥ 80 → rests one week if a bed is free (beds + 4 Command Post bunks); otherwise "exhausted".
- Morale < 40 → refuses new jobs (keeps a current one).
- **Satisfaction = average morale.** Air −20, beds −15, the work gate at 40 and cancel at 0 are unchanged; the colony delta is applied to every colonist, then Satisfaction is recomputed.
- The Atmosphere Processor operator is **cosmetic**: there is no operator gate on AP or aquifer weekly production.

### 1.3 Survey Team volunteers

- Team of 2 (`SurveyTeamSize`). Score = Surveyor +3, Generalist +1, + morale/20, − fatigue/25, − 1 if they missed rest. Ties → idle longest, then earliest arrival.
- Can't volunteer: hungry, thirsty, sick, resting, busy, morale < 40. The survey packs rations only (water is weekly and small). The last free Engineer is held back while the Atmosphere Processor needs one.
- `MainGameSurveyMission.BeginFromCard` reserves the team **before** the locked `ArmSurveyFromCard`, plus rations = 2 × survey days. On failure it shows the reason and returns, so the card stays in hand. The locked snap/select/start-search click is unchanged.
- `StartSearch` sets the team to Surveying right before `ConsumeMainGameSurveyCard`, and never fails for crew reasons. The team is released on complete, on a cancelled pick, and on playtest abort.

### 1.4 Crew-gated builds

- Preview / TryPlace refuse only if the colony could **never** staff the job (no Engineer at all, or fewer capable builders than the crew size, or no Grower/Generalist for a Greenhouse). Otherwise the pad is placed and waits.
- `SettleSites` advances a pad only when crewed and logs why it waited. `MainGameConstruction.Target01` holds the scaffolding at the current week while the pad is uncrewed, and `TryCompleteSiteFromConstruction` refuses an uncrewed pad.

### 1.5 Daily needs (7 colony days, settled on End Week)

| Need | Use | Supply | Unmet |
|---|---|---|---|
| Food | 1 ration / colonist / day | 1000 landing rations, then +70/wk per Solar Greenhouse with a Grower on shift (35 with a Generalist) | −3 morale per hungry day |
| Rest | 1 day off / colonist / week | 12 Command Post seats + 15 per Urban Green Commons | −10 morale, +10 fatigue |
| Water (added 2026-11-30, owner: "Humans probably don't need that much water") | 1 / colonist / **week** (≈ 1/7 a day) | 20 landing tanks; Command Post reclaimer 12/wk; recycled waste 1 per 20 processed (≈ 4/wk for 12, ≈ 6/wk for 18); then refined ice, 2 water per ice, **only ice above one more week of Atmosphere Processor ice**, after the processor already took this week's ice | −24 morale and +10 fatigue for each thirsty colonist that week (a bit worse than a fully hungry week, 21); thirsty colonists can't volunteer |
| Waste | 1 / colonist / day | Command Post 12/day + 5/day per finished Habitat Domes; 40 storage | −2 morale per day over storage for everyone; 2+ weeks over can make one colonist Sick |

No deaths and no one leaves on the shuttle. With needs met the existing satisfaction math is unchanged (12 seats and 12 waste/day cover the landing crew).

### 1.6 Buildings

- `MainGameBuildingId.Greenhouse` → "Solar Greenhouse" (1 week, 10 minerals, no power gate), card `Cards/SolarGreenhouseCard`.
- `MainGameBuildingId.Commons` → "Urban Green Commons" (1 week, 12 minerals, 0 beds), card `Cards/UrbanGreenCommonsCard`.
- Both unlock when the story moves from step 3 to step 4 (beds goal done), so they don't compete with the opening beats.

### 1.7 Player-facing text

Why-not notes use the existing em-dash style. Stats panel (COLONISTS block) gains `NEEDS · Food N (x wk) · Water W (x wk) · Rest a/b · Waste n/40`, `CREW · …`, `Survey Team: …`, `Needs care: …`, and a site verb `Needs crew:`. HUD layout and the HudLayoutVersion 19 hint bar are unchanged.

### 1.8 Water and the Atmosphere Processor

`SettleWater` runs inside `SettleNeeds`, which End Week calls **after** the aquifer harvest and the Atmosphere Processor step, so the processor always takes its full `IceConsumedPerWeek` first, exactly as before. Water is made from stock → Command Post → recycled waste, and only if still short does it refine ice, never dipping below `IceConsumedPerWeek × max(1, processors)` so next week's processor ice is kept too. Aquifer harvest, fog, ghosts, reveal, and processor/aquifer production formulas are unchanged, and there is no operator gate. A side-by-side practice run (with vs without water) gives identical ice, air, and satisfaction each week. Week log: "+N water from M leftover ice.", "Water short — N colonists went thirsty. No spare ice after the Atmosphere Processor.", "Water low — W left, about X weeks." (only when the stock fell and is under one week). Survey why-not: "No volunteers — X is/are thirsty. Free up ice for water first." Needs care shows "(thirsty)".

### 1.9 Early warnings and who is doing what (added 2026-11-30, owner t580u)

`ForecastAlerts()` reads the colony (no changes) and predicts the coming End Week: food (crates + Greenhouse yield), water (tanks + Command Post + recycling + spare ice above 2 weeks of processor ice), rest seats, waste storage and the 2-week sick rule, the shuttle's 6 extra people within 2 weeks, pads waiting for crew (and who is needed), and people by name who are nearly worn out (fatigue ≥ 65 while working), near or under the morale-40 refusal line, hungry, thirsty, or sick.

- **Week log:** End Week adds up to 3 new warnings as `Heads up: …`. The week briefing now ends with up to 2 crew lines (`Crew: Tomas and Lena started the Habitat Domes.`) and up to 2 `Heads up:` lines; before this, the briefing dropped every colonist line.
- **Corner note:** the HUD shows one new warning at a time in the bottom-left note, only when no other note is showing and the briefing is closed.
- **No spam:** each warning (by key: food, water, rest, waste, shuttle, crew:tile, tired, morale, refuse, hungry, thirsty, sick) shows at most once per colony week, unless its severity rises.
- **Visible without scrolling:** the stats panel now starts with `NEEDS …`, `CREW …`, and the top 2 warnings as `! …`, above GUIDE. A `JOBS` block lists who is on which job (`Building Habitat Domes: Tomas, Lena`, `On shift · Atmosphere Processor: Kenji`, `Survey Team: …`, `Resting`, `Sick`, `Idle`). The stats panel no longer jumps to the top on every refresh once the player scrolls down. The banner meters and the HudLayoutVersion 19 hint bar are unchanged (the banner row has room for 2 lines and is already full).
- **Volunteers / refusals:** after the locked `ArmSurveyFromCard` writes its "Survey Team ready" note, `BeginFromCard` puts "X and Y volunteered for the Survey Team." on top of it (`MainGameHUD.PrependNote`). Refusals keep their named reasons. A pad that waits because idle people with the skill have morale under 40 says so: "waiting for 2 free builders; Tomas and Lena refuse (morale under 40)".
- **Map dots:** added in §1.10.

### 1.10 Colonist map dots (added 2026-11-30, owner t581u: "I want the dots to track everything")

[`MainGameColonistDots`](../../Assets/Scripts/MainGame/MainGameColonistDots.cs), created by `MainGameController` next to `MainGameSearchedTiles`. **These are dots, not walking avatars** (avatars and camera look-in are still later).

- One small unlit sphere per roster colonist (12, then 18). No collider (Ignore Raycast layer), no shadows, no lights, no labels. One shared mesh; 8 shared materials (one per state, instancing on).
- Where: `MainGameColony.ColonistDotTile` — Building / Operating → their `JobTile`; Surveying → `MainGameSurveyMission.CurrentTrailTile` (the trail tile on the colony-day clock, same pace as the reveal); Resting → the first finished Habitat Domes, else the Command Post; Idle, SuitingUp, Researching, Sick → the Command Post (there is no lab building). Dots sharing a tile sit on a ring (8 per ring, radius 1.45 + 0.55 per ring) 0.45 above the ground sample.
- Colors (not ? yellow, not snap-disc blue): Idle white, Building orange, Operating teal, SuitingUp/Surveying purple, Researching lime, Resting grey, Sick red.
- Movement: targets refresh 4×/s (real time) and immediately on a new colony week. A changed tile glides from the current spot over about 2 tiles per colony day (capped at 1 colony day), using scaled `Time.deltaTime`: pause freezes dots, 2x/4x speed them up. End Week (week change) snaps every dot to its new job.
- Hidden while `MainGameDroneScan.AwaitingMarkPick` or `ScanMode` is true (read only), and when `MainGameController.IsActive` is false.
- Per frame: at most 18 transform moves. Ground height is sampled once per tile and cached; the cache clears on a new run.
- Limits: dots move tile to tile in a straight line with a small hop, not along roads or terrain. The Survey Team dots follow the painted trail tile by tile; the hidden survey capsules are not used.

## 2. Constants (`MainGameData`)

SurveyTeamSize 2 · FatigueRestThreshold 80 · WorkFatiguePerWeek 15 · IdleFatigueRecoveryPerWeek 10 · RestFatigueRecovery 60 · HungryFatiguePerDay 2 · MissedRestFatigue 10 · CommandPostRestBunks 4 · LandingRations 1000 · RationsPerColonistPerDay 1 · GreenhouseRationsPerWeek 70 · HungryMoraleLossPerDay 3 · CommandPostRestSeats 12 · CommonsRestSeats 15 · MissedRestMoraleLoss 10 · WastePerColonistPerDay 1 · CommandPostWastePerDay 12 · HabitatWastePerDay 5 · WasteStorage 40 · WasteMoraleLossPerDay 2 · WasteSickWeeks 2 · WaterPerColonistPerWeek 1 · LandingWater 20 · CommandPostWaterPerWeek 12 · WastePerRecycledWater 20 · WaterPerIce 2 · ThirstyMoraleLoss 24 · ThirstyFatigue 10.

## 3. Skipped (and why)

- **Water need** — added later on 2026-11-30 (see §1.5 and §1.8). It was first skipped because drinking water could take processor ice; the shipped version only refines ice the processor does not need.
- **Recycler** — no card or model asset exists. Stand-in: each finished Habitat Domes processes 5 waste/day.
- **Greenhouse power gate** — skipped to avoid power-reach interplay.
- **Card descriptions** for Solar Greenhouse / Urban Green Commons assets still read "REQUIRES Atmosphere"; climate gates are ignored in MainGame (`PassesClimateRequirements() => true`), the text was not edited.
- **Operator gate on AP / aquifer production** — intentionally not added.

## 4. Later (not built)

Visible colonist avatars, camera look-in / zoom on a colonist, and roaming agents are future phases. No camera fly was added.

## 5. Tests

27 new NUnit tests in `MainGameColonyTests` (roster, shuttle, volunteer ranking, rations, hunger, single volunteer, no-Engineer refusal, waiting pad, hunger morale, rest overflow, waste sickness, stats lines, card map, plus water: Command Post covers the landing crew with no ice, only ice above the processor reserve is refined, the processor takes its ice first with air unchanged, thirsty colonists can't volunteer, plus alerts: quiet landing, rest-seat, food, waste and shuttle warnings, once-per-week dedupe into `Heads up:` log lines, named refusals, NEEDS/JOBS above the guide, briefing crew news, dot tiles per state). `Tests.csproj` compiles with 0 errors. Run in the Unity Test Runner (EditMode).
