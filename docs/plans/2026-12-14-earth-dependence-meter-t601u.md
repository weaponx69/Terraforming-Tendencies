# Earth Dependence meter (t601u) Implementation Plan

> **For agentic workers:** implement this plan task-by-task, in order. WebGL is out of scope.

**Goal:** HUD meter showing how much the colony still relies on Earth/orbital supply; it shrinks as each Earth-only need gets a local production recipe.

**Architecture:** Pure derived evaluator on `MainGameColony` (no save field). Nine equal-weight needs from PK t601u. HUD banner chip + Details list. Two research stubs clear Electronics and Medicine until the full t607 tree lands.

**Tech Stack:** Unity C#, MainGameColony, MainGameHUD, EditMode tests.

---

### Task 1: Evaluator + research stubs — **done** (`MainGameEarthDependence.cs`, `LocalElectronics` / `LocalMedicine` research nodes)
### Task 2: HUD banner + Details — **done** (banner `EARTH n%` chip; Details `EARTH DEPENDENCE` block in `StatsText`)
### Task 3: EditMode tests — **done** (`MainGameEarthDependenceTests.cs`, 6/6)
### Task 4: Editor Play verify — **done** (Pipeline eval: landing `EARTH 100%`, Details lists `[EARTH]` categories)

**Shrink rules (equal weight, 9 needs):** Air = powered Atmosphere Processor; Water = aquifer reaching ice; Fuel = Sabatier; Food = greenhouse or hydro rack; Materials = Deep-Core mine or Regolith Processor; Spare parts = regolith + Science Lab; Power gear = any finished generator tier; Electronics / Medicine = `Printed Electronics` / `Medical Bay` research (stubs until full t607 tree).
