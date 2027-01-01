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
    ///    - HGW-342 (Brian 2026-12-25): does ONLY the absolute minimum — emergency life-support stabilization
    ///      (an emergency ration convoy only when a camp is about to run out of food) so a background camp does not
    ///      starve the moment the player looks away. It never approves repairs, never links trade routes, and never
    ///      resolves crises, raids, unrest, or strategic decisions; those always wait for the player.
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
                note = $"{s.Def.Name}: AUTO ON — emergency food top-up only when the camp is about to run out; repairs, crises, raids & unrest wait for you.";
            }
            else
            {
                note = $"{s.Def.Name}: MANUAL — you are in direct control.";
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
                // HGW-342: the camp the player is viewing is under direct player control, even if AUTO is toggled on.
                if (i == ActiveCampIndex) continue;
                TickBackgroundAutoCampHour(s);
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
            // HGW-342: bare-minimum survival upkeep only. No repairs, no trade-route changes, no crisis handling.
            // Emergency ration convoy only when this camp has under ~1.5 days of food left (or is already stalled),
            // and only when the camp in view keeps a comfortable surplus (never starves the camp in view).
            if (s.Crew != null && s.Crew.Count > 0)
            {
                float foodDays = s.Rations / (float)Math.Max(1, s.Crew.Count * MainGameData.RationsPerColonistPerDay);
                int donorBuffer = MainGamePlanetData.SupplyRunRations + Math.Max(28, Colonists * MainGameData.RationsPerColonistPerDay * 4);
                if ((s.Stalled || foodDays < 1.5f) && AvailableRations >= donorBuffer
                    && !HasIncomingSupplyConvoy(s.Index, MainGameSupplyKind.Rations)
                    && WhyCannotSendSupplies(s.Index).Length == 0)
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
        /// <summary>HGW-407 pass 5: the live crisis the Age I Objective Box and guide share. Display only.</summary>
        public struct AgeOneCrisis
        {
            public string Line;
            public string CardKey;
            public string Button;
            public int RemoteSector;
            public bool Actionable;
        }

        public bool TryGetAgeOneCrisis(out AgeOneCrisis cr)
        {
            cr = new AgeOneCrisis { RemoteSector = -1 };
            if (!TerraformChapterActive || ContractCancelled || (CurrentEra != MarsEra.FrontierLanding && CriticalMission == null) || ActiveCampIndex != 0) return false;
            var ga = GetGlobalNextAction();
            if (!ga.HasAction || !ga.IsCrisis) return false;
            string label = ga.ShortLabel ?? "";
            int colon = label.IndexOf("]: ", StringComparison.Ordinal);
            string body = colon >= 0 ? label.Substring(colon + 3) : label;
            if (ga.TargetSector != ActiveCampIndex)
            {
                cr.Line = $"{ga.CampName}: {body}.";
                cr.RemoteSector = ga.TargetSector;
                cr.Button = ga.OpenPlanetMap ? "Open Globe" : $"Go to {ga.CampName}";
                cr.Actionable = true;
                return true;
            }
            string marker = GetSiteCrisisMarker(ActiveCampIndex);
            if (!string.IsNullOrEmpty(marker) && !marker.StartsWith("sickness", StringComparison.Ordinal))
            {
                cr.Line = "Crisis: " + marker + ".";
                return true;
            }
            int sick = CountState(ColonistState.Sick);
            if (sick > 0)
            {
                string who = sick == 1 ? "1 colonist is sick" : $"{sick} colonists are sick";
                if (CanStartOutbreakAt(ActiveCampIndex))
                {
                    cr.Line = $"{who}. Play Outbreak Protocol to treat them.";
                    cr.CardKey = "Outbreak Protocol";
                    cr.Button = "Play Outbreak Protocol";
                    cr.Actionable = true;
                }
                else if (OutbreakTreatmentActiveAt(ActiveCampIndex))
                    cr.Line = $"Treating {sick} sick colonist{(sick == 1 ? "" : "s")} ({SpanText(OutbreakTreatmentHoursLeft(ActiveCampIndex))} left).";
                else if (OutbreakCooldownHoursLeft(ActiveCampIndex) > 0f)
                    cr.Line = $"{who}. Outbreak Protocol is ready again in {SpanText(OutbreakCooldownHoursLeft(ActiveCampIndex))}.";
                else cr.Line = $"{who} and recovering.";
                return true;
            }
            int wasteNeed = Roster.Count * MainGameData.WastePerColonistPerDay;
            bool waste = body.StartsWith("Waste", StringComparison.Ordinal);
            if (waste)
            {
                var st = BuildPresence(MainGameBuildingId.WasteRecycler);
                if (st == MainGameBuildPresence.Missing && PlacementCost(MainGameBuildingId.WasteRecycler) <= GetStock(MainGameResourceId.Minerals))
                {
                    cr.Line = "Waste is piling up. Build a Waste Recycler.";
                    cr.CardKey = "Waste Recycler";
                    cr.Button = "Build Waste Recycler";
                    cr.Actionable = true;
                    return true;
                }
                cr.Line = "Waste is piling up: " + WasteFix();
                return true;
            }
            if (Satisfaction < 70)
            {
                if (WasteCapacityPerDay < wasteNeed && NeedsAnotherWasteRecycler()
                    && PlacementCost(MainGameBuildingId.WasteRecycler) <= GetStock(MainGameResourceId.Minerals))
                {
                    cr.Line = $"Satisfaction is low ({Satisfaction}%). Build a Waste Recycler.";
                    cr.CardKey = "Waste Recycler"; cr.Button = "Build Waste Recycler"; cr.Actionable = true;
                }
                else if (TotalBeds() < Roster.Count && BedsReadyOrComing() < Roster.Count
                    && PlacementCost(MainGameBuildingId.Habitat) <= GetStock(MainGameResourceId.Minerals))
                {
                    cr.Line = $"Satisfaction is low ({Satisfaction}%). Build a Habitat Dome for more beds.";
                    cr.CardKey = "Modular Habitat Dome"; cr.Button = "Build Habitat Dome"; cr.Actionable = true;
                }
                else if (AgeEventsOn && DistrictCrowdingLevel > 0)
                    cr.Line = $"Satisfaction is low ({Satisfaction}%): open a district or keep advancing.";
                else cr.Line = $"Satisfaction is low ({Satisfaction}%): {body.Substring(body.IndexOf('—') + 1).Trim().TrimEnd('.')}.";
                return true;
            }
            cr.Line = "Crisis: " + body.TrimEnd('.') + ".";
            return true;
        }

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

            // 1b. Active camp life-support / sanitation / health / satisfaction crises so the player always sees
            // WHY vitals or satisfaction are dropping and WHAT to build/play to recover.
            if (ActiveCamp != null)
            {
                string cname = ActiveCamp.Def.Name;
                int sickNow = 0;
                for (int i = 0; i < Roster.Count; i++)
                    if (Roster[i].State == ColonistState.Sick) sickNow++;

                int wasteNeed = Roster.Count * MainGameData.WastePerColonistPerDay;
                bool wasteTrouble = WasteBacklog >= (MainGameData.WasteStorage / 2)
                    || (WasteCapacityPerDay < wasteNeed && WasteBacklog > 0);

                if (sickNow > 0)
                {
                    bool radSick = !wasteTrouble && IsRadiationDrivenSickness();
                    string fix = wasteTrouble
                        ? "play Outbreak Protocol and " + WasteFix()
                        : radSick
                            ? "Radiation sickness — bury shelters under regolith & play Outbreak Protocol"
                            : "play Outbreak Protocol and keep power, beds & waste covered";
                    // HGW-407 pass 5: don't ask for a treatment that is already running or cooling down.
                    if (!CanStartOutbreakAt(ActiveCampIndex))
                        fix = OutbreakTreatmentActiveAt(ActiveCampIndex)
                            ? $"Outbreak Protocol is treating them ({SpanText(OutbreakTreatmentHoursLeft(ActiveCampIndex))} left)"
                            : OutbreakCooldownHoursLeft(ActiveCampIndex) > 0f
                                ? $"recovering; Outbreak Protocol ready in {SpanText(OutbreakCooldownHoursLeft(ActiveCampIndex))}"
                                : "recovering";
                    return new MainGameGlobalAction
                    {
                        HasAction = true,
                        TargetSector = ActiveCampIndex,
                        CampName = cname,
                        ShortLabel = $"CRISIS [{cname}]: {sickNow} colonist(s) sick — {fix}",
                        IsCrisis = true
                    };
                }

                // HGW-407 pass 2: a recycler that is built or coming and will cover the crew lets early Age I move on.
                if (wasteTrouble && IsBuiltOrBuilding(MainGameBuildingId.WasteRecycler)
                    && !string.IsNullOrEmpty(MainGameGuidance.AgeOneLead(this))
                    && (IsUnderConstruction(MainGameBuildingId.WasteRecycler) || WasteCapacityPerDay >= wasteNeed))
                    wasteTrouble = false;
                if (wasteTrouble)
                {
                    return new MainGameGlobalAction
                    {
                        HasAction = true,
                        TargetSector = ActiveCampIndex,
                        CampName = cname,
                        ShortLabel = $"CRISIS [{cname}]: Waste piling up ({WasteBacklog}/{MainGameData.WasteStorage}) — {WasteFix()}",
                        IsCrisis = true
                    };
                }

                if (Satisfaction < 70)
                {
                    string cause = WasteCapacityPerDay < wasteNeed
                        ? WasteFix()
                        : TotalBeds() < Roster.Count
                            ? $"build Habitat Domes (beds {TotalBeds()}/{Roster.Count})"
                            : "keep power, food, oxygen & waste balanced";
                    return new MainGameGlobalAction
                    {
                        HasAction = true,
                        TargetSector = ActiveCampIndex,
                        CampName = cname,
                        ShortLabel = $"CRISIS [{cname}]: Satisfaction low ({Satisfaction}%) — {cause}",
                        IsCrisis = true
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
