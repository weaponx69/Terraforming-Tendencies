using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>HGW-409 stage 6: a fixed budget of non-critical events per Age, spread across the Age.</summary>
    public static class MainGameAgeEventData
    {
        public const int Trouble = 0, Outpost = 1, Opportunity = 2;

        /// <summary>Share of an Age's allotted time over which its events are spread at the latest.</summary>
        public const double PaceOfDeadline = 2.0 / 3.0;

        /// <summary>The non-critical events one Age may open, in order.</summary>
        public static readonly int[] Slots = { Opportunity, Trouble, Opportunity, Outpost, Opportunity, Trouble, Opportunity, Outpost, Opportunity };

        public const int RivalContestsPerAge = 1;
        public const int RebellionsPerAge = 1;

        /// <summary>Share of the Age's pace that a non-critical event stays open.</summary>
        public const double ExpiryShare = 0.05;
        public const double OpportunityShare = 0.08;

        /// <summary>Share of the Age's pace a Helios claim takes to go from 0 to 100%.</summary>
        public const double RivalClaimShare = 0.45;

        public static string Span(float days)
        {
            if (days >= 365f * 1.5f) return $"{Math.Ceiling(days / 365.0):N0} years";
            if (days >= 365f) return "1 year";
            int d = Math.Max(0, (int)Math.Ceiling(days));
            return d == 1 ? "1 day" : $"{d} days";
        }

        public static string Short(float days)
        {
            if (days >= 365f) return $"{Math.Ceiling(days / 365.0):N0}y";
            return $"{Math.Max(0, (int)Math.Ceiling(days))}d";
        }
    }

    public sealed partial class MainGameColony
    {
        static bool AgeEventsOn => MainGameRealisticPlanetData.Enabled;

        public double AgeStartYear
        {
            get
            {
                var s = realisticPlanet.S;
                return s.ageClockStarted && s.ageIndex == (int)CurrentEra ? s.ageStartYear : CurrentYearExact;
            }
        }

        public double AgePaceYears => RealisticAgeLength * MainGameAgeEventData.PaceOfDeadline;

        static double Share(double v, double from, double to) => to <= from ? 0 : Math.Clamp((v - from) / (to - from), 0.0, 1.0);

        /// <summary>How far the planet has come toward the end of the current Age.</summary>
        public double AgeGateProgress
        {
            get
            {
                var p = realisticPlanet;
                var s = p.S;
                switch (CurrentEra)
                {
                    case MarsEra.FrontierLanding: return Share(s.temperature, MainGameRealisticPlanetData.BaseTemperature, MainGameRealisticPlanetData.AgeOneTemperature);
                    case MarsEra.IndustrialOutposts:
                        return 0.5 * Share(s.microbes, 0.0, MainGameRealisticPlanetData.AgeTwoMicrobes)
                            + 0.4 * Share(s.diatoms, 0.0, MainGameRealisticPlanetData.AgeTwoDiatoms)
                            + (PolarReleaseRunning ? 0.1 : 0.0);
                    case MarsEra.AtmosphericDawn:
                        return 0.7 * Share(s.o2, 0.0, MainGameRealisticPlanetData.LichenMinO2)
                            + 0.1 * Share(s.soil, 0.0, MainGameRealisticPlanetData.AgeThreeSoil)
                            + 0.2 * Share(s.lichen, 0.0, MainGameRealisticPlanetData.AgeThreeLichen);
                    case MarsEra.GreenFrontier:
                        return 0.8 * Share(s.o2, MainGameRealisticPlanetData.LichenMinO2, MainGameRealisticPlanetData.AgeFourO2)
                            + 0.2 * Share(s.plants, 0.0, MainGameRealisticPlanetData.AgeFourPlants);
                    default: return Share(s.o2, MainGameRealisticPlanetData.AgeFourO2, MainGameRealisticPlanetData.WinO2);
                }
            }
        }

        /// <summary>Progress through the current Age: toward its gate, or through its allotted time if that is further along.</summary>
        public double AgeProgress => Math.Max(AgeGateProgress, Math.Max(0.0, (CurrentYearExact - AgeStartYear) / AgePaceYears));

        double AgeYearAt(double share) => AgeStartYear + share * AgePaceYears;

        /// <summary>True once the given Age is this far along, or a later Age has begun.</summary>
        bool AgeReached(MarsEra era, double share) => CurrentEra > era || (CurrentEra == era && AgeProgress >= share);

        public int AgeEventsUsed => cardFlow.ageEventEra == (int)CurrentEra + 1 ? cardFlow.ageEventsUsed : 0;

        void EnsureAgeEventBudget()
        {
            if (cardFlow.ageEventEra == (int)CurrentEra + 1) return;
            cardFlow.ageEventEra = (int)CurrentEra + 1;
            cardFlow.ageEventsUsed = 0;
            cardFlow.ageRivalUsed = 0;
            cardFlow.ageRivalSector = 0;
            cardFlow.ageRebellions = 0;
            cardFlow.ageCrowdWarned = false;
            cardFlow.ageBurialShown = false;
            cardFlow.ageEventsAnnounced = new List<string>();
            cardFlow.ageEventNextYear = Math.Max(AgeStartYear, CurrentYearExact) + 45.0 / 365.0;
            cardFlow.ageEventNextShare = 0;
            cardFlow.nextNarrativeMissionYear = 0;
            ResetQuietAge();
        }

        public float AgeEventExpiryDays(float atLeast, double share = MainGameAgeEventData.ExpiryShare) =>
            AgeEventsOn ? Mathf.Max(atLeast, (float)(AgePaceYears * share * 365.0)) : atLeast;

        bool AnyBudgetEventOpen()
        {
            if (QuietOpen) return true;
            foreach (var p in siteAgeProblems) if (!p.resolved && !p.pending) return true;
            return HasWindowOfKindAnywhere(MainGameEventCardKind.OutpostRaid) || HasWindowOfKindAnywhere(MainGameEventCardKind.OutpostUnrest)
                || HasWindowOfKindAnywhere(MainGameEventCardKind.OutpostHazard);
        }

        bool AgeEventBudgetOpen =>
            AgeEventsOn && TerraformChapterActive && !ContractCancelled && !LivingPlanetWon
            && cardFlow.ageEventEra == (int)CurrentEra + 1 && cardFlow.ageEventsUsed < MainGameAgeEventData.Slots.Length
            && CriticalYearsLeft > SideMissionCutoff;

        /// <summary>Counts down Camp Trouble and opens the next budgeted event when its time comes.</summary>
        void AdvanceAgeEvents(float days)
        {
            if (!TerraformChapterActive || ContractCancelled || days <= 0f) return;
            EnsureAgeEventBudget();
            AdvanceQuietSides(days);
            AdvanceNarrativeMissions(days);
            siteAgeProblems.RemoveAll(p => p.pending && !p.resolved);
            foreach (var p in siteAgeProblems)
            {
                if (p.resolved || p.pending) continue;
                if (!p.deadlineSet) ArmSiteTroubleDeadline(p);
                p.remainingDays = Mathf.Max(0f, p.remainingDays - days);
                if (p.remainingDays <= 0f) { RaiseSiteTroubleEvent(3, p); MissSiteTrouble(p); }
            }
            if (longStepSampling || !AgeEventBudgetOpen || CurrentYearExact < cardFlow.ageEventNextYear || AgeProgress < cardFlow.ageEventNextShare) return;
            if (AnyBudgetEventOpen() || AnyCampCrisisPending(out _) || HasWindowOfKindAnywhere(MainGameEventCardKind.RivalContest))
            {
                cardFlow.ageEventNextYear = CurrentYearExact + Math.Max(1.0 / 365.0, AgePaceYears * 0.01);
                return;
            }
            int slot = cardFlow.ageEventsUsed;
            int kind = MainGameAgeEventData.Slots[slot];
            bool opened = TryOpenQuietSide(slot) || kind switch
            {
                MainGameAgeEventData.Outpost => OpenBudgetOutpostCrisis(slot),
                MainGameAgeEventData.Opportunity => OpenBudgetOpportunity(slot),
                _ => OpenBudgetTrouble(slot)
            };
            if (!opened && kind != MainGameAgeEventData.Trouble) OpenBudgetTrouble(slot);
            cardFlow.ageEventsUsed++;
            double gap = 0.9 / MainGameAgeEventData.Slots.Length;
            cardFlow.ageEventNextShare = Math.Max(gap * cardFlow.ageEventsUsed, AgeProgress + gap * 0.5);
            cardFlow.ageEventNextYear = CurrentYearExact + 1.0 / 365.0;
        }

        int BudgetSite(int slot, bool inhabited)
        {
            var sites = new List<int>();
            for (int i = 0; i < planetSectors.Count && i < MainGamePlanetData.Sectors.Length; i++)
                if (planetSectors[i].Founded && (!inhabited || IsSiteInhabited(i))) sites.Add(i);
            if (sites.Count == 0) return -1;
            return sites[(slot + (int)CurrentEra) % sites.Count];
        }

        bool OpenBudgetTrouble(int slot)
        {
            int site = NamedTroubleSite(slot);
            if (site < 0) site = BudgetSite(slot, false);
            if (site < 0) return false;
            int era = Mathf.Clamp((int)CurrentEra, 0, 4);
            var p = new MainGameSiteAgeProblemSave
            {
                siteIndex = site, age = era, problemId = SiteAgeProblemGroup(site) * 5 + era,
                wave = SiteTroubleWaveCount(site), pending = true
            };
            siteAgeProblems.Add(p);
            PopSiteTrouble(p);
            RaiseSiteTroubleEvent(1, p);
            return true;
        }

        bool OpenBudgetOutpostCrisis(int slot)
        {
            int best = -1;
            var kind = MainGameEventCardKind.OutpostHazard;
            int start = BudgetSite(slot, true);
            if (start < 0) return false;
            // Age II: Labor Unrest at an outpost.
            if (CurrentEra == MarsEra.IndustrialOutposts && slot == 2)
                for (int i = 1; i < planetSectors.Count; i++)
                    if (planetSectors[i].Founded && IsSiteInhabited(i) && !SiteHasAnyCrisisWindow(i))
                    {
                        OutpostState(i).checks++;
                        RaiseOutpostCrisis(i, MainGameEventCardKind.OutpostUnrest);
                        return true;
                    }
            for (int k = 0; k < planetSectors.Count; k++)
            {
                int i = (start + k) % planetSectors.Count;
                if (!planetSectors[i].Founded || !IsSiteInhabited(i) || SiteHasAnyCrisisWindow(i)) continue;
                if (OutpostUnrestCondition(i)) { best = i; kind = MainGameEventCardKind.OutpostUnrest; break; }
                if (RivalPressureOnCamp(i)) { best = i; kind = MainGameEventCardKind.OutpostRaid; break; }
                if (best < 0 || OutpostHazardCondition(i)) { best = i; kind = MainGameEventCardKind.OutpostHazard; }
            }
            if (best < 0) return false;
            OutpostState(best).checks++;
            RaiseOutpostCrisis(best, kind);
            return true;
        }

        MainGameGeoscapeEvent opportunityAlert;
        string opportunityAlertId;
        public string OpportunityAlertId => opportunityAlertId;

        bool TakeOpportunityAlert(out MainGameGeoscapeEvent evt)
        {
            evt = opportunityAlert;
            opportunityAlert = default;
            if (!evt.HasEvent) return false;
            var a = FindGlobeAnomaly(opportunityAlertId);
            if (a == null || a.expired || a.completed) { evt = default; return false; }
            return true;
        }

        bool OpenBudgetOpportunity(int slot)
        {
            if (TryOpenAgeExpeditionPin(slot)) return true;
            int activeTimedCount = 0;
            foreach (var a in globeAnomalies)
                if (a != null && a.isTimedOpportunity && !a.completed && !a.expired) activeTimedCount++;
            if (activeTimedCount >= 4) return false;
            globeAnomalies.RemoveAll(a => a != null && a.isTimedOpportunity && a.expired);
            int n = TimedOpportunityPool.Length;
            int pick = (slot + (int)CurrentEra) % n;
            if (TimedOpportunityPool[pick].key == "opp_salvage" && CurrentEra == MarsEra.FrontierLanding) pick = (pick + 1) % n;
            var o = TimedOpportunityPool[pick];
            string id = $"{o.key}_a{(int)CurrentEra}_{slot}";
            if (FindGlobeAnomaly(id) != null) return false;
            int sec = o.sector < planetSectors.Count && planetSectors[o.sector].Founded ? o.sector : 0;
            float life = AgeEventExpiryDays(o.expireDays, MainGameAgeEventData.OpportunityShare);
            globeAnomalies.Add(new MainGameGlobeAnomalySave
            {
                id = id, sectorIndex = sec, type = (int)o.type, name = o.name, latDeg = o.lat, lonDeg = o.lon,
                scanDaysTotal = o.scanDays, isTimedOpportunity = true, expiresDaysRemaining = life, rewardSummary = o.reward
            });
            opportunityAlertId = id;
            opportunityAlert = new MainGameGeoscapeEvent
            {
                Kind = MainGameGeoscapeEventKind.Milestone, Header = "OPPORTUNITY", Title = o.name,
                Detail = $"{o.reward}. Scan the ! pin within {MainGameAgeEventData.Span(life)} or it is lost.",
                SectorIndex = -1, ActionLabel = "View Opportunity"
            };
            Note($"{o.name} is open on the Globe for {MainGameAgeEventData.Span(life)} ({o.reward}).");
            return true;
        }

        // ── Cards that stop time once and then may run out ──

        static bool IsExpiringAgeEvent(MainGameEventCardKind k) =>
            AgeEventsOn && (IsOutpostCrisis(k) || k == MainGameEventCardKind.RivalContest || IsQuietKind(k));

        static string AgeEventKey(MainGameDecisionWindowEntry e) => $"{e.kind}:{e.siteIndex}:{e.createdWeek}:{e.tileIndex}";

        bool AgeEventAlreadyAnnounced(MainGameDecisionWindowEntry e) =>
            IsExpiringAgeEvent(e.Kind) && e.hasDeadline && ((IsQuietKind(e.Kind) && cardFlow.quietAnnounced) || (cardFlow.ageEventsAnnounced != null && cardFlow.ageEventsAnnounced.Contains(AgeEventKey(e))));

        /// <summary>Turns the stop for an expiring event into a one-time stop the player may pass.</summary>
        void AnnounceAgeEvent(ref MainGameGeoscapeEvent evt)
        {
            if (openDecisionWindow != null && openDecisionWindow.Kind == MainGameEventCardKind.NarrativeMission)
            {
                var nmDef = MainGameNarrativeMissionData.StoryById(!string.IsNullOrEmpty(openDecisionWindow.narrativeMissionId) ? openDecisionWindow.narrativeMissionId : ActiveNarrativeMissionId);
                evt.Kind = MainGameGeoscapeEventKind.Milestone;
                evt.Header = nmDef != null && nmDef.Kind == MainGameNarrativeMissionKind.PoliticalCard ? "POLITICAL CARD" : "NARRATIVE MISSION";
                evt.Title = nmDef != null ? nmDef.Title : "Colony Mission";
                evt.Detail = "A colony story beat awaits your decision.";
                evt.SectorIndex = openDecisionWindow.siteIndex;
                evt.ActionLabel = "Open Mission";
                return;
            }
            if (!AgeEventsOn) return;
            MainGameDecisionWindowEntry hit = null;
            void Check(MainGameDecisionWindowEntry e)
            {
                if (hit == null && e != null && IsExpiringAgeEvent(e.Kind) && e.hasDeadline && !AgeEventAlreadyAnnounced(e)) hit = e;
            }
            Check(openDecisionWindow);
            foreach (var kv in siteEventQueues) foreach (var e in kv.Value) Check(e);
            if (hit == null || evt.Title != CrisisStopReason(hit)) return;
            (cardFlow.ageEventsAnnounced ??= new List<string>()).Add(AgeEventKey(hit));
            string left = MainGameAgeEventData.Span(hit.deadlineHoursLeft / 24f);
            if (IsQuietKind(hit.Kind) && QuietSideCard(out string helps, out string reward, out string expiry))
            {
                cardFlow.quietAnnounced = true;
                bool thaw = hit.Kind == MainGameEventCardKind.RoundEvent && cardFlow.quietId == (int)MainGameRoundEventId.ThawFoundations;
                evt.Kind = MainGameGeoscapeEventKind.Milestone;
                evt.Header = "SIDE MISSION";
                evt.Title = $"{QuietSideTitle()} at {SiteDisplayName(hit.siteIndex)}";
                evt.Detail = $"{helps} {(thaw ? "Pile the camp's foundations" : "Reward: " + reward)}. Answer within {left}, or {expiry}.";
                evt.SectorIndex = hit.siteIndex;
                evt.ActionLabel = hit.siteIndex == ActiveCampIndex ? "Return to Camp" : "Drop into " + SiteDisplayName(hit.siteIndex);
                return;
            }
            evt.Header = hit.Kind == MainGameEventCardKind.RivalContest ? "RIVAL CONTEST" : "OUTPOST CRISIS";
            evt.Detail = hit.Kind == MainGameEventCardKind.RivalContest
                ? $"Contest it within {left}. If time runs out, the Helios claim stands."
                : $"Answer within {left}. If time runs out, {OutpostExpiryCost(hit.Kind)}.";
            if (hit.Kind == MainGameEventCardKind.RivalContest) evt.Title = $"Helios claim on {hit.siteName}";
            evt.SectorIndex = hit.siteIndex;
            evt.ActionLabel = hit.siteIndex == ActiveCampIndex ? "Return to Camp" : "Drop into " + SiteDisplayName(hit.siteIndex);
        }

        static string OutpostExpiryCost(MainGameEventCardKind k) => k switch
        {
            MainGameEventCardKind.OutpostUnrest => "the camp loses 8 Satisfaction",
            _ => "the camp loses 5 Satisfaction and pays for emergency repairs"
        };

        void ToastAgeEventExpired(MainGameDecisionWindowEntry e, string detail)
        {
            if (!AgeEventsOn) return;
            cardFlow.ageEventsAnnounced?.Remove(AgeEventKey(e));
            QueueGeoscapeToast(new MainGameGeoscapeEvent
            {
                Kind = MainGameGeoscapeEventKind.CampCrisis, Header = "EXPIRED", Title = detail, Detail = detail,
                SectorIndex = e.siteIndex, ActionLabel = "Continue"
            });
        }

        /// <summary>The open expiring event closest to its end, for the Objective Box.</summary>
        public string ExpiringAgeEventLine()
        {
            if (!AgeEventsOn) return "";
            string best = "";
            float bestDays = float.MaxValue;
            float near = AgeEventExpiryDays(0f) * 0.3f;
            foreach (var p in siteAgeProblems)
            {
                if (p.resolved || p.pending || p.remainingDays > Math.Max(15f, p.totalDays * 0.3f) || p.remainingDays >= bestDays) continue;
                bestDays = p.remainingDays;
                best = $"SIDE: {SiteAgeProblemTitle(p.problemId)} at {SiteDisplayName(p.siteIndex)} · {MainGameAgeEventData.Short(p.remainingDays)} left";
            }
            void Check(MainGameDecisionWindowEntry e)
            {
                if (e == null || !IsExpiringAgeEvent(e.Kind) || !e.hasDeadline) return;
                float d = e.deadlineHoursLeft / 24f;
                if (d > near || d >= bestDays) return;
                bestDays = d;
                best = $"SIDE: {CrisisStopReason(e)} · {MainGameAgeEventData.Short(d)} left";
            }
            Check(openDecisionWindow);
            foreach (var kv in siteEventQueues) foreach (var e in kv.Value) Check(e);
            if (string.IsNullOrEmpty(best)) best = ActiveExpeditionMissionLine();
            return best;
        }

        // ── Story ──

        MainGameStoryEventId PickAgeStoryEvent()
        {
            if (SovereigntyStage == 0 && AgeReached(MarsEra.FrontierLanding, 0.4))
                return MainGameStoryEventId.SovereigntyCharter;
            if (BiosphereStage == 0 && AgeReached(MarsEra.IndustrialOutposts, 0.15))
                return MainGameStoryEventId.BiosphereDoctrine;
            if (HeliosStage == 0 && RivalIntroShown && AgeReached(MarsEra.IndustrialOutposts, 0.4))
                return MainGameStoryEventId.HeliosQuestion;
            if (SovereigntyStage == 1 && AgeReached(MarsEra.IndustrialOutposts, 0.7) && PlanetaryPopulation >= 500)
                return ActiveSovereigntyBranch switch
                {
                    SovereigntyBranch.EarthProtectorate => MainGameStoryEventId.SovereigntyProtectorateTariff,
                    SovereigntyBranch.FreeMartianRepublic => MainGameStoryEventId.SovereigntyRepublicConstitution,
                    SovereigntyBranch.FrontierConfederation => MainGameStoryEventId.SovereigntyConfederationCompact,
                    _ => MainGameStoryEventId.None
                };
            if (BiosphereStage == 1 && ((CurrentEra == MarsEra.AtmosphericDawn && HasOutdoorPlants) || AgeReached(MarsEra.GreenFrontier, 0.2)))
                return ActiveBiosphereBranch switch
                {
                    BiosphereBranch.WildGreenMars => MainGameStoryEventId.BiosphereWildForest,
                    BiosphereBranch.IndustrialTitan => MainGameStoryEventId.BiosphereTitanSummit,
                    BiosphereBranch.DomeAndGarden => MainGameStoryEventId.BiosphereGardenNetwork,
                    _ => MainGameStoryEventId.None
                };
            if (HeliosStage == 1 && (ActiveHeliosBranch == HeliosBranch.DefiantContainment ? AgeReached(MarsEra.LivingWorld, 0.15) : AgeReached(MarsEra.GreenFrontier, 0.6)))
                return ActiveHeliosBranch switch
                {
                    HeliosBranch.DefiantContainment => MainGameStoryEventId.HeliosLastEnclaves,
                    HeliosBranch.PragmaticDetente => MainGameStoryEventId.HeliosMergerVote,
                    _ => MainGameStoryEventId.None
                };
            return MainGameStoryEventId.None;
        }

        /// <summary>Calendar year of the next story beat in this Age, or -1.</summary>
        double NextAgeStoryYear()
        {
            double best = -1;
            void At(bool open, MarsEra era, double share)
            {
                if (!open || CurrentEra != era) return;
                double y = AgeYearAt(share);
                if (y > CurrentYearExact && (best < 0 || y < best)) best = y;
            }
            At(SovereigntyStage == 0, MarsEra.FrontierLanding, 0.4);
            At(BiosphereStage == 0, MarsEra.IndustrialOutposts, 0.15);
            At(HeliosStage == 0, MarsEra.IndustrialOutposts, 0.4);
            At(SovereigntyStage == 1, MarsEra.IndustrialOutposts, 0.7);
            At(BiosphereStage == 1, MarsEra.GreenFrontier, 0.2);
            if (ActiveHeliosBranch == HeliosBranch.DefiantContainment) At(HeliosStage == 1, MarsEra.LivingWorld, 0.15);
            else At(HeliosStage == 1, MarsEra.GreenFrontier, 0.6);
            return best;
        }

        // ── Rival ──

        /// <summary>The one sector Helios is pushing right now.</summary>
        int RivalPushSector()
        {
            int held = cardFlow.ageEventEra == (int)CurrentEra + 1 ? cardFlow.ageRivalSector : 0;
            if (held > 0 && held < planetSectors.Count && !planetSectors[held].Founded && planetSectors[held].TravelShiftsLeft <= 0)
                return rivalClaimProgress[held] < 100f ? held : -1;
            int best = -1;
            float score = float.MinValue;
            for (int i = 1; i < planetSectors.Count && i < rivalClaimProgress.Length; i++)
            {
                var s = planetSectors[i];
                if (s.Founded || s.TravelShiftsLeft > 0 || rivalClaimProgress[i] >= 100f) continue;
                float sc = rivalClaimProgress[i] + (SectorBordersFounded(i) ? 20f : 0f);
                if (sc > score) { score = sc; best = i; }
            }
            return best;
        }

        float AgeRivalClaimRate(int sector)
        {
            float full = (float)(100.0 / (AgePaceYears * MainGameAgeEventData.RivalClaimShare));
            if (sector < 0) return full;
            return sector == RivalPushSector() ? full : 0f;
        }

        bool TakeRivalContestBudget()
        {
            EnsureAgeEventBudget();
            if (cardFlow.ageRivalUsed >= MainGameAgeEventData.RivalContestsPerAge || CriticalYearsLeft <= SideMissionCutoff) return false;
            cardFlow.ageRivalUsed++;
            return true;
        }

        // ── Rebellion ──

        bool AgeRebellionAllowed()
        {
            EnsureAgeEventBudget();
            return cardFlow.ageRebellions < MainGameAgeEventData.RebellionsPerAge && AgeProgress >= 0.4 && CriticalYearsLeft > SideMissionCutoff;
        }

        // ── Overcrowding ──

        bool AgeCrowdPauseDue => DistrictExpansionUnlocked && DistrictCrowdingLevel > 0 && !cardFlow.ageCrowdWarned;

        /// <summary>After the Age's one warning, the colony's own builders add housing during long steps.</summary>
        bool AutoHouseDuringLongStep(List<string> log)
        {
            if (!longStepping || !cardFlow.ageCrowdWarned) return false;
            var s = ActiveDistrictSector();
            if (s == null) return false;
            int need = DistrictsNeededFor(DistrictPopulationHere);
            int added = 0, spent = 0;
            while (s.OpenedDistricts < need && s.OpenedDistricts < MaxOpenableDistricts)
            {
                int cost = DistrictOpenCost;
                if (GetStock(MainGameResourceId.Minerals) < cost) break;
                TrySpendStock(MainGameResourceId.Minerals, cost);
                s.OpenedDistricts++;
                s.CivicDistricts = Math.Max(s.CivicDistricts, s.OpenedDistricts);
                added++; spent += cost;
            }
            if (added > 0)
            {
                string note = $"Year {Year:N0}: colony builders opened {added} new district{(added == 1 ? "" : "s")} for {spent} Materials.";
                log?.Add(note);
                Note(note);
                if (Application.isPlaying) MainGameOrganicDistrictVisuals.RebuildNow();
            }
            return DistrictCrowdingLevel <= 0;
        }
    }
}
