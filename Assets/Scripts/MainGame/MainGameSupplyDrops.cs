using System;
using System.Collections.Generic;
using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK Phase 2 orbital supply drops (Brian t638u, 2026-12-15: "Let's start with the deliveries"). Piece 1 of gradual independence:
    /// a cargo drop from Earth lands on a schedule and brings cargo for every need still marked EARTH on the Earth Dependence meter.
    /// STARTING VALUES (2026-12-15), awaiting Brian's review. Tune them here; nothing else hard-codes them.
    /// Not built yet (later pieces): the colony using this stock, running short, rising drop costs.
    /// </summary>
    public static class MainGameSupplyDropData
    {
        /// <summary>A drop lands every this many weeks.</summary>
        public const int IntervalWeeks = 4;

        /// <summary>Colony week of the first drop after landing.</summary>
        public const int FirstDropWeek = 4;

        /// <summary>The Starship hold starts with this many drops' worth of cargo (the crew's onboard reserve of Earth goods).</summary>
        public const int StartingStockDrops = 1;

        /// <summary>Cargo name per need (same order as <see cref="MainGameEarthDependence.AllNeeds"/>).</summary>
        public static string CargoName(EarthSupplyNeed need) => need switch
        {
            EarthSupplyNeed.Air => "oxygen canisters",
            EarthSupplyNeed.Water => "water tanks",
            EarthSupplyNeed.Fuel => "methane tanks",
            EarthSupplyNeed.Food => "food crates",
            EarthSupplyNeed.Materials => "alloy beams",
            EarthSupplyNeed.SpareParts => "spare parts",
            EarthSupplyNeed.PowerGear => "power gear kits",
            EarthSupplyNeed.Electronics => "electronics boards",
            EarthSupplyNeed.Medicine => "medical kits",
            _ => need.ToString()
        };

        /// <summary>Units of each cargo in one drop, sent only while that need is still marked EARTH.</summary>
        public static int PerDrop(EarthSupplyNeed need) => need switch
        {
            EarthSupplyNeed.Air => 6,
            EarthSupplyNeed.Water => 6,
            EarthSupplyNeed.Fuel => 4,
            EarthSupplyNeed.Food => 8,
            EarthSupplyNeed.Materials => 10,
            EarthSupplyNeed.SpareParts => 4,
            EarthSupplyNeed.PowerGear => 2,
            EarthSupplyNeed.Electronics => 3,
            EarthSupplyNeed.Medicine => 3,
            _ => 0
        };
    }

    public sealed partial class MainGameColony
    {
        readonly int[] earthCargo = new int[MainGameEarthDependence.NeedCount];
        readonly int[] lastDropCargo = new int[MainGameEarthDependence.NeedCount];

        /// <summary>Colony week the next supply drop lands.</summary>
        public int NextSupplyDropWeek { get; private set; } = MainGameSupplyDropData.FirstDropWeek;

        /// <summary>Colony week the last supply drop landed; -1 before the first one.</summary>
        public int LastSupplyDropWeek { get; private set; } = -1;

        public int SupplyDropsLanded { get; private set; }

        /// <summary>Earth cargo in stock for this need.</summary>
        public int EarthCargo(EarthSupplyNeed need) => earthCargo[(int)need];

        /// <summary>Units of this need's cargo in the last drop (0 = not shipped).</summary>
        public int LastDropCargo(EarthSupplyNeed need) => lastDropCargo[(int)need];

        public int SupplyDropWeeksLeft => Math.Max(0, NextSupplyDropWeek - Week);

        void ResetSupplyDrops()
        {
            for (int i = 0; i < earthCargo.Length; i++)
            {
                var need = MainGameEarthDependence.AllNeeds[i];
                earthCargo[i] = MainGameSupplyDropData.PerDrop(need) * MainGameSupplyDropData.StartingStockDrops;
                lastDropCargo[i] = 0;
            }
            NextSupplyDropWeek = MainGameSupplyDropData.FirstDropWeek;
            LastSupplyDropWeek = -1;
            SupplyDropsLanded = 0;
            ResetSupplyPod(); // PK item 49
        }

        /// <summary>End of week, before Week++ (same timing as the shuttle): land the drop due this week.</summary>
        void LandSupplyDrop(List<string> log)
        {
            if (ContractCancelled || EarthDropsPhasedOut || NextSupplyDropWeek < 0 || Week + 1 < NextSupplyDropWeek) return;
            var sent = new StringBuilder();
            var local = new StringBuilder();
            // PK item 49: nothing is credited on touchdown; the cargo is packed into crates the crew carries in.
            var crates = new List<MainGameSupplyCrate>();
            for (int i = 0; i < earthCargo.Length; i++)
            {
                var need = MainGameEarthDependence.AllNeeds[i];
                int n = MainGameEarthDependence.StillNeedsEarth(this, need) ? MainGameSupplyDropData.PerDrop(need) : 0;
                // Slice 1: corporate drops taper after Independence (50%), further once the Hellas Regolith Machine is online (25%).
                int taper = CorporateDropPercent;
                if (n > 0 && taper < 100) n = Math.Max(1, (int)Math.Round(n * taper / 100.0, MidpointRounding.AwayFromZero));
                lastDropCargo[i] = n;
                if (n > 0)
                {
                    PackCrates(crates, SupplyCrateKind.EarthCargo, i, n, MainGameSupplyPodData.CrateUnits);
                    if (sent.Length > 0) sent.Append(", ");
                    sent.Append(n).Append(' ').Append(MainGameSupplyDropData.CargoName(need));
                }
                else
                {
                    if (local.Length > 0) local.Append(", ");
                    local.Append(MainGameEarthDependence.Label(need));
                }
            }
            var focus = NextManifestFocus;
            LandSupplyPod(crates, log);
            LastSupplyDropWeek = Week + 1;
            SupplyDropsLanded++;
            NextSupplyDropWeek = LastSupplyDropWeek + MainGameSupplyDropData.IntervalWeeks;
            string line = sent.Length > 0
                ? $"SUPPLY DROP from Earth landed beside the Starship: {sent}."
                : "SUPPLY DROP from Earth landed beside the Starship, empty: every need is made on Mars now.";
            if (local.Length > 0 && sent.Length > 0) line += $" Not shipped, made here now: {local}.";
            if (focus != SupplyManifestFocus.Balanced) line += $" Manifest focus: {MainGameSupplyPodData.FocusName(focus)}.";
            if (CorporateDropPercent < 100) line += " " + CorporateDropTaperNote();
            line += SupplyPodCratesTotal > 0
                ? $" {SupplyPodCratesTotal} crates wait in the cargo pod: idle crew will suit up and haul them to the Starship (click the pod to see them)."
                : " The pod is empty: click it to salvage the shell.";
            line += $" Next drop in about {WeeksAsDays(MainGameSupplyDropData.IntervalWeeks)}.";
            log?.Add(line);
        }

        /// <summary>Banner "Coming up" part.</summary>
        public string SupplyDropComingChip()
        {
            if (ContractCancelled) return "";
            if (EarthDropsPhasedOut) return $"Self-sufficient (Earth drops ended Yr {EarthDropsPhasedOutYear})";
            string pod = SupplyPodChip(); // PK item 49
            if (LastSupplyDropWeek >= 0 && LastSupplyDropWeek == Week) return string.IsNullOrEmpty(pod) ? "Supply drop landed" : pod;
            string next = $"Supply drop in {SpanText(HoursUntilWeekMark(NextSupplyDropWeek))}";
            return string.IsNullOrEmpty(pod) ? next : next + " · " + pod;
        }

        /// <summary>Details panel block: next drop, last drop's contents, what is left in stock.</summary>
        public string SupplyDropDetail()
        {
            var sb = new StringBuilder();
            if (EarthDropsPhasedOut)
            {
                sb.AppendLine($"EARTH CARGO · Phased out in Year {EarthDropsPhasedOutYear} — Mars is self-sufficient.");
                return sb.ToString();
            }
            int w = SupplyDropWeeksLeft;
            sb.Append("EARTH CARGO · next supply drop in ").Append(SpanText(HoursUntilWeekMark(NextSupplyDropWeek)));
            sb.AppendLine();
            if (LastSupplyDropWeek < 0)
                sb.AppendLine("No drop yet. The Starship hold carried the first cargo.");
            else
            {
                sb.Append("Last drop on day ").Append(LastSupplyDropWeek * 7).Append(": ");
                bool any = false;
                for (int i = 0; i < lastDropCargo.Length; i++)
                {
                    if (lastDropCargo[i] <= 0) continue;
                    if (any) sb.Append(", ");
                    sb.Append(lastDropCargo[i]).Append(' ').Append(MainGameSupplyDropData.CargoName(MainGameEarthDependence.AllNeeds[i]));
                    any = true;
                }
                if (!any) sb.Append("empty");
                sb.AppendLine();
            }
            // PK item 49: the landed pod and the next drop's manifest focus.
            if (SupplyPodActive)
            {
                sb.Append("Cargo pod: ").Append(SupplyPodCratesDelivered).Append('/').Append(SupplyPodCratesTotal)
                  .Append(" crates delivered · ").Append(SupplyPodStatus());
                sb.AppendLine();
            }
            sb.Append("Next drop manifest: ").Append(MainGameSupplyPodData.FocusName(NextManifestFocus));
            sb.AppendLine();
            sb.Append(CorporateDropTaperNote()); // Slice 1
            sb.AppendLine();
            sb.Append("In stock:");
            for (int i = 0; i < earthCargo.Length; i++)
            {
                sb.AppendLine();
                sb.Append("  ").Append(MainGameSupplyDropData.CargoName(MainGameEarthDependence.AllNeeds[i])).Append(' ').Append(earthCargo[i]);
            }
            return sb.ToString();
        }

        // ── Save ────────────────────────────────────────────────────────────

        void CaptureSupplyDrops(MainGameColonySnapshot s)
        {
            s.supplyDropsSaved = true;
            s.nextSupplyDropWeek = NextSupplyDropWeek;
            s.lastSupplyDropWeek = LastSupplyDropWeek;
            s.supplyDropsLanded = SupplyDropsLanded;
            s.earthCargo = (int[])earthCargo.Clone();
            s.lastDropCargo = (int[])lastDropCargo.Clone();
            CaptureSupplyPod(s); // PK item 49
        }

        /// <summary>Call after Week is restored. Saves from before the drops get the starting hold and the next drop one interval out.</summary>
        void ApplySupplyDrops(MainGameColonySnapshot s)
        {
            ResetSupplyDrops();
            if (s == null || !s.supplyDropsSaved)
            {
                NextSupplyDropWeek = Week + MainGameSupplyDropData.IntervalWeeks;
                return;
            }
            ApplySupplyPod(s); // PK item 49 (older saves: no pod, Balanced manifest)
            NextSupplyDropWeek = s.nextSupplyDropWeek;
            LastSupplyDropWeek = s.lastSupplyDropWeek;
            SupplyDropsLanded = s.supplyDropsLanded;
            for (int i = 0; i < earthCargo.Length; i++)
            {
                earthCargo[i] = s.earthCargo != null && i < s.earthCargo.Length ? s.earthCargo[i] : 0;
                lastDropCargo[i] = s.lastDropCargo != null && i < s.lastDropCargo.Length ? s.lastDropCargo[i] : 0;
            }
        }

        /// <summary>Playtest/tests only: bring the next drop to this week's end without playing every shift.</summary>
        public void DebugSetNextSupplyDropWeek(int week) => NextSupplyDropWeek = week;
    }
}
