using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>HGW-344: Arc 1 — Earth Ties vs. Martian Sovereignty.</summary>
    public enum SovereigntyBranch
    {
        Undecided = 0,
        EarthProtectorate = 1,
        FreeMartianRepublic = 2,
        FrontierConfederation = 3
    }

    /// <summary>HGW-344: Arc 2 — Terraforming Philosophy / Biosphere Identity.</summary>
    public enum BiosphereBranch
    {
        Undecided = 0,
        WildGreenMars = 1,
        IndustrialTitan = 2,
        DomeAndGarden = 3
    }

    /// <summary>HGW-344: Arc 3 — The Helios Extraction Combine Question.</summary>
    public enum HeliosBranch
    {
        Undecided = 0,
        DefiantContainment = 1,
        PragmaticDetente = 2
    }

    /// <summary>HGW-344: Specific branching storyline turning-point and follow-up cards.</summary>
    public enum MainGameStoryEventId
    {
        None = 0,
        // Arc 1: Sovereignty
        SovereigntyCharter = 1,
        SovereigntyProtectorateTariff = 2,
        SovereigntyRepublicConstitution = 3,
        SovereigntyConfederationCompact = 4,
        // Arc 2: Biosphere
        BiosphereDoctrine = 5,
        BiosphereWildForest = 6,
        BiosphereTitanSummit = 7,
        BiosphereGardenNetwork = 8,
        // Arc 3: Helios Combine
        HeliosQuestion = 9,
        HeliosLastEnclaves = 10,
        HeliosMergerVote = 11
    }

    /// <summary>HGW-344: One dated historical entry in the player's Martian Chronicle.</summary>
    [Serializable]
    public class MainGameChronicleEntry
    {
        public int year;
        public int era;
        public string category = "";
        public string title = "";
        public string outcome = "";

        public string FormatLine()
        {
            string age = MainGameEraData.EraRoman((MarsEra)Math.Clamp(era, 0, (int)MarsEra.LivingWorld));
            return string.IsNullOrEmpty(outcome)
                ? $"Year {year} · {age} · {title}"
                : $"Year {year} · {age} · {title} — {outcome}";
        }
    }

    /// <summary>HGW-344: Backward-compatible saved state for branching storylines and the Martian Chronicle.</summary>
    [Serializable]
    public class MainGameChronicleSave
    {
        public bool saved;
        public int sovereigntyBranch;
        public int sovereigntyStage;
        public int sovereigntyStage1Year;
        public int biosphereBranch;
        public int biosphereStage;
        public int biosphereStage1Year;
        public int heliosBranch;
        public int heliosStage;
        public int heliosStage1Year;
        public int pendingStoryEventId;
        public int storyOutcomeFlags;
        public List<MainGameChronicleEntry> entries = new();
    }

    public struct StoryChoiceInfo
    {
        public string Label;
        public string Caption;
        public bool IsPrimary;
        public string DisabledReason;
        public int MaterialCost;
    }

    public struct StoryCardContent
    {
        public string Kicker;
        public string Title;
        public string Body;
        public string Status;
        public string ArtKey;
        public List<StoryChoiceInfo> Choices;
    }

    /// <summary>
    /// HGW-344 — Branching multi-era storylines spanning the 5 Mars Ages (~400–500 years) and a persistent
    /// Martian Chronicle that builds a unique colony lore and dynamic Colony Legacy Title for every run.
    /// Continuous real-time years only; turning-point cards stop multi-year Time Skips early.
    /// </summary>
    public sealed partial class MainGameColony
    {
        const int MaxChronicleEntries = 80;

        // Bitflags for secondary Stage-2 storyline outcomes.
        const int FlagCivicRepublicRatified = 1 << 0;
        const int FlagFederalDefense = 1 << 1;
        const int FlagHeliosSafePassage = 1 << 2;
        const int FlagHeliosDefectors = 1 << 3;
        const int FlagHeliosPublicBuyout = 1 << 4;
        const int FlagHeliosTradeGuild = 1 << 5;

        public SovereigntyBranch ActiveSovereigntyBranch { get; private set; } = SovereigntyBranch.Undecided;
        public int SovereigntyStage { get; private set; }
        int sovereigntyStage1Year;

        public BiosphereBranch ActiveBiosphereBranch { get; private set; } = BiosphereBranch.Undecided;
        public int BiosphereStage { get; private set; }
        int biosphereStage1Year;

        public HeliosBranch ActiveHeliosBranch { get; private set; } = HeliosBranch.Undecided;
        public int HeliosStage { get; private set; }
        int heliosStage1Year;

        public MainGameStoryEventId PendingStoryEvent { get; private set; } = MainGameStoryEventId.None;
        int storyOutcomeFlags;

        readonly List<MainGameChronicleEntry> chronicleEntries = new();
        public IReadOnlyList<MainGameChronicleEntry> ChronicleEntries => chronicleEntries;

        // ── Gameplay Modifiers From Chosen Storyline Branches ────────────────

        /// <summary>Production multiplier from chosen storyline branches (1 = neutral).</summary>
        public float ChronicleProductionMultiplier
        {
            get
            {
                float mult = 1f;
                if (ActiveBiosphereBranch == BiosphereBranch.IndustrialTitan) mult *= 1.10f;
                if ((storyOutcomeFlags & FlagCivicRepublicRatified) != 0) mult *= 1.05f;
                return mult;
            }
        }

        /// <summary>Multiplier on Helios Combine claim speed from storyline branches (1 = neutral).</summary>
        public float ChronicleRivalClaimMultiplier
        {
            get
            {
                float mult = 1f;
                if (ActiveHeliosBranch == HeliosBranch.DefiantContainment) mult *= 0.80f;
                else if (ActiveHeliosBranch == HeliosBranch.PragmaticDetente) mult *= 0.70f;

                if ((storyOutcomeFlags & FlagFederalDefense) != 0) mult *= 0.85f;
                if ((storyOutcomeFlags & FlagHeliosSafePassage) != 0) mult *= 0.62f;
                else if ((storyOutcomeFlags & FlagHeliosDefectors) != 0) mult *= 0.80f;
                else if ((storyOutcomeFlags & FlagHeliosPublicBuyout) != 0) mult *= 0.78f;
                else if ((storyOutcomeFlags & FlagHeliosTradeGuild) != 0) mult *= 0.90f;
                return mult;
            }
        }

        /// <summary>Multiplier on overdue Era pressure (Dome-and-Garden Hybrid cushions storms/overdues).</summary>
        public float ChronicleOverduePressureMultiplier =>
            ActiveBiosphereBranch == BiosphereBranch.DomeAndGarden ? 0.75f : 1f;

        // ── Dynamic Colony Legacy Title & Pillar Names ───────────────────────

        public static string SovereigntyBranchName(SovereigntyBranch b) => b switch
        {
            SovereigntyBranch.EarthProtectorate => "Earth Protectorate",
            SovereigntyBranch.FreeMartianRepublic => "Free Martian Republic",
            SovereigntyBranch.FrontierConfederation => "Frontier Confederation",
            _ => "Undecided"
        };

        public static string BiosphereBranchName(BiosphereBranch b) => b switch
        {
            BiosphereBranch.WildGreenMars => "Wild Green Mars",
            BiosphereBranch.IndustrialTitan => "Industrial Titan",
            BiosphereBranch.DomeAndGarden => "Dome-and-Garden Hybrid",
            _ => "Undecided"
        };

        public static string HeliosBranchName(HeliosBranch b) => b switch
        {
            HeliosBranch.DefiantContainment => "Defiant Containment",
            HeliosBranch.PragmaticDetente => "Pragmatic Detente",
            _ => "Undecided"
        };

        /// <summary>Dynamic Colony Legacy Title shaped by the player's chosen branches.</summary>
        public string ColonyLegacyTitle
        {
            get
            {
                if (ActiveSovereigntyBranch == SovereigntyBranch.Undecided && ActiveBiosphereBranch == BiosphereBranch.Undecided)
                    return "The Martian Pioneer Charter";

                return (ActiveSovereigntyBranch, ActiveBiosphereBranch) switch
                {
                    (SovereigntyBranch.FreeMartianRepublic, BiosphereBranch.WildGreenMars) => "The Free Green Republic of Mars",
                    (SovereigntyBranch.FreeMartianRepublic, BiosphereBranch.IndustrialTitan) => "The Forge Republic of Mars",
                    (SovereigntyBranch.FreeMartianRepublic, BiosphereBranch.DomeAndGarden) => "The Garden Republic of Mars",
                    (SovereigntyBranch.FreeMartianRepublic, _) => "The Free Martian Republic",

                    (SovereigntyBranch.EarthProtectorate, BiosphereBranch.WildGreenMars) => "The Verdant Protectorate of Mars",
                    (SovereigntyBranch.EarthProtectorate, BiosphereBranch.IndustrialTitan) => "The Industrial Protectorate of Tharsis",
                    (SovereigntyBranch.EarthProtectorate, BiosphereBranch.DomeAndGarden) => "The Arcology Protectorate of Mars",
                    (SovereigntyBranch.EarthProtectorate, _) => "The Martian Protectorate",

                    (SovereigntyBranch.FrontierConfederation, BiosphereBranch.WildGreenMars) => "The Wild Frontier Confederation",
                    (SovereigntyBranch.FrontierConfederation, BiosphereBranch.IndustrialTitan) => "The Iron Confederation of Mars",
                    (SovereigntyBranch.FrontierConfederation, BiosphereBranch.DomeAndGarden) => "The Frontier Confederation of the Red Sky",
                    (SovereigntyBranch.FrontierConfederation, _) => "The Frontier Confederation of Mars",

                    (_, BiosphereBranch.WildGreenMars) => "The Wild Green Charter of Mars",
                    (_, BiosphereBranch.IndustrialTitan) => "The Industrial Charter of Tharsis",
                    (_, BiosphereBranch.DomeAndGarden) => "The Garden Arcology Charter",
                    _ => "The Martian Pioneer Charter"
                };
            }
        }

        /// <summary>Short epithet summarizing the colony's three doctrinal pillars.</summary>
        public string ColonyLegacyEpithet
        {
            get
            {
                var parts = new List<string>(3);
                if (ActiveSovereigntyBranch != SovereigntyBranch.Undecided)
                    parts.Add(SovereigntyBranchName(ActiveSovereigntyBranch));
                if (ActiveBiosphereBranch != BiosphereBranch.Undecided)
                    parts.Add(BiosphereBranchName(ActiveBiosphereBranch));
                if (ActiveHeliosBranch != HeliosBranch.Undecided)
                    parts.Add(HeliosBranchName(ActiveHeliosBranch));
                return parts.Count == 0
                    ? "Charter still being written across the Ages"
                    : string.Join(" · ", parts);
            }
        }

        // ── Persistent Martian Chronicle ─────────────────────────────────────

        public void RecordChronicle(string category, string title, string outcome)
        {
            if (string.IsNullOrWhiteSpace(title)) return;
            // Deduplicate identical event recorded in the same year.
            for (int i = chronicleEntries.Count - 1; i >= 0; i--)
            {
                if (chronicleEntries[i].year == Year && chronicleEntries[i].title == title)
                    return;
            }
            chronicleEntries.Add(new MainGameChronicleEntry
            {
                year = Year,
                era = (int)CurrentEra,
                category = category ?? "History",
                title = title.Trim(),
                outcome = (outcome ?? "").Trim()
            });
            if (chronicleEntries.Count > MaxChronicleEntries)
                chronicleEntries.RemoveAt(1); // Keep the founding entry + most recent history.
        }

        public string LatestChronicleLine =>
            chronicleEntries.Count > 0 ? chronicleEntries[chronicleEntries.Count - 1].FormatLine() : "";

        public string ChroniclePanelText(int maxEntries = 22)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"<b>{ColonyLegacyTitle.ToUpperInvariant()}</b>");
            sb.AppendLine($"<color=#A8D8FF>{ColonyLegacyEpithet}</color>");
            sb.AppendLine($"<size=88%>Sovereignty: <b>{SovereigntyBranchName(ActiveSovereigntyBranch)}</b> (Stage {SovereigntyStage}/2)  ·  "
                + $"Biosphere: <b>{BiosphereBranchName(ActiveBiosphereBranch)}</b> (Stage {BiosphereStage}/2)  ·  "
                + $"Helios: <b>{HeliosBranchName(ActiveHeliosBranch)}</b> (Stage {HeliosStage}/2)</size>");
            sb.AppendLine();

            if (chronicleEntries.Count == 0)
            {
                sb.AppendLine("<i>The Martian Chronicle has just begun. Major milestones, Age transitions, and your storyline choices will be recorded here as history unfolds.</i>");
                return sb.ToString();
            }

            sb.AppendLine($"<b>HISTORICAL RECORD ({chronicleEntries.Count} entries)</b>");
            int start = Math.Max(0, chronicleEntries.Count - maxEntries);
            for (int i = chronicleEntries.Count - 1; i >= start; i--)
                sb.AppendLine("• " + chronicleEntries[i].FormatLine());
            return sb.ToString();
        }

        public void AppendChronicleSummary(StringBuilder sb)
        {
            if (sb == null) return;
            sb.AppendLine($"  Legacy: {ColonyLegacyTitle} ({ColonyLegacyEpithet})");
            if (chronicleEntries.Count > 0)
            {
                int start = Math.Max(0, chronicleEntries.Count - 3);
                sb.AppendLine($"  Chronicle ({chronicleEntries.Count} entries, latest):");
                for (int i = chronicleEntries.Count - 1; i >= start; i--)
                    sb.AppendLine($"    - {chronicleEntries[i].FormatLine()}");
            }
        }

        // ── Continuous Storyline Evaluation & Decision Window Trigger ────────

        internal void AdvanceChronicleYears(float dtYears)
        {
            if (dtYears <= 0f || ContractCancelled || !TerraformChapterActive) return;
            if (chronicleEntries.Count == 0)
                RecordChronicle("Founding", "The First Landing", "Pioneer crews established humanity's foothold on Mars.");
            EvaluateStorylineTriggers();
        }

        internal void EvaluateStorylineTriggers()
        {
            if (!TerraformChapterActive || ContractCancelled) return;
            if (PendingStoryEvent != MainGameStoryEventId.None)
            {
                EnsureStoryWindowQueued(PendingStoryEvent);
                return;
            }
            if (HasWindowOfKindAnywhere(MainGameEventCardKind.StoryTurningPoint)) return;

            MainGameStoryEventId next = PickNextStoryEvent();
            if (next == MainGameStoryEventId.None) return;

            PendingStoryEvent = next;
            EnsureStoryWindowQueued(next);
        }

        MainGameStoryEventId PickNextStoryEvent()
        {
            if (AgeEventsOn) return PickAgeStoryEvent();
            // Arc 1: Earth Ties vs. Martian Sovereignty
            if (SovereigntyStage == 0 && (YearsSinceLanding >= 20.0 || CurrentEra >= MarsEra.IndustrialOutposts))
                return MainGameStoryEventId.SovereigntyCharter;

            if (SovereigntyStage == 1 && (CurrentEra >= MarsEra.AtmosphericDawn || (Year - sovereigntyStage1Year) >= 45) && PlanetaryPopulation >= 500)
            {
                return ActiveSovereigntyBranch switch
                {
                    SovereigntyBranch.EarthProtectorate => MainGameStoryEventId.SovereigntyProtectorateTariff,
                    SovereigntyBranch.FreeMartianRepublic => MainGameStoryEventId.SovereigntyRepublicConstitution,
                    SovereigntyBranch.FrontierConfederation => MainGameStoryEventId.SovereigntyConfederationCompact,
                    _ => MainGameStoryEventId.None
                };
            }

            // Arc 2: Terraforming Philosophy / Biosphere Identity
            if (BiosphereStage == 0 && (CurrentEra >= MarsEra.IndustrialOutposts || PlantCover >= 1f))
                return MainGameStoryEventId.BiosphereDoctrine;

            if (BiosphereStage == 1 && (CurrentEra >= MarsEra.GreenFrontier
                || (CurrentEra >= MarsEra.AtmosphericDawn && (HasOutdoorPlants || PlantCover >= 5f) && (Year - biosphereStage1Year) >= 35)))
            {
                return ActiveBiosphereBranch switch
                {
                    BiosphereBranch.WildGreenMars => MainGameStoryEventId.BiosphereWildForest,
                    BiosphereBranch.IndustrialTitan => MainGameStoryEventId.BiosphereTitanSummit,
                    BiosphereBranch.DomeAndGarden => MainGameStoryEventId.BiosphereGardenNetwork,
                    _ => MainGameStoryEventId.None
                };
            }

            // Arc 3: The Helios Combine Question
            if (HeliosStage == 0 && RivalIntroShown && CurrentEra >= MarsEra.IndustrialOutposts)
                return MainGameStoryEventId.HeliosQuestion;

            if (HeliosStage == 1 && (CurrentEra >= MarsEra.GreenFrontier || (Year - heliosStage1Year) >= 40))
            {
                return ActiveHeliosBranch switch
                {
                    HeliosBranch.DefiantContainment => MainGameStoryEventId.HeliosLastEnclaves,
                    HeliosBranch.PragmaticDetente => MainGameStoryEventId.HeliosMergerVote,
                    _ => MainGameStoryEventId.None
                };
            }

            return MainGameStoryEventId.None;
        }

        void EnsureStoryWindowQueued(MainGameStoryEventId storyId)
        {
            if (storyId == MainGameStoryEventId.None) return;
            if (HasWindowOfKindAnywhere(MainGameEventCardKind.StoryTurningPoint)) return;
            int site = ActiveCampIndex;
            if (!IsSiteInhabited(site)) return;

            var card = GetStoryCardContent(storyId);
            EnqueueEventWindow(new MainGameDecisionWindowEntry
            {
                kind = (int)MainGameEventCardKind.StoryTurningPoint,
                siteIndex = site,
                siteName = SiteDisplayName(site),
                hasDeadline = false,
                priority = 1,
                createdWeek = Week
            });
            Note($"Year {Year} — STORY TURNING POINT: {card.Title}");
        }

        internal bool StoryTurningPointWindowValid(MainGameDecisionWindowEntry e) =>
            e != null && e.Kind == MainGameEventCardKind.StoryTurningPoint && PendingStoryEvent != MainGameStoryEventId.None;

        // ── Storyline Card Content (Turning Points & Diverging Follow-Ups) ───

        public StoryCardContent GetStoryCardContent(MainGameStoryEventId id)
        {
            int mats = GetStock(MainGameResourceId.Minerals);
            string genText = BornOnMars > 0
                ? $"Generation {CurrentGeneration} ({BornOnMars:N0} Mars-born)"
                : $"Generation {CurrentGeneration} pioneers";

            switch (id)
            {
                case MainGameStoryEventId.SovereigntyCharter:
                    return new StoryCardContent
                    {
                        Kicker = $"MARTIAN CHRONICLE · {MainGameEraData.EraRoman(CurrentEra).ToUpperInvariant()} TURNING POINT",
                        Title = "THE CHARTER OF MARS",
                        ArtKey = "event_art_discovery",
                        Body = $"Decades after landing, {genText} are debating who truly rules this world. "
                            + "Earth's sponsors want a formal charter before the next century begins. Your decision will define Martian governance for generations and unlock diverging follow-up arcs in later Ages.",
                        Status = $"Current Legacy: {ColonyLegacyTitle}",
                        Choices = new List<StoryChoiceInfo>
                        {
                            new StoryChoiceInfo
                            {
                                Label = "EARTH PROTECTORATE",
                                Caption = "+15 Materials, +12 Food, +6 Faith, -3 Satisfaction. Keep Earth charter & orbital guarantees (later Earth tariff pressure).",
                                IsPrimary = true
                            },
                            new StoryChoiceInfo
                            {
                                Label = "FREE MARTIAN REPUBLIC",
                                Caption = "+10 Satisfaction, -8 Faith, +8 loyalty everywhere. Declare early self-rule (unlocks Martian Constitution in Age III/IV).",
                                IsPrimary = false
                            },
                            new StoryChoiceInfo
                            {
                                Label = "FRONTIER CONFEDERATION",
                                Caption = "+5 Satisfaction, +10 loyalty at all settlements. Autonomous outpost pact (unlocks Outpost Compact in Age III/IV).",
                                IsPrimary = false
                            }
                        }
                    };

                case MainGameStoryEventId.SovereigntyProtectorateTariff:
                    return new StoryCardContent
                    {
                        Kicker = $"EARTH PROTECTORATE · {MainGameEraData.EraRoman(CurrentEra).ToUpperInvariant()} CONSEQUENCE",
                        Title = "THE EARTH TARIFF DEMAND",
                        ArtKey = "event_art_hunger",
                        Body = $"Citing the Earth Protectorate Charter you signed in Year {sovereigntyStage1Year}, Earth's orbital ministry demands mineral tribute and executive oversight over {genText}. "
                            + "Martian councils are watching how you answer.",
                        Status = $"Branch: Earth Protectorate (Year {sovereigntyStage1Year})",
                        Choices = new List<StoryChoiceInfo>
                        {
                            new StoryChoiceInfo
                            {
                                Label = "HONOR PROTECTORATE TRIBUTE",
                                Caption = "-15 Materials, +10 Faith, -6 Satisfaction. Secure Earth's full prestige and backing.",
                                IsPrimary = true,
                                DisabledReason = mats < 15 ? $"Need 15 Materials (have {mats})." : ""
                            },
                            new StoryChoiceInfo
                            {
                                Label = "RENEGOTIATE EQUAL PARTNERSHIP",
                                Caption = "-8 Materials, +6 Satisfaction, +3 Faith. Win Mars a co-equal seat in the Protectorate.",
                                IsPrimary = false,
                                DisabledReason = mats < 8 ? $"Need 8 Materials (have {mats})." : ""
                            }
                        }
                    };

                case MainGameStoryEventId.SovereigntyRepublicConstitution:
                    return new StoryCardContent
                    {
                        Kicker = $"FREE MARTIAN REPUBLIC · {MainGameEraData.EraRoman(CurrentEra).ToUpperInvariant()} CONSEQUENCE",
                        Title = "THE FIRST MARTIAN CONSTITUTION",
                        ArtKey = "event_art_discovery",
                        Body = $"Because you declared the Free Martian Republic in Year {sovereigntyStage1Year}, {genText} have grown up knowing no master on Earth. "
                            + "Delegates from every founded settlement now convene to ratify Mars's first planetary constitution.",
                        Status = $"Branch: Free Martian Republic (Year {sovereigntyStage1Year})",
                        Choices = new List<StoryChoiceInfo>
                        {
                            new StoryChoiceInfo
                            {
                                Label = "RATIFY THE CIVIC REPUBLIC",
                                Caption = "+10 Satisfaction, +8 Faith, +10 loyalty everywhere, permanent +5% colony output dividend.",
                                IsPrimary = true
                            },
                            new StoryChoiceInfo
                            {
                                Label = "ENSHRINE DIRECT ASSEMBLY",
                                Caption = "+14 Satisfaction, -4 Faith, +15 loyalty everywhere. Deepens grassroots Martian unity.",
                                IsPrimary = false
                            }
                        }
                    };

                case MainGameStoryEventId.SovereigntyConfederationCompact:
                    return new StoryCardContent
                    {
                        Kicker = $"FRONTIER CONFEDERATION · {MainGameEraData.EraRoman(CurrentEra).ToUpperInvariant()} CONSEQUENCE",
                        Title = "THE OUTPOST COMPACT",
                        ArtKey = "event_art_discovery",
                        Body = $"The autonomous settlements bound by your Year {sovereigntyStage1Year} Frontier Confederation have grown into thriving regional hubs led by {genText}. "
                            + "They propose upgrading the pact into a permanent Martian Compact.",
                        Status = $"Branch: Frontier Confederation (Year {sovereigntyStage1Year})",
                        Choices = new List<StoryChoiceInfo>
                        {
                            new StoryChoiceInfo
                            {
                                Label = "CHARTER THE FREE COMMONS",
                                Caption = "+12 Materials pooled from outposts, +10 Satisfaction, +12 loyalty everywhere.",
                                IsPrimary = true
                            },
                            new StoryChoiceInfo
                            {
                                Label = "CENTRALIZE FEDERAL DEFENSE",
                                Caption = "+6 Faith, +4 Satisfaction, permanently slows Helios Combine claims by 15%.",
                                IsPrimary = false
                            }
                        }
                    };

                case MainGameStoryEventId.BiosphereDoctrine:
                    return new StoryCardContent
                    {
                        Kicker = $"MARTIAN CHRONICLE · {MainGameEraData.EraRoman(CurrentEra).ToUpperInvariant()} TURNING POINT",
                        Title = "THE SHAPE OF THE NEW WORLD",
                        ArtKey = "event_art_discovery",
                        Body = $"As terraforming transforms the Martian sky, {genText} must choose what kind of world Mars will become. "
                            + "This doctrine will shape your architecture, ecology, and late-era biosphere milestones.",
                        Status = $"Current Legacy: {ColonyLegacyTitle}",
                        Choices = new List<StoryChoiceInfo>
                        {
                            new StoryChoiceInfo
                            {
                                Label = "WILD GREEN MARS",
                                Caption = (MainGameRealisticPlanetData.Enabled ? "+6 Satisfaction, +4 Faith. Open-sky ecological stewardship." : "+6 Satisfaction, +4 Faith, +1.5% Plant Cover & Clean Soil. Open-sky ecological stewardship."),
                                IsPrimary = true
                            },
                            new StoryChoiceInfo
                            {
                                Label = "INDUSTRIAL TITAN",
                                Caption = "+18 Materials, +4 Faith, -4 Satisfaction, permanent +10% colony output. Aggressive geoengineering.",
                                IsPrimary = false
                            },
                            new StoryChoiceInfo
                            {
                                Label = "DOME-AND-GARDEN HYBRID",
                                Caption = "+10 Food, +6 Satisfaction, +4 Faith, -25% overdue Age pressure. Resilient arcologies & terraced valleys.",
                                IsPrimary = false
                            }
                        }
                    };

                case MainGameStoryEventId.BiosphereWildForest:
                    return new StoryCardContent
                    {
                        Kicker = $"WILD GREEN MARS · {MainGameEraData.EraRoman(CurrentEra).ToUpperInvariant()} CONSEQUENCE",
                        Title = "THE FIRST OPEN-SKY FOREST",
                        ArtKey = "event_art_discovery",
                        Body = $"Following your Year {biosphereStage1Year} Wild Green Mars doctrine, {genText} ecologists report the first self-seeding valleys of hardy pine and lichen thriving under the open Martian sky.",
                        Status = $"Branch: Wild Green Mars (Year {biosphereStage1Year})",
                        Choices = new List<StoryChoiceInfo>
                        {
                            new StoryChoiceInfo
                            {
                                Label = "DECLARE PLANETARY PARKS",
                                Caption = (MainGameRealisticPlanetData.Enabled ? "+12 Satisfaction, +8 Faith." : "+12 Satisfaction, +8 Faith, +1.5% Plant Cover, +1.5% Clean Soil."),
                                IsPrimary = true
                            },
                            new StoryChoiceInfo
                            {
                                Label = "EXPAND BIO-SEED CORRIDORS",
                                Caption = (MainGameRealisticPlanetData.Enabled ? "+6 Satisfaction, +6 Faith." : "+6 Satisfaction, +3.0% Plant Cover, +2.0% Clean Soil."),
                                IsPrimary = false
                            }
                        }
                    };

                case MainGameStoryEventId.BiosphereTitanSummit:
                    return new StoryCardContent
                    {
                        Kicker = $"INDUSTRIAL TITAN · {MainGameEraData.EraRoman(CurrentEra).ToUpperInvariant()} CONSEQUENCE",
                        Title = "THE GEOENGINEERING SUMMIT",
                        ArtKey = "event_art_dust",
                        Body = $"Your Year {biosphereStage1Year} Industrial Titan doctrine built megaprojects faster than anyone on Earth thought possible, but {genText} workers are demanding cleaner air and a share of the industrial boom.",
                        Status = $"Branch: Industrial Titan (Year {biosphereStage1Year})",
                        Choices = new List<StoryChoiceInfo>
                        {
                            new StoryChoiceInfo
                            {
                                Label = "FUND SCRUBBERS & CIVIC GRANTS",
                                Caption = (MainGameRealisticPlanetData.Enabled ? "-12 Materials, +12 Satisfaction, +6 Faith." : "-12 Materials, +12 Satisfaction, +6 Faith, +2.0% Clean Soil."),
                                IsPrimary = true,
                                DisabledReason = mats < 12 ? $"Need 12 Materials (have {mats})." : ""
                            },
                            new StoryChoiceInfo
                            {
                                Label = "DOUBLE DOWN ON MEGAPROJECTS",
                                Caption = (MainGameRealisticPlanetData.Enabled ? "+25 Materials, -6 Satisfaction." : "+25 Materials, -6 Satisfaction, +0.015 atm air, +1.5°C warming."),
                                IsPrimary = false
                            }
                        }
                    };

                case MainGameStoryEventId.BiosphereGardenNetwork:
                    return new StoryCardContent
                    {
                        Kicker = $"DOME-AND-GARDEN HYBRID · {MainGameEraData.EraRoman(CurrentEra).ToUpperInvariant()} CONSEQUENCE",
                        Title = "THE ARCOLOGY GARDEN NETWORK",
                        ArtKey = "event_art_discovery",
                        Body = $"Built under your Year {biosphereStage1Year} Dome-and-Garden doctrine, your sealed spires and sheltered terrace valleys have carried {genText} safely through decades of Martian dust storms.",
                        Status = $"Branch: Dome-and-Garden Hybrid (Year {biosphereStage1Year})",
                        Choices = new List<StoryChoiceInfo>
                        {
                            new StoryChoiceInfo
                            {
                                Label = "OPEN THE SKY-TERRACES",
                                Caption = (MainGameRealisticPlanetData.Enabled ? "+10 Satisfaction, +8 Faith, +15 Food." : "+10 Satisfaction, +8 Faith, +15 Food, +1.5% Plant Cover."),
                                IsPrimary = true
                            },
                            new StoryChoiceInfo
                            {
                                Label = "FORTIFY CLIMATE ARCOLOGIES",
                                Caption = "+12 Materials, +6 Faith, +8 loyalty across all settlements.",
                                IsPrimary = false
                            }
                        }
                    };

                case MainGameStoryEventId.HeliosQuestion:
                    return new StoryCardContent
                    {
                        Kicker = $"HELIOS COMBINE · {MainGameEraData.EraRoman(CurrentEra).ToUpperInvariant()} TURNING POINT",
                        Title = "THE HELIOS QUESTION",
                        ArtKey = "event_art_hunger",
                        Body = $"The {MainGameRivalFaction.Name} is expanding its domed strip-mines across Mars. "
                            + $"With {genText} looking to you for a long-term strategy, will you contain Helios by force of will or open pragmatic buyout talks?",
                        Status = RivalEscalationLine(),
                        Choices = new List<StoryChoiceInfo>
                        {
                            new StoryChoiceInfo
                            {
                                Label = "DEFIANT CONTAINMENT",
                                Caption = "-6 Materials, +6 Satisfaction, +4 Faith, -20% Helios claim speed. Pledge to drive Helios off Mars.",
                                IsPrimary = true,
                                DisabledReason = mats < 6 ? $"Need 6 Materials (have {mats})." : ""
                            },
                            new StoryChoiceInfo
                            {
                                Label = "PRAGMATIC DETENTE",
                                Caption = "+22 Materials, +10 Food, -4 Satisfaction, -30% Helios claim speed. Trade & absorb Helios crews (corporate leverage later).",
                                IsPrimary = false
                            }
                        }
                    };

                case MainGameStoryEventId.HeliosLastEnclaves:
                    return new StoryCardContent
                    {
                        Kicker = $"DEFIANT CONTAINMENT · {MainGameEraData.EraRoman(CurrentEra).ToUpperInvariant()} CLIMAX",
                        Title = "THE LAST ENCLAVES OF HELIOS",
                        ArtKey = "event_art_discovery",
                        Body = $"After generations of Martian resistance since Year {heliosStage1Year}, Helios's remaining domed enclaves are surrounded by a warming, living world led by {genText}. "
                            + "Their directors request terms.",
                        Status = $"Branch: Defiant Containment (Year {heliosStage1Year})",
                        Choices = new List<StoryChoiceInfo>
                        {
                            new StoryChoiceInfo
                            {
                                Label = "GRANT SAFE PASSAGE & RECLAIM LEASES",
                                Caption = "+20 Materials, +12 Satisfaction, +10 Faith, major permanent reduction in Helios claim speed." + HeliosBonusCaption,
                                IsPrimary = true
                            },
                            new StoryChoiceInfo
                            {
                                Label = "WELCOME DEFECTORS AS CITIZENS",
                                Caption = "+14 Satisfaction, +10 Food, +15 loyalty everywhere, permanently slows Helios claims." + HeliosBonusCaption,
                                IsPrimary = false
                            }
                        }
                    };

                case MainGameStoryEventId.HeliosMergerVote:
                    return new StoryCardContent
                    {
                        Kicker = $"PRAGMATIC DETENTE · {MainGameEraData.EraRoman(CurrentEra).ToUpperInvariant()} CLIMAX",
                        Title = "THE HELIOS MERGER VOTE",
                        ArtKey = "event_art_hunger",
                        Body = $"Since your Year {heliosStage1Year} detente, Helios contract crews and executives have woven deep into Martian freight networks. "
                            + $"Now {genText} unions and corporate directors clash over who owns the merged orbital-freight grid.",
                        Status = $"Branch: Pragmatic Detente (Year {heliosStage1Year})",
                        Choices = new List<StoryChoiceInfo>
                        {
                            new StoryChoiceInfo
                            {
                                Label = "PUBLIC MARTIAN BUYOUT",
                                Caption = "-14 Materials, +10 Satisfaction, +8 Faith. Ends Helios corporate leverage and slows remaining claims.",
                                IsPrimary = true,
                                DisabledReason = mats < 14 ? $"Need 14 Materials (have {mats})." : ""
                            },
                            new StoryChoiceInfo
                            {
                                Label = "CHARTER MARS-HELIOS TRADE GUILD",
                                Caption = "+30 Materials, +6 Faith, -4 Satisfaction. Keeps the freight boom rolling under a joint guild.",
                                IsPrimary = false
                            }
                        }
                    };

                default:
                    return new StoryCardContent
                    {
                        Kicker = "MARTIAN CHRONICLE",
                        Title = "COLONY HISTORY",
                        ArtKey = "event_art_discovery",
                        Body = "The Martian Chronicle continues.",
                        Status = ColonyLegacyTitle,
                        Choices = new List<StoryChoiceInfo>()
                    };
            }
        }

        // ── Resolve Storyline Choice & Write To Martian Chronicle ────────────

        public bool ResolveStoryEvent(int choice, out string outcome)
        {
            outcome = "";
            var id = PendingStoryEvent;
            if (id == MainGameStoryEventId.None) { outcome = "No active story event."; return false; }

            var card = GetStoryCardContent(id);
            if (choice < 0 || choice >= card.Choices.Count) { outcome = "Invalid choice."; return false; }
            if (!string.IsNullOrEmpty(card.Choices[choice].DisabledReason))
            {
                outcome = card.Choices[choice].DisabledReason;
                return false;
            }

            void BoostAllLoyalty(int delta)
            {
                for (int i = 0; i < settlementLoyalty.Length; i++)
                    AdjustLoyalty(i, delta);
            }

            switch (id)
            {
                case MainGameStoryEventId.SovereigntyCharter:
                    SovereigntyStage = 1;
                    sovereigntyStage1Year = Year;
                    if (choice == 0)
                    {
                        ActiveSovereigntyBranch = SovereigntyBranch.EarthProtectorate;
                        AddStock(MainGameResourceId.Minerals, 15);
                        AdjustSiteRations(ActiveCampIndex, 12);
                        Faith = Math.Clamp(Faith + 6, 0, 100);
                        Satisfaction = Math.Clamp(Satisfaction - 3, 0, 100);
                        outcome = "Signed the Earth Protectorate Charter (+15 Materials, +12 Food, +6 Faith).";
                    }
                    else if (choice == 1)
                    {
                        ActiveSovereigntyBranch = SovereigntyBranch.FreeMartianRepublic;
                        Satisfaction = Math.Clamp(Satisfaction + 10, 0, 100);
                        Faith = Math.Clamp(Faith - 8, 0, 100);
                        BoostAllLoyalty(8);
                        outcome = "Proclaimed the Free Martian Republic (+10 Satisfaction, +8 loyalty everywhere).";
                    }
                    else
                    {
                        ActiveSovereigntyBranch = SovereigntyBranch.FrontierConfederation;
                        Satisfaction = Math.Clamp(Satisfaction + 5, 0, 100);
                        BoostAllLoyalty(10);
                        outcome = "Forged the Frontier Confederation of autonomous settlements (+5 Satisfaction, +10 loyalty everywhere).";
                    }
                    RecordChronicle("Sovereignty", card.Title, outcome);
                    break;

                case MainGameStoryEventId.SovereigntyProtectorateTariff:
                    SovereigntyStage = 2;
                    if (choice == 0)
                    {
                        TrySpendStock(MainGameResourceId.Minerals, 15);
                        Faith = Math.Clamp(Faith + 10, 0, 100);
                        Satisfaction = Math.Clamp(Satisfaction - 6, 0, 100);
                        outcome = "Honored the Protectorate Tribute (-15 Materials, +10 Faith, Earth backing secured).";
                    }
                    else
                    {
                        TrySpendStock(MainGameResourceId.Minerals, 8);
                        Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100);
                        Faith = Math.Clamp(Faith + 3, 0, 100);
                        outcome = "Renegotiated the Protectorate into an equal Earth-Mars partnership (-8 Materials, +6 Satisfaction).";
                    }
                    RecordChronicle("Sovereignty", card.Title, outcome);
                    break;

                case MainGameStoryEventId.SovereigntyRepublicConstitution:
                    SovereigntyStage = 2;
                    if (choice == 0)
                    {
                        storyOutcomeFlags |= FlagCivicRepublicRatified;
                        Satisfaction = Math.Clamp(Satisfaction + 10, 0, 100);
                        Faith = Math.Clamp(Faith + 8, 0, 100);
                        BoostAllLoyalty(10);
                        outcome = "Ratified the Civic Martian Constitution (+10 Satisfaction, +8 Faith, permanent +5% output).";
                    }
                    else
                    {
                        Satisfaction = Math.Clamp(Satisfaction + 14, 0, 100);
                        Faith = Math.Clamp(Faith - 4, 0, 100);
                        BoostAllLoyalty(15);
                        outcome = "Enshrined Direct Martian Assembly (+14 Satisfaction, +15 loyalty everywhere).";
                    }
                    RecordChronicle("Sovereignty", card.Title, outcome);
                    break;

                case MainGameStoryEventId.SovereigntyConfederationCompact:
                    SovereigntyStage = 2;
                    if (choice == 0)
                    {
                        AddStock(MainGameResourceId.Minerals, 12);
                        Satisfaction = Math.Clamp(Satisfaction + 10, 0, 100);
                        BoostAllLoyalty(12);
                        outcome = "Chartered the Free Martian Commons (+12 Materials, +10 Satisfaction, +12 loyalty).";
                    }
                    else
                    {
                        storyOutcomeFlags |= FlagFederalDefense;
                        Faith = Math.Clamp(Faith + 6, 0, 100);
                        Satisfaction = Math.Clamp(Satisfaction + 4, 0, 100);
                        outcome = "Centralized Federal Defense across the Confederation (+6 Faith, -15% Helios claim speed).";
                    }
                    RecordChronicle("Sovereignty", card.Title, outcome);
                    break;

                case MainGameStoryEventId.BiosphereDoctrine:
                    BiosphereStage = 1;
                    biosphereStage1Year = Year;
                    if (choice == 0)
                    {
                        ActiveBiosphereBranch = BiosphereBranch.WildGreenMars;
                        Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100);
                        Faith = Math.Clamp(Faith + 4, 0, 100);
                        if (!MainGameRealisticPlanetData.Enabled) PlantCover = Mathf.Min(100f, PlantCover + 1.5f);
                        if (!MainGameRealisticPlanetData.Enabled) SoilCleaned = Mathf.Min(100f, SoilCleaned + 1.5f);
                        outcome = (MainGameRealisticPlanetData.Enabled ? "Committed to Wild Green Mars (+6 Satisfaction, +4 Faith)." : "Committed to Wild Green Mars (+6 Satisfaction, +1.5% Plant Cover & Clean Soil).");
                    }
                    else if (choice == 1)
                    {
                        ActiveBiosphereBranch = BiosphereBranch.IndustrialTitan;
                        AddStock(MainGameResourceId.Minerals, 18);
                        Faith = Math.Clamp(Faith + 4, 0, 100);
                        Satisfaction = Math.Clamp(Satisfaction - 4, 0, 100);
                        outcome = "Adopted the Industrial Titan doctrine (+18 Materials, permanent +10% colony output).";
                    }
                    else
                    {
                        ActiveBiosphereBranch = BiosphereBranch.DomeAndGarden;
                        AdjustSiteRations(ActiveCampIndex, 10);
                        Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100);
                        Faith = Math.Clamp(Faith + 4, 0, 100);
                        outcome = "Adopted the Dome-and-Garden Hybrid doctrine (+10 Food, +6 Satisfaction, -25% overdue pressure).";
                    }
                    RecordChronicle("Biosphere", card.Title, outcome);
                    break;

                case MainGameStoryEventId.BiosphereWildForest:
                    BiosphereStage = 2;
                    if (choice == 0)
                    {
                        Satisfaction = Math.Clamp(Satisfaction + 12, 0, 100);
                        Faith = Math.Clamp(Faith + 8, 0, 100);
                        if (!MainGameRealisticPlanetData.Enabled) PlantCover = Mathf.Min(100f, PlantCover + 1.5f);
                        if (!MainGameRealisticPlanetData.Enabled) SoilCleaned = Mathf.Min(100f, SoilCleaned + 1.5f);
                        outcome = (MainGameRealisticPlanetData.Enabled ? "Declared Mars's first Planetary Parks (+12 Satisfaction, +8 Faith)." : "Declared Mars's first Planetary Parks (+12 Satisfaction, +8 Faith, +1.5% Plant Cover & Soil).");
                    }
                    else
                    {
                        Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100);
                        if (MainGameRealisticPlanetData.Enabled) Faith = Math.Clamp(Faith + 6, 0, 100);
                        if (!MainGameRealisticPlanetData.Enabled) PlantCover = Mathf.Min(100f, PlantCover + 3.0f);
                        if (!MainGameRealisticPlanetData.Enabled) SoilCleaned = Mathf.Min(100f, SoilCleaned + 2.0f);
                        outcome = (MainGameRealisticPlanetData.Enabled ? "Expanded Bio-Seed Corridors across the valleys (+6 Satisfaction, +6 Faith)." : "Expanded Bio-Seed Corridors across the valleys (+3% Plant Cover, +2% Clean Soil).");
                    }
                    RecordChronicle("Biosphere", card.Title, outcome);
                    break;

                case MainGameStoryEventId.BiosphereTitanSummit:
                    BiosphereStage = 2;
                    if (choice == 0)
                    {
                        TrySpendStock(MainGameResourceId.Minerals, 12);
                        Satisfaction = Math.Clamp(Satisfaction + 12, 0, 100);
                        Faith = Math.Clamp(Faith + 6, 0, 100);
                        if (!MainGameRealisticPlanetData.Enabled) SoilCleaned = Mathf.Min(100f, SoilCleaned + 2.0f);
                        outcome = (MainGameRealisticPlanetData.Enabled ? "Funded atmospheric scrubbers and civic grants (-12 Materials, +12 Satisfaction, +6 Faith)." : "Funded atmospheric scrubbers and civic grants (-12 Materials, +12 Satisfaction, +2% Clean Soil).");
                    }
                    else
                    {
                        AddStock(MainGameResourceId.Minerals, 25);
                        Satisfaction = Math.Clamp(Satisfaction - 6, 0, 100);
                        if (!MainGameRealisticPlanetData.Enabled) PlanetAtmosphere = Mathf.Min(1.5f, PlanetAtmosphere + 0.015f);
                        if (!MainGameRealisticPlanetData.Enabled) PlanetTemperature = Mathf.Min(35f, PlanetTemperature + 1.5f);
                        outcome = (MainGameRealisticPlanetData.Enabled ? "Doubled down on industrial megaprojects (+25 Materials, -6 Satisfaction)." : "Doubled down on industrial megaprojects (+25 Materials, +0.015 atm, +1.5°C warming).");
                    }
                    RecordChronicle("Biosphere", card.Title, outcome);
                    break;

                case MainGameStoryEventId.BiosphereGardenNetwork:
                    BiosphereStage = 2;
                    if (choice == 0)
                    {
                        Satisfaction = Math.Clamp(Satisfaction + 10, 0, 100);
                        Faith = Math.Clamp(Faith + 8, 0, 100);
                        AdjustSiteRations(ActiveCampIndex, 15);
                        if (!MainGameRealisticPlanetData.Enabled) PlantCover = Mathf.Min(100f, PlantCover + 1.5f);
                        outcome = (MainGameRealisticPlanetData.Enabled ? "Opened the Sky-Terraces to Martian families (+10 Satisfaction, +8 Faith, +15 Food)." : "Opened the Sky-Terraces to Martian families (+10 Satisfaction, +15 Food, +1.5% Plant Cover).");
                    }
                    else
                    {
                        AddStock(MainGameResourceId.Minerals, 12);
                        Faith = Math.Clamp(Faith + 6, 0, 100);
                        BoostAllLoyalty(8);
                        outcome = "Fortified the Climate Arcology Network (+12 Materials, +6 Faith, +8 loyalty everywhere).";
                    }
                    RecordChronicle("Biosphere", card.Title, outcome);
                    break;

                case MainGameStoryEventId.HeliosQuestion:
                    HeliosStage = 1;
                    heliosStage1Year = Year;
                    if (choice == 0)
                    {
                        ActiveHeliosBranch = HeliosBranch.DefiantContainment;
                        TrySpendStock(MainGameResourceId.Minerals, 6);
                        Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100);
                        Faith = Math.Clamp(Faith + 4, 0, 100);
                        outcome = "Declared Defiant Containment against Helios (-6 Materials, +6 Satisfaction, -20% Helios claim speed).";
                    }
                    else
                    {
                        ActiveHeliosBranch = HeliosBranch.PragmaticDetente;
                        AddStock(MainGameResourceId.Minerals, 22);
                        AdjustSiteRations(ActiveCampIndex, 10);
                        Satisfaction = Math.Clamp(Satisfaction - 4, 0, 100);
                        outcome = "Opened Pragmatic Detente with Helios (+22 Materials, +10 Food, -30% Helios claim speed).";
                    }
                    RecordChronicle("Helios", card.Title, outcome);
                    break;

                case MainGameStoryEventId.HeliosLastEnclaves:
                    HeliosStage = 2;
                    if (choice == 0)
                    {
                        storyOutcomeFlags |= FlagHeliosSafePassage;
                        AddStock(MainGameResourceId.Minerals, 20);
                        Satisfaction = Math.Clamp(Satisfaction + 12, 0, 100);
                        Faith = Math.Clamp(Faith + 10, 0, 100);
                        outcome = "Granted Helios safe passage off Mars and reclaimed their leases (+20 Materials, +12 Satisfaction, permanent sovereignty dividend).";
                    }
                    else
                    {
                        storyOutcomeFlags |= FlagHeliosDefectors;
                        Satisfaction = Math.Clamp(Satisfaction + 14, 0, 100);
                        AdjustSiteRations(ActiveCampIndex, 10);
                        BoostAllLoyalty(15);
                        outcome = "Welcomed Helios enclave crews as Martian citizens (+14 Satisfaction, +15 loyalty everywhere).";
                    }
                    if (AgeEventsOn)
                    {
                        AddStock(MainGameResourceId.Minerals, MainGameQuietSideData.HeliosRewardMaterials);
                        outcome += $" Reclaimed Helios stores add +{MainGameQuietSideData.HeliosRewardMaterials} Materials for the last projects.";
                    }
                    RecordChronicle("Helios", card.Title, outcome);
                    break;

                case MainGameStoryEventId.HeliosMergerVote:
                    HeliosStage = 2;
                    if (choice == 0)
                    {
                        storyOutcomeFlags |= FlagHeliosPublicBuyout;
                        TrySpendStock(MainGameResourceId.Minerals, 14);
                        Satisfaction = Math.Clamp(Satisfaction + 10, 0, 100);
                        Faith = Math.Clamp(Faith + 8, 0, 100);
                        outcome = "Completed the Public Martian Buyout of Helios freight assets (-14 Materials, +10 Satisfaction, ended corporate leverage).";
                    }
                    else
                    {
                        storyOutcomeFlags |= FlagHeliosTradeGuild;
                        AddStock(MainGameResourceId.Minerals, 30);
                        Faith = Math.Clamp(Faith + 6, 0, 100);
                        Satisfaction = Math.Clamp(Satisfaction - 4, 0, 100);
                        outcome = "Chartered the Mars-Helios Trade Guild (+30 Materials, +6 Faith).";
                    }
                    RecordChronicle("Helios", card.Title, outcome);
                    break;
            }

            PendingStoryEvent = MainGameStoryEventId.None;
            LastCivilizationNote = $"Year {Year} — {card.Title}: {outcome} Legacy: {ColonyLegacyTitle}.";
            Note(LastCivilizationNote);
            return true;
        }

        // ── Reset / Save / Restore ───────────────────────────────────────────

        internal void ResetChronicleForNewRun()
        {
            ActiveSovereigntyBranch = SovereigntyBranch.Undecided;
            SovereigntyStage = 0;
            sovereigntyStage1Year = 0;
            ActiveBiosphereBranch = BiosphereBranch.Undecided;
            BiosphereStage = 0;
            biosphereStage1Year = 0;
            ActiveHeliosBranch = HeliosBranch.Undecided;
            HeliosStage = 0;
            heliosStage1Year = 0;
            PendingStoryEvent = MainGameStoryEventId.None;
            storyOutcomeFlags = 0;
            chronicleEntries.Clear();
        }

        internal void CaptureChronicle(MainGameColonySnapshot snap)
        {
            if (snap == null) return;
            var s = snap.chronicle ??= new MainGameChronicleSave();
            s.saved = true;
            s.sovereigntyBranch = (int)ActiveSovereigntyBranch;
            s.sovereigntyStage = SovereigntyStage;
            s.sovereigntyStage1Year = sovereigntyStage1Year;
            s.biosphereBranch = (int)ActiveBiosphereBranch;
            s.biosphereStage = BiosphereStage;
            s.biosphereStage1Year = biosphereStage1Year;
            s.heliosBranch = (int)ActiveHeliosBranch;
            s.heliosStage = HeliosStage;
            s.heliosStage1Year = heliosStage1Year;
            s.pendingStoryEventId = (int)PendingStoryEvent;
            s.storyOutcomeFlags = storyOutcomeFlags;
            s.entries.Clear();
            foreach (var e in chronicleEntries)
            {
                if (e == null) continue;
                s.entries.Add(new MainGameChronicleEntry
                {
                    year = e.year,
                    era = e.era,
                    category = e.category ?? "",
                    title = e.title ?? "",
                    outcome = e.outcome ?? ""
                });
            }
        }

        internal void RestoreChronicle(MainGameColonySnapshot snap)
        {
            ResetChronicleForNewRun();
            var s = snap?.chronicle;
            if (s == null || !s.saved) return;
            ActiveSovereigntyBranch = (SovereigntyBranch)Math.Clamp(s.sovereigntyBranch, 0, (int)SovereigntyBranch.FrontierConfederation);
            SovereigntyStage = Math.Clamp(s.sovereigntyStage, 0, 2);
            sovereigntyStage1Year = s.sovereigntyStage1Year;
            ActiveBiosphereBranch = (BiosphereBranch)Math.Clamp(s.biosphereBranch, 0, (int)BiosphereBranch.DomeAndGarden);
            BiosphereStage = Math.Clamp(s.biosphereStage, 0, 2);
            biosphereStage1Year = s.biosphereStage1Year;
            ActiveHeliosBranch = (HeliosBranch)Math.Clamp(s.heliosBranch, 0, (int)HeliosBranch.PragmaticDetente);
            HeliosStage = Math.Clamp(s.heliosStage, 0, 2);
            heliosStage1Year = s.heliosStage1Year;
            PendingStoryEvent = (MainGameStoryEventId)Math.Clamp(s.pendingStoryEventId, 0, (int)MainGameStoryEventId.HeliosMergerVote);
            storyOutcomeFlags = s.storyOutcomeFlags;
            if (s.entries != null)
            {
                foreach (var e in s.entries)
                {
                    if (e == null || string.IsNullOrWhiteSpace(e.title)) continue;
                    chronicleEntries.Add(new MainGameChronicleEntry
                    {
                        year = e.year,
                        era = e.era,
                        category = e.category ?? "",
                        title = e.title,
                        outcome = e.outcome ?? ""
                    });
                }
            }
        }
    }
}
