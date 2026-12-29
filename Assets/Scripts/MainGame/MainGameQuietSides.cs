using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-409 stage 9: thaw wear, round events and colonist petitions build up quietly on Globe time.
    /// One opens as a side mission only when its build-up is high, and only by taking one of the Age's budgeted events.
    /// </summary>
    public static class MainGameQuietSideData
    {
        public const int Thaw = 1, Round = 2, Petition = 4;

        /// <summary>Share of an Age's pace a steady cause takes to build up fully.</summary>
        public const double BuildShare = 0.12;

        /// <summary>Materials the crew spends on small thaw shifts, at most this often per Age.</summary>
        public const int ThawUpkeepPerAge = 4;
        public const int ThawUpkeepMaterials = 1;

        /// <summary>Side-mission costs never push Satisfaction or Faith below this.</summary>
        public const int Floor = 10;

        public const int ExpirySatisfaction = 4;
        public const int ExpiryMaterials = 8;
        public const int RewardMaterials = 12;
        public const int RewardIron = 8;
        public const int RewardFood = 12;
        public const int HeliosRewardMaterials = 40;
    }

    public sealed partial class MainGameColony
    {
        void EnsureQuietArrays()
        {
            if (cardFlow.quietRoundBuild == null || cardFlow.quietRoundBuild.Length != 6) cardFlow.quietRoundBuild = new float[6];
            if (cardFlow.quietPetitionBuild == null || cardFlow.quietPetitionBuild.Length != 5) cardFlow.quietPetitionBuild = new float[5];
        }

        void ResetQuietAge()
        {
            EnsureQuietArrays();
            cardFlow.quietUsed = 0;
            cardFlow.quietThawUpkeep = Mathf.FloorToInt(cardFlow.quietThawStrain * MainGameQuietSideData.ThawUpkeepPerAge);
            Array.Clear(cardFlow.quietRoundBuild, 0, cardFlow.quietRoundBuild.Length);
            Array.Clear(cardFlow.quietPetitionBuild, 0, cardFlow.quietPetitionBuild.Length);
        }

        public float ThawStrain => cardFlow.quietThawStrain;

        /// <summary>The quiet side mission is kept with the planet, so it survives camp switches.</summary>
        void SyncQuietSide()
        {
            if (!AgeEventsOn) return;
            if (cardFlow.quietKind == (int)MainGameEventCardKind.RoundEvent)
            {
                activeRoundEventId = cardFlow.quietId; activeRoundEventSite = cardFlow.quietSite;
                activePetitionId = 0; activePetitionSite = -1;
            }
            else if (cardFlow.quietKind == (int)MainGameEventCardKind.ColonistPetition)
            {
                activePetitionId = cardFlow.quietId; activePetitionSite = cardFlow.quietSite;
                activePetitionerName = cardFlow.quietPetitioner ?? "";
                activeRoundEventId = 0; activeRoundEventSite = -1;
            }
            else
            {
                activeRoundEventId = 0; activeRoundEventSite = -1;
                activePetitionId = 0; activePetitionSite = -1;
            }
        }

        void ClearQuietSide()
        {
            cardFlow.quietKind = 0;
            cardFlow.quietAnnounced = false;
            cardFlow.quietId = 0;
            cardFlow.quietDeadlineYear = 0;
            SyncQuietSide();
        }

        bool QuietOpen => cardFlow.quietKind != 0;

        bool ThawMissionPossible()
        {
            if (Board == null) return false;
            if (GroundThawed) return UnpiledCount(out _) > 0;
            // Ground Survey and Piled Foundations: pile early once both are researched.
            return CurrentEra >= MarsEra.AtmosphericDawn && GroundSurveyWarns && CanPileBeforeThaw && SurveyCount(out _) > 0;
        }

        static void Build(ref float v, double rate, double step)
        {
            v = (float)Math.Clamp(v + (rate > 0 ? rate : -0.5) * step, 0.0, 1.0);
        }

        void AdvanceQuietSides(float days)
        {
            if (!AgeEventsOn || Board == null || days <= 0f) return;
            EnsureQuietArrays();
            SyncQuietSide();
            if (QuietOpen && CurrentYearExact >= cardFlow.quietDeadlineYear)
            {
                var kind = (MainGameEventCardKind)cardFlow.quietKind;
                if (!HasWindowOfKindAnywhere(kind))
                    ExpireQuietSide(new MainGameDecisionWindowEntry { kind = cardFlow.quietKind, siteIndex = cardFlow.quietSite, siteName = SiteDisplayName(cardFlow.quietSite) });
            }

            double step = days / 365.0 / Math.Max(1e-6, AgePaceYears * MainGameQuietSideData.BuildShare);
            if (ThawMissionPossible())
            {
                float before = cardFlow.quietThawStrain;
                cardFlow.quietThawStrain = (float)Math.Min(1.0, before + step * (GroundThawed ? 1.0 : 0.6));
                if (GroundThawed && !longStepSampling)
                {
                    // The crew handles small shifts on its own.
                    int due = Mathf.FloorToInt(cardFlow.quietThawStrain * MainGameQuietSideData.ThawUpkeepPerAge);
                    int owed = due - cardFlow.quietThawUpkeep;
                    if (owed > 0)
                    {
                        cardFlow.quietThawUpkeep = due;
                        int cost = Math.Min(owed * MainGameQuietSideData.ThawUpkeepMaterials, Math.Max(0, GetStock(MainGameResourceId.Minerals) - 20));
                        if (cost > 0) TrySpendStock(MainGameResourceId.Minerals, cost);
                    }
                }
            }
            else cardFlow.quietThawStrain = 0f;

            var r = cardFlow.quietRoundBuild;
            int mats = GetStock(MainGameResourceId.Minerals);
            float food = NetFoodRunwayDays();
            bool intakes = CountFinished(MainGameBuildingId.RegolithProcessor) + CountFinished(MainGameBuildingId.Co2Collector) + CountFinished(MainGameBuildingId.Oxygen) > 0;
            Build(ref r[1], DustStormActive ? 3.0 : intakes ? (CurrentEra <= MarsEra.IndustrialOutposts ? 0.9 : 0.5) : 0, step);
            Build(ref r[2], mats < 60 || (food >= 0f && food < 60f) ? 1.2 : 0.2, step);
            bool claim = false;
            if (RivalClaimsEligible)
                for (int i = 1; i < planetSectors.Count; i++) if (IsSectorRivalContested(i)) { claim = true; break; }
            Build(ref r[3], claim ? 1.3 : 0, step);
            bool digging = CountFinished(MainGameBuildingId.Aquifer) > 0 || GroundThawed;
            Build(ref r[4], digging ? (CurrentEra == MarsEra.AtmosphericDawn ? 1.1 : 0.45) : 0, step);
            Build(ref r[5], CosmicRadiationHazardous ? 0.7 : 0, step);

            var p = cardFlow.quietPetitionBuild;
            int tired = 0;
            foreach (var c in Roster) if (c != null && c.Fatigue >= MainGameData.FatigueRestThreshold / 2) tired++;
            double tiredShare = Roster.Count > 0 ? tired / (double)Roster.Count : 0;
            Build(ref p[1], tiredShare > 0.25 ? 1.5 : Roster.Count >= 12 ? 0.2 : 0, step);
            bool lab = ScienceLabCount > 0;
            bool researching = Research != null && Research.Active != MainGameResearchId.None;
            Build(ref p[2], lab ? (researching ? 1.2 : 0.2) + (CurrentEra == MarsEra.AtmosphericDawn ? 0.5 : 0) : 0, step);
            Build(ref p[3], Satisfaction < 70 ? 1.6 : Satisfaction < 90 ? 0.8 : 0.15, step);
            Build(ref p[4], food >= 0f && food < 45f ? 1.6 : CountFinished(MainGameBuildingId.Greenhouse) > 0 ? 0.18 : 0, step);
        }

        int HighestQuiet(float[] a, int last, int prefer)
        {
            if (prefer > 0 && prefer < a.Length && a[prefer] >= 0.999f) return prefer;
            int best = 0;
            float score = 0.999f;
            for (int i = 1; i < a.Length; i++)
            {
                if (a[i] < score) continue;
                if (i == last && best != 0) continue;
                best = i; score = a[i];
            }
            return best;
        }

        /// <summary>Fills this budget slot with a built-up quiet side mission when one is ready.</summary>
        bool TryOpenQuietSide(int slot)
        {
            if (QuietOpen || Board == null || !IsSiteInhabited(ActiveCampIndex)) return false;
            EnsureQuietArrays();
            int used = cardFlow.quietUsed;
            if ((used & MainGameQuietSideData.Thaw) == 0 && slot >= 2 && cardFlow.quietThawStrain >= 0.999f && ThawMissionPossible())
            {
                cardFlow.quietUsed |= MainGameQuietSideData.Thaw;
                OpenQuietSide(MainGameEventCardKind.RoundEvent, (int)MainGameRoundEventId.ThawFoundations);
                return true;
            }
            if ((used & MainGameQuietSideData.Round) == 0 && (slot == 1 || slot == 2))
            {
                int pick = HighestQuiet(cardFlow.quietRoundBuild, cardFlow.quietLastRound, 0);
                if (pick > 0)
                {
                    cardFlow.quietUsed |= MainGameQuietSideData.Round;
                    cardFlow.quietLastRound = pick;
                    cardFlow.quietRoundBuild[pick] = 0f;
                    OpenQuietSide(MainGameEventCardKind.RoundEvent, pick);
                    return true;
                }
            }
            if ((used & MainGameQuietSideData.Petition) == 0 && (slot == 4 || slot == 5))
            {
                int prefer = CurrentEra == MarsEra.AtmosphericDawn ? (int)MainGamePetitionId.ScienceLabFunding : 0;
                int pick = HighestQuiet(cardFlow.quietPetitionBuild, cardFlow.quietLastPetition, prefer);
                if (pick > 0)
                {
                    cardFlow.quietUsed |= MainGameQuietSideData.Petition;
                    cardFlow.quietLastPetition = pick;
                    cardFlow.quietPetitionBuild[pick] = 0f;
                    PickExterminateSpeaker(pick == (int)MainGamePetitionId.ScienceLabFunding ? ColonistTrait.Scientist : ColonistTrait.Grower, out string who, out _);
                    cardFlow.quietPetitioner = who;
                    OpenQuietSide(MainGameEventCardKind.ColonistPetition, pick);
                    return true;
                }
            }
            return false;
        }

        void OpenQuietSide(MainGameEventCardKind kind, int id)
        {
            cardFlow.quietKind = (int)kind;
            cardFlow.quietAnnounced = false;
            cardFlow.quietId = id;
            cardFlow.quietSite = ActiveCampIndex;
            cardFlow.quietDeadlineYear = CurrentYearExact + AgeEventExpiryDays(7f) / 365.0;
            SyncQuietSide();
            QueueQuietSide();
            Note($"Side mission: {QuietSideTitle()} at {SiteDisplayName(cardFlow.quietSite)}.");
        }

        void QueueQuietSide()
        {
            if (!QuietOpen) return;
            var kind = (MainGameEventCardKind)cardFlow.quietKind;
            foreach (var kv in siteEventQueues) kv.Value.RemoveAll(e => e != null && IsQuietKind(e.Kind) && !e.hasDeadline);
            if (HasWindowOfKindAnywhere(kind)) return;
            double left = cardFlow.quietDeadlineYear - CurrentYearExact;
            if (left <= 0) return;
            if (!IsSiteInhabited(cardFlow.quietSite)) cardFlow.quietSite = ActiveCampIndex;
            SyncQuietSide();
            EnqueueEventWindow(new MainGameDecisionWindowEntry
            {
                kind = cardFlow.quietKind,
                siteIndex = cardFlow.quietSite,
                siteName = SiteDisplayName(cardFlow.quietSite),
                hasDeadline = true,
                deadlineHoursLeft = (float)(left * 365.0 * 24.0),
                priority = kind == MainGameEventCardKind.ColonistPetition ? 2 : 1,
                createdWeek = Week
            });
        }

        static bool IsQuietKind(MainGameEventCardKind k) => k == MainGameEventCardKind.RoundEvent || k == MainGameEventCardKind.ColonistPetition;

        public string QuietSideTitle()
        {
            if (cardFlow.quietKind == (int)MainGameEventCardKind.ColonistPetition)
                return (MainGamePetitionId)cardFlow.quietId switch
                {
                    MainGamePetitionId.ScienceLabFunding => "Science Lab Funding",
                    MainGamePetitionId.MemorialMoraleRally => "Memorial & Morale Rally",
                    MainGamePetitionId.FreshHydroponicsRations => "Fresh Hydroponics Rations",
                    _ => "Extra Habitat Rest Shift"
                };
            return (MainGameRoundEventId)cardFlow.quietId switch
            {
                MainGameRoundEventId.ThawFoundations => GroundThawed ? "Piled Foundations" : "Ground Survey and Piled Foundations",
                MainGameRoundEventId.OrbitalSupplyWindow => "Orbital Supply Window",
                MainGameRoundEventId.RivalTelemetryPing => "Rival Telemetry Ping",
                MainGameRoundEventId.SubsurfaceTremor => "Subsurface Tremor",
                MainGameRoundEventId.SolarFlareWarning => "Solar Flare Warning",
                _ => "Dust-Clogged Intake"
            };
        }

        string QuietHelps()
        {
            var m = CriticalMission;
            if (m == null) return "the colony";
            if (ActiveCampIndex == 0 || m.Era != MarsEra.FrontierLanding)
            {
                var step = MainGameMissionData.StepById(m.Era, CriticalNextStep().StepId);
                if (step != null && !string.IsNullOrEmpty(step.Title)) return step.Title;
            }
            return m.Title;
        }

        enum QuietReward { Materials, Iron, Food, Research }

        QuietReward PickQuietReward()
        {
            bool researching = Research != null && Research.Active != MainGameResearchId.None && Research.WeeksRemaining > 1;
            if (cardFlow.quietKind == (int)MainGameEventCardKind.ColonistPetition && cardFlow.quietId == (int)MainGamePetitionId.ScienceLabFunding && researching)
                return QuietReward.Research;
            var g = CriticalMission != null ? CriticalNextStep() : default;
            if (g.Act == MainGameMissionAct.Research && researching) return QuietReward.Research;
            if (g.Act == MainGameMissionAct.Rover || g.Act == MainGameMissionAct.Hopper) return QuietReward.Iron;
            if (g.StepId != null && g.StepId.StartsWith("pop", StringComparison.Ordinal)
                && !(cardFlow.quietKind == (int)MainGameEventCardKind.ColonistPetition && cardFlow.quietId == (int)MainGamePetitionId.MemorialMoraleRally))
                return QuietReward.Food;
            if (g.Act == MainGameMissionAct.Materials) return QuietReward.Materials;
            return researching ? QuietReward.Research : QuietReward.Iron;
        }

        int QuietResearchPoints() => Research == null || Research.Active == MainGameResearchId.None ? 0
            : Math.Max(0, Math.Min(Research.WeeksRemaining - 1, Math.Max(1, MainGameResearch.PointsFor(Research.Active) / 4)));

        string QuietRewardText() => PickQuietReward() switch
        {
            QuietReward.Research => $"+{QuietResearchPoints()} research on {MainGameResearch.DisplayName(Research.Active)}",
            QuietReward.Iron => $"+{MainGameQuietSideData.RewardIron} Iron",
            QuietReward.Food => $"+{MainGameQuietSideData.RewardFood} Food",
            _ => $"+{MainGameQuietSideData.RewardMaterials} Materials"
        };

        string PayQuietReward()
        {
            string text = QuietRewardText();
            switch (PickQuietReward())
            {
                case QuietReward.Research: Research.AddCuriosityProgress(QuietResearchPoints() * 100); break;
                case QuietReward.Iron: AddStock(MainGameResourceId.Iron, MainGameQuietSideData.RewardIron); break;
                case QuietReward.Food: Rations += MainGameQuietSideData.RewardFood; break;
                default: AddStock(MainGameResourceId.Minerals, MainGameQuietSideData.RewardMaterials); break;
            }
            return text;
        }

        int QuietExpiryMaterials() => cardFlow.quietKind == (int)MainGameEventCardKind.RoundEvent && cardFlow.quietId == (int)MainGameRoundEventId.ThawFoundations
            ? SiteTroubleMissCost((int)CurrentEra) : MainGameQuietSideData.ExpiryMaterials;

        string QuietExpiryText() => cardFlow.quietKind == (int)MainGameEventCardKind.ColonistPetition
            ? $"the camp loses {MainGameQuietSideData.ExpirySatisfaction} Satisfaction"
            : $"the camp loses {MainGameQuietSideData.ExpirySatisfaction} Satisfaction and {QuietExpiryMaterials()} Materials";

        /// <summary>Lines added to a round event or petition card while it is a side mission.</summary>
        public bool QuietSideCard(out string helps, out string reward, out string expiry)
        {
            helps = reward = expiry = "";
            if (!AgeEventsOn || !QuietOpen) return false;
            helps = $"Side mission · helps {QuietHelps()}.";
            reward = QuietRewardText();
            expiry = QuietExpiryText();
            return true;
        }

        void SafeSatisfaction(int site, int delta)
        {
            int now = SiteSatisfaction(site);
            int d = delta < 0 ? Math.Max(delta, Math.Min(0, MainGameQuietSideData.Floor - now)) : delta;
            if (d != 0) AdjustSiteSatisfaction(site, d);
        }

        void ExpireQuietSide(MainGameDecisionWindowEntry e)
        {
            if (!QuietOpen || cardFlow.quietKind != e.kind) { cardFlow.ageEventsAnnounced?.Remove(AgeEventKey(e)); return; }
            string title = QuietSideTitle();
            int site = e.siteIndex;
            int paid = 0;
            if (e.Kind == MainGameEventCardKind.RoundEvent)
            {
                paid = Math.Min(QuietExpiryMaterials(), GetStock(MainGameResourceId.Minerals));
                if (paid > 0) TrySpendStock(MainGameResourceId.Minerals, paid);
                if (cardFlow.quietId == (int)MainGameRoundEventId.ThawFoundations) cardFlow.quietThawStrain = 0f;
            }
            else petitionLoyaltyShift -= 1;
            SafeSatisfaction(site, -MainGameQuietSideData.ExpirySatisfaction);
            ClearQuietSide();
            string name = string.IsNullOrEmpty(e.siteName) ? SiteDisplayName(site) : e.siteName;
            string outcome = $"[{name}] {title} ran out (-{MainGameQuietSideData.ExpirySatisfaction} Satisfaction{(paid > 0 ? $", -{paid} Materials" : "")}).";
            Note(outcome);
            ToastAgeEventExpired(e, outcome);
        }

        // ── Piled Foundations across the camp ──

        static int PilePriority(MainGameBuildingId b) => b switch
        {
            MainGameBuildingId.GhgFactory or MainGameBuildingId.ScienceLab or MainGameBuildingId.RegolithProcessor
                or MainGameBuildingId.SabatierPlant or MainGameBuildingId.Co2Collector or MainGameBuildingId.OutdoorFarm => 0,
            MainGameBuildingId.Aquifer or MainGameBuildingId.Oxygen or MainGameBuildingId.Habitat or MainGameBuildingId.Greenhouse => 1,
            MainGameBuildingId.CommandPost => 3,
            _ => 2
        };

        static bool UnpiledSave(MainGameTileSave t) => t != null && !t.piled && t.building != (int)MainGameBuildingId.None && t.building != (int)MainGameBuildingId.PowerCable;

        int UnpiledAt(int site)
        {
            if (site == ActiveCampIndex) return Board == null ? 0 : SurveyCount(out _);
            if (site < 0 || site >= planetSectors.Count) return 0;
            var tiles = StoredCampSnapshot(planetSectors[site])?.colony?.tiles;
            int n = 0;
            if (tiles != null) foreach (var t in tiles) if (UnpiledSave(t)) n++;
            return n;
        }

        /// <summary>How many foundations the mission would pile now and what that costs.</summary>
        public void ThawMissionOffer(out int count, out int total, out int cost)
        {
            total = UnpiledAt(cardFlow.quietSite);
            int afford = GetStock(MainGameResourceId.Minerals) / MainGameThawData.PileMaterials;
            count = Math.Max(Math.Min(1, total), Math.Min(total, afford));
            cost = count * MainGameThawData.PileMaterials;
        }

        int PileCamp(int site, int count)
        {
            int done = 0;
            if (site == ActiveCampIndex)
            {
                var list = new List<MainGameTile>();
                foreach (var t in Board.Tiles) if (SoftGroundCandidate(t)) list.Add(t);
                list.Sort((a, b) => PilePriority(a.Building).CompareTo(PilePriority(b.Building)));
                foreach (var t in list)
                {
                    if (done >= count || !TrySpendStock(MainGameResourceId.Minerals, MainGameThawData.PileMaterials)) break;
                    t.Piled = true; done++;
                }
                return done;
            }
            if (site < 0 || site >= planetSectors.Count) return 0;
            var s = planetSectors[site];
            var snap = StoredCampSnapshot(s);
            if (snap?.colony?.tiles == null) return 0;
            var saves = new List<MainGameTileSave>();
            foreach (var t in snap.colony.tiles) if (UnpiledSave(t)) saves.Add(t);
            saves.Sort((a, b) => PilePriority((MainGameBuildingId)a.building).CompareTo(PilePriority((MainGameBuildingId)b.building)));
            foreach (var t in saves)
            {
                if (done >= count || !TrySpendStock(MainGameResourceId.Minerals, MainGameThawData.PileMaterials)) break;
                t.piled = true; done++;
            }
            StoreCampSnapshot(s, snap);
            return done;
        }

        string ResolveThawMission(bool pile, int site)
        {
            string title = QuietSideTitle();
            string outcome;
            if (pile)
            {
                ThawMissionOffer(out int count, out int total, out _);
                int done = PileCamp(site, count);
                SafeSatisfaction(site, 4);
                outcome = $"{title}: piled {done} of {total} foundations (-{done * MainGameThawData.PileMaterials} Materials, +4 Satisfaction).";
            }
            else
            {
                SafeSatisfaction(site, -3);
                outcome = $"{title}: foundations left unpiled (-3 Satisfaction).";
            }
            cardFlow.quietThawStrain = 0f;
            LastTerraformNote = outcome;
            return outcome;
        }

        /// <summary>Keeps a side mission's own penalty from ending the run.</summary>
        void GuardQuietPenalty(int site, int satBefore, int faithBefore)
        {
            int sat = SiteSatisfaction(site);
            if (sat < satBefore && sat < MainGameQuietSideData.Floor)
                AdjustSiteSatisfaction(site, Math.Min(satBefore, MainGameQuietSideData.Floor) - sat);
            if (Faith < faithBefore && Faith < MainGameQuietSideData.Floor) Faith = Math.Min(faithBefore, MainGameQuietSideData.Floor);
        }

        bool ResolveQuietRound(bool choiceA, int site, out string outcome)
        {
            SyncQuietSide();
            int sat0 = SiteSatisfaction(site), faith0 = Faith;
            if (cardFlow.quietId == (int)MainGameRoundEventId.ThawFoundations)
                outcome = ResolveThawMission(choiceA, site);
            else
            {
                bool paid = choiceA && CanAffordRoundEventChoiceA((MainGameRoundEventId)cardFlow.quietId, out _);
                string reward = paid ? PayQuietReward() : "";
                quietResolving = true;
                try { ResolveRoundEvent(choiceA, site, out outcome); }
                finally { quietResolving = false; }
                if (paid) { outcome += $" Side mission reward: {reward}."; LastTerraformNote = outcome; }
            }
            GuardQuietPenalty(site, sat0, faith0);
            ClearQuietSide();
            return true;
        }

        bool ResolveQuietPetition(int choice, int site, out string outcome)
        {
            SyncQuietSide();
            int sat0 = SiteSatisfaction(site), faith0 = Faith;
            bool paid = choice == 0 && CanAffordPetitionChoice((MainGamePetitionId)cardFlow.quietId, 0, out _);
            string reward = paid ? PayQuietReward() : "";
            quietResolving = true;
            try { ResolveColonistPetition(choice, site, out outcome); }
            finally { quietResolving = false; }
            if (paid) { outcome += $" Side mission reward: {reward}."; LastTerraformNote = outcome; }
            GuardQuietPenalty(site, sat0, faith0);
            ClearQuietSide();
            return true;
        }

        bool quietResolving;

        /// <summary>The Camp Trouble site named for this Age, when that camp is founded.</summary>
        int NamedTroubleSite(int slot)
        {
            int group = CurrentEra switch
            {
                MarsEra.FrontierLanding => 0,
                MarsEra.IndustrialOutposts => 2,
                MarsEra.AtmosphericDawn => 2,
                MarsEra.GreenFrontier => 3,
                _ => slot == 0 ? 0 : 4
            };
            if (slot != 0 && CurrentEra != MarsEra.LivingWorld) return -1;
            for (int i = 0; i < planetSectors.Count && i < MainGamePlanetData.Sectors.Length; i++)
                if (planetSectors[i].Founded && SiteAgeProblemGroup(i) == group) return i;
            return -1;
        }

        static string HeliosBonusCaption => AgeEventsOn ? $" Plus +{MainGameQuietSideData.HeliosRewardMaterials} Materials for the last projects." : "";

        public string DebugQuietSide()
        {
            EnsureQuietArrays();
            return $"quiet={cardFlow.quietKind}/{cardFlow.quietId}@{cardFlow.quietSite} used={cardFlow.quietUsed} thaw={cardFlow.quietThawStrain:0.00} "
                + $"round=[{string.Join(",", Array.ConvertAll(cardFlow.quietRoundBuild, v => v.ToString("0.00")))}] "
                + $"petition=[{string.Join(",", Array.ConvertAll(cardFlow.quietPetitionBuild, v => v.ToString("0.00")))}]";
        }
    }
}
