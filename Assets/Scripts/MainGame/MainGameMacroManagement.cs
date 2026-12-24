using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Highest-priority next step across all 6 camps for the global DO THIS attention router (Slice 3).
    /// </summary>
    public struct MainGameGlobalAction
    {
        public bool HasAction;
        public int TargetSector;
        public string CampName;
        public string ShortLabel;
        public bool IsCrisis;
        public bool OpenPlanPanel;
        public bool OpenPlanetMap;
    }

    /// <summary>
    /// Slice 3 — 4X Macro Management: Per-Camp AUTO Mode & Global Attention Routing (DO THIS)
    /// (APPROVED 2026-12-22, Brian t1510u; Brian t1531u "It still feels busy. Can we make it more simple?").
    ///
    /// 1. Per-camp AUTO mode (saved per sector as autoMode; older saves default cleanly to false):
    ///    - Runs routine upkeep in continuous real time: auto-approves/executes routine repairs & reactor restarts,
    ///      auto-links default trade routes, and dispatches routine ration convoys when donor surplus allows.
    ///    - Quiets non-critical routine nags for AUTO camps in global attention routing.
    ///    - NEVER suppresses genuine crises (Hunger, Sickness, DustStorm, Breakdown) — Frostpunk-style decision cards
    ///      still surface regardless of which camp is in view.
    ///    - NEVER touches research locks.
    /// 2. Global DO THIS attention routing:
    ///    - Computes the single highest-priority actionable step across all 6 camps:
    ///      (1) Active crisis on any camp (including AUTO camps)
    ///      (2) Active non-AUTO camp's next checklist step
    ///      (3) Other founded non-AUTO camp's next checklist step (in staggered rollout order)
    ///      (4) Deploying a ready Remote Warming Rig at a founded outpost
    ///      (5) Founding the next staggered camp on Planet Map
    ///      (6) Fallback milestone on an AUTO camp or calm steady-state line
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>True when this founded camp is running in AUTO mode.</summary>
        public bool IsCampAutoMode(int camp)
        {
            var s = SectorOrNull(camp);
            return s != null && s.Founded && s.AutoMode;
        }

        /// <summary>Empty string when AUTO mode can be toggled for this camp.</summary>
        public string WhyCannotToggleAutoMode(int camp)
        {
            var s = SectorOrNull(camp);
            if (s == null) return "Unknown camp.";
            if (!s.Founded) return "Found " + s.Def.Name + " first before turning on AUTO mode.";
            return "";
        }

        public bool SetCampAutoMode(int camp, bool enabled, out string note)
        {
            string why = WhyCannotToggleAutoMode(camp);
            if (why.Length > 0) { note = why; LastPlanetNote = why; return false; }
            var s = planetSectors[camp];
            s.AutoMode = enabled;
            if (enabled)
            {
                EnsureAutoTradeRoute(s);
                note = $"{s.Def.Name}: AUTO ON — routine repairs, upkeep & convoys run automatically; crises still surface.";
            }
            else
            {
                note = $"{s.Def.Name}: AUTO OFF — back to manual control.";
            }
            LastPlanetNote = note;
            return true;
        }

        public bool ToggleCampAutoMode(int camp, out string note) =>
            SetCampAutoMode(camp, !IsCampAutoMode(camp), out note);

        public int AutoCampCount()
        {
            int n = 0;
            for (int i = 0; i < planetSectors.Count; i++)
                if (planetSectors[i].Founded && planetSectors[i].AutoMode) n++;
            return n;
        }

        void EnsureAutoTradeRoute(MainGamePlanetSector s)
        {
            if (s == null || !s.Founded || s.IsHome || s.RouteTarget >= 0) return;
            // Polar caps feed Equatorial Belt once founded (dry band ice import), else Landing Basin.
            if (s.Def.Specialty == MainGameSectorSpecialty.PolarIce)
            {
                if (planetSectors.Count > 3 && planetSectors[3].Founded) { s.RouteTarget = 3; return; }
                s.RouteTarget = 0;
                return;
            }
            int def = DefaultRouteFor(s.Def.Specialty);
            s.RouteTarget = (def >= 0 && def < planetSectors.Count && planetSectors[def].Founded) ? def : 0;
        }

        bool HasPendingBreakdownWindowForTile(int siteIndex, int tileIndex)
        {
            if (openDecisionWindow != null
                && openDecisionWindow.siteIndex == siteIndex
                && openDecisionWindow.Kind == MainGameEventCardKind.Breakdown
                && openDecisionWindow.tileIndex == tileIndex)
                return true;
            if (siteEventQueues.TryGetValue(siteIndex, out var q))
            {
                for (int i = 0; i < q.Count; i++)
                {
                    var e = q[i];
                    if (e != null && e.Kind == MainGameEventCardKind.Breakdown && e.tileIndex == tileIndex)
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Called once per continuous game hour from SettleProductionHour().
        /// Handles routine repairs, default trade routes, and routine ration convoys for AUTO camps
        /// without suppressing Frostpunk crisis decision cards.
        /// </summary>
        void TickCampAutoModeHour()
        {
            if (!TerraformChapterActive || ContractCancelled) return;

            for (int i = 0; i < planetSectors.Count; i++)
            {
                var s = planetSectors[i];
                if (!s.Founded || !s.AutoMode) continue;

                EnsureAutoTradeRoute(s);

                if (i == ActiveCampIndex)
                {
                    TickActiveAutoCampHour(s);
                }
                else
                {
                    TickBackgroundAutoCampHour(s);
                }
            }
        }

        void TickActiveAutoCampHour(MainGamePlanetSector s)
        {
            // 1. Auto-approve routine repairs / jury-rig follow-ups / scrammed reactor restarts,
            //    leaving genuinely unanswered Breakdown crisis windows for the player's decision card.
            for (int t = 0; t < Board.Tiles.Count; t++)
            {
                if (!NeedsRepairSignoff(t)) continue;
                var tile = Board.At(t);
                if (!tile.BreakdownDecided && HasPendingBreakdownWindowForTile(s.Index, t)) continue;
                ApproveRepair(t, out _);
            }

            // 2. If an active AUTO outpost is running low on rations, request a routine supply convoy
            //    (only if no rations convoy is already en route and a donor has surplus).
            if (!s.IsHome && Colonists > 0)
            {
                int lowThreshold = Math.Max(14, Colonists * MainGameData.RationsPerColonistPerDay * 3);
                if (AvailableRations < lowThreshold && !HasIncomingSupplyConvoy(s.Index, MainGameSupplyKind.Rations))
                {
                    TryRequestSupplies(MainGameSupplyKind.Rations);
                }
            }
        }

        bool HasIncomingSupplyConvoy(int targetCamp, MainGameSupplyKind kind)
        {
            for (int i = 0; i < activeConvoys.Count; i++)
            {
                var cv = activeConvoys[i];
                if (cv != null && cv.ToCamp == targetCamp && cv.Kind == kind) return true;
            }
            return false;
        }

        void TickBackgroundAutoCampHour(MainGamePlanetSector s)
        {
            // 1. Routine continuous-time repairs in the background camp snapshot (when crewed and not stalled/flooded).
            if (s.Crew != null && s.Crew.Count > 0 && !s.Stalled && s.FloodShifts <= 0 && !string.IsNullOrEmpty(s.SnapshotJson))
            {
                var snap = ParseCamp(s);
                if (snap?.colony?.tiles != null)
                {
                    bool changed = false;
                    for (int t = 0; t < snap.colony.tiles.Count; t++)
                    {
                        var ts = snap.colony.tiles[t];
                        if (ts == null || ts.building == 0) continue;

                        bool routineBroken = ts.broken && ts.repairLeft > 0 && ts.brokenBy != (int)MainGameHazard.Flood
                            && (ts.repairApproved || ts.breakdownDecided);
                        bool routineBypass = ts.bypassed && !ts.broken;
                        bool routineScram = ts.scramLeft > 0 && IsReactor((MainGameBuildingId)ts.building)
                            && (ts.repairApproved || ts.breakdownDecided);

                        if (routineBroken)
                        {
                            ts.repairApproved = true;
                            ts.repairLeft = Math.Max(0, ts.repairLeft - 1);
                            if (ts.repairLeft == 0)
                            {
                                ts.broken = false;
                                ts.bypassed = false;
                                ts.repairApproved = false;
                                ts.breakdownDecided = false;
                            }
                            changed = true;
                            break; // one routine repair crew-hour per camp per hour
                        }
                        if (routineBypass)
                        {
                            ts.repairApproved = true;
                            ts.repairLeft = Math.Max(0, ts.repairLeft - 1);
                            if (ts.repairLeft == 0)
                            {
                                ts.bypassed = false;
                                ts.repairApproved = false;
                                ts.breakdownDecided = false;
                            }
                            changed = true;
                            break;
                        }
                        if (routineScram)
                        {
                            ts.repairApproved = true;
                            ts.scramLeft = Math.Max(0, ts.scramLeft - 1);
                            if (ts.scramLeft == 0) ts.repairApproved = false;
                            changed = true;
                            break;
                        }
                    }
                    if (changed) s.SnapshotJson = JsonUtility.ToJson(snap);
                }
            }

            // 2. Routine ration resupply from active camp when this background AUTO camp gets low
            //    and the active camp has comfortable surplus (never starves the active camp).
            if (s.Crew != null && s.Crew.Count > 0)
            {
                int lowThreshold = Math.Max(14, s.Crew.Count * MainGameData.RationsPerColonistPerDay * 3);
                int donorBuffer = MainGamePlanetData.SupplyRunRations + Math.Max(28, Colonists * MainGameData.RationsPerColonistPerDay * 4);
                if (s.Rations < lowThreshold && AvailableRations >= donorBuffer && WhyCannotSendSupplies(s.Index).Length == 0)
                {
                    TrySendSupplies(s.Index);
                }
            }
        }

        // ── Global DO THIS Attention Routing ─────────────────────────────────

        static WarmingPlanStep FirstUndoneStep(List<WarmingPlanStep> steps)
        {
            if (steps == null) return null;
            for (int i = 0; i < steps.Count; i++)
                if (!steps[i].Done) return steps[i];
            return null;
        }

        WarmingPlanStep NextStepForSector(int sector)
        {
            if (sector == 0) return FirstUndoneStep(MainGameWarmingPlan.Build(this));
            var plan = BuildCampPlan(sector);
            return FirstUndoneStep(plan?.Steps);
        }

        /// <summary>
        /// Computes the single highest-priority next action across all 6 camps.
        /// Priority:
        ///   1. Active crisis on ANY founded camp (even AUTO camps)
        ///   2. Active camp's next checklist step (when active camp is NOT on AUTO)
        ///   3. Another founded non-AUTO camp's next checklist step (staggered PlanTabSectors order)
        ///   4. Deploying a ready Remote Warming Rig at a founded outpost
        ///   5. Founding the next staggered camp on Planet Map
        ///   6. Fallback milestone on a founded AUTO camp, or calm steady-state line
        /// </summary>
        public MainGameGlobalAction GetGlobalNextAction()
        {
            var result = new MainGameGlobalAction
            {
                HasAction = false,
                TargetSector = ActiveCampIndex,
                CampName = ActiveCamp != null ? ActiveCamp.Def.Name : "Landing Basin",
                ShortLabel = ""
            };

            if (!TerraformChapterActive || ContractCancelled) return result;

            // 1. Active crisis on ANY founded camp (open crisis window first, then queued crises, then stalled camp).
            if (openDecisionWindow != null && openDecisionWindow.IsCrisis && SectorOrNull(openDecisionWindow.siteIndex) != null)
            {
                int site = openDecisionWindow.siteIndex;
                string name = planetSectors[site].Def.Name;
                string label = CrisisShortLabel(openDecisionWindow.Kind);
                return new MainGameGlobalAction
                {
                    HasAction = true,
                    TargetSector = site,
                    CampName = name,
                    ShortLabel = $"CRISIS [{name}]: {label}",
                    IsCrisis = true
                };
            }

            for (int i = 0; i < PlanTabSectors.Length; i++)
            {
                int sec = PlanTabSectors[i];
                var s = SectorOrNull(sec);
                if (s == null || !s.Founded) continue;
                string crisis = GetSiteCrisisMarker(sec);
                if (!string.IsNullOrEmpty(crisis))
                {
                    return new MainGameGlobalAction
                    {
                        HasAction = true,
                        TargetSector = sec,
                        CampName = s.Def.Name,
                        ShortLabel = $"CRISIS [{s.Def.Name}]: {crisis}",
                        IsCrisis = true
                    };
                }
                if (s.Stalled && sec != ActiveCampIndex)
                {
                    return new MainGameGlobalAction
                    {
                        HasAction = true,
                        TargetSector = sec,
                        CampName = s.Def.Name,
                        ShortLabel = $"CRISIS [{s.Def.Name}]: Out of food — send rations",
                        IsCrisis = true,
                        OpenPlanetMap = true
                    };
                }
            }

            // 2. Active non-AUTO camp's next checklist step.
            if (!IsCampAutoMode(ActiveCampIndex))
            {
                var step = NextStepForSector(ActiveCampIndex);
                if (step != null)
                {
                    string name = ActiveCamp.Def.Name;
                    return new MainGameGlobalAction
                    {
                        HasAction = true,
                        TargetSector = ActiveCampIndex,
                        CampName = name,
                        ShortLabel = $"[{name}] {step.NextAction}",
                        OpenPlanPanel = true
                    };
                }
            }

            // 3. Another founded non-AUTO camp's next checklist step (in staggered rollout order).
            for (int i = 0; i < PlanTabSectors.Length; i++)
            {
                int sec = PlanTabSectors[i];
                if (sec == ActiveCampIndex) continue;
                var s = SectorOrNull(sec);
                if (s == null || !s.Founded || s.AutoMode) continue;
                var step = NextStepForSector(sec);
                if (step != null)
                {
                    return new MainGameGlobalAction
                    {
                        HasAction = true,
                        TargetSector = sec,
                        CampName = s.Def.Name,
                        ShortLabel = $"[{s.Def.Name}] {step.NextAction}",
                        OpenPlanPanel = true
                    };
                }
            }

            // 4. Ready to deploy a Remote Warming Rig at a founded outpost.
            for (int i = 0; i < PlanTabSectors.Length; i++)
            {
                int sec = PlanTabSectors[i];
                if (sec == 0) continue;
                var s = SectorOrNull(sec);
                if (s == null || !s.Founded) continue;
                if (RemoteRigState(sec) == 0 && WhyCannotDeployRemoteRig(sec).Length == 0)
                {
                    return new MainGameGlobalAction
                    {
                        HasAction = true,
                        TargetSector = sec,
                        CampName = s.Def.Name,
                        ShortLabel = $"[{s.Def.Name}] Deploy Remote Warming Rig ({RemoteRigCost} Mat)",
                        OpenPlanPanel = true
                    };
                }
            }

            // 5. Next staggered camp not yet founded -> Planet Map.
            for (int i = 0; i < PlanTabSectors.Length; i++)
            {
                int sec = PlanTabSectors[i];
                var s = SectorOrNull(sec);
                if (s == null || s.Founded) continue;
                string why = WhyCannotFoundCamp(sec);
                string suffix = why.Length == 0 ? "Ready to found on Planet Map" : $"Next outpost ({why})";
                return new MainGameGlobalAction
                {
                    HasAction = true,
                    TargetSector = sec,
                    CampName = s.Def.Name,
                    ShortLabel = $"[{s.Def.Name}] {suffix}",
                    OpenPlanetMap = true
                };
            }

            // 6. Fallback: next milestone on any founded camp (even if all are on AUTO).
            for (int i = 0; i < PlanTabSectors.Length; i++)
            {
                int sec = PlanTabSectors[i];
                var s = SectorOrNull(sec);
                if (s == null || !s.Founded) continue;
                var step = NextStepForSector(sec);
                if (step != null)
                {
                    return new MainGameGlobalAction
                    {
                        HasAction = true,
                        TargetSector = sec,
                        CampName = s.Def.Name,
                        ShortLabel = $"[{s.Def.Name} · AUTO] {step.NextAction}",
                        OpenPlanPanel = true
                    };
                }
            }

            return new MainGameGlobalAction
            {
                HasAction = true,
                TargetSector = ActiveCampIndex,
                CampName = ActiveCamp.Def.Name,
                ShortLabel = "All camp plans complete — watch terraforming meters."
            };
        }
    }
}
