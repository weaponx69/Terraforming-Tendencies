using System;
using System.Collections.Generic;
using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 25 step (a), APPROVED 2026-12-04 (Brian t9u): the Regolith Processor.
    /// Mars's soil is iron-oxide-rich regolith almost everywhere, so a processor works on any empty hex at any camp,
    /// with no deposit to find. A finished processor that is powered and has a Hauler or Generalist on shift makes a
    /// low, steady yield of Materials (plus an iron trickle) each shift. This keeps Materials coming after the
    /// Deep-Core deposit runs dry (PK 24 P1). Numbers are starting values in <see cref="MainGameData"/>.
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>Who can run a Regolith Processor shift.</summary>
        const ColonistTrait RegolithOperator = ColonistTrait.Hauler | ColonistTrait.Generalist;

        /// <summary>Materials the camp's Regolith Processors made in the last End Shift.</summary>
        public int RegolithMaterialsThisWeek { get; private set; }

        /// <summary>Iron the camp's Regolith Processors made in the last End Shift.</summary>
        public int RegolithIronThisWeek { get; private set; }

        /// <summary>Finished, unbroken Regolith Processors at this camp.</summary>
        public int RegolithProcessorCount => CountFinished(MainGameBuildingId.RegolithProcessor);

        void ResetRegolithWeek()
        {
            RegolithMaterialsThisWeek = 0;
            RegolithIronThisWeek = 0;
        }

        void SettleRegolithProcessors(List<string> log)
        {
            double matsF = 0, ironF = 0;
            int mats = 0, iron = 0, dark = 0, idle = 0;
            var regList = lifeHourCacheActive ? lifeHourRegolith : Board.Tiles;
            foreach (var t in regList)
            {
                if (t.Building != MainGameBuildingId.RegolithProcessor || t.Broken) continue;
                if (!IsPowered(t.Index)) { dark++; continue; }
                if (FirstCrew(t.Index, ColonistState.Operating) == null) { idle++; continue; }
                float speed = OperatorSpeedAt(t.Index, RegolithOperator) * BypassOutputFactor(t); // jury-rigged: half
                matsF += MainGameData.RegolithProcessorMaterialsPerWeek * speed;
                ironF += speed * (MainGameData.RegolithProcessorIronPerWeek
                        + (Research != null && Research.IsUnlocked(MainGameResearchId.IronFromRegolith) ? MainGameTechData.IronFromRegolithBonusPerWeek : 0));
            }
            // M83 processing selector: Iron Focus lifts iron and trims Materials; Water from Sulfate trims Materials.
            if (ProcessingMode == MainGameProcessingMode.IronFocus) { ironF *= 1.5; matsF *= 0.75; }
            else if (ProcessingMode == MainGameProcessingMode.WaterFromSulfate) matsF *= 0.75;
            mats = SliceF("rego:m", matsF); // PK item 44: weekly amounts, sliced per hour on the real-time clock
            iron = SliceF("rego:i", ironF);
            if (mats > 0)
            {
                AddStock(MainGameResourceId.Minerals, mats);
                RegolithMaterialsThisWeek += mats;
            }
            if (iron > 0)
            {
                AddStock(MainGameResourceId.Iron, iron);
                RegolithIronThisWeek += iron;
            }
            if (log == null) return;
            if (mats > 0) log.Add($"+{mats} Materials and +{iron} iron from regolith processing.");
            // Wording avoids "unpowered": the shift report reads that word as the Atmosphere Processor.
            if (dark > 0) log.Add(dark == 1 ? "The Regolith Processor had no power, so it made nothing." : $"{dark} Regolith Processors had no power, so they made nothing.");
            if (idle > 0) log.Add(idle == 1
                ? "Regolith Processor idle — no Hauler or Generalist on shift."
                : $"{idle} Regolith Processors idle — no Hauler or Generalist on shift.");
        }

        /// <summary>Stats panel line, only once a processor is finished.</summary>
        public void AppendRegolithSummary(StringBuilder sb)
        {
            int n = RegolithProcessorCount;
            if (sb == null || n == 0) return;
            sb.Append("MATERIALS · ").Append(GetStock(MainGameResourceId.Minerals))
                .Append(" · Regolith Processors ").Append(n)
                .Append(" · +").Append(RegolithMaterialsThisWeek).Append(" in the last 7 days (up to +")
                .Append(n * MainGameData.RegolithProcessorMaterialsPerWeek).Append(')')
                .AppendLine();
        }

        /// <summary>Hand-card hover text: cost and output.</summary>
        public static string RegolithProcessorCardText()
        {
            var info = MainGameData.Get(MainGameBuildingId.RegolithProcessor);
            return $"<b>Regolith Processor</b>\n"
                + $"Costs <b>{MainGameData.RegolithProcessorMineralCost} Materials</b>, {MainGameData.BuildTimeText(MainGameBuildingId.RegolithProcessor)}.\n"
                + $"Makes <b>+{MainGameData.RegolithProcessorMaterialsPerWeek} Materials</b> and +{MainGameData.RegolithProcessorIronPerWeek} iron every 7 days from the iron-rich soil, a little at a time.\n"
                + "Any empty hex at any camp — no deposit needed.\n"
                + "Needs power (dark in a dust storm unless a Windmill is within 2 tiles) and a Hauler or Generalist on shift.";
        }

        /// <summary>Short card-corner badge: what one processor makes a shift.</summary>
        public static string RegolithProcessorBadgeText() =>
            $"+{MainGameColony.PerDay(MainGameData.RegolithProcessorMaterialsPerWeek)} Mat\n+{MainGameColony.PerDay(MainGameData.RegolithProcessorIronPerWeek)} iron\n/day";
    }
}
