using System;
using System.Collections.Generic;
using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>Item 46: who keeps power first when a grid is short. The Atmosphere Processor always comes before all of these.</summary>
    public enum MainGamePowerPriority { High = 0, Normal = 1, Low = 2 }

    /// <summary>
    /// PK item 46, Player power routing (APPROVED 2026-12-16, Brian t726u + "All five").
    /// (1) Link grids: a finished generator, power building or the Starship that is already on a grid can run a cable to a
    ///     different grid; once laid, both grids are one and share their generators and the ship battery.
    /// (2) Pick the source: Connect Power and Link list the nearby grids, nearest first; the player picks which one to run from.
    /// (3) Disconnect: right-click a Power Cable and take up its whole run (half the Materials back), splitting the grids again.
    /// (4) Switch on/off and High/Normal/Low priority per building (and for the ship rooms). Overload order: processor, then
    ///     priority, ship rooms ahead of buildings at the same priority, then oldest first. Switched-off loads draw nothing.
    /// (5) Power panel (P): every grid with supply, use, battery and its loads, with the same switch and priority buttons.
    /// Saves: settings and cable runs are new fields; old slots load with everything on, Normal, and no recorded runs.
    /// </summary>
    public sealed partial class MainGameColony
    {
        sealed class PowerSetting
        {
            public MainGameBuildingId Id;
            public bool Off;
            public MainGamePowerPriority Priority = MainGamePowerPriority.Normal;
        }

        readonly Dictionary<int, PowerSetting> powerSettings = new();
        readonly List<List<int>> cableRuns = new();

        // ── Switch and priority ─────────────────────────────────────────────

        /// <summary>The setting for the building now on <paramref name="tile"/>; a setting left by a removed building is dropped.</summary>
        PowerSetting LivePowerSetting(int tile)
        {
            if (!powerSettings.TryGetValue(tile, out var s)) return null;
            if (tile < 0 || tile >= Board.Tiles.Count || Board.At(tile).Building != s.Id)
            {
                powerSettings.Remove(tile);
                return null;
            }
            return s;
        }

        PowerSetting EnsurePowerSetting(int tile)
        {
            var s = LivePowerSetting(tile);
            if (s != null) return s;
            s = new PowerSetting { Id = Board.At(tile).Building };
            powerSettings[tile] = s;
            return s;
        }

        bool IsShipTile(int tile) =>
            tile >= 0 && tile < Board.Tiles.Count && tile == HomeTileIndex() && Board.At(tile).Building == MainGameBuildingId.CommandPost;

        /// <summary>True when the player switched this building (or, on the Starship, the ship rooms) off.</summary>
        public bool PowerSwitchedOff(int tile) => LivePowerSetting(tile)?.Off ?? false;

        public MainGamePowerPriority PowerPriorityOf(int tile) => LivePowerSetting(tile)?.Priority ?? MainGamePowerPriority.Normal;

        public static string PriorityText(MainGamePowerPriority p) =>
            p == MainGamePowerPriority.High ? "High" : p == MainGamePowerPriority.Low ? "Low" : "Normal";

        /// <summary>A load the player may switch or rank: a finished power building other than the processor, or the ship rooms.</summary>
        public bool CanRoutePower(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return false;
            var t = Board.At(tile);
            if (t.Building == MainGameBuildingId.None || SiteOnTile(tile)) return false;
            if (IsShipTile(tile)) return ShipRoomsKw() > 0 || PowerSwitchedOff(tile);
            if (t.Building == MainGameBuildingId.Oxygen) return false;
            return MainGameData.Get(t.Building).NeedsPower;
        }

        string RoutingName(int tile) => IsShipTile(tile) ? "Ship rooms" : BuildingNameOn(tile);

        /// <summary>Switch a load on or off. Returns the note to show ("" when it can't be switched).</summary>
        public string TogglePowerSwitch(int tile)
        {
            if (!CanRoutePower(tile)) return "";
            var s = EnsurePowerSetting(tile);
            s.Off = !s.Off;
            MarkPowerDirty();
            return s.Off
                ? $"{RoutingName(tile)} switched off. It uses no power until you switch it on."
                : $"{RoutingName(tile)} switched on.";
        }

        /// <summary>Normal, then High, then Low, then back to Normal.</summary>
        public string CyclePowerPriority(int tile)
        {
            if (!CanRoutePower(tile)) return "";
            var s = EnsurePowerSetting(tile);
            s.Priority = s.Priority == MainGamePowerPriority.Normal ? MainGamePowerPriority.High
                : s.Priority == MainGamePowerPriority.High ? MainGamePowerPriority.Low
                : MainGamePowerPriority.Normal;
            MarkPowerDirty();
            return $"{RoutingName(tile)} power priority: {PriorityText(s.Priority)}.";
        }

        /// <summary>
        /// Called by SolveGrid. Drops switched-off loads, then orders the rest: the processor (SolveGrid tags it 0), then
        /// High, Normal, Low; at the same priority the ship rooms (tile -1) come before buildings, then oldest first.
        /// With every setting at its default this is the old order: processor, ship rooms, oldest first.
        /// </summary>
        void RoutingOrderLoads(List<(int tile, int kw, int prio)> loads, int shipTile)
        {
            for (int i = loads.Count - 1; i >= 0; i--)
            {
                int key = loads[i].tile < 0 ? shipTile : loads[i].tile;
                if (key >= 0 && PowerSwitchedOff(key)) loads.RemoveAt(i);
            }
            loads.Sort((x, y) => LoadRank(x.tile, x.prio, shipTile).CompareTo(LoadRank(y.tile, y.prio, shipTile)));
        }

        long LoadRank(int tile, int prio, int shipTile)
        {
            bool ship = tile < 0;
            int key = ship ? shipTile : tile;
            int p = prio == 0 ? 0 : 1 + (int)(key >= 0 ? PowerPriorityOf(key) : MainGamePowerPriority.Normal);
            return ((long)p * 2 + (ship ? 0 : 1)) * 10_000_000L + (ship ? 0 : tile);
        }

        /// <summary>Menu line for a switched-off building ("" when it is on).</summary>
        string SwitchedOffLine(int tile) =>
            PowerSwitchedOff(tile)
                ? $"OFF: you switched this off ({LoadKwFor(Board.At(tile).Building)} kW). Choose Power: OFF to switch it on."
                : "";

        // ── Link grids and pick the source ──────────────────────────────────

        /// <summary>Tiles on other grids a link cable may run to. One of the two grids must have a source.</summary>
        List<int> LinkSources(int target)
        {
            var list = new List<int>();
            var own = PowerGridAt(target);
            if (own == null) return list;
            bool ownHasSource = own.Generators.Count > 0 || own.HasShip;
            foreach (var t in Board.Tiles)
            {
                if (t.Index == target || t.Building == MainGameBuildingId.None || t.Broken || SiteOnTile(t.Index)) continue;
                var g = PowerGridAt(t.Index);
                if (g == null || g == own) continue;
                if (g.Generators.Count == 0 && !g.HasShip && g.Consumers.Count == 0) continue; // a loose cable end
                if (!ownHasSource && g.Generators.Count == 0 && !g.HasShip) continue;
                if (IsReactor(t.Building) && !ReactorOutsideExclusion(t)) continue;
                list.Add(t.Index);
            }
            return list;
        }

        /// <summary>Show "Link to another grid": a finished generator, power building or Starship already on a grid.</summary>
        public bool CanLinkGrid(int tile)
        {
            if (cableJob != null || tile < 0 || tile >= Board.Tiles.Count) return false;
            var t = Board.At(tile);
            if (t.Building == MainGameBuildingId.None || t.Broken || SiteOnTile(tile)) return false;
            if (!IsPowerEndpointId(t.Building)) return false;
            if (NeedsPowerConnection(tile)) return false; // Connect Power covers a building with no source yet
            return LinkSources(tile).Count > 0;
        }

        List<int> FilterToGrid(List<int> sources, int pickGrid)
        {
            if (pickGrid < 0) return sources;
            var g = PowerGridAt(pickGrid);
            if (g == null) return new List<int>();
            return sources.FindAll(s => PowerGridAt(s) == g);
        }

        public bool PlanPowerLink(int target, int pickGrid, out MainGameCablePlan plan, out string reason)
        {
            plan = null;
            reason = "";
            if (cableJob != null)
            {
                reason = $"A cable crew is busy laying a line to the {CableJobTargetName()}.";
                return false;
            }
            if (target < 0 || target >= Board.Tiles.Count || PowerGridAt(target) == null)
            {
                reason = "Finish this building first.";
                return false;
            }
            var sources = FilterToGrid(LinkSources(target), pickGrid);
            if (sources.Count == 0)
            {
                reason = pickGrid >= 0 ? "That grid can't be linked from here." : "There is no other grid to link to.";
                return false;
            }
            return RouteCable(target, sources, false, out plan, out reason);
        }

        public sealed class PowerSourceOption
        {
            /// <summary>A tile on the grid; pass it back as the pick.</summary>
            public int GridTile;
            public string Label;
            public int Tiles;
        }

        /// <summary>The grids a new line could run from, nearest first (at most 4).</summary>
        public List<PowerSourceOption> PowerSourceOptions(int target, bool link)
        {
            var list = new List<PowerSourceOption>();
            if (target < 0 || target >= Board.Tiles.Count) return list;
            var sources = link ? LinkSources(target) : ConnectSources(target, !AnyGeneratorOnBoard());
            var best = new Dictionary<PowerGridInfo, PowerSourceOption>();
            foreach (int s in sources)
            {
                var g = PowerGridAt(s);
                if (g == null) continue;
                int d = Dist(target, s);
                if (best.TryGetValue(g, out var o) && o.Tiles <= d) continue;
                best[g] = new PowerSourceOption { GridTile = s, Tiles = d, Label = GridLabel(g) };
            }
            list.AddRange(best.Values);
            list.Sort((a, b) => a.Tiles != b.Tiles ? a.Tiles.CompareTo(b.Tiles) : a.GridTile.CompareTo(b.GridTile));
            if (list.Count > 4) list.RemoveRange(4, list.Count - 4);
            return list;
        }

        /// <summary>Short grid name, e.g. "Starship + Kilopower Unit (10 kW)".</summary>
        public string GridLabel(PowerGridInfo g)
        {
            if (g == null) return "";
            var names = new List<string>();
            if (g.HasShip) names.Add(MainGameOutpostHub.HubName);
            int more = 0;
            foreach (int i in g.Generators)
            {
                if (names.Count >= 3) { more++; continue; }
                names.Add(BuildingNameOn(i));
            }
            if (names.Count == 0 && g.Consumers.Count > 0) names.Add(BuildingNameOn(g.Consumers[0]) + " (no source)");
            if (names.Count == 0) names.Add("Cable");
            string s = string.Join(" + ", names) + (more > 0 ? $" +{more}" : "");
            return g.GeneratorKw > 0 ? $"{s} ({g.GeneratorKw} kW)" : s;
        }

        // ── Cable runs and Disconnect ───────────────────────────────────────

        void RecordCableRun(List<int> route)
        {
            var run = new List<int>();
            foreach (int t in route)
                if (t >= 0 && t < Board.Tiles.Count && Board.At(t).Building == MainGameBuildingId.PowerCable) run.Add(t);
            if (run.Count > 0) cableRuns.Add(run);
        }

        /// <summary>The cable run a Power Cable tile belongs to. Lines laid before item 46: the cable tiles touching it.</summary>
        public List<int> CableRunAt(int tile)
        {
            var result = new List<int>();
            if (tile < 0 || tile >= Board.Tiles.Count || Board.At(tile).Building != MainGameBuildingId.PowerCable) return result;
            foreach (var run in cableRuns)
            {
                if (!run.Contains(tile)) continue;
                foreach (int t in run)
                    if (t >= 0 && t < Board.Tiles.Count && Board.At(t).Building == MainGameBuildingId.PowerCable) result.Add(t);
                return result;
            }
            var seen = new HashSet<int> { tile };
            var q = new Queue<int>();
            q.Enqueue(tile);
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                result.Add(cur);
                foreach (var t in Board.Tiles)
                {
                    if (t.Building != MainGameBuildingId.PowerCable || seen.Contains(t.Index) || Dist(cur, t.Index) != 1) continue;
                    if (InRecordedRun(t.Index)) continue;
                    seen.Add(t.Index);
                    q.Enqueue(t.Index);
                }
            }
            return result;
        }

        bool InRecordedRun(int tile)
        {
            foreach (var run in cableRuns) if (run.Contains(tile)) return true;
            return false;
        }

        public static int CableRunRefund(int tiles) => Math.Max(0, tiles) * ConnectPowerCostPerTile / 2;

        public bool CanDisconnectCable(int tile, out string why)
        {
            why = "";
            if (CableRunAt(tile).Count == 0) { why = "no cable here"; return false; }
            if (cableJob != null && cableJob.RouteSet.Contains(tile)) { why = "a crew is still laying it"; return false; }
            return true;
        }

        /// <summary>Take up the whole run through <paramref name="tile"/>: board tiles cleared, half the Materials back.</summary>
        public bool DisconnectCableRun(int tile, List<int> removed, out string message)
        {
            removed?.Clear();
            if (!CanDisconnectCable(tile, out string why))
            {
                message = "Can't disconnect: " + why + ".";
                return false;
            }
            var run = CableRunAt(tile);
            foreach (int t in run)
            {
                var c = Board.At(t);
                c.Building = MainGameBuildingId.None;
                c.Broken = false;
                c.RepairLeft = 0;
                c.BrokenBy = 0;
                removed?.Add(t);
            }
            var gone = new HashSet<int>(run);
            cableRuns.RemoveAll(r => r.Exists(gone.Contains));
            // Half back (t737u): ship cord tiles go back to the hold while it is below its starting stock, the rest as Materials.
            int half = Math.Max(0, run.Count) / 2;
            int cordsBack = Math.Min(half, Math.Max(0, StartingShipCords - ShipCordsLeft));
            ReturnShipCords(cordsBack);
            int refund = (half - cordsBack) * ConnectPowerCostPerTile + (run.Count % 2) * ConnectPowerCostPerTile / 2;
            if (refund > 0) AddStock(MainGameResourceId.Minerals, refund);
            MarkPowerDirty();
            StoryCheck(new List<string>());
            string back = cordsBack > 0 ? $"+{cordsBack} ship cord tiles" + (refund > 0 ? $", +{refund} Materials" : "") : $"+{refund} Materials";
            message = $"Cable disconnected: {run.Count} tiles taken up, {back}. The two ends are separate grids now.";
            return true;
        }

        // ── Power panel ─────────────────────────────────────────────────────

        public sealed class PowerPanelLoad
        {
            /// <summary>Tile to switch or rank (the Starship tile for the ship rooms; -1 when it can't be routed).</summary>
            public int Tile;
            public string Name;
            public int Kw;
            public bool Running;
            public bool SwitchedOff;
            public bool Processor;
            public MainGamePowerPriority Priority;
        }

        public sealed class PowerPanelGrid
        {
            public string Title;
            public string Line;
            public readonly List<PowerPanelLoad> Loads = new();
        }

        /// <summary>Every grid with a source or a load: the ship's grid first, loads in the order they get power.</summary>
        public List<PowerPanelGrid> PowerPanelGrids()
        {
            EnsurePowerSolved();
            var result = new List<PowerPanelGrid>();
            int home = HomeTileIndex();
            int shipTile = home >= 0 && home < Board.Tiles.Count && Board.At(home).Building == MainGameBuildingId.CommandPost ? home : -1;
            var grids = new List<PowerGridInfo>();
            foreach (var g in powerGrids)
                if (g.Tiles.Count > 0 && (g.HasShip || g.Generators.Count > 0 || g.Consumers.Count > 0)) grids.Add(g);
            grids.Sort((a, b) => a.HasShip != b.HasShip ? (a.HasShip ? -1 : 1) : a.Tiles[0].CompareTo(b.Tiles[0]));
            int n = 0;
            foreach (var g in grids)
            {
                n++;
                var pg = new PowerPanelGrid { Title = $"GRID {n}: {GridLabel(g)}" };
                var sb = new StringBuilder();
                sb.Append($"Supply {g.GeneratorKw} kW");
                if (g.HasShip) sb.Append(ShipBatteryOnline ? $" + ship battery {ShipBatteryPercent}%" : " (ship battery offline)");
                sb.Append($" · using {g.RunningKw} of {g.WantedKw} kW");
                if (g.HasShip && g.BatteryKw > 0) sb.Append($" · battery {HoursLeftText(ShipBatteryHoursLeft())}");
                else if (g.SpareKw > 0) sb.Append($" · {g.SpareKw} kW spare");
                pg.Line = sb.ToString();

                var loads = new List<(int tile, int kw, int prio)>();
                foreach (int i in g.Consumers)
                    loads.Add((i, LoadKwFor(Board.At(i).Building), Board.At(i).Building == MainGameBuildingId.Oxygen ? 0 : 2));
                int rooms = g.HasShip ? ShipRoomsKw() : 0;
                if (g.HasShip && rooms > 0) loads.Add((-1, rooms, 1));
                loads.Sort((x, y) => LoadRank(x.tile, x.prio, shipTile).CompareTo(LoadRank(y.tile, y.prio, shipTile)));
                foreach (var l in loads)
                {
                    int key = l.tile < 0 ? shipTile : l.tile;
                    pg.Loads.Add(new PowerPanelLoad
                    {
                        Tile = key,
                        Name = l.tile < 0 ? "Ship rooms (racks, bunks)" : BuildingNameOn(l.tile),
                        Kw = l.kw,
                        Running = l.tile < 0 ? g.ShipRoomsOn : poweredTiles.Contains(l.tile),
                        SwitchedOff = key >= 0 && PowerSwitchedOff(key),
                        Processor = l.prio == 0,
                        Priority = key >= 0 ? PowerPriorityOf(key) : MainGamePowerPriority.Normal
                    });
                }
                result.Add(pg);
            }
            return result;
        }

        // ── HGW-180: disconnect a building from its power links ────────────
        // Brian t803u: any building can be unplugged where it is (its links to nearby cables / touching generators are cut,
        // the cables stay for other buildings) and then cabled to another source. A new cable laid later links normally.

        readonly Dictionary<int, (MainGameBuildingId id, HashSet<int> links)> unplugged = new();
        int unplugVersion;

        /// <summary>Changes whenever a building is unplugged or plugged back in (cable visuals redraw on it).</summary>
        public int PowerUnplugVersion => unplugVersion;

        bool IsUnpluggedLink(int a, int b)
        {
            if (unplugged.Count == 0) return false;
            return UnplugHas(a, b) || UnplugHas(b, a);
        }

        bool UnplugHas(int building, int other) =>
            unplugged.TryGetValue(building, out var u) && Board.At(building).Building == u.id && u.links.Contains(other);

        /// <summary>The player unplugged this building (and it is still the same building).</summary>
        public bool IsUnplugged(int tile) =>
            tile >= 0 && tile < Board.Tiles.Count && unplugged.TryGetValue(tile, out var u) && Board.At(tile).Building == u.id;

        List<int> PowerLinksOf(int tile)
        {
            var list = new List<int>();
            foreach (var t in Board.Tiles)
                if (t.Index != tile && PowerLinked(tile, t.Index)) list.Add(t.Index);
            return list;
        }

        /// <summary>A finished building (not a cable or the Starship) that is linked to a cable or generator right now.</summary>
        public bool CanUnplugBuilding(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return false;
            if (cableJob != null && cableJob.Target == tile) return false;
            var t = Board.At(tile);
            if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.PowerCable || SiteOnTile(tile)) return false;
            if (t.Building == MainGameBuildingId.CommandPost || !IsPowerEndpointId(t.Building)) return false;
            return PowerLinksOf(tile).Count > 0;
        }

        /// <summary>Cut this building's power links. Returns the note ("" when nothing to cut).</summary>
        public string UnplugBuilding(int tile)
        {
            if (!CanUnplugBuilding(tile)) return "";
            var links = PowerLinksOf(tile);
            if (IsUnplugged(tile)) unplugged[tile].links.UnionWith(links);
            else unplugged[tile] = (Board.At(tile).Building, new HashSet<int>(links));
            unplugVersion++;
            MarkPowerDirty();
            return $"{BuildingNameOn(tile)} disconnected from its power grid. Choose Connect Power to run it from another source, or Plug back in.";
        }

        /// <summary>Undo <see cref="UnplugBuilding"/>. Returns the note ("" when it was not unplugged).</summary>
        public string PlugBackIn(int tile)
        {
            if (!unplugged.Remove(tile)) return "";
            unplugVersion++;
            MarkPowerDirty();
            return $"{BuildingNameOn(tile)} plugged back in.";
        }

        // ── Save / reset ────────────────────────────────────────────────────

        void ResetPowerRouting()
        {
            powerSettings.Clear();
            cableRuns.Clear();
            unplugged.Clear();
            unplugVersion++;
            MarkPowerDirty();
        }

        void CapturePowerRoutingInto(MainGameColonySnapshot s)
        {
            var tiles = new List<int>();
            var ids = new List<int>();
            var off = new List<int>();
            var prio = new List<int>();
            foreach (var kv in powerSettings)
            {
                if (kv.Key < 0 || kv.Key >= Board.Tiles.Count || Board.At(kv.Key).Building != kv.Value.Id) continue;
                if (!kv.Value.Off && kv.Value.Priority == MainGamePowerPriority.Normal) continue;
                tiles.Add(kv.Key);
                ids.Add((int)kv.Value.Id);
                off.Add(kv.Value.Off ? 1 : 0);
                prio.Add((int)kv.Value.Priority);
            }
            s.powerSetTiles = tiles.ToArray();
            s.powerSetIds = ids.ToArray();
            s.powerSetOff = off.ToArray();
            s.powerSetPriority = prio.ToArray();
            var runs = new List<int>();
            foreach (var r in cableRuns)
            {
                int added = 0;
                foreach (int t in r)
                {
                    if (t < 0 || t >= Board.Tiles.Count || Board.At(t).Building != MainGameBuildingId.PowerCable) continue;
                    runs.Add(t);
                    added++;
                }
                if (added > 0) runs.Add(-1);
            }
            s.cableRunTiles = runs.ToArray();
            var up = new List<int>();
            foreach (var kv in unplugged)
            {
                if (!IsUnplugged(kv.Key)) continue;
                foreach (int o in kv.Value.links) { up.Add(kv.Key); up.Add((int)kv.Value.id); up.Add(o); }
            }
            s.powerUnplugged = up.ToArray();
        }

        /// <summary>Old slots carry none of these: everything on, Normal priority, no recorded runs.</summary>
        void RestorePowerRoutingFrom(MainGameColonySnapshot s, Func<int, int> map)
        {
            powerSettings.Clear();
            cableRuns.Clear();
            unplugged.Clear();
            unplugVersion++;
            MarkPowerDirty();
            if (s == null) return;
            if (s.powerUnplugged != null)
                for (int i = 0; i + 2 < s.powerUnplugged.Length; i += 3)
                {
                    int b = map != null ? map(s.powerUnplugged[i]) : s.powerUnplugged[i];
                    int o = map != null ? map(s.powerUnplugged[i + 2]) : s.powerUnplugged[i + 2];
                    if (b < 0 || b >= Board.Tiles.Count || o < 0 || o >= Board.Tiles.Count) continue;
                    if (!unplugged.TryGetValue(b, out var u))
                    {
                        u = ((MainGameBuildingId)s.powerUnplugged[i + 1], new HashSet<int>());
                        unplugged[b] = u;
                    }
                    u.links.Add(o);
                }
            int n = s.powerSetTiles?.Length ?? 0;
            n = Math.Min(n, s.powerSetIds?.Length ?? 0);
            n = Math.Min(n, s.powerSetOff?.Length ?? 0);
            n = Math.Min(n, s.powerSetPriority?.Length ?? 0);
            for (int i = 0; i < n; i++)
            {
                int t = map != null ? map(s.powerSetTiles[i]) : s.powerSetTiles[i];
                if (t < 0 || t >= Board.Tiles.Count) continue;
                powerSettings[t] = new PowerSetting
                {
                    Id = (MainGameBuildingId)s.powerSetIds[i],
                    Off = s.powerSetOff[i] != 0,
                    Priority = (MainGamePowerPriority)Math.Clamp(s.powerSetPriority[i], 0, 2)
                };
            }
            if (s.cableRunTiles == null) return;
            var cur = new List<int>();
            foreach (int old in s.cableRunTiles)
            {
                if (old < 0)
                {
                    if (cur.Count > 0) cableRuns.Add(cur);
                    cur = new List<int>();
                    continue;
                }
                int t = map != null ? map(old) : old;
                if (t >= 0 && t < Board.Tiles.Count) cur.Add(t);
            }
            if (cur.Count > 0) cableRuns.Add(cur);
        }
    }
}
