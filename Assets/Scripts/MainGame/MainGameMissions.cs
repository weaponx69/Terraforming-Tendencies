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
        Materials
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
        public static float SideMissionGapDays(MarsEra era) => 120f * (1 << (int)era);

        public static readonly MainGameCriticalMissionDef[] Critical =
        {
            new MainGameCriticalMissionDef
            {
                Era = MarsEra.FrontierLanding, Title = "Establish the Outpost Network", Armed = true,
                DeadlineYear = MainGameEraData.EraDeadlineYear(MarsEra.IndustrialOutposts),
                Phases = new[] { "Stabilize Camp", "Start Warming", "Outpost Network" },
                Steps = MainGameAgeOneMission.Steps()
            },
            new MainGameCriticalMissionDef { Era = MarsEra.IndustrialOutposts, Title = "Thicken the Air", DeadlineYear = MainGameEraData.EraDeadlineYear(MarsEra.AtmosphericDawn) },
            new MainGameCriticalMissionDef { Era = MarsEra.AtmosphericDawn, Title = "Thaw and Seed", DeadlineYear = MainGameEraData.EraDeadlineYear(MarsEra.GreenFrontier) },
            new MainGameCriticalMissionDef { Era = MarsEra.GreenFrontier, Title = "Breathable Air", DeadlineYear = MainGameEraData.EraDeadlineYear(MarsEra.LivingWorld) },
            new MainGameCriticalMissionDef { Era = MarsEra.LivingWorld, Title = "A Living Planet", DeadlineYear = 0 }
        };

        public static readonly MainGameSideMissionDef[] Side =
        {
            new MainGameSideMissionDef { Id = "orbital_salvage", Era = MarsEra.FrontierLanding, Title = "Orbital Salvage Window", HelpsStep = "rover",
                Reward = "+40 Iron", FailCost = "Iron comes more slowly from the Regolith Processor" },
            new MainGameSideMissionDef { Id = "camp_trouble", Era = MarsEra.FrontierLanding, Title = "Camp Trouble", HelpsStep = "ghg",
                Reward = "Full power restored", FailCost = "Lost output and repair time" },
            new MainGameSideMissionDef { Id = "regolith_burial", Era = MarsEra.FrontierLanding, Title = "Bury Us Under the Regolith", HelpsStep = "population",
                Reward = "No more cosmic-ray sickness", FailCost = "Sickness and slower growth" }
        };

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

        public double CriticalYearsLeft => CriticalDeadlineYear <= 0 ? double.MaxValue : CriticalDeadlineYear - CurrentYearExact;

        public bool CriticalDeadlineNear
        {
            get
            {
                var m = CriticalMission;
                return m != null && m.WarnYears.Length > 0 && CriticalYearsLeft <= m.WarnYears[0];
            }
        }

        /// <summary>The first unfinished step. Steps may be finished in any order; finished ones are skipped.</summary>
        public MainGameMissionGuide CriticalNextStep()
        {
            var m = CriticalMission;
            if (m == null) return default;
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
            int dl = CriticalDeadlineYear;
            if (dl <= 0) return "MISSION: " + m.Title;
            double left = Math.Max(0, CriticalYearsLeft);
            string l = left >= 1 ? $"{Math.Ceiling(left):0} yrs left" : $"{Math.Max(1, (int)Math.Ceiling(left * 365)):0} days left";
            return (CriticalDeadlineNear ? "DEADLINE · " : "MISSION: ") + $"{m.Title} · by {dl} ({l})";
        }

        void AdvanceMissions(float dtYears, List<string> bits, List<string> log)
        {
            var m = CriticalMission;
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
            if (CriticalYearsLeft <= MainGameMissionData.SideMissionCutoffYears) return;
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
                if (d == null || d.Era != CurrentEra) { sideMissions.RemoveAt(i); continue; }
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
            if (g.Act == MainGameMissionAct.Sector) return MainGamePlanetData.CampMaterialsCost;
            return g.Cost;
        }

        public string SideMissionLine(MainGameSideMissionSave s)
        {
            var d = s != null ? MainGameMissionData.SideById(s.id) : null;
            if (d == null) return "";
            var step = MainGameMissionData.StepById(d.Era, d.HelpsStep);
            string line = $"SIDE: {d.Title} · helps {step?.Title} ({d.Reward})";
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
                if (d == null || s.daysLeft > Math.Max(10f, d.Days * 0.3f)) continue;
                if (best == null || s.daysLeft < best.daysLeft) best = s;
            }
            return best != null ? SideMissionLine(best) : "";
        }

        // ── Safeguard helpers ──

        public int MissionIdleCrew => CampVolunteers().Count;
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
        }

        void CaptureMissions(MainGameColonySnapshot snap)
        {
            snap.missionsSaved = !missionLegacyLoad;
            snap.missionDeadlineOverride = new List<int>(missionDeadlineOverride);
            snap.missionWarnMask = new List<int>(missionWarnMask);
            snap.sideMissionQuietDays = sideMissionQuietDays;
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
            if (snap.sideMissions != null)
                foreach (var s in snap.sideMissions)
                    if (s != null) sideMissions.Add(new MainGameSideMissionSave { id = s.id, daysLeft = s.daysLeft, queued = s.queued });
        }
    }
}
