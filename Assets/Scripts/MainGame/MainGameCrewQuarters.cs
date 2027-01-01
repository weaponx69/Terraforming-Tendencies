using System.Collections.Generic;
using GameDevTV.RTS.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 30 (d), APPROVED 2026-12-05 (Brian t84u): the Starship has 12 bunks from landing (one per colonist who
    /// flew in), and an unloaded cargo bay can be fitted as Crew Quarters for +6 bunks. Ship bunks count exactly like
    /// Habitat beds (TotalBeds, the beds goal, capacity checks) with no cramped-space penalty. Supersedes the old
    /// "4 rest bunks, not beds" rule.
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>How many cargo bays can become quarters. The other packed bays keep the colony kit.</summary>
        public const int CrewQuartersCount = 4;

        /// <summary>Layout bay indices for quarters 1–4: M-4, M-5, U-3, U-4 (the bays beside the habitable decks).</summary>
        public static readonly int[] CrewQuartersBayIndices = { 8, 9, 2, 3 };

        sealed class QuartersSlot
        {
            public MainGameHydroRackState State = MainGameHydroRackState.ReadyToFit; // same three phases as a rack fit
            public int Done;
            public int Total;
            public void Reset() { State = MainGameHydroRackState.ReadyToFit; Done = 0; Total = 0; }
        }

        readonly QuartersSlot[] quarters = { new QuartersSlot(), new QuartersSlot(), new QuartersSlot(), new QuartersSlot() };

        static bool ValidQuarters(int q) => q >= 0 && q < CrewQuartersCount;

        /// <summary>Quarters slot for a layout bay index, or -1.</summary>
        public static int CrewQuartersForBay(int bayIndex)
        {
            for (int q = 0; q < CrewQuartersCount; q++)
                if (CrewQuartersBayIndices[q] == bayIndex) return q;
            return -1;
        }

        public MainGameHydroRackState CrewQuartersStateOf(int q) => ValidQuarters(q) ? quarters[q].State : MainGameHydroRackState.ReadyToFit;
        public int CrewQuartersWeeksDoneOf(int q) => ValidQuarters(q) ? quarters[q].Done : 0;
        public int CrewQuartersWeeksTotalOf(int q) => ValidQuarters(q) ? quarters[q].Total : 0;

        public int CrewQuartersFittedCount()
        {
            int n = 0;
            foreach (var s in quarters) if (s.State == MainGameHydroRackState.Complete) n++;
            return n;
        }

        /// <summary>
        /// Bunks aboard the Starship: 12 from landing plus 6 per fitted Crew Quarters bay. They are beds (TotalBeds counts
        /// them on the Command Post tile). Zero when there is no Command Post on the board.
        /// </summary>
        public int ShipBunks()
        {
            bool hasShip = false;
            foreach (var t in Board.Tiles)
                if (t.Building == MainGameBuildingId.CommandPost) { hasShip = true; break; }
            if (!hasShip) return 0;
            return MainGameData.ShipStartBunks + MainGameData.CrewQuartersBunksPerBay * CrewQuartersFittedCount();
        }

        /// <summary>The quarters bay the ship's builders are fitting, or -1.</summary>
        public int CrewQuartersJob()
        {
            for (int q = 0; q < CrewQuartersCount; q++)
                if (quarters[q].State == MainGameHydroRackState.Building) return q;
            return -1;
        }

        public bool CrewQuartersJobActive => CrewQuartersJob() >= 0;

        /// <summary>Only one job runs inside the ship at a time: a rack fit/upgrade or a quarters fit.</summary>
        public bool ShipJobActive => HydroJobActive || CrewQuartersJobActive || WorkshopJobActive;

        static string QuartersName(int q) => $"Crew Quarters {q + 1}";

        public static string CrewQuartersBayName(int q) => $"Cargo Bay {CrewQuartersBayLabel(q)}";

        public static string CrewQuartersBayLabel(int q)
        {
            int idx = ValidQuarters(q) ? CrewQuartersBayIndices[q] : 0;
            int deck = idx / StarshipInteriorLayout.BaysPerDeck, bay = idx % StarshipInteriorLayout.BaysPerDeck;
            return $"{"UML"[deck]}-{bay + 1}";
        }

        string QuartersBusyReason()
        {
            int job = CrewQuartersJob();
            if (job >= 0) return $"The ship's builders are busy: {QuartersName(job)} is already being fitted.";
            return HydroBusyReason();
        }

        public bool TryStartCrewQuartersFit(int q, out string reason)
        {
            reason = "";
            if (!ValidQuarters(q))
            {
                reason = "That cargo bay can't be fitted with bunks. Its crates stay packed.";
                return false;
            }
            var slot = quarters[q];
            if (slot.State == MainGameHydroRackState.Building)
            {
                reason = $"{QuartersName(q)} is already being fitted.";
                return false;
            }
            if (slot.State == MainGameHydroRackState.Complete)
            {
                reason = $"{QuartersName(q)} is already fitted.";
                return false;
            }
            if (ShipJobActive)
            {
                reason = QuartersBusyReason();
                return false;
            }
            int cost = MainGameData.CrewQuartersMineralCost;
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < cost || !TrySpendStock(MainGameResourceId.Minerals, cost))
            {
                reason = $"Need {cost} Materials (have {have}).";
                return false;
            }
            slot.State = MainGameHydroRackState.Building;
            slot.Done = 0;
            slot.Total = ApplyFasterBuildCrewHours(CrewQuartersCrewHours);
            TryCrewHydroFit(null);
            return true;
        }

        /// <summary>Crew-hours to fit one Crew Quarters (bunk) bay: 4 per unit, about half a shift (Brian t907u, 2026-12-18; was Materials x 2 + 8 = 24).</summary>
        public static int CrewQuartersCrewHours => ShipRackCrewHours;

        public void TickCrewQuarters(List<string> log, bool advance) => TickCrewQuartersBy(log, advance, -1);

        void TickCrewQuartersBy(List<string> log, bool advance, int crewHours)
        {
            int job = CrewQuartersJob();
            if (job < 0) return;
            var slot = quarters[job];
            string name = QuartersName(job);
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
            if (advance) slot.Done += crewHours >= 0 ? crewHours : (slot.Total + MainGameData.CrewQuartersBuildWeeks - 1) / MainGameData.CrewQuartersBuildWeeks;
            if (slot.Done < slot.Total) return;
            slot.Done = slot.Total;
            slot.State = MainGameHydroRackState.Complete;
            log?.Add($"Completed {name}: +{MainGameData.CrewQuartersBunksPerBay} bunks, the ship now sleeps {ShipBunks()}.");
        }

        /// <summary>Changes whenever anything the cutaway shows about the quarters changes.</summary>
        public int CrewQuartersSignature()
        {
            int h = 23;
            foreach (var s in quarters) h = h * 31 + (int)s.State * 7 + s.Done * 13 + s.Total * 17;
            return h;
        }

        // ── Save / reset ────────────────────────────────────────────────────

        public void ResetCrewQuartersForNewRun()
        {
            foreach (var s in quarters) s.Reset();
        }

        public void CaptureCrewQuartersInto(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.crewQuartersState = new int[CrewQuartersCount];
            s.crewQuartersWeeksDone = new int[CrewQuartersCount];
            s.crewQuartersWeeksTotal = new int[CrewQuartersCount];
            for (int q = 0; q < CrewQuartersCount; q++)
            {
                s.crewQuartersState[q] = (int)quarters[q].State;
                s.crewQuartersWeeksDone[q] = quarters[q].Done;
                s.crewQuartersWeeksTotal[q] = quarters[q].Total;
            }
        }

        public void RestoreCrewQuartersFrom(MainGameColonySnapshot s)
        {
            ResetCrewQuartersForNewRun(); // old slots (null arrays): all four bays still packed; bunks are 12 either way
            if (s == null || s.crewQuartersState == null) return;
            bool building = false;
            for (int q = 0; q < CrewQuartersCount && q < s.crewQuartersState.Length; q++)
            {
                int raw = s.crewQuartersState[q];
                if (raw < 0 || raw > (int)MainGameHydroRackState.Complete) raw = 0;
                var slot = quarters[q];
                slot.State = (MainGameHydroRackState)raw;
                slot.Done = q < s.crewQuartersWeeksDone.Length ? s.crewQuartersWeeksDone[q] : 0;
                slot.Total = q < s.crewQuartersWeeksTotal.Length ? s.crewQuartersWeeksTotal[q] : 0;
                if (slot.State == MainGameHydroRackState.ReadyToFit) { slot.Done = 0; slot.Total = 0; }
                if (slot.State == MainGameHydroRackState.Building) MigrateFitWeeks(ref slot.Done, ref slot.Total, CrewQuartersCrewHours);
                // One ship job at a time, even from a hand-edited slot.
                if (slot.State == MainGameHydroRackState.Building)
                {
                    if (building || HydroJobActive) slot.Reset();
                    else building = true;
                }
            }
        }

        // ── Cutaway bay text ────────────────────────────────────────────────

        /// <summary>The cutaway tile for a fittable cargo bay: still a kit to fit, being fitted, or fitted quarters.</summary>
        public static StarshipBay DescribeQuartersBay(MainGameColony colony, int q)
        {
            if (!ValidQuarters(q)) q = 0;
            int index = CrewQuartersBayIndices[q];
            int deck = index / StarshipInteriorLayout.BaysPerDeck;
            int bay = index % StarshipInteriorLayout.BaysPerDeck;
            int per = MainGameData.CrewQuartersBunksPerBay;
            var state = colony != null ? colony.CrewQuartersStateOf(q) : MainGameHydroRackState.ReadyToFit;
            switch (state)
            {
                case MainGameHydroRackState.Building:
                    int done = colony.CrewQuartersWeeksDoneOf(q);
                    int total = System.Math.Max(1, colony.CrewQuartersWeeksTotalOf(q));
                    return new StarshipBay(deck, bay, StarshipBayKind.CrewQuartersKit,
                        QuartersName(q), $"Fitting · {done} of {total} crew-hours" + (colony != null && colony.ShipFitWaitText().Length > 0 ? " · " + colony.ShipFitWaitText() : ""),
                        $"Builders have carried the crates out and are fitting {per} bunks in this bay. The bunks count as beds when the work finishes.");
                case MainGameHydroRackState.Complete:
                    return new StarshipBay(deck, bay, StarshipBayKind.CrewQuarters,
                        QuartersName(q), $"+{per} bunks",
                        $"{per} bunks in an unloaded cargo bay. They count as beds exactly like Habitat beds, with no cramped-space penalty. " +
                        $"The ship now sleeps {(colony != null ? colony.ShipBunks() : MainGameData.ShipStartBunks)}.");
                default:
                    return new StarshipBay(deck, bay, StarshipBayKind.CrewQuartersKit,
                        CrewQuartersBayName(q), $"Fit {per} bunks",
                        $"Leftover colony-kit crates fill this bay. Builders can carry them out and fit {per} bunks. " +
                        $"Click to start: {MainGameData.CrewQuartersMineralCost} Materials, {MainGameData.BuildTimeText(CrewQuartersCrewHours, 1)}, " +
                        $"with a Builder or Generalist inside the ship, one ship job at a time. The bunks count as beds like Habitat beds.");
            }
        }
    }
}
