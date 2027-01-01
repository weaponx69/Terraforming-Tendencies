using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>What the player should do next for a critical mission step.</summary>
    public enum MainGameMissionAct
    {
        None = 0,
        Build,
        Research,
        Wait,
        Rover,
        Sector,
        Project,
        Repair,
        Cable,
        HomeCamp,
        Materials,
        Hopper,
        Visit
    }

    public struct MainGameMissionGuide
    {
        public MainGameMissionAct Act;
        public string Text;
        public string CardKey;
        public MainGameBuildingId Building;
        public MainGameResearchId Research;
        public MainGamePlanetProject Project;
        public int Sector;
        public int Tile;
        public int Cost;
        public string StepId;
        public int StepIndex;
        public int Phase;
        /// <summary>Suggested fast-forward speed for a wait, as an index into FastSpeeds + 1; 0 = none.</summary>
        public int Speed;
    }

    public sealed class MainGameMissionStepDef
    {
        public string Id;
        public string Title;
        public int Phase;
        /// <summary>The step's work happens at Landing Basin.</summary>
        public bool AtHome = true;
        public Func<MainGameColony, bool> Done;
        public Func<MainGameColony, MainGameMissionGuide> Guide;
    }

    public sealed class MainGameCriticalMissionDef
    {
        public MarsEra Era;
        public string Title;
        /// <summary>Calendar year by which the mission must be finished; 0 = no deadline.</summary>
        public int DeadlineYear;
        /// <summary>Years before the deadline at which a warning fires, largest first.</summary>
        public int[] WarnYears = { 15, 5, 1 };
        /// <summary>Only armed missions guide the player and end the run. Later Ages are switched on as their steps are built.</summary>
        public bool Armed;
        public string[] Phases;
        public MainGameMissionStepDef[] Steps = Array.Empty<MainGameMissionStepDef>();
    }

    public sealed class MainGameSideMissionDef
    {
        public string Id;
        public MarsEra Era;
        public string Title;
        /// <summary>Id of the critical mission step this side mission helps.</summary>
        public string HelpsStep;
        public string Reward;
        public string FailCost;
        /// <summary>Game days the side mission stays open.</summary>
        public float Days = 90f;
        /// <summary>Materials the side mission asks for; the reserve check warns before spending the critical step's share.</summary>
        public int MaterialsCost;
    }

    [Serializable]
    public class MainGameSideMissionSave
    {
        public string id = "";
        public float daysLeft;
        public bool queued;
    }

    /// <summary>HGW-409: critical path and side missions for every Age. Later Ages fill in their Steps and set Armed.</summary>
    public static class MainGameMissionData
    {
        public const int MaxActiveSideMissions = 2;
        /// <summary>No new side mission opens this close to a critical deadline.</summary>
        public const int SideMissionCutoffYears = 5;
        /// <summary>An older save loaded past or near a deadline gets this many years.</summary>
        public const int LegacyGraceYears = 25;
        /// <summary>Quiet game days between side missions, per Age.</summary>
        public static float SideMissionGapDays(MarsEra era) => era == MarsEra.FrontierLanding ? 30f : 120f * (1 << (int)era);

        public static readonly MainGameCriticalMissionDef[] Critical =
        {
            new MainGameCriticalMissionDef
            {
                Era = MarsEra.FrontierLanding, Title = MainGameRealisticPlanetData.Enabled ? "Warm the Planet" : "Establish the Outpost Network", Armed = true,
                DeadlineYear = MainGameEraData.EraDeadlineYear(MarsEra.IndustrialOutposts),
                Phases = MainGameRealisticPlanetData.Enabled ? new[] { "Stabilize Camp", "Graphene Disk Loft", "Thaw Mars" } : new[] { "Stabilize Camp", "Start Warming", "Outpost Network" },
                Steps = MainGameAgeOneMission.Steps()
            },
            Later(MarsEra.IndustrialOutposts, MainGameRealisticPlanetData.Enabled ? "Seed Life" : "Thicken the Air", MainGameEraData.EraDeadlineYear(MarsEra.AtmosphericDawn),
                new[] { "Seed Microbes", "Algae & Polar CO2", "Grow the Colony" }, MainGameLaterAgeMissions.AgeTwo),
            Later(MarsEra.AtmosphericDawn, MainGameRealisticPlanetData.Enabled ? "Lichen and Moss" : "Thaw and Seed", MainGameEraData.EraDeadlineYear(MarsEra.GreenFrontier),
                new[] { "Build Oxygen", "Lichen & Moss", "Grow Population" }, MainGameLaterAgeMissions.AgeThree),
            Later(MarsEra.GreenFrontier, MainGameRealisticPlanetData.Enabled ? "Green Mars" : "Breathable Air", MainGameEraData.EraDeadlineYear(MarsEra.LivingWorld),
                new[] { "Plants 50%", "Oxygen 3 kPa", "Grow Population" }, MainGameLaterAgeMissions.AgeFour),
            Later(MarsEra.LivingWorld, "A Living Planet", 0,
                MainGameRealisticPlanetData.Enabled ? new[] { "Crops & Forests", "Breathable Air", "Living Planet" } : new[] { "Climate & Land", "Breathable Air", "Living Planet" }, MainGameLaterAgeMissions.AgeFive)
        };

        public static readonly MainGameSideMissionDef[] Side =
        {
            new MainGameSideMissionDef { Id = "orbital_salvage", Era = MarsEra.FrontierLanding, Title = "Orbital Salvage Window", HelpsStep = "rover",
                Reward = "+40 Iron, +35 Materials", FailCost = "Iron comes more slowly from the Regolith Processor", Days = 34f },
            new MainGameSideMissionDef { Id = "camp_trouble", Era = MarsEra.FrontierLanding, Title = "Camp Trouble", HelpsStep = MainGameRealisticPlanetData.Enabled ? "nanorod" : "ghg",
                Reward = "Camp back in order", FailCost = "Materials spent on emergency repairs" },
            new MainGameSideMissionDef { Id = "regolith_burial", Era = MarsEra.FrontierLanding, Title = "Bury Us Under the Regolith", HelpsStep = "population",
                Reward = "No more cosmic-ray sickness", FailCost = "Sickness and slower growth", MaterialsCost = 8 }
        };

        static MainGameCriticalMissionDef Later(MarsEra era, string title, int deadline, string[] phases, Func<MainGameMissionStepDef[]> steps)
        {
            bool on = MainGameRealisticPlanetData.Enabled;
            return new MainGameCriticalMissionDef { Era = era, Title = title, DeadlineYear = deadline, Armed = on, Phases = phases,
                Steps = on ? steps() : Array.Empty<MainGameMissionStepDef>() };
        }

        public static MainGameCriticalMissionDef For(MarsEra era)
        {
            foreach (var m in Critical) if (m.Era == era) return m;
            return null;
        }

        public static MainGameSideMissionDef SideById(string id)
        {
            foreach (var s in Side) if (s.Id == id) return s;
            return null;
        }

        public static MainGameMissionStepDef StepById(MarsEra era, string id)
        {
            var m = For(era);
            if (m == null) return null;
            foreach (var s in m.Steps) if (s.Id == id) return s;
            return null;
        }
    }

    public sealed partial class MainGameColony
    {
        readonly int[] missionDeadlineOverride = new int[5];
        readonly int[] missionWarnMask = new int[5];
        readonly List<MainGameSideMissionSave> sideMissions = new();
        float sideMissionQuietDays;
        bool missionLegacyLoad;

        public IReadOnlyList<MainGameSideMissionSave> SideMissions => sideMissions;
        public string MissionAlertTitle { get; private set; } = "";
        public string MissionAlertDetail { get; private set; } = "";
        int missionAlertSerial = -1;
        public bool MissionAlertIsCurrent => missionAlertSerial >= 0 && missionAlertSerial == EraDeadlineAlertSerial;

        /// <summary>The armed critical mission of the current Age, or null.</summary>
        public MainGameCriticalMissionDef CriticalMission
        {
            get
            {
                if (!TerraformChapterActive || ContractCancelled) return null;
                var m = MainGameMissionData.For(CurrentEra);
                return m != null && m.Armed ? m : null;
            }
        }

        public int CriticalDeadlineYear
        {
            get
            {
                if (MainGameRealisticPlanetData.Enabled) return ContractCancelled ? 0 : RealisticDeadlineYear;
                var m = CriticalMission;
                if (m == null || m.DeadlineYear <= 0) return 0;
                int o = missionDeadlineOverride[(int)m.Era];
                if (o > 0) return o;
                if (missionLegacyLoad && NeedsLegacyGrace(m)) return Year + MainGameMissionData.LegacyGraceYears;
                return m.DeadlineYear;
            }
        }

        bool NeedsLegacyGrace(MainGameCriticalMissionDef m) =>
            m.DeadlineYear > 0 && m.DeadlineYear - Year < MainGameMissionData.LegacyGraceYears / 2;

        double SideMissionCutoff => MainGameRealisticPlanetData.Enabled ? RealisticWarnYears(1) : MainGameMissionData.SideMissionCutoffYears;

        public double CriticalYearsLeft => CriticalDeadlineYear <= 0 ? double.MaxValue : CriticalDeadlineYear - CurrentYearExact;

        public bool CriticalDeadlineNear
        {
            get
            {
                if (MainGameRealisticPlanetData.Enabled) return CriticalDeadlineYear > 0 && CriticalYearsLeft <= RealisticWarnYears(0);
                var m = CriticalMission;
                return m != null && m.WarnYears.Length > 0 && CriticalYearsLeft <= m.WarnYears[0];
            }
        }

        /// <summary>The first unfinished step. Steps may be finished in any order; finished ones are skipped.</summary>
        public MainGameMissionGuide CriticalNextStep()
        {
            var m = CriticalMission;
            if (m == null) return default;
            if (m.Era != MarsEra.FrontierLanding) return MainGameLaterAgeMissions.Next(this, m);
            for (int i = 0; i < m.Steps.Length; i++)
            {
                var s = m.Steps[i];
                if (s.AtHome && ActiveCampIndex != 0)
                {
                    // Home-camp steps are judged at Landing Basin; global steps still read correctly from an outpost.
                    if (!MainGameAgeOneMission.IsGlobal(s.Id))
                    {
                        var home = new MainGameMissionGuide { Act = MainGameMissionAct.HomeCamp, Sector = 0,
                            Text = "Return to Landing Basin to continue " + m.Title, StepId = s.Id, StepIndex = i, Phase = s.Phase };
                        return home;
                    }
                }
                if (s.Done(this)) continue;
                var g = s.Guide(this);
                if (m.Era == MarsEra.FrontierLanding && ActiveCampIndex == 0 && MainGameAgeOneMission.Safeguard(this, s.Id, out var guard)) g = guard;
                if (MainGameRealisticPlanetData.Enabled && ActiveCampIndex != 0 && g.Act != MainGameMissionAct.Wait && g.Act != MainGameMissionAct.Project)
                    g = new MainGameMissionGuide { Act = MainGameMissionAct.HomeCamp, Sector = 0, Text = "Return to Landing Basin: " + g.Text };
                g.StepId = s.Id; g.StepIndex = i; g.Phase = s.Phase;
                return g;
            }
            return new MainGameMissionGuide { Act = MainGameMissionAct.Wait, Text = m.Title + " is complete. Advance time on the Globe.",
                StepId = "done", StepIndex = m.Steps.Length, Phase = 2 };
        }

        public bool CriticalPhaseDone(int phase)
        {
            var m = CriticalMission;
            if (m == null) return false;
            foreach (var s in m.Steps)
                if (s.Phase == phase && !s.Done(this)) return false;
            return true;
        }

        public string CriticalMissionLine()
        {
            var m = CriticalMission;
            if (m == null) return "";
            if (MainGameRealisticPlanetData.Enabled) return RealisticDeadlineLine();
            int dl = CriticalDeadlineYear;
            if (dl <= 0) return "MISSION: " + m.Title;
            double left = Math.Max(0, CriticalYearsLeft);
            string l = left >= 1 ? $"{Math.Ceiling(left):0} yrs left" : $"{Math.Max(1, (int)Math.Ceiling(left * 365)):0} days left";
            return (CriticalDeadlineNear ? "DEADLINE · " : "MISSION: ") + $"{m.Title} · by {dl} ({l})";
        }

        void AdvanceMissions(float dtYears, List<string> bits, List<string> log)
        {
            var m = CriticalMission;
            if (MainGameRealisticPlanetData.Enabled)
            {
                missionLegacyLoad = false;
                if (TerraformChapterActive && !ContractCancelled)
                {
                    AdvanceLiveSideMissions(dtYears * MainGameWorksData.DaysPerYear);
                    AdvanceSideMissions(dtYears * MainGameWorksData.DaysPerYear, log);
                }
                AdvanceRealisticDeadline(bits, log);
                return;
            }
            if (missionLegacyLoad && TerraformChapterActive)
            {
                missionLegacyLoad = false;
                if (m != null && NeedsLegacyGrace(m))
                {
                    missionDeadlineOverride[(int)m.Era] = Year + MainGameMissionData.LegacyGraceYears;
                    missionWarnMask[(int)m.Era] = 0;
                    log?.Add($"Critical mission {m.Title}: this colony gets until Year {missionDeadlineOverride[(int)m.Era]}.");
                }
            }
            if (m == null) return;
            AdvanceLiveSideMissions(dtYears * MainGameWorksData.DaysPerYear);
            AdvanceSideMissions(dtYears * MainGameWorksData.DaysPerYear, log);
            int dl = CriticalDeadlineYear;
            if (dl <= 0) return;
            if (HasNextEra && EraGateMet(NextEra)) return;
            double left = dl - CurrentYearExact;
            if (left <= 0)
            {
                CancelContract($"Critical mission failed: {m.Title} was not finished by Year {dl}. {NextEraRequirementSummary()}.");
                log?.Add(ContractMessage);
                return;
            }
            int e = (int)m.Era;
            int fire = -1;
            for (int i = 0; i < m.WarnYears.Length; i++)
            {
                int bit = 1 << i;
                if (left <= m.WarnYears[i] && (missionWarnMask[e] & bit) == 0)
                {
                    missionWarnMask[e] |= bit;
                    fire = i;
                }
            }
            if (fire < 0) return;
            EraDeadlineAlertSerial++;
            missionAlertSerial = EraDeadlineAlertSerial;
            int yrs = Math.Max(1, (int)Math.Ceiling(left));
            MissionAlertTitle = $"{m.Title}: {yrs} year{(yrs == 1 ? "" : "s")} left";
            var next = CriticalNextStep();
            MissionAlertDetail = $"Finish by Year {dl} or the run ends. Next: {next.Text}";
            LastCivilizationNote = MissionAlertTitle + ". " + MissionAlertDetail;
            bits?.Add("critical mission deadline near");
            log?.Add(LastCivilizationNote);
        }

        // ── Side missions ──

        public int ActiveSideMissionCount
        {
            get { int n = 0; foreach (var s in sideMissions) if (!s.queued) n++; return n; }
        }

        /// <summary>Offers a side mission. It opens now when a slot is free, otherwise it waits in the queue.</summary>
        public bool OfferSideMission(string id)
        {
            var d = MainGameMissionData.SideById(id);
            var m = CriticalMission;
            if (d == null || m == null || d.Era != m.Era) return false;
            if (MainGameMissionData.StepById(d.Era, d.HelpsStep) == null) return false;
            foreach (var s in sideMissions) if (s.id == id) return false;
            var save = new MainGameSideMissionSave { id = id, daysLeft = d.Days, queued = true };
            sideMissions.Add(save);
            OpenQueuedSideMissions();
            return true;
        }

        void OpenQueuedSideMissions()
        {
            if (CriticalYearsLeft <= SideMissionCutoff) return;
            if (sideMissionQuietDays > 0f || ActiveSideMissionCount >= MainGameMissionData.MaxActiveSideMissions) return;
            foreach (var s in sideMissions)
            {
                if (!s.queued) continue;
                s.queued = false;
                sideMissionQuietDays = MainGameMissionData.SideMissionGapDays(CurrentEra);
                return;
            }
        }

        public void EndSideMission(string id)
        {
            sideMissions.RemoveAll(s => s.id == id);
        }

        void AdvanceSideMissions(float days, List<string> log)
        {
            sideMissionQuietDays = Math.Max(0f, sideMissionQuietDays - days);
            for (int i = sideMissions.Count - 1; i >= 0; i--)
            {
                var s = sideMissions[i];
                var d = MainGameMissionData.SideById(s.id);
                if (d == null || (d.Era != CurrentEra && !(AgeEventsOn && s.id == "camp_trouble"))) { sideMissions.RemoveAt(i); continue; }
                if (s.queued) continue;
                s.daysLeft -= days;
                if (s.daysLeft > 0f) continue;
                sideMissions.RemoveAt(i);
                log?.Add($"Side mission {d.Title} expired: {d.FailCost}.");
            }
            OpenQueuedSideMissions();
        }

        /// <summary>Materials the next critical step needs, kept in mind before a side mission spends any.</summary>
        public int CriticalMaterialsReserve()
        {
            var g = CriticalNextStep();
            if (g.Act == MainGameMissionAct.Build) return Math.Max(0, PlacementCost(g.Building));
            if (g.Act == MainGameMissionAct.Project) return MainGameWorksData.Def(g.Project).Cost;
            if (g.Act == MainGameMissionAct.Rover) return MainGameMobilityData.RoverMaterialsCost;
            if (g.Act == MainGameMissionAct.Hopper) return MainGameMobilityData.HopperMaterialsCost;
            if (g.Act == MainGameMissionAct.Sector) return MainGamePlanetData.CampMaterialsCost;
            return g.Cost;
        }

        public string SideMissionLine(MainGameSideMissionSave s)
        {
            var d = s != null ? MainGameMissionData.SideById(s.id) : null;
            if (d == null) return "";
            string line = $"SIDE: {d.Title} · helps {SideMissionHelps(d.Id)} ({d.Reward})";
            int reserve = CriticalMaterialsReserve();
            if (d.MaterialsCost > 0 && reserve > 0 && GetStock(MainGameResourceId.Minerals) - d.MaterialsCost < reserve)
                line += $" · uses {d.MaterialsCost} of the {reserve} Mat the mission needs";
            return line;
        }

        /// <summary>The active side mission closest to expiring, when it is near its end.</summary>
        public string UrgentSideMissionLine()
        {
            MainGameSideMissionSave best = null;
            foreach (var s in sideMissions)
            {
                if (s.queued) continue;
                var d = MainGameMissionData.SideById(s.id);
                float near = AgeEventsOn ? Math.Max(10f, AgeEventExpiryDays(d.Days) * 0.3f) : Math.Max(10f, d.Days * 0.3f);
                if (d == null || s.daysLeft > near) continue;
                if (best == null || s.daysLeft < best.daysLeft) best = s;
            }
            return best != null ? SideMissionLine(best) : "";
        }

        // ── Safeguard helpers ──

        public int MissionIdleCrew => CampVolunteers().Count;
        public int MissionPolarCamps => FoundedPolarCamps(false);
        public bool MissionNextToCamp(int index) => IsNextToFoundedSector(index);
        public bool MissionFoodFor(int people) => FoodRunwayFor(people);
        public int MissionSpareIce => Math.Max(0, IceStock - IceReservedForAir());

        /// <summary>A finished building of this kind that is broken or dark, when none of its kind works; else -1.</summary>
        public int MissionOfflineBuilding(MainGameBuildingId id, bool any = false)
        {
            int off = -1;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != id || SiteOnTile(t.Index)) continue;
                bool bad = t.Broken || (LoadKwFor(id) > 0 && !IsPowered(t.Index));
                if (!bad) { if (!any) return -1; continue; }
                if (off < 0) off = t.Index;
            }
            return off;
        }

        public bool MissionCanCable(int tile) =>
            tile >= 0 && NeedsPowerConnection(tile) && !CableWorkPending(tile) && !IsUnplugged(tile) && !PowerSwitchedOff(tile);

        public string MissionCable(int tile)
        {
            if (!MissionCanCable(tile)) return "";
            if (cableJob != null || !CableCrewAvailableForAuto())
            {
                QueueBestRouteCable(tile, -1, false);
                return "The cord crew will cable the " + BuildingDisplayName(Board.At(tile)) + " next.";
            }
            TryStartConnectPower(tile, out string msg);
            return msg;
        }

        public string MissionRepair(int tile)
        {
            if (tile < 0 || !NeedsRepairSignoff(tile)) return "";
            ApproveRepair(tile, out string msg);
            return msg;
        }

        /// <summary>The research to start now on the way to <paramref name="id"/>, naming prerequisites instead of skipping them.</summary>
        public MainGameResearchId MissionResearchPath(MainGameResearchId id)
        {
            if (Research == null) return id;
            for (int guard = 0; guard < 8; guard++)
            {
                var node = MainGameTechTree.Get(id);
                if (node == null || node.AnyOf.Length == 0) return id;
                bool any = false;
                foreach (var p in node.AnyOf)
                    if (p == MainGameResearchId.ScienceLab || Research.IsUnlocked(p)) { any = true; break; }
                if (any) return id;
                id = node.AnyOf[0];
            }
            return id;
        }

        // ── Save ──

        void ResetMissions()
        {
            Array.Clear(missionDeadlineOverride, 0, missionDeadlineOverride.Length);
            Array.Clear(missionWarnMask, 0, missionWarnMask.Length);
            sideMissions.Clear();
            sideMissionQuietDays = 0f;
            missionLegacyLoad = false;
            missionAlertSerial = -1;
            cardFlow = new MainGameCardFlowSave();
            sideMissionAlert = default;
            opportunityAlert = default;
            liveSideCheckDays = 0f;
        }

        void CaptureMissions(MainGameColonySnapshot snap)
        {
            snap.missionsSaved = !missionLegacyLoad;
            snap.missionDeadlineOverride = new List<int>(missionDeadlineOverride);
            snap.missionWarnMask = new List<int>(missionWarnMask);
            snap.sideMissionQuietDays = sideMissionQuietDays;
            snap.cardFlow = JsonUtility.FromJson<MainGameCardFlowSave>(JsonUtility.ToJson(cardFlow));
            snap.sideMissions = new List<MainGameSideMissionSave>();
            foreach (var s in sideMissions)
                snap.sideMissions.Add(new MainGameSideMissionSave { id = s.id, daysLeft = s.daysLeft, queued = s.queued });
        }

        void RestoreMissions(MainGameColonySnapshot snap)
        {
            ResetMissions();
            if (snap == null) return;
            if (!snap.missionsSaved)
            {
                missionLegacyLoad = snap.terraformChapterActive;
                return;
            }
            for (int i = 0; i < 5; i++)
            {
                if (snap.missionDeadlineOverride != null && i < snap.missionDeadlineOverride.Count) missionDeadlineOverride[i] = snap.missionDeadlineOverride[i];
                if (snap.missionWarnMask != null && i < snap.missionWarnMask.Count) missionWarnMask[i] = snap.missionWarnMask[i];
            }
            sideMissionQuietDays = snap.sideMissionQuietDays;
            if (snap.cardFlow != null)
            {
                cardFlow = JsonUtility.FromJson<MainGameCardFlowSave>(JsonUtility.ToJson(snap.cardFlow));
                cardFlow.episodes ??= new List<MainGameCardEpisodeSave>();
                cardFlow.missionReadyShown ??= new List<string>();
                cardFlow.ageEventsAnnounced ??= new List<string>();
            }
            if (snap.sideMissions != null)
                foreach (var s in snap.sideMissions)
                    if (s != null) sideMissions.Add(new MainGameSideMissionSave { id = s.id, daysLeft = s.daysLeft, queued = s.queued });
        }
    }

    /// <summary>HGW-409 stage 2: live side missions and once-per-episode situation cards. Travels with the planet.</summary>
    [Serializable]
    public class MainGameCardFlowSave
    {
        public bool salvageOffered;
        /// <summary>0 not yet, 1 open, 2 promised, 3 finished for this Age.</summary>
        public int burialState;
        public bool shuttleHoldSaved;
        public bool shuttleHoldReady;
        public bool shuttleHoldBeds;
        public bool shuttleHoldFood;
        public bool shuttleHoldPopStep;
        public int shuttleHoldCamp;
        public List<MainGameCardEpisodeSave> episodes = new();
        public List<string> missionReadyShown = new();
        /// <summary>HGW-409 stage 6: the Age (index + 1) this event budget belongs to.</summary>
        public int ageEventEra;
        public int ageEventsUsed;
        public double ageEventNextYear;
        public double ageEventNextShare;
        public int ageRivalUsed;
        public int ageRivalSector;
        public int ageRebellions;
        public bool ageCrowdWarned;
        public bool ageBurialShown;
        public List<string> ageEventsAnnounced = new();
        /// <summary>HGW-409 stage 9: quiet build-ups and the one quiet side mission open now.</summary>
        public int quietKind;
        public int quietId;
        public int quietSite;
        public double quietDeadlineYear;
        public string quietPetitioner = "";
        public int quietUsed;
        public bool quietAnnounced;
        public int quietLastRound;
        public int quietLastPetition;
        public float quietThawStrain;
        public int quietThawUpkeep;
        public float[] quietRoundBuild = new float[6];
        public float[] quietPetitionBuild = new float[5];
        /// <summary>Age I-V Narrative, Expedition, Political & Dynamic Filler mission state (backwards-compatible).</summary>
        public List<string> narrativeMissionsCompleted = new();
        public List<string> narrativeMissionsOffered = new();
        public int narrativeFillerCount;
        public string activeNarrativeMissionId = "";
        public double nextNarrativeMissionYear;
    }

    [Serializable]
    public class MainGameCardEpisodeSave
    {
        public int kind;
        public int site;
        public float level;
    }

    public sealed partial class MainGameColony
    {
        MainGameCardFlowSave cardFlow = new();
        MainGameGeoscapeEvent sideMissionAlert;
        float liveSideCheckDays;

        bool AgeOneSideMissionsLive => CriticalMission != null && CurrentEra == MarsEra.FrontierLanding;

        public MainGameSideMissionSave FindSideMission(string id)
        {
            foreach (var s in sideMissions) if (s.id == id) return s;
            return null;
        }

        public bool SideMissionActive(string id)
        {
            var s = FindSideMission(id);
            return s != null && !s.queued;
        }

        /// <summary>True when a new side mission may open now: a free slot, the quiet gap over, and no deadline near.</summary>
        public bool SideMissionSlotFree =>
            CriticalMission != null && CriticalYearsLeft > SideMissionCutoff
            && sideMissionQuietDays <= 0f && ActiveSideMissionCount < MainGameMissionData.MaxActiveSideMissions;

        /// <summary>Opens a live side mission now, only when a slot is free. The live system waits otherwise.</summary>
        bool TryBeginSideMission(string id, float days)
        {
            var s = FindSideMission(id);
            if (s != null && !s.queued) return true;
            if (!SideMissionSlotFree) return false;
            if (s == null)
            {
                if (!OfferSideMission(id)) return false;
                s = FindSideMission(id);
                if (s != null && s.queued) { EndSideMission(id); return false; }
            }
            else OpenQueuedSideMissions();
            if (s == null || s.queued) return false;
            s.daysLeft = days;
            return true;
        }

        /// <summary>Takes over a side event that was already running, for example in an older save.</summary>
        void AdoptSideMission(string id, float days)
        {
            var s = FindSideMission(id);
            if (s == null) { s = new MainGameSideMissionSave { id = id }; sideMissions.Add(s); }
            s.queued = false;
            s.daysLeft = days;
        }

        /// <summary>The critical step a side mission helps. When that step is already done, the current step.</summary>
        public string SideMissionHelps(string id)
        {
            var d = MainGameMissionData.SideById(id);
            if (d == null) return "";
            if (AgeEventsOn && d.Era != CurrentEra) return RealisticMissionTitle(MainGameMissionData.For(CurrentEra));
            var step = MainGameMissionData.StepById(d.Era, d.HelpsStep);
            if (step != null && ActiveCampIndex == 0 && step.Done(this) && CriticalMission != null)
            {
                var now = MainGameMissionData.StepById(d.Era, CriticalNextStep().StepId);
                if (now != null) step = now;
            }
            return step != null ? step.Title : MainGameMissionData.For(d.Era)?.Title ?? "";
        }

        public string SideMissionHelpsLine(string id)
        {
            if ((!AgeOneSideMissionsLive && !(AgeEventsOn && id == "camp_trouble" && TerraformChapterActive)) || MainGameMissionData.SideById(id) == null) return "";
            return $"Side mission · helps {SideMissionHelps(id)}";
        }

        // ── Camp Trouble ──

        bool CampTroubleMayOpen()
        {
            if (!AgeOneSideMissionsLive) return true;
            return FindSideMission("camp_trouble") == null && SideMissionSlotFree;
        }

        void BeginCampTroubleMission(MainGameSiteAgeProblemSave p)
        {
            if (!AgeOneSideMissionsLive) { if (AgeEventsOn) AdoptSideMission("camp_trouble", p.remainingDays); return; }
            if (!TryBeginSideMission("camp_trouble", p.remainingDays)) AdoptSideMission("camp_trouble", p.remainingDays);
        }

        void EndCampTroubleMission()
        {
            foreach (var p in siteAgeProblems)
                if (!p.resolved && !p.pending) return;
            EndSideMission("camp_trouble");
        }

        // ── Orbital Salvage Window ──

        static bool IsSalvage(MainGameGlobeAnomalySave a) => a != null && a.isTimedOpportunity && a.id != null && a.id.StartsWith("opp_salvage", StringComparison.Ordinal);

        public MainGameGlobeAnomalySave ActiveSalvageOpportunity()
        {
            foreach (var a in globeAnomalies)
                if (IsSalvage(a) && !a.completed && !a.expired) return a;
            return null;
        }

        bool HoldSalvageSpawn() => AgeOneSideMissionsLive;

        void TickSalvageMission()
        {
            var live = ActiveSalvageOpportunity();
            var mission = FindSideMission("orbital_salvage");
            if (mission != null)
            {
                if (live == null) EndSideMission("orbital_salvage");
                else mission.daysLeft = live.expiresDaysRemaining;
                return;
            }
            if (cardFlow.salvageOffered) return;
            if (live != null)
            {
                if (live.scanDaysDone > 0f || activeGlobeScanId == live.id)
                {
                    cardFlow.salvageOffered = true;
                    AdoptSideMission("orbital_salvage", live.expiresDaysRemaining);
                    return;
                }
                // An untouched window from before this mission existed waits for its turn.
                globeAnomalies.Remove(live);
            }
            if (ActiveCampIndex != 0) return;
            var rover = MainGameMissionData.StepById(MarsEra.FrontierLanding, "rover");
            if (rover == null || rover.Done(this)) return;
            if (GetStock(MainGameResourceId.Iron) >= MainGameMobilityData.RoverIronCost) return;
            var regolith = MainGameMissionData.StepById(MarsEra.FrontierLanding, "regolith");
            bool roverKnown = Research != null && (Research.IsUnlocked(MainGameResearchId.PressurizedRover) || Research.Active == MainGameResearchId.PressurizedRover);
            if (!roverKnown && (regolith == null || !regolith.Done(this))) return;
            var o = TimedOpportunityPool[1];
            if (AgeEventsOn && longStepSampling) return;
            float life = AgeEventExpiryDays(o.expireDays, MainGameAgeEventData.OpportunityShare);
            if (!TryBeginSideMission("orbital_salvage", life)) return;
            cardFlow.salvageOffered = true;
            string id = $"{o.key}_y{Math.Max(1, Year / 10)}";
            if (FindGlobeAnomaly(id) != null) id += "_m";
            globeAnomalies.Add(new MainGameGlobeAnomalySave
            {
                id = id, sectorIndex = 0, type = (int)o.type, name = o.name, latDeg = o.lat, lonDeg = o.lon,
                scanDaysTotal = o.scanDays, isTimedOpportunity = true, expiresDaysRemaining = life, rewardSummary = o.reward
            });
            sideMissionAlert = new MainGameGeoscapeEvent
            {
                Kind = MainGameGeoscapeEventKind.Milestone,
                Header = "SIDE MISSION",
                Title = o.name,
                Detail = $"{o.reward} for the {SideMissionHelps("orbital_salvage")}. Scan the ! pin within {MainGameAgeEventData.Span(life)}.",
                SectorIndex = -1,
                ActionLabel = "View Salvage"
            };
        }

        // ── Bury Us Under the Regolith ──

        /// <summary>Whether the burial complaint card may be queued now.</summary>
        bool BurialCardMayOpen()
        {
            if (!AgeOneSideMissionsLive)
            {
                if (!AgeEventsOn) return true;
                EnsureAgeEventBudget();
                if (cardFlow.ageBurialShown || longStepSampling) return false;
                cardFlow.ageBurialShown = true;
                return true;
            }
            if (ActiveCampIndex != 0) return false;
            if (cardFlow.burialState == 3) return false;
            if (cardFlow.burialState == 2) return true; // the one follow-up after a promise
            if (cardFlow.burialState == 1) return false;
            if (!TryBeginSideMission("regolith_burial", AgeEventExpiryDays(MainGameMissionData.SideById("regolith_burial").Days))) return false;
            cardFlow.burialState = 1;
            return true;
        }

        void OnBurialChoice(int choice, int started)
        {
            if (!AgeOneSideMissionsLive) return;
            bool wasPromised = cardFlow.burialState == 2;
            if (choice == 2 || (choice == 1 && wasPromised))
            {
                FinishBurialMission();
                return;
            }
            if (choice == 1)
            {
                cardFlow.burialState = 2;
                var s = FindSideMission("regolith_burial");
                if (s != null) s.daysLeft = AgeEventExpiryDays(BurialPromiseDays + BurialComplaintAfterDays + 2f);
                return;
            }
            cardFlow.burialState = 1;
            var m = FindSideMission("regolith_burial");
            if (m != null) m.daysLeft = Math.Max(m.daysLeft, BurialPromiseDays);
        }

        public bool BurialPromiseSpent => AgeOneSideMissionsLive && cardFlow.burialState == 2;

        void FinishBurialMission()
        {
            cardFlow.burialState = 3;
            EndSideMission("regolith_burial");
        }

        void TickBurialMission()
        {
            if (ActiveCampIndex != 0 || Board == null) return;
            if (cardFlow.burialState != 1 && cardFlow.burialState != 2) return;
            if (UnburiedOccupiedTiles().Count == 0 || !CosmicRadiationHazardous) { FinishBurialMission(); return; }
            if (FindSideMission("regolith_burial") == null && !HasWindowOfKindAnywhere(MainGameEventCardKind.RegolithBurialComplaint)
                && !(openDecisionWindow != null && openDecisionWindow.Kind == MainGameEventCardKind.RegolithBurialComplaint))
                cardFlow.burialState = 3;
        }

        void AdvanceLiveSideMissions(float days)
        {
            if (!AgeOneSideMissionsLive)
            {
                if (!AgeEventsOn) return;
                var other = FindSideMission("camp_trouble");
                if (other == null) return;
                float most = 0f;
                foreach (var p in siteAgeProblems) if (!p.resolved && !p.pending) most = Math.Max(most, p.remainingDays);
                if (most <= 0f) EndSideMission("camp_trouble"); else other.daysLeft = most;
                return;
            }
            liveSideCheckDays += days;
            if (liveSideCheckDays < 0.25f) return;
            liveSideCheckDays = 0f;
            MainGameSiteAgeProblemSave trouble = null;
            foreach (var p in siteAgeProblems)
                if (!p.resolved && !p.pending && (trouble == null || p.remainingDays < trouble.remainingDays)) trouble = p;
            var ct = FindSideMission("camp_trouble");
            if (trouble != null)
            {
                if (ct == null) AdoptSideMission("camp_trouble", trouble.remainingDays);
                else { ct.queued = false; ct.daysLeft = Math.Max(0.01f, trouble.remainingDays); }
            }
            else if (ct != null) EndSideMission("camp_trouble");
            TickSalvageMission();
            TickBurialMission();
        }

        bool TryTakeSideMissionAlert(out MainGameGeoscapeEvent evt)
        {
            evt = sideMissionAlert;
            sideMissionAlert = default;
            if (evt.HasEvent && ActiveSalvageOpportunity() == null) evt = default;
            return evt.HasEvent;
        }

        // ── MISSION READY ──

        /// <summary>True the first time this mission step becomes ready for this action.</summary>
        public bool TakeMissionReady(MainGameMissionGuide g)
        {
            string key = $"{(int)CurrentEra}:{g.StepId}:{g.Act}:{g.CardKey}:{g.Research}:{g.Project}:{g.Sector}";
            if (cardFlow.missionReadyShown.Contains(key)) return false;
            cardFlow.missionReadyShown.Add(key);
            if (cardFlow.missionReadyShown.Count > 64) cardFlow.missionReadyShown.RemoveAt(0);
            return true;
        }

        // ── Immigration Shuttle hold ──

        bool ShuttlePopStepNow() => AgeOneSideMissionsLive && ActiveCampIndex == 0 && CriticalNextStep().StepId == "population";

        void RememberShuttleHold()
        {
            bool ready = ImmigrationShuttleReady(out int beds, out bool food);
            cardFlow.shuttleHoldSaved = true;
            cardFlow.shuttleHoldReady = ready;
            cardFlow.shuttleHoldBeds = beds >= ImmigrationShuttleCrew;
            cardFlow.shuttleHoldFood = food;
            cardFlow.shuttleHoldPopStep = ShuttlePopStepNow();
            cardFlow.shuttleHoldCamp = ActiveCampIndex;
        }

        /// <summary>After Hold, the shuttle asks again only when beds or food now cover the new crew, or population becomes the next step.</summary>
        bool ShuttleHoldOver()
        {
            if (!immigrationShuttleHeld) return true;
            if (!cardFlow.shuttleHoldSaved) { RememberShuttleHold(); return false; }
            if (cardFlow.shuttleHoldCamp != ActiveCampIndex) return false;
            bool ready = ImmigrationShuttleReady(out int beds, out bool food);
            bool bedsOk = beds >= ImmigrationShuttleCrew;
            bool changed = (ready && !cardFlow.shuttleHoldReady) || (bedsOk && !cardFlow.shuttleHoldBeds) || (food && !cardFlow.shuttleHoldFood);
            if (!changed && !cardFlow.shuttleHoldPopStep && ShuttlePopStepNow()) changed = true;
            return changed;
        }

        public bool ImmigrationShuttleWaiting => immigrationShuttleHeld && ImmigrationShuttleBeatDue() && IsSiteInhabited(ActiveCampIndex);

        /// <summary>Opens the held shuttle card on request.</summary>
        public bool ReopenImmigrationShuttle()
        {
            if (!ImmigrationShuttleWaiting) return false;
            int site = ActiveCampIndex;
            if (openDecisionWindow != null)
            {
                if (openDecisionWindow.Kind == MainGameEventCardKind.ImmigrationShuttle) return true;
                return false;
            }
            var q = QueueForSite(site);
            MainGameDecisionWindowEntry e = null;
            for (int i = 0; i < q.Count; i++)
                if (q[i].Kind == MainGameEventCardKind.ImmigrationShuttle) { e = q[i]; q.RemoveAt(i); break; }
            e ??= NewShuttleEntry(site);
            openDecisionWindow = e;
            return true;
        }

        MainGameDecisionWindowEntry NewShuttleEntry(int site) => new MainGameDecisionWindowEntry
        {
            kind = (int)MainGameEventCardKind.ImmigrationShuttle,
            siteIndex = site,
            siteName = SiteDisplayName(site),
            hasDeadline = false,
            deadlineHoursLeft = -1f,
            priority = 2,
            createdWeek = Week
        };

        // ── Once-per-episode cards ──

        MainGameCardEpisodeSave Episode(MainGameEventCardKind kind, int site)
        {
            foreach (var e in cardFlow.episodes) if (e.kind == (int)kind && e.site == site) return e;
            return null;
        }

        void NoteEpisode(MainGameEventCardKind kind, int site, float level)
        {
            var e = Episode(kind, site);
            if (e == null) { e = new MainGameCardEpisodeSave { kind = (int)kind, site = site }; cardFlow.episodes.Add(e); }
            e.level = level;
        }

        void ClearEpisode(MainGameEventCardKind kind, int site) =>
            cardFlow.episodes.RemoveAll(e => e.kind == (int)kind && e.site == site);

        static GeoscapeShortageKind ShortageFor(MainGameEventCardKind kind) => kind switch
        {
            MainGameEventCardKind.HydroponicsWarning => GeoscapeShortageKind.Food,
            MainGameEventCardKind.OxygenWarning => GeoscapeShortageKind.Air,
            MainGameEventCardKind.WaterWarning => GeoscapeShortageKind.Water,
            _ => GeoscapeShortageKind.None
        };

        /// <summary>Net days left for an early-warning card in Ages I-V, the same figure the SHORTAGE WARNING uses.</summary>
        public float EarlyWarningDays(MainGameEventCardKind kind)
        {
            var k = ShortageFor(kind);
            return k == GeoscapeShortageKind.None ? -1f : GeoscapeShortageDays(k);
        }

        public bool EarlyWarningsAligned => TerraformChapterActive && RealtimeClock && Board != null;

        /// <summary>Ages I-V: the early-warning card matches the SHORTAGE WARNING window.</summary>
        bool AlignedEarlyWarningActive(MainGameEventCardKind kind)
        {
            if (ContractCancelled || Roster.Count == 0) return false;
            float d = EarlyWarningDays(kind);
            if (d < 0f) return false;
            bool shown = Episode(kind, ActiveCampIndex) != null;
            if (d > (shown ? GeoscapeShortageClearDays : GeoscapeShortageWarnDays)) return false;
            if (kind == MainGameEventCardKind.HydroponicsWarning && (d < 1f || AnyColonistHungry())) return false;
            return true;
        }

        public GeoscapeShortage EarlyWarningShortage(MainGameEventCardKind kind) => DescribeGeoscapeShortage(ShortageFor(kind));

        /// <summary>Opens an early-warning card once per shortage, and again only when the runway has about halved.</summary>
        bool AlignedEarlyWarningDue(MainGameEventCardKind kind, int site)
        {
            float d = EarlyWarningDays(kind);
            var ep = Episode(kind, site);
            if (d < 0f || d > GeoscapeShortageClearDays)
            {
                if (ep != null) ClearEpisode(kind, site);
                return false;
            }
            if (!AlignedEarlyWarningActive(kind)) return false;
            if (kind == MainGameEventCardKind.HydroponicsWarning && FoodProductionUnderway()) return false;
            if (kind == MainGameEventCardKind.WaterWarning && (AquiferUnderConstruction() || (!HasOpenSurveyedAquiferDeposit() && d >= 4f))) return false;
            if (kind == MainGameEventCardKind.OxygenWarning && CountSitesOf(MainGameBuildingId.Oxygen) > 0) return false;
            if (ep == null) return true;
            return d <= ep.level * 0.5f && ep.level - d >= 3f;
        }

        /// <summary>While Globe time runs, the SHORTAGE WARNING speaks for a new shortage instead of a hidden card.</summary>
        bool GlobeCarriesShortage(MainGameEventCardKind kind, int site)
        {
            if (!Application.isPlaying || !GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) return false;
            var map = GameDevTV.RTS.UI.MainGamePlanetMapUI.Instance;
            if (map == null || !map.IsGeoscapeScanning) return false;
            return Episode(kind, site) == null && !geoscapeShortageWarned.Contains(ShortageFor(kind));
        }

        void NoteAlignedEarlyWarning(MainGameEventCardKind kind, int site)
        {
            NoteEpisode(kind, site, EarlyWarningDays(kind));
            if (geoscapeShortageCamp != ActiveCampIndex) { geoscapeShortageWarned.Clear(); geoscapeShortageCamp = ActiveCampIndex; }
            geoscapeShortageWarned.Add(ShortageFor(kind));
            if (Application.isPlaying && GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing)
            {
                var s = DescribeGeoscapeShortage(ShortageFor(kind));
                GeoscapeCampAlert("SHORTAGE WARNING", s.Title, s.Fix, ActiveCampIndex);
            }
        }

        /// <summary>A SHORTAGE WARNING that came first also counts as this shortage's card.</summary>
        void NoteShortageWarnedForCards(GeoscapeShortageKind k)
        {
            MainGameEventCardKind kind = k switch
            {
                GeoscapeShortageKind.Food => MainGameEventCardKind.HydroponicsWarning,
                GeoscapeShortageKind.Air => MainGameEventCardKind.OxygenWarning,
                GeoscapeShortageKind.Water => MainGameEventCardKind.WaterWarning,
                _ => MainGameEventCardKind.None
            };
            if (kind != MainGameEventCardKind.None && Episode(kind, ActiveCampIndex) == null)
                NoteEpisode(kind, ActiveCampIndex, GeoscapeShortageDays(k));
        }

        /// <summary>Sickness card once per outbreak; again only if more colonists fall sick.</summary>
        bool SicknessEpisodeDue(int site, bool active, int sick)
        {
            if (!TerraformChapterActive) return active;
            var ep = Episode(MainGameEventCardKind.Sickness, site);
            if (!active) { if (ep != null) ClearEpisode(MainGameEventCardKind.Sickness, site); return false; }
            if (ep == null) return true;
            if (sick < ep.level) ep.level = sick;
            return sick > ep.level;
        }

        /// <summary>One card per scheduled event (a storm or a shuttle arrival).</summary>
        bool OncePerEvent(MainGameEventCardKind kind, int site, int mark)
        {
            if (!TerraformChapterActive) return true;
            var ep = Episode(kind, site);
            return ep == null || (int)ep.level != mark;
        }

        void NoteOncePerEvent(MainGameEventCardKind kind, int site, int mark)
        {
            if (TerraformChapterActive) NoteEpisode(kind, site, mark);
        }

        /// <summary>Rival contest card once per contested sector, and once more when the claim is nearly done.</summary>
        bool RivalContestDue(int sector)
        {
            int level = sector * 2 + (RivalClaimProgress(sector) >= 85f ? 1 : 0);
            var ep = Episode(MainGameEventCardKind.RivalContest, 0);
            return ep == null || (int)ep.level != level;
        }

        void NoteRivalContest(int sector) =>
            NoteEpisode(MainGameEventCardKind.RivalContest, 0, sector * 2 + (RivalClaimProgress(sector) >= 85f ? 1 : 0));
    }
}
