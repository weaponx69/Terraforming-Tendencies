using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>HGW-342: per founded camp outpost-crisis schedule (saved; older saves start with clean defaults).</summary>
    [Serializable]
    public class MainGameOutpostCrisisSave
    {
        public int siteIndex;
        public float checkHoursLeft;
        public float raidCooldownHours;
        public float unrestCooldownHours;
        public float hazardCooldownHours;
        /// <summary>Perimeter readiness 0-3 built by reinforcing against rival raids.</summary>
        public int defense;
        public int checks;
    }

    /// <summary>
    /// HGW-342 — Remote outpost crises and emergencies.
    /// Every founded, crewed camp (Landing Basin and every outpost, in view or not) can face its own
    /// rival raid / perimeter sabotage, dissatisfaction / labor unrest, and life-support / dust equipment emergency.
    /// Each raises a Frostpunk-style situation card tagged with the affected settlement, with real trade-offs
    /// applied to THAT camp, plus Jump to Camp. AUTO mode never resolves these; only the player does.
    /// Runs on continuous real-time hours and during multi-year Time Skips (which stop early when one triggers).
    /// </summary>
    public sealed partial class MainGameColony
    {
        readonly Dictionary<int, MainGameOutpostCrisisSave> outpostCrisis = new();

        const float OutpostCheckIntervalHours = 60f * 24f;   // each camp is reviewed every 60 colony days
        const float OutpostCrisisCooldownHours = 120f * 24f; // same crisis kind at the same camp at most every 120 days
        const float OutpostCrisisDeadlineHours = 5f * 24f;   // 5 colony days to answer
        const int RaidMaterialsCost = 6;
        const int RaidPatrolMaterialsCost = 3;
        const int UnrestFoodCost = 6;
        const int UnrestCompromiseMaterialsCost = 3;
        const int HazardRepairMaterialsCost = 5;

        public static bool IsOutpostCrisis(MainGameEventCardKind k) =>
            k == MainGameEventCardKind.OutpostRaid || k == MainGameEventCardKind.OutpostUnrest || k == MainGameEventCardKind.OutpostHazard;

        public static string OutpostCrisisTitle(MainGameEventCardKind k) => k switch
        {
            MainGameEventCardKind.OutpostRaid => "Rival Sabotage Attempt",
            MainGameEventCardKind.OutpostUnrest => "Labor Unrest",
            MainGameEventCardKind.OutpostHazard => "Life-Support Equipment Emergency",
            _ => "Outpost Crisis"
        };

        MainGameOutpostCrisisSave OutpostState(int site)
        {
            if (!outpostCrisis.TryGetValue(site, out var st))
            {
                st = new MainGameOutpostCrisisSave
                {
                    siteIndex = site,
                    // Stagger camps so they are not all reviewed on the same hour.
                    checkHoursLeft = OutpostCheckIntervalHours * (0.35f + 0.12f * site)
                };
                outpostCrisis[site] = st;
            }
            return st;
        }

        public int OutpostDefense(int site) => outpostCrisis.TryGetValue(site, out var st) ? st.defense : 0;

        /// <summary>Continuous real-time hours (and Time Skip hours) for the outpost crisis schedule.</summary>
        internal void AdvanceOutpostCrisisHours(float dh)
        {
            if (dh <= 0f || ContractCancelled || !TerraformChapterActive) return;
            if (AgeEventsOn) return; // opened by the per-Age event budget
            for (int i = 0; i < PlanetSectors.Count; i++)
            {
                var s = PlanetSectors[i];
                if (!s.Founded || !IsSiteInhabited(i)) continue;
                var st = OutpostState(i);
                st.raidCooldownHours = Mathf.Max(0f, st.raidCooldownHours - dh);
                st.unrestCooldownHours = Mathf.Max(0f, st.unrestCooldownHours - dh);
                st.hazardCooldownHours = Mathf.Max(0f, st.hazardCooldownHours - dh);
                st.checkHoursLeft -= dh;
                int guard = 0;
                while (st.checkHoursLeft <= 0f && guard++ < 64)
                {
                    st.checkHoursLeft += OutpostCheckIntervalHours;
                    st.checks++;
                    ReviewOutpostForCrisis(i, st);
                }
                if (st.checkHoursLeft <= 0f) st.checkHoursLeft = OutpostCheckIntervalHours;
            }
        }

        bool SiteHasAnyCrisisWindow(int site)
        {
            if (openDecisionWindow != null && openDecisionWindow.siteIndex == site && (openDecisionWindow.IsCrisis || IsOutpostCrisis(openDecisionWindow.Kind)))
                return true;
            if (!siteEventQueues.TryGetValue(site, out var q)) return false;
            for (int i = 0; i < q.Count; i++)
                if (q[i] != null && (q[i].IsCrisis || IsOutpostCrisis(q[i].Kind))) return true;
            return false;
        }

        void ReviewOutpostForCrisis(int site, MainGameOutpostCrisisSave st)
        {
            if (SiteHasAnyCrisisWindow(site)) return; // one crisis at a time per camp; the player answers the open one first
            int roll = Math.Abs(site * 7 + st.checks * 3 + Year) % 3;

            // 1. Rival consortium raid / perimeter sabotage.
            if (st.raidCooldownHours <= 0.01f && RivalPressureOnCamp(site) && !HasWindowFor(site, MainGameEventCardKind.OutpostRaid))
            {
                RaiseOutpostCrisis(site, MainGameEventCardKind.OutpostRaid);
                st.raidCooldownHours = OutpostCrisisCooldownHours;
                return;
            }
            // 2. Dissatisfaction / labor unrest.
            if (st.unrestCooldownHours <= 0.01f && OutpostUnrestCondition(site) && !HasWindowFor(site, MainGameEventCardKind.OutpostUnrest))
            {
                RaiseOutpostCrisis(site, MainGameEventCardKind.OutpostUnrest);
                st.unrestCooldownHours = OutpostCrisisCooldownHours;
                return;
            }
            // 3. Life-support / dust-storm equipment emergency.
            if (st.hazardCooldownHours <= 0.01f && (OutpostHazardCondition(site) || roll == 0)
                && !HasWindowFor(site, MainGameEventCardKind.OutpostHazard))
            {
                RaiseOutpostCrisis(site, MainGameEventCardKind.OutpostHazard);
                st.hazardCooldownHours = OutpostCrisisCooldownHours;
            }
        }

        /// <summary>Rival is active: any unfounded sector carries a rival claim, or a rival contest is open.</summary>
        bool RivalPressureOnCamp(int site)
        {
            if (!RivalClaimsEligible) return false;
            if (activeRivalContestSector > 0) return true;
            for (int i = 1; i < planetSectors.Count; i++)
                if (!planetSectors[i].Founded && RivalClaimProgress(i) >= 10f) return true;
            return false;
        }

        int SiteSatisfaction(int site)
        {
            if (site == ActiveCampIndex) return Satisfaction;
            var snap = site >= 0 && site < PlanetSectors.Count ? StoredCampSnapshot(PlanetSectors[site]) : null;
            return snap?.colony != null ? snap.colony.satisfaction : Satisfaction;
        }

        float SiteFoodDays(int site)
        {
            int crew = Math.Max(1, CampCrewCount(site));
            int rations = site == ActiveCampIndex ? Rations : PlanetSectors[site].Rations;
            return rations / (float)Math.Max(1, crew * MainGameData.RationsPerColonistPerDay);
        }

        bool OutpostUnrestCondition(int site)
        {
            var s = PlanetSectors[site];
            if (SiteSatisfaction(site) < 50) return true;
            if (site != ActiveCampIndex && s.Stalled) return true;
            if (SiteFoodDays(site) < 6f) return true;
            // Neglected background camp: left on AUTO with slipping morale.
            if (site != ActiveCampIndex && s.AutoMode && SiteSatisfaction(site) < 62) return true;
            return false;
        }

        int CountSiteBrokenEquipment(int site)
        {
            int n = 0;
            if (site == ActiveCampIndex)
            {
                for (int t = 0; t < Board.Tiles.Count; t++)
                {
                    var tile = Board.At(t);
                    if (tile.Building == MainGameBuildingId.None) continue;
                    if (tile.Broken || tile.Bypassed || tile.ScramLeft > 0) n++;
                }
                return n;
            }
            var snap = StoredCampSnapshot(PlanetSectors[site]);
            if (snap?.colony?.tiles == null) return 0;
            foreach (var ts in snap.colony.tiles)
            {
                if (ts == null || ts.building == (int)MainGameBuildingId.None) continue;
                if (ts.broken || ts.bypassed || ts.scramLeft > 0) n++;
            }
            return n;
        }

        bool SiteDustStormActive(int site)
        {
            if (site == ActiveCampIndex) return DustStormActive;
            var snap = StoredCampSnapshot(PlanetSectors[site]);
            return snap?.colony != null && snap.colony.dustStormActive;
        }

        bool OutpostHazardCondition(int site)
        {
            if (CountSiteBrokenEquipment(site) > 0) return true;
            if (SiteDustStormActive(site)) return true;
            if (site == ActiveCampIndex && Oxygen < 40) return true;
            var snap = site != ActiveCampIndex ? StoredCampSnapshot(PlanetSectors[site]) : null;
            if (snap?.colony != null && snap.colony.oxygen < 40) return true;
            return false;
        }

        void RaiseOutpostCrisis(int site, MainGameEventCardKind kind)
        {
            string name = SiteDisplayName(site);
            EnqueueEventWindow(new MainGameDecisionWindowEntry
            {
                kind = (int)kind,
                siteIndex = site,
                siteName = name,
                hasDeadline = true,
                deadlineHoursLeft = AgeEventExpiryDays(OutpostCrisisDeadlineHours / 24f) * 24f,
                priority = 0,
                createdWeek = Week
            });
            Note($"[{name}] {OutpostCrisisTitle(kind)} — situation window opened.");
        }

        bool OutpostCrisisStillValid(MainGameDecisionWindowEntry e) => e != null && IsSiteInhabited(e.siteIndex);

        // ── Effects on the affected camp ─────────────────────────────────────

        void AdjustSiteSatisfaction(int site, int delta)
        {
            if (site == ActiveCampIndex) { Satisfaction = Math.Clamp(Satisfaction + delta, 0, 100); return; }
            if (site < 0 || site >= PlanetSectors.Count) return;
            var s = PlanetSectors[site];
            var snap = StoredCampSnapshot(s);
            if (snap?.colony == null) return;
            snap.colony.satisfaction = Math.Clamp(snap.colony.satisfaction + delta, 0, 100);
            StoreCampSnapshot(s, snap);
        }

        void AdjustSiteRations(int site, int delta)
        {
            if (site == ActiveCampIndex) { Rations = Math.Max(0, Rations + delta); return; }
            if (site < 0 || site >= PlanetSectors.Count) return;
            var s = PlanetSectors[site];
            s.Rations = Math.Max(0, s.Rations + delta);
        }

        int SiteRations(int site) => site == ActiveCampIndex ? Rations : (site >= 0 && site < PlanetSectors.Count ? PlanetSectors[site].Rations : 0);
        public int RationsAvailableForSite(int site) => SiteRations(site);

        /// <summary>Spend Materials from the camp in view first, then from the affected camp's stored stock.</summary>
        bool TrySpendMaterialsForSite(int site, int amount)
        {
            if (amount <= 0) return true;
            if (GetStock(MainGameResourceId.Minerals) >= amount) return TrySpendStock(MainGameResourceId.Minerals, amount);
            if (site == ActiveCampIndex || site < 0 || site >= PlanetSectors.Count) return false;
            var s = PlanetSectors[site];
            var snap = StoredCampSnapshot(s);
            if (snap?.colony?.stocks == null) return false;
            foreach (var p in snap.colony.stocks)
            {
                if (p == null || p.key != (int)MainGameResourceId.Minerals) continue;
                if (p.value < amount) return false;
                p.value -= amount;
                StoreCampSnapshot(s, snap);
                return true;
            }
            return false;
        }

        public int MaterialsAvailableForSite(int site)
        {
            int here = GetStock(MainGameResourceId.Minerals);
            if (site == ActiveCampIndex || site < 0 || site >= PlanetSectors.Count) return here;
            var snap = StoredCampSnapshot(PlanetSectors[site]);
            if (snap?.colony?.stocks == null) return here;
            foreach (var p in snap.colony.stocks)
                if (p != null && p.key == (int)MainGameResourceId.Minerals) return Math.Max(here, p.value);
            return here;
        }

        /// <summary>Approves repair on one broken / bypassed / scrammed building at the affected camp (crew then fixes it).</summary>
        bool ApproveOneSiteRepair(int site, out string building)
        {
            building = "";
            if (site == ActiveCampIndex)
            {
                for (int t = 0; t < Board.Tiles.Count; t++)
                {
                    if (!NeedsRepairSignoff(t)) continue;
                    building = BuildingDisplayName(Board.At(t));
                    return ApproveRepair(t, out _);
                }
                return false;
            }
            var s = PlanetSectors[site];
            var snap = StoredCampSnapshot(s);
            if (snap?.colony?.tiles == null) return false;
            foreach (var ts in snap.colony.tiles)
            {
                if (ts == null || ts.building == (int)MainGameBuildingId.None || ts.repairApproved) continue;
                bool repairable = ts.broken && ts.repairLeft > 0 && ts.brokenBy != (int)MainGameHazard.Flood;
                if (!repairable && !(ts.bypassed && !ts.broken) && !(ts.scramLeft > 0 && IsReactor((MainGameBuildingId)ts.building))) continue;
                ts.repairApproved = true;
                ts.breakdownDecided = true;
                snap.colony.repairSignoffSaved = true;
                building = MainGameData.Get((MainGameBuildingId)ts.building).DisplayName;
                StoreCampSnapshot(s, snap);
                return true;
            }
            return false;
        }

        void DamageOneSiteBuilding(int site)
        {
            if (site == ActiveCampIndex)
            {
                for (int t = 0; t < Board.Tiles.Count; t++)
                {
                    var tile = Board.At(t);
                    if (tile.Building == MainGameBuildingId.None || tile.Building == MainGameBuildingId.CommandPost || tile.Broken) continue;
                    tile.Broken = true;
                    tile.BrokenBy = (int)MainGameHazard.EquipmentBreakdown;
                    tile.RepairLeft = MainGameHazardData.DefaultRepair;
                    tile.RepairApproved = false;
                    tile.BreakdownDecided = false;
                    return;
                }
                return;
            }
            var s = PlanetSectors[site];
            var snap = StoredCampSnapshot(s);
            if (snap?.colony?.tiles == null) return;
            foreach (var ts in snap.colony.tiles)
            {
                if (ts == null || ts.building == (int)MainGameBuildingId.None || ts.building == (int)MainGameBuildingId.CommandPost || ts.broken) continue;
                ts.broken = true;
                ts.brokenBy = (int)MainGameHazard.EquipmentBreakdown;
                ts.repairLeft = MainGameHazardData.DefaultRepair;
                ts.repairApproved = false;
                ts.breakdownDecided = false;
                StoreCampSnapshot(s, snap);
                return;
            }
        }

        // ── Player choices (choice 0 = strong response, 1 = lighter response, 2 = stand down / ignore) ──

        public void OutpostCrisisCosts(MainGameEventCardKind kind, out int strongMaterials, out int strongFood, out int lightMaterials)
        {
            strongMaterials = strongFood = lightMaterials = 0;
            switch (kind)
            {
                case MainGameEventCardKind.OutpostRaid: strongMaterials = RaidMaterialsCost; lightMaterials = RaidPatrolMaterialsCost; break;
                case MainGameEventCardKind.OutpostUnrest: strongFood = UnrestFoodCost; lightMaterials = UnrestCompromiseMaterialsCost; break;
                case MainGameEventCardKind.OutpostHazard: strongMaterials = HazardRepairMaterialsCost; break;
            }
        }

        public bool ResolveOutpostCrisis(int choice, out string outcome)
        {
            outcome = "";
            var e = openDecisionWindow;
            if (e == null || !IsOutpostCrisis(e.Kind)) { outcome = "No outpost crisis is open."; return false; }
            int site = e.siteIndex;
            string name = string.IsNullOrEmpty(e.siteName) ? SiteDisplayName(site) : e.siteName;
            var st = OutpostState(site);
            OutpostCrisisCosts(e.Kind, out int strongMat, out int strongFood, out int lightMat);

            if (choice == 0 && strongMat > 0 && MaterialsAvailableForSite(site) < strongMat)
            {
                outcome = $"[{name}] Need {strongMat} Materials (have {MaterialsAvailableForSite(site)}).";
                return false;
            }
            if (choice == 0 && strongFood > 0 && SiteRations(site) < strongFood)
            {
                outcome = $"[{name}] Need {strongFood} Food at {name} (have {SiteRations(site)}).";
                return false;
            }
            if (choice == 1 && lightMat > 0 && MaterialsAvailableForSite(site) < lightMat)
            {
                outcome = $"[{name}] Need {lightMat} Materials (have {MaterialsAvailableForSite(site)}).";
                return false;
            }

            switch (e.Kind)
            {
                case MainGameEventCardKind.OutpostRaid:
                    if (choice == 0)
                    {
                        TrySpendMaterialsForSite(site, strongMat);
                        st.defense = Math.Min(3, st.defense + 1);
                        AdjustSiteSatisfaction(site, 3);
                        outcome = $"[{name}] Perimeter reinforced (-{strongMat} Materials, defenses {st.defense}/3, +3 Satisfaction).";
                    }
                    else if (choice == 1)
                    {
                        TrySpendMaterialsForSite(site, lightMat);
                        AdjustSiteSatisfaction(site, 1);
                        outcome = $"[{name}] Patrol drove off the rival saboteurs (-{lightMat} Materials, +1 Satisfaction).";
                    }
                    else
                    {
                        RaidDamage(site, st, out string dmg);
                        outcome = $"[{name}] Stood down — {dmg}";
                    }
                    break;
                case MainGameEventCardKind.OutpostUnrest:
                    if (choice == 0)
                    {
                        AdjustSiteRations(site, -strongFood);
                        AdjustSiteSatisfaction(site, 8);
                        outcome = $"[{name}] Crew demands met (-{strongFood} Food, +8 Satisfaction).";
                    }
                    else if (choice == 1)
                    {
                        TrySpendMaterialsForSite(site, lightMat);
                        AdjustSiteSatisfaction(site, 3);
                        outcome = $"[{name}] Compromise reached (-{lightMat} Materials, +3 Satisfaction).";
                    }
                    else
                    {
                        AdjustSiteSatisfaction(site, -8);
                        outcome = $"[{name}] Unrest ignored (-8 Satisfaction).";
                    }
                    break;
                default: // OutpostHazard
                    if (choice == 0)
                    {
                        TrySpendMaterialsForSite(site, strongMat);
                        bool fixedOne = ApproveOneSiteRepair(site, out string b);
                        AdjustSiteSatisfaction(site, 3);
                        outcome = fixedOne
                            ? $"[{name}] Emergency repair crew dispatched (-{strongMat} Materials, {b} repair approved, +3 Satisfaction)."
                            : $"[{name}] Life-support filters and seals replaced (-{strongMat} Materials, +3 Satisfaction).";
                    }
                    else if (choice == 1)
                    {
                        AdjustSiteSatisfaction(site, -2);
                        outcome = $"[{name}] Life support conserved on reduced load (-2 Satisfaction).";
                    }
                    else
                    {
                        AdjustSiteSatisfaction(site, -5);
                        DamageOneSiteBuilding(site);
                        outcome = $"[{name}] Emergency left unanswered (-5 Satisfaction, a building broke down).";
                    }
                    break;
            }

            CompleteOpenDecisionWindow(deferred: choice == 2);
            LastPlanetNote = outcome;
            Note(outcome);
            return true;
        }

        void RaidDamage(int site, MainGameOutpostCrisisSave st, out string dmg)
        {
            if (st.defense > 0)
            {
                st.defense--;
                AdjustSiteSatisfaction(site, -2);
                dmg = $"perimeter defenses absorbed the sabotage (defenses {st.defense}/3, -2 Satisfaction).";
                return;
            }
            AdjustSiteSatisfaction(site, -6);
            AdjustSiteRations(site, -4);
            DamageOneSiteBuilding(site);
            dmg = "rival saboteurs hit the perimeter (-6 Satisfaction, -4 Food, a building broke down).";
        }

        /// <summary>Deadline ran out with no player answer: the crisis resolves against the camp.</summary>
        void ExpireOutpostCrisis(MainGameDecisionWindowEntry e)
        {
            int site = e.siteIndex;
            string name = string.IsNullOrEmpty(e.siteName) ? SiteDisplayName(site) : e.siteName;
            var st = OutpostState(site);
            string outcome;
            if (AgeEventsOn && e.Kind != MainGameEventCardKind.OutpostUnrest)
            {
                // A cost the player pays, without opening a second blocking card.
                int cost = SiteTroubleMissCost((int)CurrentEra);
                int paid = TrySpendMaterialsForSite(site, cost) ? cost : 0;
                AdjustSiteSatisfaction(site, -5);
                outcome = $"[{name}] {OutpostCrisisTitle(e.Kind)} went unanswered (-5 Satisfaction{(paid > 0 ? $", -{paid} Materials for emergency repairs" : "")}).";
                Note(outcome);
                ToastAgeEventExpired(e, outcome);
                return;
            }
            switch (e.Kind)
            {
                case MainGameEventCardKind.OutpostRaid:
                    RaidDamage(site, st, out string dmg);
                    outcome = $"[{name}] Rival sabotage went unanswered — {dmg}";
                    break;
                case MainGameEventCardKind.OutpostUnrest:
                    AdjustSiteSatisfaction(site, -8);
                    outcome = $"[{name}] Labor unrest went unanswered (-8 Satisfaction).";
                    break;
                default:
                    AdjustSiteSatisfaction(site, -5);
                    DamageOneSiteBuilding(site);
                    outcome = $"[{name}] Life-support emergency went unanswered (-5 Satisfaction, a building broke down).";
                    break;
            }
            Note(outcome);
            ToastAgeEventExpired(e, outcome);
        }

        /// <summary>Time Skip: true with a tagged reason when any founded camp has an open or queued crisis / situation.</summary>
        internal bool AnyCampCrisisPending(out string reason)
        {
            reason = "";
            if (openDecisionWindow != null && !AgeEventAlreadyAnnounced(openDecisionWindow) && (openDecisionWindow.IsCrisis || IsOutpostCrisis(openDecisionWindow.Kind)
                || openDecisionWindow.Kind == MainGameEventCardKind.RoundEvent || openDecisionWindow.Kind == MainGameEventCardKind.RivalContest
                || openDecisionWindow.Kind == MainGameEventCardKind.ColonistPetition
                || openDecisionWindow.Kind == MainGameEventCardKind.MartianRebellion || openDecisionWindow.Kind == MainGameEventCardKind.RivalIntroduction
                || openDecisionWindow.Kind == MainGameEventCardKind.StoryTurningPoint
                || openDecisionWindow.Kind == MainGameEventCardKind.NarrativeMission))
            {
                reason = CrisisStopReason(openDecisionWindow);
                return true;
            }
            foreach (var kv in siteEventQueues)
            {
                if (!IsSiteInhabited(kv.Key)) continue;
                foreach (var e in kv.Value)
                {
                    if (e == null) continue;
                    if (!AgeEventAlreadyAnnounced(e) && (e.IsCrisis || IsOutpostCrisis(e.Kind) || e.Kind == MainGameEventCardKind.RoundEvent
                        || e.Kind == MainGameEventCardKind.RivalContest || e.Kind == MainGameEventCardKind.ColonistPetition
                        || e.Kind == MainGameEventCardKind.MartianRebellion || e.Kind == MainGameEventCardKind.RivalIntroduction
                        || e.Kind == MainGameEventCardKind.StoryTurningPoint
                        || e.Kind == MainGameEventCardKind.NarrativeMission))
                    {
                        reason = CrisisStopReason(e);
                        return true;
                    }
                }
            }
            for (int i = 0; i < PlanetSectors.Count; i++)
            {
                if (i == ActiveCampIndex || !PlanetSectors[i].Founded) continue;
                if (PlanetSectors[i].Stalled && PlanetSectors[i].Crew.Count > 0)
                {
                    reason = $"[{PlanetSectors[i].Def.Name}] out of food";
                    return true;
                }
            }
            return false;
        }

        string CrisisStopReason(MainGameDecisionWindowEntry e)
        {
            string name = SiteDisplayName(e.siteIndex);
            string label = IsOutpostCrisis(e.Kind) ? OutpostCrisisTitle(e.Kind)
                : AgeEventsOn && IsQuietKind(e.Kind) && cardFlow.quietKind == e.kind ? QuietSideTitle() : CrisisShortLabel(e.Kind);
            return $"[{name}] {label}";
        }

        // ── Save / Load (older saves: empty list = clean defaults) ───────────

        internal void CaptureOutpostCrises(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.outpostCrises ??= new List<MainGameOutpostCrisisSave>();
            s.outpostCrises.Clear();
            foreach (var kv in outpostCrisis)
            {
                var st = kv.Value;
                s.outpostCrises.Add(new MainGameOutpostCrisisSave
                {
                    siteIndex = st.siteIndex,
                    checkHoursLeft = st.checkHoursLeft,
                    raidCooldownHours = st.raidCooldownHours,
                    unrestCooldownHours = st.unrestCooldownHours,
                    hazardCooldownHours = st.hazardCooldownHours,
                    defense = st.defense,
                    checks = st.checks
                });
            }
        }

        internal void RestoreOutpostCrises(MainGameColonySnapshot s)
        {
            outpostCrisis.Clear();
            if (s?.outpostCrises == null) return;
            foreach (var st in s.outpostCrises)
                if (st != null) outpostCrisis[st.siteIndex] = st;
        }

        internal void ShareOutpostCrisesAcrossCamps(MainGameColonySnapshot from, MainGameColonySnapshot to)
        {
            if (from == null || to == null) return;
            to.outpostCrises = new List<MainGameOutpostCrisisSave>();
            if (from.outpostCrises != null)
                foreach (var st in from.outpostCrises)
                    if (st != null) to.outpostCrises.Add(st);
        }
    }
}
