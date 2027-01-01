using System;
using System.Collections.Generic;
using System.Text;
using GameDevTV.RTS.Environment;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 25 step (b), APPROVED 2026-12-04 (Brian t9u; step chosen 2026-12-04): Mars has no natural gas to drill,
    /// so Gas deposits and the Gas Well card are gone. CO2 is gathered from the thin air (about 95% CO2) by a CO2 Collector.
    /// The <see cref="MainGameResourceId.Gas"/> enum value stays so old saves keep their numbering.
    /// </summary>
    public static class MainGameMarsResources
    {
        /// <summary>Mars has no gas wells (PK 25). Kept as a field so a later per-planet profile (step d) can switch it.</summary>
        public static bool GasOnPlanet = false;

        /// <summary>True when a deposit type can spawn on this planet.</summary>
        public static bool IsReal(SectorNode.NodeType t) => GasOnPlanet || t != SectorNode.NodeType.Gas;

        /// <summary>A deposit type that is real here: a Gas pick becomes iron-rich regolith/basalt fill.</summary>
        public static SectorNode.NodeType RealType(SectorNode.NodeType t) => IsReal(t) ? t : SectorNode.NodeType.Regolith;

        /// <summary>Gas Wells are refunded at the demolish rate (half when finished, three quarters while building).</summary>
        public static int GasWellRefund(bool finished) =>
            (int)System.Math.Round(MainGameData.MineMineralCost * (finished ? 0.5 : 0.75), System.MidpointRounding.AwayFromZero);

        public static bool IsGasWell(string definition) =>
            !string.IsNullOrEmpty(definition) && definition.IndexOf("Gas Well", System.StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Old saves: drop built Gas Wells and return the Materials refund owed for them.</summary>
        public static int RemoveGasWells(List<MainGameWorldBuildingSave> buildings, out int removed)
        {
            removed = 0;
            if (buildings == null || GasOnPlanet) return 0;
            int refund = 0;
            for (int i = buildings.Count - 1; i >= 0; i--)
            {
                var b = buildings[i];
                if (b == null || !IsGasWell(b.definition)) continue;
                refund += GasWellRefund(b.finished);
                buildings.RemoveAt(i);
                removed++;
            }
            return refund;
        }
    }

    public sealed partial class MainGameColony
    {
        /// <summary>Who can run a CO2 Collector shift (compressor and filter upkeep).</summary>
        const ColonistTrait Co2Operator = ColonistTrait.Engineer | ColonistTrait.Generalist;

        /// <summary>CO2 the camp's collectors gathered in the last End Shift.</summary>
        public int Co2CollectedThisWeek { get; private set; }

        /// <summary>Finished, unbroken CO2 Collectors at this camp.</summary>
        public int Co2CollectorCount => CountFinished(MainGameBuildingId.Co2Collector);

        /// <summary>CO2 one working collector gathers a shift at the camp in view (polar camps add seasonal dry-ice frost).</summary>
        public static int Co2PerCollector(MainGameSectorSpecialty camp) =>
            MainGameData.Co2CollectorPerWeek + (camp == MainGameSectorSpecialty.PolarIce ? MainGameData.Co2CollectorPolarBonus : 0);

        void ResetCo2Week() => Co2CollectedThisWeek = 0;

        void SettleCo2Collectors(List<string> log)
        {
            double gotF = 0;
            int got = 0, dark = 0, idle = 0;
            int each = Co2PerCollector(MainGameCampFlavor.Current);
            var co2List = lifeHourCacheActive ? lifeHourCo2 : Board.Tiles;
            foreach (var t in co2List)
            {
                if (t.Building != MainGameBuildingId.Co2Collector || t.Broken) continue;
                if (!IsPowered(t.Index)) { dark++; continue; }
                if (FirstCrew(t.Index, ColonistState.Operating) == null) { idle++; continue; }
                gotF += each * OperatorSpeedAt(t.Index, Co2Operator) * BypassOutputFactor(t); // jury-rigged: half
            }
            got = SliceF("co2", gotF); // PK item 44: sliced per hour on the real-time clock
            if (got > 0)
            {
                AddStock(MainGameResourceId.Co2, got);
                Co2CollectedThisWeek += got;
            }
            if (log == null) return;
            if (got > 0) log.Add($"+{got} CO2 collected from the air.");
            // Wording avoids "unpowered": the shift report reads that word as the Atmosphere Processor.
            if (dark > 0) log.Add(dark == 1 ? "The CO2 Collector had no power, so it gathered nothing." : $"{dark} CO2 Collectors had no power, so they gathered nothing.");
            if (idle > 0) log.Add(idle == 1
                ? "CO2 Collector idle — no Engineer or Generalist on shift."
                : $"{idle} CO2 Collectors idle — no Engineer or Generalist on shift.");
        }

        /// <summary>Stats panel line once a collector is finished or CO2 is on hand.</summary>
        public void AppendCo2Summary(StringBuilder sb)
        {
            int n = Co2CollectorCount;
            if (sb == null || (n == 0 && GetStock(MainGameResourceId.Co2) <= 0)) return;
            sb.Append("CO2 · ").Append(GetStock(MainGameResourceId.Co2))
                .Append(" · Collectors ").Append(n)
                .Append(" · +").Append(Co2CollectedThisWeek).Append(" in the last 7 days (up to +")
                .Append(n * Co2PerCollector(MainGameCampFlavor.Current)).Append(") · feeds the Sabatier plant")
                .AppendLine();
        }

        /// <summary>Hand-card hover text: cost and output.</summary>
        public static string Co2CollectorCardText()
        {
            var info = MainGameData.Get(MainGameBuildingId.Co2Collector);
            return $"<b>CO2 Collector</b>\n"
                + $"Costs <b>{MainGameData.Co2CollectorMineralCost} Materials</b>, {MainGameData.BuildTimeText(MainGameBuildingId.Co2Collector)}.\n"
                + $"Gathers <b>+{MainGameData.Co2CollectorPerWeek} CO2</b> every 7 days from Mars's thin air (+{MainGameData.Co2CollectorPolarBonus} more at a polar camp).\n"
                + "Any empty hex at any camp — no deposit needed. Mars has no gas wells.\n"
                + "Needs power (dark in a dust storm unless a Windmill is within 2 tiles) and an Engineer or Generalist on shift.\n"
                + $"Feeds the Sabatier Plant ({MainGameData.SabatierCo2PerWeek} CO2 every 7 days). Unlocked with it by Sabatier Fuel research.";
        }

        /// <summary>Short card-corner badge: what one collector gathers a shift.</summary>
        public static string Co2CollectorBadgeText() => $"+{MainGameColony.PerDay(MainGameData.Co2CollectorPerWeek)} CO2\n/day";
    }
}
