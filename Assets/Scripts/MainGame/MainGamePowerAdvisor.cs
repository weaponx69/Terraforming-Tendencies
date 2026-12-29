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
            var sum = GetPowerSummary();
            int shortKw = sum.SplitGridShortKw;
            double hours = ShipBatteryHoursLeft();
            bool batterySoon = hours >= 0 && hours < PowerAdvisorHours && ShipBatteryKwh > 0.0001;
            bool batteryEmpty = ShipBatteryKwh <= 0.0001 && ShipBatteryAlertLevel() == 4;
            bool hasUncabled = sum.UnconnectedConsumers.Count > 0;
            bool hasScram = sum.ScrammedReactors.Count > 0;
            if (shortKw <= 0 && !batterySoon && !batteryEmpty && !hasUncabled && !hasScram) return f;

            f.Show = true;
            f.ShortKw = shortKw;
            f.HoursLeft = hours;
            if (batteryEmpty)
            {
                f.Headline = "POWER FORECAST: the ship battery is empty";
                f.Detail = "Buildings on battery power are off until a generator is cabled in.";
            }
            else if (hasScram)
            {
                string rName = BuildingNameOn(sum.ScrammedReactors[0]);
                f.Headline = shortKw > 0
                    ? $"POWER FORECAST: {rName} SCRAMMED (short {shortKw} kW)"
                    : $"POWER FORECAST: {rName} SCRAMMED";
                f.Detail = ScramAwaitingRestart() >= 0
                    ? $"{rName} shut down in the dust storm (0 kW). Choose Restart Reactor to bring it back."
                    : $"{rName} shut down in the dust storm (0 kW). Restart approved; an Engineer is bringing it back.";
            }
            else if (shortKw > 0)
            {
                if (sum.UnconnectedGeneratorKw > 0)
                {
                    f.Headline = $"POWER FORECAST: short {shortKw} kW (+{sum.UnconnectedGeneratorKw} kW idle)";
                    f.Detail = $"Ship grid: {sum.ShipSupplyKw} kW supply / {sum.ShipLoadKw} kW use. Click Apply Best Power Route to cable your idle generator.";
                }
                else
                {
                    f.Headline = sum.ShipShortKw == shortKw
                        ? $"POWER FORECAST: short {shortKw} kW ({sum.ShipSupplyKw}/{sum.ShipLoadKw} kW)"
                        : $"POWER FORECAST: short {shortKw} kW";
                    f.Detail = hours >= 0
                        ? (ShipBatteryKwh <= 0.0001
                            ? $"Ship grid {sum.ShipSupplyKw}/{sum.ShipLoadKw} kW. Ship battery is empty (0 kWh) — grid is in blackout."
                            : $"Ship grid {sum.ShipSupplyKw}/{sum.ShipLoadKw} kW. At this drain the ship battery runs out in about {DrainLeftText(hours)}.")
                        : $"Colony power: {sum.ColonySupplyKw} kW supply / {sum.ColonyLoadKw} kW use.";
                }
            }
            else if (hasUncabled)
            {
                int n = sum.UnconnectedConsumers.Count;
                string firstName = BuildingNameOn(sum.UnconnectedConsumers[0]);
                f.Headline = n == 1
                    ? $"POWER FORECAST: {firstName} not cabled ({sum.UncabledLoadKw} kW)"
                    : $"POWER FORECAST: {n} buildings not cabled ({sum.UncabledLoadKw} kW)";
                f.Detail = sum.ColonyNetKw >= 0
                    ? $"Colony has +{sum.ColonyNetKw} kW spare ({sum.ColonySupplyKw}/{sum.ColonyLoadKw} kW). Click Apply Best Power Route to cable."
                    : $"Colony supply is {sum.ColonySupplyKw} kW vs {sum.ColonyLoadKw} kW total load.";
            }
            else
            {
                f.Headline = "POWER FORECAST: battery running down";
                f.Detail = hours >= 0
                    ? (ShipBatteryKwh <= 0.0001
                        ? "Ship battery is empty (0 kWh) — grid is in blackout."
                        : $"At this drain the ship battery runs out in about {DrainLeftText(hours)}.")
                    : "Some buildings are not getting the power they need.";
            }

            f.CanDeployKilopower = KilopowerInCargo && sum.ColonyShortKw > 0;
            int mats = GetStock(MainGameResourceId.Minerals);
            if (sum.ColonyShortKw > 0)
            {
                if (PlacementCost(MainGameBuildingId.Solar) <= mats) f.DropGenerator = MainGameBuildingId.Solar;
                else if (PlacementCost(MainGameBuildingId.WindTurbine) <= mats) f.DropGenerator = MainGameBuildingId.WindTurbine;
            }

            // Cable priority: (a) idle generator to Ship Grid, (b) Starship / uncabled building, (c) short grid to spare grid.
            int home = HomeTileIndex();
            if (sum.UnconnectedGenerators.Count > 0 && home >= 0)
            {
                foreach (int gen in sum.UnconnectedGenerators)
                    if (PlanPowerLink(gen, home, out _, out _)) { f.CableTarget = gen; f.CableLink = true; break; }
            }
            if (f.CableTarget < 0 && home >= 0 && NeedsPowerConnection(home) && PlanConnectPower(home, out _, out _))
                f.CableTarget = home;
            if (f.CableTarget < 0)
                foreach (int u in sum.UnconnectedConsumers)
                    if (PlanConnectPower(u, out _, out _)) { f.CableTarget = u; f.CableLink = false; break; }
            if (f.CableTarget < 0)
                foreach (var g in powerGrids)
                {
                    if (g.WantedKw <= g.GeneratorKw && !(g.HasShip && hours >= 0)) continue;
                    foreach (int t in g.Tiles)
                        if (CanLinkGrid(t) && PlanPowerLink(t, -1, out _, out _)) { f.CableTarget = t; f.CableLink = true; break; }
                    if (f.CableTarget >= 0) break;
                }

            // Shed: only when total colony generation is truly short (never while idle generators can cover the gap).
            if (sum.ColonyShortKw > 0 || batteryEmpty)
            {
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
                int want = Math.Max(sum.ColonyShortKw, 1);
                foreach (var c in cands)
                {
                    if (f.ShedKw >= want) break;
                    if (c.rank == 2 && f.ShedTiles.Count > 0) break;
                    f.ShedTiles.Add(c.tile);
                    f.ShedKw += c.kw;
                }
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

