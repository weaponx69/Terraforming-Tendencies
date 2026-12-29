using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Broken / scrammed buildings wait for the player's sign-off before crew repair or restart them
    /// (Brian 2026-12-18 "Lets fix everything"). A broken building (hazard damage) or a scrammed reactor keeps
    /// <see cref="MainGameTile.RepairApproved"/> false until the player presses Approve Repair / Restart Reactor in the
    /// building's right-click menu or on its alert row. Crew never start on their own before that.
    /// Flooded buildings come back by themselves when the water drains, so they need no sign-off.
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>A finished building that is broken by damage and still needs repair work.</summary>
        public bool IsRepairableBroken(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return false;
            var t = Board.At(tile);
            return t.Building != MainGameBuildingId.None && t.Broken && t.RepairLeft > 0
                && t.BrokenBy != (int)MainGameHazard.Flood;
        }

        /// <summary>Breakdown decision events: jury-rigged and running at half output until a full repair.</summary>
        public bool IsBypassed(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return false;
            var t = Board.At(tile);
            return t.Building != MainGameBuildingId.None && t.Bypassed && !t.Broken;
        }

        /// <summary>Output share of a building: half while jury-rigged, otherwise full.</summary>
        public float BypassOutputFactor(MainGameTile t) => t != null && t.Bypassed ? BreakdownBypassOutput : 1f;

        public const float BreakdownBypassOutput = 0.5f;

        /// <summary>Broken (damaged or flooded), scrammed, or jury-rigged: worth a marker / alert.</summary>
        public bool IsOfflineBuilding(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return false;
            var t = Board.At(tile);
            if (t.Building == MainGameBuildingId.None) return false;
            return t.Broken || IsBypassed(tile) || (t.ScramLeft > 0 && IsReactor(t.Building));
        }

        /// <summary>Broken or scrammed and still waiting for the player's sign-off.</summary>
        public bool NeedsRepairSignoff(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return false;
            var t = Board.At(tile);
            if (t.RepairApproved) return false;
            return IsRepairableBroken(tile) || IsBypassed(tile) || IsScrammed(tile);
        }

        /// <summary>HGW-407 pass 4: first scrammed reactor waiting for the player's Restart Reactor, or -1.</summary>
        public int ScramAwaitingRestart()
        {
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var t = Board.At(i);
                if (t.ScramLeft > 0 && !t.RepairApproved && !t.Broken && IsScrammed(i)) return i;
            }
            return -1;
        }

        public int ScramsAwaitingRestartCount()
        {
            int n = 0;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var t = Board.At(i);
                if (t.ScramLeft > 0 && !t.RepairApproved && !t.Broken && IsScrammed(i)) n++;
            }
            return n;
        }

        /// <summary>Approves the restart of every scrammed reactor still waiting for sign-off.</summary>
        public string RestartWaitingReactors()
        {
            string msg = "";
            int n = 0;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var t = Board.At(i);
                if (t.ScramLeft <= 0 || t.RepairApproved || t.Broken || !IsScrammed(i)) continue;
                if (ApproveRepair(i, out string m)) { msg = m; n++; }
            }
            return n > 1 ? $"Restart approved for {n} reactors: an Engineer (or Generalist) will restart them." : msg;
        }

        /// <summary>Repair / restart work may go ahead (not waiting for sign-off).</summary>
        public bool RepairCleared(int tile) => !NeedsRepairSignoff(tile);

        /// <summary>Tiles that are broken or scrammed right now.</summary>
        public List<int> OfflineBuildingTiles()
        {
            var list = new List<int>();
            for (int i = 0; i < Board.Tiles.Count; i++)
                if (IsOfflineBuilding(i)) list.Add(i);
            return list;
        }

        public static string BuildingDisplayName(MainGameTile t) =>
            t == null || t.Building == MainGameBuildingId.None ? "building"
            : t.Building == MainGameBuildingId.CommandPost ? MainGameOutpostHub.HubName
            : MainGameData.Get(t.Building).DisplayName;

        /// <summary>Player sign-off: crew may now repair the broken building or restart the scrammed reactor.</summary>
        public bool ApproveRepair(int tile, out string message)
        {
            message = "";
            if (tile < 0 || tile >= Board.Tiles.Count) { message = "No building there."; return false; }
            var t = Board.At(tile);
            string name = BuildingDisplayName(t);
            if (!IsRepairableBroken(tile) && !IsBypassed(tile) && !IsScrammed(tile))
            {
                message = t.Broken && t.BrokenBy == (int)MainGameHazard.Flood
                    ? $"The {name} is under flood water. It comes back on its own when the water drains."
                    : $"The {name} is not broken or scrammed.";
                return false;
            }
            if (t.RepairApproved)
            {
                message = IsScrammed(tile) ? $"The {name} restart is already approved." : $"The {name} repair is already approved.";
                return false;
            }
            t.RepairApproved = true;
            t.BreakdownDecided = true; // breakdown decision events: approving here answers the breakdown too
            DropBreakdownWindow(tile);
            message = IsBypassed(tile)
                ? $"Full repair approved: an Engineer or Builder will properly repair the jury-rigged {name} ({t.RepairLeft} crew-hours). It keeps running at half output meanwhile."
                : IsScrammed(tile)
                ? $"Restart approved: an Engineer (or Generalist) will restart the {name}."
                : $"Repair approved: an Engineer or Builder will repair the {name} ({t.RepairLeft} crew-hours).";
            AssignJobs(null);
            return true;
        }

        /// <summary>Short status for the marker and alerts.</summary>
        public string OfflineStatusLine(int tile)
        {
            if (!IsOfflineBuilding(tile)) return "";
            var t = Board.At(tile);
            if (IsScrammed(tile) && !t.Broken)
                return t.RepairApproved ? "SCRAMMED - restart approved" : "SCRAMMED - right-click: Restart Reactor";
            if (IsBypassed(tile))
            {
                if (!t.RepairApproved) return "JURY-RIGGED - 50% output - right-click: Approve Full Repair";
                return CrewAt(tile, ColonistState.Building).Count > 0
                    ? $"JURY-RIGGED - 50% output - REPAIRING ({t.RepairLeft} crew-hours left)"
                    : "JURY-RIGGED - 50% output - full repair approved, waiting for crew";
            }
            if (t.BrokenBy == (int)MainGameHazard.Flood) return "OFFLINE - flooded";
            if (t.RepairLeft <= 0) return "OFFLINE / BROKEN";
            if (!t.RepairApproved) return "OFFLINE / BROKEN - right-click: Approve Repair";
            var crew = CrewAt(tile, ColonistState.Building);
            return crew.Count > 0 ? $"REPAIRING - {t.RepairLeft} crew-hours left" : "REPAIR APPROVED - waiting for crew";
        }

        /// <summary>Marker headline (switches from BROKEN to REPAIRING once crew are working on it).</summary>
        public string OfflineMarkerHeadline(int tile)
        {
            var t = Board.At(tile);
            if (IsScrammed(tile) && !t.Broken) return "SCRAMMED";
            if (IsBypassed(tile))
                return t.RepairApproved && CrewAt(tile, ColonistState.Building).Count > 0 ? "REPAIRING (50%)" : "JURY-RIGGED 50%";
            if (t.Broken && t.RepairApproved)
                return CrewAt(tile, ColonistState.Building).Count > 0 ? "REPAIRING" : "REPAIR APPROVED";
            return "OFFLINE / BROKEN";
        }
    }
}
