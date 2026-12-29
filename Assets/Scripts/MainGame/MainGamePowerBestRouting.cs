using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    public enum MainGamePowerFixKind { LinkGrids, MoveBuilding, ShiftPower, BuildGenerator, PlugIn, ConnectBuilding }

    /// <summary>
    /// HGW-180 Best Power Routing (Brian t803u/t804u, 2026-12-17): the player asks the game why buildings have no power and
    /// gets ranked one-click fixes: link a grid with spare kW to a short grid, move a building to a grid with spare kW,
    /// shift power (switch off low-priority loads and raise the unpowered one), or build the generator that covers the gap.
    /// Read-only until the player clicks a fix. Grid numbers match the Power panel (P).
    /// </summary>
    public sealed partial class MainGameColony
    {
        public sealed class PowerFix
        {
            public MainGamePowerFixKind Kind;
            public string Label = "";
            /// <summary>Link: the generator the cable starts from. Move / PlugIn: the building.</summary>
            public int Tile = -1;
            /// <summary>A tile on the grid the cable runs to.</summary>
            public int PickGrid = -1;
            public MainGameBuildingId Build = MainGameBuildingId.None;
            public readonly List<int> OffTiles = new();
            public int BoostTile = -1;
            internal int Rank;
        }

        public sealed class PowerRoutingAdvice
        {
            public string Headline = "";
            public readonly List<string> Why = new();
            public readonly List<PowerFix> Fixes = new();
        }

        int GridAvailKw(PowerGridInfo g) => g.GeneratorKw + (g.HasShip && ShipBatteryOnline ? MainGameData.ShipBatteryMaxKw : 0);

        List<int> UnpoweredLoads(PowerGridInfo g)
        {
            var list = new List<int>();
            foreach (int i in g.Consumers)
                if (!poweredTiles.Contains(i) && !PowerSwitchedOff(i)) list.Add(i);
            return list;
        }

        bool ShipRoomsShort(PowerGridInfo g) =>
            g.HasShip && ShipRoomsKw() > 0 && !g.ShipRoomsOn && !PowerSwitchedOff(ShipTile());

        List<PowerGridInfo> NumberedGrids()
        {
            var grids = new List<PowerGridInfo>();
            foreach (var g in powerGrids)
                if (g.Tiles.Count > 0 && (g.HasShip || g.Generators.Count > 0 || g.Consumers.Count > 0)) grids.Add(g);
            grids.Sort((a, b) => a.HasShip != b.HasShip ? (a.HasShip ? -1 : 1) : a.Tiles[0].CompareTo(b.Tiles[0]));
            return grids;
        }

        /// <summary>A generator on another grid with the most spare kW for <paramref name="tile"/> to move to (-1 if none).</summary>
        public int BestMoveGridFor(int tile, out int spareKw)
        {
            spareKw = 0;
            if (tile < 0 || tile >= Board.Tiles.Count) return -1;
            EnsurePowerSolved();
            var own = PowerGridAt(tile);
            int best = -1;
            foreach (var g in powerGrids)
            {
                if (g == own || g.Generators.Count == 0) continue;
                int spare = g.GeneratorKw - g.RunningKw;
                if (spare <= spareKw) continue;
                spareKw = spare;
                best = g.Generators[0];
            }
            return best;
        }

        public PowerRoutingAdvice BestPowerRouting(int focusTile = -1)
        {
            var a = new PowerRoutingAdvice();
            EnsurePowerSolved();
            var grids = NumberedGrids();
            var name = new Dictionary<PowerGridInfo, string>();
            for (int i = 0; i < grids.Count; i++) name[grids[i]] = "Grid " + (i + 1) + " (" + GridLabel(grids[i]) + ")";

            var sum = GetPowerSummary();
            var deficit = new List<PowerGridInfo>();
            var surplus = new List<(PowerGridInfo g, int spare)>();
            int totalAvail = 0, totalWant = 0, offCount = 0;
            foreach (var g in grids)
            {
                totalAvail += GridAvailKw(g);
                totalWant += g.WantedKw;
                int off = UnpoweredLoads(g).Count;
                offCount += off;
                bool hasSource = g.HasShip || g.Generators.Count > 0;
                bool drainingBattery = g.HasShip && g.WantedKw > g.GeneratorKw;
                if (off > 0 || ShipRoomsShort(g) || drainingBattery) { deficit.Add(g); continue; }
                int spare = g.GeneratorKw - g.RunningKw;
                if (spare > 0 && g.Generators.Count > 0) surplus.Add((g, spare));
            }
            surplus.Sort((x, y) => y.spare.CompareTo(x.spare));
            int totalShort = sum.ColonyShortKw;

            if (offCount > 0)
                a.Headline = offCount == 1 ? "BEST POWER ROUTING: 1 building has no power" : $"BEST POWER ROUTING: {offCount} buildings have no power";
            else if (sum.ShipShortKw > 0)
                a.Headline = $"BEST POWER ROUTING: Ship Grid short {sum.ShipShortKw} kW (draining battery)";
            else if (sum.UnconnectedGenerators.Count > 0)
                a.Headline = $"BEST POWER ROUTING: {sum.UnconnectedGenerators.Count} idle generator(s) not connected";
            else
                a.Headline = "BEST POWER ROUTING: everything hooked up has power";

            if (SolarDarkened)
                a.Why.Add("Dust storm: the Starship battery (up to 100 kW) is offline and Solar Arrays make 0 kW until it passes, so a grid that leaned on the battery comes up short.");
            foreach (var g in deficit)
            {
                // HGW-407: show generator supply; the ship battery only covers the gap for a while.
                int avail = g.GeneratorKw;
                var names = new List<string>();
                foreach (int i in UnpoweredLoads(g)) names.Add(BuildingNameOn(i) + " " + LoadKwFor(Board.At(i).Building) + " kW");
                if (ShipRoomsShort(g)) names.Add("ship rooms " + ShipRoomsKw() + " kW");
                string gap = g.WantedKw > avail ? $"{g.WantedKw - avail} kW short" : "too little left for the next load";
                if (g.HasShip && ShipBatteryOnline && g.WantedKw > avail) gap += ", covered by the battery for now";
                a.Why.Add($"<b>{name[g]}</b>: {avail} kW from generators vs {g.WantedKw} kW demand ({gap}). {(names.Count > 0 ? "No power: " + string.Join(", ", names) + ". " : "")}"
                    + (!g.HasShip && g.Generators.Count == 0 && totalShort <= 0 ? "Cable it to power." : "Add a generator to this grid to cover it."));
            }
            foreach (var s in surplus)
                a.Why.Add(s.g.Consumers.Count == 0 && !s.g.HasShip
                    ? $"<b>{name[s.g]}</b>: +{s.spare} kW spare and NOT linked to anything that uses power."
                    : $"<b>{name[s.g]}</b>: +{s.spare} kW spare, not linked to the short grid.");
            foreach (var t in Board.Tiles)
                if (t.Broken && t.Building != MainGameBuildingId.None && t.Building != MainGameBuildingId.PowerCable && MainGameData.Get(t.Building).PowerOutput > 0)
                    a.Why.Add($"{BuildingNameOn(t.Index)} is broken ({MainGameData.Get(t.Building).PowerOutput} kW lost) until an Engineer repairs it"
                        + (t.RepairLeft > 0 ? $" (about {t.RepairLeft} shifts)." : "."));
            foreach (var kv in unplugged)
                if (IsUnplugged(kv.Key)) a.Why.Add($"{BuildingNameOn(kv.Key)} is disconnected (you unplugged it).");
            if (cableJob != null)
                a.Why.Add($"A cable crew is busy laying a line to the {CableJobTargetName()}; new cable fixes open once it finishes.");
            foreach (int rTile in sum.ScrammedReactors)
                a.Why.Add($"<b>{BuildingNameOn(rTile)}</b> is SCRAMMED (0 kW) from the dust storm " + (Board.At(rTile).RepairApproved ? "while an Engineer restarts it." : "until you choose Restart Reactor."));
            if (totalShort > 0)
                a.Why.Add($"<b>Whole colony</b>: {sum.ColonySupplyKw} kW supply vs {sum.ColonyLoadKw} kW demand ({totalShort} kW short). Linking alone can't cover that: add power or switch something off.");

            // Priority (a) [Rank 0..49]: cable any NOT CONNECTED generator to the Ship Grid (or nearest short grid).
            int shipTile = ShipTile();
            var shipGrid = ShipGrid();
            if (sum.UnconnectedGenerators.Count > 0 && shipTile >= 0)
            {
                int targetTile = shipTile;
                string targetName = shipGrid != null && name.TryGetValue(shipGrid, out var sn) ? sn : "Ship Grid";
                foreach (int gen in sum.UnconnectedGenerators)
                {
                    int gKw = PowerFor(Board.At(gen));
                    if (gKw <= 0) continue;
                    if (!PlanPowerLink(gen, targetTile, out var plan, out _)) continue;
                    a.Fixes.Add(new PowerFix
                    {
                        Kind = MainGamePowerFixKind.LinkGrids,
                        Tile = gen,
                        PickGrid = targetTile,
                        Rank = Math.Min(49, plan.Route.Count),
                        Label = $"Cable idle {BuildingNameOn(gen)} (+{gKw} kW) to {targetName}: {plan.Route.Count} tiles, {CableCostText(plan.Route.Count)}"
                    });
                }
            }

            // Priority (c) [Rank 150..249]: cable any uncabled consumer when spare kW exists on any grid.
            if (sum.UnconnectedConsumers.Count > 0)
            {
                foreach (int u in sum.UnconnectedConsumers)
                {
                    int kw = LoadKwFor(Board.At(u).Building);
                    int bestPick = -1;
                    string srcName = "power";
                    if (shipGrid != null && sum.ShipSpareKw >= kw && shipTile >= 0)
                    {
                        bestPick = shipTile;
                        srcName = name.TryGetValue(shipGrid, out var sn) ? sn : "Ship Grid";
                    }
                    else if (surplus.Count > 0 && surplus[0].spare >= kw)
                    {
                        bestPick = surplus[0].g.Generators[0];
                        srcName = name.TryGetValue(surplus[0].g, out var gn) ? gn : "spare grid";
                    }
                    else if (sum.ColonyNetKw >= 0 && shipTile >= 0)
                    {
                        bestPick = shipTile;
                        srcName = "Ship Grid";
                    }
                    if (bestPick < 0) continue;
                    if (!PlanConnectPower(u, bestPick, out var plan, out _) && !PlanConnectPower(u, out plan, out _)) continue;
                    a.Fixes.Add(new PowerFix
                    {
                        Kind = MainGamePowerFixKind.ConnectBuilding,
                        Tile = u,
                        PickGrid = bestPick,
                        Rank = 150 + Math.Min(99, plan.Route.Count),
                        Label = $"Cable {BuildingNameOn(u)} ({kw} kW) to {srcName}: {plan.Route.Count} tiles, {CableCostText(plan.Route.Count)}"
                    });
                }
            }

            if (deficit.Count == 0)
            {
                a.Fixes.Sort((x, y) => x.Rank.CompareTo(y.Rank));
                TrimFixes(a);
                return a;
            }

            // Focus grid first (the building the player asked about).
            var focusGrid = focusTile >= 0 ? PowerGridAt(focusTile) : null;
            if (focusGrid != null && deficit.Remove(focusGrid)) deficit.Insert(0, focusGrid);

            foreach (var d in deficit)
            {
                int avail = GridAvailKw(d);
                int shortKw = Math.Max(1, d.WantedKw - avail);
                var offs = UnpoweredLoads(d);
                int dTile = offs.Count > 0 ? offs[0] : d.Tiles[0];

                // 1. Link a grid with spare kW to this short grid.
                foreach (var s in surplus)
                {
                    PowerFix best = null;
                    int bestTiles = int.MaxValue;
                    int tries = 0;
                    foreach (int gen in s.g.Generators)
                    {
                        if (tries++ >= 4) break;
                        if (!PlanPowerLink(gen, dTile, out var plan, out _)) continue;
                        if (plan.Route.Count >= bestTiles) continue;
                        bestTiles = plan.Route.Count;
                        best = new PowerFix
                        {
                            Kind = MainGamePowerFixKind.LinkGrids, Tile = gen, PickGrid = dTile,
                            Rank = (s.spare >= shortKw ? 50 : 100) + Math.Min(49, plan.Route.Count),
                            Label = $"Link {name[s.g]} (+{s.spare} kW) to {name[d]}: {plan.Route.Count} cable tiles, {plan.Cost} Materials"
                                + (s.spare >= shortKw ? " (covers the gap)" : $" (covers {s.spare} of {shortKw} kW)")
                        };
                    }
                    if (best != null) a.Fixes.Add(best);
                }

                // 2. Move an unpowered building to a grid with room for it.
                int moves = 0;
                if (focusTile >= 0 && offs.Remove(focusTile)) offs.Insert(0, focusTile);
                foreach (int u in offs)
                {
                    if (moves >= 2) break;
                    int kw = LoadKwFor(Board.At(u).Building);
                    foreach (var s in surplus)
                    {
                        if (s.spare < kw) continue;
                        int gen = s.g.Generators[0];
                        if (!PlanPowerLink(u, gen, out var plan, out _)) continue;
                        a.Fixes.Add(new PowerFix
                        {
                            Kind = MainGamePowerFixKind.MoveBuilding, Tile = u, PickGrid = gen, Rank = 200 + plan.Route.Count,
                            Label = $"Move {BuildingNameOn(u)} ({kw} kW) to {name[s.g]} (+{s.spare} kW spare): unplug it here and cable it there, {plan.Route.Count} tiles, {plan.Cost} Materials"
                        });
                        moves++;
                        break;
                    }
                }

                // 3. Shift power on this grid: switch off low-priority loads so the most important unpowered one runs.
                int target = -1;
                foreach (int u in offs) { if (IsLifeSupport(Board.At(u).Building) || u == focusTile) { target = u; break; } }
                if (target < 0 && offs.Count > 0) target = offs[0];
                if (target >= 0)
                {
                    int need = LoadKwFor(Board.At(target).Building) - (avail - d.RunningKw);
                    var cands = new List<(int tile, int rank, int kw)>();
                    foreach (int i in d.Consumers)
                    {
                        if (i == target || !poweredTiles.Contains(i) || IsLifeSupport(Board.At(i).Building) || !CanRoutePower(i)) continue;
                        var p = PowerPriorityOf(i);
                        if (p == MainGamePowerPriority.High) continue;
                        cands.Add((i, p == MainGamePowerPriority.Low ? 0 : 1, LoadKwFor(Board.At(i).Building)));
                    }
                    cands.Sort((x, y) => x.rank != y.rank ? x.rank.CompareTo(y.rank) : y.kw != x.kw ? y.kw.CompareTo(x.kw) : y.tile.CompareTo(x.tile));
                    var fix = new PowerFix { Kind = MainGamePowerFixKind.ShiftPower, BoostTile = target, Rank = 300 };
                    int freed = 0;
                    var offNames = new List<string>();
                    foreach (var c in cands)
                    {
                        if (freed >= need) break;
                        fix.OffTiles.Add(c.tile);
                        freed += c.kw;
                        offNames.Add(BuildingNameOn(c.tile));
                    }
                    if (need > 0 && freed >= need)
                    {
                        fix.Label = $"Shift power on {name[d]}: switch off {string.Join(", ", offNames)} ({freed} kW) and give {BuildingNameOn(target)} High priority so it runs now";
                        a.Fixes.Add(fix);
                    }
                }
            }

            // 4. Brian 2026-12-20 (8:07): the box offers a multiple-choice solution. When the colony is short,
            //    list each power card the player can play (unlocked when power gets low) as its own choice.
            //    Clicking one starts normal card placement; it never deploys a generator by itself.
            int gapKw = totalShort > 0 ? totalShort : 0;
            if (gapKw > 0 || a.Fixes.Count == 0)
            {
                int kwNeeded = Math.Max(gapKw, Math.Max(1, deficit[0].WantedKw - GridAvailKw(deficit[0])));
                foreach (var gen in new[] { MainGameBuildingId.Kilopower, MainGameBuildingId.WindTurbine, MainGameBuildingId.Solar,
                                            MainGameBuildingId.SmallReactor, MainGameBuildingId.ColonyReactor })
                {
                    if (!GeneratorUnlocked(gen)) continue;
                    if (gen == MainGameBuildingId.Kilopower && !KilopowerInCargo) continue;
                    int kw = GeneratorKwOf(gen);
                    int units = (kwNeeded + kw - 1) / kw;
                    string nm = GeneratorName(gen);
                    string storm = SolarDarkened && gen == MainGameBuildingId.Solar ? "; makes 0 kW in a dust storm" : "";
                    a.Fixes.Add(new PowerFix
                    {
                        Kind = MainGamePowerFixKind.BuildGenerator, Rank = 400 + a.Fixes.Count,
                        Build = gen,
                        Label = $"Place {nm} card ({kw} kW{(units > 1 ? $", {units} to cover {kwNeeded} kW" : "")}{storm}): starts placing it from your hand, then cable it to {name[deficit[0]]}"
                    });
                }
            }

            // 5. Buildings the player unplugged.
            foreach (var kv in unplugged)
                if (IsUnplugged(kv.Key))
                    a.Fixes.Add(new PowerFix { Kind = MainGamePowerFixKind.PlugIn, Tile = kv.Key, Rank = 500, Label = $"Plug {BuildingNameOn(kv.Key)} back in" });

            a.Fixes.Sort((x, y) => x.Rank.CompareTo(y.Rank));
            TrimFixes(a);
            return a;
        }

        /// <summary>Brian 2026-12-20: keep the reroute fixes and still show the power-card choices (at most 7 rows).</summary>
        static void TrimFixes(PowerRoutingAdvice a)
        {
            const int max = 7;
            if (a.Fixes.Count <= max) return;
            var gens = a.Fixes.FindAll(f => f.Kind == MainGamePowerFixKind.BuildGenerator);
            var others = a.Fixes.FindAll(f => f.Kind != MainGamePowerFixKind.BuildGenerator);
            int keepOthers = Math.Max(0, max - gens.Count);
            if (others.Count > keepOthers) others.RemoveRange(keepOthers, others.Count - keepOthers);
            if (gens.Count > max) gens.RemoveRange(max, gens.Count - max);
            a.Fixes.Clear();
            a.Fixes.AddRange(others);
            a.Fixes.AddRange(gens);
            a.Fixes.Sort((x, y) => x.Rank.CompareTo(y.Rank));
        }

        /// <summary>
        /// Brian 2026-12-20 (8:02/8:03): when power gets low, unlock the power cards so the player solves it from the hand.
        /// Solar Array and Windmill only; the reactors stay behind their research. Returns true when something was unlocked.
        /// </summary>
        public bool UnlockPowerCardsWhenLow()
        {
            bool changed = false;
            if (Unlocked.Add(MainGameBuildingId.Solar)) changed = true;
            if (Unlocked.Add(MainGameBuildingId.WindTurbine)) changed = true;
            return changed;
        }

        /// <summary>Best Power Routing "Shift power": switch the fix's loads off and raise the unpowered building to High.</summary>
        public string ApplyPowerShift(PowerFix f)
        {
            if (f == null || f.Kind != MainGamePowerFixKind.ShiftPower) return "";
            var names = new List<string>();
            foreach (int t in f.OffTiles)
            {
                if (!CanRoutePower(t) || PowerSwitchedOff(t)) continue;
                TogglePowerSwitch(t);
                names.Add(BuildingNameOn(t));
            }
            string boost = "";
            if (f.BoostTile >= 0 && CanRoutePower(f.BoostTile))
            {
                EnsurePowerSetting(f.BoostTile).Priority = MainGamePowerPriority.High;
                MarkPowerDirty();
                boost = $" {BuildingNameOn(f.BoostTile)} is now High priority.";
            }
            return (names.Count > 0 ? $"Shifted power: switched off {string.Join(", ", names)}." : "Shifted power.") + boost
                + " Switch them back on from the Power panel (P).";
        }

        /// <summary>HGW-188 / HGW-197: quick check for whether one-click "Apply Best Power Route" has something to fix right now.</summary>
        public bool HasBestPowerRouteFix(int focusTile = -1)
        {
            if (ContractCancelled) return false;
            var sum = GetPowerSummary();
            if (sum.UnconnectedGenerators.Count > 0 || sum.UnconnectedConsumers.Count > 0 || sum.SplitGridShortKw > 0)
                return true;
            // Split grids: a finished generator feeding its own separate grid instead of the Ship Grid.
            EnsurePowerSolved();
            foreach (var t in Board.Tiles)
                if (!t.Broken && !SiteOnTile(t.Index) && IsGeneratorTile(t) && GeneratorOffShipGrid(t.Index)) return true;
            foreach (var g in powerGrids)
            {
                if (g.Tiles.Count == 0) continue;
                if (UnpoweredLoads(g).Count > 0 || ShipRoomsShort(g)) return true;
            }
            foreach (var kv in unplugged)
                if (IsUnplugged(kv.Key)) return true;
            // HGW-200: a short colony can always use the button to add a generator.
            if (sum.ColonyShortKw > 0) return true;
            return false;
        }

        /// <summary>HGW-197: concise preview label for the green Apply Best Power Route button.</summary>
        public string BestPowerRouteButtonLabel(int focusTile = -1)
        {
            if (ContractCancelled) return "Apply Best Power Route";
            var sum = GetPowerSummary();
            if (sum.UnconnectedGenerators.Count > 0)
            {
                int g = sum.UnconnectedGenerators[0];
                return $"Apply Best Route: Cable {BuildingNameOn(g)} (+{PowerFor(Board.At(g))} kW)";
            }
            if (sum.SplitGridShortKw > 0 && sum.OffShipSpareKw > 0)
                return $"Apply Best Route: Link +{sum.OffShipSpareKw} kW Grid";
            if (sum.UnconnectedConsumers.Count > 0)
            {
                int u = sum.UnconnectedConsumers[0];
                int needKw = Math.Max(1, LoadKwFor(Board.At(u).Building));
                // Only promise "Cable <building>" when a grid actually has spare kW to feed it;
                // otherwise clicking will add a generator, so label the button honestly.
                if (sum.ColonyNetKw >= needKw && sum.ColonyShortKw == 0)
                    return $"Apply Best Route: Cable {BuildingNameOn(u)}";
                int shortKw = Math.Max(sum.ColonyShortKw, Math.Max(1, needKw - Math.Max(0, sum.ColonyNetKw)));
                return $"Apply Best Route: Add {GeneratorName(PickGeneratorForShortfall(shortKw, out _))} (for {BuildingNameOn(u)})";
            }
            if (sum.ColonyShortKw > 0)
                // HGW-200: never preview shutting buildings off; the shortfall is solved by adding a generator.
                return "Apply Best Route: Add " + GeneratorName(PickGeneratorForShortfall(sum.ColonyShortKw, out _));
            return "Apply Best Power Route";
        }

        /// <summary>HGW-188: execute a single Best Power Routing fix directly in one click.</summary>
        public bool ApplyPowerFix(PowerFix f, out MainGameBuildingId buildToPlace, out string message)
        {
            buildToPlace = MainGameBuildingId.None;
            message = "";
            if (f == null) return false;

            switch (f.Kind)
            {
                case MainGamePowerFixKind.LinkGrids:
                {
                    if (TryStartConnectPower(f.Tile, f.PickGrid, true, out string msg))
                    {
                        message = "Applied: " + msg;
                        return true;
                    }
                    message = msg;
                    return false;
                }
                case MainGamePowerFixKind.ConnectBuilding:
                {
                    if (TryStartConnectPower(f.Tile, f.PickGrid, false, out string msg))
                    {
                        message = "Applied: " + msg;
                        return true;
                    }
                    message = msg;
                    return false;
                }
                case MainGamePowerFixKind.MoveBuilding:
                {
                    string bName = BuildingNameOn(f.Tile);
                    string unplugNote = UnplugBuilding(f.Tile);
                    if (string.IsNullOrEmpty(unplugNote))
                    {
                        message = $"Could not unplug {bName} to move it.";
                        return false;
                    }
                    if (TryStartConnectPower(f.Tile, f.PickGrid, false, out string msg))
                    {
                        message = $"Applied: Moved {bName} — {msg}";
                        return true;
                    }
                    // Roll back the unplug so a blocked move never leaves the building disconnected.
                    PlugBackIn(f.Tile);
                    message = msg;
                    return false;
                }
                case MainGamePowerFixKind.ShiftPower:
                {
                    string msg = ApplyPowerShift(f);
                    if (string.IsNullOrEmpty(msg))
                    {
                        message = "Nothing to shift on that grid.";
                        return false;
                    }
                    message = "Applied: " + msg;
                    return true;
                }
                case MainGamePowerFixKind.PlugIn:
                {
                    string msg = PlugBackIn(f.Tile);
                    if (string.IsNullOrEmpty(msg)) return false;
                    message = "Applied: " + msg;
                    return true;
                }
                case MainGamePowerFixKind.BuildGenerator:
                {
                    buildToPlace = f.Build;
                    message = f.Label;
                    return false;
                }
                default:
                    return false;
            }
        }

        /// <summary>HGW-200: display name of a power generator building.</summary>
        public static string GeneratorName(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Kilopower => "Kilopower Unit",
            MainGameBuildingId.Solar => "Solar Array",
            MainGameBuildingId.WindTurbine => "Windmill",
            MainGameBuildingId.SmallReactor => "Small Nuclear Reactor",
            MainGameBuildingId.ColonyReactor => "Colony Reactor",
            _ => "generator"
        };

        /// <summary>HGW-200: the card-name text the build hand matches for a generator (BottomBarActionsUI.AdvisorPlayBuildingCard).</summary>
        public static string GeneratorCardName(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Kilopower => "Kilopower",
            MainGameBuildingId.Solar => "Solar Array",
            MainGameBuildingId.WindTurbine => "Windmill",
            MainGameBuildingId.SmallReactor => "Small Nuclear Reactor",
            MainGameBuildingId.ColonyReactor => "Colony Reactor",
            _ => "Windmill"
        };

        int GeneratorKwOf(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Kilopower => MainGameData.KilopowerPowerOutput,
            MainGameBuildingId.SmallReactor => MainGameData.SmallReactorPowerOutput,
            MainGameBuildingId.ColonyReactor => MainGameData.ColonyReactorPowerOutput,
            _ => Math.Max(1, MainGameData.Get(id).PowerOutput)
        };

        bool GeneratorUnlocked(MainGameBuildingId id) =>
            id == MainGameBuildingId.Kilopower ? KilopowerInCargo : Unlocked.Contains(id);

        /// <summary>
        /// HGW-200: best power generator to add for a <paramref name="kwNeeded"/> shortfall. Only unlocked generators
        /// (cargo Kilopower, or Solar / Windmill / reactors the colony has unlocked) are considered. Prefers one the
        /// player can place and pay for right now; among those, the fewest units that cover the gap, then the cheapest.
        /// In a dust storm Solar Arrays make 0 kW, so they are picked only when nothing else is available.
        /// <paramref name="placeableNow"/> is true when the pick can be placed and paid for right now.
        /// </summary>
        public MainGameBuildingId PickGeneratorForShortfall(int kwNeeded, out bool placeableNow)
        {
            kwNeeded = Math.Max(1, kwNeeded);
            var options = new List<MainGameBuildingId>();
            foreach (var id in new[] { MainGameBuildingId.Kilopower, MainGameBuildingId.SmallReactor, MainGameBuildingId.ColonyReactor,
                                       MainGameBuildingId.WindTurbine, MainGameBuildingId.Solar })
                if (GeneratorUnlocked(id)) options.Add(id);

            MainGameBuildingId best = MainGameBuildingId.None;
            placeableNow = false;
            if (options.Count > 0)
            {
                (int storm, int notPlaceable, int units, int cost, int order) Score(MainGameBuildingId id, int idx)
                {
                    int units = (kwNeeded + GeneratorKwOf(id) - 1) / GeneratorKwOf(id);
                    int storm = SolarDarkened && id == MainGameBuildingId.Solar ? 1 : 0;
                    return (storm, CanPlaceAnywhere(id) ? 0 : 1, units, PlacementCost(id) * units, idx);
                }
                int bestIdx = 0;
                var bestScore = Score(options[0], 0);
                for (int i = 1; i < options.Count; i++)
                {
                    var sc = Score(options[i], i);
                    if (sc.CompareTo(bestScore) < 0) { bestScore = sc; bestIdx = i; }
                }
                best = options[bestIdx];
                placeableNow = CanPlaceAnywhere(best);
            }
            if (best == MainGameBuildingId.None)
            {
                best = KilopowerInCargo ? MainGameBuildingId.Kilopower : MainGameBuildingId.WindTurbine;
                placeableNow = CanPlaceAnywhere(best);
            }
            return best;
        }

        /// <summary>HGW-200: player-facing note for adding a generator, including cost and what is missing if it can't be placed now.</summary>
        string GeneratorShortfallNote(int kwNeeded, MainGameBuildingId gen, bool placeableNow, string prefix)
        {
            string name = GeneratorName(gen);
            int kw = GeneratorKwOf(gen);
            int units = (Math.Max(1, kwNeeded) + kw - 1) / kw;
            string count = units == 1 ? $"a {name}" : $"{units} {name}s";
            string head = $"{prefix}Colony power is short {Math.Max(1, kwNeeded)} kW. Nothing was switched off: add {count} ({kw} kW each).";
            if (placeableNow)
                return head + $" Placing {name}: click a clear tile to drop it, then cable it to the grid.";
            int cost = PlacementCost(gen);
            int have = GetStock(MainGameResourceId.Minerals);
            string why = cost > have
                ? $"It costs {cost} Materials and you have {have}; gather {cost - have} more Materials first."
                : gen == MainGameBuildingId.Kilopower && !KilopowerInCargo
                    ? "No Kilopower Units are left in the ship cargo."
                    : "No clear tile is open for it right now.";
            return head + $" Build the {name} from your hand when you can. {why}";
        }

        /// <summary>HGW-200: switch back on buildings that were switched off earlier, but only while spare colony kW covers each one.</summary>
        string SwitchOnIfSurplus()
        {
            var on = new List<string>();
            var tiles = new List<int>();
            foreach (var t in Board.Tiles)
                if (PowerSwitchedOff(t.Index) && CanRoutePower(t.Index)) tiles.Add(t.Index);
            tiles.Sort((a, b) =>
            {
                int pa = PowerPriorityOf(a) == MainGamePowerPriority.High ? 0 : PowerPriorityOf(a) == MainGamePowerPriority.Normal ? 1 : 2;
                int pb = PowerPriorityOf(b) == MainGamePowerPriority.High ? 0 : PowerPriorityOf(b) == MainGamePowerPriority.Normal ? 1 : 2;
                return pa != pb ? pa.CompareTo(pb) : a.CompareTo(b);
            });
            foreach (int t in tiles)
            {
                EnsurePowerSolved();
                int kw = IsShipTile(t) ? ShipRoomsKw() : LoadKwFor(Board.At(t).Building);
                if (GetPowerSummary().ColonyNetKw < kw) continue;
                TogglePowerSwitch(t);
                on.Add(RoutingName(t));
            }
            return on.Count == 0 ? "" : $"Switched {string.Join(", ", on)} back on (spare power is available).";
        }

        /// <summary>
        /// HGW-188: one-click "Apply Best Power Route" (Brian t817u). Immediately executes the best cable link or load
        /// move, or plugs unplugged buildings back in.
        /// HGW-200 (Brian 2026-12-18): it never switches Habitats or other buildings off. When the colony is still short
        /// of power after the harmless routing fixes, it hands back the best unlocked generator in
        /// <paramref name="buildToPlace"/> so the UI enters placement for it (or explains its cost if it can't be placed yet).
        /// </summary>
        /// <summary>
        /// HGW-314: weird power connections Apply Best Power Route repairs by dispatching the cord crew:
        ///  - a finished generator that is not on the Ship Grid (idle, or feeding a separate split grid),
        ///  - a finished building that needs power and is not hooked to any source (incl. one sitting on a loose cable end),
        ///  - a split grid with generators whose hooked-up buildings are dark, or that is short while another grid has spare kW,
        ///  - the focus building when it is off the Ship Grid.
        /// Starts one cable job (the crew walks out and lays the cord); other candidates are queued for the cord crew.
        /// Returns true when a cable job was started or targets were queued.
        /// </summary>
        bool FixWeirdPowerConnections(int focusTile, List<string> notes, ref string cableBlocker)
        {
            int ship = ShipTile();
            if (ship < 0) return false;
            EnsurePowerSolved();
            var shipGrid = PowerGridAt(ship);
            var targets = new List<(int tile, int pick, bool link, int rank)>();
            void Add(int tile, int pick, bool link, int rank)
            {
                foreach (var x in targets) if (x.tile == tile) return;
                targets.Add((tile, pick, link, rank));
            }

            foreach (var t in Board.Tiles)
            {
                int i = t.Index;
                if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.CommandPost
                    || t.Building == MainGameBuildingId.PowerCable || t.Broken || SiteOnTile(i) || IsUnplugged(i)) continue;
                if (IsGeneratorTile(t))
                {
                    if (GeneratorOffShipGrid(i)) Add(i, ship, true, GeneratorNotConnected(i) ? 0 : 1);
                    continue;
                }
                if (!MainGameData.Get(t.Building).NeedsPower) continue;
                if (NeedsPowerConnection(i)) { Add(i, -1, false, 2); continue; }
                // Hooked up to a split grid (no Starship) but dark: link that grid to the Ship Grid.
                var g = PowerGridAt(i);
                if (g != null && shipGrid != null && g != shipGrid && !g.HasShip && !poweredTiles.Contains(i) && !PowerSwitchedOff(i))
                    Add(i, ship, true, 3);
            }

            // Focus building off the Ship Grid (right-click > Apply Best Power Route on that building).
            if (focusTile >= 0 && focusTile < Board.Tiles.Count)
            {
                var ft = Board.At(focusTile);
                var fg = PowerGridAt(focusTile);
                if (ft.Building != MainGameBuildingId.None && fg != null && shipGrid != null && fg != shipGrid && !SiteOnTile(focusTile))
                {
                    bool gen = IsGeneratorTile(ft);
                    if (gen || ft.Building == MainGameBuildingId.PowerCable || MainGameData.Get(ft.Building).NeedsPower)
                        Add(focusTile, ship, !NeedsPowerConnection(focusTile), -1);
                }
            }

            if (targets.Count == 0) return false;
            targets.Sort((a, b) => a.rank != b.rank ? a.rank.CompareTo(b.rank) : a.tile.CompareTo(b.tile));

            bool started = cableJob != null;
            bool didSomething = false;
            int queued = 0;
            foreach (var x in targets)
            {
                if (cableJob != null)
                {
                    if (cableJob.Target == x.tile) continue;
                    QueueBestRouteCable(x.tile, x.pick, x.link);
                    queued++;
                    didSomething = true;
                    continue;
                }
                bool ok;
                string msg;
                if (x.link)
                {
                    int pick = x.pick;
                    if (!PlanPowerLink(x.tile, pick, out _, out _)) pick = -1; // any other grid if the Ship Grid can't be reached
                    ok = TryStartConnectPower(x.tile, pick, true, out msg);
                }
                else
                {
                    ok = TryStartConnectPower(x.tile, -1, false, out msg);
                }
                if (ok)
                {
                    notes.Add("Applied: " + msg);
                    started = true;
                    didSomething = true;
                }
                else
                {
                    if (string.IsNullOrEmpty(cableBlocker) && !string.IsNullOrEmpty(msg)) cableBlocker = msg;
                    // Crew busy elsewhere or no free crew: let the cord crew take it as soon as it can.
                    if (msg != null && msg.IndexOf("crew", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        QueueBestRouteCable(x.tile, x.pick, x.link);
                        queued++;
                        didSomething = true;
                    }
                }
            }
            if (queued > 0)
                notes.Add(queued == 1 ? "1 more building queued for the cord crew." : $"{queued} more buildings queued for the cord crew.");
            return didSomething;
        }

        /// <summary>HGW-407: read-only check that Apply Best Power Route would do something new right now.</summary>
        public bool PreviewBestPowerRoute(int focusTile, out MainGameBuildingId gen, out string why)
        {
            gen = MainGameBuildingId.None;
            why = "";
            if (ContractCancelled || !HasBestPowerRouteFix(focusTile)) return false;
            EnsurePowerSolved();
            var sum = GetPowerSummary();
            int ship = ShipTile();
            var shipGrid = ship >= 0 ? PowerGridAt(ship) : null;
            bool Pending(int t)
            {
                if (cableJob != null && cableJob.Target == t) return true;
                foreach (var q in bestRouteQueue) if (q.tile == t) return true;
                return false;
            }
            bool anyTarget = false;
            if (ship >= 0)
            {
                foreach (var t in Board.Tiles)
                {
                    int i = t.Index;
                    if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.CommandPost
                        || t.Building == MainGameBuildingId.PowerCable || t.Broken || SiteOnTile(i) || IsUnplugged(i)) continue;
                    bool target;
                    if (IsGeneratorTile(t)) target = GeneratorOffShipGrid(i);
                    else if (!MainGameData.Get(t.Building).NeedsPower) target = false;
                    else if (NeedsPowerConnection(i)) target = true;
                    else
                    {
                        var g = PowerGridAt(i);
                        target = g != null && shipGrid != null && g != shipGrid && !g.HasShip && !poweredTiles.Contains(i) && !PowerSwitchedOff(i);
                    }
                    if (!target) continue;
                    anyTarget = true;
                    if (!Pending(i)) return true;
                }
                if (focusTile >= 0 && focusTile < Board.Tiles.Count)
                {
                    var ft = Board.At(focusTile);
                    var fg = PowerGridAt(focusTile);
                    if (ft.Building != MainGameBuildingId.None && fg != null && shipGrid != null && fg != shipGrid && !SiteOnTile(focusTile)
                        && (IsGeneratorTile(ft) || ft.Building == MainGameBuildingId.PowerCable || MainGameData.Get(ft.Building).NeedsPower))
                    {
                        anyTarget = true;
                        if (!Pending(focusTile)) return true;
                    }
                }
            }
            var advice = BestPowerRouting(focusTile);
            foreach (var f in advice.Fixes)
            {
                if (f.Kind == MainGamePowerFixKind.PlugIn) return true;
                if (f.Kind == MainGamePowerFixKind.LinkGrids || f.Kind == MainGamePowerFixKind.ConnectBuilding || f.Kind == MainGamePowerFixKind.MoveBuilding)
                {
                    anyTarget = true;
                    if (cableJob == null && !Pending(f.Tile)) return true;
                }
            }
            foreach (var t in Board.Tiles)
                if (PowerSwitchedOff(t.Index) && CanRoutePower(t.Index)
                    && sum.ColonyNetKw >= (IsShipTile(t.Index) ? ShipRoomsKw() : LoadKwFor(Board.At(t.Index).Building))) return true;
            bool unpowered = false;
            foreach (var g in powerGrids)
                if (g.Tiles.Count > 0 && (UnpoweredLoads(g).Count > 0 || ShipRoomsShort(g))) { unpowered = true; break; }
            bool shortNow = sum.ColonyShortKw > 0 || (unpowered && sum.ColonyNetKw <= 0)
                || (ShipBatteryKwh <= 0.0001 && ShipBatteryAlertLevel() == 4);
            if (shortNow && sum.UnconnectedGenerators.Count == 0)
            {
                gen = PickGeneratorForShortfall(Math.Max(1, sum.ColonyShortKw), out bool placeableNow);
                if (placeableNow) return true;
                why = $"{GeneratorName(gen)} can't be placed right now.";
                return false;
            }
            why = anyTarget && (cableJob != null || bestRouteQueue.Count > 0)
                ? "The cord crew is already laying the cables."
                : "No cable route to apply right now.";
            return false;
        }

        public bool ApplyBestPowerRoute(int focusTile, out MainGameBuildingId buildToPlace, out string message)
        {
            buildToPlace = MainGameBuildingId.None;
            EnsurePowerSolved();
            var advice = BestPowerRouting(focusTile);
            var appliedNotes = new List<string>();
            string cableBlocker = "";
            bool cableStarted = false;

            var sum = GetPowerSummary();

            // 0. HGW-314 (Brian 2026-12-23: "Best power routing should fix weird power connections."): find split /
            //    isolated grids, generators off the Ship Grid, unpowered hooked-up buildings and loose cable ends, and
            //    send the cord crew to lay the missing link (queued if a crew is already laying). Never links silently.
            if (FixWeirdPowerConnections(focusTile, appliedNotes, ref cableBlocker))
                cableStarted = true;

            // 1. Priority (a)-(c): Try the best ranked cable fix (idle generator LinkGrids, surplus LinkGrids,
            //    uncabled consumer ConnectBuilding, or MoveBuilding) first. Only one cable job can run at a time.
            foreach (var f in advice.Fixes)
            {
                if (cableStarted) continue;
                if (f.Kind == MainGamePowerFixKind.LinkGrids
                    || f.Kind == MainGamePowerFixKind.ConnectBuilding
                    || f.Kind == MainGamePowerFixKind.MoveBuilding)
                {
                    if (ApplyPowerFix(f, out _, out string m))
                    {
                        cableStarted = true;
                        appliedNotes.Add(m);
                    }
                    else if (string.IsNullOrEmpty(cableBlocker) && !string.IsNullOrEmpty(m))
                    {
                        cableBlocker = m;
                    }
                }
            }

            // 2. Plug back in any unplugged buildings if no cable job started.
            if (!cableStarted && appliedNotes.Count == 0)
            {
                foreach (var f in advice.Fixes)
                {
                    if (f.Kind != MainGamePowerFixKind.PlugIn) continue;
                    if (ApplyPowerFix(f, out _, out string pm) && !string.IsNullOrEmpty(pm))
                        appliedNotes.Add(pm);
                }
            }

            // 3. HGW-200: harmless only - switch buildings back ON when spare power now exists. Never switch any off.
            if (!cableStarted)
            {
                string on = SwitchOnIfSurplus();
                if (!string.IsNullOrEmpty(on)) appliedNotes.Add(on);
            }

            // 4. Still short after routing? Offer the best unlocked generator instead of shedding loads.
            EnsurePowerSolved();
            sum = GetPowerSummary();
            bool unpowered = false;
            foreach (var g in powerGrids)
                if (g.Tiles.Count > 0 && (UnpoweredLoads(g).Count > 0 || ShipRoomsShort(g))) { unpowered = true; break; }
            // Short on generation, or a hooked-up load is dark while the colony has no spare kW for it.
            bool shortNow = sum.ColonyShortKw > 0 || (unpowered && sum.ColonyNetKw <= 0)
                || (ShipBatteryKwh <= 0.0001 && ShipBatteryAlertLevel() == 4);
            if (shortNow && sum.UnconnectedGenerators.Count == 0)
            {
                int kwNeeded = Math.Max(1, sum.ColonyShortKw);
                var gen = PickGeneratorForShortfall(kwNeeded, out bool placeableNow);
                string prefix = appliedNotes.Count > 0 ? string.Join(" ", appliedNotes) + " " : "";
                if (!string.IsNullOrEmpty(cableBlocker) && !cableStarted)
                    prefix += $"(Cable route waiting: {cableBlocker}) ";
                if (placeableNow && !cableStarted)
                {
                    buildToPlace = gen;
                    message = GeneratorShortfallNote(kwNeeded, gen, true, prefix);
                    // false hands the generator to the UI, which enters placement for it.
                    return false;
                }
                message = GeneratorShortfallNote(kwNeeded, gen, false, prefix);
                return appliedNotes.Count > 0;
            }

            if (appliedNotes.Count > 0)
            {
                message = string.Join(" ", appliedNotes);
                if (!string.IsNullOrEmpty(cableBlocker) && !cableStarted)
                    message += $" (Cable route waiting: {cableBlocker})";
                return true;
            }

            if (!string.IsNullOrEmpty(cableBlocker))
            {
                message = "Can't apply cable route yet: " + cableBlocker;
                return false;
            }

            message = "All hooked-up buildings already have power.";
            return false;
        }
    }
}
