using System.Collections.Generic;
using GameDevTV.RTS.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>Fit-out progress for a ship Hydroponics Rack (PK item 32 steps (a) and (a2)).</summary>
    public enum MainGameHydroRackState
    {
        ReadyToFit = 0,
        Building = 1,
        Complete = 2
    }

    public sealed partial class MainGameColony
    {
        /// <summary>Lower-deck forward cargo bay (L-1, layout index 10) reserved as the first colony-kit Hydroponics bay.</summary>
        public const int HydroponicsKitBayIndex = 10;
        /// <summary>Second Hydroponics bay (L-2, layout index 11), PK item 32 (a2), Brian t79u.</summary>
        public const int HydroponicsKitBayIndex2 = 11;
        public const int HydroRackCount = 2;

        sealed class HydroRackSlot
        {
            public MainGameHydroRackState State = MainGameHydroRackState.ReadyToFit;
            public int Done;
            public int Total;
            public int Level = 1;
            public bool Upgrading;
            /// <summary>Item 32 (a3): the rack had an operator last shift but not enough water, so it grew nothing.</summary>
            public bool NoWater;

            public void Reset()
            {
                State = MainGameHydroRackState.ReadyToFit;
                Done = 0;
                Total = 0;
                Level = 1;
                Upgrading = false;
                NoWater = false;
            }
        }

        readonly HydroRackSlot[] hydroRacks = { new HydroRackSlot(), new HydroRackSlot() };

        static bool ValidRack(int r) => r >= 0 && r < HydroRackCount;

        public static int HydroBayIndexFor(int rack) => HydroponicsKitBayIndex + rack;

        /// <summary>Rack index for a layout bay index, or -1.</summary>
        public static int HydroRackForBay(int bayIndex)
        {
            int r = bayIndex - HydroponicsKitBayIndex;
            return ValidRack(r) ? r : -1;
        }

        // ── Per-rack reads ──────────────────────────────────────────────────

        public MainGameHydroRackState HydroRackStateOf(int r) => ValidRack(r) ? hydroRacks[r].State : MainGameHydroRackState.ReadyToFit;
        public int HydroRackLevelOf(int r) => ValidRack(r) ? System.Math.Clamp(hydroRacks[r].Level, 1, MainGameData.HydroRackMaxLevel) : 1;
        public int HydroRackWeeksDoneOf(int r) => ValidRack(r) ? hydroRacks[r].Done : 0;
        public int HydroRackWeeksTotalOf(int r) => ValidRack(r) ? hydroRacks[r].Total : 0;
        public bool HydroRackUpgradingOf(int r) => ValidRack(r) && hydroRacks[r].State == MainGameHydroRackState.Complete && hydroRacks[r].Upgrading;
        public bool HydroRackCompleteOf(int r) => HydroRackStateOf(r) == MainGameHydroRackState.Complete;
        /// <summary>Item 32 (a3): true when this rack stalled for water last shift.</summary>
        public bool HydroRackNoWaterOf(int r) => ValidRack(r) && hydroRacks[r].State == MainGameHydroRackState.Complete && hydroRacks[r].NoWater;
        public bool AnyHydroRackNoWater => HydroRackNoWaterOf(0) || HydroRackNoWaterOf(1);

        // First rack, kept for older callers and tests.
        public MainGameHydroRackState HydroRackState => hydroRacks[0].State;
        public int HydroRackWeeksDone => hydroRacks[0].Done;
        public int HydroRackWeeksTotal => hydroRacks[0].Total;
        public int HydroRackLevel => HydroRackLevelOf(0);
        public bool HydroRackReadyToFit => hydroRacks[0].State == MainGameHydroRackState.ReadyToFit;
        public bool HydroRackBuilding => hydroRacks[0].State == MainGameHydroRackState.Building;
        public bool HydroRackComplete => hydroRacks[0].State == MainGameHydroRackState.Complete;

        public int HydroCompleteCount()
        {
            int n = 0;
            foreach (var s in hydroRacks) if (s.State == MainGameHydroRackState.Complete) n++;
            return n;
        }

        public bool AnyHydroRackComplete => HydroCompleteCount() > 0;

        /// <summary>The rack the ship's builders are working on (fit or upgrade), or -1. Only one ship job runs at a time.</summary>
        public int HydroJobRack()
        {
            for (int r = 0; r < HydroRackCount; r++)
            {
                var s = hydroRacks[r];
                if (s.State == MainGameHydroRackState.Building || (s.State == MainGameHydroRackState.Complete && s.Upgrading))
                    return r;
            }
            return -1;
        }

        public bool HydroJobActive => HydroJobRack() >= 0;

        /// <summary>Changes whenever anything the cutaway shows about the racks changes.</summary>
        public int HydroSignature()
        {
            int h = 17;
            foreach (var s in hydroRacks)
                h = h * 31 + (int)s.State * 7 + s.Done * 13 + s.Total * 17 + s.Level * 101 + (s.Upgrading ? 1009 : 0) + (s.NoWater ? 5003 : 0);
            if (ShipJobActive) h = h * 31 + (HydroFitCrewed() ? 1 : 2) + (ColonistsWorking ? 0 : 4) + (HazardPauseShifts > 0 ? 8 : 0);
            return h * 31 + CrewQuartersSignature();
        }

        // ── Costs ───────────────────────────────────────────────────────────

        public static int HydroFitCost(int rack) => rack == 0 ? MainGameData.HydroRackMineralCost : MainGameData.HydroRack2MineralCost;
        public static int HydroFitWeeks(int rack) => rack == 0 ? MainGameData.HydroRackBuildWeeks : MainGameData.HydroRack2BuildWeeks;
        /// <summary>Starship rack fits: 4 crew-hours per unit (Brian t907u, 2026-12-18).</summary>
        public const int ShipRackCrewHours = 4;
        /// <summary>Crew-hours to fit a Hydroponics Rack: 4 per unit (Brian t907u, 2026-12-18; was Materials x 2 + 8).</summary>
        public static int HydroFitCrewHours(int rack) => ShipRackCrewHours;
        /// <summary>Crew-hours to raise a rack from <paramref name="level"/>: 4 to Mk II, 6 to Mk III (Brian t907u, 2026-12-18).</summary>
        public static int HydroUpgradeCrewHours(int level) => level <= 1 ? ShipRackCrewHours : 6;
        /// <summary>Builders inside the ship on the current ship job (each adds one crew-hour per work hour).</summary>
        public int ShipFitCrewRate()
        {
            int home = HomeTileIndex();
            if (home < 0) return 0;
            int n = 0;
            foreach (var c in Roster)
                if (c.State == ColonistState.Building && c.JobTile == home) n++;
            return n;
        }
        int ApplyFasterBuildCrewHours(int crewHours) => (int)ApplyFasterBuildHours(crewHours);
        /// <summary>Part C: one work hour of ship fitting (hydro rack or crew quarters). True when a job finished.</summary>
        bool TickShipFitsHour(List<string> log)
        {
            if (HazardPauseShifts > 0 || !HydroFitCrewed()) return false; // TickHour writes the waiting line (NoteShipFitWaiting)
            float fitRate = ShipFitCrewWorkRate();
            if (fitRate <= 0f) return false;
            bool hydro = HydroJobActive, quarters = CrewQuartersJob() >= 0, workshop = WorkshopJobActive;
            if (hydro) TickHydroRackBy(log, true, WholeHours(shipFitFrac, 0, fitRate));
            else if (quarters) TickCrewQuartersBy(log, true, WholeHours(shipFitFrac, 1, fitRate));
            else if (workshop) TickWorkshopBy(log, true, WholeHours(shipFitFrac, 1, fitRate));
            return (hydro && !HydroJobActive) || (!hydro && quarters && CrewQuartersJob() < 0) || (!hydro && !quarters && workshop && !WorkshopJobActive);
        }
        /// <summary>Why the ship fit-out is not progressing right now ("" when a builder is fitting it, or no ship job).</summary>
        public string ShipFitWaitText()
        {
            if (!ShipJobActive) return "";
            if (HazardPauseShifts > 0) return "waiting, crews are sheltering from the solar radiation storm";
            if (!ColonistsWorking && !HydroJobActive) return $"waiting, the crew is stopped until Satisfaction reaches {MainGameData.WorkThreshold}"; // HGW-233
            if (!HydroFitCrewed()) return "waiting, needs a colonist inside the ship (a Builder or Generalist, or anyone else at 25% speed)";
            return "";
        }

        /// <summary>
        /// Bring a saved ship-fit job onto the current crew-hours, keeping the share done. Legacy saves stored weeks
        /// (1-2); saves from before 2026-12-18 stored the old Materials x 2 + 8 crew-hours (18-32, incl. Faster Build).
        /// Current jobs are 3-6 crew-hours (4, or 6 for Mk III; Faster Build x0.75), so a total of 3-6 is left alone.
        /// </summary>
        static void MigrateFitWeeks(ref int done, ref int total, int crewHours)
        {
            if (total <= 0) return;
            bool legacyWeeks = total <= 2;
            bool oldCrewHours = total >= 7;
            if (!legacyWeeks && !oldCrewHours) return;
            done = crewHours * System.Math.Min(done, total) / total;
            total = crewHours;
        }

        /// <summary>Materials to raise a rack from <paramref name="level"/> to the next level.</summary>
        public static int HydroUpgradeCost(int level) => level <= 1 ? MainGameData.HydroRackMk2MineralCost : MainGameData.HydroRackMk3MineralCost;
        public static int HydroUpgradeWeeks(int level) => level <= 1 ? MainGameData.HydroRackMk2BuildWeeks : MainGameData.HydroRackMk3BuildWeeks;
        public static string HydroLevelName(int level) => level >= 3 ? "Mk III" : level == 2 ? "Mk II" : "Mk I";

        /// <summary>Trained-Grower meals a shift at a given level (40 / 55 / 65).</summary>
        public static int HydroBaseMeals(int level) =>
            level >= 3 ? MainGameData.HydroRackRationsMk3 : level == 2 ? MainGameData.HydroRackRationsMk2 : MainGameData.HydroRackRationsPerWeek;

        /// <summary>Item 32 (a3): water a rack draws each shift it grows (1 / 2 / 3 for Mk I / II / III).</summary>
        public static int HydroWaterFor(int level) =>
            level >= 3 ? MainGameData.HydroRackWaterMk3 : level == 2 ? MainGameData.HydroRackWaterMk2 : MainGameData.HydroRackWaterMk1;

        /// <summary>Water a rack could draw right now: the tanks plus spare ice (never the air or drinking ice).</summary>
        public int HydroWaterAvailable() =>
            Water + System.Math.Max(0, IceStock - IceReservedForAir()) * System.Math.Max(1, MainGameData.WaterPerIce);

        /// <summary>Take <paramref name="need"/> water for a rack: tanks first, then melt spare ice. False (and nothing taken) when short.</summary>
        bool TryDrawHydroWater(int need)
        {
            if (need <= 0) return true;
            if (Water >= need)
            {
                Water -= need;
                return true;
            }
            int perIce = System.Math.Max(1, MainGameData.WaterPerIce);
            int iceNeed = (need - Water + perIce - 1) / perIce;
            int spare = System.Math.Max(0, IceStock - IceReservedForAir());
            if (spare < iceNeed) return false;
            IceStock -= iceNeed;
            Water = Water + iceNeed * perIce - need;
            return true;
        }

        // ── Save / reset ────────────────────────────────────────────────────

        public void ResetHydroForNewRun()
        {
            foreach (var s in hydroRacks) s.Reset();
        }

        public void CaptureHydroInto(MainGameColonySnapshot s)
        {
            if (s == null) return;
            var a = hydroRacks[0];
            s.hydroRackState = (int)a.State;
            s.hydroRackWeeksDone = a.Done;
            s.hydroRackWeeksTotal = a.Total;
            // Item 32 (a2) fields (appended last; old slots read 0 = Mk I, second rack ready to fit).
            s.hydroRackLevel = a.Level;
            s.hydroRackUpgrading = a.Upgrading;
            var b = hydroRacks[1];
            s.hydroRack2State = (int)b.State;
            s.hydroRack2WeeksDone = b.Done;
            s.hydroRack2WeeksTotal = b.Total;
            s.hydroRack2Level = b.Level;
            s.hydroRack2Upgrading = b.Upgrading;
            // Item 32 (a3), appended last; old slots read false.
            s.hydroRackNoWater = a.NoWater;
            s.hydroRack2NoWater = b.NoWater;
        }

        public void RestoreHydroFrom(MainGameColonySnapshot s)
        {
            if (s == null)
            {
                ResetHydroForNewRun();
                return;
            }
            RestoreSlot(hydroRacks[0], s.hydroRackState, s.hydroRackWeeksDone, s.hydroRackWeeksTotal, s.hydroRackLevel, s.hydroRackUpgrading);
            RestoreSlot(hydroRacks[1], s.hydroRack2State, s.hydroRack2WeeksDone, s.hydroRack2WeeksTotal, s.hydroRack2Level, s.hydroRack2Upgrading);
            for (int r = 0; r < HydroRackCount; r++)
            {
                var hs = hydroRacks[r];
                if (hs.State == MainGameHydroRackState.Building)
                    MigrateFitWeeks(ref hs.Done, ref hs.Total, HydroFitCrewHours(r));
                else if (hs.State == MainGameHydroRackState.Complete && hs.Upgrading)
                    MigrateFitWeeks(ref hs.Done, ref hs.Total, HydroUpgradeCrewHours(hs.Level));
            }
            hydroRacks[0].NoWater = s.hydroRackNoWater && hydroRacks[0].State == MainGameHydroRackState.Complete;
            hydroRacks[1].NoWater = s.hydroRack2NoWater && hydroRacks[1].State == MainGameHydroRackState.Complete;
            // Never two ship jobs at once, even from a hand-edited slot: keep the first.
            if (hydroRacks[0].State == MainGameHydroRackState.Building
                || (hydroRacks[0].State == MainGameHydroRackState.Complete && hydroRacks[0].Upgrading))
            {
                if (hydroRacks[1].State == MainGameHydroRackState.Building) hydroRacks[1].Reset();
                else hydroRacks[1].Upgrading = false;
            }
        }

        static void RestoreSlot(HydroRackSlot slot, int rawState, int done, int total, int level, bool upgrading)
        {
            if (rawState < 0 || rawState > (int)MainGameHydroRackState.Complete)
                rawState = (int)MainGameHydroRackState.ReadyToFit;
            slot.State = (MainGameHydroRackState)rawState;
            slot.Done = done;
            slot.Total = total;
            slot.Level = level < 1 ? 1 : System.Math.Min(level, MainGameData.HydroRackMaxLevel);
            slot.Upgrading = upgrading && slot.State == MainGameHydroRackState.Complete && slot.Level < MainGameData.HydroRackMaxLevel;
            if (slot.State == MainGameHydroRackState.ReadyToFit)
            {
                slot.Done = 0;
                slot.Total = 0;
                slot.Level = 1;
                slot.Upgrading = false;
            }
        }

        /// <summary>Power for ship rooms is checked on the Command Post tile (camp until the storm; then a storm-proof source in reach).</summary>
        public bool IsHydroponicsPowered()
        {
            int home = HomeTileIndex();
            if (home < 0) return false;
            // kW grid: the ship rooms are a load on the Starship's grid (battery, or a cabled generator).
            return ShipRoomsPoweredBySolve();
        }

        // ── Fit and upgrade ─────────────────────────────────────────────────

        string HydroBusyReason()
        {
            int job = HydroJobRack();
            if (job < 0) return CrewQuartersJobActive ? $"The ship's builders are busy: {QuartersName(CrewQuartersJob())} is being fitted." : "";
            return hydroRacks[job].State == MainGameHydroRackState.Building
                ? $"The ship's builders are busy: Hydroponics Rack {job + 1} is already being fitted."
                : $"The ship's builders are busy: Hydroponics Rack {job + 1} is being upgraded to {HydroLevelName(hydroRacks[job].Level + 1)}.";
        }

        /// <summary>Fit the first rack that is still a kit (older callers and tests).</summary>
        public bool TryStartHydroRackFit(out string reason)
        {
            for (int r = 0; r < HydroRackCount; r++)
                if (hydroRacks[r].State == MainGameHydroRackState.ReadyToFit)
                    return TryStartHydroRackFit(r, out reason);
            int job = HydroJobRack();
            reason = job >= 0 ? HydroBusyReason() : "Both Hydroponics Racks are already fitted.";
            return false;
        }

        public bool TryStartHydroRackFit(int rack, out string reason)
        {
            reason = "";
            if (!ValidRack(rack))
            {
                reason = "There is no such Hydroponics Rack bay.";
                return false;
            }
            var slot = hydroRacks[rack];
            if (slot.State == MainGameHydroRackState.Building)
            {
                reason = $"Hydroponics Rack {rack + 1} is already being fitted.";
                return false;
            }
            if (slot.State == MainGameHydroRackState.Complete)
            {
                reason = $"Hydroponics Rack {rack + 1} is already fitted.";
                return false;
            }
            if (ShipJobActive)
            {
                reason = HydroBusyReason();
                return false;
            }

            int cost = HydroFitCost(rack);
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < cost || !TrySpendStock(MainGameResourceId.Minerals, cost))
            {
                reason = $"Need {cost} Materials (have {have}).";
                return false;
            }

            slot.State = MainGameHydroRackState.Building;
            slot.Upgrading = false;
            slot.Level = 1;
            slot.Done = 0;
            slot.Total = ApplyFasterBuildCrewHours(HydroFitCrewHours(rack));
            TryCrewHydroFit(null);
            return true;
        }

        public bool CanUpgradeHydroRack(int rack) =>
            ValidRack(rack) && hydroRacks[rack].State == MainGameHydroRackState.Complete
            && !hydroRacks[rack].Upgrading && HydroRackLevelOf(rack) < MainGameData.HydroRackMaxLevel;

        public bool TryStartHydroRackUpgrade(int rack, out string reason)
        {
            reason = "";
            if (!ValidRack(rack))
            {
                reason = "There is no such Hydroponics Rack.";
                return false;
            }
            var slot = hydroRacks[rack];
            if (slot.State != MainGameHydroRackState.Complete)
            {
                reason = $"Hydroponics Rack {rack + 1} has to be fitted and online before it can be upgraded.";
                return false;
            }
            if (slot.Upgrading)
            {
                reason = $"Hydroponics Rack {rack + 1} is already being upgraded.";
                return false;
            }
            int level = HydroRackLevelOf(rack);
            if (level >= MainGameData.HydroRackMaxLevel)
            {
                reason = $"Hydroponics Rack {rack + 1} is already {HydroLevelName(level)}, the top level.";
                return false;
            }
            if (ShipJobActive)
            {
                reason = HydroBusyReason();
                return false;
            }

            int cost = HydroUpgradeCost(level);
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < cost || !TrySpendStock(MainGameResourceId.Minerals, cost))
            {
                reason = $"Need {cost} Materials (have {have}).";
                return false;
            }

            slot.Upgrading = true;
            slot.Done = 0;
            slot.Total = ApplyFasterBuildCrewHours(HydroUpgradeCrewHours(level));
            TryCrewHydroFit(null);
            return true;
        }

        public void TickHydroRack(List<string> log, bool advance) => TickHydroRackBy(log, advance, -1);

        /// <summary>Part C: <paramref name="crewHours"/> &lt; 0 = a weekly lump (56 crew-hours per builder inside the ship).</summary>
        void TickHydroRackBy(List<string> log, bool advance, int crewHours)
        {
            int job = HydroJobRack();
            if (job < 0) return;
            var slot = hydroRacks[job];
            string name = $"Hydroponics Rack {job + 1}";

            if (advance && HazardPauseShifts > 0)
            {
                log?.Add($"{name} waited — crews are sheltering from the solar radiation storm.");
                return;
            }

            if (!HydroFitCrewed())
            {
                if (advance)
                    log?.Add($"{name} waited — needs a colonist inside the ship.");
                return;
            }

            // Weekly lump model (unit-test colonies only) keeps the legacy week pacing; the game ticks crew-hours hourly.
            int legacyWeeks = slot.State == MainGameHydroRackState.Building ? HydroFitWeeks(job) : HydroUpgradeWeeks(slot.Level);
            if (advance) slot.Done += crewHours >= 0 ? crewHours : (slot.Total + legacyWeeks - 1) / System.Math.Max(1, legacyWeeks);
            if (slot.Done < slot.Total) return;

            slot.Done = slot.Total;
            if (slot.State == MainGameHydroRackState.Building)
            {
                slot.State = MainGameHydroRackState.Complete;
                slot.Level = 1;
                slot.Upgrading = false;
                StaffHydroRack();
                log?.Add($"Completed {name}");
                MainGameRadioChatter.OnBuildingOnline(name, FirstCrew(HomeTileIndex(), ColonistState.Operating)
                    ?? FirstCrew(HomeTileIndex(), ColonistState.Building));
            }
            else
            {
                slot.Level = System.Math.Min(MainGameData.HydroRackMaxLevel, slot.Level + 1);
                slot.Upgrading = false;
                log?.Add($"{name} upgraded to {HydroLevelName(slot.Level)} ({MainGameColony.PerDay(HydroBaseMeals(slot.Level))} meals a day at the Trained Grower baseline).");
            }
        }

        public bool HydroFitCrewed()
        {
            if (!ShipJobActive) return false;
            int home = HomeTileIndex();
            if (home < 0) return false;
            foreach (var c in Roster)
            {
                if (c.State == ColonistState.Building && c.JobTile == home)
                    return true;
            }
            return false;
        }

        public void TryCrewHydroFit(List<string> log)
        {
            if (!ShipJobActive || HydroFitCrewed()) return;
            int home = HomeTileIndex();
            if (home < 0) return;
            // HGW-233: a Hydroponics Rack is a food build, so an unhappy idle builder still fits it.
            var c = PickFor(ColonistTrait.Builder | ColonistTrait.Generalist, null, HydroJobActive)
                ?? PickSubstitute(null, HydroJobActive); // Brian 2026-12-20: any idle colonist can fit it, slowly
            if (c == null)
            {
                log?.Add($"{(HydroJobActive ? $"Hydroponics Rack {HydroJobRack() + 1}" : QuartersName(CrewQuartersJob()))} waited — needs a colonist inside the ship.");
                return;
            }
            c.TrySetState(ColonistState.Building, Week, home);
            string rackName = HydroJobActive ? $"Hydroponics Rack {HydroJobRack() + 1}" : QuartersName(CrewQuartersJob());
            MainGameRadioChatter.OnBuildCrewAssigned(new List<MainGameColonist> { c }, rackName);
        }

        // ── Operators ───────────────────────────────────────────────────────

        List<MainGameColonist> HydroOperators()
        {
            var list = new List<MainGameColonist>();
            if (!AnyHydroRackComplete) return list;
            int home = HomeTileIndex();
            if (home < 0) return list;
            foreach (var c in Roster)
            {
                if (c.State == ColonistState.Operating && c.JobTile == home)
                    list.Add(c);
            }
            return list;
        }

        /// <summary>One Grower or Generalist per fitted rack, all on the Command Post tile.</summary>
        public void StaffHydroRack()
        {
            int complete = HydroCompleteCount();
            if (complete == 0) return;
            if (!IsHydroponicsPowered()) return;
            int home = HomeTileIndex();
            if (home < 0) return;
            int have = HydroOperators().Count;
            while (have < complete)
            {
                var c = PickFor(ColonistTrait.Grower | ColonistTrait.Generalist, null)
                        ?? PickFor(~ColonistTrait.None, null);
                if (c == null) return;
                c.TrySetState(ColonistState.Operating, Week, home);
                have++;
            }
        }

        /// <summary>The first rack's operator (older callers).</summary>
        public MainGameColonist HydroOperator()
        {
            var ops = HydroOperators();
            return ops.Count > 0 ? ops[0] : null;
        }

        /// <summary>Operators are matched to fitted racks in roster order, first fitted rack first.</summary>
        public MainGameColonist HydroOperatorFor(int rack)
        {
            if (!ValidRack(rack) || hydroRacks[rack].State != MainGameHydroRackState.Complete) return null;
            int rank = 0;
            for (int r = 0; r < rack; r++)
                if (hydroRacks[r].State == MainGameHydroRackState.Complete) rank++;
            var ops = HydroOperators();
            return rank < ops.Count ? ops[rank] : null;
        }

        public bool IsHydroRackOperator(MainGameColonist c)
        {
            if (c == null || !AnyHydroRackComplete) return false;
            int home = HomeTileIndex();
            return home >= 0 && c.State == ColonistState.Operating && c.JobTile == home;
        }

        /// <summary>
        /// Builder or Generalist currently fitting a Hydroponics Rack or Crew Quarters inside the ship
        /// (JobTile is the Command Post). Not an outdoor pad crew — dots stay indoors / hidden.
        /// </summary>
        public bool IsHydroRackBuilder(MainGameColonist c)
        {
            if (c == null || !ShipJobActive) return false; // a rack job or a Crew Quarters fit
            int home = HomeTileIndex();
            return home >= 0 && c.State == ColonistState.Building && c.JobTile == home;
        }

        public bool IsHydroJob(MainGameColonist c) => IsHydroRackOperator(c) || IsHydroRackBuilder(c);

        /// <summary>
        /// True when ride-along should show this colonist via the Starship cutaway (indoors on the Command Post /
        /// ship job). Habitat Domes and outdoor EVA stay on the map / door-cam.
        /// </summary>
        public bool IsShipInteriorColonist(MainGameColonist c)
        {
            if (c == null || DotIsOutdoors(c)) return false;
            if (IsHydroJob(c)) return true;
            int home = HomeTileIndex();
            if (home < 0) return false;
            int tile = ColonistDotTile(c, DotHomeTile(c), DotRestTile(), -1);
            return tile == home;
        }

        /// <summary>
        /// Best cutaway bay for a ship-interior colonist. Returns false when they are not ship-interior.
        /// Bay may still be a fallback (crew deck) when the job has no dedicated compartment.
        /// </summary>
        public bool TryShipInteriorBayFor(MainGameColonist c, out int bayIndex)
        {
            bayIndex = -1;
            if (!IsShipInteriorColonist(c)) return false;

            if (HydroJobActive && IsHydroRackBuilder(c))
            {
                int job = HydroJobRack();
                if (job >= 0) { bayIndex = HydroBayIndexFor(job); return true; }
            }
            if (CrewQuartersJobActive && IsHydroRackBuilder(c))
            {
                int q = CrewQuartersJob();
                if (ValidQuarters(q)) { bayIndex = CrewQuartersBayIndices[q]; return true; }
            }
            if (IsHydroRackOperator(c))
            {
                for (int r = 0; r < HydroRackCount; r++)
                    if (HydroOperatorFor(r) == c) { bayIndex = HydroBayIndexFor(r); return true; }
            }
            if (c.State == ColonistState.Resting || c.State == ColonistState.Sick)
            {
                bayIndex = 7; // Rest Bay (mid deck, bay 2)
                return true;
            }
            // Idle / research / default bunk: split crew deck by roster id.
            bayIndex = (c.Id & 1) == 0 ? 5 : 6;
            return true;
        }

        // ── Yield ───────────────────────────────────────────────────────────

        /// <summary>
        /// Meals a shift from a Hydroponics Rack. Trained Grower baseline is 40 at Mk I, 55 at Mk II and 65 at Mk III
        /// (item 32 starting values); a Generalist grows half. Skill scales the same way as the Solar Greenhouse
        /// (Rookie x1/2, Trained x1, Veteran x1.5, Expert x2).
        /// </summary>
        public static int HydroYieldFor(MainGameColonist op, int level = 1)
        {
            if (op == null) return 0;
            return HydroYieldForTrait(op.Traits, ClampedSkill(op), level);
        }

        public static int HydroYieldForTrait(ColonistTrait traits, int skill, int level = 1)
        {
            int s = System.Math.Clamp(skill, MainGameData.ColonistSkillRookie, MainGameData.ColonistSkillExpert);
            int grower = HydroBaseMeals(level) * s / 2;
            return (traits & ColonistTrait.Grower) != 0 ? grower : grower / 2;
        }

        public int ForecastHydroYield(bool ignorePower = false)
        {
            if (!AnyHydroRackComplete || !ColonistsWorking || (!ignorePower && !IsHydroponicsPowered())) return 0;
            var ops = HydroOperators();
            var used = new HashSet<MainGameColonist>(ops);
            int total = 0, rank = 0;
            for (int r = 0; r < HydroRackCount; r++)
            {
                if (hydroRacks[r].State != MainGameHydroRackState.Complete) continue;
                int level = HydroRackLevelOf(r);
                if (rank < ops.Count)
                {
                    total += HydroYieldFor(ops[rank], level);
                }
                else
                {
                    MainGameColonist pick = null;
                    ColonistTrait kind = ColonistTrait.Grower;
                    foreach (var c in Roster)
                        if (!used.Contains(c) && CanTakeNewJob(c) && c.Has(ColonistTrait.Grower)) { pick = c; break; }
                    if (pick == null)
                    {
                        kind = ColonistTrait.Generalist;
                        foreach (var c in Roster)
                            if (!used.Contains(c) && CanTakeNewJob(c) && c.Has(ColonistTrait.Generalist)) { pick = c; break; }
                    }
                    if (pick == null)
                    {
                        kind = ColonistTrait.Generalist;
                        foreach (var c in Roster)
                            if (!used.Contains(c) && CanTakeNewJob(c)) { pick = c; break; }
                    }
                    if (pick != null)
                    {
                        used.Add(pick);
                        total += HydroYieldForTrait(kind, MainGameData.ColonistSkillTrained, level);
                    }
                }
                rank++;
            }
            return total;
        }

        public int ForecastFoodYield(bool ignorePower = false) => ForecastGreenhouseYield(ignorePower) + ForecastOutdoorFarmYield() + ForecastHydroYield(ignorePower);

        public int HarvestHydroRack(List<string> log, bool crewWorking)
        {
            int complete = HydroCompleteCount();
            if (complete == 0) return 0;
            foreach (var slot in hydroRacks) slot.NoWater = false;
            if (!IsHydroponicsPowered())
            {
                log?.Add("Hydroponics Rack idle — no power (the ship rooms use the Command Post's power).");
                return 0;
            }
            StaffHydroRack();
            int made = 0, idle = 0;
            for (int r = 0; r < HydroRackCount; r++)
            {
                if (hydroRacks[r].State != MainGameHydroRackState.Complete) continue;
                var op = HydroOperatorFor(r);
                if (op == null) { idle++; continue; }
                if (!crewWorking) continue;
                // Item 32 (a3): a small water top-up each shift it grows; no water, no harvest from this rack.
                int level = HydroRackLevelOf(r);
                int water = Slice("rackw:" + r, HydroWaterFor(level));
                if (!TryDrawHydroWater(water))
                {
                    hydroRacks[r].NoWater = true;
                    log?.Add($"Hydroponics Rack {r + 1} grew nothing — no water (it needs a little water every day from the tanks or spare ice).");
                    continue;
                }
                made += SliceF("rack:" + r, HydroYieldFor(op, level) * HydroCoverSpeed(op));
            }
            if (idle > 0)
                log?.Add(idle == 1 ? "Hydroponics Rack idle — no Grower on shift." : $"{idle} Hydroponics Racks idle — no Grower on shift.");
            if (made > 0)
            {
                Rations += made;
                RationsMadeThisWeek += made;
                log?.Add(complete == 1
                    ? $"+{made} rations from the Hydroponics Rack."
                    : $"+{made} rations from the Hydroponics Racks.");
            }
            return made;
        }

        // ── Shortage voice ──────────────────────────────────────────────────

        int HydroNextKit()
        {
            for (int r = 0; r < HydroRackCount; r++)
                if (hydroRacks[r].State == MainGameHydroRackState.ReadyToFit) return r;
            return -1;
        }

        int HydroNextUpgrade()
        {
            for (int r = 0; r < HydroRackCount; r++)
                if (CanUpgradeHydroRack(r)) return r;
            return -1;
        }

        public string HydroFoodFix()
        {
            int job = HydroJobRack();
            if (job >= 0)
                return hydroRacks[job].State == MainGameHydroRackState.Building
                    ? "the Hydroponics Rack is still being fitted (Enter Ship)."
                    : $"Hydroponics Rack {job + 1} is being upgraded to {HydroLevelName(hydroRacks[job].Level + 1)} (Enter Ship).";
            int kit = HydroNextKit();
            if (!AnyHydroRackComplete && kit >= 0)
                if (ActiveCampIndex != 0)
                {
                    if (!OutpostCommandCenterBuilt)
                        return $"Right-click the Outpost Landing Pad to build a Command Center ({MainGameOutpostHub.CommandCenterCost} Materials), then build a Hydroponics Rack.";
                    return $"Right-click the Command Center to build a Hydroponics Rack ({HydroFitCost(kit)} Materials, {MainGameData.BuildTimeText(HydroFitCrewHours(kit), 1)}).";
                }
                return $"Click the Starship to go inside and build a Hydroponics Rack ({HydroFitCost(kit)} Materials, {MainGameData.BuildTimeText(HydroFitCrewHours(kit), 1)}).";
            if (AnyHydroRackComplete && !IsHydroponicsPowered())
                return "the Hydroponics Rack needs power.";
            if (AnyHydroRackComplete && ForecastHydroYield() == 0)
                return "the Hydroponics Rack needs a Grower or Generalist on shift.";
            for (int r = 0; r < HydroRackCount; r++)
                if (HydroRackNoWaterOf(r))
                    return $"Hydroponics Rack {r + 1} has no water (it needs {MainGameColony.PerDay(HydroWaterFor(HydroRackLevelOf(r)))} a day) — keep an Ice Aquifer running so there is spare ice.";
            if (kit >= 0)
                return $"Click the Starship to go inside and build a second Hydroponics Rack ({HydroFitCost(kit)} Materials, {MainGameData.BuildTimeText(HydroFitCrewHours(kit), 1)}).";
            int up = HydroNextUpgrade();
            if (up >= 0)
            {
                int lv = HydroRackLevelOf(up);
                return $"upgrade a Hydroponics Rack to {HydroLevelName(lv + 1)} (Enter Ship, {HydroUpgradeCost(lv)} Materials, {MainGameData.BuildTimeText(HydroUpgradeCrewHours(lv), 1)}).";
            }
            return "";
        }

        // ── Cutaway text ────────────────────────────────────────────────────

        static string Ordinal(int rack) => rack == 0 ? "first" : "second";

        public static StarshipBay DescribeHydroBay(MainGameColony colony, int rack = 0)
        {
            if (!ValidRack(rack)) rack = 0;
            var state = colony != null ? colony.HydroRackStateOf(rack) : MainGameHydroRackState.ReadyToFit;
            int index = HydroBayIndexFor(rack);
            int deck = index / StarshipInteriorLayout.BaysPerDeck;
            int bay = index % StarshipInteriorLayout.BaysPerDeck;
            int n = rack + 1;
            switch (state)
            {
                case MainGameHydroRackState.Building:
                    int done = colony.HydroRackWeeksDoneOf(rack);
                    int total = System.Math.Max(1, colony.HydroRackWeeksTotalOf(rack));
                    return new StarshipBay(deck, bay, StarshipBayKind.HydroponicsKit,
                        $"Hydro Rack {n}", $"Fitting · {done}/{total} crew-hours" + (colony != null && colony.ShipFitWaitText().Length > 0 ? " · " + colony.ShipFitWaitText() : ""),
                        $"Builders are fitting the {Ordinal(rack)} colony-kit rack in this bay. Harvest starts when the work finishes, " +
                        "if a Grower is on shift and the ship has power.");
                case MainGameHydroRackState.Complete:
                {
                    int level = colony != null ? colony.HydroRackLevelOf(rack) : 1;
                    bool upgrading = colony != null && colony.HydroRackUpgradingOf(rack);
                    int water = HydroWaterFor(level);
                    string power = colony != null && !colony.IsHydroponicsPowered()
                        ? "Unpowered — the rack needs a path from the Command Post to a power source."
                        : colony != null && colony.HydroRackNoWaterOf(rack)
                            ? $"No water lately — it needs {MainGameColony.PerDay(water)} water a day from the tanks or spare ice (have {colony.HydroWaterAvailable()})."
                            : $"Needs a Grower on shift (a Generalist grows half). {MainGameColony.PerDay(HydroBaseMeals(level))} meals a day at the Trained Grower baseline, using {MainGameColony.PerDay(water)} water a day (most of its water is recycled).";
                    string next;
                    if (upgrading)
                        next = $" Being upgraded to {HydroLevelName(level + 1)} ({MainGameColony.PerDay(HydroBaseMeals(level + 1))} meals, {MainGameColony.PerDay(HydroWaterFor(level + 1))} water a day); it keeps growing meanwhile.";
                    else if (level < MainGameData.HydroRackMaxLevel)
                        next = $" Next: {HydroLevelName(level + 1)}, {MainGameColony.PerDay(HydroBaseMeals(level + 1))} meals, {MainGameColony.PerDay(HydroWaterFor(level + 1))} water a day, {HydroUpgradeCost(level)} Materials, {MainGameData.BuildTimeText(HydroUpgradeCrewHours(level), 1)}.";
                    else
                        next = " Fully upgraded.";
                    string sub = upgrading
                        ? $"{HydroLevelName(level)} → {HydroLevelName(level + 1)} · {colony.HydroRackWeeksDoneOf(rack)}/{System.Math.Max(1, colony.HydroRackWeeksTotalOf(rack))} crew-hours"
                        : colony != null && colony.HydroRackNoWaterOf(rack)
                            ? $"{HydroLevelName(level)} · no water"
                            : $"{HydroLevelName(level)} · indoor farm · {MainGameColony.PerDay(water)} water a day";
                    return new StarshipBay(deck, bay, StarshipBayKind.HydroponicsRack,
                        $"Hydro Rack {n}", sub,
                        $"The {Ordinal(rack)} hydroponics rack from the colony kit ({HydroLevelName(level)}). It grows food inside the ship, " +
                        "complementary to the outdoor Solar Greenhouse. " + power + next);
                }
                default:
                    return new StarshipBay(deck, bay, StarshipBayKind.HydroponicsKit,
                        $"Hydro Kit {n}", "Ready to fit",
                        $"A hydroponics rack packed with the colony kit, already cleared and ready to fit in this bay. " +
                        $"Click to start: {HydroFitCost(rack)} Materials, {MainGameData.BuildTimeText(HydroFitCrewHours(rack), 1)}. " +
                        $"A Grower on shift grows {MainGameColony.PerDay(HydroBaseMeals(1))} meals a day (a Generalist grows half), using {MainGameColony.PerDay(HydroWaterFor(1))} water a day. Needs power.");
            }
        }
    }
}
