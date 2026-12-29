using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 32 (b) reactor tiers (APPROVED 2026-12-05, Brian t81u). Tier 1 Kilopower Unit from the landing cargo hold,
    /// tier 2 the existing Small Nuclear Reactor, tier 3 the Colony Reactor. Each tier has an exclusion ring (no Command Post,
    /// Habitat Domes or Commons inside, either way round) and a wider caution ring (colonists housed outside the ship or
    /// operating a building inside it lose Satisfaction each End Shift). A conduct-only Power Cable links a far-sited reactor,
    /// a connected storm-proof source counts as storm power, and a rare dust-storm scram needs an Engineer to restart.
    /// Starting values, TBD after Play.
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>Brian t737u (2026-12-16): the landing cargo hold carries four Kilopower Units (NASA Mars reference mission, 40 kW).</summary>
        public const int KilopowerCargoUnits = 4;

        /// <summary>Legacy flag (one unit): true once every Kilopower is deployed.</summary>
        bool kilopowerDeployed;
        int kilopowerDeployedCount;

        /// <summary>Kilopower Units still in the cargo hold.</summary>
        public int KilopowerCargoLeft => Math.Max(0, KilopowerCargoUnits - kilopowerDeployedCount);

        public bool KilopowerInCargo => KilopowerCargoLeft > 0;

        void SyncKilopowerFlag() => kilopowerDeployed = kilopowerDeployedCount >= KilopowerCargoUnits;

        /// <summary>Scram roll in [0, 1). Tests replace it; null uses the colony's own random stream.</summary>
        public Func<double> ScramRoll;
        readonly Random scramRng = new Random();

        public static bool IsReactor(MainGameBuildingId id) =>
            id == MainGameBuildingId.Kilopower || id == MainGameBuildingId.SmallReactor || id == MainGameBuildingId.ColonyReactor;

        public static int ReactorTier(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Kilopower => 1,
            MainGameBuildingId.SmallReactor => 2,
            MainGameBuildingId.ColonyReactor => 3,
            _ => 0
        };

        public static int ReactorExclusionTiles(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Kilopower => MainGameData.KilopowerExclusionTiles,
            MainGameBuildingId.SmallReactor => MainGameData.SmallReactorExclusionTiles,
            MainGameBuildingId.ColonyReactor => MainGameData.ColonyReactorExclusionTiles,
            _ => 0
        };

        public static int ReactorCautionTiles(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Kilopower => MainGameData.KilopowerCautionTiles,
            MainGameBuildingId.SmallReactor => MainGameData.SmallReactorCautionTiles,
            MainGameBuildingId.ColonyReactor => MainGameData.ColonyReactorCautionTiles,
            _ => 0
        };

        public static int ReactorCautionLoss(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Kilopower => MainGameData.KilopowerCautionLoss,
            MainGameBuildingId.SmallReactor => MainGameData.SmallReactorCautionLoss,
            MainGameBuildingId.ColonyReactor => MainGameData.ColonyReactorCautionLoss,
            _ => 0
        };

        public static int ReactorScramPercent(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Kilopower => MainGameData.KilopowerScramPercent,
            MainGameBuildingId.SmallReactor => MainGameData.SmallReactorScramPercent,
            MainGameBuildingId.ColonyReactor => MainGameData.ColonyReactorScramPercent,
            _ => 0
        };

        public static int ReactorRestartShifts(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Kilopower => MainGameData.KilopowerRestartShifts,
            MainGameBuildingId.SmallReactor => MainGameData.SmallReactorRestartShifts,
            MainGameBuildingId.ColonyReactor => MainGameData.ColonyReactorRestartShifts,
            _ => 0
        };

        /// <summary>Long-stay buildings the exclusion ring keeps out (the Command Post's crew deck is shielded but still sited clear).</summary>
        public static bool IsExclusionGuarded(MainGameBuildingId id) =>
            id == MainGameBuildingId.CommandPost || id == MainGameBuildingId.Habitat || id == MainGameBuildingId.Commons;

        public bool IsScrammed(int tile) =>
            tile >= 0 && tile < Board.Tiles.Count && Board.At(tile).ScramLeft > 0 && IsReactor(Board.At(tile).Building);

        public int ReactorCount(MainGameBuildingId id) => CountFinished(id);

        // ── Run start / save ────────────────────────────────────────────────

        void ResetReactorsForNewRun()
        {
            kilopowerDeployed = false;
            kilopowerDeployedCount = 0;
            Unlocked.Add(MainGameBuildingId.Kilopower);
            Unlocked.Add(MainGameBuildingId.PowerCable);
            foreach (var t in Board.Tiles)
            {
                t.ScramLeft = 0;
                t.ScrammedThisStorm = false;
            }
        }

        public void CaptureReactorsInto(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.reactorTiersSeen = true;
            s.kilopowerDeployed = kilopowerDeployed;
        }

        public void RestoreReactorsFrom(MainGameColonySnapshot s)
        {
            // Counted from the map, so old one-unit saves simply have 4 minus what stands or is being built.
            kilopowerDeployedCount = Math.Min(KilopowerCargoUnits, CountOnMapOrSites(MainGameBuildingId.Kilopower));
            SyncKilopowerFlag();
            if (s == null || !s.reactorTiersSeen)
            {
                // Old slot (before item 32 (b)): the cargo hold still has the Kilopower, and the cable comes with it.
                Unlocked.Add(MainGameBuildingId.PowerCable);
                if (!kilopowerDeployed) Unlocked.Add(MainGameBuildingId.Kilopower);
            }
            if (KilopowerInCargo) Unlocked.Add(MainGameBuildingId.Kilopower);
            else Unlocked.Remove(MainGameBuildingId.Kilopower);
        }

        void OnReactorPlaced(MainGameBuildingId id)
        {
            if (id != MainGameBuildingId.Kilopower) return;
            kilopowerDeployedCount = Math.Min(KilopowerCargoUnits, kilopowerDeployedCount + 1);
            SyncKilopowerFlag();
            if (!KilopowerInCargo) Unlocked.Remove(MainGameBuildingId.Kilopower);
        }

        /// <summary>Taking the Kilopower down packs it back in the cargo hold, so it can be sited again.</summary>
        void OnReactorRemoved(MainGameBuildingId id)
        {
            if (id != MainGameBuildingId.Kilopower) return;
            kilopowerDeployedCount = Math.Max(0, kilopowerDeployedCount - 1);
            SyncKilopowerFlag();
            Unlocked.Add(MainGameBuildingId.Kilopower);
        }

        // ── Siting ──────────────────────────────────────────────────────────

        /// <summary>Building on <paramref name="tile"/>, or the site being built there.</summary>
        MainGameBuildingId BuildingOrSiteAt(int tile)
        {
            var b = Board.At(tile).Building;
            if (b != MainGameBuildingId.None) return b;
            foreach (var s in Board.Sites) if (s.Tile == tile) return s.Id;
            return MainGameBuildingId.None;
        }

        /// <summary>Reactor siting rules for Preview. Null when allowed.</summary>
        string ReactorSitingReason(int tile, MainGameBuildingId id, bool assumeKilopowerPacked = false)
        {
            if (id == MainGameBuildingId.Kilopower && !KilopowerInCargo && !assumeKilopowerPacked)
                return $"The cargo hold carried {KilopowerCargoUnits} Kilopower Units, and all of them are deployed.";
            if (IsReactor(id))
            {
                var cell = Board.At(tile);
                if (cell.Feature == MainGameFeature.Ice || cell.Feature == MainGameFeature.Glacier
                    || (cell.Revealed && cell.DepositLeft > 0))
                    return $"Site the {MainGameData.Get(id).DisplayName} on bare ground, not on ice or a deposit.";
                int ex = ReactorExclusionTiles(id);
                for (int i = 0; i < Board.Tiles.Count; i++)
                {
                    var other = BuildingOrSiteAt(i);
                    if (!IsExclusionGuarded(other)) continue;
                    if (Dist(tile, i) >= ex) continue;
                    return $"Too close to the {MainGameData.Get(other).DisplayName}: a {MainGameData.Get(id).DisplayName} must sit at least {ex} tiles (~{ex * 11} m) from homes and the ship.";
                }
                return null;
            }
            if (id == MainGameBuildingId.Habitat || id == MainGameBuildingId.Commons)
            {
                for (int i = 0; i < Board.Tiles.Count; i++)
                {
                    var r = BuildingOrSiteAt(i);
                    if (!IsReactor(r)) continue;
                    int ex = ReactorExclusionTiles(r);
                    if (Dist(tile, i) >= ex) continue;
                    return $"Inside the {MainGameData.Get(r).DisplayName}'s exclusion ring: homes stay {ex} tiles (~{ex * 11} m) away.";
                }
            }
            return null;
        }

        /// <summary>Largest caution loss a finished, running-or-scrammed reactor puts on <paramref name="tile"/> (0 = outside every ring).</summary>
        public int ReactorCautionLossAt(int tile, out MainGameBuildingId by)
        {
            by = MainGameBuildingId.None;
            int loss = 0;
            if (tile < 0 || tile >= Board.Tiles.Count) return 0;
            foreach (var t in Board.Tiles)
            {
                if (!IsReactor(t.Building) || SiteOnTile(t.Index)) continue;
                int d = Dist(tile, t.Index);
                if (d <= 0 || d > ReactorCautionTiles(t.Building)) continue;
                int l = ReactorCautionLoss(t.Building);
                if (l > loss) { loss = l; by = t.Building; }
            }
            return loss;
        }

        /// <summary>Placement caption: what the rings mean for this card on this tile. Empty when nothing applies.</summary>
        /// <summary>
        /// HGW-34 (t99u): a placed or finished reactor that cannot reach the Atmosphere Processor (or the ship) hop by hop.
        /// Camp power is ignored — this is about cabling the reactor itself.
        /// </summary>
        public bool ReactorNeedsCablesToColony()
        {
            int dest = TryGetOxygenProcessorTile(out int oxygen) ? oxygen : HomeTileIndex();
            if (dest < 0) return false;
            foreach (var t in Board.Tiles)
            {
                if (!IsReactor(t.Building)) continue;
                if (!ConductsTo(t.Index, dest, includeSites: false)) return true;
            }
            foreach (var s in Board.Sites)
            {
                if (!IsReactor(s.Id)) continue;
                if (!ConductsTo(s.Tile, dest, includeSites: true)) return true;
            }
            return false;
        }

        bool ConductsTo(int from, int to, bool includeSites)
        {
            if (from < 0 || to < 0) return false;
            if (from == to) return true;
            int reach = 2;
            if (Research != null && Research.IsUnlocked(MainGameResearchId.LongerPowerReach))
                reach = 3;
            if (Dist(from, to) <= reach) return true;
            var q = new System.Collections.Generic.Queue<int>();
            var seen = new System.Collections.Generic.HashSet<int> { from };
            q.Enqueue(from);
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                foreach (var t in Board.Tiles)
                {
                    if (seen.Contains(t.Index)) continue;
                    if (Dist(cur, t.Index) > reach) continue;
                    bool site = SiteOnTile(t.Index);
                    if (t.Broken) continue;
                    bool isFrom = t.Index == from;
                    bool hasBuilding = t.Building != MainGameBuildingId.None;
                    if (!hasBuilding && !(includeSites && site)) continue;
                    if (!includeSites && site && !isFrom) continue;
                    if (t.Index == to || Dist(t.Index, to) <= reach) return true;
                    seen.Add(t.Index);
                    q.Enqueue(t.Index);
                }
            }
            return false;
        }

        public string ReactorPlacementNote(int tile, MainGameBuildingId id)
        {
            if (IsReactor(id))
                return $"Exclusion {ReactorExclusionTiles(id)} tiles (red) · caution {ReactorCautionTiles(id)} tiles (amber): homes or workers inside lose {ReactorCautionLoss(id)} Satisfaction over 7 days.";
            if (id == MainGameBuildingId.PowerCable)
                return "Power Cables are laid by a crew now: right-click a building that needs power and choose Connect Power.";
            if (id == MainGameBuildingId.Habitat || id == MainGameBuildingId.Commons || MainGameData.Get(id).NeedsPower)
            {
                int loss = ReactorCautionLossAt(tile, out var by);
                if (loss > 0)
                    return $"Inside the {MainGameData.Get(by).DisplayName} caution ring: −{loss / 7f:0.0} Satisfaction/day for colonists living or working here.";
            }
            return "";
        }

        // ── Storm power ─────────────────────────────────────────────────────

        bool IsGeneratorNow(MainGameTile t)
        {
            if (t.Building == MainGameBuildingId.None || t.Broken) return false;
            if (t.Building == MainGameBuildingId.Solar && SolarDarkened) return false;
            return PowerFor(t) > 0;
        }

        /// <summary>
        /// A real generator (not the camp) is reachable from <paramref name="startTile"/> through finished buildings and cables,
        /// hop by hop within power reach. Used so a correctly sited, cabled reactor counts as storm power (item 32 (b)).
        /// </summary>
        public bool HasGeneratorPath(int startTile)
        {
            // kW grid (MainGameShipBattery.cs): a running generator other than the start is on the same visible grid.
            if (startTile < 0 || startTile >= Board.Tiles.Count) return false;
            var g = PowerGridAt(startTile);
            if (g == null) return false;
            foreach (int i in g.Generators) if (i != startTile) return true;
            return false;
        }

        public bool HasGeneratorPathOld(int startTile)
        {
            if (startTile < 0 || startTile >= Board.Tiles.Count) return false;
            int reach = 2;
            if (Research != null && Research.IsUnlocked(MainGameResearchId.LongerPowerReach))
                reach = 3;
            var q = new Queue<int>();
            var seen = new HashSet<int> { startTile };
            q.Enqueue(startTile);
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                var ct = Board.At(cur);
                if (ct.Building == MainGameBuildingId.None || ct.Broken) continue;
                if (cur != startTile && IsGeneratorNow(ct)) return true;
                foreach (var t in Board.Tiles)
                {
                    if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                    if (seen.Contains(t.Index)) continue;
                    if (Dist(cur, t.Index) > reach) continue;
                    if (SiteOnTile(t.Index)) continue;
                    seen.Add(t.Index);
                    q.Enqueue(t.Index);
                }
            }
            return false;
        }

        // ── End Shift: restart, scram, caution ──────────────────────────────

        MainGameColonist RestartCrew()
        {
            MainGameColonist gen = null;
            foreach (var c in Roster)
            {
                if (c.Morale < MainGameData.WorkThreshold) continue;
                if (c.State == ColonistState.Surveying || c.State == ColonistState.SuitingUp) continue;
                if (c.Has(ColonistTrait.Engineer)) return c;
                if (gen == null && c.Has(ColonistTrait.Generalist)) gen = c;
            }
            if (gen != null) return gen;
            // Brian 2026-12-20: any willing colonist can restart a scrammed reactor when no Engineer or Generalist is here, slowly.
            foreach (var c in Roster)
            {
                if (c.Morale < MainGameData.WorkThreshold) continue;
                if (c.State == ColonistState.Surveying || c.State == ColonistState.SuitingUp) continue;
                return c;
            }
            return null;
        }

        /// <summary>Restart progress for one day: 1 day for an Engineer or Generalist, a quarter day for a substitute.</summary>
        bool RestartDayProgress(MainGameColonist crew, int tile)
        {
            if (crew.Has(ColonistTrait.Engineer | ColonistTrait.Generalist)) return true;
            scramFrac.TryGetValue(tile, out float f);
            f += SubstituteWorkSpeed;
            if (f + 1e-4f >= 1f) { scramFrac[tile] = f - 1f; return true; }
            scramFrac[tile] = f;
            return false;
        }

        double NextScramRoll() => ScramRoll != null ? ScramRoll() : scramRng.NextDouble();

        public void SettleReactors(List<string> log, bool crewWorking, bool restartsOnly = false)
        {
            // 1) Restart anything scrammed on an earlier shift (so an outage always costs at least one shift).
            foreach (var t in Board.Tiles)
            {
                if (t.ScramLeft <= 0) continue;
                if (!IsReactor(t.Building)) { t.ScramLeft = 0; continue; }
                string name = MainGameData.Get(t.Building).DisplayName;
                if (!t.RepairApproved)
                {
                    log?.Add($"The {name} is scrammed — waiting for your approval (right-click it: Restart Reactor).");
                    continue;
                }
                var crew = crewWorking ? RestartCrew() : null;
                if (crew == null)
                {
                    log?.Add($"The {name} is still scrammed — it needs a colonist to restart it (an Engineer or Generalist, or anyone else at 25% speed).");
                    continue;
                }
                if (!RestartDayProgress(crew, t.Index))
                {
                    log?.Add($"{crew.Name} is restarting the {name} slowly (not an Engineer or Generalist, 25% speed).");
                    continue;
                }
                t.ScramLeft--;
                if (t.ScramLeft == 0)
                {
                    t.RepairApproved = false;
                    string back = $"{crew.Name} restarted the {name} after its scram. Power is back.";
                    log?.Add(back);
                    PowerNote(back);
                }
                else
                {
                    log?.Add($"{crew.Name} is restarting the {name} ({CycleDays(t.ScramLeft)} more day{(CycleDays(t.ScramLeft) == 1 ? "" : "s")}).");
                }
            }

            if (restartsOnly) return;

            // 2) Dust storms can foul a radiator: a rare, safe scram, at most once per reactor per storm.
            if (DustStormActive)
            {
                foreach (var t in Board.Tiles)
                {
                    if (!IsReactor(t.Building) || t.Broken || t.ScramLeft > 0 || t.ScrammedThisStorm) continue;
                    if (SiteOnTile(t.Index)) continue;
                    if (NextScramRoll() >= SliceChance(ReactorScramPercent(t.Building) / 100.0)) continue;
                    t.ScramLeft = CycleCount(Math.Max(1, ReactorRestartShifts(t.Building)));
                    t.ScrammedThisStorm = true;
                    t.RepairApproved = false; // repair sign-off: waits for the player
                    string rName = MainGameData.Get(t.Building).DisplayName;
                    string scramMsg = $"REACTOR SCRAM: dust fouled the {rName}'s radiator — 0 kW until you choose Restart Reactor.";
                    log?.Add(scramMsg);
                    PowerNote(scramMsg);
                    MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Warning, "reactor-scram-" + t.Index, null, null, scramMsg);
                }
            }
            else
            {
                foreach (var t in Board.Tiles) t.ScrammedThisStorm = false;
            }

            QueueReactorCaution(log);
        }

        /// <summary>
        /// Caution ring morale: colonists housed outside the ship (the arrivals after the landing crew) take the loss when a
        /// Habitat or Commons sits in a ring; anyone operating a building in a ring takes it too. The ship is shielded.
        /// One loss per colonist (the largest).
        /// </summary>
        void QueueReactorCaution(List<string> log)
        {
            int home = HomeTileIndex();
            int housedLoss = 0;
            MainGameBuildingId housedBy = MainGameBuildingId.None;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Habitat && t.Building != MainGameBuildingId.Commons) continue;
                if (SiteOnTile(t.Index)) continue;
                int l = ReactorCautionLossAt(t.Index, out var by);
                if (l > housedLoss) { housedLoss = l; housedBy = by; }
            }
            int hit = 0, worst = 0;
            for (int i = 0; i < Roster.Count; i++)
            {
                var c = Roster[i];
                int loss = i >= ShipBunks() ? housedLoss : 0; // beyond the ship's bunks = housed outside
                if (c.State == ColonistState.Operating && c.JobTile >= 0 && c.JobTile != home)
                    loss = Math.Max(loss, ReactorCautionLossAt(c.JobTile, out _));
                if (loss <= 0) continue;
                c.PendingMorale -= Slice("ring:" + c.Id, loss); // PK item 44: a weekly loss, sliced per day
                hit++;
                worst = Math.Max(worst, loss);
            }
            if (hit > 0)
                log?.Add($"{hit} colonist{(hit == 1 ? "" : "s")} lost up to {worst} Satisfaction living or working inside a reactor caution ring.");
            _ = housedBy;
        }

        /// <summary>Total caution loss this shift would queue (for tests and the stats line).</summary>
        public int ReactorCautionColonists()
        {
            int home = HomeTileIndex();
            int housedLoss = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Habitat && t.Building != MainGameBuildingId.Commons) continue;
                if (SiteOnTile(t.Index)) continue;
                housedLoss = Math.Max(housedLoss, ReactorCautionLossAt(t.Index, out _));
            }
            int n = 0;
            for (int i = 0; i < Roster.Count; i++)
            {
                var c = Roster[i];
                int loss = i >= ShipBunks() ? housedLoss : 0; // beyond the ship's bunks = housed outside
                if (c.State == ColonistState.Operating && c.JobTile >= 0 && c.JobTile != home)
                    loss = Math.Max(loss, ReactorCautionLossAt(c.JobTile, out _));
                if (loss > 0) n++;
            }
            return n;
        }

        public void DebugScram(int tile)
        {
            var t = Board.At(tile);
            if (!IsReactor(t.Building)) return;
            t.ScramLeft = Math.Max(1, ReactorRestartShifts(t.Building));
            t.ScrammedThisStorm = true;
            t.RepairApproved = false;
        }

        // ── Card text ───────────────────────────────────────────────────────

        static string RingLine(MainGameBuildingId id) =>
            $"Exclusion <b>{ReactorExclusionTiles(id)} tiles</b> (~{ReactorExclusionTiles(id) * 11} m) from the ship, Habitats and Commons. "
            + $"Caution <b>{ReactorCautionTiles(id)} tiles</b>: homes or workers inside lose <b>{ReactorCautionLoss(id)} Satisfaction</b> over 7 days.\n";

        public static string KilopowerCardText() =>
            $"<b>Kilopower Unit</b> · reactor tier 1\nFrom the landing cargo hold: <b>0 Materials</b>, {MainGameData.BuildTimeText(MainGameBuildingId.Kilopower)} to haul out and berm.\n"
            + $"<b>Power {MainGameData.KilopowerPowerOutput}</b>, storm-proof and night-proof. Outdoors only. The hold carries {KilopowerCargoUnits} units.\n"
            + RingLine(MainGameBuildingId.Kilopower)
            + $"The cord crew cables it to the Starship when it is placed nearby. Rare dust-storm scram ({MainGameData.KilopowerScramPercent}%); you choose Restart Reactor and an Engineer restarts it.\n"
            + "The Starship's 1,200 kWh battery runs down as buildings draw power; build this before it does.";

        public static string ColonyReactorCardText() =>
            $"<b>Colony Reactor</b> · reactor tier 3\nCosts <b>{MainGameData.ColonyReactorMineralCost} Materials</b>, {MainGameData.BuildTimeText(MainGameBuildingId.ColonyReactor)}.\n"
            + $"<b>Power {MainGameData.ColonyReactorPowerOutput}</b>, storm-proof, for the industrial base. No crew.\n"
            + RingLine(MainGameBuildingId.ColonyReactor)
            + $"Rarer scram ({MainGameData.ColonyReactorScramPercent}%), but a restart takes {MainGameData.ColonyReactorRestartShifts * 7} Engineer days.";

        public static string PowerCableCardText() =>
            $"<b>Power Cable</b> · laid by a crew\nNot a card any more. Right-click a building that needs power and choose <b>Connect Power</b>.\n"
            + $"A crew of {ConnectPowerCrewSize} builders lays cable from the nearest source, rolling the spool out at {CableSpoolMetersPerSecond:0.#} m/s with {CableHookupSeconds:0} s to hook up at each end, at <b>{ConnectPowerCostPerTile} Materials a tile</b>. The route is shown first and you confirm.\n"
            + "A cabled reactor keeps the building running in the dust storm. Buildings within 2 tiles of a source (3 with Longer Power Reach) connect free.";

        public static string KilopowerBadgeText() => $"+{MainGameData.KilopowerPowerOutput} POWER\nstorm-\nproof";
        public static string ColonyReactorBadgeText() => $"+{MainGameData.ColonyReactorPowerOutput} POWER\nstorm-\nproof";
        public static string PowerCableBadgeText() => "LINKS\nPOWER";

        /// <summary>Short tier line for info panels.</summary>
        public static string ReactorTierLine(MainGameBuildingId id) =>
            IsReactor(id)
                ? $"Tier {ReactorTier(id)} · power {MainGameData.Get(id).PowerOutput} · exclusion {ReactorExclusionTiles(id)} · caution {ReactorCautionTiles(id)} (−{ReactorCautionLoss(id)})"
                : "";
    }
}
