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

        public bool PlantSafeLineMet => MainGameRealisticPlanetData.Enabled ? realisticPlanet.CanSeedPlants || PlantsSeeded : PlanetTemperature + 0.0001f >= 5f && LiquidWaterPossible && PlanetWater + 0.0001f >= 5f;

        public void BeginTerraformChapter()
        {
            if (TerraformChapterActive) return;
            if (MainGameStep < MainGameData.MainGameSteps) return;
            TerraformChapterActive = true;
            if (TerraformMilestone < 0) TerraformMilestone = 0;
            StartPopulationClock();
            EnsureDependenceDeadline();
            AwardLedger("contract", MainGameLedger.ContractPoints);
            if (MainGameRealisticPlanetData.Enabled) { MirrorRealisticPlanet(); StartRealisticAgeClock(); }
            LastTerraformNote = MainGameRealisticPlanetData.Enabled ? $"Year {Year}. Terraforming begins: Mars has {MainGameRealisticWorks.Pa(realisticPlanet.Pressure)} of thin CO2 at {PlanetTemperature:0}°C. "
                + "Open the Planet Map to found camps and start planetary projects. First goal: warm Mars to about −30°C with graphene disks made from CO2 in Martian air."
                : $"Year {Year}. Terraforming begins: Mars has {PlanetAtmosphere:0.000} atm of thin CO2 with {PlanetOxygen:0.00}% oxygen at {PlanetTemperature:0}°C. "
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

        /// <summary>Continuous hourly planetary simulation on the real-time clock (no 7-day week chunking).</summary>
        void TickTerraformHour()
        {
            if (!TerraformChapterActive) return;
            const float dtYears = 1f / MainGameWorksData.HoursPerYear;
            AdvanceCalendarYears(dtYears);
            AdvancePlanetWorksYears(dtYears, rtLog);
            SimulatePlanetPhysicsYears(dtYears, rtLog, null, isTimeSkip: false);
            AdvanceCivilizationYears(dtYears, null, rtLog, isTimeSkip: false);
        }

        /// <summary>Continuous daily terraforming settlement: colony ships, aging, warming deadline, milestones, and planet visuals.</summary>
        void TickTerraformDay(List<string> log)
        {
            if (!TerraformChapterActive) return;
            var planet = new List<string>();
            TickPopulationContinuous(1f, log, planet);
            AdvanceColonistAgingYears(1f / MainGameWorksData.DaysPerYear, log);
            CheckWarmingDeadline(log);
            CheckTerraformMilestones(log);
            SyncClimateToSupplies();
            UpdatePlanetLook();
        }

        /// <summary>Legacy weekly settlement for EditMode tests without RealtimeClock (and background camp report).</summary>
        void TickTerraform(List<string> log)
        {
            if (!TerraformChapterActive) return;
            var camps = new List<string>();
            var planet = new List<string>();
            whyCometAtm = 0f;
            if (!RealtimeClock)
            {
                AdvanceCalendarYears(7f / MainGameWorksData.DaysPerYear);
                AdvancePlanetWorks(log);
            }
            TickPlanetCamps(log, camps);
            if (!RealtimeClock)
            {
                TickPlanetPhysics(log, planet);
                TickPopulation(log, planet);
            }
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
        /// Checks whether the current terraforming milestone is met in continuous real time or during a real Time Skip.
        /// No MinShiftsPerGoal week-gating and NO fake post-completion +12-year skip: milestones count immediately
        /// when reached, and players advance multi-year projects using real Time Skips.
        /// </summary>
        void CheckTerraformMilestones(List<string> log)
        {
            CheckAge1CelebratoryMilestones(log);
            if ((MainGameRealisticPlanetData.Enabled ? Breathable : PlanetOxygen >= MainGameWorksData.BreathableOxygen && PlanetAtmosphere >= 0.65f) && !HasSeenCutscene(MilestoneCutsceneFlag.BreathableAir))
                QueueBreathableAirCutscene();
            if (TerraformMilestone < 0 || TerraformMilestone >= MainGameWorksData.Goals.Length) return;
            if (MainGameRealisticPlanetData.Enabled && TerraformMilestone < MainGameWorksData.Goals.Length - 1 && GoalMet(MainGameWorksData.Goals.Length - 1))
                TerraformMilestone = MainGameWorksData.Goals.Length - 1;
            if (!GoalMet(TerraformMilestone)) return;
            var g = MainGameWorksData.Goals[TerraformMilestone];
            ShiftsSinceGoal = 0;
            TerraformMilestone++;
            AwardLedger("goal:" + g.Key, MainGameLedger.GoalPoints);
            if (g.Key == "living") AwardLedger("win", MainGameLedger.WinPoints);
            log?.Add($"Goal reached: {g.Title}. {g.Narration}");
            string id = "terraform:" + g.Key;
            junctureYears[id] = Year;
            EnqueueUpgradeJuncture(id);
            if (g.Key == "living") { LivingPlanetWon = true; RecordChronicle("Victory", "A Living Planet", $"Mars became a living world under {ColonyLegacyTitle}."); }
            QueueTerraformBreakthroughCutscene(g.Key);
            LastTerraformNote = $"Year {Year}: {g.Title}. {g.Narration}";
        }

        public string TerraformObjectiveText()
        {
            if (!TerraformChapterActive)
                return "Prologue complete";
            if (TerraformMilestone >= MainGameWorksData.Goals.Length)
                return $"Mars is a living planet (Year {Year}). Keep playing as long as you like.";
            // Brian 2026-12-20 (t1400u/t1401u): each outpost shows the steps for its own job from PK "How multiple camps fit".
            // Landing Basin (camp 0) keeps the planet goal text unchanged.
            if (ActiveCampIndex > 0)
            {
                string campSteps = CampJobStepsText();
                if (!string.IsNullOrEmpty(campSteps)) return campSteps;
            }
            return GoalProgress(TerraformMilestone);
        }

        /// <summary>Steps for the job of the outpost in view (PK "How multiple camps fit"). Display only: no research lock, goal or balance change.</summary>
        string CampJobStepsText()
        {
            if (ActiveCampIndex <= 0 || ActiveCampIndex >= planetSectors.Count) return "";
            var camp = planetSectors[ActiveCampIndex];
            string P = $"{PlanetAtmosphere:0.000} atm", T = $"{PlanetTemperature:0.0}°C", W = $"{PlanetWater:0.0}%";
            int earth = MainGameEarthDependence.DependencePercent(this);
            string mats = $"{PlanetMaterialsMined:0}/{MainGameWorksData.MiningGoalMaterials:0}";
            string goalNow = TerraformMilestone < MainGameWorksData.Goals.Length ? $" Planet goal now: {MainGameWorksData.Goals[TerraformMilestone].Title}." : "";

            string LockOr(MainGamePlanetProject p, string action)
                => IsProjectResearchUnlocked(p) ? action : ProjectResearchLockReason(p);

            string MiningSteps(string lead)
            {
                string next;
                if (!HasFinishedMaterialsMine() && CountFinished(MainGameBuildingId.RegolithProcessor) == 0)
                    next = "Mine here: play Survey Team to find a Minerals pad and build a Deep-Core Mining Laser on it, or build a Regolith Processor.";
                else if (!MainGameRealisticPlanetData.Enabled && TerraformMilestone >= MainGameWorksData.GoalIndex("polar") + 1 && Built(MainGamePlanetProject.BakeSoilCo2) + Queued(MainGamePlanetProject.BakeSoilCo2) < FoundedMiningCamps(false) * MainGameWorksData.CarbonateBakePerMiningCamp)
                    next = LockOr(MainGamePlanetProject.BakeSoilCo2, "Open the Planet Map and start Bake CO2 from soil & carbonates to thicken the air.");
                else
                    next = "Keep the mines and Regolith Processors powered and crewed, and set this camp's trade route to Landing Basin on the Planet Map.";
                return $"{lead} Materials supplied {mats}; EARTH {earth}% (needs <{MainGameDependenceContractData.BigStructureMaxPercent}%). {next}";
            }

            switch (camp.Def.Specialty)
            {
                case MainGameSectorSpecialty.MineralHighlands:
                    return MiningSteps("Tharsis mining job: supply Materials and iron for factories, vehicles, rails and big projects.");
                case MainGameSectorSpecialty.LowlandBasin:
                {
                    string water;
                    if (Built(MainGamePlanetProject.LowlandLevee) + Built(MainGamePlanetProject.HigherGround) == 0
                        && Queued(MainGamePlanetProject.LowlandLevee) + Queued(MainGamePlanetProject.HigherGround) == 0)
                        water = $"Seas collect here first (water {W}, floods at {MainGameWorksData.FloodWater:0}%): open the Planet Map and build the Lowland levee or Move to higher ground.";
                    else if (WhyCannotStartProjectCore(MainGamePlanetProject.PermafrostDistribution).Length == 0)
                        water = "Open the Planet Map and start Permafrost & water routing.";
                    else if (WhyCannotStartProjectCore(MainGamePlanetProject.SoilTreatment).Length == 0)
                        water = LockOr(MainGamePlanetProject.SoilTreatment, "Open the Planet Map and start Soil perchlorate treatment.");
                    else
                        water = Built(MainGamePlanetProject.LowlandLevee) > 0 ? "The levee protects this camp as the seas rise." : "The camp is safe on higher ground as the seas rise.";
                    return MiningSteps("Hellas mining and lowland job: supply Materials and prepare for the seas.") + " " + water;
                }
                case MainGameSectorSpecialty.PolarIce:
                {
                    int stations = Built(MainGamePlanetProject.PolarRelease);
                    string next;
                    if (WhyCannotStartProjectCore(MainGamePlanetProject.PolarRelease).Length == 0)
                        next = LockOr(MainGamePlanetProject.PolarRelease, $"Open the Planet Map and start Polar CO2 release (up to {MainGameWorksData.PolarStationsPerCamp} stations here).");
                    else if (WhyCannotStartProjectCore(MainGamePlanetProject.PermafrostDistribution).Length == 0)
                        next = "Open the Planet Map and start Permafrost & water routing to melt buried ice.";
                    else
                        next = stations > 0 && PlanetTemperature < MainGameWorksData.PolarReleaseMinTemperature
                            ? $"Release stations ({stations}) need a warmer planet first (now {T})."
                            : "Keep the release stations running, and harvest and ship cap ice to the other camps.";
                    return $"{camp.Def.Name} polar job: release polar CO2 and melt cap ice. Air {P}, {stations} release station{(stations == 1 ? "" : "s")} built. {next}";
                }
                case MainGameSectorSpecialty.WarmEquator:
                {
                    string next;
                    if (CountFinished(MainGameBuildingId.Greenhouse) == 0)
                        next = "Play the Solar Greenhouse card and connect it to power so crops grow.";
                    else if (WhyCannotStartProjectCore(MainGamePlanetProject.EquatorialCables).Length == 0)
                        next = LockOr(MainGamePlanetProject.EquatorialCables, (MainGameRealisticPlanetData.Enabled ? "Optional: start Equatorial superconducting cables on the Planet Map to cut cosmic-ray sickness." : "Open the Planet Map and start Equatorial superconducting cables to shield the atmosphere."));
                    else
                        next = "Keep the greenhouses powered and crewed, and set this camp's trade route on the Planet Map to ship rations to camps that need food.";
                    return $"Equatorial Belt food job: grow crops on the warmest ground and supply rations. Now {T}.{goalNow} {next}";
                }
                default:
                    return "";
            }
        }

        public string TerraformMetersLine()
        {
            EnsurePlanetaryPopulationFloor();
            return $"Year {Year} · {MainGameEraData.EraShortName(CurrentEra)} · Gen {CurrentGeneration} · Air {PlanetAtmosphere:0.000} atm · O2 {(MainGameRealisticPlanetData.Enabled ? MainGameRealisticWorks.Pa(realisticPlanet.S.o2) : PlanetOxygen.ToString("0.00") + "%")} · Temp {PlanetTemperature:0.0}°C"
                + $" · Water {PlanetWater:0.0}% · Soil {SoilCleaned:0.0}% · Plants {PlantCover:0.0}% · Pop {MainGameEraData.FormatPopulation(PlanetaryPopulation)} (Crew {PopulationTotal})"
                + (TerraformChapterActive ? " · " + WarmingDeadlineChip() : "");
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
            if (to < n - 1 && MainGameRealisticPlanetData.Enabled)
                sb.AppendLine("· WIN: A living planet — 10 kPa O2, under 1 kPa CO2, −5°C, 5% water, 70% clean soil, 70% plants, 48 crew");
            else if (to < n - 1)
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
