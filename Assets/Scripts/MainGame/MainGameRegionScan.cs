using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.UI;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    public enum MainGameRegionDepositKind { Ice, Iron, Minerals, Regolith, Gas, Feature }

    /// <summary>One local deposit on the active camp's board, with its neighbouring tiles grouped.</summary>
    public sealed class MainGameRegionDeposit
    {
        public int Tile;
        public MainGameRegionDepositKind Kind;
        public bool Hidden;
        public Vector2 Pos;
        public int Dist;
        public string Label = "";
        public MainGameGlobeAnomalySave Legacy;
        public readonly List<int> Tiles = new();
        public readonly List<SectorNode> Nodes = new();
        public bool Has(int tile) => Tiles.Contains(tile);
    }

    /// <summary>
    /// HGW-408 stage 3 (Brian 2026-12-29): the regional scan view. Lists the active camp's local deposits
    /// and scans one exact deposit through the existing Geoscape scan records (id "dep{sector}_t{tile}").
    /// </summary>
    public static class MainGameRegionScan
    {
        const int GroupHex = 2;
        static readonly List<MainGameRegionDeposit> deposits = new();
        static MainGameColony cachedFor;
        static int cachedCamp = -1;
        static float cachedAt = -10f;

        public static void Invalidate() => cachedAt = -10f;

        public static string ScanId(int sector, int tile) => $"dep{sector}_t{tile}";

        public static bool IsRegionScan(MainGameGlobeAnomalySave a) =>
            a != null && a.id != null && a.id.StartsWith("dep", System.StringComparison.Ordinal);

        public static int ScanTile(MainGameGlobeAnomalySave a)
        {
            if (!IsRegionScan(a)) return -1;
            int k = a.id.IndexOf("_t", System.StringComparison.Ordinal);
            return k >= 0 && int.TryParse(a.id.Substring(k + 2), out int t) ? t : -1;
        }

        /// <summary>The clean Globe shows the active camp's deposits in the regional view instead of fixed pins.</summary>
        public static bool HidesGlobePin(MainGameColony c, MainGameGlobeAnomalySave a)
        {
            if (IsRegionScan(a)) return true;
            if (a == null || c == null || a.isTimedOpportunity) return false;
            if (a.sectorIndex != c.ActiveCampIndex || !MainGamePlanetMapUI.CleanGlobe) return false;
            if (a.completed || a.AnomalyType == MainGameGlobeAnomalyType.SubsurfaceIceAquifer) return true;
            // Other fixed scans with no matching local deposit keep their Globe pin.
            foreach (var d in Deposits(c)) if (d.Hidden && d.Legacy == null && ScanType(d.Kind) == a.AnomalyType) return true;
            return false;
        }

        public static int HomeTile(MainGameColony c)
        {
            for (int i = 0; i < c.Board.Tiles.Count; i++)
                if (c.Board.At(i).Building == MainGameBuildingId.CommandPost) return i;
            return 0;
        }

        public static Vector2 TilePos(MainGameController ctrl, int tile)
        {
            if (!ctrl.TryGetCell(tile, out Vector2Int cell)) return Vector2.zero;
            var w = ColonyTileGrid.CellToWorld(cell, 0f);
            return new Vector2(w.x, w.z);
        }

        public static bool IsIce(MainGameTile t) =>
            t.DepositLeft > 0 && (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier);

        public static MainGameRegionDepositKind KindOf(SectorNode.NodeType t) => t switch
        {
            SectorNode.NodeType.Iron => MainGameRegionDepositKind.Iron,
            SectorNode.NodeType.Regolith => MainGameRegionDepositKind.Regolith,
            SectorNode.NodeType.Gas => MainGameRegionDepositKind.Gas,
            SectorNode.NodeType.Feature => MainGameRegionDepositKind.Feature,
            _ => MainGameRegionDepositKind.Minerals
        };

        public static string KindName(MainGameRegionDepositKind k) => k switch
        {
            MainGameRegionDepositKind.Ice => "Ice",
            MainGameRegionDepositKind.Iron => "Iron",
            MainGameRegionDepositKind.Regolith => "Regolith",
            MainGameRegionDepositKind.Gas => "Gas",
            MainGameRegionDepositKind.Feature => "Geology",
            _ => "Minerals"
        };

        public static Color KindColor(MainGameRegionDepositKind k) => k switch
        {
            MainGameRegionDepositKind.Ice => new Color(0.45f, 0.85f, 1f, 1f),
            MainGameRegionDepositKind.Iron => new Color(1f, 0.55f, 0.35f, 1f),
            MainGameRegionDepositKind.Regolith => new Color(0.85f, 0.72f, 0.55f, 1f),
            MainGameRegionDepositKind.Gas => new Color(0.7f, 1f, 0.6f, 1f),
            MainGameRegionDepositKind.Feature => new Color(0.85f, 0.65f, 1f, 1f),
            _ => new Color(0.45f, 0.95f, 0.7f, 1f)
        };

        public static MainGameGlobeAnomalyType ScanType(MainGameRegionDepositKind k) => k switch
        {
            MainGameRegionDepositKind.Ice => MainGameGlobeAnomalyType.SubsurfaceIceAquifer,
            MainGameRegionDepositKind.Iron => MainGameGlobeAnomalyType.OreVein,
            MainGameRegionDepositKind.Minerals => MainGameGlobeAnomalyType.OreVein,
            MainGameRegionDepositKind.Feature => MainGameGlobeAnomalyType.GeothermalVent,
            _ => MainGameGlobeAnomalyType.RegolithCache
        };

        static bool NodeHidden(SectorNode n)
        {
            if (n.isExplored) return false;
            if (n.visualGO != null && n.visualGO.TryGetComponent(out HiddenResource hr) && hr.IsDiscovered) return false;
            return true;
        }

        public static IReadOnlyList<MainGameRegionDeposit> Deposits(MainGameColony c)
        {
            var ctrl = MainGameController.Instance;
            if (c == null || c.Board == null || ctrl == null) { deposits.Clear(); return deposits; }
            if (cachedFor == c && cachedCamp == c.ActiveCampIndex && Time.unscaledTime >= cachedAt && Time.unscaledTime < cachedAt + 0.4f)
                return deposits;
            cachedFor = c; cachedCamp = c.ActiveCampIndex; cachedAt = Time.unscaledTime;
            deposits.Clear();
            int home = HomeTile(c);
            ctrl.TryGetCell(home, out Vector2Int homeCell);

            var raw = new List<(int tile, Vector2Int cell, MainGameRegionDepositKind kind, bool hidden, SectorNode node)>();
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                var t = c.Board.At(i);
                if (!IsIce(t)) continue;
                if (!t.Revealed && c.ShouldHoldSecondaryIce(i)) continue;
                if (!ctrl.TryGetCell(i, out Vector2Int cell)) continue;
                raw.Add((i, cell, MainGameRegionDepositKind.Ice, !t.Revealed, null));
            }
            var sm = SectorManager.Instance;
            for (int si = 0; sm?.Sectors != null && si < sm.Sectors.Count; si++)
            {
                if (sm.Sectors[si]?.Nodes == null) continue;
                foreach (var n in sm.Sectors[si].Nodes)
                {
                    if (n == null || n.type == SectorNode.NodeType.Nexus || !MainGameSectorDepositBootstrap.IsMysteryNode(n)) continue;
                    if (!ctrl.TryGetTileIndex(n.position, out int tile)) continue;
                    if (!ctrl.TryGetCell(tile, out Vector2Int cell)) continue;
                    if (si > 0 && ColonyTileGrid.HexDistance(homeCell, cell) > 30) continue;
                    bool hidden = NodeHidden(n);
                    if (hidden && (n.questionMarkGO == null || !n.questionMarkGO.activeSelf)) continue;
                    if (!hidden && n.visualGO == null) continue;
                    raw.Add((tile, cell, KindOf(n.type), hidden, n));
                }
            }
            raw.Sort((x, y) => x.tile.CompareTo(y.tile));

            var used = new bool[raw.Count];
            for (int i = 0; i < raw.Count; i++)
            {
                if (used[i]) continue;
                used[i] = true;
                var d = new MainGameRegionDeposit { Tile = raw[i].tile, Kind = raw[i].kind };
                var members = new List<int> { i };
                for (int m = 0; m < members.Count; m++)
                {
                    var cur = raw[members[m]];
                    for (int j = i + 1; j < raw.Count; j++)
                    {
                        if (used[j] || raw[j].kind != cur.kind) continue;
                        if (ColonyTileGrid.HexDistance(cur.cell, raw[j].cell) > GroupHex) continue;
                        used[j] = true;
                        members.Add(j);
                    }
                }
                Vector2 sum = Vector2.zero;
                int bestDist = int.MaxValue;
                bool anyHidden = false;
                foreach (int m in members) if (raw[m].hidden) anyHidden = true;
                foreach (int m in members)
                {
                    var r = raw[m];
                    if (!d.Tiles.Contains(r.tile)) d.Tiles.Add(r.tile);
                    if (r.node != null) d.Nodes.Add(r.node);
                    sum += TilePos(ctrl, r.tile);
                    int hd = ColonyTileGrid.HexDistance(homeCell, r.cell);
                    if ((!anyHidden || r.hidden) && hd < bestDist) { bestDist = hd; d.Tile = r.tile; }
                }
                d.Hidden = anyHidden;
                d.Dist = bestDist == int.MaxValue ? 0 : bestDist;
                d.Pos = sum / members.Count;
                var node0 = d.Nodes.Count > 0 ? d.Nodes[0] : null;
                d.Label = d.Kind == MainGameRegionDepositKind.Feature && node0 != null && !string.IsNullOrEmpty(node0.labelOverride)
                    ? node0.labelOverride : KindName(d.Kind);
                deposits.Add(d);
            }
            deposits.Sort((x, y) => x.Dist != y.Dist ? x.Dist.CompareTo(y.Dist) : x.Tile.CompareTo(y.Tile));
            if (c.TerraformChapterActive) AddLegacySites(c, ctrl, homeCell);
            return deposits;
        }

        static bool IsLegacy(MainGameColony c, MainGameGlobeAnomalySave a) =>
            a != null && !a.isTimedOpportunity && !a.completed && !a.expired && a.sectorIndex == c.ActiveCampIndex && !IsRegionScan(a);

        /// <summary>Keeps the region's original fixed scans reachable: each one without a matching hidden
        /// local deposit gets its own ? on open ground near camp and keeps its old outcome.</summary>
        static void AddLegacySites(MainGameColony c, MainGameController ctrl, Vector2Int homeCell)
        {
            if (legacyOwner != c) { legacyTiles.Clear(); legacyOwner = c; }
            var claimed = new HashSet<MainGameRegionDeposit>();
            var sites = new List<MainGameRegionDeposit>();
            int slot = 0;
            foreach (var a in c.GlobeAnomalies)
            {
                if (!IsLegacy(c, a)) continue;
                MainGameRegionDeposit match = null;
                foreach (var d in deposits)
                    if (d.Hidden && !claimed.Contains(d) && ScanType(d.Kind) == a.AnomalyType) { match = d; break; }
                if (match != null) { claimed.Add(match); continue; }
                if (a.AnomalyType != MainGameGlobeAnomalyType.SubsurfaceIceAquifer) continue;
                int tile = LegacySiteTile(c, ctrl, homeCell, a, slot++, sites);
                if (tile < 0) continue;
                var kind = a.AnomalyType switch
                {
                    MainGameGlobeAnomalyType.SubsurfaceIceAquifer => MainGameRegionDepositKind.Ice,
                    MainGameGlobeAnomalyType.OreVein => MainGameRegionDepositKind.Minerals,
                    MainGameGlobeAnomalyType.LavaTubeCavern => MainGameRegionDepositKind.Iron,
                    MainGameGlobeAnomalyType.GeothermalVent => MainGameRegionDepositKind.Feature,
                    _ => MainGameRegionDepositKind.Regolith
                };
                ctrl.TryGetCell(tile, out Vector2Int cell);
                var s = new MainGameRegionDeposit { Tile = tile, Kind = kind, Hidden = true, Pos = TilePos(ctrl, tile), Dist = ColonyTileGrid.HexDistance(homeCell, cell), Label = KindName(kind), Legacy = a };
                s.Tiles.Add(tile);
                sites.Add(s);
                legacyTiles[a.id] = tile;
            }
            deposits.AddRange(sites);
        }

        static readonly Dictionary<string, int> legacyTiles = new();
        static MainGameColony legacyOwner;
        public static int LegacyTileFor(MainGameColony c, MainGameGlobeAnomalySave a) =>
            legacyOwner == c && a != null && legacyTiles.TryGetValue(a.id, out int t) ? t : -1;

        static int LegacySiteTile(MainGameColony c, MainGameController ctrl, Vector2Int homeCell, MainGameGlobeAnomalySave a, int slot, List<MainGameRegionDeposit> taken)
        {
            if (legacyTiles.TryGetValue(a.id, out int kept) && kept >= 0 && kept < c.Board.Tiles.Count
                && c.Board.At(kept).Building == MainGameBuildingId.None && c.Board.At(kept).DepositLeft <= 0) return kept;
            int h = 17;
            foreach (char ch in a.id) h = h * 31 + ch;
            float want = ((h & 0x7fffffff) % 360) * Mathf.Deg2Rad;
            Vector2 home = TilePos(ctrl, HomeTile(c));
            int best = -1; float bestScore = float.MaxValue;
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                var t = c.Board.At(i);
                if (t.Building != MainGameBuildingId.None || t.DepositLeft > 0) continue;
                if (!ctrl.TryGetCell(i, out Vector2Int cell)) continue;
                int dist = ColonyTileGrid.HexDistance(homeCell, cell);
                if (dist < 5 || dist > 9) continue;
                bool near = false;
                foreach (var d in deposits) if (ctrl.TryGetCell(d.Tile, out Vector2Int dc) && ColonyTileGrid.HexDistance(dc, cell) < 4) { near = true; break; }
                if (!near) foreach (var d in taken) if (ctrl.TryGetCell(d.Tile, out Vector2Int dc) && ColonyTileGrid.HexDistance(dc, cell) < 4) { near = true; break; }
                if (near) continue;
                Vector2 off = TilePos(ctrl, i) - home;
                float ang = Mathf.Atan2(off.y, off.x);
                float score = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, want * Mathf.Rad2Deg)) + Mathf.Abs(dist - 7) * 4f;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        /// <summary>Board tile shown for a scan in the regional view.</summary>
        public static int ViewTile(MainGameColony c, MainGameGlobeAnomalySave a)
        {
            if (a == null) return -1;
            if (IsRegionScan(a)) return ScanTile(a);
            foreach (var d in Deposits(c)) if (d.Legacy == a) return d.Tile;
            return -1;
        }

        public static int HiddenCount(MainGameColony c)
        {
            int n = 0;
            foreach (var d in Deposits(c)) if (d.Hidden) n++;
            return n;
        }

        public static MainGameRegionDeposit At(MainGameColony c, int tile)
        {
            foreach (var d in Deposits(c)) if (d.Has(tile)) return d;
            return null;
        }

        public static MainGameRegionDeposit NearestHidden(MainGameColony c, MainGameRegionDepositKind kind)
        {
            foreach (var d in Deposits(c)) if (d.Hidden && d.Kind == kind) return d;
            return null;
        }

        public static bool AnyFound(MainGameColony c, MainGameRegionDepositKind kind)
        {
            foreach (var d in Deposits(c)) if (!d.Hidden && d.Kind == kind) return true;
            return false;
        }

        public static MainGameGlobeAnomalySave ScanFor(MainGameColony c, MainGameRegionDeposit d)
        {
            if (c == null || d == null) return null;
            if (d.Legacy != null) return d.Legacy;
            foreach (var a in c.GlobeAnomalies)
                if (IsRegionScan(a) && a.sectorIndex == c.ActiveCampIndex && !a.completed && !a.expired && d.Has(ScanTile(a))) return a;
            return null;
        }

        /// <summary>Deposits the current Prologue step lets the player scan.</summary>
        public static List<MainGameRegionDeposit> PrologueAllowed(MainGameColony c)
        {
            var list = new List<MainGameRegionDeposit>();
            var kind = MainGamePrologueGlobe.Current(c);
            if (kind == MainGamePrologueGlobe.Survey.None) return list;
            int target = MainGamePrologueGlobe.RunningTile >= 0 && MainGamePrologueGlobe.Scanning(c)
                ? MainGamePrologueGlobe.RunningTile : MainGamePrologueGlobe.CachedTargetTile();
            if (target < 0) return list;
            var main = At(c, target);
            if (main == null)
            {
                var ctrl = MainGameController.Instance;
                var t = c.Board.At(target);
                main = new MainGameRegionDeposit
                {
                    Tile = target, Hidden = true, Pos = TilePos(ctrl, target),
                    Kind = IsIce(t) ? MainGameRegionDepositKind.Ice : MainGameRegionDepositKind.Minerals,
                    Dist = c.Dist(HomeTile(c), target)
                };
                main.Tiles.Add(target);
                main.Label = KindName(main.Kind);
            }
            list.Add(main);
            if (MainGamePrologueGlobe.Scanning(c) || kind == MainGamePrologueGlobe.Survey.SecondIce) return list;
            int reach = kind switch
            {
                MainGamePrologueGlobe.Survey.Ice => LandingSiteResourceLayout.FirstObjectiveIceMaxHex,
                MainGamePrologueGlobe.Survey.Minerals => MainGameColony.SecondIceSurveyReachHex,
                _ => LandingSiteResourceLayout.SurveyCorridorMaxHex
            };
            foreach (var d in Deposits(c))
            {
                if (d == main || !d.Hidden || d.Dist > reach) continue;
                if (kind != MainGamePrologueGlobe.Survey.Other && d.Kind != main.Kind) continue;
                list.Add(d);
            }
            return list;
        }
    }

    public sealed partial class MainGameColony
    {
        /// <summary>Existing scan length for this kind of deposit in this region.</summary>
        public float RegionScanDays(int sector, MainGameGlobeAnomalyType type)
        {
            if (sector >= 0 && sector < SectorAnomalyTemplates.Length)
                foreach (var t in SectorAnomalyTemplates[sector]) if (t.Type == type) return t.Days;
            foreach (var set in SectorAnomalyTemplates)
                foreach (var t in set) if (t.Type == type) return t.Days;
            return 21f;
        }

        public MainGameGlobeAnomalySave EnsureRegionScan(MainGameRegionDeposit d)
        {
            if (d == null) return null;
            var have = MainGameRegionScan.ScanFor(this, d);
            if (have != null) return have;
            int s = ActiveCampIndex;
            string id = MainGameRegionScan.ScanId(s, d.Tile);
            var old = FindGlobeAnomaly(id);
            if (old != null) globeAnomalies.Remove(old);
            var type = MainGameRegionScan.ScanType(d.Kind);
            var baseLL = SectorBaseLatLon[Mathf.Clamp(s, 0, SectorBaseLatLon.Length - 1)];
            var a = new MainGameGlobeAnomalySave
            {
                id = id, sectorIndex = s, type = (int)type, name = "Unknown Deposit",
                latDeg = baseLL.lat, lonDeg = baseLL.lon, scanDaysTotal = RegionScanDays(s, type)
            };
            globeAnomalies.Add(a);
            return a;
        }

        /// <summary>Moves an unfinished fixed scan of this camp onto the nearest matching local deposit.</summary>
        public void AdoptLegacyRegionScans()
        {
            if (!TerraformChapterActive || Board == null) return;
            int s = ActiveCampIndex;
            for (int i = 0; i < globeAnomalies.Count; i++)
            {
                var a = globeAnomalies[i];
                if (a == null || a.isTimedOpportunity || a.completed || a.expired || a.sectorIndex != s || MainGameRegionScan.IsRegionScan(a)) continue;
                MainGameRegionDeposit pick = null;
                foreach (var d in MainGameRegionScan.Deposits(this))
                {
                    if (!d.Hidden || d.Legacy != null || MainGameRegionScan.ScanFor(this, d) != null) continue;
                    if (MainGameRegionScan.ScanType(d.Kind) == a.AnomalyType) { pick = d; break; }
                }
                if (pick == null) continue;
                var r = EnsureRegionScan(pick);
                r.scanDaysTotal = a.scanDaysTotal;
                r.scanDaysDone = a.scanDaysDone;
                if (activeGlobeScanId == a.id) activeGlobeScanId = r.id;
                a.expired = true;
            }
            MainGameRegionScan.Invalidate();
        }

        /// <summary>A legacy ice scan shown on the regional map seeds its new ice where that ? was drawn.</summary>
        int LegacyIceSite(MainGameGlobeAnomalySave a)
        {
            if (!MainGamePlanetMapUI.CleanGlobe) return -1;
            int tile = MainGameRegionScan.LegacyTileFor(this, a);
            if (tile < 0 || tile >= Board.Tiles.Count) return -1;
            var t = Board.At(tile);
            if (t.Building != MainGameBuildingId.None || t.DepositLeft > 0) return -1;
            t.Feature = MainGameFeature.Ice;
            t.DepositLeft = 60;
            return tile;
        }

        void UnlockRegionDeposit(MainGameController ctrl, MainGameGlobeAnomalySave a)
        {
            int tile = MainGameRegionScan.ScanTile(a);
            if (tile < 0 || tile >= Board.Tiles.Count) return;
            MainGameRegionScan.Invalidate();
            var d = MainGameRegionScan.At(this, tile);
            var tiles = d != null ? new List<int>(d.Tiles) : new List<int> { tile };
            var ice = new List<int>();
            foreach (int t in tiles) if (MainGameRegionScan.IsIce(Board.At(t))) ice.Add(t);
            if (ice.Count > 0)
            {
                RevealIceTilesForSurvey(ice);
                foreach (int t in ice) { Board.At(t).Lit = true; MainGameIceMarkers.Instance?.OnTileRevealed(t); }
                DiscoverySystem.MarkTypeKnownWithoutMassReveal("Ice");
            }
            foreach (int t in tiles)
            {
                var bt = Board.At(t);
                if (!MainGameRegionScan.IsIce(bt)) { bt.Revealed = true; bt.Lit = true; }
                MainGameResourceFog.RevealNearTile(ctrl, t);
            }
            if (d != null)
            {
                foreach (var n in d.Nodes)
                {
                    if (n.isExplored) continue;
                    MainGameResourceFog.RevealNearWorld(n.position);
                }
                string key = d.Kind switch
                {
                    MainGameRegionDepositKind.Iron => "Iron",
                    MainGameRegionDepositKind.Regolith => "Regolith",
                    MainGameRegionDepositKind.Gas => "Gas",
                    MainGameRegionDepositKind.Ice => "Ice",
                    _ => "Minerals"
                };
                DiscoverySystem.MarkTypeKnownWithoutMassReveal(key);
                a.name = d.Label + " Deposit";
            }
            MainGameRegionScan.Invalidate();
        }
    }
}
