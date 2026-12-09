using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Prologue step 4 storm power (Brian t294u, after a week-11 contract was cancelled at 4 Materials with +12 Materials of mine
    /// income still to land that week and an unused Kilopower sitting 12 hexes away).
    /// When the second Ice Aquifer is done and the Atmosphere Processor has no storm-proof power, the contract is judged on every
    /// way the player still has to fix it, not just a Solar Array they can afford this instant: a Solar Array or Windmill on a
    /// tile placement would accept, the Kilopower taken down and set beside the processor, or a cable run from an existing
    /// generator, each paid for out of Materials in hand plus this week's pending mine income. With none of them open the player
    /// gets a warning and the contract is cancelled only at the end of the following week.
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>End-of-week checks left before the contract is cancelled for missing storm power; -1 when no warning is running.</summary>
        public int StormPowerGraceLeft { get; private set; } = -1;

        /// <summary>Set by EndWeek around the end-of-week story check, so the grace period counts whole weeks.</summary>
        bool stormGraceEndOfWeekPass;

        public const string StormPowerCancelMessage =
            "The corporation cancelled the contract. The Atmosphere Processor still had no storm power after the warning: "
            + "no Solar Array or Windmill beside it, no Kilopower moved next to it, and no cable run from a generator.";

        /// <summary>What the player can still do about the processor's storm power, with the Materials each needs.</summary>
        public readonly struct StormPowerOptions
        {
            public readonly int Have;
            public readonly int Income;
            public readonly bool PadFree;
            public readonly int CheapestPadCost;
            public readonly bool PlacePad;
            public readonly bool MoveKilopower;
            public readonly bool Cable;
            public readonly int CableCost;

            public StormPowerOptions(int have, int income, bool padFree, int cheapestPadCost, bool placePad,
                bool moveKilopower, bool cable, int cableCost)
            {
                Have = have;
                Income = income;
                PadFree = padFree;
                CheapestPadCost = cheapestPadCost;
                PlacePad = placePad;
                MoveKilopower = moveKilopower;
                Cable = cable;
                CableCost = cableCost;
            }

            public int Available => Have + Income;
            public bool Any => PlacePad || MoveKilopower || Cable;
        }

        // ── Pad, money, options ─────────────────────────────────────────────

        /// <summary>
        /// An empty hex a Solar Array or Windmill could go on beside the Atmosphere Processor. Uses the same rules as placement
        /// (taken, cable route, unsurveyed pad, Starship hull, reach), ignoring only the Materials and the unlock.
        /// </summary>
        public bool HasStormPowerPad()
        {
            if (!TryGetOxygenProcessorTile(out int oxygenTile)) return false;
            int reach = PowerReach();
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                if (i == oxygenTile || Dist(i, oxygenTile) > reach) continue;
                if (PreviewCore(i, MainGameBuildingId.Solar, true, true, false, out _)
                    || PreviewCore(i, MainGameBuildingId.WindTurbine, true, true, false, out _))
                    return true;
            }
            return false;
        }

        /// <summary>Materials from Deep-Core Mining Lasers that will land at this week's end, if the crew is working.</summary>
        public int PendingMineralIncome()
        {
            if (!ColonistsWorking) return 0;
            int sources = 0;
            foreach (var (type, take) in mineSources)
                if (type == MainGameResourceId.Minerals && take != null) sources++;
            if (sources == 0 && MainGameMineExtractor.AnyCompletedMaterialsMineBuilding()) sources = 1;
            return sources * MineHarvestFor();
        }

        /// <summary>True when Materials in hand plus this week's mine income buy a Solar Array or Windmill.</summary>
        public bool CanAffordStormPowerOption(out MainGameBuildingId cheapest)
        {
            cheapest = MainGameBuildingId.None;
            int minerals = GetStock(MainGameResourceId.Minerals) + PendingMineralIncome();
            int solarCost = MainGameData.MineralCost(MainGameBuildingId.Solar);
            int windCost = MainGameData.MineralCost(MainGameBuildingId.WindTurbine);
            if (minerals >= solarCost && (minerals < windCost || solarCost <= windCost))
            {
                cheapest = MainGameBuildingId.Solar;
                return true;
            }
            if (minerals >= windCost)
            {
                cheapest = MainGameBuildingId.WindTurbine;
                return true;
            }
            return false;
        }

        /// <summary>Player may finish step 4 and enter the storm chapter: powered now, or still able to fix it.</summary>
        public bool ReadyForStormChapter()
        {
            if (PowerBesideOxygen()) return true;
            return StormPowerForecast().Any;
        }

        /// <summary>A legal tile beside the processor for the Kilopower, if the one the player owns were taken down and re-sited.</summary>
        public bool CanMoveKilopowerBesideProcessor(out int tile)
        {
            tile = -1;
            if (!TryGetOxygenProcessorTile(out int oxygenTile)) return false;
            if (!(KilopowerInCargo || CountFinished(MainGameBuildingId.Kilopower) > 0 || SiteFor(MainGameBuildingId.Kilopower)))
                return false;
            int reach = PowerReach();
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                if (i == oxygenTile || Dist(i, oxygenTile) > reach) continue;
                if (!PreviewCore(i, MainGameBuildingId.Kilopower, true, true, true, out _)) continue;
                tile = i;
                return true;
            }
            return false;
        }

        bool AnyStormProofGenerator()
        {
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken || SiteOnTile(t.Index)) continue;
                if (t.Building == MainGameBuildingId.Solar) continue;
                if (IsGeneratorNow(t)) return true;
            }
            return false;
        }

        /// <summary>A cable run from an existing storm-proof generator to the processor that the player can pay for.</summary>
        bool CanCableProcessor(int budget, out int cost)
        {
            cost = 0;
            if (!TryGetOxygenProcessorTile(out int oxygenTile)) return false;
            if (cableJob != null && cableJob.Target == oxygenTile) return true; // already being laid
            if (!AnyStormProofGenerator()) return false;
            if (!PlanConnectPower(oxygenTile, out var plan, out _)) return false;
            cost = plan.Cost;
            return cost <= budget;
        }

        StormPowerOptions stormForecast;
        long stormForecastKey = long.MinValue;
        object stormForecastFns;

        /// <summary>Everything the player can still do to power the processor, cached until the board or the Materials change.</summary>
        public StormPowerOptions StormPowerForecast()
        {
            long key = StormForecastKey();
            object fns = (object)_dist ?? this;
            if (key == stormForecastKey && ReferenceEquals(fns, stormForecastFns) && StormForecastHooksSame())
                return stormForecast;

            int have = GetStock(MainGameResourceId.Minerals);
            int income = PendingMineralIncome();
            int solar = MainGameData.MineralCost(MainGameBuildingId.Solar);
            int wind = MainGameData.MineralCost(MainGameBuildingId.WindTurbine);
            int cheapest = Math.Min(solar, wind);
            bool pad = HasStormPowerPad();
            bool place = pad && have + income >= cheapest;
            bool move = CanMoveKilopowerBesideProcessor(out _);
            bool cable = CanCableProcessor(have + income, out int cableCost);
            stormForecast = new StormPowerOptions(have, income, pad, cheapest, place, move, cable, cableCost);
            stormForecastKey = key;
            stormForecastFns = fns;
            stormForecastHooks = (HullBlocked, NeighborTilesFn);
            return stormForecast;
        }

        (Func<int, bool>, Func<int, List<int>>) stormForecastHooks;

        bool StormForecastHooksSame() =>
            ReferenceEquals(stormForecastHooks.Item1, HullBlocked) && ReferenceEquals(stormForecastHooks.Item2, NeighborTilesFn);

        long StormForecastKey()
        {
            unchecked
            {
                long h = 17;
                h = h * 31 + Week;
                h = h * 31 + GetStock(MainGameResourceId.Minerals);
                h = h * 31 + (ColonistsWorking ? 1 : 0);
                h = h * 31 + (KilopowerInCargo ? 1 : 0);
                h = h * 31 + (cableJob != null ? 1 + cableJob.Target : 0);
                h = h * 31 + mineSources.Count;
                h = h * 31 + DeepCoreUpgradeTier;
                h = h * 31 + PowerReach();
                h = h * 31 + Board.Tiles.Count;
                foreach (var t in Board.Tiles)
                {
                    h = h * 31 + (int)t.Building;
                    h = h * 31 + (t.Broken ? 1 : 0) + (t.Revealed ? 2 : 0) + (t.DepositLeft > 0 ? 4 : 0) + (t.ScramLeft > 0 ? 8 : 0);
                    h = h * 31 + (int)t.Feature;
                }
                foreach (var s in Board.Sites) h = h * 31 + s.Tile * 7 + (int)s.Id;
                return h;
            }
        }

        // ── Grace period ────────────────────────────────────────────────────

        /// <summary>
        /// Step 4, second drill done, processor unpowered. If any fix is still open nothing happens (the player stays on this step).
        /// Otherwise the first call warns, and the contract is cancelled at the second end-of-week check after the warning.
        /// </summary>
        void RunStormPowerGrace(List<string> log)
        {
            if (ReadyForStormChapter())
            {
                StormPowerGraceLeft = -1;
                return;
            }
            if (StormPowerGraceLeft < 0)
            {
                StormPowerGraceLeft = 2;
                log?.Add(StormPowerWarning());
            }
            if (!stormGraceEndOfWeekPass) return;
            StormPowerGraceLeft--;
            if (StormPowerGraceLeft <= 0)
                CancelContract(StormPowerCancelMessage);
        }

        public static string StormPowerOptionsLine() =>
            $"Place a Solar Array ({MainGameData.MineralCost(MainGameBuildingId.Solar)}) or Windmill ({MainGameData.MineralCost(MainGameBuildingId.WindTurbine)}) "
            + "within 2 hexes of the Atmosphere Processor, or move the Kilopower beside it (take it down to pack it), or run a cable from a generator (Connect Power).";

        string StormPowerShortfall(in StormPowerOptions o)
        {
            var parts = new List<string>();
            if (!o.PadFree) parts.Add("no free tile within 2 hexes of the processor");
            else if (!o.PlacePad) parts.Add($"{o.CheapestPadCost} materials needed for a Solar Array (have {o.Have}{(o.Income > 0 ? $", +{o.Income} due from the mine" : "")})");
            if (!o.MoveKilopower) parts.Add("no legal tile to move the Kilopower to");
            if (!o.Cable) parts.Add("no cable run you can afford");
            return string.Join("; ", parts);
        }

        public string StormPowerWarning()
        {
            int left = Math.Max(1, StormPowerGraceLeft < 0 ? 2 : StormPowerGraceLeft);
            return $"WARNING: the Atmosphere Processor has no storm power and every fix is closed ({StormPowerShortfall(StormPowerForecast())}). "
                + $"{left} week{(left == 1 ? "" : "s")} left before the corporation cancels the contract. {StormPowerOptionsLine()}";
        }

        string StormPowerObjective(out MainGameBuildingId suggestBuild)
        {
            suggestBuild = MainGameBuildingId.None;
            var o = StormPowerForecast();
            if (!o.Any)
            {
                int left = Math.Max(1, StormPowerGraceLeft < 0 ? 2 : StormPowerGraceLeft);
                return $"CONTRACT AT RISK — no storm power for the Atmosphere Processor, {left} week{(left == 1 ? "" : "s")} left. {StormPowerOptionsLine()} ({StormPowerShortfall(o)}.)";
            }
            if (o.PlacePad && CanAffordStormPowerOption(out var cheapest))
                suggestBuild = cheapest;
            string money = o.Income > 0 ? $"{o.Have} materials, +{o.Income} due from the mine" : $"{o.Have} materials";
            return "Second drill online. Give the Atmosphere Processor storm power. " + StormPowerOptionsLine() + $" ({money}.)";
        }

        // ── Save ────────────────────────────────────────────────────────────

        void CaptureStormPower(MainGameColonySnapshot s) => s.stormPowerGraceLeft = StormPowerGraceLeft;

        void ApplyStormPower(MainGameColonySnapshot s) => StormPowerGraceLeft = s != null ? s.stormPowerGraceLeft : -1;
    }
}
