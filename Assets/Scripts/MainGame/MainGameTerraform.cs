using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Post-contract terraforming chapter (Brian t615s2260). Locked prologue steps 0–6 stay as they are.
    /// Thin-air and cold colonist complaints were skipped and are not in this build.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public bool TerraformChapterActive { get; private set; }
        /// <summary>0 air, 1 warmth, 2 water, 3 plants, 4 all done.</summary>
        public int TerraformMilestone { get; private set; }
        public float PlanetAtmosphere { get; private set; } = MainGameData.TerraformAtmosphereStart;
        public float PlanetTemperature { get; private set; } = MainGameData.TerraformTemperatureStart;
        public float PlanetWater { get; private set; } = MainGameData.TerraformWaterStart;
        public bool HasOutdoorPlants { get; private set; }
        public int IceHarvestedThisWeek { get; private set; }
        public int AirProducedThisWeek { get; private set; }
        public string LastTerraformNote { get; private set; } = "";

        public bool PlantSafeLineMet =>
            PlanetAtmosphere + 0.0001f >= MainGameData.TerraformAtmosphereGoal
            && PlanetTemperature + 0.0001f >= MainGameData.TerraformPlantTemperature
            && PlanetWater + 0.0001f >= MainGameData.TerraformWaterGoal;

        public void BeginTerraformChapter()
        {
            if (TerraformChapterActive) return;
            if (MainGameStep < MainGameData.MainGameSteps) return;
            TerraformChapterActive = true;
            if (TerraformMilestone < 0) TerraformMilestone = 0;
            LastTerraformNote = "Terraforming begins: raise air pressure to 0.30 atm.";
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
        }

        void TickTerraform(List<string> log)
        {
            if (!TerraformChapterActive) return;

            float airAdd = AirProducedThisWeek * MainGameData.TerraformAtmospherePerAir;
            if (airAdd > 0f)
            {
                PlanetAtmosphere += airAdd;
                log?.Add($"+{airAdd:0.000} atm from the Atmosphere Processor (air pressure {PlanetAtmosphere:0.00} / {MainGameData.TerraformAtmosphereGoal:0.00}).");
            }

            float heat = TerraformHeatThisWeek();
            if (heat > 0f)
            {
                PlanetTemperature += heat;
                log?.Add($"+{heat:0.0}°C from the Atmosphere Processor and Windmills (temperature {PlanetTemperature:0.0}°C / {MainGameData.TerraformTemperatureGoal:0.0}°C).");
            }

            if (PlanetTemperature + 0.0001f >= MainGameData.TerraformTemperatureGoal && IceHarvestedThisWeek > 0)
            {
                float melt = IceHarvestedThisWeek * MainGameData.TerraformWaterPerIce;
                PlanetWater += melt;
                log?.Add($"+{melt:0.00}% liquid water from melted ice ({PlanetWater:0.00} / {MainGameData.TerraformWaterGoal:0.00}%). Ice harvest is unchanged.");
            }

            SyncClimateToSupplies();
            CheckTerraformMilestones(log);
        }

        float TerraformHeatThisWeek()
        {
            float heat = 0f;
            foreach (var t in Board.Tiles)
            {
                if (t.Broken) continue;
                bool busy = false;
                foreach (var s in Board.Sites)
                    if (s.Tile == t.Index) { busy = true; break; }
                if (busy) continue;
                if (t.Building == MainGameBuildingId.Oxygen && IsPowered(t.Index))
                    heat += MainGameData.TerraformHeatPerProcessor;
                else if (t.Building == MainGameBuildingId.WindTurbine)
                    heat += MainGameData.TerraformHeatPerWindmill;
            }
            return heat;
        }

        void CheckTerraformMilestones(List<string> log)
        {
            bool again = true;
            while (again)
            {
                again = false;
                if (TerraformMilestone == 0
                    && PlanetAtmosphere + 0.0001f >= MainGameData.TerraformAtmosphereGoal)
                {
                    TerraformMilestone = 1;
                    EnqueueUpgradeJuncture("terraform:air");
                    string line = MainGameGuidance.TerraformMilestoneNarration("air");
                    LastTerraformNote = line;
                    log?.Add(line);
                    again = true;
                }
                else if (TerraformMilestone == 1
                    && PlanetTemperature + 0.0001f >= MainGameData.TerraformTemperatureGoal)
                {
                    TerraformMilestone = 2;
                    EnqueueUpgradeJuncture("terraform:warmth");
                    string line = MainGameGuidance.TerraformMilestoneNarration("warmth");
                    LastTerraformNote = line;
                    log?.Add(line);
                    again = true;
                }
                else if (TerraformMilestone == 2
                    && PlanetWater + 0.0001f >= MainGameData.TerraformWaterGoal)
                {
                    TerraformMilestone = 3;
                    EnqueueUpgradeJuncture("terraform:water");
                    string line = MainGameGuidance.TerraformMilestoneNarration("water");
                    LastTerraformNote = line;
                    log?.Add(line);
                    again = true;
                }
                else if (TerraformMilestone == 3 && PlantSafeLineMet)
                {
                    TerraformMilestone = 4;
                    HasOutdoorPlants = true;
                    TrySpawnOutdoorPlants();
                    EnqueueUpgradeJuncture("terraform:plants");
                    string line = MainGameGuidance.TerraformMilestoneNarration("plants");
                    LastTerraformNote = line;
                    log?.Add(line);
                }
            }
        }

        public string TerraformObjectiveText()
        {
            if (!TerraformChapterActive)
                return "MainGame complete";
            return TerraformMilestone switch
            {
                0 => $"Raise air pressure to {MainGameData.TerraformAtmosphereGoal:0.00} atm (now {PlanetAtmosphere:0.00}).",
                1 => $"Warm the planet to {MainGameData.TerraformTemperatureGoal:0.0}°C (now {PlanetTemperature:0.0}°C).",
                2 => $"Melt ice into {MainGameData.TerraformWaterGoal:0.#}% liquid water (now {PlanetWater:0.00}%).",
                3 => $"Grow the first outdoor plants (need {MainGameData.TerraformAtmosphereGoal:0.00} atm, {MainGameData.TerraformPlantTemperature:0.0}°C, and {MainGameData.TerraformWaterGoal:0.#}% water).",
                _ => "The first outdoor plants are growing. The terraforming chapter is complete."
            };
        }

        public string TerraformMetersLine()
        {
            return $"Air {PlanetAtmosphere:0.00}/{MainGameData.TerraformAtmosphereGoal:0.00} atm"
                + $" · Temp {PlanetTemperature:0.0}°C/{MainGameData.TerraformTemperatureGoal:0.0}°C"
                + $" · Water {PlanetWater:0.00}/{MainGameData.TerraformWaterGoal:0.#}%";
        }

        public void AppendTerraformGoals(StringBuilder sb)
        {
            if (sb == null) return;
            sb.AppendLine("TERRAFORMING");
            AppendTerraformGoal(sb, 0, $"Air pressure {PlanetAtmosphere:0.00} / {MainGameData.TerraformAtmosphereGoal:0.00} atm");
            AppendTerraformGoal(sb, 1, $"Temperature {PlanetTemperature:0.0}°C / {MainGameData.TerraformTemperatureGoal:0.0}°C");
            AppendTerraformGoal(sb, 2, $"Liquid water {PlanetWater:0.00} / {MainGameData.TerraformWaterGoal:0.#}%");
            string plants = HasOutdoorPlants || TerraformMilestone >= 4
                ? "First outdoor plants"
                : $"First outdoor plants (need {MainGameData.TerraformAtmosphereGoal:0.00} atm, {MainGameData.TerraformPlantTemperature:0.0}°C, {MainGameData.TerraformWaterGoal:0.#}% water)";
            AppendTerraformGoal(sb, 3, plants);
        }

        void AppendTerraformGoal(StringBuilder sb, int milestone, string text)
        {
            string mark = TerraformMilestone > milestone || TerraformMilestone >= 4 ? "[OK]"
                : TerraformChapterActive && TerraformMilestone == milestone ? ">"
                : "·";
            sb.Append(mark).Append(' ').AppendLine(text);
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
