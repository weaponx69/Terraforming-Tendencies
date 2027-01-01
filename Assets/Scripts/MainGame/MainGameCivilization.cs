using System;
using System.Collections.Generic;
using System.Text;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Centuries-scale Mars Civilization eras (HGW-341).
    /// Progresses smoothly across decades and centuries as the colony expands and Mars transforms.
    /// Never regresses once unlocked.
    /// </summary>
    public enum MarsEra
    {
        FrontierLanding = 0,     // Age I: Years 0-10, 6-30 crew, radiation-shielded starter modules, Earth-dependent
        IndustrialOutposts = 1,  // Age II: Years 10-40, 50-300+ people, polar/mining outposts, synodic ships
        AtmosphericDawn = 2,     // Age III: Years 40-100, 1,000-10,000+ people, Armstrong limit & L1 shield, Earth drops end
        GreenFrontier = 3,       // Age IV: Years 100-400, 25,000-250,000+ people, thaw, outdoor plants, eco-architecture, civic districts
        LivingWorld = 4          // Age V: Years 400+, 250,000-10,000,000+ people, breathable air, open-sky Martian civilization
    }

    /// <summary>Governance charter policy (unlocked Age II / 500+ population).</summary>
    public enum GovernanceLaw
    {
        CorporateMandate = 0,    // +15% Faith stability, +10% Mining output
        FrontierCouncil = 1,     // +10% Research speed, +8 Satisfaction stability
        MartianRepublic = 2      // Age IV+: +15% Pop growth, +20% Organic District growth, +10 Satisfaction stability
    }

    /// <summary>Population &amp; family policy (unlocked Age II / 100+ population).</summary>
    public enum PopulationLaw
    {
        FrontierDuty = 0,        // Balanced baseline
        PioneerFamilyStipend = 1,// +25% Population growth & Mars-born rate
        MeritGuilds = 2,         // +20% Research speed, +10% Building lifespan
        OpenSkyCharter = 3       // Age IV+: +15% Pop growth, +10 Satisfaction stability
    }

    /// <summary>Ecological &amp; industrial doctrine (unlocked Age III).</summary>
    public enum EcologyLaw
    {
        BalancedStewardship = 0, // +10% Building lifespan, +10% Plant/Soil rate
        HeavyIndustrialPush = 1, // +20% Megaproject & Mining speed, -5 Satisfaction pressure
        DeepEcologyCovenant = 2  // Age IV+: +25% Plant/Oxygen rate, +8 Satisfaction stability
    }

    /// <summary>Civic &amp; cultural focus (unlocked Age III / 1,000+ population).</summary>
    public enum CultureLaw
    {
        FrontierPragmatism = 0,  // Balanced baseline
        MartianUniversity = 1,   // +25% Research speed
        RedHorizonArts = 2,      // +10 Satisfaction stability, +15% Organic District growth
        CommonsSolidarity = 3    // +12% Building lifespan, +8 Satisfaction stability
    }

    /// <summary>Bitmask milestones for emerging Martian culture and civic institutions.</summary>
    [Flags]
    public enum MartianInstitutionFlags
    {
        None = 0,
        FirstMarsBorn = 1 << 0,            // First Mars-born generation
        MartianCalendar = 1 << 1,          // Age II, Pop >= 100
        OlympusTechInstitute = 1 << 2,     // Age III, Pop >= 1,000
        MartianCharterOfRights = 1 << 3,   // Age III, Pop >= 5,000
        TharsisAgriGuilds = 1 << 4,        // Age IV, Pop >= 25,000
        VallesCulturalRenaissance = 1 << 5,// Age IV, Pop >= 100,000
        PlanetaryParliament = 1 << 6       // Age V, Pop >= 500,000
    }

    public static class MainGameEraData
    {
        public const float AgingWarnFraction = 0.80f;
        public const float RefurbishMinMaterials = 6f;

        // HGW-343: hard Age gates (population minimums) and realistic target deadline offsets from LandingYear (2184).
        public const float EraDeadlineWarnYears = 15f;
        public const int EraOverduePressureFloor = 30;

        public static long EraMinPopulation(MarsEra era) => era switch
        {
            MarsEra.IndustrialOutposts => 50,
            MarsEra.AtmosphericDawn => 1_000,
            MarsEra.GreenFrontier => 25_000,
            MarsEra.LivingWorld => 250_000,
            _ => 0
        };

        /// <summary>Target year to ENTER the given Age (Age II 2234, Age III 2314, Age IV 2454, Age V 2684).</summary>
        public static int EraDeadlineYear(MarsEra era) => era switch
        {
            MarsEra.IndustrialOutposts => MainGameWorksData.LandingYear + 50,
            MarsEra.AtmosphericDawn => MainGameWorksData.LandingYear + 130,
            MarsEra.GreenFrontier => MainGameWorksData.LandingYear + 270,
            MarsEra.LivingWorld => MainGameWorksData.LandingYear + 500,
            _ => 0
        };

        public static string EraRoman(MarsEra era) => era switch
        {
            MarsEra.FrontierLanding => "Age I",
            MarsEra.IndustrialOutposts => "Age II",
            MarsEra.AtmosphericDawn => "Age III",
            MarsEra.GreenFrontier => "Age IV",
            MarsEra.LivingWorld => "Age V",
            _ => "Age I"
        };

        public static string EraName(MarsEra era) => era switch
        {
            MarsEra.FrontierLanding => "Age I: Frontier Landing",
            MarsEra.IndustrialOutposts => "Age II: Industrial Outposts",
            MarsEra.AtmosphericDawn => "Age III: Atmospheric Dawn",
            MarsEra.GreenFrontier => "Age IV: Green Frontier",
            MarsEra.LivingWorld => "Age V: Living World",
            _ => "Age I: Frontier Landing"
        };

        public static string EraShortName(MarsEra era) => era switch
        {
            MarsEra.FrontierLanding => "Age I · Frontier",
            MarsEra.IndustrialOutposts => "Age II · Outposts",
            MarsEra.AtmosphericDawn => "Age III · Atm Dawn",
            MarsEra.GreenFrontier => "Age IV · Green Mars",
            MarsEra.LivingWorld => "Age V · Living World",
            _ => "Age I · Frontier"
        };

        public static string ArchitectureStyle(MarsEra era) => era switch
        {
            MarsEra.FrontierLanding => "Radiation-shielded starter module",
            MarsEra.IndustrialOutposts => "Reinforced industrial pressure hull",
            MarsEra.AtmosphericDawn => "Composite pressurized dome",
            MarsEra.GreenFrontier => "Sunlit glass & bio-composite architecture",
            MarsEra.LivingWorld => "Open-sky Martian civic architecture",
            _ => "Starter module"
        };

        /// <summary>
        /// Realistic operational lifespan in Earth years (50-100 yrs depending on structural class).
        /// Higher-era construction adds +10% structural longevity per era above Age I.
        /// </summary>
        public static float LifespanYears(MainGameBuildingId id, int builtEra = 0)
        {
            float baseYears = id switch
            {
                MainGameBuildingId.CommandPost => 100f,
                MainGameBuildingId.ColonyReactor => 100f,
                MainGameBuildingId.SmallReactor => 90f,
                MainGameBuildingId.Habitat => 85f,
                MainGameBuildingId.Commons => 85f,
                MainGameBuildingId.ScienceLab => 80f,
                MainGameBuildingId.OutdoorFarm => 80f,
                MainGameBuildingId.Hydroponics => 70f,
                MainGameBuildingId.Greenhouse => 75f,
                MainGameBuildingId.Oxygen => 75f,
                MainGameBuildingId.RegolithProcessor => 75f,
                MainGameBuildingId.SabatierPlant => 70f,
                MainGameBuildingId.Co2Collector => 70f,
                MainGameBuildingId.WasteRecycler => 70f,
                MainGameBuildingId.Kilopower => 70f,
                MainGameBuildingId.GhgFactory => 65f,
                MainGameBuildingId.ModerateHeater => 65f,
                MainGameBuildingId.WaterPump => 60f,
                MainGameBuildingId.Aquifer => 60f,
                MainGameBuildingId.WindTurbine => 55f,
                MainGameBuildingId.Solar => 50f,
                MainGameBuildingId.PowerCable => 50f,
                _ => 75f
            };
            int clampedEra = Math.Clamp(builtEra, 0, (int)MarsEra.LivingWorld);
            return baseYears * (1f + clampedEra * 0.10f);
        }

        /// <summary>Refurbishing/upgrading a structure to the current era costs ~35% of base materials (minimum 6).</summary>
        public static int RefurbishMaterialsCost(MainGameBuildingId id)
        {
            int baseCost = MainGameData.MineralCost(id);
            return Math.Max((int)RefurbishMinMaterials, (int)Math.Ceiling(baseCost * 0.35f));
        }

        public static string FormatPopulation(long pop)
        {
            if (pop < 0) pop = 0;
            if (pop >= 1_000_000) return $"{pop / 1_000_000.0:0.00}M";
            if (pop >= 10_000) return $"{pop / 1_000.0:0.0}K";
            return pop.ToString("N0");
        }

        public static string GovernanceName(GovernanceLaw law) => law switch
        {
            GovernanceLaw.CorporateMandate => "Corporate Mandate",
            GovernanceLaw.FrontierCouncil => "Frontier Council",
            GovernanceLaw.MartianRepublic => "Martian Republic",
            _ => "Corporate Mandate"
        };

        public static string PopulationLawName(PopulationLaw law) => law switch
        {
            PopulationLaw.FrontierDuty => "Frontier Duty",
            PopulationLaw.PioneerFamilyStipend => "Pioneer Family Stipend",
            PopulationLaw.MeritGuilds => "Merit Guilds",
            PopulationLaw.OpenSkyCharter => "Open Sky Charter",
            _ => "Frontier Duty"
        };

        public static string EcologyLawName(EcologyLaw law) => law switch
        {
            EcologyLaw.BalancedStewardship => "Balanced Stewardship",
            EcologyLaw.HeavyIndustrialPush => "Heavy Industrial Push",
            EcologyLaw.DeepEcologyCovenant => "Deep Ecology Covenant",
            _ => "Balanced Stewardship"
        };

        public static string CultureLawName(CultureLaw law) => law switch
        {
            CultureLaw.FrontierPragmatism => "Frontier Pragmatism",
            CultureLaw.MartianUniversity => "Martian University",
            CultureLaw.RedHorizonArts => "Red Horizon Arts",
            CultureLaw.CommonsSolidarity => "Commons Solidarity",
            _ => "Frontier Pragmatism"
        };

        public static string InstitutionName(MartianInstitutionFlags flag) => flag switch
        {
            MartianInstitutionFlags.FirstMarsBorn => "First Mars-Born Generation",
            MartianInstitutionFlags.MartianCalendar => "Martian Calendar & Timekeeping",
            MartianInstitutionFlags.OlympusTechInstitute => "Olympus Technical Institute",
            MartianInstitutionFlags.MartianCharterOfRights => "Martian Charter of Rights",
            MartianInstitutionFlags.TharsisAgriGuilds => "Tharsis Agricultural Guilds",
            MartianInstitutionFlags.VallesCulturalRenaissance => "Valles Marineris Cultural Renaissance",
            MartianInstitutionFlags.PlanetaryParliament => "Planetary Parliament of Mars",
            _ => ""
        };

        /// <summary>Subtle PBR architectural tint for an era (from radiation-shielded slate to sunlit late-era eco-architecture).</summary>
        public static Color EraArchitectureTint(MarsEra era) => era switch
        {
            MarsEra.FrontierLanding => new Color(0.94f, 0.90f, 0.86f, 1f),
            MarsEra.IndustrialOutposts => new Color(0.97f, 0.95f, 0.93f, 1f),
            MarsEra.AtmosphericDawn => new Color(0.95f, 0.99f, 1.00f, 1f),
            MarsEra.GreenFrontier => new Color(0.96f, 1.00f, 0.93f, 1f),
            MarsEra.LivingWorld => new Color(1.00f, 0.99f, 0.92f, 1f),
            _ => Color.white
        };
    }

    public sealed partial class MainGameColony
    {
        public MarsEra CurrentEra { get; private set; } = MarsEra.FrontierLanding;
        public long PlanetaryPopulation { get; private set; }
        public bool EarthDropsPhasedOut { get; private set; }
        public int EarthDropsPhasedOutYear { get; private set; } = -1;

        public GovernanceLaw ActiveGovernanceLaw { get; private set; } = GovernanceLaw.CorporateMandate;
        public PopulationLaw ActivePopulationLaw { get; private set; } = PopulationLaw.FrontierDuty;
        public EcologyLaw ActiveEcologyLaw { get; private set; } = EcologyLaw.BalancedStewardship;
        public CultureLaw ActiveCultureLaw { get; private set; } = CultureLaw.FrontierPragmatism;
        public MartianInstitutionFlags UnlockedInstitutions { get; private set; } = MartianInstitutionFlags.None;
        public string LastCivilizationNote { get; private set; } = "";

        // HGW-343: era deadline tracking.
        public int EraDeadlineWarnMask { get; private set; }
        public int EraDeadlineMissedMask { get; private set; }
        /// <summary>Increments whenever an era deadline warning or missed-deadline alert fires (Time Skips stop on change).</summary>
        public int EraDeadlineAlertSerial { get; private set; }
        double eraOverdueFaithAccum;
        double eraOverdueSatAccum;

        double planetaryPopExact;
        float civicDistrictAccum;

        /// <summary>Highest living generation on Mars (Gen 1 = Earth-born landing crew, Gen 2+ = Mars-born descendants).</summary>
        public int CurrentGeneration
        {
            get
            {
                int maxGen = 1;
                foreach (var c in Roster)
                    if (c.Generation > maxGen) maxGen = c.Generation;
                foreach (var s in planetSectors)
                    if (s.Founded && s.Index != ActiveCampIndex)
                        foreach (var cs in s.Crew)
                            if (cs.generation > maxGen) maxGen = cs.generation;
                int elapsedYears = Math.Max(0, Year - MainGameWorksData.LandingYear);
                if (BornOnMars > 0 || PlanetaryPopulation >= 100)
                    maxGen = Math.Max(maxGen, 1 + elapsedYears / 28);
                return maxGen;
            }
        }

        /// <summary>Total organic residential and civic districts grown across all founded Martian settlements.</summary>
        public int TotalCivicDistricts
        {
            get
            {
                int total = 0;
                foreach (var s in planetSectors)
                    if (s.Founded) total += Math.Max(0, s.CivicDistricts);
                return total;
            }
        }

        /// <summary>Number of non-CommandPost buildings at the current camp past 80% of their operational lifespan.</summary>
        public int AgingBuildingsCount
        {
            get
            {
                int n = 0;
                foreach (var t in Board.Tiles)
                    if (IsBuildingAging(t)) n++;
                return n;
            }
        }

        /// <summary>Number of buildings at the current camp eligible for an Era architecture upgrade.</summary>
        public int EraUpgradeableBuildingsCount
        {
            get
            {
                int n = 0;
                foreach (var t in Board.Tiles)
                    if (CanRefurbishOrUpgradeEra(t)) n++;
                return n;
            }
        }

        public bool MartianLawsUnlocked => CurrentEra >= MarsEra.IndustrialOutposts || PlanetaryPopulation >= 100;

        // ── Active Law Multipliers ───────────────────────────────────────

        public float LawPopulationGrowthMultiplier()
        {
            float m = 1f;
            if (ActiveGovernanceLaw == GovernanceLaw.MartianRepublic) m *= 1.15f;
            if (ActivePopulationLaw == PopulationLaw.PioneerFamilyStipend) m *= 1.25f;
            else if (ActivePopulationLaw == PopulationLaw.OpenSkyCharter) m *= 1.15f;
            if ((UnlockedInstitutions & MartianInstitutionFlags.TharsisAgriGuilds) != 0) m *= 1.08f;
            return m;
        }

        public float LawResearchMultiplier()
        {
            float m = 1f;
            if (ActiveGovernanceLaw == GovernanceLaw.FrontierCouncil) m *= 1.10f;
            if (ActivePopulationLaw == PopulationLaw.MeritGuilds) m *= 1.20f;
            if (ActiveCultureLaw == CultureLaw.MartianUniversity) m *= 1.25f;
            if ((UnlockedInstitutions & MartianInstitutionFlags.OlympusTechInstitute) != 0) m *= 1.10f;
            return m;
        }

        public float LawLifespanMultiplier()
        {
            float m = 1f;
            if (ActivePopulationLaw == PopulationLaw.MeritGuilds) m *= 1.10f;
            if (ActiveEcologyLaw == EcologyLaw.BalancedStewardship) m *= 1.10f;
            if (ActiveCultureLaw == CultureLaw.CommonsSolidarity) m *= 1.12f;
            return m;
        }

        public float LawProjectSpeedMultiplier()
        {
            float m = 1f;
            if (ActiveEcologyLaw == EcologyLaw.HeavyIndustrialPush) m *= 1.20f;
            if ((UnlockedInstitutions & MartianInstitutionFlags.PlanetaryParliament) != 0) m *= 1.10f;
            return m;
        }

        public float LawEcologyMultiplier()
        {
            float m = 1f;
            if (ActiveEcologyLaw == EcologyLaw.BalancedStewardship) m *= 1.10f;
            else if (ActiveEcologyLaw == EcologyLaw.DeepEcologyCovenant) m *= 1.25f;
            return m;
        }

        public float LawCivicDistrictMultiplier()
        {
            float m = 1f;
            if (ActiveGovernanceLaw == GovernanceLaw.MartianRepublic) m *= 1.20f;
            if (ActiveCultureLaw == CultureLaw.RedHorizonArts) m *= 1.15f;
            if ((UnlockedInstitutions & MartianInstitutionFlags.VallesCulturalRenaissance) != 0) m *= 1.15f;
            return m;
        }

        /// <summary>Output efficiency bonus from newer-era architecture (+10% per era above Age I; -20% when past 80% lifespan).</summary>
        public float EraOutputMultiplier(MainGameTile t)
        {
            if (t == null || t.Building == MainGameBuildingId.None) return 1f;
            int era = Math.Clamp(t.BuiltEra, 0, (int)MarsEra.LivingWorld);
            float mult = 1f + era * 0.10f;
            if (IsBuildingAging(t)) mult *= 0.80f;
            mult *= RebellionProductionMultiplier; // HGW-337: rebellion strikes / crackdown slowdowns
            mult *= ChronicleProductionMultiplier; // HGW-344: storyline branch modifiers
            return mult;
        }

        // ── Reset / Init ─────────────────────────────────────────────────

        void ResetCivilizationForNewRun()
        {
            CurrentEra = MarsEra.FrontierLanding;
            PlanetaryPopulation = Math.Max(Roster.Count, PopulationTotal);
            planetaryPopExact = PlanetaryPopulation;
            EarthDropsPhasedOut = false;
            EarthDropsPhasedOutYear = -1;
            ActiveGovernanceLaw = GovernanceLaw.CorporateMandate;
            ActivePopulationLaw = PopulationLaw.FrontierDuty;
            ActiveEcologyLaw = EcologyLaw.BalancedStewardship;
            ActiveCultureLaw = CultureLaw.FrontierPragmatism;
            UnlockedInstitutions = MartianInstitutionFlags.None;
            LastCivilizationNote = "";
            civicDistrictAccum = 0f;
            EraDeadlineWarnMask = 0;
            EraDeadlineMissedMask = 0;
            ResetChronicleForNewRun();
            ResetMilestoneCutscenesForNewRun();
            eraOverdueFaithAccum = 0;
            eraOverdueSatAccum = 0;
            ResetMissions();
            foreach (var s in planetSectors)
            {
                s.SettlementPopulation = s.IsHome ? Math.Max(Roster.Count, 6) : 0;
                s.CivicDistricts = 0;
                s.OpenedDistricts = 0; // HGW-359
                s.DistrictPlotsSaved = false;
            }
        }

        // ── Continuous Era, Population, Lifespan, Self-Sufficiency & Society Tick ──

        /// <summary>
        /// Advances all centuries-scale civilization systems continuously over <paramref name="dtYears"/>.
        /// Called both on continuous real-time hours/days AND in 0.25-year sub-steps during multi-year Time Skips.
        /// </summary>
        internal void AdvanceCivilizationYears(float dtYears, List<string> bits, List<string> log, bool isTimeSkip)
        {
            if (dtYears <= 0f) return;

            EnsurePlanetaryPopulationFloor();
            AdvancePlanetaryPopulationYears(dtYears, bits, log);
            if (longStepping) AdvanceLongStepBuildings(dtYears, log);
            else AdvanceBuildingLifespansYears(dtYears, bits, log, isTimeSkip);
            // Institutions first so cultural prerequisites can exist before the Age that requires them (no deadlock).
            CheckMartianInstitutions(bits, log);
            EvaluateEraProgression(bits, log);
            CheckEarthDropsPhaseOut(bits, log);
            AdvanceMissions(dtYears, bits, log); // HGW-409
            CheckEraDeadlines(dtYears, bits, log, isTimeSkip);
            AdvanceOrganicCivicDistricts(dtYears, bits, log);
            AdvanceDistrictCrowdingYears(dtYears, bits, log); // HGW-359: player-opened districts + overcrowding pressure
            AdvanceRivalArcYears(dtYears, bits, log); // HGW-337: multi-decade rival claims + rebellion arc
            AdvanceChronicleYears(dtYears); // HGW-344: branching storylines & Martian Chronicle
        }

        void EnsurePlanetaryPopulationFloor()
        {
            int crew = Math.Max(Roster.Count, PopulationTotal);
            if (PlanetaryPopulation < crew)
            {
                PlanetaryPopulation = crew;
                planetaryPopExact = crew;
            }
            if (planetSectors.Count > 0 && planetSectors[0].SettlementPopulation < Roster.Count)
                planetSectors[0].SettlementPopulation = Roster.Count;
        }

        /// <summary>
        /// Realistic logistic demographic growth across centuries:
        /// Age I (6-30) -> Age II (50-300) -> Age III (1K-10K) -> Age IV (25K-250K) -> Age V (250K-10M+).
        /// Never compresses timescales; growth compounds smoothly per elapsed year.
        /// </summary>
        void AdvancePlanetaryPopulationYears(float dtYears, List<string> bits, List<string> log)
        {
            if (!TerraformChapterActive)
            {
                EnsurePlanetaryPopulationFloor();
                return;
            }

            int foundedCamps = 0;
            foreach (var s in planetSectors) if (s.Founded) foundedCamps++;

            double cap = PlanetaryCapacity(foundedCamps);
            AdvancePlanetaryGrowth(dtYears, bits, log, foundedCamps, cap);
        }

        /// <summary>Carrying capacity scales realistically with terraforming progress & infrastructure.</summary>
        public double PlanetaryCapacity(int foundedCamps = -1)
        {
            if (foundedCamps < 0) { foundedCamps = 0; foreach (var s in planetSectors) if (s.Founded) foundedCamps++; }
            double cap = 40.0 + foundedCamps * 60.0 + TotalBeds() * 4.0;
            if (CurrentEra >= MarsEra.IndustrialOutposts) cap = Math.Max(cap, 450.0 + foundedCamps * 250.0);
            if ((MainGameRealisticPlanetData.Enabled ? AgeTwoLifeMet : PlanetAtmosphere >= MainGameWorksData.ArmstrongAtm || PlanetTemperature >= -25f) || CurrentEra >= MarsEra.AtmosphericDawn)
                cap = Math.Max(cap, 12_000.0 + foundedCamps * 4_000.0 + TotalCivicDistricts * 1_500.0);
            if (HasOutdoorPlants || PlantCover >= 5f || CurrentEra >= MarsEra.GreenFrontier || (MainGameRealisticPlanetData.Enabled && AgeThreeLichenMet))
                cap = Math.Max(cap, 350_000.0 + PlantCover * 6_000.0 + TotalCivicDistricts * 12_000.0);
            if ((MainGameRealisticPlanetData.Enabled ? realisticPlanet.S.o2 >= MainGameRealisticPlanetData.AgeFourO2 : PlanetOxygen >= MainGameWorksData.BreathableOxygen) || LivingPlanetWon || CurrentEra >= MarsEra.LivingWorld)
                cap = Math.Max(cap, 10_000_000.0);
            if (MainGameRealisticPlanetData.Enabled) cap += realisticPlanet.DomesFilled * MainGameRealisticPlanetData.DomePopulation + AerogelCovers * MainGameRealisticPlanetData.AerogelPopulation;
            return cap;
        }

        void AdvancePlanetaryGrowth(float dtYears, List<string> bits, List<string> log, int foundedCamps, double cap)
        {

            // Base realistic compound growth rate: ~4-9%/yr in frontier/boom eras (immigration + Mars-born), tapering cleanly as pop approaches cap.
            double baseRate = CurrentEra switch
            {
                MarsEra.FrontierLanding => 0.08,
                MarsEra.IndustrialOutposts => 0.09,
                MarsEra.AtmosphericDawn => 0.085,
                MarsEra.GreenFrontier => 0.07,
                MarsEra.LivingWorld => 0.055,
                _ => 0.06
            };

            // Satisfaction & habitability modulate growth; crises slow growth without killing the curve.
            double satFactor = Satisfaction >= 60 ? 1.0 : Satisfaction >= 35 ? 0.6 : 0.15;
            double rate = baseRate * satFactor * LawPopulationGrowthMultiplier();

            if (planetaryPopExact < PopulationTotal) planetaryPopExact = PopulationTotal;
            double headroom = Math.Max(0.0, 1.0 - planetaryPopExact / Math.Max(1.0, cap));
            double delta = planetaryPopExact * rate * headroom * dtYears;
            if (longStepping && planetaryPopExact > 0 && cap > 0)
            {
                // Closed-form logistic growth for long steps.
                double p0 = planetaryPopExact;
                double grown = p0 >= cap ? cap : cap / (1.0 + (cap / p0 - 1.0) * Math.Exp(-rate * dtYears));
                delta = Math.Max(0.0, grown - p0);
            }

            // Early synodic migration trickle ensures Age I -> Age II transition starts cleanly once Terraforming is active.
            if (planetaryPopExact < 300.0 && Satisfaction >= 40)
            {
                double trickle = foundedCamps * 2.5 * dtYears * LawPopulationGrowthMultiplier();
                if (longStepping) trickle = Math.Min(trickle, Math.Max(0.0, 300.0 - planetaryPopExact));
                delta += trickle;
            }

            long before = PlanetaryPopulation;
            planetaryPopExact = Math.Min(cap, planetaryPopExact + Math.Max(0.0, delta));
            PlanetaryPopulation = Math.Max(PopulationTotal, (long)Math.Floor(planetaryPopExact + 1e-6));

            // Distribute population proportionally across founded settlements.
            if (foundedCamps > 0)
            {
                long remaining = PlanetaryPopulation;
                int idx = 0;
                foreach (var s in planetSectors)
                {
                    if (!s.Founded) { s.SettlementPopulation = 0; continue; }
                    idx++;
                    if (idx == foundedCamps)
                    {
                        s.SettlementPopulation = Math.Max(s.Index == ActiveCampIndex ? Roster.Count : s.Crew.Count, remaining);
                    }
                    else
                    {
                        double weight = s.IsHome ? 0.42 : (0.58 / Math.Max(1, foundedCamps - 1));
                        long share = Math.Max(s.Index == ActiveCampIndex ? Roster.Count : s.Crew.Count, (long)Math.Round(PlanetaryPopulation * weight));
                        share = Math.Min(share, remaining);
                        s.SettlementPopulation = share;
                        remaining = Math.Max(0, remaining - share);
                    }
                }
            }

            // Celebrate major demographic milestones.
            long[] milestones = { 100, 1_000, 10_000, 100_000, 1_000_000 };
            foreach (long m in milestones)
            {
                if (before < m && PlanetaryPopulation >= m)
                {
                    string note = $"Year {Year}: Martian population passed {MainGameEraData.FormatPopulation(m)} (Gen {CurrentGeneration})!";
                    LastCivilizationNote = note;
                    bits?.Add($"Mars population passed {MainGameEraData.FormatPopulation(m)}");
                    log?.Add(note);
                }
            }
        }

        // ── Building Lifespans (50-100 yrs) & Era Architecture ───────────

        public float EffectiveLifespanYears(MainGameTile t)
        {
            if (t == null || t.Building == MainGameBuildingId.None) return 75f;
            return MainGameEraData.LifespanYears(t.Building, t.BuiltEra) * LawLifespanMultiplier();
        }

        public float BuildingAgeFraction(MainGameTile t)
        {
            if (t == null || t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.CommandPost) return 0f;
            float life = Math.Max(1f, EffectiveLifespanYears(t));
            return Math.Clamp(t.AgeYears / life, 0f, 1.5f);
        }

        public bool IsBuildingAging(MainGameTile t)
        {
            if (t == null || t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.CommandPost) return false;
            return BuildingAgeFraction(t) >= MainGameEraData.AgingWarnFraction;
        }

        public bool CanRefurbishOrUpgradeEra(MainGameTile t)
        {
            if (t == null || t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.CommandPost) return false;
            return t.BuiltEra < (int)CurrentEra || t.AgeYears >= EffectiveLifespanYears(t) * 0.5f || t.Broken;
        }

        public string BuildingLifespanLine(MainGameTile t)
        {
            if (t == null || t.Building == MainGameBuildingId.None) return "";
            if (t.Building == MainGameBuildingId.CommandPost)
                return $"Historic Starship Core · Age {t.AgeYears:0} yrs";
            float life = EffectiveLifespanYears(t);
            string eraTag = MainGameEraData.EraRoman((MarsEra)Math.Clamp(t.BuiltEra, 0, (int)MarsEra.LivingWorld));
            string warn = t.AgeYears >= life ? " · WORN OUT" : IsBuildingAging(t) ? " · AGING" : "";
            return $"{eraTag} · Age {t.AgeYears:0}/{life:0} yrs{warn}";
        }

        void StampNewBuildingEra(MainGameTile t)
        {
            if (t == null) return;
            t.AgeYears = 0f;
            t.BuiltEra = (int)CurrentEra;
            t.EndOfLifeWarned = false;
        }

        void ClearBuildingEra(MainGameTile t)
        {
            if (t == null) return;
            t.AgeYears = 0f;
            t.BuiltEra = 0;
            t.EndOfLifeWarned = false;
        }

        void AdvanceBuildingLifespansYears(float dtYears, List<string> bits, List<string> log, bool isTimeSkip)
        {
            int wornOutCount = 0;
            int newlyAgingCount = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None) continue;
                t.AgeYears += dtYears;

                // Command Post (Starship hull) is preserved as a historic colony monument and does not collapse.
                if (t.Building == MainGameBuildingId.CommandPost) continue;

                float life = EffectiveLifespanYears(t);
                if (!t.EndOfLifeWarned && t.AgeYears >= life * MainGameEraData.AgingWarnFraction)
                {
                    t.EndOfLifeWarned = true;
                    newlyAgingCount++;
                    string bName = MainGameData.Get(t.Building).DisplayName;
                    if (!isTimeSkip || newlyAgingCount <= 2)
                        log?.Add($"{bName} (tile {t.Index}) is nearing end-of-life ({t.AgeYears:0}/{life:0} yrs) — refurbish or upgrade to {MainGameEraData.EraRoman(CurrentEra)} architecture.");
                }

                if (!t.Broken && t.AgeYears >= life)
                {
                    t.Broken = true;
                    t.RepairLeft = Math.Max(t.RepairLeft, 2);
                    t.Bypassed = false;
                    wornOutCount++;
                    string bName = MainGameData.Get(t.Building).DisplayName;
                    if (wornOutCount <= 2)
                        log?.Add($"{bName} (tile {t.Index}) reached end-of-life after {t.AgeYears:0} yrs and needs replacement or {MainGameEraData.EraRoman(CurrentEra)} refurbishment.");
                }
            }

            if (wornOutCount > 0)
                bits?.Add($"{wornOutCount} aging structure{(wornOutCount == 1 ? "" : "s")} wore out after 50-100 yrs");
            else if (newlyAgingCount > 0)
                bits?.Add($"{newlyAgingCount} structure{(newlyAgingCount == 1 ? "" : "s")} nearing end-of-life");
        }

        /// <summary>
        /// Refurbishes an aging/worn building or upgrades an older-era structure to CurrentEra architecture.
        /// Resets AgeYears to 0, clears structural breakdown, and updates BuiltEra.
        /// </summary>
        public bool TryRefurbishBuilding(int tileIndex, out string message)
        {
            if (tileIndex < 0 || tileIndex >= Board.Tiles.Count)
            {
                message = "Invalid tile.";
                return false;
            }
            var t = Board.At(tileIndex);
            if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.CommandPost)
            {
                message = "This structure cannot be refurbished.";
                return false;
            }
            int cost = MainGameEraData.RefurbishMaterialsCost(t.Building);
            if (!TrySpendStock(MainGameResourceId.Minerals, cost))
            {
                message = $"Need {cost} Materials to refurbish/upgrade to {MainGameEraData.EraRoman(CurrentEra)}.";
                return false;
            }
            t.AgeYears = 0f;
            t.BuiltEra = (int)CurrentEra;
            t.EndOfLifeWarned = false;
            t.Broken = false;
            t.RepairLeft = 0;
            t.Bypassed = false;
            string bName = MainGameData.Get(t.Building).DisplayName;
            message = $"{bName} rebuilt to {MainGameEraData.EraName(CurrentEra)} standards ({MainGameEraData.ArchitectureStyle(CurrentEra)}, lifespan {EffectiveLifespanYears(t):0} yrs).";
            LastCivilizationNote = message;
            return true;
        }

        // ── Mars Ages / Eras ─────────────────────────────────────────────

        int FoundedSiteCount()
        {
            int founded = 0;
            foreach (var s in planetSectors) if (s.Founded) founded++;
            return founded;
        }

        public bool HasInstitution(MartianInstitutionFlags f) => (UnlockedInstitutions & f) != 0;

        /// <summary>Hard AND gate: every requirement for entering <paramref name="era"/> must be met. Eras never regress.</summary>
        /// <summary>True when at least one Greenhouse Gas Factory or Remote Warming Rig is built and online across any camp.</summary>
        public bool HasWarmingFacilityOnline() => ActiveGhgFactoryCount > 0 || OnlineRemoteRigCount > 0
            || (MainGameRealisticPlanetData.Enabled && Built(MainGamePlanetProject.NanorodLoft) > 0);

        public bool EraGateMet(MarsEra era)
        {
            if (!TerraformChapterActive) return false;
            switch (era)
            {
                case MarsEra.IndustrialOutposts:
                    return PlanetaryPopulation >= MainGameEraData.EraMinPopulation(era)
                        && FoundedSiteCount() >= 2
                        && HasWarmingFacilityOnline()
                        && (MainGameRealisticPlanetData.Enabled ? realisticPlanet.S.temperature >= MainGameRealisticPlanetData.AgeOneTemperature : PlanetTemperature >= -50f)
                        && (MainGameRealisticPlanetData.Enabled || PlanetAtmosphere >= 0.015f);
                case MarsEra.AtmosphericDawn:
                    return PlanetaryPopulation >= MainGameEraData.EraMinPopulation(era)
                        && (MainGameRealisticPlanetData.Enabled ? AgeTwoLifeMet && PolarReleaseRunning : PlanetAtmosphere >= MainGameWorksData.ArmstrongAtm || PlanetTemperature >= -25f)
                        && (HasInstitution(MartianInstitutionFlags.FirstMarsBorn) || HasInstitution(MartianInstitutionFlags.MartianCalendar));
                case MarsEra.GreenFrontier:
                    return PlanetaryPopulation >= MainGameEraData.EraMinPopulation(era)
                        && (MainGameRealisticPlanetData.Enabled
                            ? AgeThreeLichenMet
                            : (HasOutdoorPlants || PlantCover >= 5f) && PlanetWater >= 5f)
                        && (HasInstitution(MartianInstitutionFlags.OlympusTechInstitute) || HasInstitution(MartianInstitutionFlags.MartianCharterOfRights)
                            || EarthDropsPhasedOut);
                case MarsEra.LivingWorld:
                    return PlanetaryPopulation >= MainGameEraData.EraMinPopulation(era)
                        && (MainGameRealisticPlanetData.Enabled ? (realisticPlanet.S.o2 >= MainGameRealisticPlanetData.AgeFourO2 && realisticPlanet.S.plants >= MainGameRealisticPlanetData.AgeFourPlants) || LivingPlanetWon : PlanetOxygen >= MainGameWorksData.BreathableOxygen || LivingPlanetWon)
                        && (HasInstitution(MartianInstitutionFlags.TharsisAgriGuilds) || HasInstitution(MartianInstitutionFlags.VallesCulturalRenaissance));
                default:
                    return true;
            }
        }

        void EvaluateEraProgression(List<string> bits, List<string> log)
        {
            // Advance one Age at a time; each Age requires ALL of its population, terraforming and cultural gates.
            while (CurrentEra < MarsEra.LivingWorld && EraGateMet((MarsEra)((int)CurrentEra + 1)))
            {
                CurrentEra = (MarsEra)((int)CurrentEra + 1);
                ResetWanderingMonsterAgeBudget();
                if (MainGameRealisticPlanetData.Enabled) StartRealisticAgeClock();
                string note = $"Year {Year} — {MainGameEraData.EraName(CurrentEra)} begins! Architecture evolves to {MainGameEraData.ArchitectureStyle(CurrentEra)}.";
                LastCivilizationNote = note;
                bits?.Add($"entered {MainGameEraData.EraName(CurrentEra)}");
                log?.Add(note);
                RecordChronicle("Age", MainGameEraData.EraName(CurrentEra), $"Architecture evolved to {MainGameEraData.ArchitectureStyle(CurrentEra)}.");
                QueueAgeTransitionCutscene(CurrentEra);
            }
        }

        // ── HGW-343: Era Deadlines ───────────────────────────────────────

        public bool HasNextEra => CurrentEra < MarsEra.LivingWorld;
        public MarsEra NextEra => HasNextEra ? (MarsEra)((int)CurrentEra + 1) : MarsEra.LivingWorld;
        public int NextEraDeadlineYear => MainGameRealisticPlanetData.Enabled ? RealisticDeadlineYear : HasNextEra ? MainGameEraData.EraDeadlineYear(NextEra) : 0;

        double CurrentYearExact => Year + Math.Clamp(YearFraction, 0f, 1f);

        /// <summary>Years past the next Age's target year while still not in that Age (0 if on schedule or all Ages reached).</summary>
        public double EraYearsOverdue => !MainGameRealisticPlanetData.Enabled && HasNextEra && TerraformChapterActive ? Math.Max(0.0, CurrentYearExact - NextEraDeadlineYear) : 0.0;
        public bool EraOverdue => EraYearsOverdue > 0.0;
        public bool EraDeadlineApproaching => MainGameRealisticPlanetData.Enabled ? RealisticDeadlineYear > 0 && RealisticDeadlineYear - CurrentYearExact <= RealisticWarnYears(0) : HasNextEra && TerraformChapterActive && !EraOverdue
            && CurrentYearExact >= NextEraDeadlineYear - MainGameEraData.EraDeadlineWarnYears;

        /// <summary>Rival consortium claims on unclaimed sectors advance 50% faster while the colony is overdue for its next Age.</summary>
        public float EraOverdueRivalClaimMultiplier => EraOverdue ? 1.5f : 1f;

        public string NextEraDeadlineLine()
        {
            if (MainGameRealisticPlanetData.Enabled && TerraformChapterActive) return RealisticDeadlineLine();
            if (!HasNextEra) return "All Mars Ages reached.";
            if (CriticalMission != null) return CriticalMissionLine();
            int dl = NextEraDeadlineYear;
            if (!TerraformChapterActive) return $"Target: enter {MainGameEraData.EraRoman(NextEra)} by Year {dl}";
            if (EraOverdue) return $"OVERDUE: {MainGameEraData.EraRoman(NextEra)} was due by Year {dl} ({Math.Floor(EraYearsOverdue):0} yrs late) — Faith/Satisfaction slipping, rival claims +50%";
            double left = dl - CurrentYearExact;
            if (EraDeadlineApproaching) return $"DEADLINE SOON: enter {MainGameEraData.EraRoman(NextEra)} by Year {dl} ({Math.Ceiling(left):0} yrs left)";
            return $"On schedule: enter {MainGameEraData.EraRoman(NextEra)} by Year {dl} ({Math.Ceiling(left):0} yrs left)";
        }

        static string Mark(bool ok) => ok ? "yes" : "no";

        public string NextEraRequirementSummary()
        {
            if (!HasNextEra) return "Living World reached — all Age requirements met.";
            var era = NextEra;
            long minPop = MainGameEraData.EraMinPopulation(era);
            var sb = new StringBuilder();
            sb.Append($"Next {MainGameEraData.EraName(era)} needs: ");
            if (!TerraformChapterActive) sb.Append("finish the prologue contract; ");
            sb.Append($"Pop {MainGameEraData.FormatPopulation(PlanetaryPopulation)}/{MainGameEraData.FormatPopulation(minPop)} ({Mark(PlanetaryPopulation >= minPop)})");
            switch (era)
            {
                case MarsEra.IndustrialOutposts:
                    int founded = FoundedSiteCount();
                    bool warmFacility = HasWarmingFacilityOnline();
                    sb.Append($" · Founded sites {founded}/2 ({Mark(founded >= 2)})");
                    sb.Append($" · Warming facility ({Mark(warmFacility)})");
                    if (MainGameRealisticPlanetData.Enabled) sb.Append($" · Temp {PlanetTemperature:0.0}/-31.0C ({Mark(realisticPlanet.S.temperature >= MainGameRealisticPlanetData.AgeOneTemperature)})");
                    else sb.Append($" · Temp {PlanetTemperature:0.0}/-50.0C ({Mark(PlanetTemperature >= -50f)})");
                    if (!MainGameRealisticPlanetData.Enabled) sb.Append($" · Air {PlanetAtmosphere:0.000}/0.015 atm ({Mark(PlanetAtmosphere >= 0.015f)})");
                    break;
                case MarsEra.AtmosphericDawn:
                    if (MainGameRealisticPlanetData.Enabled) sb.Append($" · Microbes {realisticPlanet.S.microbes:0}/20% ({Mark(realisticPlanet.S.microbes >= MainGameRealisticPlanetData.AgeTwoMicrobes)}) · Diatoms {realisticPlanet.S.diatoms:0}/10% ({Mark(realisticPlanet.S.diatoms >= MainGameRealisticPlanetData.AgeTwoDiatoms)}) · Polar CO2 release ({Mark(PolarReleaseRunning)})");
                    else sb.Append($" · Air >= {MainGameWorksData.ArmstrongAtm:0.000} atm or Temp >= -25C ({Mark(PlanetAtmosphere >= MainGameWorksData.ArmstrongAtm || PlanetTemperature >= -25f)})");
                    sb.Append($" · First Mars-Born or Martian Calendar ({Mark(HasInstitution(MartianInstitutionFlags.FirstMarsBorn) || HasInstitution(MartianInstitutionFlags.MartianCalendar))})");
                    break;
                case MarsEra.GreenFrontier:
                    if (MainGameRealisticPlanetData.Enabled) sb.Append($" · Lichen & moss {realisticPlanet.S.lichen:0}/10% ({Mark(realisticPlanet.S.lichen >= MainGameRealisticPlanetData.AgeThreeLichen)}) · Clean soil {realisticPlanet.S.soil:0}/70% ({Mark(realisticPlanet.S.soil >= MainGameRealisticPlanetData.AgeThreeSoil)})");
                    else sb.Append($" · Outdoor plants ({Mark(HasOutdoorPlants || PlantCover >= 5f)}) and Water >= 5% ({Mark(PlanetWater >= 5f)})");
                    sb.Append($" · Olympus Institute, Charter of Rights or self-sufficiency ({Mark(HasInstitution(MartianInstitutionFlags.OlympusTechInstitute) || HasInstitution(MartianInstitutionFlags.MartianCharterOfRights) || EarthDropsPhasedOut)})");
                    break;
                case MarsEra.LivingWorld:
                    if (MainGameRealisticPlanetData.Enabled) sb.Append($" · O2 {MainGameRealisticWorks.Pa(realisticPlanet.S.o2)}/3 kPa ({Mark(realisticPlanet.S.o2 >= MainGameRealisticPlanetData.AgeFourO2 || LivingPlanetWon)}) · Plants {realisticPlanet.S.plants:0}/50% ({Mark(realisticPlanet.S.plants >= MainGameRealisticPlanetData.AgeFourPlants || LivingPlanetWon)})");
                    else sb.Append($" · Breathable air, O2 >= {MainGameWorksData.BreathableOxygen:0}% ({Mark(PlanetOxygen >= MainGameWorksData.BreathableOxygen || LivingPlanetWon)})");
                    sb.Append($" · Tharsis Agri Guilds or Valles Renaissance ({Mark(HasInstitution(MartianInstitutionFlags.TharsisAgriGuilds) || HasInstitution(MartianInstitutionFlags.VallesCulturalRenaissance))})");
                    break;
            }
            return sb.ToString();
        }

        void CheckEraDeadlines(float dtYears, List<string> bits, List<string> log, bool isTimeSkip)
        {
            if (MainGameRealisticPlanetData.Enabled || !HasNextEra || !TerraformChapterActive) return;
            if (CriticalMission != null) return; // HGW-409: the critical mission owns this deadline
            var next = NextEra;
            int bit = 1 << (int)next;
            int dl = NextEraDeadlineYear;

            if (EraOverdue)
            {
                if ((EraDeadlineMissedMask & bit) == 0)
                {
                    EraDeadlineMissedMask |= bit;
                    EraDeadlineAlertSerial++;
                    string note = $"Year {Year} — ERA DEADLINE MISSED: {MainGameEraData.EraName(next)} was due by Year {dl}. {NextEraRequirementSummary()}. Faith and Satisfaction slip and rival claims speed up until the Age is reached.";
                    LastCivilizationNote = note;
                    bits?.Add($"era deadline missed for {MainGameEraData.EraRoman(next)}");
                    log?.Add(note);
                }

                // Modest ongoing pressure: -1/yr, rising to -2/yr after 25 years overdue; never pushes below the floor.
                double perYear = (EraYearsOverdue > 25.0 ? 2.0 : 1.0) * ChronicleOverduePressureMultiplier;
                eraOverdueFaithAccum += perYear * dtYears;
                eraOverdueSatAccum += perYear * dtYears;
                int floor = MainGameEraData.EraOverduePressureFloor;
                if (eraOverdueFaithAccum >= 1.0)
                {
                    int drop = (int)Math.Floor(eraOverdueFaithAccum);
                    eraOverdueFaithAccum -= drop;
                    if (Faith > floor) Faith = Math.Max(floor, Faith - drop);
                }
                if (eraOverdueSatAccum >= 1.0)
                {
                    int drop = (int)Math.Floor(eraOverdueSatAccum);
                    eraOverdueSatAccum -= drop;
                    if (Satisfaction > floor) Satisfaction = Math.Max(floor, Satisfaction - drop);
                }
                // Real-time hours: the hourly rival tick applies the x1.5 multiplier. Time Skips do not run hourly ticks,
                // so apply a modest yearly overdue claim pressure instead.
                // HGW-337: rival claims now advance per year inside AdvanceRivalArcYears (with the overdue x1.5), in real time and Time Skips.
            }
            else if (EraDeadlineApproaching && (EraDeadlineWarnMask & bit) == 0)
            {
                EraDeadlineWarnMask |= bit;
                EraDeadlineAlertSerial++;
                string note = $"Year {Year} — ERA DEADLINE APPROACHING: enter {MainGameEraData.EraName(next)} by Year {dl}. {NextEraRequirementSummary()}.";
                LastCivilizationNote = note;
                bits?.Add($"era deadline approaching for {MainGameEraData.EraRoman(next)}");
                log?.Add(note);
            }
        }

        // ── Earth Supply Drop Phase-Out ──────────────────────────────────

        void CheckEarthDropsPhaseOut(List<string> bits, List<string> log)
        {
            if (EarthDropsPhasedOut || !TerraformChapterActive) return;

            bool coreLocal =
                MainGameEarthDependence.HasLocalRecipe(this, EarthSupplyNeed.Air) &&
                MainGameEarthDependence.HasLocalRecipe(this, EarthSupplyNeed.Water) &&
                MainGameEarthDependence.HasLocalRecipe(this, EarthSupplyNeed.Food) &&
                MainGameEarthDependence.HasLocalRecipe(this, EarthSupplyNeed.Materials);

            int depPct = MainGameEarthDependence.DependencePercent(this);
            bool matureEnough =
                CurrentEra >= MarsEra.AtmosphericDawn ||
                depPct <= 25 ||
                (CurrentEra >= MarsEra.IndustrialOutposts && (BornOnMars > 0 || PlanetaryPopulation >= 100) && depPct <= 40);

            if (!coreLocal || !matureEnough) return;

            EarthDropsPhasedOut = true;
            EarthDropsPhasedOutYear = Year;
            RecordChronicle("Milestone", "Martian Self-Sufficiency", "Earth supply drops phased out as Martian industry took over.");
            NextSupplyDropWeek = -1;
            string note = $"Year {Year} — Martian Self-Sufficiency! Local food, water, air, and industry have ended reliance on Earth supply drops.";
            LastCivilizationNote = note;
            bits?.Add("Earth supply drops permanently phased out");
            log?.Add(note);
        }

        // ── Martian Charter Laws, Culture & Institutions ─────────────────

        public bool TrySetGovernanceLaw(GovernanceLaw law, out string note)
        {
            if (!MartianLawsUnlocked) { note = "Martian Charter Laws unlock in Age II (100+ population)."; return false; }
            if (law == GovernanceLaw.MartianRepublic && CurrentEra < MarsEra.GreenFrontier && PlanetaryPopulation < 25_000)
            {
                note = "Martian Republic unlocks in Age IV (Green Frontier) or at 25,000 population.";
                return false;
            }
            ActiveGovernanceLaw = law;
            note = $"Governance Charter set to {MainGameEraData.GovernanceName(law)}.";
            LastCivilizationNote = note;
            return true;
        }

        public bool TrySetPopulationLaw(PopulationLaw law, out string note)
        {
            if (!MartianLawsUnlocked) { note = "Martian Charter Laws unlock in Age II (100+ population)."; return false; }
            if (law == PopulationLaw.OpenSkyCharter && CurrentEra < MarsEra.GreenFrontier)
            {
                note = "Open Sky Charter unlocks in Age IV (Green Frontier).";
                return false;
            }
            ActivePopulationLaw = law;
            note = $"Population Policy set to {MainGameEraData.PopulationLawName(law)}.";
            LastCivilizationNote = note;
            return true;
        }

        public bool TrySetEcologyLaw(EcologyLaw law, out string note)
        {
            if (CurrentEra < MarsEra.AtmosphericDawn) { note = "Ecological Doctrine unlocks in Age III (Atmospheric Dawn)."; return false; }
            if (law == EcologyLaw.DeepEcologyCovenant && CurrentEra < MarsEra.GreenFrontier)
            {
                note = "Deep Ecology Covenant unlocks in Age IV (Green Frontier).";
                return false;
            }
            ActiveEcologyLaw = law;
            note = $"Ecological Doctrine set to {MainGameEraData.EcologyLawName(law)}.";
            LastCivilizationNote = note;
            return true;
        }

        public bool TrySetCultureLaw(CultureLaw law, out string note)
        {
            if (CurrentEra < MarsEra.AtmosphericDawn && PlanetaryPopulation < 1_000)
            {
                note = "Civic & Cultural Focus unlocks in Age III or at 1,000 population.";
                return false;
            }
            ActiveCultureLaw = law;
            note = $"Cultural Focus set to {MainGameEraData.CultureLawName(law)}.";
            LastCivilizationNote = note;
            return true;
        }

        /// <summary>Convenience UI cycler for the Planet Map Charter Laws button.</summary>
        public string CycleNextCharterLaw()
        {
            if (!MartianLawsUnlocked) return "Charter Laws unlock in Age II (100+ population).";
            int nextGov = ((int)ActiveGovernanceLaw + 1) % 3;
            if (nextGov == (int)GovernanceLaw.MartianRepublic && CurrentEra < MarsEra.GreenFrontier && PlanetaryPopulation < 25_000)
                nextGov = 0;
            if (TrySetGovernanceLaw((GovernanceLaw)nextGov, out string msg)) return msg;
            return msg;
        }

        public string CycleNextPopulationLaw()
        {
            if (!MartianLawsUnlocked) return "Population Policy unlocks in Age II.";
            int next = ((int)ActivePopulationLaw + 1) % 4;
            if (next == (int)PopulationLaw.OpenSkyCharter && CurrentEra < MarsEra.GreenFrontier) next = 0;
            TrySetPopulationLaw((PopulationLaw)next, out string msg);
            return msg;
        }

        public string CycleNextEcologyLaw()
        {
            if (CurrentEra < MarsEra.AtmosphericDawn) return "Ecology Doctrine unlocks in Age III.";
            int next = ((int)ActiveEcologyLaw + 1) % 3;
            if (next == (int)EcologyLaw.DeepEcologyCovenant && CurrentEra < MarsEra.GreenFrontier) next = 0;
            TrySetEcologyLaw((EcologyLaw)next, out string msg);
            return msg;
        }

        public string CycleNextCultureLaw()
        {
            if (CurrentEra < MarsEra.AtmosphericDawn && PlanetaryPopulation < 1_000) return "Culture Focus unlocks in Age III.";
            int next = ((int)ActiveCultureLaw + 1) % 4;
            TrySetCultureLaw((CultureLaw)next, out string msg);
            return msg;
        }

        void CheckMartianInstitutions(List<string> bits, List<string> log)
        {
            TryUnlockInstitution(MartianInstitutionFlags.FirstMarsBorn, BornOnMars > 0, bits, log);
            // HGW-343: institutions unlock on population + planetary milestones (never on already being in the Age they gate).
            TryUnlockInstitution(MartianInstitutionFlags.MartianCalendar, TerraformChapterActive && PlanetaryPopulation >= 100, bits, log);
            TryUnlockInstitution(MartianInstitutionFlags.OlympusTechInstitute,
                PlanetaryPopulation >= 1_000 && (MainGameRealisticPlanetData.Enabled ? AgeTwoLifeMet || CurrentEra >= MarsEra.AtmosphericDawn : PlanetAtmosphere >= MainGameWorksData.ArmstrongAtm || PlanetTemperature >= -25f), bits, log);
            TryUnlockInstitution(MartianInstitutionFlags.MartianCharterOfRights,
                PlanetaryPopulation >= 5_000 && (MainGameRealisticPlanetData.Enabled ? AgeTwoLifeMet || CurrentEra >= MarsEra.AtmosphericDawn : PlanetAtmosphere >= MainGameWorksData.ArmstrongAtm || PlanetTemperature >= -25f), bits, log);
            TryUnlockInstitution(MartianInstitutionFlags.TharsisAgriGuilds,
                PlanetaryPopulation >= 25_000 && (HasOutdoorPlants || PlantCover >= 5f), bits, log);
            TryUnlockInstitution(MartianInstitutionFlags.VallesCulturalRenaissance,
                PlanetaryPopulation >= 100_000 && (HasOutdoorPlants || PlantCover >= 5f), bits, log);
            TryUnlockInstitution(MartianInstitutionFlags.PlanetaryParliament,
                PlanetaryPopulation >= 500_000 && ((MainGameRealisticPlanetData.Enabled ? Breathable : PlanetOxygen >= MainGameWorksData.BreathableOxygen) || LivingPlanetWon), bits, log);
        }

        void TryUnlockInstitution(MartianInstitutionFlags flag, bool condition, List<string> bits, List<string> log)
        {
            if (!condition || (UnlockedInstitutions & flag) != 0) return;
            UnlockedInstitutions |= flag;
            string name = MainGameEraData.InstitutionName(flag);
            string note = $"Year {Year} — Martian Institution Founded: {name}.";
            LastCivilizationNote = note;
            bits?.Add($"founded {name}");
            log?.Add(note);
            if (flag == MartianInstitutionFlags.FirstMarsBorn)
                RecordChronicle("Milestone", "First Mars-Born Generation", "The first children born on Mars entered the colony history.");
        }

        /// <summary>
        /// Mature settlements (>= 500 residents) organically expand residential and civic districts across decades,
        /// contributing passive local Materials and civic stability without requiring manual placement of every cord.
        /// </summary>
        void AdvanceOrganicCivicDistricts(float dtYears, List<string> bits, List<string> log)
        {
            if (CurrentEra < MarsEra.AtmosphericDawn && PlanetaryPopulation < 500) return;

            int newDistricts = 0;
            foreach (var s in planetSectors)
            {
                if (!s.Founded || s.SettlementPopulation < 500) continue;
                // HGW-359: the camp in view expands only when the player opens districts; remote (AUTO) camps keep growing organically.
                if (s.Index == ActiveCampIndex && DistrictExpansionUnlocked) continue;
                int targetDistricts = Math.Min(50, (int)Math.Floor(Math.Log10(Math.Max(500, s.SettlementPopulation) / 250.0) * 8.0 * LawCivicDistrictMultiplier()));
                if (s.CivicDistricts < targetDistricts)
                {
                    civicDistrictAccum += dtYears * 0.35f * LawCivicDistrictMultiplier();
                    while (civicDistrictAccum >= 1f && s.CivicDistricts < targetDistricts)
                    {
                        civicDistrictAccum -= 1f;
                        s.CivicDistricts++;
                        newDistricts++;
                    }
                }
            }

            if (newDistricts > 0)
            {
                string note = $"Year {Year}: Martian settlements organically expanded {newDistricts} new residential & civic district{(newDistricts == 1 ? "" : "s")} (total {TotalCivicDistricts}).";
                LastCivilizationNote = note;
                bits?.Add($"+{newDistricts} organic civic district{(newDistricts == 1 ? "" : "s")}");
                log?.Add(note);
            }

            // Passive late-era civic contribution: organic districts keep local Materials flowing in mature cities.
            int totalDistricts = TotalCivicDistricts;
            if (totalDistricts > 0 && dtYears >= 0.01f)
            {
                int civicMaterials = (int)Math.Floor(totalDistricts * 1.5f * dtYears);
                if (civicMaterials > 0 && longStepping) AddCapped(MainGameResourceId.Minerals, civicMaterials);
                else if (civicMaterials > 0) AddStock(MainGameResourceId.Minerals, civicMaterials);
            }
        }

        // ── Summary & HUD Helpers ────────────────────────────────────────

        public string ActiveLawsSummary()
        {
            if (!MartianLawsUnlocked) return "Laws unlock in Age II (100+ pop)";
            return $"{MainGameEraData.GovernanceName(ActiveGovernanceLaw)} · {MainGameEraData.PopulationLawName(ActivePopulationLaw)}"
                 + (CurrentEra >= MarsEra.AtmosphericDawn ? $" · {MainGameEraData.EcologyLawName(ActiveEcologyLaw)} · {MainGameEraData.CultureLawName(ActiveCultureLaw)}" : "");
        }

        public void AppendCivilizationSummary(StringBuilder sb)
        {
            if (sb == null) return;
            EnsurePlanetaryPopulationFloor();
            sb.AppendLine($"CIVILIZATION · {MainGameEraData.EraName(CurrentEra)}");
            sb.AppendLine($"  Mars Pop: {MainGameEraData.FormatPopulation(PlanetaryPopulation)} (Local Crew {PopulationTotal}) · Gen {CurrentGeneration} · Born on Mars: {BornOnMars}");
            sb.AppendLine($"  Architecture: {MainGameEraData.ArchitectureStyle(CurrentEra)}");
            if (HasNextEra || (MainGameRealisticPlanetData.Enabled && RealisticDeadlineYear > 0))
            {
                sb.AppendLine($"  {NextEraRequirementSummary()}");
                sb.AppendLine($"  {NextEraDeadlineLine()}");
            }
            if (AgingBuildingsCount > 0)
                sb.AppendLine($"  Aging structures: {AgingBuildingsCount} past 80% lifespan (open Upgrades to refurbish/upgrade)");
            if (EarthDropsPhasedOut)
                sb.AppendLine($"  Earth Drops: Phased out in Year {EarthDropsPhasedOutYear} (Martian self-sufficiency)");
            if (MartianLawsUnlocked)
                sb.AppendLine($"  Charter Laws: {ActiveLawsSummary()}");
            if (TotalCivicDistricts > 0)
                sb.AppendLine($"  Organic Districts: {TotalCivicDistricts} residential & civic districts across Mars");
            AppendChronicleSummary(sb);
            if (UnlockedInstitutions != MartianInstitutionFlags.None)
            {
                var names = new List<string>();
                foreach (MartianInstitutionFlags f in Enum.GetValues(typeof(MartianInstitutionFlags)))
                    if (f != MartianInstitutionFlags.None && (UnlockedInstitutions & f) != 0)
                        names.Add(MainGameEraData.InstitutionName(f));
                if (names.Count > 0)
                    sb.AppendLine($"  Institutions: {string.Join(", ", names)}");
            }
            sb.AppendLine();
        }

        // ── Save / Restore ───────────────────────────────────────────────

        internal void CaptureCivilization(MainGameColonySnapshot snap)
        {
            snap.civSaved = true;
            snap.currentEra = (int)CurrentEra;
            snap.planetaryPopulation = PlanetaryPopulation;
            snap.earthDropsPhasedOut = EarthDropsPhasedOut;
            snap.earthDropsPhasedOutYear = EarthDropsPhasedOutYear;
            snap.lawGovernance = (int)ActiveGovernanceLaw;
            snap.lawPopulation = (int)ActivePopulationLaw;
            snap.lawEcology = (int)ActiveEcologyLaw;
            snap.lawCulture = (int)ActiveCultureLaw;
            snap.institutionsMask = (int)UnlockedInstitutions;
            snap.suitStageAnnounced = SuitStageAnnounced;
            snap.lastCivilizationNote = LastCivilizationNote ?? "";
            snap.eraDeadlineWarnMask = EraDeadlineWarnMask;
            snap.eraDeadlineMissedMask = EraDeadlineMissedMask;
            CaptureMissions(snap);
        }

        internal void RestoreCivilization(MainGameColonySnapshot snap)
        {
            if (snap == null || !snap.civSaved)
            {
                ResetCivilizationForNewRun();
                CheckMartianInstitutions(null, null);
                EvaluateEraProgression(null, null);
                CheckEarthDropsPhaseOut(null, null);
                EraDeadlineWarnMask = 0;
                EraDeadlineMissedMask = 0;
                RestoreMissions(snap);
                return;
            }
            CurrentEra = (MarsEra)Math.Clamp(snap.currentEra, 0, (int)MarsEra.LivingWorld);
            PlanetaryPopulation = Math.Max(PopulationTotal, snap.planetaryPopulation);
            planetaryPopExact = PlanetaryPopulation;
            EarthDropsPhasedOut = snap.earthDropsPhasedOut;
            EarthDropsPhasedOutYear = snap.earthDropsPhasedOutYear;
            if (EarthDropsPhasedOut) NextSupplyDropWeek = -1;
            ActiveGovernanceLaw = (GovernanceLaw)Math.Clamp(snap.lawGovernance, 0, 2);
            ActivePopulationLaw = (PopulationLaw)Math.Clamp(snap.lawPopulation, 0, 3);
            ActiveEcologyLaw = (EcologyLaw)Math.Clamp(snap.lawEcology, 0, 2);
            ActiveCultureLaw = (CultureLaw)Math.Clamp(snap.lawCulture, 0, 3);
            UnlockedInstitutions = (MartianInstitutionFlags)snap.institutionsMask;
            SuitStageAnnounced = Math.Clamp(snap.suitStageAnnounced, 0, 2);
            LastCivilizationNote = snap.lastCivilizationNote ?? "";
            EraDeadlineWarnMask = snap.eraDeadlineWarnMask;
            EraDeadlineMissedMask = snap.eraDeadlineMissedMask;
            eraOverdueFaithAccum = 0;
            eraOverdueSatAccum = 0;
            RestoreMissions(snap);
        }
    }

    /// <summary>
    /// Subtle era &amp; aging visual tinting for placed 3D buildings using MaterialPropertyBlock
    /// (zero material instancing, zero GC allocation per frame).
    /// </summary>
    public static class MainGameEraVisuals
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();

        public static void ApplyToBuilding(GameObject go, MainGameColony colony, MainGameTile tile)
        {
            if (go == null || colony == null || tile == null) return;
            var era = (MarsEra)Math.Clamp(tile.BuiltEra, 0, (int)MarsEra.LivingWorld);
            Color tint = MainGameEraData.EraArchitectureTint(era);
            float ageFrac = colony.BuildingAgeFraction(tile);
            if (ageFrac >= MainGameEraData.AgingWarnFraction)
            {
                float wear = Mathf.Clamp01((ageFrac - MainGameEraData.AgingWarnFraction) / 0.25f);
                tint = Color.Lerp(tint, new Color(0.76f, 0.62f, 0.54f, 1f), wear * 0.65f);
            }

            var renderers = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || r is ParticleSystemRenderer) continue;
                if (GameDevTV.RTS.Utilities.BuildingSlopeBerm.IsBerm(r.transform)) continue;
                var mat = r.sharedMaterial;
                if (mat == null) continue;
                r.GetPropertyBlock(Block);
                if (mat.HasProperty(BaseColorId)) Block.SetColor(BaseColorId, tint);
                else if (mat.HasProperty(ColorId)) Block.SetColor(ColorId, tint);
                r.SetPropertyBlock(Block);
            }
        }
    }
}
