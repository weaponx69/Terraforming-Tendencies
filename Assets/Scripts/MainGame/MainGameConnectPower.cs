using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// A planned Connect Power line: the source it runs from, the tiles to lay (source end first) and what it costs.
    /// </summary>
    public sealed class MainGameCablePlan
    {
        public int Target;
        public int Source;
        public readonly List<int> Route = new();
        public int Cost;
        /// <summary>Work seconds once the crew is at the source: two hookups plus rolling the spool out (not the walk out).</summary>
        public float Seconds;
        /// <summary>True when no generator exists yet, so the line ties to the Command Post's camp power.</summary>
        public bool CampOnly;
    }

    /// <summary>
    /// PK item 33, APPROVED 2026-12-06 (Brian t108u, t109u): click a power-needing building, pick Connect Power, and a crew of
    /// builders lays real Power Cable segments from the nearest source toward it, a few tiles a shift. Replaces the hand-placed
    /// Power Cable card (id, class and saves stay). Laid cables are ordinary finished buildings, so power paths,
    /// storm power and demolish use the existing rules.
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>Materials a tile. The old card was 4 Materials per cable that reached 2 tiles.</summary>
        public const int ConnectPowerCostPerTile = MainGameData.PowerCableMineralCost / 2;
        public const int ConnectPowerCrewSize = 2;
        int EffectiveCableCrewSize => (ActiveCampIndex != 0 && Roster.Count <= 4) ? 1 : ConnectPowerCrewSize;

        // Brian t461u (2026-12-11): cable laying is velocity based, in colony time, not a weekly lump.
        // The crew walks out, hooks up at the source (30 s), rolls the spool out at 0.7 m/s along the route, hooks up at
        // the building (30 s), and the building has power the moment the second hookup is done.
        public const float CableSpoolMetersPerSecond = 0.7f;
        public const float CableSpoolUnitsPerSecond = CableSpoolMetersPerSecond / MainGameWalk.MetersPerUnit;
        public const float CableHookupSeconds = 30f;

        public enum CableLayPhase { None = 0, Walking = 1, SourceHookup = 2, Unspooling = 3, TargetHookup = 4 }

        /// <summary>Seconds of work to roll out <paramref name="tiles"/> hexes of cable at the spool speed.</summary>
        public static float CableUnspoolSeconds(int tiles) => Math.Max(0, tiles) * MainGameWalk.HexUnits / CableSpoolUnitsPerSecond;

        /// <summary>Work seconds for a run of <paramref name="tiles"/> hexes: hookup, roll out, hookup (the walk out is extra).</summary>
        public static float CableLaySeconds(int tiles) => CableUnspoolSeconds(tiles) + 2f * CableHookupSeconds;
        const int ConnectPowerMaxExpand = 3000;

        sealed class CableJob
        {
            public int Target;
            public List<int> Route = new();
            public HashSet<int> RouteSet = new();
            public int Laid;
            /// <summary>Work seconds spent so far (hookups and rolling out). Saved as cableJobElapsed.</summary>
            public float Elapsed;
            /// <summary>Ship cord tiles paid for this line (t737u); the rest was bought with Materials.</summary>
            public int ShipCords;
        }

        CableJob cableJob;

        /// <summary>Game layer: tile indexes next to a tile (registers cells as needed). Null falls back to registered tiles at distance 1.</summary>
        public Func<int, List<int>> NeighborTilesFn;
        /// <summary>Game layer: a cable segment was laid on this tile (spawn its model).</summary>
        public Action<int> CableLaid;
        /// <summary>Game layer: the job started, advanced, finished or was cancelled (refresh the progress label).</summary>
        public Action CableJobChanged;
        /// <summary>Raised when only the cable status text changed; falls back to CableJobChanged when nothing listens.</summary>
        public Action CableStatusTextChanged;

        int PowerReach() =>
            Research != null && Research.IsUnlocked(MainGameResearchId.LongerPowerReach) ? 3 : 2;

        public bool CableJobActive => cableJob != null;
        public int CableJobTarget => cableJob != null ? cableJob.Target : -1;

        /// <summary>Progress of the line to <paramref name="target"/>, or false when no crew is laying one there.</summary>
        public bool TryGetCableProgress(int target, out int laid, out int total)
        {
            laid = total = 0;
            if (cableJob == null || cableJob.Target != target) return false;
            laid = cableJob.Laid;
            total = cableJob.Route.Count;
            return true;
        }

        public static string CableProgressText(int laid, int total) => $"Laying cable {laid}/{total} tiles";

        /// <summary>Where the crew is laying from, and the next tile they are heading toward (the target when the last tile is down).</summary>
        public bool TryGetCableLayingPoint(out int atTile, out int towardTile)
        {
            atTile = towardTile = -1;
            if (cableJob == null || cableJob.Route.Count == 0) return false;
            if (cableJob.Laid <= 0)
            {
                atTile = cableJob.Route[0];
                towardTile = cableJob.Route.Count > 1 ? cableJob.Route[1]
                    : (cableJob.Target >= 0 ? cableJob.Target : atTile);
            }
            else
            {
                atTile = cableJob.Route[cableJob.Laid - 1];
                towardTile = cableJob.Laid < cableJob.Route.Count ? cableJob.Route[cableJob.Laid]
                    : (cableJob.Target >= 0 ? cableJob.Target : atTile);
            }
            return atTile >= 0;
        }

        /// <summary>Visual only (Brian t419u): copies the planned cable route, source end first. False with no job.</summary>
        public bool TryGetCableRoute(List<int> into, out int laid)
        {
            laid = 0;
            into?.Clear();
            if (cableJob == null || into == null) return false;
            into.AddRange(cableJob.Route);
            laid = cableJob.Laid;
            return true;
        }

        public string CableProgressTextFor(int target) =>
            cableJob != null && cableJob.Target == target ? CableStatusText() : "";

        bool CableCrewArrived()
        {
            foreach (var c in Roster)
                if (IsCableCrew(c) && c.WalkSecondsLeft > 0f) return false;
            return true;
        }

        /// <summary>Where the job is: walking out, a hookup, or rolling out (<paramref name="unspool01"/> is how much of the run is down).</summary>
        public bool TryGetCableLay(out CableLayPhase phase, out float unspool01)
        {
            phase = CableLayPhase.None;
            unspool01 = 0f;
            if (cableJob == null) return false;
            float u = CableUnspoolSeconds(cableJob.Route.Count);
            float t = cableJob.Elapsed;
            if (CableCrewCount() < EffectiveCableCrewSize || !CableCrewArrived()) phase = CableLayPhase.Walking;
            else if (t < CableHookupSeconds) phase = CableLayPhase.SourceHookup;
            else if (t < CableHookupSeconds + u) phase = CableLayPhase.Unspooling;
            else phase = CableLayPhase.TargetHookup;
            unspool01 = u <= 0f ? (t > 0f ? 1f : 0f) : Math.Min(1f, Math.Max(0f, (t - CableHookupSeconds) / u));
            return true;
        }

        /// <summary>One line for the label and the building menu.</summary>
        public string CableStatusText()
        {
            if (cableJob == null || !TryGetCableLay(out var phase, out _)) return "";
            string name = CableJobTargetName();
            int n = cableJob.Route.Count;
            // t476u: say why nothing is moving, so a confirmed job never looks like it didn't take.
            if (HazardPauseShifts > 0) return "Cable crew sheltering from the storm, laying resumes after it";
            if (!ColonistsWorking) return $"Cable crew stopped until Satisfaction reaches {MainGameData.WorkThreshold}";
            int crewNow = CableCrewCount();
            if (crewNow < EffectiveCableCrewSize)
                return $"Cable job waiting for free crew ({crewNow}/{EffectiveCableCrewSize} crew)";
            if (MainGameWorkday.OffDuty)
                return phase == CableLayPhase.Walking
                    ? "Cable crew off duty, they head out at the next work block"
                    : "Cable crew off duty, laying resumes at the next work block";
            switch (phase)
            {
                case CableLayPhase.Walking:
                {
                    float left = 0f;
                    foreach (var c in Roster) if (IsCableCrew(c)) left = Math.Max(left, c.WalkSecondsLeft);
                    return left > 0f
                        ? $"Cable crew walking out to the power source ({MainGameWalk.DurationText(left)})"
                        : "Cable crew walking out to the power source";
                }
                case CableLayPhase.SourceHookup: return "Hooking the cable up at the power source";
                case CableLayPhase.Unspooling: return $"Rolling out cable {cableJob.Laid}/{n} tiles";
                default: return $"Hooking the cable up at the {name}";
            }
        }

        /// <summary>Tiles a cable crew has reserved and not yet laid (nothing else may be placed there).</summary>
        public bool IsCableRouteTile(int tile)
        {
            if (cableJob == null || !cableJob.RouteSet.Contains(tile)) return false;
            for (int i = cableJob.Laid; i < cableJob.Route.Count; i++)
                if (cableJob.Route[i] == tile) return true;
            return false;
        }

        public bool IsCableCrew(MainGameColonist c) =>
            cableJob != null && c != null && c.State == ColonistState.Building
            && c.JobTile >= 0 && cableJob.RouteSet.Contains(c.JobTile);

        int CableCrewCount()
        {
            int n = 0;
            foreach (var c in Roster) if (IsCableCrew(c)) n++;
            return n;
        }

        string CableJobTargetName()
        {
            if (cableJob == null || cableJob.Target < 0 || cableJob.Target >= Board.Tiles.Count) return "building";
            var id = Board.At(cableJob.Target).Building;
            return id == MainGameBuildingId.CommandPost ? MainGameOutpostHub.HubName : MainGameData.Get(id).DisplayName;
        }

        // ── Sources ─────────────────────────────────────────────────────────

        /// <summary>A reactor that sits clear of the ship, Habitats and Commons (outside their exclusion rings).</summary>
        bool ReactorOutsideExclusion(MainGameTile t)
        {
            int ex = ReactorExclusionTiles(t.Building);
            for (int i = 0; i < Board.Tiles.Count; i++)
                if (IsExclusionGuarded(Board.At(i).Building) && Dist(t.Index, i) < ex) return false;
            return true;
        }

        bool GeneratorOrCampPath(int start, bool camp)
        {
            int reach = PowerReach();
            var q = new Queue<int>();
            var seen = new HashSet<int> { start };
            q.Enqueue(start);
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                var ct = Board.At(cur);
                if (ct.Building == MainGameBuildingId.None || ct.Broken) continue;
                if (cur != start && (IsGeneratorNow(ct) || (camp && ct.Building == MainGameBuildingId.CommandPost))) return true;
                foreach (var t in Board.Tiles)
                {
                    if (t.Building == MainGameBuildingId.None || t.Broken || seen.Contains(t.Index)) continue;
                    if (Dist(cur, t.Index) > reach || SiteOnTile(t.Index)) continue;
                    seen.Add(t.Index);
                    q.Enqueue(t.Index);
                }
            }
            return false;
        }

        /// <summary>
        /// kW grid: finished tiles a new line may start from. Camp (no generator yet): the Starship and anything already on the
        /// ship's grid. Otherwise anything on a grid with a generator or the Starship. A Starship line runs only to a generator grid.
        /// Never from the target's own grid.
        /// </summary>
        List<int> ConnectSources(int target, bool camp)
        {
            var list = new List<int>();
            var own = PowerGridAt(target);
            bool starship = Board.At(target).Building == MainGameBuildingId.CommandPost;
            foreach (var t in Board.Tiles)
            {
                if (t.Index == target || t.Building == MainGameBuildingId.None || t.Broken || SiteOnTile(t.Index)) continue;
                var g = PowerGridAt(t.Index);
                if (g == null || (own != null && g == own)) continue;
                if (IsReactor(t.Building) && !ReactorOutsideExclusion(t)) continue;
                bool hasGen = g.Generators.Count > 0;
                if (camp) { if (g.HasShip) list.Add(t.Index); continue; }
                if (starship) { if (hasGen) list.Add(t.Index); continue; }
                if (hasGen || g.HasShip) list.Add(t.Index);
            }
            return list;
        }

        bool AnyGeneratorOnBoard()
        {
            foreach (var t in Board.Tiles)
                if (IsGeneratorNow(t)) return true;
            return false;
        }

        /// <summary>A finished building that needs power and is not yet linked to a generator (or to the camp when none exists).</summary>
        public bool NeedsPowerConnection(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return false;
            var t = Board.At(tile);
            if (t.Building == MainGameBuildingId.None || t.Broken || SiteOnTile(tile)) return false;
            if (cableJob != null && cableJob.Target == tile) return false;
            // Starship power hookup (Brian t480u/t481u, approved 2026-12-11): the ship is a Connect Power target once a
            // real generator exists and it is not yet on a generator path. The camp never counts as its own source.
            if (t.Building == MainGameBuildingId.CommandPost) return AnyGeneratorOnBoard() && !HasGeneratorPath(tile);
            if (!MainGameData.Get(t.Building).NeedsPower) return false;
            // kW grid: hooked up means on a grid with the Starship or a generator.
            var g = PowerGridAt(tile);
            return g == null || (!g.HasShip && g.Generators.Count == 0);
        }

        /// <summary>
        /// Right-click menu copy when Connect Power is not offered: unfinished, already in reach, or not a consumer.
        /// Empty string means hide the Connect Power row (generators, empty tiles).
        /// </summary>
        public string ConnectPowerMenuHint(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return "";
            MainGameBuildingId id = Board.At(tile).Building;
            bool site = SiteOnTile(tile);
            if (site)
            {
                for (int i = 0; i < Board.Sites.Count; i++)
                    if (Board.Sites[i].Tile == tile) { id = Board.Sites[i].Id; break; }
            }
            if (id == MainGameBuildingId.CommandPost && !site) return StarshipPowerMenuLine(tile);
            if (id == MainGameBuildingId.None || !MainGameData.Get(id).NeedsPower) return "";
            if (site || Board.At(tile).Building == MainGameBuildingId.None)
                return "Finish construction first; the cord crew cables it once it is built.";
            if (cableJob != null && cableJob.Target == tile)
                return CableProgressTextFor(tile);
            if (NeedsPowerConnection(tile)) return "";
            return PowerLineFor(tile);
        }

        // ── Route ───────────────────────────────────────────────────────────

        List<int> NeighborsOfTile(int tile)
        {
            if (NeighborTilesFn != null) return NeighborTilesFn(tile);
            var list = new List<int>();
            foreach (var t in Board.Tiles)
                if (t.Index != tile && Dist(tile, t.Index) == 1) list.Add(t.Index);
            return list;
        }

        bool FreeForCable(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return false;
            var t = Board.At(tile);
            if (t.Building != MainGameBuildingId.None || SiteOnTile(tile) || IsCableRouteTile(tile)) return false;
            if (IsFootprintClaimed(tile)) return false;
            // Fix #4 (2026-12-19): an outpost has no Starship hull (hidden behind the landing pad / Command Center), but the
            // hidden hull's tiles were still blocked for cables, so runs near the hub failed or detoured.
            if (HullBlocked != null && HullBlocked(tile) && !MainGameOutpostHub.IsOutpost) return false;
            if (IsUnsurveyedPadOrDeposit(tile)) return false;
            if (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier || t.DepositLeft > 0) return false;
            return true;
        }

        /// <summary>Plan a line to <paramref name="target"/>. False with a plain reason when it can't be done.</summary>
        public bool PlanConnectPower(int target, out MainGameCablePlan plan, out string reason) =>
            PlanConnectPower(target, -1, out plan, out reason);

        /// <summary>Item 46: <paramref name="pickGrid"/> is a tile on the grid the player picked (-1 = nearest).</summary>
        public bool PlanConnectPower(int target, int pickGrid, out MainGameCablePlan plan, out string reason)
        {
            plan = null;
            reason = "";
            if (target < 0 || target >= Board.Tiles.Count || Board.At(target).Building == MainGameBuildingId.None)
            {
                reason = "Nothing to connect there.";
                return false;
            }
            bool starship = Board.At(target).Building == MainGameBuildingId.CommandPost;
            if (!starship && !MainGameData.Get(Board.At(target).Building).NeedsPower)
            {
                reason = "That building doesn't need a power line.";
                return false;
            }
            if (starship && !AnyGeneratorOnBoard() && !(cableJob != null))
            {
                reason = MainGameOutpostHub.Relabel("The Starship runs on its own battery until a generator exists. Build a Kilopower Unit, Windmill or Solar Array first.");
                return false;
            }
            if (cableJob != null)
            {
                reason = cableJob.Target == target
                    ? "A crew is already laying cable here."
                    : $"A cable crew is busy laying a line to the {CableJobTargetName()}.";
                return false;
            }
            bool camp = !AnyGeneratorOnBoard();
            if (!NeedsPowerConnection(target))
            {
                reason = starship ? "The Starship is already on generator power." : PowerLineFor(target);
                if (string.IsNullOrEmpty(reason)) reason = "Already connected to power.";
                return false;
            }
            var sources = ConnectSources(target, camp);
            if (sources.Count == 0)
            {
                reason = "Nothing to connect to yet. Build a Kilopower Unit, Windmill or Solar Array first.";
                return false;
            }

            if (pickGrid >= 0)
            {
                sources = FilterToGrid(sources, pickGrid);
                if (sources.Count == 0)
                {
                    reason = "That source can't be reached from here.";
                    return false;
                }
            }
            return RouteCable(target, sources, camp, out plan, out reason);
        }

        /// <summary>Item 46: the cheapest cable route from <paramref name="target"/> to any of <paramref name="sources"/>.</summary>
        bool RouteCable(int target, List<int> sources, bool camp, out MainGameCablePlan plan, out string reason)
        {
            plan = null;
            reason = "";
            int reach = PowerReach();
            int nearest = int.MaxValue;
            foreach (int s in sources) nearest = Math.Min(nearest, Dist(target, s));
            int radius = nearest * 2 + 8;

            // Dijkstra from the building outward; revealed, open ground is cheap, fog costs extra.
            var cost = new Dictionary<int, int>();
            var parent = new Dictionary<int, int>();
            var open = new SortedSet<(int cost, int tile)>();
            foreach (int n in NeighborsOfTile(target))
            {
                if (!FreeForCable(n)) continue;
                int c0 = StepCost(n);
                if (cost.TryGetValue(n, out int old) && old <= c0) continue;
                cost[n] = c0;
                parent[n] = -1;
                open.Add((c0, n));
            }
            int found = -1, expanded = 0;
            while (open.Count > 0 && expanded < ConnectPowerMaxExpand)
            {
                var cur = open.Min;
                open.Remove(cur);
                if (cost[cur.tile] != cur.cost) continue;
                expanded++;
                foreach (int s in sources)
                    if (Dist(cur.tile, s) <= reach) { found = cur.tile; break; }
                if (found >= 0) break;
                foreach (int n in NeighborsOfTile(cur.tile))
                {
                    if (!FreeForCable(n) || Dist(target, n) > radius) continue;
                    int c1 = cur.cost + StepCost(n);
                    if (cost.TryGetValue(n, out int old) && old <= c1) continue;
                    cost[n] = c1;
                    parent[n] = cur.tile;
                    open.Add((c1, n));
                }
            }
            if (found < 0)
            {
                reason = "No clear ground for a cable run. Something is blocking the way.";
                return false;
            }

            plan = new MainGameCablePlan { Target = target, CampOnly = camp };
            for (int t = found; t >= 0; t = parent[t]) plan.Route.Add(t); // source end first
            // Drop leading tiles at the building end that the next tile already reaches.
            while (plan.Route.Count >= 2 && Dist(plan.Route[plan.Route.Count - 2], target) <= reach)
                plan.Route.RemoveAt(plan.Route.Count - 1);
            plan.Source = sources[0];
            int bestD = int.MaxValue;
            foreach (int s in sources)
            {
                int d = Dist(plan.Route[0], s);
                if (d < bestD) { bestD = d; plan.Source = s; }
            }
            plan.Cost = CableMaterialsCost(plan.Route.Count); // ship cord first, then corp cord for Materials (t737u)
            plan.Seconds = CableLaySeconds(plan.Route.Count);
            return true;
        }

        int StepCost(int tile) => Board.At(tile).Revealed ? 10 : 16;

        // ── Start, crew, tick ───────────────────────────────────────────────

        List<MainGameColonist> PickCableCrew()
        {
            int need = EffectiveCableCrewSize;
            var picked = new List<MainGameColonist>(need);
            for (int i = 0; i < need; i++)
            {
                // Brian 2026-12-20: any idle colonist can lay cable when no builder is free, slowly.
                var c = PickFor(BuilderSlot, picked) ?? PickSubstitute(picked);
                if (c == null) return null;
                picked.Add(c);
            }
            return picked;
        }

        public bool TryStartConnectPower(int target, out string message) =>
            TryStartConnectPower(target, -1, false, out message);

        /// <summary>Item 46: start a line from the picked grid (-1 = nearest); <paramref name="link"/> joins two grids.</summary>
        public bool TryStartConnectPower(int target, int pickGrid, bool link, out string message)
        {
            MainGameCablePlan plan;
            bool planned = link
                ? PlanPowerLink(target, pickGrid, out plan, out message)
                : PlanConnectPower(target, pickGrid, out plan, out message);
            if (!planned) { NoteCableStartFailure(target, link, message); return false; } // t732u
            if (!ColonistsWorking)
            {
                message = $"The crew is stopped until Satisfaction reaches {MainGameData.WorkThreshold}.";
                NoteCableStartFailure(target, link, message); // t732u
                return false;
            }
            var crew = PickCableCrew();
            if (crew == null)
            {
                int free = 0;
                foreach (var c in Roster)
                    if (CanTakeNewJob(c)) free++;
                message = $"No cable crew free: Connect Power needs {EffectiveCableCrewSize} free crew (any idle colonist can lay cable, at 25% speed), {free} free {(EffectiveCableCrewSize == 1 ? "builder" : "builders")}"
                    + RefusersFor(BuilderSlot, null) + ".";
                NoteCableStartFailure(target, link, message); // t732u
                return false;
            }
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < plan.Cost)
            {
                message = $"Need {plan.Cost} Materials for {plan.Route.Count} tiles of cable (have {have}).";
                NoteCableStartFailure(target, link, message); // t732u
                return false;
            }
            PayForCable(plan.Route.Count, out int cordsUsed, out _);
            cableJob = new CableJob { Target = target, Route = new List<int>(plan.Route), ShipCords = cordsUsed };
            ClearCableNotice(); // t732u
            foreach (int t in cableJob.Route) cableJob.RouteSet.Add(t);
            // Brian t476u/t477u: the crew really walks out to the source end before any cable goes down (the job used to
            // start the hookup at once while the dots were still at the ship, so nobody was ever seen laying it).
            foreach (var c in crew)
                if (c.TrySetState(ColonistState.Building, Week, cableJob.Route[0])) StampBuilderArrival(c, cableJob.Route[0]);
            lastCableStatus = CableStatusText();
            message = $"{NameList(crew)} head out to lay {plan.Route.Count} tiles of cable to the {CableJobTargetName()} "
                + $"({MainGameWalk.DurationText(plan.Seconds)} of work once they reach the source, {CableCostText(plan.Route.Count)}).";
            MainGameRadioChatter.OnCableCrewOut(crew, CableJobTargetName(), plan.Route.Count);
            CableJobChanged?.Invoke();
            return true;
        }

        /// <summary>Refill the cable crew from idle builders (called when jobs are assigned).</summary>
        void TryCrewCableJob(List<string> log)
        {
            if (cableJob == null) return;
            int need = EffectiveCableCrewSize - CableCrewCount();
            int tile = cableJob.Route[0]; // the crew stays on the line; the dots follow the cable end from here
            while (need > 0)
            {
                var c = PickFor(BuilderSlot, null) ?? PickSubstitute(null);
                if (c == null) return;
                if (c.TrySetState(ColonistState.Building, Week, tile)) StampBuilderArrival(c, tile);
                need--;
            }
        }

        void ReleaseCableCrew()
        {
            foreach (var c in Roster)
                if (IsCableCrew(c)) c.TrySetState(ColonistState.Idle, Week);
        }

        string lastCableStatus = "";

        /// <summary>t476u: refresh the building label when the status line changes (walk done, off duty, waiting for crew).</summary>
        public void PollCableStatus()
        {
            if (cableJob == null) { lastCableStatus = ""; return; }
            string now = CableStatusText();
            if (now == lastCableStatus) return;
            lastCableStatus = now;
            // Only the status text changed (e.g. the walk-out countdown ticks down every second). Rebuilding every
            // ground cord here cost ~710 ms per tick; real job changes (start, lay, finish) still raise CableJobChanged.
            if (CableStatusTextChanged != null) CableStatusTextChanged.Invoke();
            else CableJobChanged?.Invoke();
        }

        void EndCableJob()
        {
            ReleaseCableCrew();
            cableJob = null;
            lastCableStatus = "";
            CableJobChanged?.Invoke();
        }

        void LayCableOn(int tile)
        {
            var t = Board.At(tile);
            if (t.Building != MainGameBuildingId.None || SiteOnTile(tile) || IsFootprintClaimed(tile)) return;
            t.Building = MainGameBuildingId.PowerCable;
            CableLaid?.Invoke(tile);
        }

        /// <summary>
        /// EndWeek pass: the week no longer lays cable (see <see cref="AdvanceCableJob"/>); it only cancels a job whose
        /// building is gone and tops the crew up from idle builders.
        /// </summary>
        void TickCableJob(List<string> log, bool advance)
        {
            if (cableJob == null) return;
            int target = cableJob.Target;
            if (target < 0 || target >= Board.Tiles.Count || Board.At(target).Building == MainGameBuildingId.None)
            {
                int unlaid = cableJob.Route.Count - cableJob.Laid;
                // Unlaid tiles were at the end of the line: give back the Materials paid for them first, then ship cord.
                int corpTiles = cableJob.Route.Count - cableJob.ShipCords;
                int corpBack = Math.Min(unlaid, corpTiles);
                int cordsBack = unlaid - corpBack;
                AddStock(MainGameResourceId.Minerals, corpBack * ConnectPowerCostPerTile);
                ReturnShipCords(cordsBack);
                log?.Add($"Cable job cancelled: the building is gone. {corpBack * ConnectPowerCostPerTile} Materials"
                    + (cordsBack > 0 ? $" and {cordsBack} ship cord tiles" : "") + " refunded.");
                EndCableJob();
                return;
            }
            if (CableCrewCount() < EffectiveCableCrewSize) TryCrewCableJob(log);
            if (!advance) return;
            if (HazardPauseShifts > 0)
                log?.Add("Cable laying paused — the crew is sheltering from the solar radiation storm.");
            else if (CableCrewCount() < EffectiveCableCrewSize)
                log?.Add($"Cable crew waited — needs {EffectiveCableCrewSize} free crew ({CableStatusText()}).");
        }

        /// <summary>
        /// Brian t461u: advance the cable job by <paramref name="seconds"/> of colony time (work hours only; the callers
        /// skip breaks and nights). Walk out first, then 30 s hookup, roll the spool out at 0.7 m/s, 30 s hookup, power on.
        /// Tiles go down as the spool passes them; the last one goes down with the final hookup so the building is
        /// powered only once the crew has plugged it in. True when the job finished (the caller re-checks the story).
        /// </summary>
        public bool AdvanceCableJob(float seconds)
        {
            if (cableJob == null || seconds <= 0f) return false;
            if (!ColonistsWorking || HazardPauseShifts > 0) return false;
            int target = cableJob.Target;
            if (target < 0 || target >= Board.Tiles.Count || Board.At(target).Building == MainGameBuildingId.None) return false;
            if (CableCrewCount() < EffectiveCableCrewSize) TryCrewCableJob(null);
            if (CableCrewCount() < EffectiveCableCrewSize || !CableCrewArrived()) return false;

            int n = cableJob.Route.Count;
            float spool = CableUnspoolSeconds(n);
            float total = spool + 2f * CableHookupSeconds;
            TryGetCableLay(out var phaseBefore, out _);
            int laidBefore = cableJob.Laid;
            cableJob.Elapsed = Math.Min(total, cableJob.Elapsed + seconds * CableCrewSpeed());

            bool done = cableJob.Elapsed >= total - 1e-4f;
            int want = 0;
            if (cableJob.Elapsed > CableHookupSeconds)
                want = (int)Math.Min(n, Math.Floor((cableJob.Elapsed - CableHookupSeconds) / spool * n + 1e-6));
            if (!done) want = Math.Min(want, n - 1);
            else want = n;
            while (cableJob.Laid < want) LayCableOn(cableJob.Route[cableJob.Laid++]);

            string name = CableJobTargetName();
            if (done)
            {
                MarkPowerDirty();
                rtLog.Add($"{CableProgressText(n, n)} — the {name} is connected to power.");
                MainGameRadioChatter.OnPowerConnected(name);
                RecordCableRun(cableJob.Route); // item 46: Disconnect takes up this run as one piece
                EndCableJob();
                AssignJobs(null);
                DrainAutoCableQueue();
                return true;
            }
            TryGetCableLay(out var phaseNow, out _);
            if (laidBefore * 2 < n && cableJob.Laid * 2 >= n)
                MainGameRadioChatter.OnCableProgress(name, cableJob.Laid, n);
            if (cableJob.Laid != laidBefore || phaseNow != phaseBefore) CableJobChanged?.Invoke();
            return false;
        }

        // ── Save / reset ────────────────────────────────────────────────────

        // ── HGW-197: Auto-queue cabling for newly finished generators & powered buildings ──

        public const int AutoCableMaxTiles = 16;
        readonly List<int> autoCableQueue = new();

        public void TryAutoCableOnFinished(int tile, List<string> log = null) => TryAutoCableOnFinished(tile, log, false);

        void TryAutoCableOnFinished(int tile, List<string> log, bool quiet)
        {
            if (!RealtimeClock) return;
            if (tile < 0 || tile >= Board.Tiles.Count) return;
            var t = Board.At(tile);
            if (t.Building == MainGameBuildingId.None
                || t.Building == MainGameBuildingId.CommandPost
                || t.Building == MainGameBuildingId.PowerCable
                || t.Broken || SiteOnTile(tile) || IsUnplugged(tile))
                return;

            EnsurePowerSolved();
            bool isGen = IsGeneratorTile(t) && GeneratorOffShipGrid(tile);
            bool isConsumer = !isGen && MainGameData.Get(t.Building).NeedsPower && NeedsPowerConnection(tile);
            if (!isGen && !isConsumer) return;

            if (cableJob != null)
            {
                if (cableJob.Target != tile && !autoCableQueue.Contains(tile))
                    autoCableQueue.Add(tile);
                return;
            }

            int ship = ShipTile();
            MainGameCablePlan plan;
            string reason;
            bool ok;
            if (isGen)
            {
                if (ship < 0) return;
                ok = PlanPowerLink(tile, ship, out plan, out reason);
            }
            else
            {
                ok = PlanConnectPower(tile, out plan, out reason);
            }

            string bName = BuildingNameOn(tile);
            // Fix #4: outposts have a small crew, so the cable builder is often busy when a building finishes. That used to
            // drop the auto-cable for good. Queue it and start it as soon as a cable builder is free.
            if (ok && plan != null && plan.Route.Count > 0 && AutoCableCloseEnough(tile, plan)
                && ShipCordsLeft >= plan.Route.Count && !CableCrewAvailableForAuto())
            {
                if (!autoCableQueue.Contains(tile)) autoCableQueue.Add(tile);
                if (!quiet) PowerNote($"{bName} finished: auto-cabling queued until a cable builder is free.");
                return;
            }
            if (ok && plan != null && plan.Route.Count > 0)
            {
                if (AutoCableCloseEnough(tile, plan) && ShipCordsLeft >= plan.Route.Count)
                {
                    if (TryStartConnectPower(tile, isGen ? ship : -1, isGen, out string startMsg))
                    {
                        string note = $"Auto-cabling {bName} to {(isGen ? "Ship Grid" : "power")} ({plan.Route.Count} tiles, ship cords).";
                        log?.Add(note);
                        PowerNote(note);
                        MainGamePowerCableVisuals.Refresh(MainGameController.Instance);
                    }
                    else if (cableJob == null && !autoCableQueue.Contains(tile))
                    {
                        // HGW-314: a failed start used to drop the auto-cable for good.
                        autoCableQueue.Add(tile);
                    }
                    return;
                }
                string why = ShipCordsLeft < plan.Route.Count
                    ? $"needs {plan.Route.Count} cable tiles ({ShipCordsLeft} ship cords left)"
                    : $"{plan.Route.Count} cable tiles to the grid (farther than {AutoCableMaxTiles} tiles and more than {AutoCableNearTiles} hexes away)";
                if (!quiet) PowerNote($"{bName} finished — not auto-cabled ({why}). Click Apply Best Power Route or right-click to cable.");
            }
            else if (!string.IsNullOrEmpty(reason))
            {
                if (!quiet) PowerNote($"{bName} finished — needs cable ({reason}).");
            }
        }

        /// <summary>
        /// HGW-314 (Brian 2026-12-23: "The game is supposed to set up cabling when its close enough to the power source."):
        /// close enough = the cable run is at most AutoCableMaxTiles, OR the building stands within AutoCableNearTiles
        /// hexes of the grid it links to. A short hop whose run detours (around the Starship hull, which cables cannot
        /// cross, or around other buildings) used to be refused as "too far" and never cabled.
        /// The cord crew still walks out and lays every tile of the run.
        /// </summary>
        public const int AutoCableNearTiles = 6;

        bool AutoCableCloseEnough(int tile, MainGameCablePlan plan)
        {
            if (plan == null || plan.Route.Count == 0) return false;
            if (plan.Route.Count <= AutoCableMaxTiles) return true;
            int near = plan.Source >= 0 ? Dist(tile, plan.Source) : int.MaxValue;
            return near <= AutoCableNearTiles;
        }

        /// <summary>HGW-314: queue a finished building/generator for the cord crew (used by Apply Best Power Route).</summary>
        public void QueueAutoCable(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return;
            if (cableJob != null && cableJob.Target == tile) return;
            if (!autoCableQueue.Contains(tile)) autoCableQueue.Add(tile);
        }

        public int AutoCableQueueCount => autoCableQueue.Count;

        // Best Power Routing (Brian 2026-12-24: "Can you just fix best power routing?"): cable jobs the player asked
        // Best Power Routing for. Unlike auto-cabling they are not limited to nearby buildings, but they still go
        // through TryStartConnectPower, so the cord crew walks out and lays every tile (never linked silently) and the
        // normal ship cord / Materials cost is paid. Each entry: (tile, pick grid or -1, link two grids).
        readonly List<(int tile, int pick, bool link)> bestRouteQueue = new();

        public void QueueBestRouteCable(int tile, int pick, bool link)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return;
            if (cableJob != null && cableJob.Target == tile) return;
            foreach (var q in bestRouteQueue) if (q.tile == tile) return;
            bestRouteQueue.Add((tile, pick, link));
        }

        public int BestRouteQueueCount => bestRouteQueue.Count;

        /// <summary>True once the tile is on a grid with the Starship or, for a consumer, with any generator.</summary>
        bool BestRouteTargetDone(int tile, bool link)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return true;
            var t = Board.At(tile);
            if (t.Building == MainGameBuildingId.None || t.Broken || IsUnplugged(tile)) return true;
            EnsurePowerSolved();
            if (IsGeneratorTile(t)) return !GeneratorOffShipGrid(tile);
            if (!link) return !NeedsPowerConnection(tile);
            int ship = ShipTile();
            var g = PowerGridAt(tile);
            var sg = ship >= 0 ? PowerGridAt(ship) : null;
            return g != null && sg != null && g == sg;
        }

        void DrainBestRouteQueue()
        {
            int guard = 0;
            while (cableJob == null && bestRouteQueue.Count > 0 && guard++ < 32)
            {
                var q = bestRouteQueue[0];
                bestRouteQueue.RemoveAt(0);
                if (BestRouteTargetDone(q.tile, q.link)) continue;
                int pick = q.pick;
                if (q.link && pick >= 0 && !PlanPowerLink(q.tile, pick, out _, out _)) pick = -1;
                if (TryStartConnectPower(q.tile, pick, q.link, out string msg))
                {
                    PowerNote("Best Power Routing: " + msg);
                    MainGamePowerCableVisuals.Refresh(MainGameController.Instance);
                    return;
                }
                // No free crew, crew stopped, or not enough Materials / ship cords yet: keep it and retry later.
                if (msg != null && (msg.IndexOf("crew", StringComparison.OrdinalIgnoreCase) >= 0
                    || msg.IndexOf("Materials", StringComparison.OrdinalIgnoreCase) >= 0
                    || msg.IndexOf("Satisfaction", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    bestRouteQueue.Insert(0, q);
                    return;
                }
                // No route at all: tell the player instead of leaving it stuck silently.
                if (!string.IsNullOrEmpty(msg)) PowerNote($"{BuildingNameOn(q.tile)} could not be cabled: {msg}");
            }
        }

        bool CableCrewAvailableForAuto()
        {
            if (!ColonistsWorking) return false;
            int free = 0;
            // HGW-306: any idle colonist can lay cable (PickCableCrew uses substitutes), so count them all.
            foreach (var c in Roster)
                if (CanTakeNewJob(c)) free++;
            return free >= EffectiveCableCrewSize;
        }

        /// <summary>Fix #4: retry auto-cables that waited for a free cable builder (called from the real-time builder tick).</summary>
        public void RetryQueuedAutoCables()
        {
            if (cableJob != null || !RealtimeClock) return;
            DrainBestRouteQueue(); // Best Power Routing requests go before plain auto-cables
            if (cableJob != null) return;
            RecoverMissedAutoCables(); // HGW-306: the queue is not saved, so re-find finished buildings left uncabled
            if (autoCableQueue.Count == 0) return;
            if (!CableCrewAvailableForAuto()) return;
            DrainAutoCableQueue();
        }

        // HGW-306: autoCableQueue lives only in memory. A save/load or camp switch dropped buildings that were
        // "queued until a cable builder is free", and nothing ever cabled them afterwards. Every few seconds, look for
        // finished generators off the ship grid and finished buildings with no power line, and queue them again.
        readonly HashSet<int> autoCableRecoverSeen = new();
        int autoCableRecoverPolls;

        readonly HashSet<int> autoCableSiteTiles = new();

        void RecoverMissedAutoCables()
        {
            if (++autoCableRecoverPolls < 6) return; // the builder-site poll runs about twice a second
            autoCableRecoverPolls = 0;
            autoCableSiteTiles.Clear();
            foreach (var site in Board.Sites) autoCableSiteTiles.Add(site.Tile);
            BeginPowerSolvePin();
            try
            {
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var t = Board.At(i);
                if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.CommandPost
                    || t.Building == MainGameBuildingId.PowerCable || t.Broken || autoCableSiteTiles.Contains(i) || IsUnplugged(i))
                { autoCableRecoverSeen.Remove(i); continue; }
                EnsurePowerSolved();
                bool isGen = IsGeneratorTile(t) && GeneratorOffShipGrid(i);
                bool isConsumer = !isGen && MainGameData.Get(t.Building).NeedsPower && NeedsPowerConnection(i);
                if (!isGen && !isConsumer) { autoCableRecoverSeen.Remove(i); continue; }
                if (autoCableQueue.Contains(i)) continue;
                // HGW-314: keep re-checking (about every 3 s) instead of only once, so a building whose first try
                // failed (pad blocking the route, cords short, crew pulled away) is cabled once that clears.
                bool again = !autoCableRecoverSeen.Add(i);
                TryAutoCableOnFinished(i, null, again);
                if (cableJob != null) { MarkPowerDirty(); break; }
            }
            }
            finally { EndPowerSolvePin(); }
        }

        void DrainAutoCableQueue()
        {
            while (cableJob == null && autoCableQueue.Count > 0)
            {
                int next = autoCableQueue[0];
                autoCableQueue.RemoveAt(0);
                TryAutoCableOnFinished(next, null);
            }
        }

        void ResetConnectPowerForNewRun()
        {
            cableJob = null;
            autoCableQueue.Clear();
            bestRouteQueue.Clear();
            ResetPowerRouting();
        }

        public void CaptureConnectPowerInto(MainGameColonySnapshot s)
        {
            if (s == null) return;
            CapturePowerRoutingInto(s);
            s.cableJobActive = cableJob != null;
            s.cableJobTarget = cableJob != null ? cableJob.Target : -1;
            s.cableJobRoute = cableJob != null ? cableJob.Route.ToArray() : new int[0];
            s.cableJobLaid = cableJob != null ? cableJob.Laid : 0;
            s.cableJobElapsed = cableJob != null ? cableJob.Elapsed : -1f;
            s.cableJobShipCords = cableJob != null ? cableJob.ShipCords : 0;
        }

        /// <summary>Old slots (no fields) load with no job. Tiles are mapped like the rest of the snapshot.</summary>
        public void RestoreConnectPowerFrom(MainGameColonySnapshot s, Func<int, int> map)
        {
            cableJob = null;
            autoCableQueue.Clear();
            bestRouteQueue.Clear();
            RestorePowerRoutingFrom(s, map);
            if (s == null || !s.cableJobActive || s.cableJobRoute == null || s.cableJobRoute.Length == 0) return;
            int target = map != null ? map(s.cableJobTarget) : s.cableJobTarget;
            if (target < 0 || target >= Board.Tiles.Count || Board.At(target).Building == MainGameBuildingId.None) return;
            var job = new CableJob { Target = target };
            foreach (int old in s.cableJobRoute)
            {
                int t = map != null ? map(old) : old;
                if (t < 0 || t >= Board.Tiles.Count) return;
                job.Route.Add(t);
                job.RouteSet.Add(t);
            }
            job.Laid = Math.Clamp(s.cableJobLaid, 0, job.Route.Count - 1);
            job.ShipCords = Math.Clamp(s.cableJobShipCords, 0, job.Route.Count);
            // Older slots (laid by the week) carry no elapsed time: start the roll-out where the tiles already are.
            float spool = CableUnspoolSeconds(job.Route.Count);
            job.Elapsed = s.cableJobElapsed >= 0f
                ? s.cableJobElapsed
                : (job.Laid > 0 ? CableHookupSeconds + spool * job.Laid / job.Route.Count : 0f);
            job.Elapsed = Math.Min(job.Elapsed, spool + 2f * CableHookupSeconds - 1f);
            cableJob = job;
        }
    }
}
