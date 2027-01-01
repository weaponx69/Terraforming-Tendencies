using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    public enum MainGameNarrativeMissionKind
    {
        ExpeditionRelic = 0,
        NarrativeColonyLife = 1,
        PoliticalCard = 2,
        DynamicFiller = 3
    }

    public sealed class MainGameExpeditionDef
    {
        public string Id;
        public MarsEra Era;
        public string Title;
        public string Location;
        public MainGameGlobeAnomalyType PinType;
        public int Sector;
        public float Lat;
        public float Lon;
        public float ScanDays;
        public float ExpireDays;
        public string RewardSummary;
        public int Minerals;
        public int Iron;
        public int Ice;
        public int Rations;
        public int Satisfaction;
        public int Faith;
        public int Loyalty;
        public float ResearchHours;
        public string ChronicleNote;
    }

    public sealed class MainGameNarrativeMissionDef
    {
        public string Id;
        public MarsEra Era;
        public MainGameNarrativeMissionKind Kind;
        public string Title;
        public string Kicker;
        public string ArtKey;
        public bool Repeatable;
    }

    /// <summary>
    /// Age I-V Mission & Narrative Expansion (Brian 2026-12-30):
    /// Fills empty time blocks across the realistic DeBenedictis timeline with:
    /// - 15 Expedition & Relic Globe missions (3 per Age)
    /// - 15 Narrative & Colony-Life decision missions (3 per Age)
    /// - 4 Political Policy Cards surfacing MainGameCivilization Charter Laws
    /// - 3 Repeatable Dynamic Filler contracts (Supply Drop & Salvage, Science Breakthrough, Colonist Request)
    /// - Active surfacing of existing Colonist Petitions & Round Events during quiet stretches.
    /// </summary>
    public static class MainGameNarrativeMissionData
    {
        public static readonly MainGameExpeditionDef[] Expeditions =
        {
            // Age I — Survival & Foothold (0-50 yrs)
            new MainGameExpeditionDef
            {
                Id = "exp_a1_jezero", Era = MarsEra.FrontierLanding, Title = "Ghost of Jezero",
                Location = "Jezero Crater", PinType = MainGameGlobeAnomalyType.SubsurfaceIceAquifer,
                Sector = 0, Lat = 18.4f, Lon = 77.5f, ScanDays = 10f, ExpireDays = 120f,
                RewardSummary = "+30 Materials, +12h Science, +6 Satisfaction",
                Minerals = 30, Satisfaction = 6, ResearchHours = 12f,
                ChronicleNote = "Recovered Perseverance's sealed titanium core tubes from Jezero Crater."
            },
            new MainGameExpeditionDef
            {
                Id = "exp_a1_opportunity", Era = MarsEra.FrontierLanding, Title = "The Opportunity Memorial",
                Location = "Meridiani Planum", PinType = MainGameGlobeAnomalyType.RegolithCache,
                Sector = 0, Lat = -2.0f, Lon = -5.5f, ScanDays = 11f, ExpireDays = 140f,
                RewardSummary = "+10 Satisfaction, +8 Faith, +20 Materials",
                Minerals = 20, Satisfaction = 10, Faith = 8,
                ChronicleNote = "Located the silent Opportunity rover in Meridiani Planum and enshrined its memorial plaque."
            },
            new MainGameExpeditionDef
            {
                Id = "exp_a1_lavatube", Era = MarsEra.FrontierLanding, Title = "Lava Tube Scout",
                Location = "Arsia Mons Flank", PinType = MainGameGlobeAnomalyType.GeothermalVent,
                Sector = 0, Lat = -8.3f, Lon = -120.1f, ScanDays = 12f, ExpireDays = 150f,
                RewardSummary = "+40 Materials, +35 Ice, +5 Satisfaction",
                Minerals = 40, Ice = 35, Satisfaction = 5,
                ChronicleNote = "Mapped a radiation-proof subterranean lava tube for safe colony expansion."
            },

            // Age II — Warming & Industrialization (50-250 yrs)
            new MainGameExpeditionDef
            {
                Id = "exp_a2_rift", Era = MarsEra.IndustrialOutposts, Title = "Bottom of the Rift",
                Location = "Valles Marineris", PinType = MainGameGlobeAnomalyType.GeothermalVent,
                Sector = 1, Lat = -13.9f, Lon = -59.2f, ScanDays = 14f, ExpireDays = 240f,
                RewardSummary = "+45 Materials, +30 Food, +16h Science",
                Minerals = 45, Rations = 30, ResearchHours = 16f,
                ChronicleNote = "Tested open-air aerogel farming at the high-pressure floor of Valles Marineris."
            },
            new MainGameExpeditionDef
            {
                Id = "exp_a2_phobos", Era = MarsEra.IndustrialOutposts, Title = "Phobos Tether Survey",
                Location = "Phobos Equatorial Orbit", PinType = MainGameGlobeAnomalyType.OreVein,
                Sector = 0, Lat = 1.2f, Lon = 42.0f, ScanDays = 15f, ExpireDays = 260f,
                RewardSummary = "+55 Iron, +40 Materials, +6 Faith",
                Iron = 55, Minerals = 40, Faith = 6,
                ChronicleNote = "Surveyed Phobos regolith anchors for low-delta-v orbital materials."
            },
            new MainGameExpeditionDef
            {
                Id = "exp_a2_polar", Era = MarsEra.IndustrialOutposts, Title = "Polar Cap Core",
                Location = "Planum Australe", PinType = MainGameGlobeAnomalyType.SubsurfaceIceAquifer,
                Sector = 0, Lat = -76.0f, Lon = 15.0f, ScanDays = 14f, ExpireDays = 260f,
                RewardSummary = "+60 Ice, +20h Science, +5 Satisfaction",
                Ice = 60, ResearchHours = 20f, Satisfaction = 5,
                ChronicleNote = "Drilled deep south-polar CO2 ice cores to map locked greenhouse reserves."
            },

            // Age III — Hydrosphere & Early Biosphere (250-1,250 yrs)
            new MainGameExpeditionDef
            {
                Id = "exp_a3_boat", Era = MarsEra.AtmosphericDawn, Title = "First Boat on Mars",
                Location = "Vastitas Borealis Shoreline", PinType = MainGameGlobeAnomalyType.SubsurfaceIceAquifer,
                Sector = 0, Lat = 54.0f, Lon = 108.0f, ScanDays = 16f, ExpireDays = 365f,
                RewardSummary = "+50 Ice, +10 Satisfaction, +18h Science",
                Ice = 50, Satisfaction = 10, ResearchHours = 18f,
                ChronicleNote = "Launched the first autonomous hydro-survey vessel across Mars's rising northern sea."
            },
            new MainGameExpeditionDef
            {
                Id = "exp_a3_olympus", Era = MarsEra.AtmosphericDawn, Title = "Olympus Mons Observatory",
                Location = "Olympus Mons Caldera", PinType = MainGameGlobeAnomalyType.GeothermalVent,
                Sector = 0, Lat = 18.6f, Lon = -133.8f, ScanDays = 18f, ExpireDays = 365f,
                RewardSummary = "+28h Science, +8 Faith, +35 Materials",
                Minerals = 35, Faith = 8, ResearchHours = 28f,
                ChronicleNote = "Established a high-altitude summit observatory above the new Martian cloud deck."
            },
            new MainGameExpeditionDef
            {
                Id = "exp_a3_fossil", Era = MarsEra.AtmosphericDawn, Title = "Fossil Hunt",
                Location = "Mawrth Vallis", PinType = MainGameGlobeAnomalyType.RegolithCache,
                Sector = 0, Lat = 24.0f, Lon = -19.0f, ScanDays = 16f, ExpireDays = 365f,
                RewardSummary = "+24h Science, +12 Satisfaction, +8 Loyalty",
                Satisfaction = 12, Loyalty = 8, ResearchHours = 24f,
                ChronicleNote = "Excavated ancient stromatolite-like beds exposed by Mars's first thawed riverbeds."
            },

            // Age IV — Greening & Breathable Air (1,250-3,250 yrs)
            new MainGameExpeditionDef
            {
                Id = "exp_a4_forest", Era = MarsEra.GreenFrontier, Title = "The First Forest Trail",
                Location = "Arcadia Timberline", PinType = MainGameGlobeAnomalyType.RegolithCache,
                Sector = 0, Lat = 46.5f, Lon = -172.0f, ScanDays = 18f, ExpireDays = 450f,
                RewardSummary = "+12 Satisfaction, +35 Food, +20h Science",
                Rations = 35, Satisfaction = 12, ResearchHours = 20f,
                ChronicleNote = "Walked a century-old engineered pine grove and confirmed natural Martian sapling reproduction."
            },
            new MainGameExpeditionDef
            {
                Id = "exp_a4_vent", Era = MarsEra.GreenFrontier, Title = "Deep-Sea Vent Check",
                Location = "Hellas Abyssal Floor", PinType = MainGameGlobeAnomalyType.GeothermalVent,
                Sector = 1, Lat = -42.4f, Lon = 70.5f, ScanDays = 18f, ExpireDays = 450f,
                RewardSummary = "+50 Materials, +24h Science, +8 Faith",
                Minerals = 50, Faith = 8, ResearchHours = 24f,
                ChronicleNote = "Confirmed thriving benthic plankton ecosystems along the flooded Hellas Basin floor."
            },
            new MainGameExpeditionDef
            {
                Id = "exp_a4_deimos", Era = MarsEra.GreenFrontier, Title = "Deimos Waystation",
                Location = "Deimos Orbit", PinType = MainGameGlobeAnomalyType.OreVein,
                Sector = 0, Lat = 3.0f, Lon = -88.0f, ScanDays = 20f, ExpireDays = 450f,
                RewardSummary = "+75 Iron, +55 Materials, +8 Faith",
                Iron = 75, Minerals = 55, Faith = 8,
                ChronicleNote = "Commissioned Deimos Waystation as Mars's first deep-space shipyard."
            },

            // Age V — Living Mars (3,250-8,750 yrs)
            new MainGameExpeditionDef
            {
                Id = "exp_a5_starship", Era = MarsEra.LivingWorld, Title = "The Old Starship",
                Location = "Landing Basin Mound", PinType = MainGameGlobeAnomalyType.RegolithCache,
                Sector = 0, Lat = 22.0f, Lon = 62.0f, ScanDays = 20f, ExpireDays = 540f,
                RewardSummary = "+15 Satisfaction, +12 Faith, +12 Loyalty",
                Satisfaction = 15, Faith = 12, Loyalty = 12,
                ChronicleNote = "Excavated the original Age I Starship from its regolith mound as the capital's centerpiece."
            },
            new MainGameExpeditionDef
            {
                Id = "exp_a5_80sols", Era = MarsEra.LivingWorld, Title = "Around the World in 80 Sols",
                Location = "Equatorial Air Corridor", PinType = MainGameGlobeAnomalyType.GeothermalVent,
                Sector = 0, Lat = 0.0f, Lon = 12.0f, ScanDays = 20f, ExpireDays = 540f,
                RewardSummary = "+14 Satisfaction, +10 Faith, +40 Materials",
                Minerals = 40, Satisfaction = 14, Faith = 10,
                ChronicleNote = "Completed the first open-air aircraft circumnavigation of a living Mars."
            },
            new MainGameExpeditionDef
            {
                Id = "exp_a5_vault", Era = MarsEra.LivingWorld, Title = "The Deep-Time Vault",
                Location = "Olympus Mons Basalt Core", PinType = MainGameGlobeAnomalyType.OreVein,
                Sector = 0, Lat = 16.5f, Lon = -131.5f, ScanDays = 22f, ExpireDays = 540f,
                RewardSummary = "+60 Materials, +12 Faith, +12 Satisfaction",
                Minerals = 60, Faith = 12, Satisfaction = 12,
                ChronicleNote = "Sealed the 10,000-year seed and history archive deep inside Olympus Mons."
            },
        };

        public static readonly MainGameNarrativeMissionDef[] StoryAndPolitical =
        {
            // Age I Narrative & Colony Life
            new MainGameNarrativeMissionDef { Id = "nar_a1_winter", Era = MarsEra.FrontierLanding, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "THE FIRST MARTIAN WINTER", Kicker = "AGE I · COLONY LIFE", ArtKey = "event_art_dust_storm" },
            new MainGameNarrativeMissionDef { Id = "nar_a1_firstborn", Era = MarsEra.FrontierLanding, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "FIRST MARTIAN-BORN", Kicker = "AGE I · GENERATIONAL ARC", ArtKey = "event_art_colonists" },
            new MainGameNarrativeMissionDef { Id = "nar_a1_signal", Era = MarsEra.FrontierLanding, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "SIGNAL FROM EARTH", Kicker = "AGE I · ORBITAL DISPATCH", ArtKey = "event_art_discovery" },

            // Age II Narrative & Colony Life + Political Cards
            new MainGameNarrativeMissionDef { Id = "pol_a2_governance", Era = MarsEra.IndustrialOutposts, Kind = MainGameNarrativeMissionKind.PoliticalCard, Title = "CHARTER GOVERNANCE VOTE", Kicker = "POLITICAL CARD · GOVERNANCE", ArtKey = "event_art_discovery" },
            new MainGameNarrativeMissionDef { Id = "nar_a2_railline", Era = MarsEra.IndustrialOutposts, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "THE RAIL LINE", Kicker = "AGE II · INFRASTRUCTURE", ArtKey = "event_art_discovery" },
            new MainGameNarrativeMissionDef { Id = "pol_a2_population", Era = MarsEra.IndustrialOutposts, Kind = MainGameNarrativeMissionKind.PoliticalCard, Title = "POPULATION & FAMILY POLICY", Kicker = "POLITICAL CARD · SOCIETY", ArtKey = "event_art_colonists" },
            new MainGameNarrativeMissionDef { Id = "nar_a2_earthtax", Era = MarsEra.IndustrialOutposts, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "EARTH'S TAX", Kicker = "AGE II · DIPLOMACY", ArtKey = "event_art_hunger" },
            new MainGameNarrativeMissionDef { Id = "nar_a2_meltwater", Era = MarsEra.IndustrialOutposts, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "FIRST MELTWATER STREAM", Kicker = "AGE II · THAW FRONTIER", ArtKey = "event_art_dust_storm" },

            // Age III Narrative & Colony Life + Political Cards
            new MainGameNarrativeMissionDef { Id = "nar_a3_namingsea", Era = MarsEra.AtmosphericDawn, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "NAMING THE SEA", Kicker = "AGE III · REFERENDUM", ArtKey = "event_art_colonists" },
            new MainGameNarrativeMissionDef { Id = "pol_a3_ecology", Era = MarsEra.AtmosphericDawn, Kind = MainGameNarrativeMissionKind.PoliticalCard, Title = "ECOLOGICAL DOCTRINE DEBATE", Kicker = "POLITICAL CARD · ECOLOGY", ArtKey = "event_art_discovery" },
            new MainGameNarrativeMissionDef { Id = "nar_a3_mudslide", Era = MarsEra.AtmosphericDawn, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "THE MUDSLIDE YEAR", Kicker = "AGE III · FIRST RAINS", ArtKey = "event_art_dust_storm" },
            new MainGameNarrativeMissionDef { Id = "pol_a3_culture", Era = MarsEra.AtmosphericDawn, Kind = MainGameNarrativeMissionKind.PoliticalCard, Title = "MARTIAN CULTURAL ETHOS", Kicker = "POLITICAL CARD · CULTURE", ArtKey = "event_art_colonists" },
            new MainGameNarrativeMissionDef { Id = "nar_a3_thesplit", Era = MarsEra.AtmosphericDawn, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "THE SPLIT: RED MARS VS GREEN MARS", Kicker = "AGE III · FACTION DILEMMA", ArtKey = "event_art_hunger" },

            // Age IV Narrative & Colony Life
            new MainGameNarrativeMissionDef { Id = "nar_a4_moss", Era = MarsEra.GreenFrontier, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "RUNAWAY MOSS", Kicker = "AGE IV · BIOSPHERE BALANCE", ArtKey = "event_art_discovery" },
            new MainGameNarrativeMissionDef { Id = "nar_a4_dome", Era = MarsEra.GreenFrontier, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "THE DOME COMES DOWN", Kicker = "AGE IV · HERITAGE", ArtKey = "event_art_colonists" },
            new MainGameNarrativeMissionDef { Id = "nar_a4_charter", Era = MarsEra.GreenFrontier, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "THE MARTIAN CHARTER", Kicker = "AGE IV · CONSTITUTION", ArtKey = "event_art_discovery" },

            // Age V Narrative & Colony Life
            new MainGameNarrativeMissionDef { Id = "nar_a5_overshoot", Era = MarsEra.LivingWorld, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "CLIMATE OVERSHOOT", Kicker = "AGE V · STEWARDSHIP", ArtKey = "event_art_dust_storm" },
            new MainGameNarrativeMissionDef { Id = "nar_a5_festival", Era = MarsEra.LivingWorld, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "FIRST OUTDOOR FESTIVAL", Kicker = "AGE V · LIVING MARS", ArtKey = "event_art_colonists" },
            new MainGameNarrativeMissionDef { Id = "nar_a5_torch", Era = MarsEra.LivingWorld, Kind = MainGameNarrativeMissionKind.NarrativeColonyLife, Title = "PASSING THE TORCH", Kicker = "AGE V · NEXT FRONTIER", ArtKey = "event_art_discovery" },

            // Repeatable / Dynamic Filler Missions (any Age)
            new MainGameNarrativeMissionDef { Id = "fill_supply_salvage", Era = MarsEra.FrontierLanding, Kind = MainGameNarrativeMissionKind.DynamicFiller, Title = "SUPPLY DROP & SALVAGE", Kicker = "COLONY CONTRACT · SALVAGE", ArtKey = "event_art_dust_storm", Repeatable = true },
            new MainGameNarrativeMissionDef { Id = "fill_science_contract", Era = MarsEra.FrontierLanding, Kind = MainGameNarrativeMissionKind.DynamicFiller, Title = "SCIENCE BREAKTHROUGH CONTRACT", Kicker = "COLONY CONTRACT · R&D", ArtKey = "event_art_discovery", Repeatable = true },
            new MainGameNarrativeMissionDef { Id = "fill_colonist_request", Era = MarsEra.FrontierLanding, Kind = MainGameNarrativeMissionKind.DynamicFiller, Title = "COLONIST PERSONAL REQUEST", Kicker = "COLONY LIFE · CREW BEAT", ArtKey = "event_art_colonists", Repeatable = true },
        };

        public static MainGameExpeditionDef ExpeditionById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var e in Expeditions)
                if (id == e.Id || id.StartsWith(e.Id + "_")) return e;
            return null;
        }

        public static MainGameNarrativeMissionDef StoryById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var m in StoryAndPolitical)
                if (m.Id == id) return m;
            return null;
        }
    }

    public sealed partial class MainGameColony
    {
        public string ActiveNarrativeMissionId => cardFlow.activeNarrativeMissionId ?? "";
        public int CompletedNarrativeMissionCount => cardFlow.narrativeMissionsCompleted?.Count ?? 0;

        internal bool NarrativeMissionWindowValid(MainGameDecisionWindowEntry e)
        {
            if (e == null || e.Kind != MainGameEventCardKind.NarrativeMission) return false;
            string id = !string.IsNullOrEmpty(e.narrativeMissionId) ? e.narrativeMissionId : ActiveNarrativeMissionId;
            return MainGameNarrativeMissionData.StoryById(id) != null;
        }

        public string NarrativeMissionTitle(string id)
        {
            var def = MainGameNarrativeMissionData.StoryById(id);
            return def != null ? def.Title : "Colony Mission";
        }

        /// <summary>Spawns the next unoffered Expedition & Relic '!' pin for the current Age on the 3D Globe.</summary>
        internal bool TryOpenAgeExpeditionPin(int slot)
        {
            int activeTimedCount = 0;
            foreach (var a in globeAnomalies)
                if (a != null && a.isTimedOpportunity && !a.completed && !a.expired) activeTimedCount++;
            if (activeTimedCount >= 4) return false;
            globeAnomalies.RemoveAll(a => a != null && a.isTimedOpportunity && a.expired);

            cardFlow.narrativeMissionsOffered ??= new List<string>();
            MainGameExpeditionDef pick = null;
            foreach (var e in MainGameNarrativeMissionData.Expeditions)
            {
                if (e.Era != CurrentEra) continue;
                if (cardFlow.narrativeMissionsOffered.Contains(e.Id)) continue;
                pick = e;
                break;
            }
            if (pick == null) return false;

            string id = $"{pick.Id}_s{slot}";
            if (FindGlobeAnomaly(id) != null) return false;
            cardFlow.narrativeMissionsOffered.Add(pick.Id);

            int sec = pick.Sector >= 0 && pick.Sector < planetSectors.Count && planetSectors[pick.Sector].Founded ? pick.Sector : 0;
            float life = AgeEventExpiryDays(pick.ExpireDays, MainGameAgeEventData.OpportunityShare * 1.4);
            globeAnomalies.Add(new MainGameGlobeAnomalySave
            {
                id = id,
                sectorIndex = sec,
                type = (int)pick.PinType,
                name = pick.Title,
                latDeg = pick.Lat,
                lonDeg = pick.Lon,
                scanDaysTotal = pick.ScanDays,
                isTimedOpportunity = true,
                expiresDaysRemaining = life,
                rewardSummary = $"{pick.Location}: {pick.RewardSummary}"
            });

            opportunityAlertId = id;
            opportunityAlert = new MainGameGeoscapeEvent
            {
                Kind = MainGameGeoscapeEventKind.Milestone,
                Header = "EXPEDITION MISSION",
                Title = pick.Title,
                Detail = $"{pick.Location} — {pick.RewardSummary}. Scan the ! pin within {MainGameAgeEventData.Span(life)}.",
                SectorIndex = -1,
                ActionLabel = "View Expedition"
            };
            Note($"Expedition open on the Globe: {pick.Title} ({pick.Location}) — {pick.RewardSummary}.");
            return true;
        }

        /// <summary>Grants the exact reward and Chronicle record when an Expedition/Relic '!' pin finishes scanning.</summary>
        internal bool TryGrantNarrativeExpeditionReward(MainGameGlobeAnomalySave opp)
        {
            if (opp == null || string.IsNullOrEmpty(opp.id)) return false;
            var def = MainGameNarrativeMissionData.ExpeditionById(opp.id);
            if (def == null) return false;

            if (def.Minerals > 0) AddStock(MainGameResourceId.Minerals, def.Minerals);
            if (def.Iron > 0) AddStock(MainGameResourceId.Iron, def.Iron);
            if (def.Ice > 0) IceStock += def.Ice;
            if (def.Rations > 0) AdjustSiteRations(ActiveCampIndex, def.Rations);
            if (def.Satisfaction != 0) Satisfaction = Math.Clamp(Satisfaction + def.Satisfaction, 0, 100);
            if (def.Faith != 0) Faith = Math.Clamp(Faith + def.Faith, 0, 100);
            if (def.Loyalty != 0)
                for (int i = 0; i < settlementLoyalty.Length; i++) AdjustLoyalty(i, def.Loyalty);
            if (def.ResearchHours > 0f && Research != null && Research.Active != MainGameResearchId.None)
                Research.AddLabHours(def.ResearchHours, null);

            cardFlow.narrativeMissionsCompleted ??= new List<string>();
            if (!cardFlow.narrativeMissionsCompleted.Contains(def.Id))
                cardFlow.narrativeMissionsCompleted.Add(def.Id);

            RecordChronicle("Expedition", def.Title, def.ChronicleNote);
            Note($"Expedition complete: {def.Title} ({def.RewardSummary}).");
            return true;
        }

        /// <summary>Calendar year of the next scheduled Narrative / Political mission beat, or -1 if none.</summary>
        internal double NextNarrativeMissionYear()
        {
            if (!TerraformChapterActive || ContractCancelled || LivingPlanetWon) return -1;
            if (cardFlow.nextNarrativeMissionYear <= 0) return -1;
            if (CriticalYearsLeft <= SideMissionCutoff) return -1;
            return cardFlow.nextNarrativeMissionYear > CurrentYearExact ? cardFlow.nextNarrativeMissionYear : -1;
        }

        /// <summary>Short Objective Box line if an Expedition '!' pin is currently active on the Globe.</summary>
        public string ActiveExpeditionMissionLine()
        {
            for (int i = 0; i < globeAnomalies.Count; i++)
            {
                var a = globeAnomalies[i];
                if (a == null || !a.isTimedOpportunity || a.completed || a.expired) continue;
                if (MainGameNarrativeMissionData.ExpeditionById(a.id) != null)
                    return $"EXPEDITION: {a.name} · {MainGameAgeEventData.Short(a.expiresDaysRemaining)} left";
            }
            return "";
        }

        /// <summary>Ticks Narrative & Political mission cadence during Age time blocks.</summary>
        internal void AdvanceNarrativeMissions(float days)
        {
            if (!TerraformChapterActive || ContractCancelled || LivingPlanetWon || days <= 0f) return;
            if (longStepSampling || CriticalYearsLeft <= SideMissionCutoff) return;

            // Always keep 2-4 clickable Counter-Missions & Expeditions live on the 3D Mars Globe.
            EnsureGlobeMissionBoard();

            // Tighter narrative beat cadence so Ages I-V feel active (respecting single-window & peace rules).
            double spacingYears = Math.Clamp(AgePaceYears * 0.06, 1.2, 4.5);
            if (cardFlow.nextNarrativeMissionYear <= 0 || cardFlow.nextNarrativeMissionYear < AgeStartYear - 1.0)
            {
                cardFlow.nextNarrativeMissionYear = Math.Max(AgeStartYear, CurrentYearExact) + Math.Min(spacingYears * 0.40, 1.5);
                return;
            }

            if (CurrentYearExact < cardFlow.nextNarrativeMissionYear) return;

            // Never stack on top of an already-open decision window or crisis.
            if (openDecisionWindow != null || HasWindowOfKindAnywhere(MainGameEventCardKind.NarrativeMission)
                || HasWindowOfKindAnywhere(MainGameEventCardKind.StoryTurningPoint)
                || HasWindowOfKindAnywhere(MainGameEventCardKind.ColonistPetition)
                || HasWindowOfKindAnywhere(MainGameEventCardKind.RoundEvent))
            {
                cardFlow.nextNarrativeMissionYear = CurrentYearExact + Math.Max(0.25, spacingYears * 0.15);
                return;
            }

            if (TryTriggerNextNarrativeOrPoliticalMission())
            {
                cardFlow.nextNarrativeMissionYear = CurrentYearExact + spacingYears;
            }
            else
            {
                cardFlow.nextNarrativeMissionYear = CurrentYearExact + Math.Max(1.0, spacingYears * 0.5);
            }
        }

        /// <summary>
        /// Picks and opens the next Age-appropriate Narrative Mission, Political Policy Card,
        /// existing Colonist Petition / Round Event, or Repeatable Dynamic Filler.
        /// </summary>
        public bool TryTriggerNextNarrativeOrPoliticalMission()
        {
            if (!TerraformChapterActive || ContractCancelled || LivingPlanetWon) return false;
            if (HasWindowOfKindAnywhere(MainGameEventCardKind.NarrativeMission)) return false;

            cardFlow.narrativeMissionsCompleted ??= new List<string>();
            cardFlow.narrativeMissionsOffered ??= new List<string>();

            // 1. Check current Age's unoffered Narrative & Political missions in order.
            foreach (var def in MainGameNarrativeMissionData.StoryAndPolitical)
            {
                if (def.Repeatable || def.Era != CurrentEra) continue;
                if (cardFlow.narrativeMissionsCompleted.Contains(def.Id) || cardFlow.narrativeMissionsOffered.Contains(def.Id)) continue;
                if (def.Kind == MainGameNarrativeMissionKind.PoliticalCard && !PoliticalCardEligible(def.Id)) continue;
                return OpenNarrativeMissionCard(def.Id);
            }

            // 2. Weave in existing Colonist Petitions (4 cards) & Round Events (6 cards) during quiet stretches!
            if (TryOpenExistingSituationalCard()) return true;

            // 3. Rotate the 3 Repeatable Dynamic Filler Missions so long stretches never feel empty.
            string[] fillers = { "fill_supply_salvage", "fill_science_contract", "fill_colonist_request" };
            string fillerId = fillers[cardFlow.narrativeFillerCount % fillers.Length];
            cardFlow.narrativeFillerCount++;
            return OpenNarrativeMissionCard(fillerId);
        }

        bool PoliticalCardEligible(string id) => id switch
        {
            "pol_a2_governance" => MartianLawsUnlocked,
            "pol_a2_population" => MartianLawsUnlocked,
            "pol_a3_ecology" => CurrentEra >= MarsEra.AtmosphericDawn,
            "pol_a3_culture" => CurrentEra >= MarsEra.AtmosphericDawn || PlanetaryPopulation >= 1_000,
            _ => true
        };

        bool TryOpenExistingSituationalCard()
        {
            if (QuietOpen || !AgeEventsOn) return false;
            // Alternate between Colonist Petitions and Round Events so both existing decks stay lively.
            bool tryPetition = (cardFlow.narrativeFillerCount % 2) == 0;
            if (tryPetition && activePetitionId == 0)
            {
                int nextPet = (cardFlow.quietLastPetition % 4) + 1;
                cardFlow.quietLastPetition = nextPet;
                OpenQuietSide(MainGameEventCardKind.ColonistPetition, nextPet);
                return true;
            }
            if (activeRoundEventId == 0)
            {
                int nextRnd = (cardFlow.quietLastRound % 5) + 1;
                if (nextRnd == (int)MainGameRoundEventId.RivalTelemetryPing && !RivalClaimsEligible)
                    nextRnd = (int)MainGameRoundEventId.OrbitalSupplyWindow;
                cardFlow.quietLastRound = nextRnd;
                OpenQuietSide(MainGameEventCardKind.RoundEvent, nextRnd);
                return true;
            }
            return false;
        }

        /// <summary>Opens a specific Narrative, Political, or Dynamic Filler mission card in the Decision Window.</summary>
        public bool OpenNarrativeMissionCard(string missionId)
        {
            var def = MainGameNarrativeMissionData.StoryById(missionId);
            if (def == null) return false;
            cardFlow.narrativeMissionsOffered ??= new List<string>();
            if (!def.Repeatable && !cardFlow.narrativeMissionsOffered.Contains(def.Id))
                cardFlow.narrativeMissionsOffered.Add(def.Id);
            cardFlow.activeNarrativeMissionId = def.Id;

            int site = IsSiteInhabited(ActiveCampIndex) ? ActiveCampIndex : 0;
            EnqueueEventWindow(new MainGameDecisionWindowEntry
            {
                kind = (int)MainGameEventCardKind.NarrativeMission,
                siteIndex = site,
                siteName = SiteDisplayName(site),
                narrativeMissionId = def.Id,
                hasDeadline = false,
                priority = 1,
                createdWeek = Week
            });
            Note($"Mission dispatch: {def.Title}.");
            return true;
        }

        public StoryCardContent GetNarrativeMissionCardContent(string missionId)
        {
            var def = MainGameNarrativeMissionData.StoryById(missionId);
            if (def == null)
            {
                return new StoryCardContent
                {
                    Kicker = "COLONY MISSION",
                    Title = "MARTIAN DISPATCH",
                    Body = "Colony leadership awaits your direction.",
                    Status = ColonyLegacyTitle,
                    ArtKey = "event_art_discovery",
                    Choices = new List<StoryChoiceInfo>()
                };
            }

            int mats = GetStock(MainGameResourceId.Minerals);
            string ageLabel = $"{MainGameEraData.EraRoman(CurrentEra)} · Year {Year:N0}";
            var choices = new List<StoryChoiceInfo>();
            string body;

            switch (def.Id)
            {
                // ── Age I Narrative ───────────────────────────────────────────
                case "nar_a1_winter":
                    body = "Aphelion dust season has settled over the basin. Solar yields are dipping and cold snaps are straining habitat seals. How should the colony weather its first Martian winter?";
                    choices.Add(new StoryChoiceInfo { Label = "STOCKPILE RESERVES & INSULATE", Caption = "-12 Materials, +10 Satisfaction, +6 Faith. Zero emergency rationing all winter.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "TIGHTEN LUXURY RATIONS", Caption = "+15 Food, +8 Materials, -4 Satisfaction. Lean winter, full stores.", IsPrimary = false });
                    break;
                case "nar_a1_firstborn":
                    body = "A milestone no Earth sponsor predicted this soon: the first human child born on Mars is due this season. The crew asks whether to outfit a dedicated medical and nursery wing.";
                    choices.Add(new StoryChoiceInfo { Label = "BUILD MEDICAL & NURSERY WING", Caption = "-14 Materials, +14 Satisfaction, +8 Faith, +10 Loyalty. Opens a generational story arc.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "RETROFIT HABITAT BAY", Caption = "+8 Satisfaction, +4 Faith. Modest celebration while keeping construction materials free.", IsPrimary = false });
                    break;
                case "nar_a1_signal":
                    body = "Deep-Space Network confirms the next Earth supply window is delayed by six months due to a launchpad scrub. The crew can either ration comfort supplies or spin up local spare-parts fabrication.";
                    choices.Add(new StoryChoiceInfo { Label = "FABRICATE SPARE PARTS LOCALLY", Caption = "-10 Materials, +20 Iron, +10h Science, +6 Satisfaction. Builds Martian self-reliance.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "RATION LUXURIES & HOLD STOCKS", Caption = "+18 Food, +10 Materials, -3 Satisfaction. Weathers the delay safely.", IsPrimary = false });
                    break;

                // ── Age II Political Cards & Narrative ────────────────────────
                case "pol_a2_governance":
                    body = "With outposts multiplying across Mars, delegates from every dome demand a formal Governance Charter. Which political order will guide the industrial era?";
                    choices.Add(new StoryChoiceInfo { Label = "ENACT FRONTIER COUNCIL", Caption = "Sets Governance Law to Frontier Council (+10% Research speed, +8 Satisfaction stability).", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "KEEP CORPORATE MANDATE", Caption = "Sets Governance Law to Corporate Mandate (+15% Faith stability, +10% Mining output, +20 Materials).", IsPrimary = false });
                    if (CurrentEra >= MarsEra.GreenFrontier || PlanetaryPopulation >= 25_000)
                        choices.Add(new StoryChoiceInfo { Label = "PROCLAIM MARTIAN REPUBLIC", Caption = "Sets Governance Law to Martian Republic (+15% Pop growth, +10 Satisfaction stability).", IsPrimary = false });
                    break;
                case "pol_a2_population":
                    body = "Mars needs builders, scientists, and families to carry terraforming across generations. The Civic Assembly puts three population policies on the ballot.";
                    choices.Add(new StoryChoiceInfo { Label = "PIONEER FAMILY STIPEND", Caption = "Enacts Pioneer Family Stipend (+25% Population growth & Mars-born rate, +6 Satisfaction).", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "MERIT GUILDS", Caption = "Enacts Merit Guilds (+20% Research speed, +10% Building lifespan, +15 Materials).", IsPrimary = false });
                    choices.Add(new StoryChoiceInfo { Label = "FRONTIER DUTY", Caption = "Enacts Frontier Duty (Balanced baseline, +20 Food, +6 Faith).", IsPrimary = false });
                    break;
                case "nar_a2_railline":
                    body = "Surveyors have charted a graded corridor linking our frontier camps. Laying a pressurized mag-rail and rover highway will slash travel hazards and unite the settlements.";
                    choices.Add(new StoryChoiceInfo { Label = "BUILD PRESSURIZED MAG-RAIL", Caption = "-22 Materials, +12 Satisfaction, +10 Loyalty, +35 Iron throughput.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "MARK GRADED ROVER HIGHWAY", Caption = "-8 Materials, +6 Satisfaction, +15 Materials convoy savings.", IsPrimary = false });
                    choices.Add(new StoryChoiceInfo { Label = "MARK TEMPORARY ROVER TRAIL", Caption = "Free. Mark a temporary trail between camps; no road is built.", IsPrimary = false });
                    break;
                case "nar_a2_earthtax":
                    body = "Earth sponsors want exclusive shipments of rare Martian deuterium and isotopes in exchange for priority colonist shuttles. Local councils call it 'Earth's Tax.'";
                    choices.Add(new StoryChoiceInfo { Label = "NEGOTIATE BALANCED TRADE", Caption = "+25 Materials, +20 Food, +6 Faith. Keeps Earth shuttles flowing on fair terms.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "PUSH FOR SELF-SUFFICIENCY", Caption = "+12 Satisfaction, +12 Loyalty, -6 Faith. Keeps Martian isotopes on Mars.", IsPrimary = false });
                    break;
                case "nar_a2_meltwater":
                    body = "A sudden spring thaw sent Mars's first liquid meltwater stream cascading across a low-lying haul road. Engineers can divert it into Mars's first open reservoir or reinforce the road.";
                    choices.Add(new StoryChoiceInfo { Label = "CARVE FIRST RESERVOIR", Caption = "-14 Materials, +75 Ice/Water reserve, +10 Satisfaction, +12h Science.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "REINFORCE CULVERT & ROAD", Caption = "+20 Materials salvaged, +35 Ice, +4 Satisfaction.", IsPrimary = false });
                    break;

                // ── Age III Political Cards & Narrative ───────────────────────
                case "nar_a3_namingsea":
                    body = "Shorelines are taking shape across the northern lowlands. Colonists across every settlement want a planet-wide referendum to name Mars's first sea.";
                    choices.Add(new StoryChoiceInfo { Label = "BOREALIS SEA (SCIENTIFIC)", Caption = "+20h Science, +8 Satisfaction, +6 Faith. Honors the classic planetary charts.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "NEW PACIFIC (PIONEER VOTE)", Caption = "+14 Satisfaction, +10 Loyalty. Celebrates the families who built the coast.", IsPrimary = false });
                    break;
                case "pol_a3_ecology":
                    body = "As liquid water and early lichens transform the surface, Mars must choose an Ecological Doctrine for the coming centuries.";
                    choices.Add(new StoryChoiceInfo { Label = "BALANCED STEWARDSHIP", Caption = "Enacts Balanced Stewardship (+10% Building lifespan, +10% Plant/Soil rate).", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "HEAVY INDUSTRIAL PUSH", Caption = "Enacts Heavy Industrial Push (+20% Megaproject & Mining speed, +35 Materials, -5 Satisfaction).", IsPrimary = false });
                    if (CurrentEra >= MarsEra.GreenFrontier)
                        choices.Add(new StoryChoiceInfo { Label = "DEEP ECOLOGY COVENANT", Caption = "Enacts Deep Ecology Covenant (+25% Plant/Oxygen rate, +8 Satisfaction stability).", IsPrimary = false });
                    break;
                case "nar_a3_mudslide":
                    body = "Mars's first true rainstorms are softening ancient dust slopes and destabilizing canyon roads. Civil engineers await orders.";
                    choices.Add(new StoryChoiceInfo { Label = "TERRACE & REINFORCE CANYONS", Caption = "-18 Materials, +10 Satisfaction, +8 Loyalty. Protects every settlement corridor.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "REROUTE TO HIGH RIDGES", Caption = "+15 Materials, -4 Satisfaction. Cheap fix, longer commutes.", IsPrimary = false });
                    break;
                case "pol_a3_culture":
                    body = "Mars's first universities, theatres, and civic halls are opening. Which cultural ethos will define Martian civilization?";
                    choices.Add(new StoryChoiceInfo { Label = "MARTIAN UNIVERSITY", Caption = "Enacts Martian University (+25% Research speed, +15h Science).", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "RED HORIZON ARTS", Caption = "Enacts Red Horizon Arts (+10 Satisfaction stability, +15% District growth).", IsPrimary = false });
                    choices.Add(new StoryChoiceInfo { Label = "COMMONS SOLIDARITY", Caption = "Enacts Commons Solidarity (+12% Building lifespan, +8 Satisfaction stability).", IsPrimary = false });
                    break;
                case "nar_a3_thesplit":
                    body = "A vocal Red Mars preservation faction is petitioning to spare a historic red-rock crater from the rising watershed. Green Mars terraformers argue the basin is vital for humidity.";
                    choices.Add(new StoryChoiceInfo { Label = "PROTECT AS HERITAGE PARK", Caption = "-12 Materials, +14 Satisfaction, +10 Loyalty. Unites Red and Green factions.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "FLOOD FOR FULL HYDROSPHERE", Caption = "+40 Ice, +20 Materials, -6 Satisfaction, +8 Faith. Full speed toward Green Mars.", IsPrimary = false });
                    break;

                // ── Age IV Narrative ──────────────────────────────────────────
                case "nar_a4_moss":
                    body = "An engineered hardy moss strain is thriving so fast in the damp lowlands that it is crowding out slower tundra pines. Ecologists propose two interventions.";
                    choices.Add(new StoryChoiceInfo { Label = "DEPLOY BIOLOGICAL CHECK", Caption = "-16 Materials, +22h Science, +8 Satisfaction. Protects young pine forests.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "ADAPT BIOME & HARVEST MOSS", Caption = "+40 Food, +25 Materials, +4 Satisfaction. Turns the surge into biomass feedstock.", IsPrimary = false });
                    break;
                case "nar_a4_dome":
                    body = "With pressure high enough for mask-only walks, the original Age I buried habitat is ready to be decommissioned. Citizens ask what should become of the first dome.";
                    choices.Add(new StoryChoiceInfo { Label = "HERITAGE MONUMENT & MUSEUM", Caption = "-10 Materials, +15 Satisfaction, +10 Faith, +10 Loyalty. Preserves Landing Basin's birthplace.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "RECYCLE ALLOY INTO NEW DISTRICTS", Caption = "+55 Materials, +40 Iron, -3 Satisfaction. Practical reuse for growing cities.", IsPrimary = false });
                    break;
                case "nar_a4_charter":
                    body = "Across forests, coasts, and highland cities, Martian population has crossed a historic threshold. Delegates convene to ratify the planetary constitution: The Martian Charter.";
                    choices.Add(new StoryChoiceInfo { Label = "RATIFY FEDERAL PLANETARY CHARTER", Caption = "+14 Satisfaction, +12 Faith, +12 Loyalty across all settlements.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "SCIENTIFIC STEWARDSHIP CHARTER", Caption = "+30h Science, +10 Faith, +30 Materials. Anchors Mars in ecological science.", IsPrimary = false });
                    break;

                // ── Age V Narrative ───────────────────────────────────────────
                case "nar_a5_overshoot":
                    body = "Millennial warming is running slightly hot over the equatorial belt. Atmospheric stewards recommend decommissioning legacy GHG plants and tuning high-altitude cloud albedo.";
                    choices.Add(new StoryChoiceInfo { Label = "BALANCE ALBEDO & RETIRE LEGACY GHG", Caption = "-20 Materials, +14 Satisfaction, +12 Faith, +20h Science. Locks in a temperate climate.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "CONVERT PLANTS TO CARBON BANKS", Caption = "+45 Materials, +8 Satisfaction. Recycles legacy industry for stewardship.", IsPrimary = false });
                    break;
                case "nar_a5_festival":
                    body = "Breathable air covers the valleys. For the first time in human history, colonists gather to step outside under an open Martian sky with no suit and no mask.";
                    choices.Add(new StoryChoiceInfo { Label = "PLANET-WIDE OPEN-SKY FESTIVAL", Caption = "+18 Satisfaction, +14 Faith, +15 Loyalty everywhere. Recorded forever in the Chronicle.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "COMMEMORATE THE PIONEERS", Caption = "+12 Satisfaction, +16 Faith, +30 Materials endowment.", IsPrimary = false });
                    break;
                case "nar_a5_torch":
                    body = "Mars is alive. Now Martian shipwrights at Deimos propose launching a seed ship to carry Martian terraforming science to the next frontier.";
                    choices.Add(new StoryChoiceInfo { Label = "LAUNCH THE SEED SHIP", Caption = "-25 Materials, +18 Faith, +16 Satisfaction, +15 Loyalty. Mars passes the torch.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "ENDOW MILLENNIAL STEWARDSHIP", Caption = "+50 Materials, +12 Satisfaction, +10 Faith. Focuses every resource on Mars's future.", IsPrimary = false });
                    break;

                // ── Repeatable Dynamic Fillers ────────────────────────────────
                case "fill_supply_salvage":
                    body = "Orbital radar tracked a stray cargo pod drifting downrange before an incoming dust front. A quick rover sortie can recover its payload before the sands bury it.";
                    choices.Add(new StoryChoiceInfo { Label = "DISPATCH RECOVERY ROVER", Caption = "+35 Materials, +25 Iron, +20 Ice. Clean salvage before the dust hits.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "BEAM TELEMETRY TO OUTPOSTS", Caption = "+20 Materials, +15 Food, +5 Satisfaction. Shares the haul across camps.", IsPrimary = false });
                    break;
                case "fill_science_contract":
                    body = "Colony researchers want field-test clearance for a new crop cultivar, autonomous drone firmware, and dust-filter membrane. A modest material grant will accelerate our labs.";
                    choices.Add(new StoryChoiceInfo { Label = "FUND FIELD TRIALS", Caption = "-10 Materials, +20h Science, +6 Satisfaction. Permanent R&D momentum.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "RUN SIMULATIONS ONLY", Caption = "+8h Science, +12 Materials saved. Lower yield, zero cost.", IsPrimary = false });
                    break;
                default: // fill_colonist_request
                    int beat = cardFlow.narrativeFillerCount % 3;
                    body = beat == 0
                        ? "An astrophysicist at the lab asks for a spare mirror blank to build an amateur dome telescope for the crew's night-sky club."
                        : beat == 1
                        ? "A veteran rover engineer asks for a small corner workshop to restore antique Age I tools and mentor junior mechanics."
                        : "A hydroponics botanist found heirloom Earth tomato and basil seeds in a locker and asks for one spare planter rack.";
                    choices.Add(new StoryChoiceInfo { Label = "GRANT THE REQUEST", Caption = "-8 Materials, +10 Satisfaction, +6 Faith, +6 Loyalty. Crew morale rises.", IsPrimary = true });
                    choices.Add(new StoryChoiceInfo { Label = "PROMISE NEXT SUPPLY CYCLE", Caption = "+4 Satisfaction, +8 Materials kept in reserve.", IsPrimary = false });
                    break;
            }

            for (int i = 0; i < choices.Count; i++)
            {
                var ch = choices[i];
                ch.MaterialCost = NarrativeMaterialCost(def.Id, i);
                if (ch.MaterialCost > 0 && mats < ch.MaterialCost)
                    ch.DisabledReason = NarrativeMaterialShortfall(ch.MaterialCost, mats);
                choices[i] = ch;
            }

            return new StoryCardContent
            {
                Kicker = def.Kicker,
                Title = def.Title,
                Body = body,
                Status = $"{ageLabel} · {ColonyLegacyTitle}",
                ArtKey = def.ArtKey,
                Choices = choices
            };
        }

        // Shared by the decision window and the resolver so displayed and charged costs always agree.
        public static int NarrativeMaterialCost(string missionId, int choice)
        {
            switch (missionId)
            {
                case "nar_a1_winter" when choice == 0: return 12;
                case "nar_a1_firstborn" when choice == 0: return 14;
                case "nar_a1_signal" when choice == 0: return 10;
                case "nar_a2_railline" when choice == 0: return 22;
                case "nar_a2_railline" when choice == 1: return 8;
                case "nar_a2_meltwater" when choice == 0: return 14;
                case "nar_a3_mudslide" when choice == 0: return 18;
                case "nar_a3_thesplit" when choice == 0: return 12;
                case "nar_a4_moss" when choice == 0: return 16;
                case "nar_a4_dome" when choice == 0: return 10;
                case "nar_a5_overshoot" when choice == 0: return 20;
                case "nar_a5_torch" when choice == 0: return 25;
                case "fill_science_contract" when choice == 0: return 10;
                case "fill_colonist_request" when choice == 0: return 8;
                default: return 0;
            }
        }

        static string NarrativeMaterialShortfall(int need, int have) => $"Need {need} Mat, have {have}";

        public bool ResolveNarrativeMissionChoice(string missionId, int choice, out string outcome)
        {
            outcome = "";
            string id = !string.IsNullOrEmpty(missionId) ? missionId : ActiveNarrativeMissionId;
            var def = MainGameNarrativeMissionData.StoryById(id);
            if (def == null) { outcome = "No active mission."; return false; }
            id = def.Id;

            var card = GetNarrativeMissionCardContent(id);
            if (choice < 0 || choice >= card.Choices.Count) { outcome = "Invalid choice."; return false; }
            if (!string.IsNullOrEmpty(card.Choices[choice].DisabledReason))
            {
                outcome = card.Choices[choice].DisabledReason;
                return false;
            }
            int materialCost = NarrativeMaterialCost(id, choice);
            if (materialCost > 0 && !TrySpendStock(MainGameResourceId.Minerals, materialCost))
            {
                outcome = NarrativeMaterialShortfall(materialCost, GetStock(MainGameResourceId.Minerals));
                return false;
            }

            void BoostLoyalty(int d) { for (int i = 0; i < settlementLoyalty.Length; i++) AdjustLoyalty(i, d); }
            void AddResearch(float hrs) { if (Research != null && Research.Active != MainGameResearchId.None) Research.AddLabHours(hrs, null); }

            switch (id)
            {
                case "nar_a1_winter":
                    if (choice == 0) { Satisfaction = Math.Clamp(Satisfaction + 10, 0, 100); Faith = Math.Clamp(Faith + 6, 0, 100); outcome = "Insulated habitats and weathered the first Martian winter with zero rationing."; }
                    else { AdjustSiteRations(ActiveCampIndex, 15); AddStock(MainGameResourceId.Minerals, 8); Satisfaction = Math.Clamp(Satisfaction - 4, 0, 100); outcome = "Tightened luxury rations and preserved colony stores through winter."; }
                    break;
                case "nar_a1_firstborn":
                    if (choice == 0) { Satisfaction = Math.Clamp(Satisfaction + 14, 0, 100); Faith = Math.Clamp(Faith + 8, 0, 100); BoostLoyalty(10); outcome = "Built Mars's first medical and nursery wing to welcome the first Martian-born child."; }
                    else { Satisfaction = Math.Clamp(Satisfaction + 8, 0, 100); Faith = Math.Clamp(Faith + 4, 0, 100); outcome = "Welcomed the first Martian-born child in a retrofitted habitat bay."; }
                    break;
                case "nar_a1_signal":
                    if (choice == 0) { AddStock(MainGameResourceId.Iron, 20); AddResearch(10f); Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100); outcome = "Fabricated spare parts locally during the Earth launch delay."; }
                    else { AdjustSiteRations(ActiveCampIndex, 18); AddStock(MainGameResourceId.Minerals, 10); Satisfaction = Math.Clamp(Satisfaction - 3, 0, 100); outcome = "Rationed comfort supplies until the delayed Earth window arrived."; }
                    break;

                case "pol_a2_governance":
                    if (choice == 0) { TrySetGovernanceLaw(GovernanceLaw.FrontierCouncil, out outcome); Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100); }
                    else if (choice == 1) { TrySetGovernanceLaw(GovernanceLaw.CorporateMandate, out outcome); AddStock(MainGameResourceId.Minerals, 20); Faith = Math.Clamp(Faith + 6, 0, 100); }
                    else { TrySetGovernanceLaw(GovernanceLaw.MartianRepublic, out outcome); Satisfaction = Math.Clamp(Satisfaction + 10, 0, 100); }
                    break;
                case "pol_a2_population":
                    if (choice == 0) { TrySetPopulationLaw(PopulationLaw.PioneerFamilyStipend, out outcome); Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100); }
                    else if (choice == 1) { TrySetPopulationLaw(PopulationLaw.MeritGuilds, out outcome); AddStock(MainGameResourceId.Minerals, 15); }
                    else { TrySetPopulationLaw(PopulationLaw.FrontierDuty, out outcome); AdjustSiteRations(ActiveCampIndex, 20); Faith = Math.Clamp(Faith + 6, 0, 100); }
                    break;
                case "nar_a2_railline":
                    if (choice == 0) { AddStock(MainGameResourceId.Iron, 35); Satisfaction = Math.Clamp(Satisfaction + 12, 0, 100); BoostLoyalty(10); outcome = "Connected Martian outposts with a pressurized mag-rail corridor."; }
                    else if (choice == 1) { AddStock(MainGameResourceId.Minerals, 15); Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100); outcome = "Graded a marked rover highway linking the frontier camps."; }
                    else { outcome = "Marked a free temporary rover trail between the frontier camps."; }
                    break;
                case "nar_a2_earthtax":
                    if (choice == 0) { AddStock(MainGameResourceId.Minerals, 25); AdjustSiteRations(ActiveCampIndex, 20); Faith = Math.Clamp(Faith + 6, 0, 100); outcome = "Negotiated balanced isotope trade terms with Earth sponsors."; }
                    else { Satisfaction = Math.Clamp(Satisfaction + 12, 0, 100); BoostLoyalty(12); Faith = Math.Clamp(Faith - 6, 0, 100); outcome = "Rejected Earth's isotope tax and committed Mars to self-sufficiency."; }
                    break;
                case "nar_a2_meltwater":
                    if (choice == 0) { IceStock += 75; Satisfaction = Math.Clamp(Satisfaction + 10, 0, 100); AddResearch(12f); outcome = "Diverted Mars's first meltwater stream into a permanent reservoir."; }
                    else { AddStock(MainGameResourceId.Minerals, 20); IceStock += 35; Satisfaction = Math.Clamp(Satisfaction + 4, 0, 100); outcome = "Reinforced the haul road culverts and captured runoff ice."; }
                    break;

                case "nar_a3_namingsea":
                    if (choice == 0) { AddResearch(20f); Satisfaction = Math.Clamp(Satisfaction + 8, 0, 100); Faith = Math.Clamp(Faith + 6, 0, 100); outcome = "Named Mars's rising northern ocean the Borealis Sea."; }
                    else { Satisfaction = Math.Clamp(Satisfaction + 14, 0, 100); BoostLoyalty(10); outcome = "Colonists voted to name Mars's first ocean the New Pacific."; }
                    break;
                case "pol_a3_ecology":
                    if (choice == 0) { TrySetEcologyLaw(EcologyLaw.BalancedStewardship, out outcome); Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100); }
                    else if (choice == 1) { TrySetEcologyLaw(EcologyLaw.HeavyIndustrialPush, out outcome); AddStock(MainGameResourceId.Minerals, 35); Satisfaction = Math.Clamp(Satisfaction - 5, 0, 100); }
                    else { TrySetEcologyLaw(EcologyLaw.DeepEcologyCovenant, out outcome); Satisfaction = Math.Clamp(Satisfaction + 8, 0, 100); }
                    break;
                case "nar_a3_mudslide":
                    if (choice == 0) { Satisfaction = Math.Clamp(Satisfaction + 10, 0, 100); BoostLoyalty(8); outcome = "Terraced and reinforced canyon corridors against Mars's first rains."; }
                    else { AddStock(MainGameResourceId.Minerals, 15); Satisfaction = Math.Clamp(Satisfaction - 4, 0, 100); outcome = "Rerouted canyon freight along higher basalt ridges."; }
                    break;
                case "pol_a3_culture":
                    if (choice == 0) { TrySetCultureLaw(CultureLaw.MartianUniversity, out outcome); AddResearch(15f); }
                    else if (choice == 1) { TrySetCultureLaw(CultureLaw.RedHorizonArts, out outcome); Satisfaction = Math.Clamp(Satisfaction + 8, 0, 100); }
                    else { TrySetCultureLaw(CultureLaw.CommonsSolidarity, out outcome); Satisfaction = Math.Clamp(Satisfaction + 8, 0, 100); }
                    break;
                case "nar_a3_thesplit":
                    if (choice == 0) { Satisfaction = Math.Clamp(Satisfaction + 14, 0, 100); BoostLoyalty(10); outcome = "Protected the historic crater as a Red Mars heritage park."; }
                    else { IceStock += 40; AddStock(MainGameResourceId.Minerals, 20); Satisfaction = Math.Clamp(Satisfaction - 6, 0, 100); Faith = Math.Clamp(Faith + 8, 0, 100); outcome = "Flooded the basin to accelerate Green Mars's hydrosphere."; }
                    break;

                case "nar_a4_moss":
                    if (choice == 0) { AddResearch(22f); Satisfaction = Math.Clamp(Satisfaction + 8, 0, 100); outcome = "Deployed a biological check to protect Mars's young pine forests."; }
                    else { AdjustSiteRations(ActiveCampIndex, 40); AddStock(MainGameResourceId.Minerals, 25); Satisfaction = Math.Clamp(Satisfaction + 4, 0, 100); outcome = "Harvested the hardy moss surge as colony biomass feedstock."; }
                    break;
                case "nar_a4_dome":
                    if (choice == 0) { Satisfaction = Math.Clamp(Satisfaction + 15, 0, 100); Faith = Math.Clamp(Faith + 10, 0, 100); BoostLoyalty(10); outcome = "Preserved the original Age I buried habitat as a Martian heritage monument."; }
                    else { AddStock(MainGameResourceId.Minerals, 55); AddStock(MainGameResourceId.Iron, 40); Satisfaction = Math.Clamp(Satisfaction - 3, 0, 100); outcome = "Recycled the Age I habitat alloys into expanding open-air districts."; }
                    break;
                case "nar_a4_charter":
                    if (choice == 0) { Satisfaction = Math.Clamp(Satisfaction + 14, 0, 100); Faith = Math.Clamp(Faith + 12, 0, 100); BoostLoyalty(12); outcome = "Ratified the Federal Martian Charter across all settlements."; }
                    else { AddResearch(30f); Faith = Math.Clamp(Faith + 10, 0, 100); AddStock(MainGameResourceId.Minerals, 30); outcome = "Ratified the Scientific Stewardship Charter of Mars."; }
                    break;

                case "nar_a5_overshoot":
                    if (choice == 0) { Satisfaction = Math.Clamp(Satisfaction + 14, 0, 100); Faith = Math.Clamp(Faith + 12, 0, 100); AddResearch(20f); outcome = "Retired legacy GHG factories and tuned cloud albedo for a temperate Mars."; }
                    else { AddStock(MainGameResourceId.Minerals, 45); Satisfaction = Math.Clamp(Satisfaction + 8, 0, 100); outcome = "Converted legacy GHG facilities into planetary carbon banks."; }
                    break;
                case "nar_a5_festival":
                    if (choice == 0) { Satisfaction = Math.Clamp(Satisfaction + 18, 0, 100); Faith = Math.Clamp(Faith + 14, 0, 100); BoostLoyalty(15); outcome = "Celebrated Mars's first unsuited, mask-free outdoor festival."; }
                    else { Satisfaction = Math.Clamp(Satisfaction + 12, 0, 100); Faith = Math.Clamp(Faith + 16, 0, 100); AddStock(MainGameResourceId.Minerals, 30); outcome = "Honored the pioneers of Ages I-V under an open Martian sky."; }
                    break;
                case "nar_a5_torch":
                    if (choice == 0) { Faith = Math.Clamp(Faith + 18, 0, 100); Satisfaction = Math.Clamp(Satisfaction + 16, 0, 100); BoostLoyalty(15); outcome = "Launched Mars's first seed ship to terraform the next frontier."; }
                    else { AddStock(MainGameResourceId.Minerals, 50); Satisfaction = Math.Clamp(Satisfaction + 12, 0, 100); Faith = Math.Clamp(Faith + 10, 0, 100); outcome = "Endowed Millennial Atmospheric Stewardship for generations to come."; }
                    break;

                case "fill_supply_salvage":
                    if (choice == 0) { AddStock(MainGameResourceId.Minerals, 35); AddStock(MainGameResourceId.Iron, 25); IceStock += 20; outcome = "Recovered the stray cargo pod (+35 Materials, +25 Iron, +20 Ice)."; }
                    else { AddStock(MainGameResourceId.Minerals, 20); AdjustSiteRations(ActiveCampIndex, 15); Satisfaction = Math.Clamp(Satisfaction + 5, 0, 100); outcome = "Shared salvaged supplies across Martian outposts."; }
                    break;
                case "fill_science_contract":
                    if (choice == 0) { AddResearch(20f); Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100); outcome = "Completed field trials (+20h Science, +6 Satisfaction)."; }
                    else { AddResearch(8f); AddStock(MainGameResourceId.Minerals, 12); outcome = "Ran lab simulations (+8h Science, +12 Materials saved)."; }
                    break;
                default:
                    if (choice == 0) { Satisfaction = Math.Clamp(Satisfaction + 10, 0, 100); Faith = Math.Clamp(Faith + 6, 0, 100); BoostLoyalty(6); outcome = "Granted the crew's personal request (+10 Satisfaction, +6 Faith, +6 Loyalty)."; }
                    else { Satisfaction = Math.Clamp(Satisfaction + 4, 0, 100); AddStock(MainGameResourceId.Minerals, 8); outcome = "Scheduled the request for the next supply cycle (+4 Satisfaction)."; }
                    break;
            }

            cardFlow.narrativeMissionsCompleted ??= new List<string>();
            if (!def.Repeatable && !cardFlow.narrativeMissionsCompleted.Contains(def.Id))
                cardFlow.narrativeMissionsCompleted.Add(def.Id);
            cardFlow.activeNarrativeMissionId = "";

            string cat = def.Kind == MainGameNarrativeMissionKind.PoliticalCard ? "Politics"
                : def.Kind == MainGameNarrativeMissionKind.DynamicFiller ? "Contract" : "Mission";
            RecordChronicle(cat, def.Title, outcome);
            Note(outcome);
            return true;
        }

        // ════════════════════════════════════════════════════════════════════════════════
        // HGW-421: Zero Company / XCOM 2 Globe Counter-Mission (Dark Event) Board
        // Maintains 2-4 live clickable pins on the 3D Mars Globe at once (Counter-Missions
        // + Expeditions/Salvage) with clear Intel Reports: If Ignored vs If Countered.
        // ════════════════════════════════════════════════════════════════════════════════

        public sealed class MainGameCounterMissionDef
        {
            public string Id;
            public int Category; // 0 = Impending Disaster, 1 = Political Flashpoint, 2 = Rival / Colony Threat
            public string Title;
            public string Brief;
            public int Sector;
            public float Lat;
            public float Lon;
            public float ScanDays;
            public float ExpireDays;
            public MainGameGlobeAnomalyType PinType;
            public string IfIgnored;
            public string IfCountered;
            public int RewardMinerals, RewardIron, RewardIce, RewardRations, RewardSat, RewardFaith, RewardLoyalty;
            public float RewardScienceHours, RewardCosmicDoseDelta;
            public int PenaltyMinerals, PenaltyIce, PenaltyRations, PenaltySat, PenaltyFaith, PenaltyLoyalty;
            public float PenaltyCosmicDose;
        }

        public static string CounterCategoryLabel(int category) => category switch
        {
            0 => "IMPENDING DISASTER",
            1 => "POLITICAL FLASHPOINT",
            _ => "RIVAL / COLONY THREAT"
        };

        public static readonly MainGameCounterMissionDef[] CounterMissions =
        {
            new MainGameCounterMissionDef
            {
                Id = "cm_dust_front", Category = 0, Title = "Dust Storm Front Building",
                Brief = "Orbital radar tracks a fast dust wall bearing down on exposed solar arrays and radiators.",
                Sector = 0, Lat = 22.4f, Lon = 36.2f, ScanDays = 9f, ExpireDays = 36f, PinType = MainGameGlobeAnomalyType.RegolithCache,
                IfIgnored = "Dust storm wears generators (-14 Materials, -4 Satisfaction)",
                IfCountered = "Storm baffles deployed (+18 Materials, +6h Science, +3 Satisfaction)",
                RewardMinerals = 18, RewardScienceHours = 6f, RewardSat = 3,
                PenaltyMinerals = 14, PenaltySat = 4
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_solar_flare", Category = 0, Title = "Solar Flare Shielding Run",
                Brief = "A coronal mass ejection is forecast to graze Mars; field relays need emergency Faraday shielding.",
                Sector = 2, Lat = 34.5f, Lon = -44.0f, ScanDays = 10f, ExpireDays = 40f, PinType = MainGameGlobeAnomalyType.OreVein,
                IfIgnored = "Flare surges unshielded grids (-12 Materials, +12d cosmic dose)",
                IfCountered = "Faraday shielding online (+10h Science, -15d cosmic dose, +4 Satisfaction)",
                RewardScienceHours = 10f, RewardCosmicDoseDelta = -15f, RewardSat = 4,
                PenaltyMinerals = 12, PenaltyCosmicDose = 12f
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_aquifer_fault", Category = 0, Title = "Aquifer Fault Stabilization",
                Brief = "Seismic tremors opened a fracture near a buried ice pocket supplying colony wells.",
                Sector = 1, Lat = -16.8f, Lon = -62.5f, ScanDays = 10f, ExpireDays = 42f, PinType = MainGameGlobeAnomalyType.SubsurfaceIceAquifer,
                IfIgnored = "Subsurface fault leaks ice reserves (-20 Ice, -4 Satisfaction)",
                IfCountered = "Fault grouted & tapped (+35 Ice, +12 Materials, +6h Science)",
                RewardIce = 35, RewardMinerals = 12, RewardScienceHours = 6f,
                PenaltyIce = 20, PenaltySat = 4
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_thermal_seal", Category = 0, Title = "Thermal Seal Inspection",
                Brief = "A deep night cold snap threatens brittle radiator gaskets across outlying relay stations.",
                Sector = 3, Lat = -31.0f, Lon = 76.0f, ScanDays = 9f, ExpireDays = 38f, PinType = MainGameGlobeAnomalyType.GeothermalVent,
                IfIgnored = "Cold snap cracks radiator seals (-16 Materials, -5 Satisfaction)",
                IfCountered = "Seals reinforced ahead of freeze (+15 Materials, +8h Science, +4 Satisfaction)",
                RewardMinerals = 15, RewardScienceHours = 8f, RewardSat = 4,
                PenaltyMinerals = 16, PenaltySat = 5
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_polar_thaw", Category = 0, Title = "Polar Thaw Damming",
                Brief = "Seasonal sublimation is undercutting a polar survey corridor and storage cache.",
                Sector = 0, Lat = 74.0f, Lon = -24.0f, ScanDays = 11f, ExpireDays = 46f, PinType = MainGameGlobeAnomalyType.SubsurfaceIceAquifer,
                IfIgnored = "Meltwater surge undercuts pads (-18 Materials, -5 Satisfaction)",
                IfCountered = "Retention dikes built (+40 Ice, +14 Materials, +6h Science)",
                RewardIce = 40, RewardMinerals = 14, RewardScienceHours = 6f,
                PenaltyMinerals = 18, PenaltySat = 5
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_earth_audit", Category = 1, Title = "Earth Sponsor Audit",
                Brief = "Earth consortium auditors demand on-site telemetry verification before the next supply cycle.",
                Sector = 0, Lat = 11.2f, Lon = 62.0f, ScanDays = 8f, ExpireDays = 34f, PinType = MainGameGlobeAnomalyType.RegolithCache,
                IfIgnored = "Sponsors freeze stipend (-8 Satisfaction, -6 Loyalty)",
                IfCountered = "Clean audit boosts backing (+25 Materials, +6 Satisfaction, +8 Loyalty)",
                RewardMinerals = 25, RewardSat = 6, RewardLoyalty = 8,
                PenaltySat = 8, PenaltyLoyalty = 6
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_outpost_autonomy", Category = 1, Title = "Outpost Autonomy Rally",
                Brief = "Outpost delegates are convening to demand local charter representation.",
                Sector = 2, Lat = 18.0f, Lon = -92.0f, ScanDays = 10f, ExpireDays = 42f, PinType = MainGameGlobeAnomalyType.LavaTubeCavern,
                IfIgnored = "Delegates threaten work slowdown (-10 Satisfaction, -5 Faith)",
                IfCountered = "Local council charter ratified (+8 Satisfaction, +6 Faith, +10h Science)",
                RewardSat = 8, RewardFaith = 6, RewardScienceHours = 10f,
                PenaltySat = 10, PenaltyFaith = 5
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_labor_dispute", Category = 1, Title = "Labor Shift Dispute",
                Brief = "Heavy hauling crews are calling for an immediate shift-rotation review.",
                Sector = 1, Lat = -8.5f, Lon = -18.0f, ScanDays = 8f, ExpireDays = 36f, PinType = MainGameGlobeAnomalyType.OreVein,
                IfIgnored = "Crew slowdown stalls output (-9 Satisfaction, -10 Materials)",
                IfCountered = "Shift rotation signed (+7 Satisfaction, +15 Materials)",
                RewardSat = 7, RewardMinerals = 15,
                PenaltySat = 9, PenaltyMinerals = 10
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_red_mars_protest", Category = 1, Title = "Red Mars Protest",
                Brief = "Preservationist scientists are staging a sit-in near a planned terraforming bore site.",
                Sector = 3, Lat = -24.5f, Lon = 122.0f, ScanDays = 9f, ExpireDays = 40f, PinType = MainGameGlobeAnomalyType.GeothermalVent,
                IfIgnored = "Pickets stall public support (-8 Satisfaction, -5 Faith)",
                IfCountered = "Heritage preserve designated (+6 Satisfaction, +8 Faith, +10h Science)",
                RewardSat = 6, RewardFaith = 8, RewardScienceHours = 10f,
                PenaltySat = 8, PenaltyFaith = 5
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_helios_jam", Category = 2, Title = "Helios Telemetry Jam",
                Brief = "Helios beacons are flooding regional survey bands with broadband interference.",
                Sector = 2, Lat = 4.0f, Lon = -118.0f, ScanDays = 9f, ExpireDays = 38f, PinType = MainGameGlobeAnomalyType.OreVein,
                IfIgnored = "Survey uplinks scrambled (-5 Satisfaction, -12 Materials)",
                IfCountered = "Counter-beacons lock signal (+18h Science, +20 Materials, +5 Faith)",
                RewardScienceHours = 18f, RewardMinerals = 20, RewardFaith = 5,
                PenaltySat = 5, PenaltyMinerals = 12
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_convoy_intercept", Category = 2, Title = "Supply Convoy Intercept",
                Brief = "A dust-stranded unmanned cargo sled sits in contested terrain with vital supplies.",
                Sector = 1, Lat = -20.0f, Lon = 14.0f, ScanDays = 8f, ExpireDays = 34f, PinType = MainGameGlobeAnomalyType.RegolithCache,
                IfIgnored = "Lost transit cache delays supplies (-18 Materials, -15 Ice)",
                IfCountered = "Convoy escorted & salvaged (+30 Materials, +25 Ice, +5 Satisfaction)",
                RewardMinerals = 30, RewardIce = 25, RewardSat = 5,
                PenaltyMinerals = 18, PenaltyIce = 15
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_orbital_race", Category = 2, Title = "Orbital Salvage Race",
                Brief = "A deorbited supply pod landed intact — rival recovery teams are already moving toward it.",
                Sector = 0, Lat = 28.0f, Lon = 108.0f, ScanDays = 9f, ExpireDays = 36f, PinType = MainGameGlobeAnomalyType.OreVein,
                IfIgnored = "Rivals claim high-value pod (-6 Satisfaction, -5 Faith)",
                IfCountered = "Crew secures pod first (+30 Iron, +25 Materials, +8h Science)",
                RewardIron = 30, RewardMinerals = 25, RewardScienceHours = 8f,
                PenaltySat = 6, PenaltyFaith = 5
            },
            new MainGameCounterMissionDef
            {
                Id = "cm_blight_contain", Category = 2, Title = "Blight Containment",
                Brief = "A mutated greenhouse fungus was detected in seed stock heading for outlying habitats.",
                Sector = 3, Lat = -12.0f, Lon = 148.0f, ScanDays = 9f, ExpireDays = 38f, PinType = MainGameGlobeAnomalyType.LavaTubeCavern,
                IfIgnored = "Spore blight spoils rations (-20 Rations, -6 Satisfaction)",
                IfCountered = "Quarantine & sterile seed swap (+25 Rations, +12h Science, +4 Satisfaction)",
                RewardRations = 25, RewardScienceHours = 12f, RewardSat = 4,
                PenaltyRations = 20, PenaltySat = 6
            },
        };

        public static MainGameCounterMissionDef CounterMissionById(string counterId)
        {
            if (string.IsNullOrEmpty(counterId)) return null;
            foreach (var d in CounterMissions)
                if (d.Id == counterId) return d;
            return null;
        }

        public void EnsureGlobeMissionBoard()
        {
            if (!TerraformChapterActive || ContractCancelled || LivingPlanetWon) return;

            globeAnomalies.RemoveAll(a => a != null && a.isTimedOpportunity && a.expired);

            int activeCounter = 0;
            int activeNonCounterTimed = 0;
            var activeCounterIds = new HashSet<string>();
            for (int i = 0; i < globeAnomalies.Count; i++)
            {
                var a = globeAnomalies[i];
                if (a == null || !a.isTimedOpportunity || a.completed || a.expired) continue;
                if (a.isCounterMission)
                {
                    activeCounter++;
                    if (!string.IsNullOrEmpty(a.counterId)) activeCounterIds.Add(a.counterId);
                }
                else activeNonCounterTimed++;
            }

            int startIdx = Math.Abs(Year * 3 + (int)CurrentEra * 5 + CompletedNarrativeMissionCount) % CounterMissions.Length;
            int spawned = 0;
            for (int offset = 0; offset < CounterMissions.Length && activeCounter < 2 && (activeCounter + activeNonCounterTimed) < 4; offset++)
            {
                var def = CounterMissions[(startIdx + offset) % CounterMissions.Length];
                if (activeCounterIds.Contains(def.Id)) continue;
                bool dupCat = false;
                for (int j = 0; j < globeAnomalies.Count; j++)
                {
                    var ex = globeAnomalies[j];
                    if (ex != null && ex.isCounterMission && !ex.completed && !ex.expired && ex.counterCategory == def.Category)
                    { dupCat = true; break; }
                }
                if (dupCat && offset < CounterMissions.Length - 2) continue;

                string id = $"{def.Id}_y{Year}_{spawned}";
                int suffix = 0;
                while (FindGlobeAnomaly(id) != null && suffix < 16) id = $"{def.Id}_y{Year}_{++suffix}";
                if (FindGlobeAnomaly(id) != null) continue;

                int sec = def.Sector >= 0 && def.Sector < planetSectors.Count && planetSectors[def.Sector].Founded ? def.Sector : 0;
                float life = Math.Max(def.ExpireDays, AgeEventsOn ? Math.Min(def.ExpireDays * 2.5f, AgeEventExpiryDays(def.ExpireDays, MainGameAgeEventData.OpportunityShare)) : def.ExpireDays);
                globeAnomalies.Add(new MainGameGlobeAnomalySave
                {
                    id = id,
                    sectorIndex = sec,
                    type = (int)def.PinType,
                    name = $"{def.Title} — {(sec >= 0 && sec < planetSectors.Count ? planetSectors[sec].Def.Name : "Mars")}",
                    latDeg = def.Lat,
                    lonDeg = def.Lon,
                    scanDaysTotal = def.ScanDays,
                    scanDaysDone = 0f,
                    completed = false,
                    unlockedOnBoard = false,
                    discoveredYear = 0,
                    isTimedOpportunity = true,
                    expiresDaysRemaining = life,
                    expired = false,
                    rewardSummary = def.IfCountered,
                    isCounterMission = true,
                    counterCategory = def.Category,
                    counterId = def.Id,
                    ifIgnoredSummary = def.IfIgnored,
                    ifCounteredSummary = def.IfCountered,
                    intelBrief = def.Brief
                });
                activeCounterIds.Add(def.Id);
                activeCounter++;
                spawned++;
            }

            // HGW-424: Ensure 1 Narrative Field Operation pin is live on the Globe for Crew Deployment alongside Counter-Missions & Expeditions.
            bool hasNarField = false;
            for (int i = 0; i < globeAnomalies.Count; i++)
            {
                var a = globeAnomalies[i];
                if (a != null && !a.completed && !a.expired && a.id.StartsWith("nar_field_", StringComparison.Ordinal))
                { hasNarField = true; break; }
            }
            if (!hasNarField && (activeCounter + activeNonCounterTimed) < 4)
            {
                EnsureNarrativeFieldMissionPin(
                    $"a{(int)CurrentEra + 1}_survey",
                    "Colony Heritage Field Survey",
                    "Deploy a specialist crew to recover historic landing telemetry (+25 Materials, +8h Science, +6 Satisfaction).",
                    0, 24.5f, -42.0f, 7f, 90f);
                activeNonCounterTimed++;
            }

            if (activeNonCounterTimed < 1 && (activeCounter + activeNonCounterTimed) < 4)
            {
                if (!TryOpenAgeExpeditionPin(Math.Max(1, Year % 97)))
                {
                    var o = TimedOpportunityPool[Math.Abs(Year + (int)CurrentEra) % TimedOpportunityPool.Length];
                    string id = $"{o.key}_b{Year}";
                    if (FindGlobeAnomaly(id) == null)
                    {
                        int sec = o.sector < planetSectors.Count && planetSectors[o.sector].Founded ? o.sector : 0;
                        float life = Math.Max(o.expireDays, AgeEventsOn ? Math.Min(o.expireDays * 2.5f, AgeEventExpiryDays(o.expireDays, MainGameAgeEventData.OpportunityShare)) : o.expireDays);
                        globeAnomalies.Add(new MainGameGlobeAnomalySave
                        {
                            id = id,
                            sectorIndex = sec,
                            type = (int)o.type,
                            name = o.name,
                            latDeg = o.lat,
                            lonDeg = o.lon,
                            scanDaysTotal = o.scanDays,
                            isTimedOpportunity = true,
                            expiresDaysRemaining = life,
                            rewardSummary = o.reward
                        });
                    }
                }
            }
        }

        internal bool TryResolveCounterMissionCompleted(MainGameGlobeAnomalySave opp)
        {
            if (opp == null || !opp.isCounterMission) return false;
            var def = CounterMissionById(opp.counterId);
            if (def == null) return false;

            if (def.RewardMinerals > 0) AddStock(MainGameResourceId.Minerals, def.RewardMinerals);
            if (def.RewardIron > 0) AddStock(MainGameResourceId.Iron, def.RewardIron);
            if (def.RewardIce > 0) IceStock += def.RewardIce;
            if (def.RewardRations > 0) AdjustSiteRations(ActiveCampIndex, def.RewardRations);
            if (def.RewardSat != 0) Satisfaction = Math.Clamp(Satisfaction + def.RewardSat, 0, 100);
            if (def.RewardFaith != 0) Faith = Math.Clamp(Faith + def.RewardFaith, 0, 100);
            if (def.RewardLoyalty != 0)
                for (int i = 0; i < settlementLoyalty.Length; i++) AdjustLoyalty(i, def.RewardLoyalty);
            if (def.RewardScienceHours > 0f && Research != null && Research.Active != MainGameResearchId.None)
                Research.AddLabHours(def.RewardScienceHours, null);
            if (def.RewardCosmicDoseDelta < 0f)
                cosmicDoseDays = Math.Max(0f, cosmicDoseDays + def.RewardCosmicDoseDelta);

            RecordChronicle("Counter-Op", def.Title, $"Countered {def.Title}: {def.IfCountered}.");
            Note($"Counter-Mission complete: {def.Title} — {def.IfCountered}.");
            return true;
        }

        internal void ApplyCounterMissionExpiredPenalty(MainGameGlobeAnomalySave opp)
        {
            if (opp == null || !opp.isCounterMission) return;
            var def = CounterMissionById(opp.counterId);
            if (def == null) return;

            if (def.PenaltyMinerals > 0) TrySpendStock(MainGameResourceId.Minerals, Math.Min(def.PenaltyMinerals, GetStock(MainGameResourceId.Minerals)));
            if (def.PenaltyIce > 0) IceStock = Math.Max(0, IceStock - def.PenaltyIce);
            if (def.PenaltyRations > 0) AdjustSiteRations(ActiveCampIndex, -def.PenaltyRations);
            if (def.PenaltySat > 0) Satisfaction = Math.Clamp(Satisfaction - def.PenaltySat, 0, 100);
            if (def.PenaltyFaith > 0) Faith = Math.Clamp(Faith - def.PenaltyFaith, 0, 100);
            if (def.PenaltyLoyalty > 0)
                for (int i = 0; i < settlementLoyalty.Length; i++) AdjustLoyalty(i, -def.PenaltyLoyalty);
            if (def.PenaltyCosmicDose > 0f)
                cosmicDoseDays += def.PenaltyCosmicDose * MedicalCosmicDoseMultiplier();

            RecordChronicle("Dark Event", def.Title, $"Unaddressed threat triggered: {def.IfIgnored}.");
            Note($"Dark Event triggered ({def.Title}): {def.IfIgnored}.");
            QueueGeoscapeToast(new MainGameGeoscapeEvent
            {
                Kind = MainGameGeoscapeEventKind.Milestone,
                Header = "DARK EVENT TRIGGERED",
                Title = $"{def.Title} Unaddressed",
                Detail = def.IfIgnored,
                SectorIndex = opp.sectorIndex,
                ActionLabel = "Continue"
            });
            EnsureGlobeMissionBoard();
        }
    }
}
