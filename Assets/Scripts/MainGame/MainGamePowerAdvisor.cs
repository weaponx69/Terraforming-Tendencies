using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// "Stay Ahead" advisor (Brian t736u, approved 2026-12-16): works out early when power is heading for trouble and which
    /// fixes the player can use right now. Read-only; the UI card (MainGamePowerAdvisorUI) shows the choices.
    /// Built so Oxygen, Water, Food and Materials forecasts can follow the same pattern.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public sealed class PowerForecast
        {
            public bool Show;
            public int ShortKw;
            public double HoursLeft = -1;
            public string Headline = "";
            public string Detail = "";
            public bool CanDeployKilopower;
            public MainGameBuildingId DropGenerator = MainGameBuildingId.None;
            public int CableTarget = -1;
            public bool CableLink;
            public readonly List<int> ShedTiles = new();
            public int ShedKw;
        }

        public const double PowerAdvisorHours = 48.0;

        /// <summary>Life support the advisor never sheds: the Atmosphere Processor (never switchable), the Ice Aquifers.</summary>
        static bool IsLifeSupport(MainGameBuildingId id) => id == MainGameBuildingId.Oxygen || id == MainGameBuildingId.Aquifer;

        public PowerForecast BuildPowerForecast()
        {
            var f = new PowerForecast();
            if (ContractCancelled) return f;
            EnsurePowerSolved();
            int shortKw = 0;
            foreach (var g in powerGrids)
            {
                if (g.Tiles.Count == 0) continue;
                int supply = g.GeneratorKw;
                int gap = g.WantedKw - supply;
                if (gap > 0) shortKw += gap;
            }
            double hours = ShipBatteryHoursLeft();
            bool batterySoon = hours >= 0 && hours < PowerAdvisorHours && ShipBatteryKwh > 0.0001;
            bool batteryEmpty = ShipBatteryKwh <= 0.0001 && ShipBatteryAlertLevel() == 4;
            if (shortKw <= 0 && !batterySoon && !batteryEmpty) return f;
            f.Show = true;
            f.ShortKw = shortKw;
            f.HoursLeft = hours;
            f.Headline = batteryEmpty ? "POWER FORECAST: the ship battery is empty"
                : shortKw > 0 ? $"POWER FORECAST: short {shortKw} kW" : "POWER FORECAST: battery running down";
            f.Detail = batteryEmpty ? "Buildings on battery power are off until a generator is cabled in."
                : hours >= 0 ? $"At this drain the ship battery runs out in about {HoursLeftText(hours)}."
                : "Some buildings are not getting the power they need.";

            f.CanDeployKilopower = KilopowerInCargo;
            int mats = GetStock(MainGameResourceId.Minerals);
            if (PlacementCost(MainGameBuildingId.Solar) <= mats) f.DropGenerator = MainGameBuildingId.Solar;
            else if (PlacementCost(MainGameBuildingId.WindTurbine) <= mats) f.DropGenerator = MainGameBuildingId.WindTurbine;

            // Cable: a building (or the Starship) still waiting for a source, else a short grid that can link to a grid with spare kW.
            int home = HomeTileIndex();
            if (home >= 0 && NeedsPowerConnection(home) && PlanConnectPower(home, out _, out _)) f.CableTarget = home;
            if (f.CableTarget < 0)
                foreach (var t in Board.Tiles)
                    if (t.Building != MainGameBuildingId.None && MainGameData.Get(t.Building).NeedsPower && NeedsPowerConnection(t.Index)
                        && PlanConnectPower(t.Index, out _, out _)) { f.CableTarget = t.Index; break; }
            if (f.CableTarget < 0)
                foreach (var g in powerGrids)
                {
                    if (g.WantedKw <= g.GeneratorKw && !(g.HasShip && hours >= 0)) continue;
                    foreach (int t in g.Tiles)
                        if (CanLinkGrid(t) && PlanPowerLink(t, -1, out _, out _)) { f.CableTarget = t; f.CableLink = true; break; }
                    if (f.CableTarget >= 0) break;
                }

            // Shed: Low priority first, then Normal, then High; never life support, never the ship rooms.
            var cands = new List<(int tile, int rank, int kw)>();
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || SiteOnTile(t.Index)) continue;
                if (!MainGameData.Get(t.Building).NeedsPower || IsLifeSupport(t.Building)) continue;
                if (!CanRoutePower(t.Index) || PowerSwitchedOff(t.Index)) continue;
                int rank = PowerPriorityOf(t.Index) == MainGamePowerPriority.Low ? 0 : PowerPriorityOf(t.Index) == MainGamePowerPriority.Normal ? 1 : 2;
                cands.Add((t.Index, rank, LoadKwFor(t.Building)));
            }
            cands.Sort((a, b) => a.rank != b.rank ? a.rank.CompareTo(b.rank) : b.kw.CompareTo(a.kw));
            int want = Math.Max(shortKw, 1);
            foreach (var c in cands)
            {
                if (f.ShedKw >= want) break;
                if (c.rank == 2 && f.ShedTiles.Count > 0) break;
                f.ShedTiles.Add(c.tile);
                f.ShedKw += c.kw;
            }
            return f;
        }

        /// <summary>Advisor "Shed non-essential load": switches the forecast's loads off. Returns the note.</summary>
        public string ShedForecastLoads(PowerForecast f)
        {
            if (f == null || f.ShedTiles.Count == 0) return "";
            var names = new List<string>();
            foreach (int t in f.ShedTiles)
            {
                if (!CanRoutePower(t) || PowerSwitchedOff(t)) continue;
                TogglePowerSwitch(t);
                names.Add(BuildingNameOn(t));
            }
            return names.Count == 0 ? "" : $"Switched off {string.Join(", ", names)} ({f.ShedKw} kW). Switch them back on from the Power panel (P).";
        }

    }
}

