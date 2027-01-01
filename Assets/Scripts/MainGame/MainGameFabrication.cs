using System;
using System.Collections.Generic;
using GameDevTV.RTS.UI;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>What a Workshop or Foundry print order is producing.</summary>
    public enum PrintOrderKind
    {
        Building = 0,
        Vehicle = 1,
        BurialParts = 2,
        TunnelLinings = 3,
        BermBlocks = 4,
        PileFoundation = 5,
        HeavyExcavator = 6,
        Retrofit = 7
    }

    /// <summary>Local 3D-printing material tier (approved 2026-12-31).</summary>
    public enum FabricationTier
    {
        Tier1RegolithPolymer = 1, // Age I: sintered regolith, basalt fiber, polyethylene (Workshop & Foundry)
        Tier2Iron = 2,            // Age II: printed Martian iron (Foundry)
        Tier3Steel = 3,           // Age III: printed steel & glass (Foundry + SteelAndGlass research)
        Tier4CarbonComposite = 4  // Age IV: carbon composites from CO2 electrolysis (Foundry upgrade)
    }

    /// <summary>One queued or active 3D-printing order at a Workshop or Foundry.</summary>
    [Serializable]
    public class MainGamePrintOrderSave
    {
        public string orderId = "";
        public int kind;
        public int sectorIndex;
        public int targetTile = -1;
        public int buildingId;
        public int vehicleId;
        public string civilJobId = "";
        public string label = "";
        public int materialsPaid;
        public int ironPaid;
        public int tier = (int)FabricationTier.Tier1RegolithPolymer;
        public float hoursDone;
        public float hoursTotal = 72f;
        public int methaneNeeded;
        public int methanePaid;
        public int co2Needed;
        public int co2Paid;
        public bool dryMineralOnly;
        public bool requiresMethane;
        public bool completed;
        public string pausedReason = "";

        public PrintOrderKind Kind => (PrintOrderKind)kind;
        public FabricationTier Tier => (FabricationTier)Mathf.Clamp(tier, 1, 4);
        public float Progress => hoursTotal <= 0.01f ? 1f : Mathf.Clamp01(hoursDone / hoursTotal);
    }

    /// <summary>
    /// Local 3D-Printing Workshop & Foundry (APPROVED by Brian Perry 2026-12-31).
    /// - Workshop: Age I indoor Starship bay (Cargo Bay L-3, index 12), 12 Materials, 32 crew-hours, 1 Engineer/Generalist, 5 kW printing / 0.5 kW standby.
    ///   Moves into the permanent Colony Command Center when the Starship retires at 50 years.
    /// - Foundry: Age II outdoor building (MainGameBuildingId.Foundry, IndustryTerraforming pad), 20 Materials + 4 Iron, 48 crew-hours + 48 h furnace burn-in,
    ///   2 crew (1 Engineer/Generalist + 1 Hauler/Generalist), 5 kW Tier 1 / 15 kW Tier 2-3 / 1 kW standby.
    /// - Mandatory local printing once the first Workshop completes; real uncompressed print times; feedstock draws (methane, CO2, spare ice);
    ///   Age II Iron ore reduction when queued orders need Iron; Age III Steel via SteelAndGlass research; Age IV Carbon Composites upgrade.
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>Lower-deck Cargo Bay L-3 (layout index 12), next to Hydroponics L-1/L-2.</summary>
        public const int WorkshopBayIndex = 12;
        public const int WorkshopMineralCost = 12;
        public const int WorkshopCrewHours = 32; // Materials * 2 + 8 = 32 (2 workdays with 2 Builders)
        public const int WorkshopPrintPowerKw = 5;
        public const float WorkshopStandbyPowerKw = 0.5f;

        public const int FoundryMineralCost = 20;
        public const int FoundryIronCost = 4;
        public const int FoundryCrewHours = 48; // 3 workdays with 2 Builders
        public const float FoundryBurnInHours = 48f; // 2 continuous days furnace commissioning
        public const int FoundryTier1PowerKw = 5;
        public const int FoundryHighTierPowerKw = 15;
        public const int FoundryStandbyPowerKw = 1;
        public const int FoundryCarbonUpgradeMaterials = 10;
        public const int FoundryCarbonUpgradeIron = 10;
        public const float FoundryCarbonUpgradeHours = 48f;

        // Real uncompressed minimum print times (continuous hours).
        public const float BuildingPrintMinHours = 72f;
        public const float HeavyBuildingPrintHours = 96f;
        public const float FlatbedPrintHours = 14f * 24f;  // 14 days = 336 h
        public const float RoverPrintHours = 30f * 24f;    // 30 days = 720 h
        public const float HopperPrintHours = 60f * 24f;   // 60 days = 1440 h
        public const float BurialPartsPrintHours = 24f;
        public const float PilePartsPrintHours = 16f;
        public const float BermBlocksPrintHours = 12f;
        public const float TunnelLiningsPrintHours = 24f;
        public const float HeavyExcavatorPrintHours = 48f;
        public const float RetrofitPrintHours = 36f;

        // Tier 2 fresh iron reduction: 2 Iron per 7 days when queued orders need more Iron than camp has.
        public const float FoundryFreshIronPerDay = 2f / 7f;

        MainGameHydroRackState workshopState = MainGameHydroRackState.ReadyToFit;
        int workshopHoursDone;
        int workshopHoursTotal;
        float foundryBurnInDone;
        bool foundryCarbonUpgrading;
        float foundryCarbonUpgradeDone;
        bool foundryCarbonUpgraded;
        float foundryIronReductionFrac;
        float foundryIceReductantFrac;
        float foundryCo2ReductantFrac;
        readonly List<MainGamePrintOrderSave> printOrders = new();
        int printOrderSeq;

        public MainGameHydroRackState WorkshopState => workshopState;
        public int WorkshopHoursDone => workshopHoursDone;
        public int WorkshopHoursTotal => workshopHoursTotal;
        public bool WorkshopJobActive => workshopState == MainGameHydroRackState.Building;
        public bool WorkshopComplete => workshopState == MainGameHydroRackState.Complete;
        public bool FoundryCarbonUpgraded => foundryCarbonUpgraded;
        public bool FoundryCarbonUpgrading => foundryCarbonUpgrading;
        public float FoundryCarbonUpgradeProgress => FoundryCarbonUpgradeHours <= 0f ? 1f : Mathf.Clamp01(foundryCarbonUpgradeDone / FoundryCarbonUpgradeHours);
        public IReadOnlyList<MainGamePrintOrderSave> PrintOrders => printOrders;

        /// <summary>Unlock: after prologue, once Regolith Processing is researched and a Regolith Processor is finished.</summary>
        public bool WorkshopUnlocked =>
            TerraformChapterActive && !ContractCancelled
            && Research != null && Research.IsUnlocked(MainGameResearchId.RegolithProcessing)
            && HasFinishedBuilding(MainGameBuildingId.RegolithProcessor);

        /// <summary>Unlock: Age II Industrial Outposts, once Workshop is finished (or a Foundry exists) and Iron from Regolith is researched.</summary>
        public bool FoundryUnlocked =>
            TerraformChapterActive && !ContractCancelled
            && CurrentEra >= MarsEra.IndustrialOutposts
            && (WorkshopComplete || CountFinishedFoundries() > 0)
            && Research != null && Research.IsUnlocked(MainGameResearchId.IronFromRegolith);

        /// <summary>True once the colony has a finished Workshop or Foundry — mandatory local printing is now active.</summary>
        public bool LocalPrintingMandatory => WorkshopComplete || CountFinishedFoundries() > 0;

        /// <summary>True when at least one finished Workshop or Foundry exists at this camp.</summary>
        public bool HasAnyLocalPrinterHere => WorkshopComplete || CountFinishedFoundriesHere() > 0;

        public int CountFinishedFoundriesHere()
        {
            if (Board == null) return 0;
            int n = 0;
            foreach (var t in Board.Tiles)
                if (t != null && t.Building == MainGameBuildingId.Foundry && !t.Broken) n++;
            return n;
        }

        public int CountFinishedFoundries()
        {
            int n = CountFinishedFoundriesHere();
            if (planetSectors != null)
            {
                for (int i = 0; i < planetSectors.Count; i++)
                {
                    if (i == ActiveCampIndex || planetSectors[i] == null || !planetSectors[i].Founded) continue;
                    string json = planetSectors[i].SnapshotJson;
                    if (string.IsNullOrEmpty(json)) continue;
                    try
                    {
                        var snap = JsonUtility.FromJson<MainGameGameSnapshot>(json);
                        if (snap?.colony?.tiles == null) continue;
                        foreach (var t in snap.colony.tiles)
                            if (t != null && t.building == (int)MainGameBuildingId.Foundry && !t.broken) n++;
                    }
                    catch { }
                }
            }
            return n;
        }

        public bool HasFinishedBuilding(MainGameBuildingId id)
        {
            if (Board == null) return false;
            foreach (var t in Board.Tiles)
                if (t != null && t.Building == id && !t.Broken) return true;
            return false;
        }

        public bool HasCommandPostOnBoard()
        {
            if (Board == null) return false;
            foreach (var t in Board.Tiles)
                if (t != null && t.Building == MainGameBuildingId.CommandPost) return true;
            return false;
        }

        public bool IsWorkshopPowered()
        {
            if (!WorkshopComplete) return false;
            int home = HomeTileIndex();
            return home >= 0 && IsPowered(home);
        }

        public bool IsWorkshopStaffed()
        {
            if (!WorkshopComplete || !ColonistsWorking) return false;
            foreach (var c in Roster)
            {
                if (c.State == ColonistState.Sick || c.State == ColonistState.QrfStandby || c.State == ColonistState.Deployed) continue;
                if (c.Has(ColonistTrait.Engineer) || c.Has(ColonistTrait.Generalist)) return true;
            }
            return false;
        }

        public bool IsFoundryCommissioned() => CountFinishedFoundriesHere() > 0 && foundryBurnInDone >= FoundryBurnInHours - 0.01f;

        public int CountPoweredStaffedFoundriesHere()
        {
            if (Board == null || !ColonistsWorking) return 0;
            int powered = 0;
            foreach (var t in Board.Tiles)
                if (t != null && t.Building == MainGameBuildingId.Foundry && !t.Broken && IsPowered(t.Index)) powered++;
            if (powered == 0) return 0;
            int ops = 0, haulers = 0;
            foreach (var c in Roster)
            {
                if (c.State == ColonistState.Sick || c.State == ColonistState.QrfStandby || c.State == ColonistState.Deployed) continue;
                if (c.Has(ColonistTrait.Engineer) || c.Has(ColonistTrait.Generalist)) ops++;
                if (c.Has(ColonistTrait.Hauler) || c.Has(ColonistTrait.Generalist)) haulers++;
            }
            // Each Foundry needs 1 Engineer/Generalist + 1 Hauler/Generalist (at least 2 total distinct-capable crew per Foundry).
            int crewed = Math.Min(ops, haulers);
            return Math.Min(powered, crewed);
        }

        /// <summary>True when a Workshop or Foundry at this camp is finished, powered, and staffed.</summary>
        public bool HasPoweredStaffedPrinter()
        {
            if (WorkshopComplete && IsWorkshopPowered() && IsWorkshopStaffed()) return true;
            return CountPoweredStaffedFoundriesHere() > 0 && IsFoundryCommissioned();
        }

        /// <summary>Highest material tier currently unlocked at this camp.</summary>
        public FabricationTier HighestFabricationTierHere()
        {
            if (CountFinishedFoundriesHere() > 0 && IsFoundryCommissioned())
            {
                if (CurrentEra >= MarsEra.GreenFrontier && foundryCarbonUpgraded)
                    return FabricationTier.Tier4CarbonComposite;
                if (Research != null && Research.IsUnlocked(MainGameResearchId.SteelAndGlass))
                    return FabricationTier.Tier3Steel;
                return FabricationTier.Tier2Iron;
            }
            return FabricationTier.Tier1RegolithPolymer;
        }

        public static string FabricationTierName(FabricationTier tier) => tier switch
        {
            FabricationTier.Tier1RegolithPolymer => "Tier 1 · Sintered Regolith & Polymer",
            FabricationTier.Tier2Iron => "Tier 2 · Printed Martian Iron",
            FabricationTier.Tier3Steel => "Tier 3 · Printed Steel & Glass",
            FabricationTier.Tier4CarbonComposite => "Tier 4 · Carbon Composites",
            _ => "Tier 1"
        };

        /// <summary>Dynamic kW drawn by the Starship Workshop (5 kW printing, 0.5 kW standby rounded up to 1 when idle? Plan: 0.5 kW standby -> 0/1 int kW).</summary>
        public int WorkshopCurrentPowerKw()
        {
            if (!WorkshopComplete) return 0;
            return HasActivePrintOrder() ? WorkshopPrintPowerKw : 1;
        }

        /// <summary>Dynamic kW drawn by one Foundry based on its active print order tier (1 kW standby, 5 kW Tier 1, 15 kW Tier 2-4).</summary>
        public int FoundryActivePowerKw()
        {
            if (!HasActivePrintOrder()) return FoundryStandbyPowerKw;
            var head = GetFirstActivePrintOrder();
            if (head == null) return FoundryStandbyPowerKw;
            return head.Tier == FabricationTier.Tier1RegolithPolymer ? FoundryTier1PowerKw : FoundryHighTierPowerKw;
        }

        public bool HasActivePrintOrder()
        {
            foreach (var o in printOrders)
                if (!o.completed) return true;
            return false;
        }

        public MainGamePrintOrderSave GetFirstActivePrintOrder()
        {
            foreach (var o in printOrders)
                if (!o.completed) return o;
            return null;
        }

        public MainGamePrintOrderSave FindPrintOrder(string orderId)
        {
            if (string.IsNullOrEmpty(orderId)) return null;
            foreach (var o in printOrders)
                if (o.orderId == orderId) return o;
            return null;
        }

        public bool IsSiteWaitingForPrint(MainGameSite site)
        {
            if (site == null || string.IsNullOrEmpty(site.PrintOrderId)) return false;
            var o = FindPrintOrder(site.PrintOrderId);
            return o != null && !o.completed;
        }

        public bool HasPendingVehiclePrint(MainGameVehicle v)
        {
            foreach (var o in printOrders)
                if (!o.completed && o.Kind == PrintOrderKind.Vehicle && o.vehicleId == (int)v) return true;
            return false;
        }

        // ── Workshop fit-out (Starship Cargo Bay L-3, index 12) ──

        public bool TryStartWorkshopFit(out string reason)
        {
            reason = "";
            if (workshopState == MainGameHydroRackState.Building)
            {
                reason = "Workshop is already being fitted in Cargo Bay L-3.";
                return false;
            }
            if (workshopState == MainGameHydroRackState.Complete)
            {
                reason = "Workshop is already fitted.";
                return false;
            }
            if (!WorkshopUnlocked)
            {
                reason = "Research Regolith Processing and finish a Regolith Processor first.";
                return false;
            }
            if (ShipJobActive)
            {
                reason = "The ship's builders are busy with another interior bay fit-out.";
                return false;
            }
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < WorkshopMineralCost || !TrySpendStock(MainGameResourceId.Minerals, WorkshopMineralCost))
            {
                reason = $"Need {WorkshopMineralCost} Materials (have {have}).";
                return false;
            }
            workshopState = MainGameHydroRackState.Building;
            workshopHoursDone = 0;
            workshopHoursTotal = ApplyFasterBuildCrewHours(WorkshopCrewHours);
            TryCrewHydroFit(null);
            Note("Fitting out the 3D-Printing Workshop in Starship Cargo Bay L-3.");
            return true;
        }

        public void TickWorkshop(List<string> log, bool advance) => TickWorkshopBy(log, advance, -1);

        void TickWorkshopBy(List<string> log, bool advance, int crewHours)
        {
            if (workshopState != MainGameHydroRackState.Building) return;
            if (advance && HazardPauseShifts > 0)
            {
                log?.Add("Workshop fit-out waited — crews are sheltering from the solar radiation storm.");
                return;
            }
            if (!HydroFitCrewed())
            {
                if (advance)
                    log?.Add("Workshop fit-out waited — needs a colonist inside the ship.");
                return;
            }
            if (advance)
                workshopHoursDone += crewHours >= 0 ? crewHours : Math.Max(1, (workshopHoursTotal + 1) / 2);
            if (workshopHoursDone < workshopHoursTotal) return;
            workshopHoursDone = workshopHoursTotal;
            workshopState = MainGameHydroRackState.Complete;
            EnforcePrinterManifestRestrictions(log);
            log?.Add("Workshop online in Cargo Bay L-3! All new paid buildings, vehicles and civil parts now print locally from Martian regolith and methane plastic; Earth stops shipping building materials and spare parts.");
            Note("Workshop online: local 3D printing active.");
        }

        public static StarshipBay DescribeWorkshopBay(MainGameColony colony)
        {
            if (colony == null || colony.WorkshopState == MainGameHydroRackState.ReadyToFit)
            {
                bool unlocked = colony != null && colony.WorkshopUnlocked;
                string sub = unlocked ? $"Fit Workshop ({WorkshopMineralCost} Mat)" : "Locked (Regolith Processor)";
                string desc = unlocked
                    ? $"Age I 3D-Printing Workshop ({WorkshopMineralCost} Materials, {WorkshopCrewHours} crew-hours, 1 Engineer, {WorkshopPrintPowerKw} kW). Prints building shells, parts, and vehicles locally from sintered regolith and methane plastic."
                    : "Cargo Bay L-3: unlocks as the 3D-Printing Workshop once Regolith Processing is researched and a Regolith Processor is finished.";
                return new StarshipBay(2, 2, StarshipBayKind.WorkshopKit, "Workshop Bay (L-3)", sub, desc);
            }
            if (colony.WorkshopState == MainGameHydroRackState.Building)
            {
                int pct = colony.WorkshopHoursTotal > 0 ? Mathf.RoundToInt(100f * colony.WorkshopHoursDone / colony.WorkshopHoursTotal) : 0;
                return new StarshipBay(2, 2, StarshipBayKind.WorkshopKit, "Workshop (Fitting)", $"{pct}% fitted",
                    $"Fitting the 3D-Printing Workshop in Cargo Bay L-3 ({colony.WorkshopHoursDone}/{colony.WorkshopHoursTotal} crew-hours).");
            }
            var head = colony.GetFirstActivePrintOrder();
            string status = head != null
                ? $"Printing {head.label} ({Mathf.RoundToInt(head.Progress * 100f)}%)"
                : "Idle · Ready to print";
            string pwr = !colony.IsWorkshopPowered() ? " [NO POWER]" : !colony.IsWorkshopStaffed() ? " [NEEDS ENGINEER]" : "";
            return new StarshipBay(2, 2, StarshipBayKind.Workshop, "3D-Printing Workshop", status + pwr,
                $"Local 3D-Printing Workshop ({FabricationTierName(colony.HighestFabricationTierHere())}). {colony.PrintQueueSummary()}");
        }

        // ── Age IV Foundry Carbon Composites Upgrade ──

        public bool CanUpgradeFoundryToCarbon(out string reason)
        {
            reason = "";
            if (foundryCarbonUpgraded) { reason = "Foundry already upgraded to Carbon Composites."; return false; }
            if (foundryCarbonUpgrading) { reason = "Carbon Composites upgrade already underway."; return false; }
            if (CurrentEra < MarsEra.GreenFrontier) { reason = "Unlocks in Age IV · Green Frontier."; return false; }
            if (CountFinishedFoundriesHere() <= 0 || !IsFoundryCommissioned()) { reason = "Needs a commissioned Foundry at this camp."; return false; }
            int mats = GetStock(MainGameResourceId.Minerals);
            int iron = GetStock(MainGameResourceId.Iron);
            if (mats < FoundryCarbonUpgradeMaterials || iron < FoundryCarbonUpgradeIron)
            {
                reason = $"Need {FoundryCarbonUpgradeMaterials} Materials + {FoundryCarbonUpgradeIron} Iron (have {mats} + {iron}).";
                return false;
            }
            return true;
        }

        public bool TryStartFoundryCarbonUpgrade(out string reason)
        {
            if (!CanUpgradeFoundryToCarbon(out reason)) return false;
            TrySpendStock(MainGameResourceId.Minerals, FoundryCarbonUpgradeMaterials);
            TrySpendStock(MainGameResourceId.Iron, FoundryCarbonUpgradeIron);
            foundryCarbonUpgrading = true;
            foundryCarbonUpgradeDone = 0f;
            Note("Foundry upgrading to Tier 4 Carbon Composites (CO2 electrolysis).");
            return true;
        }

        // ── Enqueuing print orders ──

        static float PrintHoursForBuilding(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Habitat or MainGameBuildingId.Foundry or MainGameBuildingId.SmallReactor
                or MainGameBuildingId.ColonyReactor or MainGameBuildingId.GhgFactory => HeavyBuildingPrintHours,
            _ => BuildingPrintMinHours
        };

        static bool IsMineralOnlyBuilding(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Solar or MainGameBuildingId.WindTurbine or MainGameBuildingId.PowerCable
                or MainGameBuildingId.RegolithProcessor or MainGameBuildingId.Co2Collector => true,
            _ => false
        };

        static int MethaneForMaterials(int materials) => materials <= 0 ? 0 : Math.Max(1, (materials + 9) / 10);
        static int Co2ForCarbonMaterials(int materials) => materials <= 0 ? 0 : Math.Max(1, (materials + 3) / 4);

        /// <summary>Reserve margin so the Workshop/Foundry never consumes methane needed for planned rover/hopper trips.</summary>
        public int ReservedTripMethane()
        {
            int reserve = 0;
            if (HasHopper) reserve += 4;
            else if (HasRover) reserve += 2;
            return reserve;
        }

        public MainGamePrintOrderSave EnqueueBuildingPrintOrder(int tile, MainGameBuildingId id, int materialsPaid, int ironPaid)
        {
            var tier = HighestFabricationTierHere();
            bool mineralOnly = IsMineralOnlyBuilding(id);
            int methaneNeed = mineralOnly ? 0 : MethaneForMaterials(materialsPaid);
            int co2Need = tier == FabricationTier.Tier4CarbonComposite ? Co2ForCarbonMaterials(materialsPaid) : 0;
            var order = new MainGamePrintOrderSave
            {
                orderId = $"prt_{Year}_{Week}_{++printOrderSeq}",
                kind = (int)PrintOrderKind.Building,
                sectorIndex = ActiveCampIndex,
                targetTile = tile,
                buildingId = (int)id,
                label = MainGameData.Get(id).DisplayName,
                materialsPaid = materialsPaid,
                ironPaid = ironPaid,
                tier = (int)tier,
                hoursDone = 0f,
                hoursTotal = PrintHoursForBuilding(id),
                methaneNeeded = methaneNeed,
                co2Needed = co2Need,
                dryMineralOnly = mineralOnly,
                requiresMethane = !mineralOnly && methaneNeed > 0
            };
            printOrders.Add(order);
            return order;
        }

        public MainGamePrintOrderSave EnqueueVehiclePrintOrder(MainGameVehicle v, int materialsPaid, int ironPaid)
        {
            var tier = HighestFabricationTierHere();
            float hours = v switch
            {
                MainGameVehicle.AutonomousFlatbed => FlatbedPrintHours,
                MainGameVehicle.Hopper => HopperPrintHours,
                _ => RoverPrintHours
            };
            int methaneNeed = MethaneForMaterials(materialsPaid);
            int co2Need = tier == FabricationTier.Tier4CarbonComposite ? Co2ForCarbonMaterials(materialsPaid) : 0;
            var order = new MainGamePrintOrderSave
            {
                orderId = $"prt_{Year}_{Week}_{++printOrderSeq}",
                kind = (int)PrintOrderKind.Vehicle,
                sectorIndex = ActiveCampIndex,
                vehicleId = (int)v,
                label = VehicleName(v),
                materialsPaid = materialsPaid,
                ironPaid = ironPaid,
                tier = (int)tier,
                hoursDone = 0f,
                hoursTotal = hours,
                methaneNeeded = methaneNeed,
                co2Needed = co2Need,
                dryMineralOnly = false,
                requiresMethane = true
            };
            printOrders.Add(order);
            return order;
        }

        public MainGamePrintOrderSave EnqueueCivilPartsPrintOrder(PrintOrderKind kind, string civilJobId, int tile, string label, int materialsPaid, int ironPaid, float hours, bool dryMineralOnly)
        {
            var tier = HighestFabricationTierHere();
            int methaneNeed = dryMineralOnly ? 0 : MethaneForMaterials(materialsPaid);
            int co2Need = tier == FabricationTier.Tier4CarbonComposite ? Co2ForCarbonMaterials(materialsPaid) : 0;
            var order = new MainGamePrintOrderSave
            {
                orderId = $"prt_{Year}_{Week}_{++printOrderSeq}",
                kind = (int)kind,
                sectorIndex = ActiveCampIndex,
                targetTile = tile,
                civilJobId = civilJobId ?? "",
                label = label,
                materialsPaid = materialsPaid,
                ironPaid = ironPaid,
                tier = (int)tier,
                hoursDone = 0f,
                hoursTotal = Math.Max(4f, hours),
                methaneNeeded = methaneNeed,
                co2Needed = co2Need,
                dryMineralOnly = dryMineralOnly,
                requiresMethane = !dryMineralOnly && methaneNeed > 0
            };
            printOrders.Add(order);
            return order;
        }

        /// <summary>Order a tier retrofit for an existing finished building (prints in the same queue).</summary>
        public bool TryOrderBuildingRetrofit(int tile, out string reason)
        {
            reason = "";
            if (!HasAnyLocalPrinterHere) { reason = "Needs a Workshop or Foundry at this camp."; return false; }
            if (tile < 0 || tile >= Board.Tiles.Count) { reason = "Invalid tile."; return false; }
            var t = Board.At(tile);
            if (t.Building == MainGameBuildingId.None || t.Broken) { reason = "Building must be finished and unbroken."; return false; }
            var best = HighestFabricationTierHere();
            if (t.PrintTier >= (int)best) { reason = $"Already at {FabricationTierName(best)}."; return false; }
            int cost = Math.Max(2, MainGameData.MineralCost(t.Building) / 4);
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < cost || !TrySpendStock(MainGameResourceId.Minerals, cost))
            {
                reason = $"Need {cost} Materials to retrofit (have {have}).";
                return false;
            }
            EnqueueCivilPartsPrintOrder(PrintOrderKind.Retrofit, "", tile,
                $"{MainGameData.Get(t.Building).DisplayName} Retrofit ({FabricationTierName(best)})",
                cost, 0, RetrofitPrintHours, false);
            Note($"Queued retrofit for {MainGameData.Get(t.Building).DisplayName} to {FabricationTierName(best)}.");
            return true;
        }

        // ── Continuous-time printing tick (called on realtime AND time skips) ──

        public void AdvanceFabricationHours(float hours)
        {
            if (hours <= 0f || ContractCancelled) return;

            // 1. Foundry furnace commissioning burn-in (2 continuous days = 48 h once built & powered).
            if (CountFinishedFoundriesHere() > 0 && foundryBurnInDone < FoundryBurnInHours)
            {
                if (CountPoweredStaffedFoundriesHere() > 0)
                {
                    foundryBurnInDone = Math.Min(FoundryBurnInHours, foundryBurnInDone + hours);
                    if (foundryBurnInDone >= FoundryBurnInHours)
                    {
                        EnforcePrinterManifestRestrictions(null);
                        Note("Foundry furnace burn-in complete — full iron and heavy fabrication online.");
                    }
                }
            }

            // 2. Age IV Carbon Composites upgrade progress.
            if (foundryCarbonUpgrading && CountPoweredStaffedFoundriesHere() > 0)
            {
                foundryCarbonUpgradeDone += hours;
                if (foundryCarbonUpgradeDone >= FoundryCarbonUpgradeHours)
                {
                    foundryCarbonUpgradeDone = FoundryCarbonUpgradeHours;
                    foundryCarbonUpgrading = false;
                    foundryCarbonUpgraded = true;
                    Note("Foundry upgraded to Tier 4 Carbon Composites (CO2 electrolysis online).");
                }
            }

            // 3. Tier 2 fresh iron ore reduction: ONLY when queued metal orders need more Iron than camp has.
            TickFoundryFreshIronReduction(hours);

            // 4. Advance active print queues: 1 slot per Workshop + 1 slot per commissioned, powered, staffed Foundry.
            int activeSlots = 0;
            bool wsActive = WorkshopComplete && IsWorkshopPowered() && IsWorkshopStaffed();
            if (wsActive) activeSlots++;
            int foundrySlots = IsFoundryCommissioned() ? CountPoweredStaffedFoundriesHere() : 0;
            activeSlots += foundrySlots;

            if (activeSlots <= 0)
            {
                string why = !HasAnyLocalPrinterHere ? "No Workshop or Foundry"
                    : (!IsWorkshopPowered() && foundrySlots == 0) ? "Printer unpowered"
                    : "Printer needs operator";
                foreach (var o in printOrders)
                    if (!o.completed) o.pausedReason = why;
                return;
            }

            int used = 0;
            for (int i = 0; i < printOrders.Count && used < activeSlots; i++)
            {
                var o = printOrders[i];
                if (o.completed) continue;

                // Pay methane feedstock for polyethylene seals/liners/vehicles (never touching trip-reserved methane).
                if (o.requiresMethane && o.methanePaid < o.methaneNeeded)
                {
                    int need = o.methaneNeeded - o.methanePaid;
                    int avail = Math.Max(0, GetStock(MainGameResourceId.Methane) - ReservedTripMethane());
                    int take = Math.Min(need, avail);
                    if (take > 0 && TrySpendStock(MainGameResourceId.Methane, take))
                        o.methanePaid += take;
                    if (o.methanePaid < o.methaneNeeded)
                    {
                        o.pausedReason = $"Waiting for {o.methaneNeeded - o.methanePaid} Methane (preserving trip fuel)";
                        continue;
                    }
                }

                // Pay CO2 feedstock for Tier 4 Carbon Composites.
                if (o.co2Needed > 0 && o.co2Paid < o.co2Needed)
                {
                    int need = o.co2Needed - o.co2Paid;
                    int avail = GetStock(MainGameResourceId.Co2);
                    int take = Math.Min(need, avail);
                    if (take > 0 && TrySpendStock(MainGameResourceId.Co2, take))
                        o.co2Paid += take;
                    if (o.co2Paid < o.co2Needed)
                    {
                        o.pausedReason = $"Waiting for {o.co2Needed - o.co2Paid} CO2 for carbon composites";
                        continue;
                    }
                }

                // Foundry prints Tier 2+ faster (2 print heads vs Workshop 1 head); Workshop runs at 1x.
                bool onFoundry = used >= (wsActive ? 1 : 0);
                float speed = onFoundry && o.Tier >= FabricationTier.Tier2Iron ? 1.25f : 1f;
                o.pausedReason = "";
                o.hoursDone += hours * speed;
                used++;

                if (o.hoursDone + 0.01f >= o.hoursTotal)
                {
                    o.hoursDone = o.hoursTotal;
                    o.completed = true;
                    CompletePrintOrder(o);
                }
            }

            // Trim old completed orders to keep save compact (keep completed orders only if referenced by active civil job).
            if (printOrders.Count > 24)
            {
                for (int i = printOrders.Count - 1; i >= 0 && printOrders.Count > 16; i--)
                    if (printOrders[i].completed && string.IsNullOrEmpty(printOrders[i].civilJobId))
                        printOrders.RemoveAt(i);
            }
        }

        void TickFoundryFreshIronReduction(float hours)
        {
            if (CountPoweredStaffedFoundriesHere() <= 0 || !IsFoundryCommissioned()) return;
            // Check whether any queued metal/heavy orders need more Iron than camp holds.
            int ironDemand = 0;
            foreach (var o in printOrders)
                if (!o.completed && o.Tier >= FabricationTier.Tier2Iron) ironDemand += Math.Max(1, o.ironPaid);
            if (ironDemand <= 0 || GetStock(MainGameResourceId.Iron) >= ironDemand) return;

            float days = hours / 24f;
            foundryIronReductionFrac += days * FoundryFreshIronPerDay * CountPoweredStaffedFoundriesHere();
            while (foundryIronReductionFrac >= 1f)
            {
                int spareIce = Math.Max(0, IceStock - IceReservedForAir());
                int co2 = GetStock(MainGameResourceId.Co2);
                // Automatically use whichever reductant has the larger spare supply.
                if (spareIce <= 0 && co2 <= 0) break;

                if (spareIce * 2 >= co2 && spareIce > 0)
                {
                    // FeO + H2 -> Fe + H2O (1 spare ice per 10 fresh Iron; water returns to stock).
                    foundryIceReductantFrac += 0.1f;
                    if (foundryIceReductantFrac >= 1f)
                    {
                        IceStock = Math.Max(IceReservedForAir(), IceStock - 1);
                        foundryIceReductantFrac -= 1f;
                    }
                }
                else
                {
                    // FeO + CO -> Fe + CO2 (2 CO2 per 10 fresh Iron; O2 returns to Oxidizer).
                    foundryCo2ReductantFrac += 0.2f;
                    if (foundryCo2ReductantFrac >= 1f)
                    {
                        if (!TrySpendStock(MainGameResourceId.Co2, 1)) break;
                        AddStock(MainGameResourceId.Oxidizer, 1);
                        foundryCo2ReductantFrac -= 1f;
                    }
                }

                AddStock(MainGameResourceId.Iron, 1);
                foundryIronReductionFrac -= 1f;
            }
        }

        void CompletePrintOrder(MainGamePrintOrderSave o)
        {
            switch (o.Kind)
            {
                case PrintOrderKind.Building:
                    if (o.targetTile >= 0 && o.targetTile < Board.Tiles.Count)
                        Board.At(o.targetTile).PrintTier = o.tier;
                    Note($"Printed components for {o.label} ({FabricationTierName(o.Tier)}) — ready for assembly.");
                    break;

                case PrintOrderKind.Vehicle:
                    var v = (MainGameVehicle)o.vehicleId;
                    if (v == MainGameVehicle.AutonomousFlatbed) HasFlatbed = true;
                    else if (v == MainGameVehicle.Hopper) HasHopper = true;
                    else HasRover = true;
                    LastPlanetNote = $"Finished printing {VehicleName(v)} ({FabricationTierName(o.Tier)}).";
                    Note(LastPlanetNote);
                    break;

                case PrintOrderKind.HeavyExcavator:
                    CompleteQrfHeavyExcavatorUpgrade(o.civilJobId);
                    break;

                case PrintOrderKind.Retrofit:
                    if (o.targetTile >= 0 && o.targetTile < Board.Tiles.Count)
                        Board.At(o.targetTile).PrintTier = o.tier;
                    Note($"Completed retrofit: {o.label}.");
                    break;

                default:
                    Note($"Printed civil parts: {o.label} — ready for QRF installation.");
                    break;
            }
        }

        // ── Earth drops manifest restrictions ──

        public void EnforcePrinterManifestRestrictions(List<string> log)
        {
            if (!LocalPrintingMandatory) return;
            if (NextManifestFocus == SupplyManifestFocus.ExtraMaterials || NextManifestFocus == SupplyManifestFocus.SparePrefab)
            {
                string prev = NextManifestFocus == SupplyManifestFocus.ExtraMaterials ? "Extra Materials" : "Spare Prefab";
                SetNextManifestFocus(SupplyManifestFocus.Balanced);
                string msg = $"Local 3D printing is online — Earth manifest switched from {prev} to Balanced (Earth no longer ships building materials or spare parts).";
                log?.Add(msg);
                Note(msg);
            }
        }

        public string PrintQueueSummary()
        {
            int active = 0;
            MainGamePrintOrderSave head = null;
            foreach (var o in printOrders)
            {
                if (o.completed) continue;
                if (head == null) head = o;
                active++;
            }
            if (active == 0) return "Print queue empty.";
            string pause = string.IsNullOrEmpty(head.pausedReason) ? "" : $" — {head.pausedReason}";
            return $"Printing {head.label} ({Mathf.RoundToInt(head.Progress * 100f)}%, {Math.Max(1, Mathf.CeilToInt(head.hoursTotal - head.hoursDone))} h left){pause}"
                + (active > 1 ? $" (+{active - 1} queued)" : "");
        }

        public string FoundryStatusLine()
        {
            if (CountFinishedFoundriesHere() <= 0) return "No Foundry built at this camp.";
            if (!IsFoundryCommissioned())
                return $"Furnace burn-in: {Mathf.RoundToInt(100f * foundryBurnInDone / FoundryBurnInHours)}% ({Mathf.CeilToInt(FoundryBurnInHours - foundryBurnInDone)} h left).";
            string tier = FabricationTierName(HighestFabricationTierHere());
            string upg = foundryCarbonUpgrading ? $" | Carbon upgrade {Mathf.RoundToInt(FoundryCarbonUpgradeProgress * 100f)}%" : "";
            return $"{tier}{upg}\n{PrintQueueSummary()}";
        }

        // ── Prevention & Early Warnings (ForecastAlerts) ──

        void AppendFabricationForecastAlerts(List<ColonyAlert> list)
        {
            if (list == null || !TerraformChapterActive || ContractCancelled) return;

            // Warn when 3 of 4 core needs (Air, Water, Food, Materials) are local and no Workshop exists yet.
            if (!WorkshopComplete && !WorkshopJobActive)
            {
                int coreLocal = 0;
                if (MainGameEarthDependence.HasLocalRecipe(this, EarthSupplyNeed.Air)) coreLocal++;
                if (MainGameEarthDependence.HasLocalRecipe(this, EarthSupplyNeed.Water)) coreLocal++;
                if (MainGameEarthDependence.HasLocalRecipe(this, EarthSupplyNeed.Food)) coreLocal++;
                if (MainGameEarthDependence.HasLocalRecipe(this, EarthSupplyNeed.Materials)) coreLocal++;
                if (coreLocal >= 3)
                {
                    list.Add(new ColonyAlert
                    {
                        Key = "fab:need-workshop",
                        Severity = 1,
                        Text = "3 of 4 core needs are local — fit out the Workshop in Starship Cargo Bay L-3 before Earth drops end."
                    });
                }
            }

            // Warn for paused or feedstock-short print orders.
            foreach (var o in printOrders)
            {
                if (o.completed) continue;
                if (!string.IsNullOrEmpty(o.pausedReason))
                {
                    list.Add(new ColonyAlert
                    {
                        Key = "fab:pause:" + o.orderId,
                        Severity = 1,
                        Text = $"Print order '{o.label}' paused: {o.pausedReason}."
                    });
                    break;
                }
            }
        }

        // ── Save / Restore / Reset ──

        public void ResetFabricationForNewRun()
        {
            workshopState = MainGameHydroRackState.ReadyToFit;
            workshopHoursDone = 0;
            workshopHoursTotal = 0;
            foundryBurnInDone = 0f;
            foundryCarbonUpgrading = false;
            foundryCarbonUpgradeDone = 0f;
            foundryCarbonUpgraded = false;
            foundryIronReductionFrac = 0f;
            foundryIceReductantFrac = 0f;
            foundryCo2ReductantFrac = 0f;
            printOrders.Clear();
            printOrderSeq = 0;
        }

        public void CaptureFabricationInto(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.workshopState = (int)workshopState;
            s.workshopHoursDone = workshopHoursDone;
            s.workshopHoursTotal = workshopHoursTotal;
            s.foundryBurnInDone = foundryBurnInDone;
            s.foundryCarbonUpgrading = foundryCarbonUpgrading;
            s.foundryCarbonUpgradeDone = foundryCarbonUpgradeDone;
            s.foundryCarbonUpgraded = foundryCarbonUpgraded;
            s.printOrderSeq = printOrderSeq;
            s.printOrders = new List<MainGamePrintOrderSave>(printOrders);
        }

        public void RestoreFabricationFrom(MainGameColonySnapshot s)
        {
            ResetFabricationForNewRun();
            if (s == null) return;
            int raw = s.workshopState;
            if (raw < 0 || raw > (int)MainGameHydroRackState.Complete) raw = 0;
            workshopState = (MainGameHydroRackState)raw;
            workshopHoursDone = Math.Max(0, s.workshopHoursDone);
            workshopHoursTotal = Math.Max(0, s.workshopHoursTotal);
            foundryBurnInDone = Math.Max(0f, s.foundryBurnInDone);
            foundryCarbonUpgrading = s.foundryCarbonUpgrading;
            foundryCarbonUpgradeDone = Math.Max(0f, s.foundryCarbonUpgradeDone);
            foundryCarbonUpgraded = s.foundryCarbonUpgraded;
            printOrderSeq = Math.Max(0, s.printOrderSeq);
            if (s.printOrders != null)
                foreach (var o in s.printOrders)
                    if (o != null) printOrders.Add(o);
        }
    }
}
