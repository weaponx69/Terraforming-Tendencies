using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-337: rival faction identity and conflicting terraforming doctrine (hard sci-fi).
    /// The Helios Extraction Combine is an Earth-backed industrial consortium that treats Mars as a resource
    /// world: sealed domes, strip mines and ice exports. It opposes open-sky biosphere terraforming because a
    /// living, self-governing Mars would end its extraction leases and Earth subsidies.
    /// </summary>
    public static class MainGameRivalFaction
    {
        public const string Name = "Helios Extraction Combine";
        public const string ShortName = "Helios Combine";
        public const string Doctrine = "Domed Industry Doctrine";

        public const string Identity =
            "The Helios Extraction Combine is an Earth-backed consortium of mining, propellant and orbital-freight corporations. " +
            "It runs sealed dome-industry enclaves worked by contract crews and answers to shareholders on Earth.";

        public const string DoctrineText =
            "Its Domed Industry Doctrine treats Mars as a resource world: strip-mine the regolith, export polar ice and methane, " +
            "and keep people under domes. It opposes open-sky terraforming, because a living, self-governing Mars would end its " +
            "extraction leases, and its heavy strip-mining and perchlorate tailings poison the soil a biosphere needs.";

        public const string ConflictText =
            "That is why it races to stake unclaimed sectors and sabotages our frontier lines: every sector it locks is one more " +
            "mine and one less piece of a living Mars.";

        public static string LoreParagraph => Identity + " " + DoctrineText + " " + ConflictText;

        /// <summary>Short lore line for the Planet Map sector details.</summary>
        public static string MapLoreLine =>
            $"<color=#FFB0A0><b>{Name.ToUpperInvariant()}</b> ({Doctrine}): Earth-backed dome-industry consortium. " +
            "It stakes sectors for strip mines and ice exports and opposes open-sky terraforming, which would end its extraction leases.</color>";

        /// <summary>Rival escalation stage by Mars Age (claims speed up as Ages progress).</summary>
        public static string EscalationStage(MarsEra era) => era switch
        {
            MarsEra.FrontierLanding => "Survey staking",
            MarsEra.IndustrialOutposts => "Claim offices",
            MarsEra.AtmosphericDawn => "Extraction enclaves",
            MarsEra.GreenFrontier => "Lease defense",
            MarsEra.LivingWorld => "Last enclaves",
            _ => "Survey staking"
        };
    }

    /// <summary>HGW-337: saved state for the rival introduction and the late-era Martian Autonomy rebellion arc.</summary>
    [Serializable]
    public class MainGameRivalArcSave
    {
        public bool saved;
        public bool rivalIntroShown;
        public int rivalStageAnnounced = -1;
        public int rebellionCount;
        public float rebellionCooldownYears;
        public int rebellionSite = -1;
        public bool rebellionRivalFomented;
        public int autonomyMask;
        public List<int> settlementLoyalty = new();
        public float rebellionProductionMult = 1f;
        public float rebellionProductionYearsLeft;
    }

    /// <summary>
    /// HGW-337 — Rival faction lore, realistic multi-decade rival contest pacing, and the late-era
    /// Martian Autonomy / Colonist Rebellion arc. Everything advances on continuous real-time years
    /// (hourly ticks and multi-year Time Skips call the same yearly advance).
    /// </summary>
    public sealed partial class MainGameColony
    {
        public const float RebellionMinYearsAfterLanding = 100f;
        public const float RebellionCooldownYears = 40f;
        public const int RebellionConcessionMaterials = 10;
        public const int RebellionConcessionFood = 8;
        public const int RebellionCrackdownMaterials = 6;

        bool rivalIntroShown;
        int rivalStageAnnounced = -1;
        int rebellionCount;
        float rebellionCooldownYears;
        int rebellionSite = -1;
        bool rebellionRivalFomented;
        int autonomyMask;
        readonly int[] settlementLoyalty = { 70, 70, 70, 70, 70, 70 };
        float rebellionProductionMult = 1f;
        float rebellionProductionYearsLeft;

        public bool RivalIntroShown => rivalIntroShown;
        public int RebellionCount => rebellionCount;
        public int RebellionSite => rebellionSite;
        public int SettlementLoyalty(int site) => site >= 0 && site < settlementLoyalty.Length ? settlementLoyalty[site] : 70;
        public bool SettlementHasAutonomy(int site) => site >= 0 && site < 31 && (autonomyMask & (1 << site)) != 0;

        /// <summary>Production multiplier from an unresolved or cracked-down rebellion (1 = normal).</summary>
        public float RebellionProductionMultiplier => rebellionProductionYearsLeft > 0f ? rebellionProductionMult : 1f;

        public double YearsSinceLanding => Math.Max(0.0, (Year - MainGameWorksData.LandingYear) + YearFraction);

        // ── Rival contest pacing (percent of claim per Earth year) ─────────────

        /// <summary>
        /// Rival claim growth in % per year. Before: 0.18%/hour remote, 0.45%/hour bordering a founded camp
        /// (100% in about 23 or 9 colony days). Now multi-decade, escalating by Age:
        /// Age I 0.8 / 1.6, Age II 1.2 / 2.4, Age III 1.8 / 3.6, Age IV 2.5 / 5.0, Age V 3.0 / 6.0 %/yr (remote / bordering).
        /// </summary>
        public float RivalClaimPercentPerYear(int sector)
        {
            if (AgeEventsOn) return AgeRivalClaimRate(sector);
            float remote, border;
            switch (CurrentEra)
            {
                case MarsEra.IndustrialOutposts: remote = 1.2f; border = 2.4f; break;
                case MarsEra.AtmosphericDawn: remote = 1.8f; border = 3.6f; break;
                case MarsEra.GreenFrontier: remote = 2.5f; border = 5.0f; break;
                case MarsEra.LivingWorld: remote = 3.0f; border = 6.0f; break;
                default: remote = 0.8f; border = 1.6f; break;
            }
            return SectorBordersFounded(sector) ? border : remote;
        }

        public string RivalEscalationLine()
        {
            float remote = RivalClaimPercentPerYear(-1);
            return $"{MainGameRivalFaction.ShortName} stage: {MainGameRivalFaction.EscalationStage(CurrentEra)} ({MainGameEraData.EraRoman(CurrentEra)})";
        }

        /// <summary>Advance rival claims by dtYears on unfounded sectors; raise 75% / 100% warnings.</summary>
        internal void AdvanceRivalClaimsYears(float dtYears)
        {
            if (!RivalClaimsEligible || dtYears <= 0f) return;
            if (AgeEventsOn)
            {
                EnsureAgeEventBudget();
                int push = RivalPushSector();
                if (push < 0) return;
                cardFlow.ageRivalSector = push;
                float r = RivalClaimPercentPerYear(push) * EraOverdueRivalClaimMultiplier * ChronicleRivalClaimMultiplier;
                rivalClaimProgress[push] = Mathf.Min(100f, rivalClaimProgress[push] + r * dtYears);
                CheckRivalClaimWarnings(push);
                return;
            }
            for (int i = 1; i < planetSectors.Count && i < rivalClaimProgress.Length; i++)
            {
                var s = planetSectors[i];
                if (s.Founded || s.TravelShiftsLeft > 0) continue;
                float rate = RivalClaimPercentPerYear(i) * EraOverdueRivalClaimMultiplier * ChronicleRivalClaimMultiplier;
                rivalClaimProgress[i] = Mathf.Min(100f, rivalClaimProgress[i] + rate * dtYears);
                CheckRivalClaimWarnings(i);
            }
        }

        void CheckRivalClaimWarnings(int i)
        {
            var s = planetSectors[i];
            if (rivalClaimProgress[i] >= RivalClaimWarnThreshold && (rivalWarnedMask & (1 << i)) == 0)
            {
                rivalWarnedMask |= 1 << i;
                if (!AgeEventsOn || TakeRivalContestBudget()) activeRivalContestSector = i;
                Debug.Log($"[M91] Rival claim warning triggered for {s.Def.Name} ({rivalClaimProgress[i]:0}%).");
            }
            else if (rivalClaimProgress[i] >= 100f && (rivalLockedNotifiedMask & (1 << i)) == 0)
            {
                rivalLockedNotifiedMask |= 1 << i;
                if (WhyCannotContestSector(i).Length == 0 && (!AgeEventsOn || TakeRivalContestBudget()))
                    activeRivalContestSector = i;
                Debug.Log($"[M91] Rival claim reached 100% for {s.Def.Name}.");
            }
        }

        // ── Yearly arc advance (real-time hours and Time Skips) ───────────────

        internal void AdvanceRivalArcYears(float dtYears, List<string> bits, List<string> log)
        {
            if (dtYears <= 0f || ContractCancelled) return;
            AdvanceRivalClaimsYears(dtYears);

            if (rebellionProductionYearsLeft > 0f)
            {
                rebellionProductionYearsLeft = Mathf.Max(0f, rebellionProductionYearsLeft - dtYears);
                if (rebellionProductionYearsLeft <= 0f) rebellionProductionMult = 1f;
            }
            if (rebellionCooldownYears > 0f) rebellionCooldownYears = Mathf.Max(0f, rebellionCooldownYears - dtYears);

            if (!TerraformChapterActive) return;

            // Rival escalation milestone when a new Age begins.
            if (rivalIntroShown && rivalStageAnnounced >= 0 && (int)CurrentEra > rivalStageAnnounced)
            {
                rivalStageAnnounced = (int)CurrentEra;
                string note = $"Year {Year} — {MainGameRivalFaction.ShortName} escalation: {MainGameRivalFaction.EscalationStage(CurrentEra)}. Rival claim pressure rises in {MainGameEraData.EraRoman(CurrentEra)}.";
                bits?.Add(note);
                log?.Add(note);
                Note(note);
            }

            EvaluateRebellionTrigger();
        }

        // ── First contact / rival introduction ────────────────────────────────

        internal void EvaluateRivalArcTriggers()
        {
            if (!TerraformChapterActive || ContractCancelled) return;
            int site = ActiveCampIndex;
            if (!rivalIntroShown && RivalClaimsEligible
                && !HasWindowFor(site, MainGameEventCardKind.RivalIntroduction)
                && !HasWindowOfKindAnywhere(MainGameEventCardKind.RivalIntroduction))
            {
                EnqueueEventWindow(new MainGameDecisionWindowEntry
                {
                    kind = (int)MainGameEventCardKind.RivalIntroduction,
                    siteIndex = site,
                    siteName = SiteDisplayName(site),
                    hasDeadline = false,
                    priority = 1,
                    createdWeek = Week
                });
            }

            if (rebellionSite >= 0 && rebellionSite < planetSectors.Count && planetSectors[rebellionSite].Founded
                && IsSiteInhabited(rebellionSite)
                && !HasWindowFor(rebellionSite, MainGameEventCardKind.MartianRebellion))
            {
                EnqueueEventWindow(new MainGameDecisionWindowEntry
                {
                    kind = (int)MainGameEventCardKind.MartianRebellion,
                    siteIndex = rebellionSite,
                    siteName = SiteDisplayName(rebellionSite),
                    hasDeadline = false,
                    priority = 0,
                    createdWeek = Week
                });
            }
        }

        public void AcknowledgeRivalIntroduction()
        {
            if (rivalIntroShown) return;
            rivalIntroShown = true;
            rivalStageAnnounced = (int)CurrentEra;
            string note = $"First contact: {MainGameRivalFaction.Name} ({MainGameRivalFaction.Doctrine}) is staking unclaimed sectors. It opposes open-sky terraforming.";
            Note(note);
            RecordChronicle("Helios", "First Contact: Helios Extraction Combine", "Confronted the Earth-backed dome-industry consortium.");
        }

        // ── Late-era Martian Autonomy / Colonist Rebellion ────────────────────

        int FoundedInhabitedCount()
        {
            int n = 0;
            for (int i = 0; i < planetSectors.Count; i++)
                if (planetSectors[i].Founded && IsSiteInhabited(i)) n++;
            return n;
        }

        bool RivalActiveAnywhere()
        {
            if (activeRivalContestSector > 0) return true;
            for (int i = 1; i < planetSectors.Count; i++)
                if (!planetSectors[i].Founded && RivalClaimProgress(i) >= 25f) return true;
            return false;
        }

        /// <summary>Why a rebellion could start now ("" = no pressure). Used by the trigger and the card text.</summary>
        public string RebellionPressureReason(int site)
        {
            if (SiteSatisfaction(site) < 55) return "morale at this settlement has collapsed";
            if (SettlementLoyalty(site) < 50) return "this settlement no longer trusts central rule";
            if (ActiveGovernanceLaw == GovernanceLaw.CorporateMandate) return "the Corporate Mandate Charter rules Mars from Earth boardrooms";
            if (!EarthDropsPhasedOut && MainGameEarthDependence.DependencePercent(this) >= 30) return "colonists resent continued dependence on Earth";
            if (site != 0 && RivalActiveAnywhere()) return $"{MainGameRivalFaction.ShortName} agitators are funding separatists here";
            if (Satisfaction < 60) return "colony-wide Satisfaction is low";
            return "";
        }

        int PickRebellionSite()
        {
            int best = -1, bestScore = int.MaxValue;
            for (int i = 0; i < planetSectors.Count; i++)
            {
                if (!planetSectors[i].Founded || !IsSiteInhabited(i)) continue;
                // Prefer remote settlements; autonomy is already granted settlements are calmer.
                int score = SiteSatisfaction(i) + SettlementLoyalty(i) / 2 + (i == 0 ? 15 : 0) + (SettlementHasAutonomy(i) ? 30 : 0);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        void EvaluateRebellionTrigger()
        {
            if (rebellionSite >= 0) return;                       // one rebellion at a time
            if (rebellionCooldownYears > 0f) return;
            if (AgeEventsOn ? !AgeRebellionAllowed() : YearsSinceLanding < RebellionMinYearsAfterLanding) return;
            if (CurrentEra < MarsEra.AtmosphericDawn) return;
            if (FoundedInhabitedCount() < 2) return;
            bool generations = BornOnMars > 0 || CurrentGeneration >= 3 || PlanetaryPopulation >= 1000;
            if (!generations) return;

            int site = PickRebellionSite();
            if (site < 0) return;
            string why = RebellionPressureReason(site);
            if (why.Length == 0) return;

            rebellionSite = site;
            rebellionRivalFomented = site != 0 && RivalActiveAnywhere() && SiteSatisfaction(site) >= 55
                && ActiveGovernanceLaw != GovernanceLaw.CorporateMandate;
            rebellionCount++;
            if (AgeEventsOn) cardFlow.ageRebellions++;
            rebellionProductionMult = 0.85f;   // strikes and slowdowns while the rebellion is unresolved
            rebellionProductionYearsLeft = 999f;
            string name = SiteDisplayName(site);
            string note = $"Year {Year} — [{name}] MARTIAN AUTONOMY REBELLION: {why}.";
            Note(note);
            Debug.Log("[HGW-337] " + note);
        }

        public bool RebellionIsRivalFomented => rebellionRivalFomented;

        public string WhyCannotResolveRebellion(int choice)
        {
            if (rebellionSite < 0) return "No rebellion is active.";
            int mats = GetStock(MainGameResourceId.Minerals);
            if (choice == 1 && mats < RebellionConcessionMaterials) return $"Need {RebellionConcessionMaterials} Materials (have {mats}).";
            if (choice == 2 && mats < RebellionCrackdownMaterials) return $"Need {RebellionCrackdownMaterials} Materials (have {mats}).";
            return "";
        }

        void AdjustLoyalty(int site, int delta)
        {
            if (site < 0 || site >= settlementLoyalty.Length) return;
            settlementLoyalty[site] = Math.Clamp(settlementLoyalty[site] + delta, 0, 100);
        }

        /// <summary>0 = grant local charter autonomy, 1 = negotiate power-sharing / cultural concessions, 2 = crack down with security patrols.</summary>
        public bool ResolveRebellion(int choice, out string outcome)
        {
            outcome = "";
            if (rebellionSite < 0) { outcome = "No rebellion is active."; return false; }
            string why = WhyCannotResolveRebellion(choice);
            if (why.Length > 0) { outcome = why; return false; }
            int site = rebellionSite;
            string name = SiteDisplayName(site);

            switch (choice)
            {
                case 0:
                    autonomyMask |= 1 << site;
                    AdjustSiteSatisfaction(site, 12);
                    Satisfaction = Math.Clamp(Satisfaction + 5, 0, 100);
                    Faith = Math.Clamp(Faith - 6, 0, 100);
                    AdjustLoyalty(site, 25);
                    rebellionProductionMult = 0.95f;
                    rebellionProductionYearsLeft = 10f;
                    rebellionCooldownYears = RebellionCooldownYears * 1.5f;
                    outcome = $"[{name}] MARTIAN AUTONOMY REBELLION: granted a local charter. Settlement +12 Satisfaction, colony +5 Satisfaction, -6 Faith (Earth backers), loyalty {SettlementLoyalty(site)}. Local councils run the settlement; output -5% for 10 years while authority is handed over.";
                    break;
                case 1:
                    TrySpendStock(MainGameResourceId.Minerals, RebellionConcessionMaterials);
                    AdjustSiteRations(site, -RebellionConcessionFood);
                    AdjustSiteSatisfaction(site, 8);
                    Satisfaction = Math.Clamp(Satisfaction + 4, 0, 100);
                    Faith = Math.Clamp(Faith + 2, 0, 100);
                    AdjustLoyalty(site, 15);
                    rebellionProductionMult = 1f;
                    rebellionProductionYearsLeft = 0f;
                    rebellionCooldownYears = RebellionCooldownYears;
                    outcome = $"[{name}] MARTIAN AUTONOMY REBELLION: negotiated power-sharing and cultural concessions (-{RebellionConcessionMaterials} Materials, -{RebellionConcessionFood} Food). Settlement +8 Satisfaction, colony +4 Satisfaction, +2 Faith, loyalty {SettlementLoyalty(site)}. Production back to normal.";
                    break;
                default:
                    TrySpendStock(MainGameResourceId.Minerals, RebellionCrackdownMaterials);
                    AdjustSiteSatisfaction(site, -12);
                    Satisfaction = Math.Clamp(Satisfaction - 6, 0, 100);
                    Faith = Math.Clamp(Faith + 5, 0, 100);
                    AdjustLoyalty(site, -25);
                    autonomyMask &= ~(1 << site);
                    rebellionProductionMult = 0.90f;
                    rebellionProductionYearsLeft = 15f;
                    rebellionCooldownYears = RebellionCooldownYears * 0.5f;
                    outcome = $"[{name}] MARTIAN AUTONOMY REBELLION: cracked down with security patrols (-{RebellionCrackdownMaterials} Materials). Settlement -12 Satisfaction, colony -6 Satisfaction, +5 Faith, loyalty {SettlementLoyalty(site)}. Resentment lingers: output -10% for 15 years, and unrest can return sooner.";
                    break;
            }
            rebellionSite = -1;
            rebellionRivalFomented = false;
            RecordChronicle("Autonomy", $"[{name}] Martian Autonomy Rebellion", choice == 0 ? "Granted a local charter." : (choice == 1 ? "Negotiated power-sharing concessions." : "Cracked down with security patrols."));
            LastCivilizationNote = outcome;
            Note(outcome);
            return true;
        }

        internal bool RivalArcWindowValid(MainGameDecisionWindowEntry e)
        {
            if (e == null || !TerraformChapterActive || ContractCancelled) return false;
            if (e.Kind == MainGameEventCardKind.RivalIntroduction) return !rivalIntroShown && RivalClaimsEligible; // HGW-350: Age II+
            if (e.Kind == MainGameEventCardKind.MartianRebellion) return rebellionSite >= 0 && e.siteIndex == rebellionSite;
            return false;
        }

        // ── Save / Load (older saves: clean defaults) ─────────────────────────

        internal void CaptureRivalArc(MainGameColonySnapshot snap)
        {
            if (snap == null) return;
            var s = snap.rivalArc ??= new MainGameRivalArcSave();
            s.saved = true;
            s.rivalIntroShown = rivalIntroShown;
            s.rivalStageAnnounced = rivalStageAnnounced;
            s.rebellionCount = rebellionCount;
            s.rebellionCooldownYears = rebellionCooldownYears;
            s.rebellionSite = rebellionSite;
            s.rebellionRivalFomented = rebellionRivalFomented;
            s.autonomyMask = autonomyMask;
            s.settlementLoyalty.Clear();
            s.settlementLoyalty.AddRange(settlementLoyalty);
            s.rebellionProductionMult = rebellionProductionMult;
            s.rebellionProductionYearsLeft = rebellionProductionYearsLeft;
        }

        internal void RestoreRivalArc(MainGameColonySnapshot snap)
        {
            var s = snap?.rivalArc;
            rivalIntroShown = false;
            rivalStageAnnounced = -1;
            rebellionCount = 0;
            rebellionCooldownYears = 0f;
            rebellionSite = -1;
            rebellionRivalFomented = false;
            autonomyMask = 0;
            for (int i = 0; i < settlementLoyalty.Length; i++) settlementLoyalty[i] = 70;
            rebellionProductionMult = 1f;
            rebellionProductionYearsLeft = 0f;
            if (s == null || !s.saved) return;
            rivalIntroShown = s.rivalIntroShown;
            rivalStageAnnounced = s.rivalStageAnnounced;
            rebellionCount = Math.Max(0, s.rebellionCount);
            rebellionCooldownYears = Mathf.Max(0f, s.rebellionCooldownYears);
            rebellionSite = s.rebellionSite;
            rebellionRivalFomented = s.rebellionRivalFomented;
            autonomyMask = s.autonomyMask;
            if (s.settlementLoyalty != null)
                for (int i = 0; i < settlementLoyalty.Length && i < s.settlementLoyalty.Count; i++)
                    settlementLoyalty[i] = Math.Clamp(s.settlementLoyalty[i], 0, 100);
            rebellionProductionMult = s.rebellionProductionMult > 0f ? s.rebellionProductionMult : 1f;
            rebellionProductionYearsLeft = Mathf.Max(0f, s.rebellionProductionYearsLeft);
        }
    }
}
