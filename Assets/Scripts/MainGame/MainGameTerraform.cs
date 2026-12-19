using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Post-contract terraforming chapter (Brian t615s2260), rebuilt on real-life methods by PK item 18 phases 2–7
    /// (Brian t680s2531). Locked prologue steps 0–6 stay as they are. The Atmosphere Processor and Windmills no longer
    /// drive the planet meters; planetary projects, imported volatiles and biology do (see MainGamePlanetWorks.cs).
    /// </summary>
    public sealed partial class MainGameColony
    {
        public bool TerraformChapterActive { get; private set; }
        /// <summary>Index into <see cref="MainGameWorksData.Goals"/>: goals finished so far (22 = living planet).</summary>
        public int TerraformMilestone { get; private set; }
        public float PlanetAtmosphere { get; private set; } = MainGameData.TerraformAtmosphereStart;
        public float PlanetTemperature { get; private set; } = MainGameData.TerraformTemperatureStart;
        public float PlanetWater { get; private set; } = MainGameData.TerraformWaterStart;
        public bool HasOutdoorPlants { get; private set; }
        public int IceHarvestedThisWeek { get; private set; }
        public int AirProducedThisWeek { get; private set; }
        public string LastTerraformNote { get; private set; } = "";

        public bool PlantSafeLineMet => PlanetTemperature + 0.0001f >= 5f && LiquidWaterPossible && PlanetWater + 0.0001f >= 5f;

        public void BeginTerraformChapter()
        {
            if (TerraformChapterActive) return;
            if (MainGameStep < MainGameData.MainGameSteps) return;
            TerraformChapterActive = true;
            if (TerraformMilestone < 0) TerraformMilestone = 0;
            StartPopulationClock();
            EnsureDependenceDeadline();
            AwardLedger("contract", MainGameLedger.ContractPoints);
            LastTerraformNote = $"Year {Year}. Terraforming begins: Mars has {PlanetAtmosphere:0.000} atm of thin CO2 with {PlanetOxygen:0.00}% oxygen at {PlanetTemperature:0}°C. "
                + "Open the Planet Map to found camps and start planetary projects. First goal: warm the planet to −50°C.";
            UpdatePlanetLook();
        }

        public void DebugBeginTerraformChapter()
        {
            if (MainGameStep < MainGameData.MainGameSteps)
                DebugSetProgress(MainGameData.MainGameSteps, Math.Max(Week, 1));
            BeginTerraformChapter();
        }

        public void DebugSetClimate(float atmosphere, float temperature, float water)
        {
            PlanetAtmosphere = Math.Max(0f, atmosphere);
            PlanetTemperature = temperature;
            PlanetWater = Math.Max(0f, water);
            UpdatePlanetLook();
        }

        /// <summary>Horizontal slice / tests: jump the goal ladder and calendar without playing every shift.</summary>
        public void DebugSetTerraformMilestone(int milestone)
        {
            int n = MainGameWorksData.Goals.Length;
            TerraformMilestone = Math.Max(0, Math.Min(milestone, n));
            int skips = Math.Min(TerraformMilestone, n);
            Year = MainGameWorksData.LandingYear + MainGameWorksData.SkipYears * skips;
            SkipsTaken = skips;
            UpdatePlanetLook();
        }

        /// <summary>Horizontal slice: tease the living-planet end state without playing every terraform goal.</summary>
        public void DebugForceLivingPlanetWinState()
        {
            DebugBeginTerraformChapter();
            PlanetAtmosphere = MainGameWorksData.WinAtmosphere;
            PlanetTemperature = MainGameWorksData.WinTemperature;
            PlanetWater = MainGameWorksData.WinWater;
            PlantCover = MainGameWorksData.WinPlantCover;
            PlanetOxygen = MainGameWorksData.BreathableOxygen;
            HasOutdoorPlants = true;
            TerraformMilestone = MainGameWorksData.Goals.Length;
            int n = MainGameWorksData.Goals.Length;
            Year = MainGameWorksData.LandingYear + MainGameWorksData.SkipYears * n;
            SkipsTaken = n;
            LivingPlanetWon = true;
            UpdatePlanetLook();
        }

        internal void ResetTerraformForNewRun()
        {
            TerraformChapterActive = false;
            TerraformMilestone = 0;
            PlanetAtmosphere = MainGameData.TerraformAtmosphereStart;
            PlanetTemperature = MainGameData.TerraformTemperatureStart;
            PlanetWater = MainGameData.TerraformWaterStart;
            HasOutdoorPlants = false;
            IceHarvestedThisWeek = 0;
            AirProducedThisWeek = 0;
            LastTerraformNote = "";
            ResetDependenceContract();
            ResetPlanetForNewRun();
            UpdatePlanetLook();
        }

        void TickTerraform(List<string> log)
        {
            if (!TerraformChapterActive) return;
            var camps = new List<string>();
            var planet = new List<string>();
            whyCometAtm = 0f;
            AdvancePlanetWorks(log);
            TickPlanetCamps(log, camps);
            TickPlanetPhysics(log, planet);
            TickPopulation(log, planet);
            // Clarity pass (t690u): the report says what moved the planet and why, in plain sentences.
            var why = PlanetShiftWhy();
            LastPlanetWhy = why;
            var events = NonMeterParts(planet);
            string whyText = string.Join(" ", why) + (events.Count > 0 ? (why.Count > 0 ? " " : "") + "Also: " + string.Join(", ", events) + "." : "");
            LastCampReport = (camps.Count > 0 ? "Planet camps: " + string.Join("; ", camps) + "." : "")
                + (whyText.Length > 0 ? (camps.Count > 0 ? " " : "") + "What moved the planet: " + whyText : "");
            foreach (var line in why) log?.Add(line);

            SyncClimateToSupplies();
            CheckTerraformMilestones(log);
            UpdatePlanetLook();
        }

        /// <summary>Item 11 heat from Processors and Windmills. Kept only as a report figure; it no longer moves the planet (item 18).</summary>
        float TerraformHeatThisWeek()
        {
            float heat = 0f;
            foreach (var t in Board.Tiles)
            {
                if (t.Broken) continue;
                if (t.Building == MainGameBuildingId.Oxygen && IsPowered(t.Index))
                    heat += MainGameData.TerraformHeatPerProcessor;
                else if (t.Building == MainGameBuildingId.WindTurbine)
                    heat += MainGameData.TerraformHeatPerWindmill;
            }
            return heat;
        }

        /// <summary>
        /// One goal at most per End Shift (each round is one step). A finished goal queues its Upgrade screen and moves the
        /// calendar 12 years (section J). The skip runs after the check, so it never completes a goal by itself.
        /// </summary>
        void CheckTerraformMilestones(List<string> log)
        {
            if (TerraformMilestone < 0 || TerraformMilestone >= MainGameWorksData.Goals.Length) return;
            ShiftsSinceGoal++;
            if (!GoalMet(TerraformMilestone)) return;
            var g = MainGameWorksData.Goals[TerraformMilestone];
            if (ShiftsSinceGoal < MainGameWorksData.MinShiftsPerGoal)
            {
                // Pacing (gaps pass): the colony needs a few shifts to settle after a skip before the next goal counts.
                int wait = MainGameWorksData.MinShiftsPerGoal - ShiftsSinceGoal;
                LastTerraformNote = $"{g.Title} is met. It counts in {(wait) * 7} more days, once the colony has settled after the last skip.";
                return;
            }
            ShiftsSinceGoal = 0;
            TerraformMilestone++;
            AwardLedger("goal:" + g.Key, MainGameLedger.GoalPoints);
            if (g.Key == "living") AwardLedger("win", MainGameLedger.WinPoints);
            log?.Add($"Goal reached: {g.Title}. {g.Narration}");
            ApplyTimeSkip(log);
            string id = "terraform:" + g.Key;
            junctureYears[id] = Year;
            EnqueueUpgradeJuncture(id);
            if (g.Key == "living") LivingPlanetWon = true;
            LastTerraformNote = $"{g.Title}. {g.Narration} {LastSkipNote}";
        }

        public string TerraformObjectiveText()
        {
            if (!TerraformChapterActive)
                return "MainGame complete";
            if (TerraformMilestone >= MainGameWorksData.Goals.Length)
                return $"Mars is a living planet (Year {Year}). Keep playing as long as you like.";
            return GoalProgress(TerraformMilestone);
        }

        public string TerraformMetersLine()
        {
            return $"Year {Year} · Air {PlanetAtmosphere:0.000} atm · O2 {PlanetOxygen:0.00}% · Temp {PlanetTemperature:0.0}°C"
                + $" · Water {PlanetWater:0.0}% · Soil {SoilCleaned:0.0}% · Plants {PlantCover:0.0}% · People {PopulationTotal}";
        }

        public void AppendTerraformGoals(StringBuilder sb)
        {
            if (sb == null) return;
            int n = MainGameWorksData.Goals.Length;
            sb.AppendLine($"TERRAFORMING · Year {Year} · goal {Math.Min(TerraformMilestone + 1, n)} of {n}");
            int from = Math.Max(0, TerraformMilestone - 1);
            int to = Math.Min(n - 1, TerraformMilestone + 3);
            if (from > 0) sb.AppendLine($"[OK] {from} earlier goals");
            for (int i = from; i <= to; i++)
            {
                string mark = TerraformMilestone > i ? "[OK]" : TerraformChapterActive && TerraformMilestone == i ? ">" : "·";
                sb.Append(mark).Append(' ').AppendLine(MainGameWorksData.Goals[i].Title);
            }
            if (to < n - 1)
                sb.Append("· WIN: ").AppendLine(MainGameWorksData.Goals[n - 1].Title
                    + $" — {MainGameWorksData.WinAtmosphere:0.00} atm, breathable {MainGameWorksData.BreathableOxygen:0}% O2, {MainGameWorksData.WinTemperature:0}°C, {MainGameWorksData.WinWater:0}% water, {MainGameWorksData.WinPlantCover:0}% plants, {MainGameWorksData.WinPopulation} people");
        }

        void SyncClimateToSupplies()
        {
            // Colony meters are the source of truth. Supplies is updated when present, but its
            // Acts caps must not shrink these values, so a failure or clamp is ignored.
            try
            {
                var temp = GameDevTV.RTS.Player.Supplies.Temperature;
                var atmos = GameDevTV.RTS.Player.Supplies.Atmosphere;
                var water = GameDevTV.RTS.Player.Supplies.Water;
                var owner = GameDevTV.RTS.Units.Owner.Player1;
                if (temp != null && temp.ContainsKey(owner))
                    GameDevTV.RTS.Player.Supplies.UpdateTemperature(owner, PlanetTemperature);
                if (atmos != null && atmos.ContainsKey(owner))
                    GameDevTV.RTS.Player.Supplies.UpdateAtmosphere(owner, PlanetAtmosphere);
                if (water != null && water.ContainsKey(owner))
                    GameDevTV.RTS.Player.Supplies.UpdateWater(owner, PlanetWater);
            }
            catch (Exception)
            {
                // EditMode tests and scenes without Supplies skip the sync.
            }
        }

        void TrySpawnOutdoorPlants()
        {
            if (!Application.isPlaying) return;
            if (GameObject.Find("Outdoor Plants") != null) return;
            Vector3 home = Vector3.zero;
            var cp = GameObject.Find("Command Post #1");
            if (cp != null) home = cp.transform.position;
            var root = new GameObject("Outdoor Plants");
            root.transform.position = home;
            var offsets = new[]
            {
                new Vector3(3.2f, 0f, 1.4f),
                new Vector3(2.1f, 0f, -2.6f),
                new Vector3(-1.8f, 0f, 3.0f),
                new Vector3(4.0f, 0f, -0.8f),
                new Vector3(-2.8f, 0f, -2.2f)
            };
            for (int n = 0; n < offsets.Length; n++)
            {
                var plant = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                plant.name = "Outdoor Plant";
                plant.transform.SetParent(root.transform, false);
                plant.transform.localPosition = offsets[n] + Vector3.up * 0.35f;
                plant.transform.localScale = new Vector3(0.28f, 0.45f, 0.28f);
                var rend = plant.GetComponent<Renderer>();
                if (rend != null)
                    rend.material.color = new Color(0.22f, 0.62f, 0.18f, 1f);
                var col = plant.GetComponent<Collider>();
                if (col != null) col.enabled = false;
            }
        }
    }
}
