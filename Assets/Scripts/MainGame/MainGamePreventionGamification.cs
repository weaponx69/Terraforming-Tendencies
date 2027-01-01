using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    public enum PreventionDoctrineId
    {
        PreventiveMaintenance = 0,
        StormHardening = 1,
        BioQuarantine = 2,
        OrbitalSensorNet = 3,
        RapidFieldLogistics = 4,
        MarsSafetyCharter = 5
    }

    public enum PreventionAchievementId
    {
        GradeAOutpost = 0,
        CleanQuarter90d = 1,
        ZeroIncidentYear365d = 2,
        FirstResponder = 3,
        ThreatNeutralized3 = 4,
        DoctrineArchitect3 = 5,
        DecoratedCrew3 = 6,
        AllHandsReady = 7
    }

    [Serializable]
    public class MainGameCampStreakSave
    {
        public int sectorIndex;
        public float incidentFreeDays;
        public float bestIncidentFreeDays;
        public int totalIncidents;
        public int lastIncidentYear;
        public bool milestone30Claimed;
        public bool milestone90Claimed;
        public bool milestone365Claimed;
    }

    [Serializable]
    public class MainGameCommendationSave
    {
        public int colonistId;
        public string colonistName = "";
        public string ribbonName = "";
        public string missionTitle = "";
        public int yearEarned;
    }

    public sealed class SiteReadinessReport
    {
        public int SectorIndex;
        public string CampName;
        public string Grade; // "A", "B", "C", "D", "F"
        public int Score;    // 0..100
        public int PowerScore;
        public int FoodScore;
        public int WaterAirScore;
        public int HealthScore;
        public int WasteScore;
        public string PowerNote;
        public string FoodNote;
        public string WaterAirNote;
        public string HealthNote;
        public string WasteNote;
        public float IncidentFreeDays;
        public float BestIncidentFreeDays;
    }

    public sealed class PreventionDoctrineInfo
    {
        public PreventionDoctrineId Id;
        public string Name;
        public string BonusSummary;
        public int CountersRequired;
        public bool Unlocked;
    }

    public sealed class EarlyWarningIntelItem
    {
        public int Severity; // 0 = Watch, 1 = Caution, 2 = Urgent
        public string Title;
        public string Detail;
        public float EtaDays;
        public int SectorIndex;
        public string AnomalyId;
    }

    public sealed class PreventionAchievementInfo
    {
        public PreventionAchievementId Id;
        public string Name;
        public string Requirement;
        public bool Unlocked;
    }

    /// <summary>
    /// HGW-424 Feature 2 (approved Brian Perry 2026-12-31):
    /// Prevention Gamification — rewards staying ahead of crises over firefighting:
    /// - Site Readiness Grades (A-F) per camp (power, food, water/air, health, waste margins)
    /// - Incident-Free Streaks per camp (real game days)
    /// - Prevention Doctrines unlocked by Counter-Missions (small permanent bonuses)
    /// - Early-Warning Intel (advance notice of upcoming disasters & tight margins)
    /// - Crew Commendations
    /// - Prevention Achievements
    /// </summary>
    public sealed partial class MainGameColony
    {
        readonly List<MainGameCampStreakSave> campStreaks = new();
        readonly List<MainGameCommendationSave> crewCommendations = new();
        int counterMissionsCompletedCount;
        int unlockedDoctrinesMask;
        int unlockedAchievementsMask;
        string pendingPreventionToast = "";

        public int CounterMissionsCompletedCount => counterMissionsCompletedCount;
        public IReadOnlyList<MainGameCommendationSave> CrewCommendations => crewCommendations;
        public string PendingPreventionToast => pendingPreventionToast;
        public void ClearPendingPreventionToast() => pendingPreventionToast = "";

        public bool HasDoctrine(PreventionDoctrineId id) => (unlockedDoctrinesMask & (1 << (int)id)) != 0;
        public bool HasAchievement(PreventionAchievementId id) => (unlockedAchievementsMask & (1 << (int)id)) != 0;

        public int UnlockedDoctrineCount()
        {
            int c = 0;
            for (int i = 0; i < 6; i++) if ((unlockedDoctrinesMask & (1 << i)) != 0) c++;
            return c;
        }

        public int UnlockedAchievementCount()
        {
            int c = 0;
            for (int i = 0; i < 8; i++) if ((unlockedAchievementsMask & (1 << i)) != 0) c++;
            return c;
        }

        public int DoctrineMissionOddsBonusPct()
        {
            int b = 0;
            if (HasDoctrine(PreventionDoctrineId.PreventiveMaintenance)) b += 4;
            if (HasDoctrine(PreventionDoctrineId.StormHardening)) b += 4;
            if (HasDoctrine(PreventionDoctrineId.MarsSafetyCharter)) b += 8;
            return b;
        }

        public float DoctrineTravelTimeMultiplier() => HasDoctrine(PreventionDoctrineId.RapidFieldLogistics) ? 0.85f : 1.0f;
        public float DoctrineInjuryDurationMultiplier() => HasDoctrine(PreventionDoctrineId.BioQuarantine) ? 0.75f : 1.0f;
        public float DoctrineIntelLeadMultiplier() => HasDoctrine(PreventionDoctrineId.OrbitalSensorNet) ? 1.50f : 1.0f;

        public int GetColonistCommendationCount(int colonistId)
        {
            int c = 0;
            for (int i = 0; i < crewCommendations.Count; i++)
                if (crewCommendations[i] != null && crewCommendations[i].colonistId == colonistId) c++;
            return c;
        }

        public int GetColonistCommendationOddsBonus(int colonistId)
        {
            return Math.Min(12, GetColonistCommendationCount(colonistId) * 3);
        }

        public void AwardCrewCommendation(int colonistId, string colonistName, string ribbonName, string missionTitle)
        {
            if (string.IsNullOrEmpty(colonistName)) colonistName = "Specialist";
            if (string.IsNullOrEmpty(ribbonName)) ribbonName = "Field Commendation";
            crewCommendations.Add(new MainGameCommendationSave
            {
                colonistId = colonistId,
                colonistName = colonistName,
                ribbonName = ribbonName,
                missionTitle = missionTitle ?? "",
                yearEarned = Year
            });
            pendingPreventionToast = $"COMMENDATION: {colonistName} earned {ribbonName} (+3% mission odds)";
            EvaluatePreventionAchievements();
        }

        public void RecordCounterMissionCompletedForPrevention(string missionName = "")
        {
            counterMissionsCompletedCount++;
            int newlyUnlocked = -1;
            for (int i = 0; i < 6; i++)
            {
                int req = i + 1;
                if (counterMissionsCompletedCount >= req && (unlockedDoctrinesMask & (1 << i)) == 0)
                {
                    unlockedDoctrinesMask |= (1 << i);
                    newlyUnlocked = i;
                }
            }
            if (newlyUnlocked >= 0)
            {
                var info = GetDoctrineInfo((PreventionDoctrineId)newlyUnlocked);
                if ((PreventionDoctrineId)newlyUnlocked == PreventionDoctrineId.MarsSafetyCharter)
                    Satisfaction = Math.Clamp(Satisfaction + 4, 0, 100);
                pendingPreventionToast = $"DOCTRINE UNLOCKED: {info.Name} ({info.BonusSummary})";
                RecordChronicle("Doctrine", info.Name, $"Adopted {info.Name} after countering {missionName}: {info.BonusSummary}.");
            }
            EvaluatePreventionAchievements();
        }

        public PreventionDoctrineInfo GetDoctrineInfo(PreventionDoctrineId id) => id switch
        {
            PreventionDoctrineId.PreventiveMaintenance => new PreventionDoctrineInfo
            {
                Id = id, Name = "Preventive Maintenance", CountersRequired = 1, Unlocked = HasDoctrine(id),
                BonusSummary = "+4% crew odds · -10% breakdown pressure"
            },
            PreventionDoctrineId.StormHardening => new PreventionDoctrineInfo
            {
                Id = id, Name = "Storm Hardening", CountersRequired = 2, Unlocked = HasDoctrine(id),
                BonusSummary = "+4% crew odds · +12% storm resilience"
            },
            PreventionDoctrineId.BioQuarantine => new PreventionDoctrineInfo
            {
                Id = id, Name = "Bio-Quarantine Protocols", CountersRequired = 3, Unlocked = HasDoctrine(id),
                BonusSummary = "-25% sickness & field injury recovery time"
            },
            PreventionDoctrineId.OrbitalSensorNet => new PreventionDoctrineInfo
            {
                Id = id, Name = "Orbital Sensor Net", CountersRequired = 4, Unlocked = HasDoctrine(id),
                BonusSummary = "+50% Early-Warning Intel lead time"
            },
            PreventionDoctrineId.RapidFieldLogistics => new PreventionDoctrineInfo
            {
                Id = id, Name = "Rapid Field Logistics", CountersRequired = 5, Unlocked = HasDoctrine(id),
                BonusSummary = "-15% crew deployment travel time"
            },
            _ => new PreventionDoctrineInfo
            {
                Id = PreventionDoctrineId.MarsSafetyCharter, Name = "Mars Safety Charter", CountersRequired = 6, Unlocked = HasDoctrine(PreventionDoctrineId.MarsSafetyCharter),
                BonusSummary = "+8% crew odds · +4 baseline Satisfaction"
            }
        };

        public List<PreventionDoctrineInfo> GetAllDoctrines()
        {
            var list = new List<PreventionDoctrineInfo>(6);
            for (int i = 0; i < 6; i++) list.Add(GetDoctrineInfo((PreventionDoctrineId)i));
            return list;
        }

        public List<PreventionAchievementInfo> GetAllPreventionAchievements()
        {
            return new List<PreventionAchievementInfo>
            {
                new PreventionAchievementInfo { Id = PreventionAchievementId.GradeAOutpost, Name = "Grade-A Outpost", Requirement = "Reach Site Readiness Grade A at any camp", Unlocked = HasAchievement(PreventionAchievementId.GradeAOutpost) },
                new PreventionAchievementInfo { Id = PreventionAchievementId.CleanQuarter90d, Name = "Clean Quarter", Requirement = "Hold a 90-day incident-free streak at any camp", Unlocked = HasAchievement(PreventionAchievementId.CleanQuarter90d) },
                new PreventionAchievementInfo { Id = PreventionAchievementId.ZeroIncidentYear365d, Name = "Zero-Incident Year", Requirement = "Hold a 365-day incident-free streak at any camp", Unlocked = HasAchievement(PreventionAchievementId.ZeroIncidentYear365d) },
                new PreventionAchievementInfo { Id = PreventionAchievementId.FirstResponder, Name = "First Responder", Requirement = "Complete your first Globe Crew Deployment", Unlocked = HasAchievement(PreventionAchievementId.FirstResponder) },
                new PreventionAchievementInfo { Id = PreventionAchievementId.ThreatNeutralized3, Name = "Threat Neutralized", Requirement = "Counter 3 Globe threats before escalation", Unlocked = HasAchievement(PreventionAchievementId.ThreatNeutralized3) },
                new PreventionAchievementInfo { Id = PreventionAchievementId.DoctrineArchitect3, Name = "Doctrine Architect", Requirement = "Unlock 3 Prevention Doctrines", Unlocked = HasAchievement(PreventionAchievementId.DoctrineArchitect3) },
                new PreventionAchievementInfo { Id = PreventionAchievementId.DecoratedCrew3, Name = "Decorated Crew", Requirement = "Earn 3 Crew Commendations", Unlocked = HasAchievement(PreventionAchievementId.DecoratedCrew3) },
                new PreventionAchievementInfo { Id = PreventionAchievementId.AllHandsReady, Name = "All-Hands Ready", Requirement = "Maintain Grade B or better at every founded camp", Unlocked = HasAchievement(PreventionAchievementId.AllHandsReady) }
            };
        }

        public MainGameCampStreakSave GetOrCreateCampStreak(int sectorIndex)
        {
            for (int i = 0; i < campStreaks.Count; i++)
                if (campStreaks[i] != null && campStreaks[i].sectorIndex == sectorIndex)
                    return campStreaks[i];
            var st = new MainGameCampStreakSave { sectorIndex = sectorIndex };
            campStreaks.Add(st);
            return st;
        }

        public int StreakMissionOddsBonusPct(int sectorIndex)
        {
            var st = GetOrCreateCampStreak(sectorIndex);
            return st.incidentFreeDays >= 90f ? 5 : 0;
        }

        public static string ScoreToGrade(int score)
        {
            if (score >= 88) return "A";
            if (score >= 75) return "B";
            if (score >= 60) return "C";
            if (score >= 45) return "D";
            return "F";
        }

        /// <summary>Computes live Site Readiness Grade (A-F) for any founded camp from its 5 safety margins.</summary>
        public SiteReadinessReport ComputeSiteReadiness(int sectorIndex)
        {
            string campName = (planetSectors != null && sectorIndex >= 0 && sectorIndex < planetSectors.Count)
                ? planetSectors[sectorIndex].Def.Name
                : $"Sector {sectorIndex}";
            var streak = GetOrCreateCampStreak(sectorIndex);

            int pScore, fScore, wScore, hScore, wstScore;
            string pNote, fNote, wNote, hNote, wstNote;

            if (sectorIndex == ActiveCampIndex)
            {
                // 1. Power margin
                var sum = GetPowerSummary();
                if (sum == null || sum.ColonySupplyKw <= 0)
                {
                    pScore = 40; pNote = "No grid";
                }
                else if (sum.ColonyShortKw > 0)
                {
                    pScore = Math.Max(10, 45 - sum.ColonyShortKw * 2);
                    pNote = $"-{sum.ColonyShortKw} kW short";
                }
                else
                {
                    int spare = sum.ColonySupplyKw - sum.ColonyLoadKw;
                    float pct = sum.ColonyLoadKw > 0 ? (float)spare / sum.ColonyLoadKw : 1f;
                    pScore = pct >= 0.25f ? 100 : (pct >= 0.12f ? 88 : (spare >= 5 ? 74 : 60));
                    pNote = $"+{spare} kW spare";
                }

                // 2. Food margin
                float foodDays = NetFoodRunwayDays();
                if (float.IsInfinity(foodDays) || foodDays >= 35f) { fScore = 100; fNote = "Surplus"; }
                else if (foodDays >= 21f) { fScore = 88; fNote = $"{Mathf.RoundToInt(foodDays)}d runway"; }
                else if (foodDays >= 10f) { fScore = 68; fNote = $"{Mathf.RoundToInt(foodDays)}d runway"; }
                else if (foodDays >= 4f) { fScore = 42; fNote = $"Low ({Mathf.RoundToInt(foodDays)}d)"; }
                else { fScore = 15; fNote = "Critical"; }

                // 3. Water & Air margin
                int crewN = Math.Max(1, Roster != null ? Roster.Count : 1);
                bool airLow = AirHeadroomLow(out float airDays);
                float waterDays = Water / Math.Max(0.5f, crewN * 0.4f);
                if (!airLow && waterDays >= 25f && Oxygen >= crewN * 12) { wScore = 100; wNote = "Nominal"; }
                else if (!airLow && waterDays >= 12f) { wScore = 82; wNote = "Adequate"; }
                else if (airLow && !float.IsNaN(airDays) && airDays >= 3f) { wScore = 52; wNote = $"Air ~{Mathf.RoundToInt(airDays)}d"; }
                else if (airLow) { wScore = 20; wNote = "Air critical"; }
                else { wScore = 60; wNote = "Water tight"; }

                // 4. Health margin
                int sick = ActiveSickCount();
                if (sick == 0) { hScore = 100; hNote = "All healthy"; }
                else if (sick == 1) { hScore = 68; hNote = "1 sick"; }
                else { hScore = Math.Max(15, 70 - sick * 20); hNote = $"{sick} sick"; }

                // 5. Waste margin
                int wasteNeed = crewN * MainGameData.WastePerColonistPerDay;
                int wasteMargin = WasteCapacityPerDay - wasteNeed;
                if (wasteMargin >= MainGameData.WastePerColonistPerDay * 2 && WasteBacklog <= 0) { wstScore = 100; wstNote = "Clear"; }
                else if (wasteMargin >= 0 && WasteBacklog <= 4) { wstScore = 82; wstNote = "Balanced"; }
                else if (wasteMargin >= 0) { wstScore = 64; wstNote = $"Backlog {WasteBacklog}"; }
                else { wstScore = Math.Max(20, 50 - WasteBacklog * 3); wstNote = "Over capacity"; }
            }
            else
            {
                // Non-active founded outpost: compute from saved sector snapshot & outpost state
                var sec = (planetSectors != null && sectorIndex >= 0 && sectorIndex < planetSectors.Count)
                    ? planetSectors[sectorIndex] : null;
                bool hasProblem = ActiveSiteAgeProblem(sectorIndex) != null;
                int rations = sec != null ? sec.Rations : 20;
                pScore = hasProblem ? 52 : 86; pNote = hasProblem ? "Alert active" : "Stable";
                fScore = rations >= 30 ? 94 : (rations >= 15 ? 76 : 45); fNote = $"{rations} rations";
                wScore = hasProblem ? 60 : 88; wNote = hasProblem ? "Check life support" : "Nominal";
                hScore = hasProblem ? 65 : 95; hNote = hasProblem ? "Stress reported" : "Healthy";
                wstScore = 85; wstNote = "Managed";
            }

            int total = Mathf.RoundToInt(pScore * 0.24f + fScore * 0.20f + wScore * 0.22f + hScore * 0.18f + wstScore * 0.16f);
            // HGW-425: fire-station prevention — a Ready QRF on standby at this camp raises its readiness.
            int qrfBonus = QrfStandbyReadinessBonusFor(sectorIndex);
            if (qrfBonus > 0)
            {
                total += qrfBonus;
                hNote = (string.IsNullOrEmpty(hNote) ? "" : hNote + " · ") + $"QRF on standby +{qrfBonus}";
            }
            total = Mathf.Clamp(total, 0, 100);

            return new SiteReadinessReport
            {
                SectorIndex = sectorIndex,
                CampName = campName,
                Grade = ScoreToGrade(total),
                Score = total,
                PowerScore = pScore,
                FoodScore = fScore,
                WaterAirScore = wScore,
                HealthScore = hScore,
                WasteScore = wstScore,
                PowerNote = pNote,
                FoodNote = fNote,
                WaterAirNote = wNote,
                HealthNote = hNote,
                WasteNote = wstNote,
                IncidentFreeDays = streak.incidentFreeDays,
                BestIncidentFreeDays = streak.bestIncidentFreeDays
            };
        }

        public List<SiteReadinessReport> GetAllFoundedSiteReadiness()
        {
            var list = new List<SiteReadinessReport>();
            if (planetSectors == null || planetSectors.Count == 0)
            {
                list.Add(ComputeSiteReadiness(ActiveCampIndex));
                return list;
            }
            for (int i = 0; i < planetSectors.Count; i++)
                if (planetSectors[i] != null && planetSectors[i].Founded)
                    list.Add(ComputeSiteReadiness(i));
            return list;
        }

        /// <summary>Advances per-camp incident-free streaks with real game days.</summary>
        public void AdvancePreventionStreaks(float days)
        {
            if (days <= 0f || ContractCancelled || LivingPlanetWon) return;
            BeginPowerSolvePin();
            BeginShortageDaysCache();
            try
            {
            int count = planetSectors != null && planetSectors.Count > 0 ? planetSectors.Count : 1;
            for (int i = 0; i < count; i++)
            {
                if (planetSectors != null && i < planetSectors.Count && !planetSectors[i].Founded) continue;
                var st = GetOrCreateCampStreak(i);
                bool inCrisis = IsCampInPreventionIncident(i);
                if (inCrisis)
                {
                    if (st.incidentFreeDays >= 7f)
                    {
                        st.totalIncidents++;
                        st.lastIncidentYear = Year;
                    }
                    st.incidentFreeDays = 0f;
                }
                else
                {
                    st.incidentFreeDays += days;
                    if (st.incidentFreeDays > st.bestIncidentFreeDays)
                        st.bestIncidentFreeDays = st.incidentFreeDays;

                    if (!st.milestone30Claimed && st.incidentFreeDays >= 30f)
                    {
                        st.milestone30Claimed = true;
                        Satisfaction = Math.Clamp(Satisfaction + 2, 0, 100);
                        pendingPreventionToast = $"30-DAY CLEAN STREAK at {SectorNameSafe(i)} (+2 Satisfaction)";
                    }
                    if (!st.milestone90Claimed && st.incidentFreeDays >= 90f)
                    {
                        st.milestone90Claimed = true;
                        pendingPreventionToast = $"90-DAY CLEAN STREAK at {SectorNameSafe(i)} (+5% crew odds)";
                    }
                    if (!st.milestone365Claimed && st.incidentFreeDays >= 365f)
                    {
                        st.milestone365Claimed = true;
                        pendingPreventionToast = $"ZERO-INCIDENT YEAR at {SectorNameSafe(i)}!";
                    }
                }
            }
            EvaluatePreventionAchievements();
            }
            finally { EndShortageDaysCache(); EndPowerSolvePin(); }
        }

        string SectorNameSafe(int idx)
        {
            if (planetSectors != null && idx >= 0 && idx < planetSectors.Count && planetSectors[idx] != null)
                return planetSectors[idx].Def.Name;
            return "Landing Basin";
        }

        bool IsCampInPreventionIncident(int sectorIndex)
        {
            if (ActiveSiteAgeProblem(sectorIndex) != null) return true;
            if (sectorIndex == ActiveCampIndex)
            {
                var sum = GetPowerSummary();
                if (sum != null && sum.ColonyShortKw > 0) return true;
                if (AirHeadroomLow(out float airD) && (float.IsNaN(airD) || airD < 1f)) return true;
                if (ActiveSickCount() >= 2) return true;
            }
            return false;
        }

        /// <summary>Gathers Early-Warning Intel: advance notice of upcoming disasters, counter-missions, and tight margins.</summary>
        public List<EarlyWarningIntelItem> GetEarlyWarningIntel()
        {
            var list = new List<EarlyWarningIntelItem>();
            float leadMult = DoctrineIntelLeadMultiplier();

            // 1. Incoming dust storm forecast
            if (!DustStormActive && StormLandWeek >= 0 && StormLandWeek > Week)
            {
                float etaDays = (StormLandWeek - Week) * 7f;
                float detectWindow = 42f * leadMult;
                if (etaDays <= detectWindow)
                {
                    list.Add(new EarlyWarningIntelItem
                    {
                        Severity = etaDays <= 10f ? 2 : 1,
                        Title = "Dust Front Approaching",
                        Detail = $"ETA ~{Mathf.CeilToInt(etaDays)}d · Check batteries, wind power, and air reserves.",
                        EtaDays = etaDays,
                        SectorIndex = ActiveCampIndex
                    });
                }
            }

            // 2. Active Globe Counter-Missions (impending threats)
            if (globeAnomalies != null)
            {
                for (int i = 0; i < globeAnomalies.Count; i++)
                {
                    var a = globeAnomalies[i];
                    if (a == null || !a.isCounterMission || a.completed || a.expired) continue;
                    list.Add(new EarlyWarningIntelItem
                    {
                        Severity = a.expiresDaysRemaining <= 14f ? 2 : 1,
                        Title = $"Threat Window: {a.name}",
                        Detail = $"{MainGameAgeEventData.Short(a.expiresDaysRemaining)} left · If ignored: {a.ifIgnoredSummary}",
                        EtaDays = a.expiresDaysRemaining,
                        SectorIndex = a.sectorIndex,
                        AnomalyId = a.id
                    });
                }
            }

            // 3. Proactive margin advisories (before crisis)
            if (TryGetProactivePreventionAdvisory(out string adv) && !string.IsNullOrEmpty(adv))
            {
                list.Add(new EarlyWarningIntelItem
                {
                    Severity = 1,
                    Title = $"{SectorNameSafe(ActiveCampIndex)} Margin Watch",
                    Detail = adv,
                    EtaDays = 14f * leadMult,
                    SectorIndex = ActiveCampIndex
                });
            }

            // 4. Low readiness grade warning on any founded camp
            var reports = GetAllFoundedSiteReadiness();
            for (int i = 0; i < reports.Count; i++)
            {
                var r = reports[i];
                if (r.Score < 65)
                {
                    list.Add(new EarlyWarningIntelItem
                    {
                        Severity = r.Score < 45 ? 2 : 1,
                        Title = $"{r.CampName} Readiness Grade {r.Grade}",
                        Detail = $"Power: {r.PowerNote} · Food: {r.FoodNote} · Water/Air: {r.WaterAirNote}",
                        EtaDays = 7f,
                        SectorIndex = r.SectorIndex
                    });
                }
            }

            if (list.Count == 0)
            {
                list.Add(new EarlyWarningIntelItem
                {
                    Severity = 0,
                    Title = "All Horizons Clear",
                    Detail = HasDoctrine(PreventionDoctrineId.OrbitalSensorNet)
                        ? "Orbital Sensor Net active (+50% lead time). No imminent hazards detected."
                        : "Colony margins nominal. Stay ahead of demand to build incident-free streaks.",
                    EtaDays = 0f,
                    SectorIndex = ActiveCampIndex
                });
            }

            list.Sort((a, b) => b.Severity.CompareTo(a.Severity));
            return list;
        }

        public void EvaluatePreventionAchievements()
        {
            if (!HasAchievement(PreventionAchievementId.GradeAOutpost) || !HasAchievement(PreventionAchievementId.AllHandsReady))
            {
                var reports = GetAllFoundedSiteReadiness();
                bool anyGradeA = false;
                bool allBOrBetter = reports.Count > 0;
                for (int i = 0; i < reports.Count; i++)
                {
                    if (reports[i].Grade == "A") anyGradeA = true;
                    if (reports[i].Score < 75) allBOrBetter = false;
                }
                if (anyGradeA) TryUnlockAchievement(PreventionAchievementId.GradeAOutpost, "Grade-A Outpost");
                if (allBOrBetter && reports.Count >= 1) TryUnlockAchievement(PreventionAchievementId.AllHandsReady, "All-Hands Ready");
            }

            for (int i = 0; i < campStreaks.Count; i++)
            {
                var st = campStreaks[i];
                if (st == null) continue;
                if (st.bestIncidentFreeDays >= 90f) TryUnlockAchievement(PreventionAchievementId.CleanQuarter90d, "Clean Quarter");
                if (st.bestIncidentFreeDays >= 365f) TryUnlockAchievement(PreventionAchievementId.ZeroIncidentYear365d, "Zero-Incident Year");
            }

            if (totalDeploymentsCompleted >= 1) TryUnlockAchievement(PreventionAchievementId.FirstResponder, "First Responder");
            if (counterMissionsCompletedCount >= 3) TryUnlockAchievement(PreventionAchievementId.ThreatNeutralized3, "Threat Neutralized");
            if (UnlockedDoctrineCount() >= 3) TryUnlockAchievement(PreventionAchievementId.DoctrineArchitect3, "Doctrine Architect");
            if (crewCommendations.Count >= 3) TryUnlockAchievement(PreventionAchievementId.DecoratedCrew3, "Decorated Crew");
        }

        void TryUnlockAchievement(PreventionAchievementId id, string title)
        {
            int bit = 1 << (int)id;
            if ((unlockedAchievementsMask & bit) != 0) return;
            unlockedAchievementsMask |= bit;
            pendingPreventionToast = $"ACHIEVEMENT UNLOCKED: {title}";
        }

        internal void CapturePreventionGamification(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.campStreaks ??= new List<MainGameCampStreakSave>();
            s.campStreaks.Clear();
            for (int i = 0; i < campStreaks.Count; i++)
            {
                var st = campStreaks[i];
                if (st == null) continue;
                s.campStreaks.Add(new MainGameCampStreakSave
                {
                    sectorIndex = st.sectorIndex,
                    incidentFreeDays = st.incidentFreeDays,
                    bestIncidentFreeDays = st.bestIncidentFreeDays,
                    totalIncidents = st.totalIncidents,
                    lastIncidentYear = st.lastIncidentYear,
                    milestone30Claimed = st.milestone30Claimed,
                    milestone90Claimed = st.milestone90Claimed,
                    milestone365Claimed = st.milestone365Claimed
                });
            }
            s.crewCommendations ??= new List<MainGameCommendationSave>();
            s.crewCommendations.Clear();
            for (int i = 0; i < crewCommendations.Count; i++)
            {
                var c = crewCommendations[i];
                if (c == null) continue;
                s.crewCommendations.Add(new MainGameCommendationSave
                {
                    colonistId = c.colonistId,
                    colonistName = c.colonistName ?? "",
                    ribbonName = c.ribbonName ?? "",
                    missionTitle = c.missionTitle ?? "",
                    yearEarned = c.yearEarned
                });
            }
            s.counterMissionsCompletedCount = counterMissionsCompletedCount;
            s.unlockedDoctrinesMask = unlockedDoctrinesMask;
            s.unlockedAchievementsMask = unlockedAchievementsMask;
        }

        internal void RestorePreventionGamification(MainGameColonySnapshot s)
        {
            campStreaks.Clear();
            crewCommendations.Clear();
            counterMissionsCompletedCount = s?.counterMissionsCompletedCount ?? 0;
            unlockedDoctrinesMask = s?.unlockedDoctrinesMask ?? 0;
            unlockedAchievementsMask = s?.unlockedAchievementsMask ?? 0;
            if (s?.campStreaks != null)
            {
                for (int i = 0; i < s.campStreaks.Count; i++)
                {
                    var st = s.campStreaks[i];
                    if (st == null) continue;
                    campStreaks.Add(new MainGameCampStreakSave
                    {
                        sectorIndex = st.sectorIndex,
                        incidentFreeDays = st.incidentFreeDays,
                        bestIncidentFreeDays = st.bestIncidentFreeDays,
                        totalIncidents = st.totalIncidents,
                        lastIncidentYear = st.lastIncidentYear,
                        milestone30Claimed = st.milestone30Claimed,
                        milestone90Claimed = st.milestone90Claimed,
                        milestone365Claimed = st.milestone365Claimed
                    });
                }
            }
            if (s?.crewCommendations != null)
            {
                for (int i = 0; i < s.crewCommendations.Count; i++)
                {
                    var c = s.crewCommendations[i];
                    if (c == null) continue;
                    crewCommendations.Add(new MainGameCommendationSave
                    {
                        colonistId = c.colonistId,
                        colonistName = c.colonistName ?? "",
                        ribbonName = c.ribbonName ?? "",
                        missionTitle = c.missionTitle ?? "",
                        yearEarned = c.yearEarned
                    });
                }
            }
        }

        internal static void SharePreventionGamificationAcrossCamps(MainGameColonySnapshot from, MainGameColonySnapshot to)
        {
            if (from == null || to == null) return;
            to.counterMissionsCompletedCount = from.counterMissionsCompletedCount;
            to.unlockedDoctrinesMask = from.unlockedDoctrinesMask;
            to.unlockedAchievementsMask = from.unlockedAchievementsMask;
            to.campStreaks ??= new List<MainGameCampStreakSave>();
            to.campStreaks.Clear();
            if (from.campStreaks != null)
                for (int i = 0; i < from.campStreaks.Count; i++)
                    if (from.campStreaks[i] != null) to.campStreaks.Add(new MainGameCampStreakSave
                    {
                        sectorIndex = from.campStreaks[i].sectorIndex,
                        incidentFreeDays = from.campStreaks[i].incidentFreeDays,
                        bestIncidentFreeDays = from.campStreaks[i].bestIncidentFreeDays,
                        totalIncidents = from.campStreaks[i].totalIncidents,
                        lastIncidentYear = from.campStreaks[i].lastIncidentYear,
                        milestone30Claimed = from.campStreaks[i].milestone30Claimed,
                        milestone90Claimed = from.campStreaks[i].milestone90Claimed,
                        milestone365Claimed = from.campStreaks[i].milestone365Claimed
                    });
            to.crewCommendations ??= new List<MainGameCommendationSave>();
            to.crewCommendations.Clear();
            if (from.crewCommendations != null)
                for (int i = 0; i < from.crewCommendations.Count; i++)
                    if (from.crewCommendations[i] != null) to.crewCommendations.Add(new MainGameCommendationSave
                    {
                        colonistId = from.crewCommendations[i].colonistId,
                        colonistName = from.crewCommendations[i].colonistName ?? "",
                        ribbonName = from.crewCommendations[i].ribbonName ?? "",
                        missionTitle = from.crewCommendations[i].missionTitle ?? "",
                        yearEarned = from.crewCommendations[i].yearEarned
                    });
        }
    }
}
