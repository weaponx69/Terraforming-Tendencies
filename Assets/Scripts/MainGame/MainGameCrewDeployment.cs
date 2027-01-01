using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>Specialist field roles for non-combat Mars Globe crew deployments.</summary>
    public enum CrewFieldRole
    {
        Geologist = 0,
        Medic = 1,
        Engineer = 2,
        Pilot = 3
    }

    /// <summary>Mission gear kit carried by a deployed Mars crew.</summary>
    public enum MissionGearLoadout
    {
        StandardFieldKit = 0,
        CoreDrillRig = 1,
        TraumaMedkit = 2,
        TelemetryRelay = 3
    }

    /// <summary>Lifecycle phase of an active Globe crew deployment.</summary>
    public enum CrewDeployPhase
    {
        Outbound = 0,
        OnSite = 1,
        Returning = 2,
        Completed = 3
    }

    /// <summary>Outcome tier resolved at mission completion.</summary>
    public enum MissionOutcomeTier
    {
        Outstanding = 0,
        Success = 1,
        PartialSetback = 2,
        CriticalFailure = 3
    }

    [Serializable]
    public class MainGameCrewDeploymentSave
    {
        public string deploymentId = "";
        public string missionId = "";
        public string missionTitle = "";
        public string missionKindLabel = "Expedition";
        public bool isCounterMission;
        public int counterCategory;
        public bool isNarrativeField;
        public int launchSector;
        public int targetSector;
        public float fromLatDeg;
        public float fromLonDeg;
        public float toLatDeg;
        public float toLonDeg;
        public float distanceKm;
        public int vehicle; // (int)MainGameVehicle
        public int gear;    // (int)MissionGearLoadout
        public List<int> crewIds = new();
        public List<string> crewNames = new();
        public List<int> crewRoles = new();
        public List<int> crewSkills = new();
        public int successOddsPct = 70;
        public int phase; // (int)CrewDeployPhase
        public float travelDaysOneWay = 1f;
        public float workDaysTotal = 5f;
        public float phaseDaysDone;
        public bool outcomeResolved;
        public int outcomeTier;
        /// <summary>HGW-425: standing QRF team on this deployment ("" for an ad-hoc crew).</summary>
        public string qrfTeamId = "";

        public CrewDeployPhase Phase => (CrewDeployPhase)Mathf.Clamp(phase, 0, 3);
        public MainGameVehicle VehicleKind => (MainGameVehicle)vehicle;
        public MissionGearLoadout GearKind => (MissionGearLoadout)Mathf.Clamp(gear, 0, 3);
        public bool IsActive => Phase != CrewDeployPhase.Completed;

        public float PhaseProgress01
        {
            get
            {
                float denom = Phase == CrewDeployPhase.OnSite ? workDaysTotal : travelDaysOneWay;
                if (denom <= 0.001f) return 1f;
                return Mathf.Clamp01(phaseDaysDone / denom);
            }
        }

        public float TotalDaysRemaining
        {
            get
            {
                return Phase switch
                {
                    CrewDeployPhase.Outbound => Mathf.Max(0f, travelDaysOneWay - phaseDaysDone) + workDaysTotal + travelDaysOneWay,
                    CrewDeployPhase.OnSite => Mathf.Max(0f, workDaysTotal - phaseDaysDone) + travelDaysOneWay,
                    CrewDeployPhase.Returning => Mathf.Max(0f, travelDaysOneWay - phaseDaysDone),
                    _ => 0f
                };
            }
        }
    }

    public sealed class CrewMemberDebrief
    {
        public int ColonistId;
        public string Name;
        public CrewFieldRole Role;
        public int SkillBefore;
        public int SkillAfter;
        public int XpGained;
        public bool RankedUp;
        public bool Injured;
        public int InjuryDays;
        public bool Lost;
        public string CommendationEarned;
    }

    public sealed class MainGameMissionDebrief
    {
        public string DeploymentId;
        public string MissionId;
        public string MissionTitle;
        public string MissionKindLabel;
        public MissionOutcomeTier OutcomeTier;
        public int SuccessOddsPct;
        public int RollValue;
        public string Summary;
        public string RewardLine;
        public List<CrewMemberDebrief> CrewReports = new();
        /// <summary>HGW-425: QRF team XP / rank / ribbon line ("" for ad-hoc crews).</summary>
        public string QrfTeamLine = "";
        public string QrfTeamName = "";
    }

    public sealed class MissionOddsPreview
    {
        public int TotalOddsPct;
        public float DistanceKm;
        public float TravelDaysOneWay;
        public float WorkDays;
        public CrewFieldRole PrimaryRole;
        public CrewFieldRole SecondaryRole;
        public int GearMaterialsCost;
        public List<string> BreakdownLines = new();
    }

    /// <summary>
    /// HGW-424 Feature 1 (approved Brian Perry 2026-12-31):
    /// Non-combat XCOM-style Crew Deployment for all Mars Globe missions
    /// (Counter-Missions, Expeditions, Relics, Narrative Operations, and Anomaly Surveys).
    /// Uses scientifically realistic Mars distances (R = 3,389.5 km) and vehicle speeds.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public const float MarsMeanRadiusKm = 3389.5f;
        /// <summary>Pressurized Mars Rover effective overland cruise: ~28 km/h × 12 driving hours/sol = 336 km/sol.</summary>
        public const float CrewRoverKmPerDay = 336f;
        /// <summary>Suborbital methalox Hopper: ~1,800 km/h ballistic cruise plus 6h pre-flight fueling & checkout.</summary>
        public const float CrewHopperKmPerHour = 1800f;
        public const float CrewHopperPrepDays = 0.25f;
        public const int MaxDeployCrewSize = 4;

        static readonly (float lat, float lon)[] MarsSectorLatLon =
        {
            ( 38f,  -24f), // 0: Landing Basin
            ( 74f,   -8f), // 1: North Polar
            (  8f, -104f), // 2: Tharsis
            ( -6f,   46f), // 3: Equatorial
            (-42f,   70f), // 4: Hellas
            (-72f,   18f)  // 5: South Polar
        };

        readonly List<MainGameCrewDeploymentSave> activeCrewDeployments = new();
        MainGameMissionDebrief pendingMissionDebrief;
        int totalDeploymentsCompleted;
        int totalDeploymentsSucceeded;

        public IReadOnlyList<MainGameCrewDeploymentSave> ActiveCrewDeployments => activeCrewDeployments;
        public MainGameMissionDebrief PendingMissionDebrief => pendingMissionDebrief;
        public int TotalDeploymentsCompleted => totalDeploymentsCompleted;
        public int TotalDeploymentsSucceeded => totalDeploymentsSucceeded;

        public void ClearPendingMissionDebrief() => pendingMissionDebrief = null;

        public static (float lat, float lon) SectorLatLon(int sectorIndex)
        {
            if (sectorIndex < 0 || sectorIndex >= MarsSectorLatLon.Length) return MarsSectorLatLon[0];
            return MarsSectorLatLon[sectorIndex];
        }

        /// <summary>Scientifically accurate Haversine great-circle distance on Mars (R = 3,389.5 km).</summary>
        public static float MarsGreatCircleKm(float lat1Deg, float lon1Deg, float lat2Deg, float lon2Deg)
        {
            double lat1 = lat1Deg * Math.PI / 180.0;
            double lat2 = lat2Deg * Math.PI / 180.0;
            double dLat = (lat2Deg - lat1Deg) * Math.PI / 180.0;
            double dLon = (lon2Deg - lon1Deg) * Math.PI / 180.0;
            double a = Math.Sin(dLat * 0.5) * Math.Sin(dLat * 0.5)
                     + Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(dLon * 0.5) * Math.Sin(dLon * 0.5);
            double c = 2.0 * Math.Atan2(Math.Sqrt(Math.Max(0.0, a)), Math.Sqrt(Math.Max(0.0, 1.0 - a)));
            return (float)(MarsMeanRadiusKm * c);
        }

        public static string FieldRoleName(CrewFieldRole role) => role switch
        {
            CrewFieldRole.Geologist => "Geologist",
            CrewFieldRole.Medic => "Medic",
            CrewFieldRole.Engineer => "Engineer",
            CrewFieldRole.Pilot => "Pilot",
            _ => "Specialist"
        };

        public static string FieldRoleShort(CrewFieldRole role) => role switch
        {
            CrewFieldRole.Geologist => "GEO",
            CrewFieldRole.Medic => "MED",
            CrewFieldRole.Engineer => "ENG",
            CrewFieldRole.Pilot => "PLT",
            _ => "SPC"
        };

        public static string SkillRankName(int skill) => skill switch
        {
            <= MainGameData.ColonistSkillRookie => "Rookie",
            MainGameData.ColonistSkillTrained => "Trained",
            MainGameData.ColonistSkillVeteran => "Veteran",
            _ => "Expert"
        };

        public static string GearName(MissionGearLoadout gear) => gear switch
        {
            MissionGearLoadout.CoreDrillRig => "Core Drill & Seismic Rig",
            MissionGearLoadout.TraumaMedkit => "Trauma & Hazard Medkit",
            MissionGearLoadout.TelemetryRelay => "Telemetry & Comm Relay",
            _ => "Standard Field Kit"
        };

        public static string GearBenefitSummary(MissionGearLoadout gear) => gear switch
        {
            MissionGearLoadout.CoreDrillRig => "+10% odds on Expeditions/Surveys (6 Mat)",
            MissionGearLoadout.TraumaMedkit => "+10% odds on Crisis Ops, -50% injury risk (4 Mat)",
            MissionGearLoadout.TelemetryRelay => "+8% odds on all ops, -15% on-site time (5 Mat)",
            _ => "Standard EVA tools & spares (Free)"
        };

        public static int GearMaterialsCost(MissionGearLoadout gear) => gear switch
        {
            MissionGearLoadout.CoreDrillRig => 6,
            MissionGearLoadout.TraumaMedkit => 4,
            MissionGearLoadout.TelemetryRelay => 5,
            _ => 0
        };

        /// <summary>Deterministically maps an existing colonist to one of the 4 non-combat field specialist roles.</summary>
        public static CrewFieldRole GetColonistFieldRole(MainGameColonist c)
        {
            if (c == null) return CrewFieldRole.Engineer;
            if (c.Has(ColonistTrait.Surveyor)) return CrewFieldRole.Geologist;
            if (c.Has(ColonistTrait.Engineer)) return CrewFieldRole.Engineer;
            if (c.Has(ColonistTrait.Grower)) return CrewFieldRole.Medic;
            if (c.Has(ColonistTrait.Scientist)) return (c.Id % 2 == 0) ? CrewFieldRole.Pilot : CrewFieldRole.Medic;
            if (c.Has(ColonistTrait.Builder)) return (c.Id % 2 == 0) ? CrewFieldRole.Engineer : CrewFieldRole.Geologist;
            if (c.Has(ColonistTrait.Hauler)) return CrewFieldRole.Pilot;
            return (CrewFieldRole)(Math.Abs(c.Id) % 4);
        }

        public static string MissionKindLabelFor(MainGameGlobeAnomalySave a)
        {
            if (a == null) return "Field Operation";
            if (a.isCounterMission) return "Counter-Mission";
            if (!string.IsNullOrEmpty(a.id) && a.id.StartsWith("nar_field_", StringComparison.Ordinal)) return "Narrative Operation";
            if (MainGameNarrativeMissionData.ExpeditionById(a.id) != null) return "Expedition & Relic";
            if (a.isTimedOpportunity) return "Field Expedition";
            return "Resource Survey";
        }

        public static void RecommendedRolesFor(MainGameGlobeAnomalySave a, out CrewFieldRole primary, out CrewFieldRole secondary)
        {
            if (a == null) { primary = CrewFieldRole.Geologist; secondary = CrewFieldRole.Engineer; return; }
            if (a.isCounterMission)
            {
                switch (a.counterCategory)
                {
                    case 0: // Impending Disaster
                        primary = CrewFieldRole.Engineer;
                        secondary = CrewFieldRole.Medic;
                        return;
                    case 1: // Political Flashpoint / Colony Crisis
                        primary = CrewFieldRole.Medic;
                        secondary = CrewFieldRole.Pilot;
                        return;
                    default: // Rival / Colony Threat / Salvage
                        primary = CrewFieldRole.Pilot;
                        secondary = CrewFieldRole.Engineer;
                        return;
                }
            }
            if (!string.IsNullOrEmpty(a.id) && a.id.StartsWith("nar_field_", StringComparison.Ordinal))
            {
                primary = CrewFieldRole.Medic;
                secondary = CrewFieldRole.Geologist;
                return;
            }
            if (MainGameNarrativeMissionData.ExpeditionById(a.id) != null)
            {
                primary = CrewFieldRole.Geologist;
                secondary = CrewFieldRole.Pilot;
                return;
            }
            switch (a.AnomalyType)
            {
                case MainGameGlobeAnomalyType.SubsurfaceIceAquifer:
                case MainGameGlobeAnomalyType.OreVein:
                    primary = CrewFieldRole.Geologist;
                    secondary = CrewFieldRole.Engineer;
                    break;
                case MainGameGlobeAnomalyType.GeothermalVent:
                    primary = CrewFieldRole.Engineer;
                    secondary = CrewFieldRole.Geologist;
                    break;
                default:
                    primary = CrewFieldRole.Geologist;
                    secondary = CrewFieldRole.Pilot;
                    break;
            }
        }

        /// <summary>Returns colonists at the active camp who are eligible for field deployment.</summary>
        public List<MainGameColonist> GetDeployableColonists()
        {
            var list = new List<MainGameColonist>();
            if (Roster == null) return list;
            for (int i = 0; i < Roster.Count; i++)
            {
                var c = Roster[i];
                if (c == null) continue;
                if (c.State == ColonistState.Sick || c.State == ColonistState.Deployed
                    || c.State == ColonistState.Surveying || c.State == ColonistState.SuitingUp)
                    continue;
                if (IsQrfMember(c.Id)) continue; // HGW-425: QRF crews stay on call with their team
                list.Add(c);
            }
            list.Sort((a, b) =>
            {
                int cmp = b.Skill.CompareTo(a.Skill);
                if (cmp != 0) return cmp;
                return a.Id.CompareTo(b.Id);
            });
            return list;
        }

        public int CountDeployedColonistsAtActiveCamp()
        {
            int n = 0;
            if (Roster == null) return 0;
            for (int i = 0; i < Roster.Count; i++)
                if (Roster[i] != null && Roster[i].State == ColonistState.Deployed) n++;
            return n;
        }

        public MainGameCrewDeploymentSave FindActiveDeploymentForMission(string missionId)
        {
            if (string.IsNullOrEmpty(missionId)) return null;
            for (int i = 0; i < activeCrewDeployments.Count; i++)
            {
                var d = activeCrewDeployments[i];
                if (d != null && d.IsActive && d.missionId == missionId) return d;
            }
            return null;
        }

        public float ComputeRealisticTravelDays(float distanceKm, MainGameVehicle vehicle)
        {
            float baseDays;
            if (vehicle == MainGameVehicle.Hopper)
            {
                float flightDays = (distanceKm / CrewHopperKmPerHour) / 24f;
                baseDays = CrewHopperPrepDays + flightDays;
            }
            else
            {
                float speed = CrewRoverKmPerDay * (HasRoads ? 1.25f : 1f);
                baseDays = distanceKm / Math.Max(50f, speed);
            }
            baseDays *= DoctrineTravelTimeMultiplier();
            return Mathf.Max(0.08f, baseDays);
        }

        /// <summary>Live odds & realistic travel time preview for the Crew Select screen.</summary>
        public MissionOddsPreview ComputeMissionOddsPreview(
            MainGameGlobeAnomalySave mission,
            int launchSector,
            IReadOnlyList<int> selectedCrewIds,
            MainGameVehicle vehicle,
            MissionGearLoadout gear)
        {
            var prev = new MissionOddsPreview();
            RecommendedRolesFor(mission, out var primary, out var secondary);
            prev.PrimaryRole = primary;
            prev.SecondaryRole = secondary;
            prev.GearMaterialsCost = GearMaterialsCost(gear);

            var from = SectorLatLon(launchSector);
            float toLat = mission != null ? mission.latDeg : from.lat;
            float toLon = mission != null ? mission.lonDeg : from.lon;
            prev.DistanceKm = Mathf.Max(25f, MarsGreatCircleKm(from.lat, from.lon, toLat, toLon));
            prev.TravelDaysOneWay = ComputeRealisticTravelDays(prev.DistanceKm, vehicle);

            int crewCount = selectedCrewIds != null ? selectedCrewIds.Count : 0;
            float baseWork = mission != null && mission.scanDaysTotal > 0.1f ? mission.scanDaysTotal : 8f;
            float crewSpeedFactor = crewCount >= 3 ? 0.80f : (crewCount == 2 ? 0.90f : 1.0f);
            float gearTimeFactor = gear == MissionGearLoadout.TelemetryRelay ? 0.85f : 1.0f;
            prev.WorkDays = Mathf.Max(1f, baseWork * crewSpeedFactor * gearTimeFactor);

            // Base difficulty by mission type
            int baseOdds = mission != null && mission.isCounterMission ? 44
                : (mission != null && MainGameNarrativeMissionData.ExpeditionById(mission.id) != null ? 48 : 54);
            prev.BreakdownLines.Add($"Base mission odds: {baseOdds}%");

            int total = baseOdds;
            int skillBonus = 0;
            int roleBonus = 0;
            int commBonus = 0;
            bool matchedPrimary = false;
            bool matchedSecondary = false;

            if (selectedCrewIds != null)
            {
                for (int i = 0; i < selectedCrewIds.Count; i++)
                {
                    var col = FindColonistById(selectedCrewIds[i]);
                    if (col == null) continue;
                    int s = col.Skill switch
                    {
                        <= MainGameData.ColonistSkillRookie => 5,
                        MainGameData.ColonistSkillTrained => 9,
                        MainGameData.ColonistSkillVeteran => 14,
                        _ => 19
                    };
                    skillBonus += s;
                    var role = GetColonistFieldRole(col);
                    if (role == primary && !matchedPrimary) { roleBonus += 12; matchedPrimary = true; }
                    else if (role == secondary && !matchedSecondary) { roleBonus += 6; matchedSecondary = true; }
                    commBonus += GetColonistCommendationOddsBonus(col.Id);
                }
            }

            if (crewCount == 0)
            {
                prev.BreakdownLines.Add("Select at least 1 crew specialist");
                prev.TotalOddsPct = 0;
                return prev;
            }

            total += skillBonus;
            prev.BreakdownLines.Add($"Crew skill ranks ({crewCount}): +{skillBonus}%");
            if (roleBonus > 0)
            {
                total += roleBonus;
                prev.BreakdownLines.Add($"Specialist role match: +{roleBonus}%");
            }
            if (commBonus > 0)
            {
                total += commBonus;
                prev.BreakdownLines.Add($"Crew commendations: +{commBonus}%");
            }

            int vehBonus = vehicle == MainGameVehicle.Hopper ? 6 : 4;
            total += vehBonus;
            prev.BreakdownLines.Add($"{(vehicle == MainGameVehicle.Hopper ? "Hopper" : "Pressurized Rover")}: +{vehBonus}%");

            int gearBonus = 0;
            if (gear == MissionGearLoadout.CoreDrillRig)
                gearBonus = (mission != null && !mission.isCounterMission) ? 10 : 4;
            else if (gear == MissionGearLoadout.TraumaMedkit)
                gearBonus = (mission != null && mission.isCounterMission) ? 10 : 4;
            else if (gear == MissionGearLoadout.TelemetryRelay)
                gearBonus = 8;

            if (gearBonus > 0)
            {
                total += gearBonus;
                prev.BreakdownLines.Add($"{GearName(gear)}: +{gearBonus}%");
            }

            int docBonus = DoctrineMissionOddsBonusPct();
            if (docBonus > 0)
            {
                total += docBonus;
                prev.BreakdownLines.Add($"Prevention Doctrines: +{docBonus}%");
            }

            int streakBonus = StreakMissionOddsBonusPct(launchSector);
            if (streakBonus > 0)
            {
                total += streakBonus;
                prev.BreakdownLines.Add($"Camp incident-free streak: +{streakBonus}%");
            }

            prev.TotalOddsPct = Mathf.Clamp(total, 15, 98);
            return prev;
        }

        MainGameColonist FindColonistById(int id)
        {
            if (Roster == null) return null;
            for (int i = 0; i < Roster.Count; i++)
                if (Roster[i] != null && Roster[i].Id == id) return Roster[i];
            return null;
        }

        /// <summary>Launches a non-combat specialist crew on a Globe mission.</summary>
        public bool LaunchCrewDeployment(
            string missionId,
            IReadOnlyList<int> selectedCrewIds,
            MainGameVehicle vehicle,
            MissionGearLoadout gear,
            out string error)
        {
            error = "";
            var mission = FindGlobeAnomaly(missionId);
            if (mission == null || mission.completed || mission.expired)
            {
                error = "That mission is no longer active.";
                return false;
            }
            if (FindActiveDeploymentForMission(missionId) != null)
            {
                error = "A crew is already deployed on this mission.";
                return false;
            }
            if (selectedCrewIds == null || selectedCrewIds.Count == 0)
            {
                error = "Select at least one specialist for the crew.";
                return false;
            }
            if (selectedCrewIds.Count > MaxDeployCrewSize)
            {
                error = $"Maximum crew size is {MaxDeployCrewSize} specialists.";
                return false;
            }
            if (vehicle == MainGameVehicle.Hopper && !HasHopper)
            {
                error = "Hopper is not built yet — select Pressurized Rover.";
                return false;
            }

            int matCost = GearMaterialsCost(gear);
            if (matCost > 0 && GetStock(MainGameResourceId.Minerals) < matCost)
            {
                error = $"Needs {matCost} Materials for {GearName(gear)}.";
                return false;
            }

            var chosen = new List<MainGameColonist>();
            for (int i = 0; i < selectedCrewIds.Count; i++)
            {
                var col = FindColonistById(selectedCrewIds[i]);
                if (col == null) { error = "Selected colonist not found at this camp."; return false; }
                if (col.State == ColonistState.Sick || col.State == ColonistState.Deployed
                    || col.State == ColonistState.Surveying || col.State == ColonistState.SuitingUp
                    || IsQrfMember(col.Id))
                {
                    error = IsQrfMember(col.Id) ? $"{col.Name} serves on {FindQrfTeamOfColonist(col.Id).name} — dispatch that team instead." : $"{col.Name} is not available for deployment.";
                    return false;
                }
                if (!chosen.Contains(col)) chosen.Add(col);
            }

            if (matCost > 0) AddStock(MainGameResourceId.Minerals, -matCost);

            int launchSector = ActiveCampIndex;
            var preview = ComputeMissionOddsPreview(mission, launchSector, selectedCrewIds, vehicle, gear);
            var from = SectorLatLon(launchSector);

            var dep = new MainGameCrewDeploymentSave
            {
                deploymentId = $"dep_{mission.id}_{Year}_{activeCrewDeployments.Count}",
                missionId = mission.id,
                missionTitle = mission.name,
                missionKindLabel = MissionKindLabelFor(mission),
                isCounterMission = mission.isCounterMission,
                counterCategory = mission.counterCategory,
                isNarrativeField = mission.id.StartsWith("nar_field_", StringComparison.Ordinal),
                launchSector = launchSector,
                targetSector = mission.sectorIndex,
                fromLatDeg = from.lat,
                fromLonDeg = from.lon,
                toLatDeg = mission.latDeg,
                toLonDeg = mission.lonDeg,
                distanceKm = preview.DistanceKm,
                vehicle = (int)vehicle,
                gear = (int)gear,
                successOddsPct = preview.TotalOddsPct,
                phase = (int)CrewDeployPhase.Outbound,
                travelDaysOneWay = preview.TravelDaysOneWay,
                workDaysTotal = preview.WorkDays,
                phaseDaysDone = 0f,
                outcomeResolved = false
            };

            for (int i = 0; i < chosen.Count; i++)
            {
                var col = chosen[i];
                col.SetDeployedState(Week);
                col.CurrentLocation = TravellingLocation;
                dep.crewIds.Add(col.Id);
                dep.crewNames.Add(col.Name);
                dep.crewRoles.Add((int)GetColonistFieldRole(col));
                dep.crewSkills.Add(col.Skill);
            }

            activeCrewDeployments.Add(dep);
            SetActiveGlobeScan(mission.id);
            string vehLabel = vehicle == MainGameVehicle.Hopper ? "Hopper" : "Pressurized Rover";
            Note($"Deployed {chosen.Count} crew via {vehLabel} to {mission.name} ({Mathf.RoundToInt(preview.DistanceKm)} km, {preview.TotalOddsPct}% odds, ETA {MainGameAgeEventData.Short(preview.TravelDaysOneWay)}).");
            return true;
        }

        /// <summary>Spawns a Narrative field mission pin on the Globe so narrative missions also use crew deployment.</summary>
        public MainGameGlobeAnomalySave EnsureNarrativeFieldMissionPin(string narId, string title, string brief, int sector, float lat, float lon, float workDays = 8f, float expireDays = 60f)
        {
            string id = $"nar_field_{narId}";
            var existing = FindGlobeAnomaly(id);
            if (existing != null && !existing.expired) return existing;
            var pin = new MainGameGlobeAnomalySave
            {
                id = id,
                sectorIndex = Mathf.Clamp(sector, 0, Math.Max(0, planetSectors.Count - 1)),
                type = (int)MainGameGlobeAnomalyType.LavaTubeCavern,
                name = title,
                latDeg = lat,
                lonDeg = lon,
                scanDaysTotal = Mathf.Max(4f, workDays),
                scanDaysDone = 0f,
                isTimedOpportunity = true,
                expiresDaysRemaining = expireDays,
                rewardSummary = brief,
                intelBrief = brief
            };
            globeAnomalies.Add(pin);
            return pin;
        }

        /// <summary>Advances all active crew deployments strictly with real game days (never unscaled time).</summary>
        public bool AdvanceCrewDeployments(float days)
        {
            if (days <= 0f || activeCrewDeployments.Count == 0) return false;
            bool resolvedAny = false;

            for (int i = activeCrewDeployments.Count - 1; i >= 0; i--)
            {
                var dep = activeCrewDeployments[i];
                if (dep == null || !dep.IsActive) continue;

                float remaining = days;
                while (remaining > 0.0001f && dep.IsActive)
                {
                    if (dep.Phase == CrewDeployPhase.Outbound)
                    {
                        float need = Mathf.Max(0f, dep.travelDaysOneWay - dep.phaseDaysDone);
                        if (remaining >= need)
                        {
                            remaining -= need;
                            dep.phase = (int)CrewDeployPhase.OnSite;
                            dep.phaseDaysDone = 0f;
                        }
                        else
                        {
                            dep.phaseDaysDone += remaining;
                            remaining = 0f;
                        }
                    }
                    else if (dep.Phase == CrewDeployPhase.OnSite)
                    {
                        float need = Mathf.Max(0f, dep.workDaysTotal - dep.phaseDaysDone);
                        var anom = FindGlobeAnomaly(dep.missionId);
                        if (remaining >= need)
                        {
                            remaining -= need;
                            dep.phaseDaysDone = dep.workDaysTotal;
                            if (!dep.outcomeResolved)
                            {
                                ResolveCrewDeploymentOnSite(dep, anom);
                                resolvedAny = true;
                            }
                            dep.phase = (int)CrewDeployPhase.Returning;
                            dep.phaseDaysDone = 0f;
                        }
                        else
                        {
                            dep.phaseDaysDone += remaining;
                            remaining = 0f;
                            if (anom != null && !anom.completed)
                            {
                                float frac = dep.workDaysTotal > 0.01f ? Mathf.Clamp01(dep.phaseDaysDone / dep.workDaysTotal) : 1f;
                                anom.scanDaysDone = frac * anom.scanDaysTotal;
                            }
                        }
                    }
                    else if (dep.Phase == CrewDeployPhase.Returning)
                    {
                        float need = Mathf.Max(0f, dep.travelDaysOneWay - dep.phaseDaysDone);
                        if (remaining >= need)
                        {
                            remaining -= need;
                            dep.phaseDaysDone = dep.travelDaysOneWay;
                            dep.phase = (int)CrewDeployPhase.Completed;
                            ReturnDeployedCrewToCamp(dep);
                        }
                        else
                        {
                            dep.phaseDaysDone += remaining;
                            remaining = 0f;
                        }
                    }
                }
            }

            activeCrewDeployments.RemoveAll(d => d == null || d.Phase == CrewDeployPhase.Completed);
            return resolvedAny;
        }

        void ResolveCrewDeploymentOnSite(MainGameCrewDeploymentSave dep, MainGameGlobeAnomalySave anom)
        {
            dep.outcomeResolved = true;
            totalDeploymentsCompleted++;

            // Deterministic-seeded roll from mission + year + crew count so outcomes feel fair & responsive to odds
            int seed = Math.Abs((dep.missionId?.GetHashCode() ?? 17) ^ (Year * 397) ^ (Week * 31) ^ (totalDeploymentsCompleted * 101));
            var rng = new System.Random(seed);
            int roll = rng.Next(1, 101);

            MissionOutcomeTier tier;
            if (roll <= Mathf.RoundToInt(dep.successOddsPct * 0.55f)) tier = MissionOutcomeTier.Outstanding;
            else if (roll <= dep.successOddsPct) tier = MissionOutcomeTier.Success;
            else if (roll <= dep.successOddsPct + 18) tier = MissionOutcomeTier.PartialSetback;
            else tier = MissionOutcomeTier.CriticalFailure;

            dep.outcomeTier = (int)tier;
            bool succeeded = tier == MissionOutcomeTier.Outstanding || tier == MissionOutcomeTier.Success;
            if (succeeded) totalDeploymentsSucceeded++;

            string rewardLine = "";
            if (anom != null)
            {
                anom.scanDaysDone = anom.scanDaysTotal;
                anom.completed = true;
                anom.discoveredYear = Year;
                if (activeGlobeScanId == anom.id) activeGlobeScanId = "";

                if (tier == MissionOutcomeTier.Outstanding || tier == MissionOutcomeTier.Success)
                {
                    if (anom.isTimedOpportunity)
                    {
                        GrantTimedOpportunityReward(anom);
                        if (anom.isCounterMission)
                            RecordCounterMissionCompletedForPrevention(anom.name);
                        EnsureGlobeMissionBoard();
                    }
                    else
                    {
                        AddStock(MainGameResourceId.Minerals, 20);
                    }
                    rewardLine = !string.IsNullOrEmpty(anom.ifCounteredSummary) ? anom.ifCounteredSummary
                        : !string.IsNullOrEmpty(anom.rewardSummary) ? anom.rewardSummary
                        : "Deposit unlocked on sector board (+20 Materials).";
                    if (tier == MissionOutcomeTier.Outstanding)
                    {
                        AddStock(MainGameResourceId.Minerals, 15);
                        rewardLine += " · Outstanding Bonus: +15 Materials";
                    }
                }
                else if (tier == MissionOutcomeTier.PartialSetback)
                {
                    if (anom.isCounterMission)
                    {
                        RecordCounterMissionCompletedForPrevention(anom.name);
                        rewardLine = "Threat contained despite rough conditions (reduced bonus: +10 Materials).";
                        AddStock(MainGameResourceId.Minerals, 10);
                    }
                    else
                    {
                        AddStock(MainGameResourceId.Minerals, 12);
                        rewardLine = "Partial survey data recovered (+12 Materials).";
                    }
                    EnsureGlobeMissionBoard();
                }
                else
                {
                    if (anom.isCounterMission)
                    {
                        ApplyCounterMissionExpiredPenalty(anom);
                        rewardLine = !string.IsNullOrEmpty(anom.ifIgnoredSummary) ? $"Mission failed: {anom.ifIgnoredSummary}" : "Mission failed under severe Martian conditions.";
                    }
                    else
                    {
                        rewardLine = "Equipment failure forced abort — no samples recovered.";
                    }
                    EnsureGlobeMissionBoard();
                }

                if (Application.isPlaying && MainGameController.Instance != null && anom.sectorIndex == ActiveCampIndex && succeeded)
                    ApplyPendingGeoscapeUnlocksOnActiveBoard(MainGameController.Instance);
            }

            var debrief = new MainGameMissionDebrief
            {
                DeploymentId = dep.deploymentId,
                MissionId = dep.missionId,
                MissionTitle = dep.missionTitle,
                MissionKindLabel = dep.missionKindLabel,
                OutcomeTier = tier,
                SuccessOddsPct = dep.successOddsPct,
                RollValue = roll,
                RewardLine = rewardLine,
                Summary = tier switch
                {
                    MissionOutcomeTier.Outstanding => "Flawless field execution — crew exceeded mission targets and returned with extra telemetry.",
                    MissionOutcomeTier.Success => "Mission objectives accomplished cleanly. Crew is preparing for transit home.",
                    MissionOutcomeTier.PartialSetback => "Objectives partially met under hazardous Martian conditions. Medical check advised on return.",
                    _ => "Severe environmental hazard forced an emergency abort during field operations."
                }
            };

            int xpGrant = tier switch
            {
                MissionOutcomeTier.Outstanding => 4,
                MissionOutcomeTier.Success => 3,
                MissionOutcomeTier.PartialSetback => 2,
                _ => 1
            };

            bool medkit = dep.GearKind == MissionGearLoadout.TraumaMedkit;
            bool veteranLostThisMission = false;

            for (int i = 0; i < dep.crewIds.Count; i++)
            {
                int cid = dep.crewIds[i];
                var col = FindColonistById(cid);
                string cName = col != null ? col.Name : (i < dep.crewNames.Count ? dep.crewNames[i] : "Specialist");
                var role = i < dep.crewRoles.Count ? (CrewFieldRole)dep.crewRoles[i] : CrewFieldRole.Engineer;
                int skillBefore = col != null ? col.Skill : (i < dep.crewSkills.Count ? dep.crewSkills[i] : MainGameData.ColonistSkillTrained);

                var rep = new CrewMemberDebrief
                {
                    ColonistId = cid,
                    Name = cName,
                    Role = role,
                    SkillBefore = skillBefore,
                    SkillAfter = skillBefore,
                    XpGained = xpGrant
                };

                if (col != null)
                {
                    // Rare veteran loss on Critical Failure (15% chance, max 1 lost, never if colony has <= 3 crew)
                    if (tier == MissionOutcomeTier.CriticalFailure && !veteranLostThisMission
                        && col.Skill >= MainGameData.ColonistSkillVeteran && Roster.Count > 3
                        && rng.Next(100) < (medkit ? 6 : 15))
                    {
                        veteranLostThisMission = true;
                        rep.Lost = true;
                        rep.XpGained = 0;
                        Roster.Remove(col);
                        RecordChronicle("Memorial", $"Loss of {cName}",
                            $"Veteran {FieldRoleName(role)} {cName} was lost during a severe Martian environmental failure on {dep.missionTitle}.");
                        Note($"Memorial: Veteran {FieldRoleName(role)} {cName} was lost on {dep.missionTitle}.");
                    }
                    else
                    {
                        col.Experience += xpGrant;
                        int cost = MainGameData.SkillUpgradeXpCost(col.Skill);
                        if (cost > 0 && col.Experience >= cost && col.Skill < MainGameData.ColonistSkillExpert)
                        {
                            col.Experience -= cost;
                            col.Skill++;
                            rep.SkillAfter = col.Skill;
                            rep.RankedUp = true;
                        }

                        // Injuries on setback or failure
                        int injuryChance = tier == MissionOutcomeTier.CriticalFailure ? 60
                            : (tier == MissionOutcomeTier.PartialSetback ? 35 : 0);
                        if (medkit) injuryChance /= 2;
                        if (injuryChance > 0 && rng.Next(100) < injuryChance)
                        {
                            int baseWeeks = tier == MissionOutcomeTier.CriticalFailure ? 3 : 2;
                            int weeks = Math.Max(1, Mathf.RoundToInt(baseWeeks * DoctrineInjuryDurationMultiplier()));
                            col.SickWeeksLeft = Math.Max(col.SickWeeksLeft, weeks);
                            col.Morale = Math.Clamp(col.Morale - 5, 0, 100);
                            rep.Injured = true;
                            rep.InjuryDays = weeks * 7;
                        }

                        // Commendations on Outstanding (lead specialist) or Success (25% chance)
                        bool earnComm = (tier == MissionOutcomeTier.Outstanding && i == 0)
                            || (tier == MissionOutcomeTier.Success && i == 0 && rng.Next(100) < 35);
                        if (earnComm)
                        {
                            string ribbon = PickCommendationRibbon(dep, role);
                            AwardCrewCommendation(col.Id, col.Name, ribbon, dep.missionTitle);
                            rep.CommendationEarned = ribbon;
                        }
                    }
                }
                debrief.CrewReports.Add(rep);
            }

            RecordQrfMissionResult(dep, debrief); // HGW-425
            pendingMissionDebrief = debrief;
            EvaluatePreventionAchievements();
        }

        static string PickCommendationRibbon(MainGameCrewDeploymentSave dep, CrewFieldRole role)
        {
            if (dep.isCounterMission) return role switch
            {
                CrewFieldRole.Engineer => "Crisis Stabilizer Ribbon",
                CrewFieldRole.Medic => "Field Triage Commendation",
                CrewFieldRole.Pilot => "Rapid Response Wings",
                _ => "Hazard Pathfinder Medal"
            };
            return role switch
            {
                CrewFieldRole.Geologist => "Martian Core Citation",
                CrewFieldRole.Pilot => "Long-Range Navigator Ribbon",
                CrewFieldRole.Medic => "Crew Stewardship Star",
                _ => "Frontier Engineering Merit"
            };
        }

        void ReturnDeployedCrewToCamp(MainGameCrewDeploymentSave dep)
        {
            if (dep == null) return;
            for (int i = 0; i < dep.crewIds.Count; i++)
            {
                var col = FindColonistById(dep.crewIds[i]);
                if (col == null)
                {
                    // HGW-425: the crew's home camp is not the camp in view — restore its stored record.
                    var cs = FindStoredCrew(dep.crewIds[i], out int homeSec);
                    if (cs != null)
                    {
                        cs.currentLocation = homeSec;
                        cs.state = (int)(cs.sickWeeksLeft > 0 ? ColonistState.Sick
                            : (!string.IsNullOrEmpty(dep.qrfTeamId) && IsQrfMember(cs.id) ? ColonistState.QrfStandby : ColonistState.Idle));
                    }
                    continue;
                }
                col.CurrentLocation = dep.launchSector;
                if (col.SickWeeksLeft > 0)
                    col.RestoreStateFromSave(ColonistState.Sick, -1);
                else if (!string.IsNullOrEmpty(dep.qrfTeamId) && IsQrfMember(col.Id))
                    col.RestoreStateFromSave(ColonistState.QrfStandby, -1); // HGW-425: back on call
                else
                    col.RestoreStateFromSave(ColonistState.Idle, -1);
                col.IdleSinceWeek = Week;
            }
            Note($"Crew returned from {dep.missionTitle} and rejoined camp operations.");
        }

        /// <summary>Computes live 3D Globe lat/lon for a deployed crew pin (real game-time progress).</summary>
        public static void GetCrewDeploymentGlobeLatLon(MainGameCrewDeploymentSave dep, out float latDeg, out float lonDeg)
        {
            if (dep == null) { latDeg = 0f; lonDeg = 0f; return; }
            if (dep.Phase == CrewDeployPhase.OnSite)
            {
                latDeg = dep.toLatDeg;
                lonDeg = dep.toLonDeg;
                return;
            }
            float t = dep.PhaseProgress01;
            if (dep.Phase == CrewDeployPhase.Returning) t = 1f - t;
            latDeg = Mathf.Lerp(dep.fromLatDeg, dep.toLatDeg, t);
            // Shortest longitude interpolation
            float dLon = Mathf.DeltaAngle(dep.fromLonDeg, dep.toLonDeg);
            lonDeg = dep.fromLonDeg + dLon * t;
        }

        internal void CaptureCrewDeployments(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.crewDeployments ??= new List<MainGameCrewDeploymentSave>();
            s.crewDeployments.Clear();
            for (int i = 0; i < activeCrewDeployments.Count; i++)
            {
                var d = activeCrewDeployments[i];
                if (d == null || !d.IsActive) continue;
                s.crewDeployments.Add(CloneDeployment(d));
            }
            s.totalDeploymentsCompleted = totalDeploymentsCompleted;
            s.totalDeploymentsSucceeded = totalDeploymentsSucceeded;
        }

        internal void RestoreCrewDeployments(MainGameColonySnapshot s)
        {
            activeCrewDeployments.Clear();
            pendingMissionDebrief = null;
            totalDeploymentsCompleted = s?.totalDeploymentsCompleted ?? 0;
            totalDeploymentsSucceeded = s?.totalDeploymentsSucceeded ?? 0;
            if (s?.crewDeployments != null)
            {
                for (int i = 0; i < s.crewDeployments.Count; i++)
                {
                    var d = s.crewDeployments[i];
                    if (d != null && d.IsActive) activeCrewDeployments.Add(CloneDeployment(d));
                }
            }
        }

        internal static void ShareCrewDeploymentsAcrossCamps(MainGameColonySnapshot from, MainGameColonySnapshot to)
        {
            if (from == null || to == null) return;
            to.crewDeployments ??= new List<MainGameCrewDeploymentSave>();
            to.crewDeployments.Clear();
            if (from.crewDeployments != null)
                for (int i = 0; i < from.crewDeployments.Count; i++)
                    if (from.crewDeployments[i] != null) to.crewDeployments.Add(CloneDeployment(from.crewDeployments[i]));
            to.totalDeploymentsCompleted = from.totalDeploymentsCompleted;
            to.totalDeploymentsSucceeded = from.totalDeploymentsSucceeded;
        }

        static MainGameCrewDeploymentSave CloneDeployment(MainGameCrewDeploymentSave d) => new MainGameCrewDeploymentSave
        {
            deploymentId = d.deploymentId ?? "",
            missionId = d.missionId ?? "",
            missionTitle = d.missionTitle ?? "",
            missionKindLabel = d.missionKindLabel ?? "Expedition",
            isCounterMission = d.isCounterMission,
            counterCategory = d.counterCategory,
            isNarrativeField = d.isNarrativeField,
            launchSector = d.launchSector,
            targetSector = d.targetSector,
            fromLatDeg = d.fromLatDeg,
            fromLonDeg = d.fromLonDeg,
            toLatDeg = d.toLatDeg,
            toLonDeg = d.toLonDeg,
            distanceKm = d.distanceKm,
            vehicle = d.vehicle,
            gear = d.gear,
            crewIds = d.crewIds != null ? new List<int>(d.crewIds) : new List<int>(),
            crewNames = d.crewNames != null ? new List<string>(d.crewNames) : new List<string>(),
            crewRoles = d.crewRoles != null ? new List<int>(d.crewRoles) : new List<int>(),
            crewSkills = d.crewSkills != null ? new List<int>(d.crewSkills) : new List<int>(),
            successOddsPct = d.successOddsPct,
            phase = d.phase,
            travelDaysOneWay = d.travelDaysOneWay,
            workDaysTotal = d.workDaysTotal,
            phaseDaysDone = d.phaseDaysDone,
            outcomeResolved = d.outcomeResolved,
            outcomeTier = d.outcomeTier,
            qrfTeamId = d.qrfTeamId ?? ""
        };
    }
}
