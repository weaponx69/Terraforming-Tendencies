using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>Compact status of a standing QRF (Quick Reaction Force) emergency-response team.</summary>
    public enum QrfTeamStatus
    {
        Ready = 0,
        EnRoute = 1,
        OnScene = 2,
        Returning = 3,
        Recovering = 4,
        CivilWork = 5
    }

    /// <summary>HGW-425: one standing QRF team — the colony's firefighters. No combat.</summary>
    [Serializable]
    public class MainGameQrfTeamSave
    {
        public string teamId = "";
        public string name = "QRF Alpha";
        public int homeSector;
        public List<int> crewIds = new();
        public int vehicle = (int)MainGameVehicle.PressurizedRover;
        public int gear = (int)MissionGearLoadout.StandardFieldKit;
        public int teamXp;
        public int missionsRun;
        public int missionsSucceeded;
        public List<string> ribbons = new();
        public string activeDeploymentId = "";
        public int formedYear;
        // HGW-431: QRF Martian Corps of Engineers civil work & heavy excavator.
        public string activeCivilJobId = "";
        public string divertedCivilJobId = "";
        public bool heavyExcavatorUpgraded;

        public MainGameVehicle VehicleKind => (MainGameVehicle)vehicle;
        public MissionGearLoadout GearKind => (MissionGearLoadout)Mathf.Clamp(gear, 0, 3);
    }

    public sealed class QrfTeamView
    {
        public MainGameQrfTeamSave Team;
        public QrfTeamStatus Status;
        public string StatusLabel;
        public string StationName;
        public string RankName;
        public int VeteranBonusPct;
        public string Assignment;
        public float EtaDays;
        public float DistanceKm;
        public List<string> CrewLines = new();
    }

    /// <summary>
    /// HGW-425 (approved by Brian Perry 2026-12-31 6:42 AM ET): QRF teams — standing Quick Reaction Force
    /// emergency-response crews (geologists, medics, engineers, pilots; no combat) that act like the colony's
    /// firefighters. Formed once, kept on call at a home station, dispatched in one click to Globe missions,
    /// travelling the real great-circle distance at the existing realistic vehicle speeds.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public const int QrfMaxTeamsCap = 4;
        /// <summary>Fire-station prevention: a Ready QRF on standby at its home camp adds this to that camp's readiness score.</summary>
        public const int QrfStandbyReadinessBonus = 6;

        static readonly string[] QrfCallSigns = { "QRF Alpha", "QRF Bravo", "QRF Charlie", "QRF Delta" };

        readonly List<MainGameQrfTeamSave> qrfTeams = new();
        bool qrfFirstTeamFormed;

        public IReadOnlyList<MainGameQrfTeamSave> QrfTeams => qrfTeams;
        public bool QrfFirstTeamFormed => qrfFirstTeamFormed || qrfTeams.Count > 0;

        /// <summary>Brian 2026-12-31 7:11 AM: each QRF team is based at a QRF Station, so teams are capped by stations built (max 4 call signs).</summary>
        public int MaxQrfTeams() => Math.Min(QrfMaxTeamsCap, CountQrfStations());

        /// <summary>Finished, unbroken QRF Stations at one camp (the camp in view, or another camp's stored snapshot).</summary>
        public int CountQrfStationsAt(int sector)
        {
            int n = 0;
            if (sector == ActiveCampIndex || planetSectors == null || sector < 0 || sector >= planetSectors.Count)
            {
                if (Board == null) return 0;
                foreach (var t in Board.Tiles)
                    if (t != null && t.Building == MainGameBuildingId.QrfStation && !t.Broken) n++;
                return n;
            }
            var sec = planetSectors[sector];
            if (sec == null || string.IsNullOrEmpty(sec.SnapshotJson)) return 0;
            try
            {
                var snap = JsonUtility.FromJson<MainGameGameSnapshot>(sec.SnapshotJson);
                if (snap?.colony?.tiles == null) return 0;
                foreach (var t in snap.colony.tiles)
                    if (t != null && t.building == (int)MainGameBuildingId.QrfStation && !t.broken) n++;
            }
            catch (System.Exception) { }
            return n;
        }

        /// <summary>Finished QRF Stations across every founded camp.</summary>
        public int CountQrfStations()
        {
            int n = CountQrfStationsAt(ActiveCampIndex);
            if (planetSectors != null)
                for (int i = 0; i < planetSectors.Count; i++)
                    if (i != ActiveCampIndex && planetSectors[i] != null && planetSectors[i].Founded) n += CountQrfStationsAt(i);
            return n;
        }

        public int CountQrfTeamsAt(int sector)
        {
            int n = 0;
            foreach (var t in qrfTeams) if (t != null && t.homeSector == sector) n++;
            return n;
        }

        /// <summary>A team needs a free QRF Station at the camp in view, and the colony is capped at 4 call signs.</summary>
        public bool CanFormQrfTeam() => CanFormQrfTeam(out _);

        public bool CanFormQrfTeam(out string reason)
        {
            reason = "";
            if (qrfTeams.Count >= QrfMaxTeamsCap) { reason = $"All {QrfMaxTeamsCap} QRF call signs are in use."; return false; }
            int here = CountQrfStationsAt(ActiveCampIndex);
            if (here <= 0)
            {
                reason = CountQrfStations() <= 0
                    ? "Build a QRF Station at this camp first. Each QRF team needs its own station."
                    : $"No QRF Station at {CampNameOf(ActiveCampIndex)}. Build one here, or form the team at a camp that has a free station.";
                return false;
            }
            if (CountQrfTeamsAt(ActiveCampIndex) >= here)
            {
                reason = $"Every QRF Station at {CampNameOf(ActiveCampIndex)} already houses a team. Build another QRF Station.";
                return false;
            }
            return true;
        }

        public string NextQrfCallSign()
        {
            for (int i = 0; i < QrfCallSigns.Length; i++)
            {
                bool used = false;
                for (int t = 0; t < qrfTeams.Count; t++)
                    if (qrfTeams[t] != null && qrfTeams[t].name == QrfCallSigns[i]) { used = true; break; }
                if (!used) return QrfCallSigns[i];
            }
            return "QRF Team " + (qrfTeams.Count + 1);
        }

        public MainGameQrfTeamSave FindQrfTeam(string teamId)
        {
            if (string.IsNullOrEmpty(teamId)) return null;
            for (int i = 0; i < qrfTeams.Count; i++)
                if (qrfTeams[i] != null && qrfTeams[i].teamId == teamId) return qrfTeams[i];
            return null;
        }

        public MainGameQrfTeamSave FindQrfTeamOfColonist(int colonistId)
        {
            for (int t = 0; t < qrfTeams.Count; t++)
            {
                var team = qrfTeams[t];
                if (team?.crewIds != null && team.crewIds.Contains(colonistId)) return team;
            }
            return null;
        }

        public bool IsQrfMember(int colonistId) => FindQrfTeamOfColonist(colonistId) != null;

        public string CampNameOf(int sector)
        {
            if (planetSectors != null && sector >= 0 && sector < planetSectors.Count && planetSectors[sector]?.Def != null)
                return planetSectors[sector].Def.Name;
            return "Landing Basin";
        }

        // ── Crew lookup across every camp roster (live roster in view, stored crew elsewhere) ──

        MainGameColonistSave FindStoredCrew(int id, out int sector)
        {
            sector = -1;
            if (planetSectors == null) return null;
            for (int i = 0; i < planetSectors.Count; i++)
            {
                if (i == ActiveCampIndex || planetSectors[i]?.Crew == null) continue;
                foreach (var cs in planetSectors[i].Crew)
                    if (cs != null && cs.id == id) { sector = i; return cs; }
            }
            return null;
        }

        public bool TryGetCrewInfo(int id, out string name, out int skill, out int xp, out CrewFieldRole role, out int state, out int sickWeeks, out int sector)
        {
            name = ""; skill = 1; xp = 0; role = CrewFieldRole.Engineer; state = 0; sickWeeks = 0; sector = -1;
            var live = FindColonistById(id);
            if (live != null)
            {
                name = live.Name; skill = live.Skill; xp = live.Experience; role = GetColonistFieldRole(live);
                state = (int)live.State; sickWeeks = live.SickWeeksLeft; sector = ActiveCampIndex;
                return true;
            }
            var cs = FindStoredCrew(id, out sector);
            if (cs == null) return false;
            name = cs.name; skill = cs.skill; xp = cs.experience; state = cs.state; sickWeeks = cs.sickWeeksLeft;
            role = GetColonistFieldRole(new MainGameColonist { Id = cs.id, Traits = (ColonistTrait)cs.traits });
            return true;
        }

        void SetCrewStateAnywhere(int id, ColonistState state)
        {
            var live = FindColonistById(id);
            if (live != null) { live.RestoreStateFromSave(state, -1); return; }
            var cs = FindStoredCrew(id, out _);
            if (cs != null) { cs.state = (int)state; cs.jobTile = -1; }
        }

        int CrewStateAnywhere(int id)
        {
            var live = FindColonistById(id);
            if (live != null) return (int)live.State;
            var cs = FindStoredCrew(id, out _);
            return cs != null ? cs.state : -1;
        }

        int CrewSickWeeksAnywhere(int id)
        {
            var live = FindColonistById(id);
            if (live != null) return live.SickWeeksLeft;
            var cs = FindStoredCrew(id, out _);
            return cs != null ? cs.sickWeeksLeft : 0;
        }

        bool CrewExistsAnywhere(int id) => TryGetCrewInfo(id, out _, out _, out _, out _, out _, out _, out _);

        /// <summary>Specialists at the active camp who can join a QRF (plus current members when editing that team).</summary>
        public List<MainGameColonist> GetQrfAssignableColonists(string editingTeamId)
        {
            var list = new List<MainGameColonist>();
            if (Roster == null) return list;
            for (int i = 0; i < Roster.Count; i++)
            {
                var c = Roster[i];
                if (c == null) continue;
                var team = FindQrfTeamOfColonist(c.Id);
                if (team != null && team.teamId != editingTeamId) continue;
                if (c.State == ColonistState.Sick || c.State == ColonistState.Deployed
                    || c.State == ColonistState.Surveying || c.State == ColonistState.SuitingUp)
                    continue;
                list.Add(c);
            }
            list.Sort((a, b) =>
            {
                int cmp = b.Skill.CompareTo(a.Skill);
                return cmp != 0 ? cmp : a.Id.CompareTo(b.Id);
            });
            return list;
        }

        // ── Form / edit / stand down ──

        public bool FormQrfTeam(IReadOnlyList<int> crewIds, MainGameVehicle vehicle, MissionGearLoadout gear, out string teamId, out string error)
        {
            teamId = "";
            error = "";
            if (!CanFormQrfTeam(out error)) return false;
            if (!ValidateQrfCrew(crewIds, null, out var chosen, out error)) return false;
            if (vehicle == MainGameVehicle.Hopper && !HasHopper) vehicle = MainGameVehicle.PressurizedRover;

            var team = new MainGameQrfTeamSave
            {
                teamId = $"qrf_{Year}_{Week}_{qrfTeams.Count}_{Guid.NewGuid().ToString("N").Substring(0, 6)}",
                name = NextQrfCallSign(),
                homeSector = ActiveCampIndex,
                vehicle = (int)(vehicle == MainGameVehicle.Hopper ? MainGameVehicle.Hopper : MainGameVehicle.PressurizedRover),
                gear = (int)gear,
                formedYear = Year
            };
            foreach (var c in chosen)
            {
                team.crewIds.Add(c.Id);
                c.RestoreStateFromSave(ColonistState.QrfStandby, -1);
            }
            qrfTeams.Add(team);
            qrfFirstTeamFormed = true;
            teamId = team.teamId;
            Note($"{team.name} formed at {CampNameOf(team.homeSector)} with {team.crewIds.Count} specialists — on call for emergencies.");
            return true;
        }

        public bool UpdateQrfTeam(string teamId, IReadOnlyList<int> crewIds, MainGameVehicle vehicle, MissionGearLoadout gear, out string error)
        {
            error = "";
            var team = FindQrfTeam(teamId);
            if (team == null) { error = "That QRF team no longer exists."; return false; }
            var st = GetQrfStatus(team);
            if (st == QrfTeamStatus.EnRoute || st == QrfTeamStatus.OnScene || st == QrfTeamStatus.Returning)
            {
                error = $"{team.name} is out on a call — edit it when it is back at station.";
                return false;
            }
            if (team.homeSector != ActiveCampIndex)
            {
                error = $"{team.name} is stationed at {CampNameOf(team.homeSector)} — go there to change its crew.";
                return false;
            }
            if (!ValidateQrfCrew(crewIds, team.teamId, out var chosen, out error)) return false;
            if (vehicle == MainGameVehicle.Hopper && !HasHopper) vehicle = MainGameVehicle.PressurizedRover;

            foreach (int old in team.crewIds)
            {
                bool keep = false;
                foreach (var c in chosen) if (c.Id == old) { keep = true; break; }
                if (!keep && CrewStateAnywhere(old) == (int)ColonistState.QrfStandby)
                    SetCrewStateAnywhere(old, ColonistState.Idle);
            }
            team.crewIds.Clear();
            foreach (var c in chosen)
            {
                team.crewIds.Add(c.Id);
                if (c.State != ColonistState.Sick) c.RestoreStateFromSave(ColonistState.QrfStandby, -1);
            }
            team.vehicle = (int)(vehicle == MainGameVehicle.Hopper ? MainGameVehicle.Hopper : MainGameVehicle.PressurizedRover);
            team.gear = (int)gear;
            Note($"{team.name} roster updated ({team.crewIds.Count} specialists).");
            return true;
        }

        public bool StandDownQrfTeam(string teamId, out string error)
        {
            error = "";
            var team = FindQrfTeam(teamId);
            if (team == null) { error = "That QRF team no longer exists."; return false; }
            var st = GetQrfStatus(team);
            if (st == QrfTeamStatus.EnRoute || st == QrfTeamStatus.OnScene || st == QrfTeamStatus.Returning)
            {
                error = $"{team.name} is out on a call.";
                return false;
            }
            foreach (int id in team.crewIds)
                if (CrewStateAnywhere(id) == (int)ColonistState.QrfStandby) SetCrewStateAnywhere(id, ColonistState.Idle);
            qrfTeams.Remove(team);
            Note($"{team.name} stood down; its crew returned to camp work.");
            return true;
        }

        bool ValidateQrfCrew(IReadOnlyList<int> crewIds, string editingTeamId, out List<MainGameColonist> chosen, out string error)
        {
            chosen = new List<MainGameColonist>();
            error = "";
            if (crewIds == null || crewIds.Count == 0) { error = "Pick at least one specialist for the QRF."; return false; }
            if (crewIds.Count > MaxDeployCrewSize) { error = $"A QRF team has at most {MaxDeployCrewSize} specialists."; return false; }
            for (int i = 0; i < crewIds.Count; i++)
            {
                var col = FindColonistById(crewIds[i]);
                if (col == null) { error = "QRF crews are picked from the station camp's own specialists."; return false; }
                var other = FindQrfTeamOfColonist(col.Id);
                if (other != null && other.teamId != editingTeamId) { error = $"{col.Name} already serves on {other.name}."; return false; }
                if (col.State == ColonistState.Sick || col.State == ColonistState.Deployed
                    || col.State == ColonistState.Surveying || col.State == ColonistState.SuitingUp)
                { error = $"{col.Name} is not available for QRF duty."; return false; }
                if (!chosen.Contains(col)) chosen.Add(col);
            }
            // HGW-431: newly formed QRF teams need at least 1 Builder and 1 Engineer (existing teams remain valid until edited).
            if (string.IsNullOrEmpty(editingTeamId))
            {
                bool hasBuilder = false, hasEngineer = false;
                foreach (var c in chosen)
                {
                    if (c.Has(ColonistTrait.Builder)) hasBuilder = true;
                    if (c.Has(ColonistTrait.Engineer)) hasEngineer = true;
                }
                if (!hasBuilder || !hasEngineer)
                {
                    error = "A QRF Corps of Engineers team needs at least 1 Builder and 1 Engineer.";
                    return false;
                }
            }
            return true;
        }

        // ── Status, rank, readiness ──

        public MainGameCrewDeploymentSave FindQrfDeployment(MainGameQrfTeamSave team)
        {
            if (team == null) return null;
            for (int i = 0; i < activeCrewDeployments.Count; i++)
            {
                var d = activeCrewDeployments[i];
                if (d != null && d.IsActive && d.qrfTeamId == team.teamId) return d;
            }
            return null;
        }

        public QrfTeamStatus GetQrfStatus(MainGameQrfTeamSave team)
        {
            if (team == null) return QrfTeamStatus.Ready;
            var dep = FindQrfDeployment(team);
            if (dep != null)
            {
                return dep.Phase switch
                {
                    CrewDeployPhase.Outbound => QrfTeamStatus.EnRoute,
                    CrewDeployPhase.OnSite => QrfTeamStatus.OnScene,
                    CrewDeployPhase.Returning => QrfTeamStatus.Returning,
                    _ => QrfTeamStatus.Ready
                };
            }
            if (team.crewIds != null)
                foreach (int id in team.crewIds)
                    if (CrewSickWeeksAnywhere(id) > 0 || CrewStateAnywhere(id) == (int)ColonistState.Sick)
                        return QrfTeamStatus.Recovering;
            if (FindActiveCivilJobForTeam(team) != null) return QrfTeamStatus.CivilWork;
            return QrfTeamStatus.Ready;
        }

        public static string QrfStatusLabel(QrfTeamStatus s) => s switch
        {
            QrfTeamStatus.EnRoute => "EN ROUTE",
            QrfTeamStatus.OnScene => "ON SCENE",
            QrfTeamStatus.Returning => "RETURNING",
            QrfTeamStatus.Recovering => "RECOVERING",
            QrfTeamStatus.CivilWork => "CIVIL WORK",
            _ => "READY"
        };

        public static string QrfRankName(int teamXp) => teamXp >= 30 ? "Veteran" : (teamXp >= 12 ? "Seasoned" : "Rookie");

        /// <summary>A veteran team responds better: Seasoned +3%, Veteran +6% mission odds.</summary>
        public static int QrfVeteranBonusPct(int teamXp) => teamXp >= 30 ? 6 : (teamXp >= 12 ? 3 : 0);

        public bool IsQrfReady(MainGameQrfTeamSave team) => team != null && GetQrfStatus(team) == QrfTeamStatus.Ready && team.crewIds.Count > 0;

        public int CountReadyQrfTeams()
        {
            int n = 0;
            foreach (var t in qrfTeams) if (IsQrfReady(t)) n++;
            return n;
        }

        /// <summary>Fire-station prevention: a Ready QRF on standby covers camps within this great-circle distance of its station.</summary>
        public const float QrfStandbyCoverageKm = 3000f;
        /// <summary>Readiness points a camp gains from a Ready QRF stationed at a nearby camp (half the home-station bonus).</summary>
        public const int QrfNearbyStandbyReadinessBonus = 3;

        /// <summary>Fire-station prevention: readiness points from Ready QRF teams on standby at this camp's station, plus nearby stations.</summary>
        public int QrfStandbyReadinessBonusFor(int sectorIndex)
        {
            int bonus = 0;
            var here = SectorLatLon(sectorIndex);
            foreach (var t in qrfTeams)
            {
                if (t == null || !IsQrfReady(t)) continue;
                if (t.homeSector == sectorIndex) { bonus += QrfStandbyReadinessBonus; continue; }
                var st = SectorLatLon(t.homeSector);
                if (MarsGreatCircleKm(here.lat, here.lon, st.lat, st.lon) <= QrfStandbyCoverageKm) bonus += QrfNearbyStandbyReadinessBonus;
            }
            return Math.Min(12, bonus);
        }

        public bool HasReadyQrfAt(int sectorIndex)
        {
            foreach (var t in qrfTeams)
                if (t != null && t.homeSector == sectorIndex && IsQrfReady(t)) return true;
            return false;
        }

        public QrfTeamView GetQrfTeamView(MainGameQrfTeamSave team)
        {
            var v = new QrfTeamView { Team = team };
            if (team == null) return v;
            v.Status = GetQrfStatus(team);
            v.StatusLabel = QrfStatusLabel(v.Status);
            v.StationName = CampNameOf(team.homeSector);
            v.RankName = QrfRankName(team.teamXp);
            v.VeteranBonusPct = QrfVeteranBonusPct(team.teamXp);
            var dep = FindQrfDeployment(team);
            if (dep != null)
            {
                v.Assignment = dep.missionTitle;
                v.DistanceKm = dep.distanceKm;
                v.EtaDays = dep.Phase == CrewDeployPhase.OnSite ? Mathf.Max(0f, dep.workDaysTotal - dep.phaseDaysDone)
                    : Mathf.Max(0f, dep.travelDaysOneWay - dep.phaseDaysDone);
            }
            foreach (int id in team.crewIds)
            {
                if (!TryGetCrewInfo(id, out string nm, out int skill, out int xp, out var role, out int state, out int sick, out _)) continue;
                string inj = sick > 0 || state == (int)ColonistState.Sick ? "  -  INJURED" : "";
                v.CrewLines.Add($"{FieldRoleShort(role)}  {nm}  -  {SkillRankName(skill)}{inj}");
            }
            return v;
        }

        // ── Dispatch ──

        float QrfDistanceToMission(MainGameQrfTeamSave team, MainGameGlobeAnomalySave mission)
        {
            var from = SectorLatLon(team.homeSector);
            return Mathf.Max(25f, MarsGreatCircleKm(from.lat, from.lon, mission.latDeg, mission.lonDeg));
        }

        /// <summary>Nearest Ready QRF team to a Globe mission by real great-circle distance from its station.</summary>
        public MainGameQrfTeamSave FindNearestReadyQrf(MainGameGlobeAnomalySave mission, out float distanceKm)
        {
            distanceKm = 0f;
            if (mission == null) return null;
            MainGameQrfTeamSave best = null;
            float bestKm = float.MaxValue;
            foreach (var t in qrfTeams)
            {
                if (!IsQrfReady(t)) continue;
                float km = QrfDistanceToMission(t, mission);
                if (km < bestKm - 0.01f || (Mathf.Abs(km - bestKm) <= 0.01f && best != null && t.teamXp > best.teamXp))
                {
                    best = t;
                    bestKm = km;
                }
            }
            if (best == null)
            {
                foreach (var t in qrfTeams)
                {
                    if (GetQrfStatus(t) != QrfTeamStatus.CivilWork) continue;
                    float km = QrfDistanceToMission(t, mission);
                    if (km < bestKm - 0.01f || (Mathf.Abs(km - bestKm) <= 0.01f && best != null && t.teamXp > best.teamXp))
                    {
                        best = t;
                        bestKm = km;
                    }
                }
            }
            if (best != null) distanceKm = bestKm;
            return best;
        }

        /// <summary>Odds and realistic response time if this QRF team answers this mission from its station.</summary>
        public MissionOddsPreview ComputeQrfOddsPreview(MainGameQrfTeamSave team, MainGameGlobeAnomalySave mission)
        {
            if (team == null || mission == null) return new MissionOddsPreview();
            var veh = team.VehicleKind == MainGameVehicle.Hopper && HasHopper ? MainGameVehicle.Hopper : MainGameVehicle.PressurizedRover;
            var prev = ComputeMissionOddsPreview(mission, team.homeSector, team.crewIds, veh, team.GearKind);
            float km = QrfDistanceToMission(team, mission);
            prev.DistanceKm = km;
            prev.TravelDaysOneWay = ComputeRealisticTravelDays(km, veh);
            int vet = QrfVeteranBonusPct(team.teamXp);
            if (vet > 0 && prev.TotalOddsPct > 0)
            {
                prev.TotalOddsPct = Mathf.Clamp(prev.TotalOddsPct + vet, 15, 98);
                prev.BreakdownLines.Add($"{team.name} {QrfRankName(team.teamXp)} team: +{vet}%");
            }
            return prev;
        }

        /// <summary>One-click dispatch of a standing QRF team to a Globe mission.</summary>
        public bool DispatchQrf(string teamId, string missionId, out string error)
        {
            error = "";
            var team = FindQrfTeam(teamId);
            if (team == null) { error = "That QRF team no longer exists."; return false; }
            var qrfSt = GetQrfStatus(team);
            bool divertingCivil = qrfSt == QrfTeamStatus.CivilWork;
            if (qrfSt != QrfTeamStatus.Ready && !divertingCivil) { error = $"{team.name} is {QrfStatusLabel(qrfSt).ToLowerInvariant()}."; return false; }
            float divertSecureDays = divertingCivil ? DivertSecureHoursFor(team) / 24f : 0f;
            if (divertingCivil) DivertQrfFromCivilWork(team);
            var mission = FindGlobeAnomaly(missionId);
            if (mission == null || mission.completed || mission.expired) { error = "That mission is no longer active."; return false; }
            if (FindActiveDeploymentForMission(missionId) != null) { error = "A crew is already deployed on this mission."; return false; }

            var veh = team.VehicleKind == MainGameVehicle.Hopper && HasHopper ? MainGameVehicle.Hopper : MainGameVehicle.PressurizedRover;
            var gear = team.GearKind;
            int matCost = GearMaterialsCost(gear);
            if (matCost > 0 && GetStock(MainGameResourceId.Minerals) < matCost)
            {
                error = $"{team.name} needs {matCost} Materials for {GearName(gear)}.";
                return false;
            }

            var crew = new List<int>();
            foreach (int id in team.crewIds)
                if (CrewExistsAnywhere(id)) crew.Add(id);
            if (crew.Count == 0) { error = $"{team.name} has no crew."; return false; }

            if (matCost > 0) AddStock(MainGameResourceId.Minerals, -matCost);
            var prev = ComputeQrfOddsPreview(team, mission);
            var from = SectorLatLon(team.homeSector);

            var dep = new MainGameCrewDeploymentSave
            {
                deploymentId = $"qrfdep_{mission.id}_{Year}_{activeCrewDeployments.Count}",
                missionId = mission.id,
                missionTitle = mission.name,
                missionKindLabel = MissionKindLabelFor(mission),
                isCounterMission = mission.isCounterMission,
                counterCategory = mission.counterCategory,
                isNarrativeField = mission.id.StartsWith("nar_field_", StringComparison.Ordinal),
                launchSector = team.homeSector,
                targetSector = mission.sectorIndex,
                fromLatDeg = from.lat,
                fromLonDeg = from.lon,
                toLatDeg = mission.latDeg,
                toLonDeg = mission.lonDeg,
                distanceKm = prev.DistanceKm,
                vehicle = (int)veh,
                gear = (int)gear,
                successOddsPct = prev.TotalOddsPct,
                phase = (int)CrewDeployPhase.Outbound,
                travelDaysOneWay = prev.TravelDaysOneWay + divertSecureDays,
                workDaysTotal = prev.WorkDays,
                phaseDaysDone = 0f,
                outcomeResolved = false,
                qrfTeamId = team.teamId
            };

            foreach (int id in crew)
            {
                TryGetCrewInfo(id, out string nm, out int skill, out _, out var role, out _, out _, out _);
                dep.crewIds.Add(id);
                dep.crewNames.Add(nm);
                dep.crewRoles.Add((int)role);
                dep.crewSkills.Add(skill);
                SetCrewStateAnywhere(id, ColonistState.Deployed);
                var live = FindColonistById(id);
                if (live != null) live.CurrentLocation = TravellingLocation;
                else { var cs = FindStoredCrew(id, out _); if (cs != null) cs.currentLocation = TravellingLocation; }
            }

            activeCrewDeployments.Add(dep);
            team.activeDeploymentId = dep.deploymentId;
            SetActiveGlobeScan(mission.id);
            string vehLabel = veh == MainGameVehicle.Hopper ? "Hopper" : "Pressurized Rover";
            Note($"{team.name} dispatched by {vehLabel} from {CampNameOf(team.homeSector)} to {mission.name} ({Mathf.RoundToInt(prev.DistanceKm)} km, {prev.TotalOddsPct}% odds, response {MainGameAgeEventData.Short(prev.TravelDaysOneWay)}).");
            return true;
        }

        /// <summary>Finds an active Globe mission that still needs a crew (counter-missions first).</summary>
        public MainGameGlobeAnomalySave FindQrfDispatchCandidate()
        {
            MainGameGlobeAnomalySave any = null;
            foreach (var a in globeAnomalies)
            {
                if (a == null || a.completed || a.expired || !a.IsActiveOnGlobe) continue;
                if (FindActiveDeploymentForMission(a.id) != null) continue;
                if (a.isCounterMission) return a;
                if (any == null) any = a;
            }
            return any;
        }

        // ── Upkeep: called with real game days after crew deployments advance ──

        public void AdvanceQrfTeams(float days)
        {
            // HGW-431: advance local 3D printing & QRF civil engineering in both realtime and Globe time skips.
            AdvanceFabricationHours(days * 24f);
            AdvanceQrfCivilWork(days);
            if (qrfTeams.Count == 0) return;
            for (int t = 0; t < qrfTeams.Count; t++)
            {
                var team = qrfTeams[t];
                if (team == null) continue;
                team.crewIds.RemoveAll(id => !CrewExistsAnywhere(id));
                var dep = FindQrfDeployment(team);
                if (dep != null) { team.activeDeploymentId = dep.deploymentId; continue; }
                team.activeDeploymentId = "";
                foreach (int id in team.crewIds)
                {
                    int st = CrewStateAnywhere(id);
                    bool sick = CrewSickWeeksAnywhere(id) > 0 || st == (int)ColonistState.Sick;
                    if (sick) continue;
                    // Back at station: standby (off normal camp work) until the next call.
                    if (st != (int)ColonistState.QrfStandby) SetCrewStateAnywhere(id, ColonistState.QrfStandby);
                    var live = FindColonistById(id);
                    if (live != null) live.CurrentLocation = ActiveCampIndex;
                }
            }
        }

        /// <summary>Team XP, ribbons and commendation tie-in when a QRF finishes its on-site work.</summary>
        internal void RecordQrfMissionResult(MainGameCrewDeploymentSave dep, MainGameMissionDebrief debrief)
        {
            if (dep == null || string.IsNullOrEmpty(dep.qrfTeamId) || debrief == null) return;
            var team = FindQrfTeam(dep.qrfTeamId);
            if (team == null) return;
            var tier = (MissionOutcomeTier)dep.outcomeTier;
            int xp = tier switch
            {
                MissionOutcomeTier.Outstanding => 6,
                MissionOutcomeTier.Success => 4,
                MissionOutcomeTier.PartialSetback => 2,
                _ => 1
            };
            string rankBefore = QrfRankName(team.teamXp);
            team.teamXp += xp;
            team.missionsRun++;
            bool ok = tier == MissionOutcomeTier.Outstanding || tier == MissionOutcomeTier.Success;
            if (ok) team.missionsSucceeded++;
            string rankAfter = QrfRankName(team.teamXp);

            string ribbon = "";
            if (tier == MissionOutcomeTier.Outstanding)
                ribbon = dep.isCounterMission ? "Rapid Response Citation" : "Field Excellence Ribbon";
            else if (tier == MissionOutcomeTier.Success && team.missionsSucceeded % 3 == 0)
                ribbon = "Steady Hands Ribbon";
            if (!string.IsNullOrEmpty(ribbon) && !team.ribbons.Contains(ribbon))
            {
                team.ribbons.Add(ribbon);
                AwardCrewCommendation(-1000 - qrfTeams.IndexOf(team), team.name, ribbon, dep.missionTitle);
            }

            string line = $"{team.name}: +{xp} team XP ({team.teamXp} total, {rankAfter})";
            if (rankAfter != rankBefore) line += $"  -  TEAM RANK UP: {rankAfter.ToUpperInvariant()} (+{QrfVeteranBonusPct(team.teamXp)}% odds)";
            if (!string.IsNullOrEmpty(ribbon) && team.ribbons.Contains(ribbon)) line += $"  -  RIBBON: {ribbon}";
            debrief.QrfTeamLine = line;
            debrief.QrfTeamName = team.name;
        }

        // ── Save / share ──

        static MainGameQrfTeamSave CloneQrfTeam(MainGameQrfTeamSave t) => new MainGameQrfTeamSave
        {
            teamId = t.teamId ?? "",
            name = t.name ?? "QRF Alpha",
            homeSector = t.homeSector,
            crewIds = t.crewIds != null ? new List<int>(t.crewIds) : new List<int>(),
            vehicle = t.vehicle,
            gear = t.gear,
            teamXp = t.teamXp,
            missionsRun = t.missionsRun,
            missionsSucceeded = t.missionsSucceeded,
            ribbons = t.ribbons != null ? new List<string>(t.ribbons) : new List<string>(),
            activeDeploymentId = t.activeDeploymentId ?? "",
            formedYear = t.formedYear
        };

        internal void CaptureQrfTeams(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.qrfTeams ??= new List<MainGameQrfTeamSave>();
            s.qrfTeams.Clear();
            foreach (var t in qrfTeams) if (t != null) s.qrfTeams.Add(CloneQrfTeam(t));
            s.qrfFirstTeamFormed = qrfFirstTeamFormed;
        }

        internal void RestoreQrfTeams(MainGameColonySnapshot s)
        {
            qrfTeams.Clear();
            qrfFirstTeamFormed = s?.qrfFirstTeamFormed ?? false;
            if (s?.qrfTeams == null) return;
            foreach (var t in s.qrfTeams) if (t != null) qrfTeams.Add(CloneQrfTeam(t));
        }

        internal static void ShareQrfTeamsAcrossCamps(MainGameColonySnapshot from, MainGameColonySnapshot to)
        {
            if (from == null || to == null) return;
            to.qrfTeams ??= new List<MainGameQrfTeamSave>();
            to.qrfTeams.Clear();
            if (from.qrfTeams != null)
                foreach (var t in from.qrfTeams) if (t != null) to.qrfTeams.Add(CloneQrfTeam(t));
            to.qrfFirstTeamFormed = from.qrfFirstTeamFormed;
        }
    }
}
