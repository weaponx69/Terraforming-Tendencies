using System;
using System.Collections.Generic;
using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-358 (Brian approved 2026-12-26): buildable camp / colony paths. The player lays graded, compacted
    /// regolith walkways tile by tile around the camp; a path crew grades and compacts each ordered tile over
    /// continuous real work hours (never 7-day shifts). Built paths persist per tile in the save, and colonists
    /// prefer them and walk faster on them.
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>Materials to grade and compact one path tile (camp paths reuse local regolith).</summary>
        public const int CampPathMaterialsCost = 1;
        /// <summary>Path crew size (colonists grading and compacting).</summary>
        public const float CampPathCrewSize = 2f;
        /// <summary>Crew-hours to grade and compact one ~4 m path tile.</summary>
        public const float CampPathCrewHoursPerTile = 6f;
        /// <summary>Walking pace on a built compacted path versus loose regolith (+30%).</summary>
        public const float CampPathSpeedMultiplier = 1.3f;

        /// <summary>Bumped whenever a path is ordered, cancelled, removed or finished (visuals rebuild on change).</summary>
        public int CampPathVersion { get; private set; }

        public bool CampPathTileValid(int tile) => tile >= 0 && tile < Board.Tiles.Count;

        public bool HasCampPath(int tile) => CampPathTileValid(tile) && Board.At(tile).CampPath;

        public bool IsCampPathOrdered(int tile) => CampPathTileValid(tile) && Board.At(tile).CampPathOrdered && !Board.At(tile).CampPath;

        public int BuiltCampPathCount()
        {
            int n = 0;
            foreach (var t in Board.Tiles) if (t.CampPath) n++;
            return n;
        }

        public int OrderedCampPathCount()
        {
            int n = 0;
            foreach (var t in Board.Tiles) if (t.CampPathOrdered && !t.CampPath) n++;
            return n;
        }

        public float CampPathProgress(int tile)
        {
            if (!CampPathTileValid(tile)) return 0f;
            var t = Board.At(tile);
            if (t.CampPath) return 1f;
            if (!t.CampPathOrdered) return 0f;
            return Mathf.Clamp01(t.CampPathHoursDone / CampPathCrewHoursPerTile);
        }

        public bool CanOrderCampPath(int tile, out string why)
        {
            why = "";
            if (!CampPathTileValid(tile)) { why = "That spot is outside the camp grid."; return false; }
            var t = Board.At(tile);
            if (t.CampPath) { why = "A camp path is already built here."; return false; }
            if (t.CampPathOrdered) { why = "The path crew is already grading this tile."; return false; }
            if (IsFootprintClaimed(tile)) { why = "That ground is under a building's footprint."; return false; }
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < CampPathMaterialsCost) { why = $"Needs {CampPathMaterialsCost} Materials (have {have})."; return false; }
            return true;
        }

        public bool TryOrderCampPath(int tile, out string message)
        {
            if (!CanOrderCampPath(tile, out message)) return false;
            var t = Board.At(tile);
            TrySpendStock(MainGameResourceId.Minerals, CampPathMaterialsCost);
            t.CampPathOrdered = true;
            t.CampPathHoursDone = 0f;
            t.CampPathOrder = ++campPathOrderCounter;
            CampPathVersion++;
            float hours = CampPathCrewHoursPerTile / CampPathCrewSize;
            message = $"Camp path ordered (-{CampPathMaterialsCost} Materials). The path crew grades and compacts it in about {Math.Max(1, Math.Ceiling(hours))} work hours.";
            return true;
        }

        /// <summary>Cancel an ordered (unfinished) path tile, or pull up a built one. Refunds the tile's Materials.</summary>
        public bool TryRemoveCampPath(int tile, out string message)
        {
            message = "No camp path here.";
            if (!CampPathTileValid(tile)) return false;
            var t = Board.At(tile);
            if (!t.CampPath && !t.CampPathOrdered) return false;
            bool built = t.CampPath;
            t.CampPath = false;
            t.CampPathOrdered = false;
            t.CampPathHoursDone = 0f;
            t.CampPathOrder = 0;
            AddStock(MainGameResourceId.Minerals, CampPathMaterialsCost);
            CampPathVersion++;
            message = built
                ? $"Camp path pulled up (+{CampPathMaterialsCost} Materials)."
                : $"Camp path order cancelled (+{CampPathMaterialsCost} Materials).";
            return true;
        }

        int campPathOrderCounter;

        /// <summary>Next ordered tile the path crew works on (lowest order stamp).</summary>
        MainGameTile NextCampPathJob()
        {
            MainGameTile best = null;
            foreach (var t in Board.Tiles)
            {
                if (!t.CampPathOrdered || t.CampPath) continue;
                if (best == null || t.CampPathOrder < best.CampPathOrder) best = t;
            }
            return best;
        }

        void ApplyCampPathWork(float crewHours, List<string> log)
        {
            int finished = 0;
            float left = crewHours;
            int guard = 0;
            while (left > 1e-4f && guard++ < 10000)
            {
                var t = NextCampPathJob();
                if (t == null) break;
                float need = CampPathCrewHoursPerTile - t.CampPathHoursDone;
                if (left + 1e-3f < need) { t.CampPathHoursDone += left; left = 0f; break; }
                left -= Math.Max(0f, need);
                t.CampPath = true;
                t.CampPathOrdered = false;
                t.CampPathHoursDone = CampPathCrewHoursPerTile;
                finished++;
            }
            if (finished > 0)
            {
                CampPathVersion++;
                log?.Add(finished == 1
                    ? "Path crew finished a compacted camp path tile."
                    : $"Path crew finished {finished} compacted camp path tiles.");
            }
            else if (crewHours > 0f) CampPathVersion++;
        }

        /// <summary>Every work hour: the path crew grades ordered tiles in placement order (continuous real time).</summary>
        public void TickCampPathWorkHour(List<string> log)
        {
            if (OutdoorWorkPaused || !ColonistsWorking) return;
            if (OrderedCampPathCount() == 0) return;
            ApplyCampPathWork(CampPathCrewSize * OutdoorStormBuildMult, log);
        }

        /// <summary>Time Skip: path crews keep grading through the skipped years (real time skip, no completion skip).</summary>
        public void AdvanceCampPathYears(float years, List<string> log)
        {
            if (years <= 0f || OrderedCampPathCount() == 0) return;
            if (OutdoorWorkPaused || !ColonistsWorking) return;
            float workHours = years * MainGameWorksData.HoursPerYear * (8f / 24f);
            ApplyCampPathWork(CampPathCrewSize * workHours, log);
        }

        public void DebugFinishAllCampPaths()
        {
            foreach (var t in Board.Tiles)
                if (t.CampPathOrdered && !t.CampPath) { t.CampPath = true; t.CampPathOrdered = false; t.CampPathHoursDone = CampPathCrewHoursPerTile; }
            CampPathVersion++;
        }

        // ── Colonist path preference / speed ──

        /// <summary>Neighbours of a tile: board tiles at hex distance 1.</summary>
        public void CampPathNeighbors(int tile, List<int> results)
        {
            results.Clear();
            for (int i = 0; i < Board.Tiles.Count; i++)
                if (i != tile && Dist(tile, i) == 1) results.Add(i);
        }

        /// <summary>
        /// Walking effort between two tiles counting built camp paths as faster going (cost 1/1.3 per path tile),
        /// following the cheapest route. Returns effort in "loose-regolith tile" units.
        /// </summary>
        public float CampPathTravelEffort(int from, int to)
        {
            int straight = Dist(from, to);
            if (straight <= 0 || BuiltCampPathCount() == 0) return Math.Max(0, straight);
            // Dijkstra over tiles within a small corridor around the trip.
            int n = Board.Tiles.Count;
            var cost = new float[n];
            var done = new bool[n];
            for (int i = 0; i < n; i++) cost[i] = float.MaxValue;
            if (from < 0 || from >= n || to < 0 || to >= n) return Math.Max(0, straight);
            cost[from] = 0f;
            float onPath = 1f / CampPathSpeedMultiplier;
            for (int iter = 0; iter < n; iter++)
            {
                int u = -1; float best = float.MaxValue;
                for (int i = 0; i < n; i++) if (!done[i] && cost[i] < best) { best = cost[i]; u = i; }
                if (u < 0 || u == to) break;
                done[u] = true;
                for (int v = 0; v < n; v++)
                {
                    if (v == u || done[v] || Dist(u, v) != 1) continue;
                    if (Dist(from, v) + Dist(v, to) > straight + 3) continue;
                    float step = Board.At(v).CampPath || Board.At(u).CampPath ? onPath : 1f;
                    if (cost[u] + step < cost[v]) cost[v] = cost[u] + step;
                }
            }
            return cost[to] < float.MaxValue ? Math.Min(cost[to], straight) : straight;
        }

        /// <summary>Builder walk seconds, shortened when the route runs along built camp paths.</summary>
        public float CampPathAdjustedWalkSeconds(int from, int to, float seconds)
        {
            if (seconds <= 0f || BuiltCampPathCount() == 0) return seconds;
            int straight = Dist(from, to);
            if (straight <= 0) return seconds;
            float effort = CampPathTravelEffort(from, to);
            return seconds * Mathf.Clamp(effort / straight, 1f / CampPathSpeedMultiplier, 1f);
        }
    }
}
