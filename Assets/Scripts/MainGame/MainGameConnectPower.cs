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
        public int Shifts;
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
        public const int ConnectPowerTilesPerShift = 3;
        public const int ConnectPowerCrewSize = 2;
        const int ConnectPowerMaxExpand = 3000;

        sealed class CableJob
        {
            public int Target;
            public List<int> Route = new();
            public HashSet<int> RouteSet = new();
            public int Laid;
        }

        CableJob cableJob;

        /// <summary>Game layer: tile indexes next to a tile (registers cells as needed). Null falls back to registered tiles at distance 1.</summary>
        public Func<int, List<int>> NeighborTilesFn;
        /// <summary>Game layer: a cable segment was laid on this tile (spawn its model).</summary>
        public Action<int> CableLaid;
        /// <summary>Game layer: the job started, advanced, finished or was cancelled (refresh the progress label).</summary>
        public Action CableJobChanged;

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

        public string CableProgressTextFor(int target) =>
            TryGetCableProgress(target, out int l, out int t) ? CableProgressText(l, t) : "";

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

        string CableJobTargetName() =>
            cableJob != null && cableJob.Target >= 0 && cableJob.Target < Board.Tiles.Count
                ? MainGameData.Get(Board.At(cableJob.Target).Building).DisplayName
                : "building";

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

        /// <summary>Finished tiles a new line may start from: running generators and anything already on a generator path.</summary>
        List<int> ConnectSources(int target, bool camp)
        {
            var list = new List<int>();
            foreach (var t in Board.Tiles)
            {
                if (t.Index == target || t.Building == MainGameBuildingId.None || t.Broken || SiteOnTile(t.Index)) continue;
                if (camp)
                {
                    if (t.Building == MainGameBuildingId.CommandPost) list.Add(t.Index);
                    continue;
                }
                if (IsReactor(t.Building) && !ReactorOutsideExclusion(t)) continue;
                if (IsGeneratorNow(t) || (t.Building != MainGameBuildingId.CommandPost && HasGeneratorPath(t.Index)))
                    list.Add(t.Index);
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
            if (!MainGameData.Get(t.Building).NeedsPower) return false;
            if (cableJob != null && cableJob.Target == tile) return false;
            if (AnyGeneratorOnBoard()) return !GeneratorOrCampPath(tile, false);
            return !GeneratorOrCampPath(tile, true);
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
            if (id == MainGameBuildingId.None || !MainGameData.Get(id).NeedsPower) return "";
            if (site || Board.At(tile).Building == MainGameBuildingId.None)
                return "Finish construction first, then choose Connect Power.";
            if (NeedsPowerConnection(tile)) return "";
            if (cableJob != null && cableJob.Target == tile)
                return CableProgressTextFor(tile);
            return "Already connected to power.";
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
            if (HullBlocked != null && HullBlocked(tile)) return false;
            if (IsUnsurveyedPadOrDeposit(tile)) return false;
            if (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier || t.DepositLeft > 0) return false;
            return true;
        }

        /// <summary>Plan a line to <paramref name="target"/>. False with a plain reason when it can't be done.</summary>
        public bool PlanConnectPower(int target, out MainGameCablePlan plan, out string reason)
        {
            plan = null;
            reason = "";
            if (target < 0 || target >= Board.Tiles.Count || Board.At(target).Building == MainGameBuildingId.None)
            {
                reason = "Nothing to connect there.";
                return false;
            }
            if (!MainGameData.Get(Board.At(target).Building).NeedsPower)
            {
                reason = "That building doesn't need a power line.";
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
                reason = "Already connected to power.";
                return false;
            }
            var sources = ConnectSources(target, camp);
            if (sources.Count == 0)
            {
                reason = "Nothing to connect to yet. Build a Kilopower Unit, Windmill or Solar Array first.";
                return false;
            }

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
            plan.Cost = plan.Route.Count * ConnectPowerCostPerTile;
            plan.Shifts = (plan.Route.Count + ConnectPowerTilesPerShift - 1) / ConnectPowerTilesPerShift;
            return true;
        }

        int StepCost(int tile) => Board.At(tile).Revealed ? 10 : 16;

        // ── Start, crew, tick ───────────────────────────────────────────────

        List<MainGameColonist> PickCableCrew()
        {
            var picked = new List<MainGameColonist>(ConnectPowerCrewSize);
            for (int i = 0; i < ConnectPowerCrewSize; i++)
            {
                var c = PickFor(BuilderSlot, picked);
                if (c == null) return null;
                picked.Add(c);
            }
            return picked;
        }

        public bool TryStartConnectPower(int target, out string message)
        {
            if (!PlanConnectPower(target, out var plan, out message)) return false;
            if (!ColonistsWorking)
            {
                message = $"The crew is stopped until Satisfaction reaches {MainGameData.WorkThreshold}.";
                return false;
            }
            var crew = PickCableCrew();
            if (crew == null)
            {
                int free = 0;
                foreach (var c in Roster)
                    if (CanTakeNewJob(c) && (c.Traits & BuilderSlot) != 0) free++;
                message = $"No cable crew free: Connect Power needs {ConnectPowerCrewSize} free builders, {free} free"
                    + RefusersFor(BuilderSlot, null) + ".";
                return false;
            }
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < plan.Cost || !TrySpendStock(MainGameResourceId.Minerals, plan.Cost))
            {
                message = $"Need {plan.Cost} Materials for {plan.Route.Count} tiles of cable (have {have}).";
                return false;
            }
            cableJob = new CableJob { Target = target, Route = new List<int>(plan.Route) };
            foreach (int t in cableJob.Route) cableJob.RouteSet.Add(t);
            foreach (var c in crew) c.TrySetState(ColonistState.Building, Week, cableJob.Route[0]);
            message = $"{NameList(crew)} head out to lay {plan.Route.Count} tiles of cable to the {CableJobTargetName()} "
                + $"(~{plan.Shifts} week{(plan.Shifts == 1 ? "" : "s")}, {plan.Cost} Materials).";
            MainGameRadioChatter.OnCableCrewOut(crew, CableJobTargetName(), plan.Route.Count);
            CableJobChanged?.Invoke();
            return true;
        }

        /// <summary>Refill the cable crew from idle builders (called when jobs are assigned).</summary>
        void TryCrewCableJob(List<string> log)
        {
            if (cableJob == null) return;
            int need = ConnectPowerCrewSize - CableCrewCount();
            int tile = cableJob.Route[Math.Min(cableJob.Laid, cableJob.Route.Count - 1)];
            while (need > 0)
            {
                var c = PickFor(BuilderSlot, null);
                if (c == null) return;
                c.TrySetState(ColonistState.Building, Week, tile);
                need--;
            }
        }

        void ReleaseCableCrew()
        {
            foreach (var c in Roster)
                if (IsCableCrew(c)) c.TrySetState(ColonistState.Idle, Week);
        }

        void EndCableJob()
        {
            ReleaseCableCrew();
            cableJob = null;
            CableJobChanged?.Invoke();
        }

        void LayCableOn(int tile)
        {
            var t = Board.At(tile);
            if (t.Building != MainGameBuildingId.None || SiteOnTile(tile)) return;
            t.Building = MainGameBuildingId.PowerCable;
            CableLaid?.Invoke(tile);
        }

        void TickCableJob(List<string> log, bool advance)
        {
            if (cableJob == null) return;
            int target = cableJob.Target;
            string name = CableJobTargetName();
            if (target < 0 || target >= Board.Tiles.Count || Board.At(target).Building == MainGameBuildingId.None)
            {
                int unlaid = cableJob.Route.Count - cableJob.Laid;
                AddStock(MainGameResourceId.Minerals, unlaid * ConnectPowerCostPerTile);
                log?.Add($"Cable job cancelled: the building is gone. {unlaid * ConnectPowerCostPerTile} Materials refunded.");
                EndCableJob();
                return;
            }
            if (CableCrewCount() < ConnectPowerCrewSize) TryCrewCableJob(log);
            if (!advance) return;
            if (HazardPauseShifts > 0)
            {
                log?.Add("Cable laying paused — the crew is sheltering from the solar radiation storm.");
                return;
            }
            if (CableCrewCount() < ConnectPowerCrewSize)
            {
                log?.Add($"Cable crew waited — needs {ConnectPowerCrewSize} free builders ({CableProgressText(cableJob.Laid, cableJob.Route.Count)}).");
                return;
            }
            int n = Math.Min(ConnectPowerTilesPerShift, cableJob.Route.Count - cableJob.Laid);
            for (int i = 0; i < n; i++) LayCableOn(cableJob.Route[cableJob.Laid++]);
            if (cableJob.Laid >= cableJob.Route.Count)
            {
                log?.Add($"{CableProgressText(cableJob.Laid, cableJob.Route.Count)} — the {name} is connected to power.");
                MainGameRadioChatter.OnPowerConnected(name);
                EndCableJob();
                AssignJobs(null);
                return;
            }
            int next = cableJob.Route[cableJob.Laid];
            foreach (var c in Roster) if (IsCableCrew(c)) c.JobTile = next;
            log?.Add($"{CableProgressText(cableJob.Laid, cableJob.Route.Count)} to the {name}.");
            MainGameRadioChatter.OnCableProgress(name, cableJob.Laid, cableJob.Route.Count);
            CableJobChanged?.Invoke();
        }

        // ── Save / reset ────────────────────────────────────────────────────

        void ResetConnectPowerForNewRun() => cableJob = null;

        public void CaptureConnectPowerInto(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.cableJobActive = cableJob != null;
            s.cableJobTarget = cableJob != null ? cableJob.Target : -1;
            s.cableJobRoute = cableJob != null ? cableJob.Route.ToArray() : new int[0];
            s.cableJobLaid = cableJob != null ? cableJob.Laid : 0;
        }

        /// <summary>Old slots (no fields) load with no job. Tiles are mapped like the rest of the snapshot.</summary>
        public void RestoreConnectPowerFrom(MainGameColonySnapshot s, Func<int, int> map)
        {
            cableJob = null;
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
            cableJob = job;
        }
    }
}
