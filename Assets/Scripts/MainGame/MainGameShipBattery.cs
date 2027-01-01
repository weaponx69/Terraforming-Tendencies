using System;
using System.Collections.Generic;
using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Power in kilowatts (Brian t711u-t714u, approved 2026-12-16). One unit is 1 kW of steady power; stored energy is kWh
    /// and drains with the colony clock, never by the week.
    /// Grid: a building is on a grid only through something the player can see. A laid Power Cable links to other cables and
    /// to the Starship, generators and power-needing buildings within power reach (2 tiles, 3 with Longer Power Reach), and a
    /// Brian t737u (2026-12-16): nothing powers a neighbour on its own any more. A generator beside a building does NOT
    /// feed it until the player cables them (Connect Power or Link to another grid), so the player picks every hookup.
    /// Power-needing buildings never chain to each other on their own, and the Starship no longer powers every building
    /// on the map: a building runs only when its grid has a source with room for it.
    /// Sources: generators at their kW rating, and the Starship battery (1,200 kWh) on the grid the ship is on, while it has
    /// charge and no dust storm is on the camp. The ship rooms (Hydroponics Racks 2 kW each, Crew Quarters 3 kW each) are a
    /// load on the ship's grid. Overload: the Atmosphere Processor runs first, then the ship rooms, then other buildings
    /// oldest first, so the newest extras shut off. Generators feed first; the battery covers the rest, and spare generator
    /// power on the ship's grid recharges it.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public sealed class PowerGridInfo
        {
            public readonly List<int> Tiles = new();
            public readonly List<int> Generators = new();
            public readonly List<int> Consumers = new();
            public bool HasShip;
            public bool HasKilopower;
            /// <summary>kW the grid's generators make now (solar dark in a storm, scrammed reactors 0).</summary>
            public int GeneratorKw;
            /// <summary>kW of everything hooked up, running or not (ship rooms included).</summary>
            public int WantedKw;
            /// <summary>kW actually running.</summary>
            public int RunningKw;
            /// <summary>kW the ship battery is supplying now.</summary>
            public int BatteryKw;
            /// <summary>Generator kW left over once the running load is fed.</summary>
            public int SpareKw;
            public bool ShipRoomsOn;
        }

        // ── Battery state ────────────────────────────────────────────────

        /// <summary>Charge left in kWh.</summary>
        public double ShipBatteryKwh { get; private set; } = MainGameData.ShipBatteryCapacityKwh;
        bool shipBatteryLowWarned;
        bool shipBatteryEmptyNoted;
        readonly List<string> pendingPowerNotes = new();

        /// <summary>The ship battery can feed its grid: charge left and no dust storm on the camp.</summary>
        public bool ShipBatteryOnline => !SolarDarkened && ShipBatteryKwh > 0.0001;

        public int ShipBatteryPercent =>
            (int)Math.Round(100.0 * Math.Clamp(ShipBatteryKwh, 0, MainGameData.ShipBatteryCapacityKwh) / MainGameData.ShipBatteryCapacityKwh);

        /// <summary>Legacy whole-number view of the charge (kWh, rounded). Older tests and probes read it.</summary>
        public int ShipBattery => (int)Math.Round(ShipBatteryKwh);

        void ResetShipBattery()
        {
            ShipBatteryKwh = MainGameData.ShipBatteryCapacityKwh;
            shipBatteryLowWarned = false;
            shipBatteryEmptyNoted = false;
            pendingPowerNotes.Clear();
            powerSig = long.MinValue;
        }

        /// <summary>Tests and probes: set the charge in kWh.</summary>
        public void DebugSetShipBattery(double kwh) => ShipBatteryKwh = Math.Clamp(kwh, 0, MainGameData.ShipBatteryCapacityKwh);

        // ── Grid solve (cached on a cheap signature) ─────────────────────

        readonly List<PowerGridInfo> powerGrids = new();
        readonly Dictionary<int, PowerGridInfo> powerGridOf = new();
        readonly HashSet<int> poweredTiles = new();
        long powerSig = long.MinValue;

        /// <summary>kW a finished building draws (0 for generators, cables and buildings with no power need).</summary>
        public static int LoadKwFor(MainGameBuildingId id) => MainGameData.PowerLoadKw(id);

        /// <summary>kW the fitted ship rooms draw: Hydroponics Racks and Crew Quarters.</summary>
        public int ShipRoomsKw() =>
            HydroCompleteCount() * MainGameData.HydroRackPowerKw + CrewQuartersFittedCount() * MainGameData.CrewQuartersPowerKw;

        bool IsGridNode(MainGameTile t)
        {
            // HGW-180: a broken building stays on its grid (it makes and draws 0 kW) so a storm-damaged Windmill in a row of
            // touching generators no longer splits the grid in two.
            if (t == null || t.Building == MainGameBuildingId.None) return false;
            if (!IsPowerEndpointId(t.Building) && t.Building != MainGameBuildingId.PowerCable) return false;
            return !SiteOnTile(t.Index);
        }

        /// <summary>A building a cable visibly plugs into: the Starship, a generator, or a building that needs power.</summary>
        public static bool IsPowerEndpointId(MainGameBuildingId b)
        {
            if (b == MainGameBuildingId.None || b == MainGameBuildingId.PowerCable) return false;
            if (b == MainGameBuildingId.CommandPost) return true;
            var info = MainGameData.Get(b);
            return info.PowerOutput > 0 || info.NeedsPower;
        }

        /// <summary>
        /// True when tiles <paramref name="a"/> and <paramref name="b"/> are joined by a visible power link: a cable to a
        /// cable or endpoint in reach. Two buildings side by side are not joined until a cable joins them (Brian t737u).
        /// The cable visuals draw exactly these.
        /// </summary>
        public bool PowerLinked(int a, int b)
        {
            if (a == b || a < 0 || b < 0 || a >= Board.Tiles.Count || b >= Board.Tiles.Count) return false;
            var ta = Board.At(a);
            var tb = Board.At(b);
            if (!IsGridNode(ta) || !IsGridNode(tb)) return false;
            if (IsUnpluggedLink(a, b)) return false; // HGW-180: the player disconnected this building here
            int d = Dist(a, b);
            if (d <= 0 || d > PowerReach()) return false;
            bool ca = ta.Building == MainGameBuildingId.PowerCable;
            bool cb = tb.Building == MainGameBuildingId.PowerCable;
            if (ca && cb) return true;
            // Easier power hookups (Brian t771u, 2026-12-17): two finished generators on touching tiles share a link,
            // so a generator placed right beside a cabled generator joins that grid without its own cable.
            // A generator beside the Starship or a consumer still needs a cable (Brian t737u).
            if (!ca && !cb && d == 1 && IsGeneratorTile(ta) && IsGeneratorTile(tb)) return true;
            if (ca || cb)
            {
                int other = ca ? b : a;
                // While a crew is still laying toward a building, it is not plugged in yet.
                // Only the new run's own tiles stay unplugged; the target's existing links keep working.
                int cableTile = ca ? a : b;
                if (cableJob != null && cableJob.Target == other && cableJob.RouteSet.Contains(cableTile)) return false;
                return true;
            }
            return false;
        }

        /// <summary>A finished generator building (Kilopower, Windmill, Solar Array, reactor), even while dark or scrammed.</summary>
        bool IsGeneratorTile(MainGameTile t) =>
            t != null && t.Building != MainGameBuildingId.None && t.Building != MainGameBuildingId.PowerCable
            && t.Building != MainGameBuildingId.CommandPost && MainGameData.Get(t.Building).PowerOutput > 0 && IsGridNode(t);

        // ── Easier power hookups (Brian t771u, approved 2026-12-17) ─────────

        /// <summary>The Starship's tile, or -1.</summary>
        public int ShipTile()
        {
            int home = HomeTileIndex();
            return IsShipTile(home) ? home : -1;
        }

        /// <summary>A finished generator whose grid has neither the Starship nor any building that uses power.</summary>
        public bool GeneratorNotConnected(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count || !IsGeneratorTile(Board.At(tile))) return false;
            var g = PowerGridAt(tile);
            return g == null || (!g.HasShip && g.Consumers.Count == 0);
        }

        /// <summary>A finished generator that is not on the Starship's grid (unconnected, or feeding only a separate grid).</summary>
        public bool GeneratorOffShipGrid(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count || !IsGeneratorTile(Board.At(tile))) return false;
            int ship = ShipTile();
            if (ship < 0) return false;
            var g = PowerGridAt(tile);
            var sg = PowerGridAt(ship);
            return g == null || sg == null || g != sg;
        }

        /// <summary>Right-click menu status for a generator ("" when the tile is not a finished generator).</summary>
        public string GeneratorStatusLine(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count || !IsGeneratorTile(Board.At(tile))) return "";
            var g = PowerGridAt(tile);
            int kw = PowerFor(Board.At(tile));
            string name = BuildingNameOn(tile);
            if (GeneratorNotConnected(tile))
                return $"<color=#FF6B5A><b>NOT CONNECTED</b></color>: this {name} ({kw} kW) is not feeding the Starship or any building. Choose <b>Connect to Ship Grid</b>.";
            if (GeneratorOffShipGrid(tile))
                return $"<color=#FFB347><b>NOT ON THE SHIP GRID</b></color>: this {name} ({kw} kW) feeds a separate grid. Choose <b>Connect to Ship Grid</b> to add it to the Starship.";
            if (g != null && g.HasShip)
                return $"Connected to the Starship grid ({name} {kw} kW). Ship grid: {g.GeneratorKw} kW supply / {g.WantedKw} kW use.";
            return g != null ? $"Feeding a local grid ({g.GeneratorKw} kW supply / {g.WantedKw} kW use)." : "";
        }

        /// <summary>
        /// Single shared source of truth for colony and Ship Grid power math (HGW-197).
        /// Top HUD banner, POWER FORECAST, Best Power Routing, and Power Panel all read from this snapshot.
        /// </summary>
        public sealed class PowerSummary
        {
            public int ShipSupplyKw;
            public int ShipLoadKw;
            public int ShipRunningKw;
            public int ShipBatteryDrawKw;
            public int ShipSpareKw;
            public int ShipShortKw;
            public bool ShipHasGenerator;

            public int ColonySupplyKw;
            public int ColonyLoadKw;
            public int ColonyRunningKw;
            public int ColonyNetKw;
            public int ColonyShortKw;

            /// <summary>Deficit across grids that have a source (Ship Grid or a generator grid).</summary>
            public int SplitGridShortKw;
            /// <summary>Total kW of finished buildings that need power and are not cabled to any source.</summary>
            public int UncabledLoadKw;
            /// <summary>Total kW of finished generators not connected to the Starship or any consumer.</summary>
            public int UnconnectedGeneratorKw;
            /// <summary>Total spare kW on non-ship grids that have generators.</summary>
            public int OffShipSpareKw;
            /// <summary>Total kW lost to scrammed reactors right now.</summary>
            public int ScrammedLostKw;

            public readonly List<int> UnconnectedGenerators = new();
            public readonly List<int> UnconnectedConsumers = new();
            public readonly List<int> ScrammedReactors = new();
            public readonly List<int> BrokenGenerators = new();
        }

        PowerSummary cachedPowerSummary;
        long cachedPowerSummarySig = long.MinValue;
        int cachedPowerSettingsHash;
        bool cachedPowerSummaryValid;

        void PruneStalePowerSettings()
        {
            if (powerSettings.Count == 0) return;
            List<int> stale = null;
            foreach (var kv in powerSettings)
            {
                int tile = kv.Key;
                if (tile < 0 || tile >= Board.Tiles.Count || Board.At(tile).Building != kv.Value.Id)
                {
                    stale ??= new List<int>();
                    stale.Add(tile);
                }
            }
            if (stale == null) return;
            for (int i = 0; i < stale.Count; i++) powerSettings.Remove(stale[i]);
        }

        int PowerSettingsHash()
        {
            unchecked
            {
                int h = 17;
                foreach (var kv in powerSettings)
                {
                    h = h * 31 + kv.Key;
                    h = h * 31 + (kv.Value.Off ? 1 : 0);
                    h = h * 31 + (int)kv.Value.Id;
                }
                return h;
            }
        }

        public PowerSummary GetPowerSummary()
        {
            EnsurePowerSolved();
            PruneStalePowerSettings();
            int settingsHash = PowerSettingsHash();
            if (cachedPowerSummaryValid && cachedPowerSummary != null && cachedPowerSummarySig == powerSig && cachedPowerSettingsHash == settingsHash)
                return cachedPowerSummary;
            var s = new PowerSummary();
            var sg = ShipGrid();
            if (sg != null)
            {
                s.ShipSupplyKw = sg.GeneratorKw;
                s.ShipLoadKw = sg.WantedKw;
                s.ShipRunningKw = sg.RunningKw;
                s.ShipBatteryDrawKw = ShipBatteryOnline ? sg.BatteryKw : 0;
                s.ShipSpareKw = Math.Max(0, sg.GeneratorKw - sg.WantedKw);
                s.ShipShortKw = Math.Max(0, sg.WantedKw - sg.GeneratorKw);
                s.ShipHasGenerator = sg.Generators.Count > 0;
            }

            foreach (var g in powerGrids)
            {
                if (g.Tiles.Count == 0) continue;
                s.ColonySupplyKw += g.GeneratorKw;
                s.ColonyLoadKw += g.WantedKw;
                s.ColonyRunningKw += g.RunningKw;
                bool hasSource = g.HasShip || g.Generators.Count > 0;
                if (hasSource && g.WantedKw > g.GeneratorKw)
                    s.SplitGridShortKw += g.WantedKw - g.GeneratorKw;
                if (!g.HasShip && g.Generators.Count > 0)
                {
                    int spare = Math.Max(0, g.GeneratorKw - g.RunningKw);
                    s.OffShipSpareKw += spare;
                }
            }
            s.ColonyNetKw = s.ColonySupplyKw - s.ColonyLoadKw;
            s.ColonyShortKw = Math.Max(0, s.ColonyLoadKw - s.ColonySupplyKw);

            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.PowerCable || SiteOnTile(t.Index)) continue;
                if (IsReactor(t.Building) && t.ScramLeft > 0)
                {
                    s.ScrammedReactors.Add(t.Index);
                    s.ScrammedLostKw += MainGameData.Get(t.Building).PowerOutput;
                }
                if (IsGeneratorTile(t))
                {
                    if (t.Broken) s.BrokenGenerators.Add(t.Index);
                    else if (GeneratorNotConnected(t.Index))
                    {
                        s.UnconnectedGenerators.Add(t.Index);
                        s.UnconnectedGeneratorKw += PowerFor(t);
                    }
                }
                else if (MainGameData.Get(t.Building).NeedsPower && !t.Broken && !PowerSwitchedOff(t.Index) && !IsUnplugged(t.Index)
                    && NeedsPowerConnection(t.Index))
                {
                    s.UnconnectedConsumers.Add(t.Index);
                    s.UncabledLoadKw += LoadKwFor(t.Building);
                }
            }
            cachedPowerSummary = s;
            cachedPowerSummarySig = powerSig;
            cachedPowerSettingsHash = settingsHash;
            cachedPowerSummaryValid = true;
            return s;
        }

        public bool AnyReactorScrammed()
        {
            foreach (var t in Board.Tiles)
                if (IsReactor(t.Building) && t.ScramLeft > 0 && !SiteOnTile(t.Index)) return true;
            return false;
        }

        public string ReactorScramAlertText()
        {
            var sum = GetPowerSummary();
            if (sum.ScrammedReactors.Count == 0) return "";
            int idx = sum.ScrammedReactors[0];
            string name = BuildingNameOn(idx);
            int days = CycleDays(Board.At(idx).ScramLeft);
            string extra = sum.ScrammedReactors.Count > 1 ? $" (+{sum.ScrammedReactors.Count - 1} more)" : "";
            if (ScramAwaitingRestart() >= 0)
                return $"REACTOR SCRAMMED: {name}{extra} (0 kW). Choose Restart Reactor.";
            return $"REACTOR SCRAMMED: {name}{extra} (0 kW). Restarting (~{days}d).";
        }

        /// <summary>"30 kW supply / 46 kW use" for the Starship's grid, plus unconnected/scrammed generator status.</summary>
        public string ShipGridSupplyText()
        {
            var g = ShipGrid();
            if (g == null) return "";
            var sum = GetPowerSummary();
            string s = $"{sum.ShipSupplyKw} kW supply / {sum.ShipLoadKw} kW use";
            int loose = sum.UnconnectedGenerators.Count;
            if (loose > 0)
                s += loose == 1
                    ? $" · 1 generator NOT CONNECTED (+{sum.UnconnectedGeneratorKw} kW)"
                    : $" · {loose} generators NOT CONNECTED (+{sum.UnconnectedGeneratorKw} kW)";
            if (sum.ScrammedReactors.Count > 0)
                s += sum.ScrammedReactors.Count == 1 ? " · 1 reactor SCRAMMED" : $" · {sum.ScrammedReactors.Count} reactors SCRAMMED";
            return s;
        }

        long PowerSignature()
        {
            unchecked
            {
                long h = 1469598103934665603L;
                foreach (var t in Board.Tiles)
                {
                    if (t.Building == MainGameBuildingId.None) continue;
                    h = (h ^ t.Index) * 1099511628211L;
                    h = (h ^ (int)t.Building) * 1099511628211L;
                    h = (h ^ (t.Broken ? 1 : 0)) * 1099511628211L;
                    h = (h ^ (t.ScramLeft > 0 ? 1 : 0)) * 1099511628211L;
                    h = (h ^ t.UpgradeTier) * 1099511628211L;
                }
                foreach (var s in Board.Sites) h = (h ^ (s.Tile + 7919)) * 1099511628211L;
                h = (h ^ Board.Tiles.Count) * 1099511628211L;
                h = (h ^ (SolarDarkened ? 3 : 5)) * 1099511628211L;
                h = (h ^ (ShipBatteryKwh > 0.0001 ? 11 : 13)) * 1099511628211L;
                h = (h ^ ShipRoomsKw()) * 1099511628211L;
                h = (h ^ (cableJob != null ? cableJob.Target + 100003 : 17)) * 1099511628211L;
                h = (h ^ PowerReach()) * 1099511628211L;
                h = (h ^ (unplugVersion + 31)) * 1099511628211L; // HGW-180
                return h;
            }
        }

        /// <summary>Forget the cached solve (call after changing tiles outside the usual paths).</summary>
        int powerSolvePinDepth;
        bool powerSolvePinDirty;

        internal void BeginPowerSolvePin()
        {
            if (powerSolvePinDepth++ == 0)
            {
                EnsurePowerSolved();
                powerSolvePinDirty = false;
            }
        }

        internal void EndPowerSolvePin()
        {
            if (powerSolvePinDepth > 0) powerSolvePinDepth--;
        }

        public void MarkPowerDirty() { powerSig = long.MinValue; powerSolvePinDirty = true; }

        void EnsurePowerSolved()
        {
            if (powerSolvePinDepth > 0 && !powerSolvePinDirty && powerSig != long.MinValue) return;
            long sig = PowerSignature();
            powerSolvePinDirty = false;
            if (sig == powerSig) return;
            powerSig = sig;
            SolvePower();
        }

        void SolvePower()
        {
            powerGrids.Clear();
            powerGridOf.Clear();
            poweredTiles.Clear();
            var nodes = new List<int>();
            foreach (var t in Board.Tiles)
                if (IsGridNode(t)) nodes.Add(t.Index);
            int home = HomeTileIndex();
            bool homeIsShip = home >= 0 && home < Board.Tiles.Count && Board.At(home).Building == MainGameBuildingId.CommandPost;
            var seen = new HashSet<int>();
            foreach (int start in nodes)
            {
                if (seen.Contains(start)) continue;
                var g = new PowerGridInfo();
                var q = new Queue<int>();
                q.Enqueue(start);
                seen.Add(start);
                while (q.Count > 0)
                {
                    int cur = q.Dequeue();
                    g.Tiles.Add(cur);
                    powerGridOf[cur] = g;
                    foreach (int n in nodes)
                    {
                        if (seen.Contains(n) || !PowerLinked(cur, n)) continue;
                        seen.Add(n);
                        q.Enqueue(n);
                    }
                }
                SolveGrid(g, homeIsShip ? home : -1);
                powerGrids.Add(g);
            }
        }

        void SolveGrid(PowerGridInfo g, int shipTile)
        {
            var loads = new List<(int tile, int kw, int prio)>();
            foreach (int i in g.Tiles)
            {
                var t = Board.At(i);
                if (t.Building == MainGameBuildingId.CommandPost && i == shipTile) g.HasShip = true;
                if (IsGeneratorNow(t))
                {
                    g.Generators.Add(i);
                    g.GeneratorKw += PowerFor(t);
                }
                if (t.Building == MainGameBuildingId.Kilopower && IsGeneratorNow(t)) g.HasKilopower = true;
                if (MainGameData.Get(t.Building).NeedsPower && !t.Broken) // HGW-180: a broken building draws nothing
                {
                    g.Consumers.Add(i);
                    int kw = LoadKwFor(t.Building);
                    loads.Add((i, kw, t.Building == MainGameBuildingId.Oxygen ? 0 : 2));
                }
            }
            int shipKw = g.HasShip ? ShipRoomsKw() : 0;
            if (g.HasShip && shipKw > 0) loads.Add((-1, shipKw, 1));
            // Item 46: switched-off loads drop out; then the processor, High/Normal/Low priority (ship rooms ahead of
            // buildings at the same priority), then oldest first (lower tile index = placed earlier).
            RoutingOrderLoads(loads, shipTile);
            int battery = g.HasShip && ShipBatteryOnline ? MainGameData.ShipBatteryMaxKw : 0;
            int avail = g.GeneratorKw + battery;
            int used = 0;
            foreach (var l in loads)
            {
                g.WantedKw += l.kw;
                if (used + l.kw > avail) continue;
                used += l.kw;
                if (l.tile < 0) g.ShipRoomsOn = true;
                else poweredTiles.Add(l.tile);
            }
            if (g.HasShip && shipKw <= 0) g.ShipRoomsOn = g.GeneratorKw > 0 || ShipBatteryOnline;
            g.RunningKw = used;
            g.BatteryKw = Math.Max(0, used - g.GeneratorKw);
            g.SpareKw = Math.Max(0, g.GeneratorKw - used);
        }

        /// <summary>The grid a tile is on, or null (not a finished power building or cable).</summary>
        public PowerGridInfo PowerGridAt(int tile)
        {
            EnsurePowerSolved();
            return powerGridOf.TryGetValue(tile, out var g) ? g : null;
        }

        /// <summary>The Starship's grid (the ship alone when nothing is hooked up).</summary>
        public PowerGridInfo ShipGrid()
        {
            int home = HomeTileIndex();
            return home >= 0 ? PowerGridAt(home) : null;
        }

        bool PoweredBySolve(int tile)
        {
            EnsurePowerSolved();
            return poweredTiles.Contains(tile);
        }

        bool ShipRoomsPoweredBySolve()
        {
            int home = HomeTileIndex();
            // No Starship tile (bare test boards): the ship rooms run on the battery alone.
            if (home < 0 || Board.At(home).Building != MainGameBuildingId.CommandPost) return ShipBatteryOnline;
            var g = ShipGrid();
            return g != null && g.ShipRoomsOn;
        }

        /// <summary>The Command Post is on a grid with a running generator.</summary>
        public bool ShipOnGeneratorPower()
        {
            var g = ShipGrid();
            return g != null && g.GeneratorKw > 0;
        }

        /// <summary>The Kilopower Unit is running on the Starship's grid.</summary>
        public bool KilopowerOnShipGrid()
        {
            var g = ShipGrid();
            return g != null && g.HasKilopower;
        }

        /// <summary>kW the battery supplies right now.</summary>
        public int ShipBatteryDrawKw()
        {
            var g = ShipGrid();
            return g != null && ShipBatteryOnline ? g.BatteryKw : 0;
        }

        /// <summary>kW of spare generator power going into the battery right now (0 when full).</summary>
        public int ShipBatteryChargeKw()
        {
            if (ShipBatteryKwh >= MainGameData.ShipBatteryCapacityKwh - 0.0001) return 0;
            var g = ShipGrid();
            if (g == null || g.SpareKw <= 0) return 0;
            return Math.Min(g.SpareKw, MainGameData.ShipBatteryMaxKw);
        }

        /// <summary>Hours of charge left at today's draw, or -1 when nothing is drawing.</summary>
        public double ShipBatteryHoursLeft()
        {
            int d = ShipBatteryDrawKw();
            if (d <= 0) return -1;
            return ShipBatteryKwh / d;
        }

        // Legacy names kept for older tests and probes (now kW and hours, not building-weeks).
        public int ShipBatteryLoad() => ShipBatteryDrawKw();
        public int ShipBatteryDrainPerWeek() => ShipBatteryDrawKw();
        public int ShipRechargePerWeek() => ShipBatteryChargeKw();
        public int ShipSparePower() { var g = ShipGrid(); return g != null && g.GeneratorKw > 0 ? g.SpareKw : 0; }
        public int ShipBatteryWeeksLeft() { double h = ShipBatteryHoursLeft(); return h < 0 ? -1 : (int)Math.Ceiling(h); }

        /// <summary>The low-battery warning is due: about a day of charge left and the Kilopower not on the ship's grid.</summary>
        public bool ShipBatteryLowNow()
        {
            if (KilopowerOnShipGrid()) return false;
            double h = ShipBatteryHoursLeft();
            return h >= 0 && h <= MainGameData.ShipBatteryLowHours && ShipBatteryKwh > 0.0001;
        }

        // ── Clock ────────────────────────────────────────────────────────

        /// <summary>
        /// Drain or charge the ship battery for <paramref name="hours"/> of colony time. Called every frame by the colony clock
        /// (MainGameTimeLapse.AdvanceGameSeconds); unit-test colonies without the real-time clock settle 168 h at End Week.
        /// </summary>
        public void AdvancePowerHours(double hours)
        {
            AdvanceSupplyConvoys(); // PR B: convoys move with every clock step, in continuous game time
            if (hours > 0 && !ContractCancelled) { float d = (float)(hours / 24.0); AdvanceCrewDeployments(d); AdvancePreventionStreaks(d); AdvanceQrfTeams(d); }
            if (hours <= 0 || ContractCancelled) return;
            EnsurePowerSolved();
            var g = ShipGrid();
            if (g == null) return;
            double before = ShipBatteryKwh;
            int draw = ShipBatteryOnline ? g.BatteryKw : 0;
            if (draw > 0)
                ShipBatteryKwh = Math.Max(0, ShipBatteryKwh - draw * hours);
            else
            {
                int up = ShipBatteryChargeKw();
                if (up > 0) ShipBatteryKwh = Math.Min(MainGameData.ShipBatteryCapacityKwh, ShipBatteryKwh + up * hours);
            }

            if (ShipBatteryKwh <= 0.0001)
            {
                ShipBatteryKwh = 0;
                if (!shipBatteryEmptyNoted && before > 0)
                {
                    shipBatteryEmptyNoted = true;
                    PowerNote(MainGameData.ShipBatteryEmptyNote);
                    MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Warning, "ship-battery-empty", null, null,
                        MainGameData.ShipBatteryEmptyNote);
                }
                return;
            }
            if (ShipBatteryKwh > 1) shipBatteryEmptyNoted = false;
            if (before < MainGameData.ShipBatteryCapacityKwh - 0.0001 && ShipBatteryKwh >= MainGameData.ShipBatteryCapacityKwh - 0.0001)
                PowerNote(MainGameData.ShipBatteryFullNote);

            if (ShipBatteryLowNow())
            {
                if (!shipBatteryLowWarned)
                {
                    shipBatteryLowWarned = true;
                    PowerNote(MainGameData.ShipBatteryLowNote);
                    MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Warning, "ship-battery-low", null, null,
                        MainGameData.ShipBatteryLowNote);
                }
            }
            else
            {
                double h = ShipBatteryHoursLeft();
                if (KilopowerOnShipGrid() || h < 0 || h > MainGameData.ShipBatteryLowHours * 2) shipBatteryLowWarned = false;
            }
        }

        void PowerNote(string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            // Brian t725u: battery notes used to wait in the log for the 7-day report (an 8 s corner note). Show them now.
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(s);
            if (RealtimeClock) rtLog.Add(s);
            else pendingPowerNotes.Add(s);
        }

        /// <summary>End Week: the weekly-lump colony (tests) settles 168 h here; the real-time clock already drained it.</summary>
        void SettleShipBattery(List<string> log)
        {
            if (!RealtimeClock) AdvancePowerHours(168);
            if (pendingPowerNotes.Count > 0)
            {
                log?.AddRange(pendingPowerNotes);
                pendingPowerNotes.Clear();
            }
        }

        // ── Text ─────────────────────────────────────────────────────────

        public static string HoursLeftText(double hours)
        {
            if (hours <= 0.0001) return "empty (0 h)";
            if (hours < 1) return "under 1 h left";
            if (hours < 48) return $"{Math.Floor(hours):0} h left";
            return $"{hours / 24.0:0.0} days left";
        }

        /// <summary>HGW-407: duration for "runs out in about ..." sentences, without the trailing "left".</summary>
        public static string DrainLeftText(double hours)
        {
            if (hours <= 0.0001) return "0 h";
            if (hours < 1) return "under 1 h";
            if (hours < 48) return $"{Math.Floor(hours):0} h";
            return $"{hours / 24.0:0.0} days";
        }

        static string Kwh(double kwh) => $"{Math.Round(kwh):#,0} kWh";

        /// <summary>HUD text, e.g. "Ship battery 1,150 kWh (96%) · 10 kW draw · 4.8 days left".</summary>
        public string ShipBatteryStatus()
        {
            string head = ShipBatteryKwh <= 0.0001
                ? "Ship battery empty (0 kWh)"
                : $"Ship battery {Kwh(ShipBatteryKwh)} ({ShipBatteryPercent}%)";
            int up = ShipBatteryChargeKw();
            if (ShipOnGeneratorPower())
            {
                if (ShipBatteryKwh >= MainGameData.ShipBatteryCapacityKwh - 0.0001)
                    return $"Ship battery {Kwh(ShipBatteryKwh)} full · on generator power";
                int drawG = ShipBatteryDrawKw();
                if (drawG > 0) return ShipBatteryKwh <= 0.0001
                    ? $"{head} · generator short {drawG} kW"
                    : $"{head} · generator short {drawG} kW · {HoursLeftText(ShipBatteryHoursLeft())}";
                return up > 0 ? $"{head} · recharging +{up} kW" : $"{head} · on generator power, no spare kW to recharge";
            }
            if (ShipBatteryKwh <= 0.0001) return head;
            if (SolarDarkened) return $"{head} · offline in the storm";
            int draw = ShipBatteryDrawKw();
            if (draw <= 0) return $"{head} · no draw";
            string s = $"{head} · {draw} kW draw · {HoursLeftText(ShipBatteryHoursLeft())}";
            return ShipBatteryLowNow() ? s + " · LOW: connect the Kilopower" : s;
        }

        string BuildingNameOn(int tile)
        {
            var id = Board.At(tile).Building;
            return id == MainGameBuildingId.CommandPost ? MainGameOutpostHub.HubName : MainGameData.Get(id).DisplayName;
        }

        /// <summary>Right-click menu line for a finished building: which grid it is on and whether it runs.</summary>
        public string PowerLineFor(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return "";
            var t = Board.At(tile);
            var info = MainGameData.Get(t.Building);
            if (!info.NeedsPower) return "";
            string offLine = SwitchedOffLine(tile); // item 46
            if (offLine.Length > 0) return offLine;
            int kw = LoadKwFor(t.Building);
            if (t.Broken) return $"BROKEN: uses no power until it is repaired ({kw} kW when running).";
            if (IsUnplugged(tile) && NeedsPowerConnection(tile))
                return $"DISCONNECTED: you unplugged this ({kw} kW). Choose Connect Power to run it from another source, or Plug back in.";
            var g = PowerGridAt(tile);
            if (g == null || (!g.HasShip && g.Generators.Count == 0))
                return $"NO POWER: needs {kw} kW and is not hooked up. Choose Connect Power.";
            bool on = PoweredBySolve(tile);
            string src = SourceText(g);
            if (on) return $"Running on {src} ({kw} kW).";
            if (g.HasShip && !ShipBatteryOnline && g.GeneratorKw <= 0)
                return SolarDarkened
                    ? $"NO POWER: hooked up to the Starship, but the ship battery is offline in the storm ({kw} kW)."
                    : $"NO POWER: hooked up to the Starship, but the ship battery is empty ({kw} kW).";
            // HGW-180: say plainly that every source on the grid shares one pool, and point at Best Power Routing.
            int availKw = g.GeneratorKw + (g.HasShip && ShipBatteryOnline ? MainGameData.ShipBatteryMaxKw : 0);
            string storm = g.HasShip && SolarDarkened ? " The ship battery is offline in the storm." : "";
            return $"NO POWER: {src} is overloaded: {availKw} kW supply vs {g.WantedKw} kW use ({Math.Max(0, g.WantedKw - availKw)} kW short), so this {kw} kW load is off.{storm} "
                + "All sources on one grid share one pool, so more hookups add no kW. Choose Best Power Routing.";
        }

        string SourceText(PowerGridInfo g)
        {
            // HGW-180: "3 Windmills + 3 Kilopower Units", not every name repeated.
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (int i in g.Generators)
            {
                string n = BuildingNameOn(i);
                if (!counts.ContainsKey(n)) { counts[n] = 0; order.Add(n); }
                counts[n]++;
            }
            var names = new List<string>();
            foreach (string n in order) names.Add(counts[n] == 1 ? n : $"{counts[n]} {n}s");
            if (g.HasShip && (g.BatteryKw > 0 || names.Count == 0)) names.Add("the Starship battery");
            if (names.Count == 0) return "no source";
            return string.Join(" + ", names);
        }

        /// <summary>Right-click menu line for the Starship: battery, what is hooked up, and where its power comes from.</summary>
        string StarshipPowerMenuLine(int tile)
        {
            if (cableJob != null && cableJob.Target == tile) return CableProgressTextFor(tile);
            var sb = new StringBuilder(ShipBatteryStatus());
            var g = ShipGrid();
            if (g != null)
            {
                var parts = new List<string>();
                foreach (int i in g.Consumers)
                    parts.Add($"{BuildingNameOn(i)} {LoadKwFor(Board.At(i).Building)} kW{(PoweredBySolve(i) ? "" : " (off)")}");
                int rooms = ShipRoomsKw();
                if (rooms > 0) parts.Add($"ship rooms {rooms} kW{(g.ShipRoomsOn ? "" : " (off)")}");
                sb.Append("\nHooked up to the ship: ").Append(parts.Count > 0 ? string.Join(", ", parts) : "nothing yet");
                foreach (int i in g.Generators)
                    sb.Append($"\nOn this grid: {BuildingNameOn(i)} {PowerFor(Board.At(i))} kW");
            }
            if (ShipOnGeneratorPower()) return MainGameOutpostHub.Relabel(sb.ToString());
            if (ActiveCampIndex != 0)
            {
                sb.Append(AnyGeneratorOnBoard()
                    ? "\nNot on generator power yet: choose Connect Power to run a cable to a generator."
                    : "\nBuild a power generator (Solar Array, Windmill, or Reactor), then Connect Power here to run the outpost off it.");
                return MainGameOutpostHub.Relabel(sb.ToString());
            }
            sb.Append(AnyGeneratorOnBoard()
                ? "\nNot on generator power yet: choose Connect Power to run a cable to a generator."
                : "\nDeploy the Kilopower Unit from the cargo hold; the cord crew cables it to the ship.");
            return sb.ToString();
        }

        /// <summary>
        /// Brian t725u: short reason for the floating NO POWER marker, from the same solve as <see cref="PowerLineFor"/>.
        /// "" when the building runs.
        /// </summary>
        public string NoPowerShortReason(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return "";
            var t = Board.At(tile);
            if (!MainGameData.Get(t.Building).NeedsPower) return "";
            if (PowerSwitchedOff(tile)) return "SWITCHED OFF"; // item 46
            if (t.Broken) return ""; // HGW-180: broken, not a power problem
            if (PoweredBySolve(tile)) return "";
            var g = PowerGridAt(tile);
            if (g == null || (!g.HasShip && g.Generators.Count == 0)) return "NOT CABLED";
            if (g.HasShip && !ShipBatteryOnline && g.GeneratorKw <= 0)
                return SolarDarkened ? "STORM: SHIP OFFLINE" : "SHIP BATTERY EMPTY";
            return "OVERLOADED";
        }

        /// <summary>
        /// Brian t725u / t728u: lasting battery warning level while the ship battery is the source: 0 none,
        /// 1 at or below 50% or under 48 h left at the current draw (losing power fast), 2 at 24 h left, 3 at 6 h left,
        /// 4 empty. 0 while a generator on the ship's grid covers the load.
        /// </summary>
        public int ShipBatteryAlertLevel()
        {
            if (ContractCancelled) return 0;
            var g = ShipGrid();
            if (g == null || !g.HasShip) return 0;
            if (ShipBatteryKwh <= 0.0001) return g.GeneratorKw > 0 && g.RunningKw <= g.GeneratorKw ? 0 : 4;
            if (SolarDarkened) return 0;
            if (ShipBatteryDrawKw() <= 0) return 0; // on generator power, nothing drawing from the battery
            double h = ShipBatteryHoursLeft();
            if (h >= 0 && h <= 6.0) return 3;
            if (h >= 0 && h <= MainGameData.ShipBatteryLowHours) return 2;
            if (ShipBatteryPercent <= 50) return 1;
            if (h >= 0 && h < 48.0) return 1; // t728u: heavy net draw, under 2 days left even if the % is still high
            return 0;
        }

        /// <summary>t728u: compact top-row text, e.g. "BATT 62% · 62h" or "BATT 35% · 1.5d".</summary>
        public string ShipBatteryTopRowText()
        {
            if (ShipBatteryKwh <= 0.0001) return "BATT EMPTY";
            string s = $"BATT {ShipBatteryPercent}%";
            if (SolarDarkened) return s + " · storm";
            if (ShipBatteryChargeKw() > 0) return s + " · charging";
            double h = ShipBatteryHoursLeft();
            if (h < 0) return s;
            if (h < 48) return s + $" · {Math.Floor(h):0}h";
            return s + $" · {h / 24.0:0.#}d";
        }

        /// <summary>Text for the lasting battery warning ("" when <see cref="ShipBatteryAlertLevel"/> is 0).</summary>
        public string ShipBatteryAlertText()
        {
            int lvl = ShipBatteryAlertLevel();
            if (lvl == 0) return "";
            var sum = GetPowerSummary();
            string fix;
            if (sum.ScrammedReactors.Count > 0)
            {
                string rName = BuildingNameOn(sum.ScrammedReactors[0]);
                fix = ScramAwaitingRestart() >= 0
                    ? $"{rName} is SCRAMMED (0 kW) — choose Restart Reactor."
                    : $"{rName} is SCRAMMED (0 kW) — restart approved; link another generator or shed non-essential load.";
            }
            else if (!sum.ShipHasGenerator)
            {
                fix = AnyGeneratorOnBoard()
                    ? (GeneratorKwBeingCabled() > 0 || CableWorkPending(ShipTile())
                        ? "The cord crew is cabling a generator to the Starship."
                        : "Right-click the Starship and choose Connect Power to cable it to the Kilopower or another generator.")
                    : "Deploy the Kilopower Unit from the cargo hold; the cord crew cables it to the Starship.";
            }
            else if (sum.UnconnectedGenerators.Count > 0)
            {
                int gTile = sum.UnconnectedGenerators[0];
                int gKw = PowerFor(Board.At(gTile));
                fix = $"Link your idle {BuildingNameOn(gTile)} (+{gKw} kW) to the Ship Grid (click Apply Best Power Route).";
            }
            else if (sum.OffShipSpareKw > 0)
            {
                fix = $"Link your spare +{sum.OffShipSpareKw} kW generator grid to the Ship Grid (click Apply Best Power Route).";
            }
            else
            {
                fix = $"Build another generator ({sum.ShipSupplyKw} kW supply / {sum.ShipLoadKw} kW use, short {sum.ShipShortKw} kW).";
            }
            if (lvl == 4) return "SHIP BATTERY EMPTY: everything hooked up to the ship has no power. " + fix;
            string head = $"SHIP BATTERY {ShipBatteryPercent}%: {Kwh(ShipBatteryKwh)}, {ShipBatteryDrawKw()} kW draw, {HoursLeftText(ShipBatteryHoursLeft())}.";
            string rest = head.Substring("SHIP BATTERY ".Length);
            if (lvl == 3) return "SHIP BATTERY CRITICAL, " + rest + " " + fix;
            if (lvl == 2) return "SHIP BATTERY LOW, " + rest + " " + fix;
            return head + " " + fix;
        }

        /// <summary>Short always-on HUD readout, e.g. "SHIP BATTERY 62% · 7 kW draw · 4.4 days left".</summary>
        public string ShipBatteryReadout()
        {
            if (ShipBatteryKwh <= 0.0001)
            {
                var g0 = ShipGrid();
                bool covered = g0 != null && g0.GeneratorKw > 0 && g0.RunningKw <= g0.GeneratorKw;
                return covered ? "SHIP BATTERY empty · on generator power" : "SHIP BATTERY EMPTY (0 kWh)";
            }
            string head = $"SHIP BATTERY {ShipBatteryPercent}% · {Kwh(ShipBatteryKwh)}";
            if (SolarDarkened) return head + " · offline in the storm";
            int up = ShipBatteryChargeKw();
            if (up > 0) return head + $" · recharging +{up} kW";
            int draw = ShipBatteryDrawKw();
            if (draw <= 0) return head + (ShipOnGeneratorPower() ? " · on generator power" : " · no draw");
            return head + $" · {draw} kW draw · {HoursLeftText(ShipBatteryHoursLeft())}";
        }

        /// <summary>The battery readout with the ship grid's supply vs use (t771u), e.g. "... · 30 kW supply / 46 kW use".</summary>
        public string ShipBatteryReadoutWithGrid()
        {
            string s = ShipBatteryReadout();
            string grid = ShipGridSupplyText();
            return string.IsNullOrEmpty(grid) ? s : s + " · " + grid;
        }

        // ── Prologue power guide (Brian t713u) ───────────────────────────

        bool AnyFinishedNeedingHookup(MainGameBuildingId id)
        {
            foreach (var t in Board.Tiles)
                if (t.Building == id && !t.Broken && !SiteOnTile(t.Index) && NeedsPowerConnection(t.Index)) return true;
            return false;
        }

        bool ProcessorOnKilopowerOrWind()
        {
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Oxygen || t.Broken || SiteOnTile(t.Index)) continue;
                var g = PowerGridAt(t.Index);
                if (g == null) continue;
                foreach (int i in g.Generators)
                {
                    var b = Board.At(i).Building;
                    if (b != MainGameBuildingId.Solar) return true;
                }
            }
            return false;
        }

        /// <summary>The one power instruction for the current prologue step, or "" once the prologue is over.</summary>
        public string PowerGuideLine()
        {
            if (ContractCancelled || MainGameStep >= MainGameData.MainGameSteps) return "";
            if (ShipBatteryLowNow()) return MainGameData.ShipBatteryLowNote;
            switch (MainGameStep)
            {
                case 0:
                    // HGW-195: once the Kilopower is out of the hold or cabled to the ship, this line is stale;
                    // the Kilopower day-1 line (or nothing) takes over.
                    if (KilopowerOnShipGrid()) return "";
                    if (!KilopowerInCargo || CountFinished(MainGameBuildingId.Kilopower) > 0) return "";
                    foreach (var ks in Board.Sites)
                        if (ks.Id == MainGameBuildingId.Kilopower) return "";
                    return "The ship battery powers the camp for now. The Kilopower Unit is in the cargo hold.";
                case 1:
                case 2:
                {
                    if (AnyFinishedNeedingHookup(MainGameBuildingId.Aquifer))
                        return CableWorkPendingFor(MainGameBuildingId.Aquifer)
                            ? "The cord crew is cabling the Ice Aquifer."
                            : "The Ice Aquifer is not hooked up yet. Right-click it and choose Connect Power.";
                    bool procBuilt = CountFinished(MainGameBuildingId.Oxygen) > 0;
                    if (!procBuilt)
                    {
                        // HGW-407: don't tell the player to build what is already being built.
                        if (IsUnderConstruction(MainGameBuildingId.Oxygen))
                            return "The cord crew cables the processor once it is finished.";
                        if (CountFinished(MainGameBuildingId.Aquifer) > 0)
                            return "Build the Atmosphere Processor near the ship; the cord crew cables it once it is finished.";
                        return IsUnderConstruction(MainGameBuildingId.Aquifer)
                            ? "The Ice Aquifer is being built; the cord crew lays its cable on its own once it is finished."
                            : "Place the Ice Aquifer close to the ship; the cord crew lays its cable on its own once it is built.";
                    }
                    if (AnyFinishedNeedingHookup(MainGameBuildingId.Oxygen))
                        return CableWorkPendingFor(MainGameBuildingId.Oxygen)
                            ? "The cord crew is cabling the Atmosphere Processor."
                            : "Hook the Atmosphere Processor up to the ship: right-click it and choose Connect Power.";
                    if (!KilopowerOnShipGrid() || !ProcessorOnKilopowerOrWind())
                    {
                        if (CableWorkPendingFor(MainGameBuildingId.Kilopower) || CableWorkPendingFor(MainGameBuildingId.Oxygen))
                            return "The cord crew is finishing the power cables.";
                        if (CountSitesOf(MainGameBuildingId.Kilopower) > 0) return "";
                        if (CountFinished(MainGameBuildingId.Kilopower) == 0 && KilopowerInCargo) return "";
                        return "Put the Atmosphere Processor on the same grid as the Kilopower before the battery runs low. (Right-click a building, Connect Power.)";
                    }
                    if (MaterialsMineUnderConstruction)
                        return "The Deep-Core needs no power yet.";
                    if (HasFinishedMaterialsMine()) return "";
                    return "Build the Deep-Core on the Minerals pad. It does not need power yet.";
                }
                case 3:
                    if (!CrewQuartersJobActive && (DarkDomeBeds() > 0 || CountSitesOf(MainGameBuildingId.Habitat) > 0) && BedsReadyOrComing() >= MainGameData.BedsGoal) return "";
                    if (CrewQuartersJobActive && TotalBeds() < MainGameData.BedsGoal)
                        return "Crew Quarters draw power from the ship.";
                    return $"Fit Crew Quarters in the ship to reach 20 beds, or build a Modular Habitat Dome (needs {MainGameData.PowerLoadKw(MainGameBuildingId.Habitat)} kW — deploy another Kilopower if the grid is full).";
                case 4:
                    return "Keep the processor on Kilopower or a Windmill; Solar and the ship battery go dark in the storm.";
                default:
                    if (PowerBesideOxygen()) return ProjectedLoadKw() > ProjectedSupplyKw() - GeneratorKwUnderConstruction() || GetPowerSummary().ColonyShortKw > 0 ? "" : "Processor has power for the storm. A reactor can still shut down.";
                    return DustStormActive
                        ? "Storm: Solar and the ship battery are dark. Put the processor on Kilopower or a Windmill."
                        : "Put the processor on Kilopower or a Windmill before the storm.";
            }
        }

        // ── Save ─────────────────────────────────────────────────────────

        void CaptureShipBattery(MainGameColonySnapshot s)
        {
            s.shipBatteryKwh = (float)ShipBatteryKwh;
            s.shipBattery = (int)Math.Round(ShipBatteryKwh / MainGameData.ShipBatteryCapacityKwh * MainGameData.ShipBatteryStart);
            s.shipBatteryLowWarned = shipBatteryLowWarned;
            s.shipBatteryEmptyNoted = shipBatteryEmptyNoted;
        }

        /// <summary>kWh saves load as is; building-week saves scale to kWh; saves from before the battery start full.</summary>
        void ApplyShipBattery(MainGameColonySnapshot s)
        {
            if (s.shipBatteryKwh >= 0f)
                ShipBatteryKwh = Math.Min(MainGameData.ShipBatteryCapacityKwh, s.shipBatteryKwh);
            else if (s.shipBattery >= 0)
                ShipBatteryKwh = Math.Clamp(s.shipBattery, 0, MainGameData.ShipBatteryStart) * MainGameData.ShipBatteryCapacityKwh / MainGameData.ShipBatteryStart;
            else
                ShipBatteryKwh = MainGameData.ShipBatteryCapacityKwh;
            shipBatteryLowWarned = s.shipBattery >= 0 && s.shipBatteryLowWarned;
            shipBatteryEmptyNoted = s.shipBattery >= 0 && s.shipBatteryEmptyNoted;
            pendingPowerNotes.Clear();
            powerSig = long.MinValue;
        }
    }
}
