using System;

namespace GameDevTV.RTS.MainGame
{
    public enum MainGameFeature
    {
        None = 0,
        Ice,
        Glacier,
        Minerals // unused in MainGame slice but reserved
    }

    public readonly struct MainGameBuildingInfo
    {
        public readonly MainGameBuildingId Id;
        public readonly string DisplayName;
        public readonly int BuildWeeks;
        public readonly int Beds;
        public readonly int PowerOutput; // kW: solar 5 (dark in a storm), wind 5, Kilopower 10, reactors 40 / 100
        public readonly bool NeedsPower;
        public readonly int IceHarvestPerWeek; // aquifer
        public readonly int IceConsumedPerWeek; // oxygen
        public readonly int OxygenProducedPerWeek; // oxygen when powered + has ice

        public MainGameBuildingInfo(
            MainGameBuildingId id, string name, int buildWeeks, int beds,
            int powerOutput, bool needsPower, int iceHarvest, int iceIn, int o2Out)
        {
            Id = id; DisplayName = name; BuildWeeks = buildWeeks; Beds = beds;
            PowerOutput = powerOutput; NeedsPower = needsPower;
            IceHarvestPerWeek = iceHarvest; IceConsumedPerWeek = iceIn; OxygenProducedPerWeek = o2Out;
        }
    }

    public static class MainGameData
    {
        // From Unreal TTBuildings.h / TTColony.h / TTStory
        public const int LandingOxygen = 50;
        public const double O2PerColonist = 0.5;
        public const int StartColonists = 12;
        public const int HarvestRange = 3; // tiles
        public const int MainGameSteps = 6;
        /// <summary>
        /// Prologue step 3 (Habitat / beds goal) and the greenhouse, building-upgrade and Science Lab unlock.
        /// Ship bunks count. Raised from 20 to 30 on 2026-12-05 (Brian t89u). Habitat upgrade bonuses do not count
        /// (<see cref="MainGameColony.BaseBeds"/>).
        /// </summary>
        public const int BedsGoal = 20;
        public const int MainGameShuttleWeeks = 3;
        public const int MainGameShuttleSize = 6;
        public const int MainGameStormWeeks = 2;
        public const int OxygenStoreTargetMult = 3; // step 5: store 3 * O2Need
        /// <summary>Typed mine harvest per week (matches aquifer ice scale).</summary>
        public const int MineHarvestPerWeek = 8;

        /// <summary>
        /// Landing materials. The old 92-pile covered two Aquifers (16+16), the Atmosphere
        /// Processor (14), two Habitat Domes (12+12), and a Windmill (18) — leftover 4 —
        /// and ran out after Solar Greenhouses and the Urban Green Commons were added,
        /// because no Deep-Core was required and nothing refilled Materials.
        ///
        /// The first Deep-Core Mining Laser is now required after the Atmosphere Processor
        /// and before habitats, then produces +8 Materials a week.
        ///
        /// Gross spend: Aquifer 16 + Processor 14 + Deep-Core 12 + two Habitats 24
        /// + two Greenhouses 20 + Commons 12 + second Aquifer 16 + Windmill 18 = 132.
        /// Income before the food/rest unlock: +8 the week the Deep-Core finishes,
        /// +8 the week the two habitats finish = 16.
        /// On hand at that unlock: StartingMinerals - 16 - 14 - 12 - 24 + 16
        /// = StartingMinerals - 50. With 108 that is 58, which covers the urgent
        /// two Greenhouses + Commons (32) and leaves 26 (a Windmill at 18 or a
        /// second Aquifer at 16, plus a small margin). Further +8 a week pays
        /// the remaining storm and second-aquifer costs.
        /// </summary>
        public const int StartingMinerals = 108;
        /// <summary>Engineers warn when current Materials only cover this many more needed buildings.</summary>
        public const int MaterialsWarnBuildingLimit = 2;
        /// <summary>
        /// Starship battery (Brian t261u, approved 2026-12-09): starting charge in building-weeks. Sized so the Atmosphere
        /// Processor plus the first Hydroponics Rack (2 a week) run about 8 weeks, long enough to build and cable the
        /// Kilopower from the landing hand; the processor alone runs about 16. No recharge.
        /// </summary>
        public const int ShipBatteryStart = 16; // legacy building-weeks, only to load old saves
        /// <summary>Starship battery (Brian t711u-t714u, 2026-12-16): two 600 kWh packs, after a 2024 crewed Starship study.</summary>
        public const double ShipBatteryCapacityKwh = 1200.0;
        /// <summary>Most the battery delivers or takes at once (the study's packs carry about 100 kW).</summary>
        public const int ShipBatteryMaxKw = 100;
        /// <summary>The low warning shows with about a day of charge left at the current draw.</summary>
        public const double ShipBatteryLowHours = 24.0;
        /// <summary>Ship rooms on the Starship's grid (Brian t714u): kW each.</summary>
        public const int HydroRackPowerKw = 2;
        public const int CrewQuartersPowerKw = 3;
        /// <summary>Approved loads for the mines (not wired yet: mines are not grid buildings). Deep-Core stays unpowered in the prologue.</summary>
        public const int IronOreExtractorPowerKw = 3;
        public const int BasaltStripMinePowerKw = 2;
        public const int DeepCoreMiningLaserPowerKw = 20;

        /// <summary>kW a finished building draws while it runs (Brian t711u-t714u, 2026-12-16; 1 unit = 1 kW).</summary>
        public static int PowerLoadKw(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Oxygen => 5,
            MainGameBuildingId.Aquifer => 5,
            MainGameBuildingId.SabatierPlant => 10,
            MainGameBuildingId.Co2Collector => 3,
            MainGameBuildingId.RegolithProcessor => 5,
            MainGameBuildingId.ScienceLab => 3,
            MainGameBuildingId.Habitat => 6, // inflatable hab (Brian t736u, was 30)
            MainGameBuildingId.Greenhouse => 3,
            MainGameBuildingId.Commons => 6, // Brian t736u, was 12
            MainGameBuildingId.GhgFactory => GhgFactoryPowerKw,
            MainGameBuildingId.WasteRecycler => WasteRecyclerPowerKw,
            MainGameBuildingId.ModerateHeater => ModerateHeaterPowerKw,
            MainGameBuildingId.WaterPump => WaterPumpPowerKw,
            MainGameBuildingId.Hydroponics => HydroponicsPowerKw,
            MainGameBuildingId.QrfStation => QrfStationPowerKw,
            MainGameBuildingId.Foundry => FoundryPowerKw,
            _ => 0
        };

        /// <summary>The old weekly energy-pool output (Orbital Scan energy), kept apart from the kW ratings.</summary>
        public static int LegacyEnergyOutput(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Solar => 1,
            MainGameBuildingId.WindTurbine => 2,
            MainGameBuildingId.Kilopower => 2,
            MainGameBuildingId.SmallReactor => 3,
            MainGameBuildingId.ColonyReactor => 5,
            _ => 0
        };
        /// <summary>Drain per colony week for each building the battery powers (the ship rooms count as one).</summary>
        public const int ShipBatteryDrainPerBuilding = 1;
        /// <summary>The one-time low warning shows at this many weeks left (the Kilopower takes about 4 to place, berm and cable).</summary>
        public const int ShipBatteryLowWeeks = 4; // legacy
        /// <summary>Starship hookup (Brian 2026-12-11): building-weeks of charge per spare power unit per colony week.</summary>
        public const int ShipBatteryRechargePerSparePower = 1;
        public const string ShipBatteryFullNote = "Ship battery fully recharged from generator power.";
        public const string ShipBatteryLowNote = "Ship battery running low. Connect the Kilopower.";
        public const string ShipBatteryEmptyNote = "Ship battery empty. The Starship no longer powers anything hooked up to it. Cable the ship to the Kilopower or another generator.";

        /// <summary>Camp grid fill per End Week while storm has not darkened camp.</summary>
        public const int CampEnergyGeneration = 8;
        /// <summary>Orbital Scan spend from the energy pool (not minerals).</summary>
        public const int OrbitalScanEnergyCost = 5;

        /// <summary>Minerals paid to place a mine on a surveyed deposit.</summary>
        public const int MineMineralCost = 12;

        // ── Regolith Processor (PK item 25 step (a), APPROVED 2026-12-04, Brian t9u). Starting values, TBD after Play. ──
        /// <summary>Materials paid to build a Regolith Processor.</summary>
        public const int RegolithProcessorMineralCost = 14;
        /// <summary>Materials a powered, staffed Regolith Processor makes each shift (PK 25: low, steady, about 3–4).</summary>
        public const int RegolithProcessorMaterialsPerWeek = 3;
        /// <summary>Iron trickle from the same regolith (iron oxides) each shift.</summary>
        public const int RegolithProcessorIronPerWeek = 1;

        // ── CO2 Collector (PK item 25 step (b), APPROVED 2026-12-04, Brian t9u). Starting values, TBD after Play. ──
        /// <summary>Materials paid to build a CO2 Collector.</summary>
        public const int Co2CollectorMineralCost = 12;
        /// <summary>CO2 a powered, staffed collector gathers from the air each shift.</summary>
        public const int Co2CollectorPerWeek = 4;
        /// <summary>Extra CO2 a shift at a polar camp (seasonal dry-ice frost).</summary>
        public const int Co2CollectorPolarBonus = 2;

        // ── PK item 26 research tree (APPROVED 2026-12-04, Brian t9u/t13u/t14u). Starting values, TBD after Play. ──
        /// <summary>Research points a shift from the landing kit's field bench (keeps the old 1-shift-per-week pace).</summary>
        public const int ResearchFieldBenchPoints = 1;
        public const int ScienceLabMineralCost = 16;
        public const int ScienceLabPointsWithScientist = 3;
        public const int ScienceLabPointsUnstaffed = 1;
        public const int SabatierMineralCost = 20;
        // Brian 2026-12-17 (t821u): placeable Greenhouse-Gas Factory (replaces off-map timer project).
        public const int GhgFactoryMineralCost = 30;
        public const int GhgFactoryBuildWeeks = 3;
        public const int GhgFactoryPowerKw = 10;
        /// <summary>CO2 + 2 H2O → CH4 + 2 O2 (Sabatier plus electrolysis), scaled to shift units.</summary>
        public const int SabatierCo2PerWeek = 4;
        public const int SabatierIcePerWeek = 2;
        public const int SabatierMethanePerWeek = 2;
        public const int SabatierOxidizerPerWeek = 4;
        /// <summary>Research-route build cost. Corporate shipping (80–100 Materials) is a later PK 26 step.</summary>
        public const int SmallReactorMineralCost = 40;
        public const int SmallReactorPowerOutput = 40; // kW (NASA 40 kWe surface reactor study)

        // ── PK item 32 (b) reactor tiers (APPROVED 2026-12-05, Brian t81u). Starting values, TBD after Play. ──
        // One hex is about 11 m (item 31). Exclusion: CP / Habitat / Commons may not sit this close (either way round).
        // Caution: colonists housed outside the ship, or operating a building, inside this ring lose Satisfaction each End Shift.
        public const int KilopowerMineralCost = 0;
        public const int KilopowerBuildWeeks = 2;
        public const int KilopowerPowerOutput = 10; // kW (NASA Kilopower 10 kWe)
        public const int KilopowerExclusionTiles = 4;
        public const int KilopowerCautionTiles = 6;
        public const int KilopowerCautionLoss = 5;
        public const int SmallReactorBuildWeeks = 3;
        public const int SmallReactorExclusionTiles = 6;
        public const int SmallReactorCautionTiles = 8;
        public const int SmallReactorCautionLoss = 8;
        public const int ColonyReactorMineralCost = 60;
        public const int ColonyReactorBuildWeeks = 4;
        public const int ColonyReactorPowerOutput = 100; // kW
        public const int ColonyReactorExclusionTiles = 8;
        public const int ColonyReactorCautionTiles = 10;
        public const int ColonyReactorCautionLoss = 10;
        public const int ColonyReactorResearchPoints = 14;
        public const int PowerCableMineralCost = 4;
        public const int PowerCableBuildWeeks = 1;
        /// <summary>Chance (percent) a running reactor scrams on a dust-storm End Shift. At most once per reactor per storm.</summary>
        public const int KilopowerScramPercent = 8;
        public const int SmallReactorScramPercent = 5;
        public const int ColonyReactorScramPercent = 3;
        /// <summary>Shifts an Engineer (or Generalist) needs to restart a scrammed reactor. Tier 3 is rarer but longer.</summary>
        public const int KilopowerRestartShifts = 1;
        public const int SmallReactorRestartShifts = 1;
        public const int ColonyReactorRestartShifts = 2;

        /// <summary>Colonists work construction and terraforming at or above this.</summary>
        public const int WorkThreshold = 40;
        public const int SatisfactionStart = 80;
        public const int FaithStart = 80;
        public const int AirCriticalSatisfactionLoss = 20;
        public const int UnhousedSatisfactionLoss = 15;
        public const int NeedsMetSatisfactionGain = 8;
        public const int StepAdvancedFaithGain = 15;
        public const int QuietWeekFaithLoss = 8;
        /// <summary>Faith bump when the colony meets life-support without advancing a story step.</summary>
        public const int SteadyWeekFaithGain = 6;
        public const int DeadlineFaithLoss = 15;
        public const int DeadlinePressureWeeks = 2;
        /// <summary>If Faith hits 0 but AIR ≥ this multiple of weekly need (and crew still works), contract extends here instead of cancelling.</summary>
        public const int FaithRecoveryFloor = 12;

        // ── Colonist autonomy + daily needs (docs/specs/2026-11-30-autonomous-colonists-design.md) ──
        /// <summary>Survey Team volunteers per card (the two crew capsules).</summary>
        public const int SurveyTeamSize = 2;
        /// <summary>At or above this, a colonist off a build or survey rests a week when a bed or bunk is free.</summary>
        public const int FatigueRestThreshold = 80;
        public const int WorkFatiguePerWeek = 15;
        // Shift skill (Brian t614u / t615u). 1 Rookie, 2 Trained (landing and shuttle crew),
        // 3 Veteran (requested crew), 4 Expert (spent experience at an upgrade juncture).
        public const int ColonistSkillRookie = 1;
        public const int ColonistSkillTrained = 2;
        public const int ColonistSkillVeteran = 3;
        public const int ColonistSkillExpert = 4;
        /// <summary>XP for a week on a matching-trait shift (Engineer, Grower, or Scientist).</summary>
        public const int ExperienceShiftWeek = 2;
        /// <summary>XP for a week building, surveying, or covering as a Generalist.</summary>
        public const int ExperienceLaborWeek = 1;
        public const int SkillXpRookieToTrained = 5;
        public const int SkillXpTrainedToVeteran = 8;
        public const int SkillXpVeteranToExpert = 14;
        /// <summary>Building upgrades first appear after step 3 (when MainGameStep reaches this).</summary>
        public const int BuildingUpgradeUnlockStep = 4;
        public const int BuildingUpgradeTierCap = 2;
        public const int BuildingUpgradeMaterialsTier1 = 6;
        public const int BuildingUpgradeMaterialsTier2 = 10;
        public const int BuildingUpgradeXpTier1 = 4;
        public const int BuildingUpgradeXpTier2 = 8;

        // ── Upgrade Points and colonist attributes (PK item 13, APPROVED Brian t643u, 2026-12-02). ──
        // Every number here is a starting value, TBD after Play.
        /// <summary>Upgrade Points awarded for reaching a prologue Upgrade screen.</summary>
        public const int UpgradePointsPrologueScreen = 2;
        /// <summary>Upgrade Points awarded for reaching a terraform-round Upgrade screen.</summary>
        public const int UpgradePointsTerraformScreen = 3;
        /// <summary>Points taken off a training step when the colonist has the old on-the-job XP threshold (5 / 8 / 14).</summary>
        public const int SkillTrainXpDiscount = 1;
        public const int BuildingUpgradePointsTier1 = 2;
        public const int BuildingUpgradePointsTier2 = 3;
        public const int AttributeMin = 1;
        public const int AttributeMax = 5;
        /// <summary>Attribute value with no effect at all.</summary>
        public const int AttributeNeutral = 3;
        /// <summary>Work fatigue per shift: −1 per Endurance point above 3, +1 per point below (TBD).</summary>
        public const int EnduranceFatigueStep = 1;
        /// <summary>A shift's morale loss is softened (or sharpened) by 1 per Temperament point away from 3 (TBD).</summary>
        public const int TemperamentMoraleStep = 1;
        /// <summary>Morale per Sociability point away from 3: high gets more from a Commons day off, low dislikes full domes (TBD).</summary>
        public const int SociabilityMoraleStep = 1;
        /// <summary>Resilience per point counts as this much morale when the waste-sickness pick is made (TBD).</summary>
        public const int ResilienceSickBias = 5;
        /// <summary>Research progress per Curiosity point above 3 for each researcher; 100% takes a shift off (TBD).</summary>
        public const int CuriosityResearchPercent = 25;
        public const int GreenhouseUpgradeMeals = 20;
        public const int HabitatUpgradeBeds = 4;
        public const int CommonsUpgradeSeats = 5;
        public const int PowerUpgradeOutput = 1;
        public const int MineUpgradeMaterials = 4;
        /// <summary>Air added per Atmosphere Processor upgrade tier. IceConsumedPerWeek stays 4.</summary>
        public const int OxygenUpgradeAir = 4;
        // Post-contract terraform chapter (item 11). Does not change IceConsumedPerWeek, aquifer harvest, or Command Post seats.
        /// <summary>Real Mars, about 6.36 mbar (PK item 18). Item 18 replaced the item 11 goals below; they are kept for old reports and tests only.</summary>
        public const float TerraformAtmosphereStart = 0.006f;
        public const float TerraformAtmosphereGoal = 0.30f;
        /// <summary>atm added per air unit the Atmosphere Processor actually produces (12 air → 0.024 atm a week).</summary>
        public const float TerraformAtmospherePerAir = 0.002f;
        public const float TerraformTemperatureStart = -60f;
        public const float TerraformTemperatureGoal = 0f;
        public const float TerraformPlantTemperature = 5f;
        public const float TerraformHeatPerProcessor = 3f;
        public const float TerraformHeatPerWindmill = 2f;
        public const float TerraformWaterStart = 0f;
        public const float TerraformWaterGoal = 5f;
        /// <summary>Surface-water percent added per ice unit harvested, only at or above 0°C. Does not change how much ice a drill pulls. 8 ice → 0.5% a week.</summary>
        public const float TerraformWaterPerIce = 0.0625f;
        /// <summary>A tired shift worker hands off at this fatigue, before they would hit the rest line next week.</summary>
        public const int RotationHandOffFatigue = 65;
        /// <summary>Relief must be under this, so two tired workers never trade the shift back and forth.</summary>
        public const int RotationReliefMaxFatigue = 50;
        /// <summary>On a shift, fatigue per week is WorkFatiguePerWeek minus this times (skill − Trained): Rookie 20, Trained 15, Veteran 10.</summary>
        public const int SkillFatigueStep = 5;
        /// <summary>Starting cost to request one colonist (Brian skipped the number; adjustable after Play).</summary>
        public const int CrewRequestMaterialsCost = 8;
        public const int CrewRequestArrivalWeeks = 2;
        public const int CrewRequestMaxPerType = 2;
        public const int CrewRequestMaxTotal = 6;
        public const int IdleFatigueRecoveryPerWeek = 10;
        public const int RestFatigueRecovery = 60;
        public const int HungryFatiguePerDay = 2;
        public const int MissedRestFatigue = 10;
        /// <summary>
        /// Superseded 2026-12-05 (Brian t84u): the old 4 "rest bunks" that were not beds are gone. The Starship now has
        /// <see cref="ShipStartBunks"/> bunks that count as beds (TotalBeds), and worn-out colonists rest in any free bed.
        /// </summary>
        public const int CommandPostRestBunks = 0;
        /// <summary>PK item 30 (d), Brian t84u: one bunk for each of the 12 colonists who flew in. Counted as beds like Habitat beds.</summary>
        public const int ShipStartBunks = StartColonists;
        /// <summary>Bunks one fitted Crew Quarters bay adds (cargo bay unloaded and fitted with bunks).</summary>
        public const int CrewQuartersBunksPerBay = 6;
        public const int CrewQuartersMineralCost = 8;
        /// <summary>Legacy week count (no longer the timer): ship fits take <see cref="BuildCrewHours"/> of their Materials.</summary>
        public const int CrewQuartersBuildWeeks = 2;
        /// <summary>Landing ration crates. One ration per colonist per colony day.</summary>
        public const int LandingRations = 1000;
        public const int RationsPerColonistPerDay = 1;
        /// <summary>Solar Greenhouse harvest with a Grower on shift (a Generalist grows half).</summary>
        public const int GreenhouseRationsPerWeek = 70;
        /// <summary>PK item 32 (a): first ship Hydroponics Rack. Starting values, tune after Play. Trained Grower baseline; a Generalist grows half.</summary>
        public const int HydroRackMineralCost = 8;
        public const int HydroRackBuildWeeks = 2;
        public const int HydroRackRationsPerWeek = 40;
        /// <summary>PK item 32 (a2), Brian t79u; yields retuned t79s475 (Mk II 45, Mk III 55). Costs unchanged.</summary>
        public const int HydroRack2MineralCost = 10;
        public const int HydroRack2BuildWeeks = 2;
        public const int HydroRackMk2MineralCost = 8;
        public const int HydroRackMk2BuildWeeks = 2;
        public const int HydroRackRationsMk2 = 55;
        public const int HydroRackMk3MineralCost = 12;
        public const int HydroRackMk3BuildWeeks = 3;
        public const int HydroRackRationsMk3 = 65;
        public const int HydroRackMaxLevel = 3;
        // PK item 32 (a3) rack water (APPROVED 2026-12-05, Brian t81u). Hydroponics recirculates its nutrient water and
        // condenses most transpiration back, so each rack only needs a small top-up a shift. One unit is one colonist-week
        // of drinking water. Taken from the tanks first, then spare ice (WaterPerIce), never the air or drinking ice.
        public const int HydroRackWaterMk1 = 1;
        public const int HydroRackWaterMk2 = 2;
        public const int HydroRackWaterMk3 = 3;
        public const int HungryMoraleLossPerDay = 3;
        /// <summary>Day-off seats kept for Command Post seating (locked). The basic day off is not limited by these.</summary>
        public const int CommandPostRestSeats = 12;
        /// <summary>Better day-off seats per finished Urban Green Commons (item 14).</summary>
        public const int CommonsRestSeats = 15;
        public const int MissedRestMoraleLoss = 10;
        /// <summary>Basic day off (item 14): everyone gets this from shift 1, with no seat limit.</summary>
        public const int DayOffMoraleGain = 3;
        /// <summary>Commons day off morale (item 14). Replaces the basic +3 for colonists in a Commons seat.</summary>
        public const int CommonsDayOffMoraleGain = 8;
        /// <summary>Fatigue recovered on a basic day off; a Commons day recovers twice this.</summary>
        public const int DayOffFatigueRecovery = IdleFatigueRecoveryPerWeek;
        /// <summary>Colony Faith for a fully used Commons shift, capped at this much per shift.</summary>
        public const int CommonsFaithGain = 1;
        public const int WastePerColonistPerDay = 1;
        /// <summary>Waste the Command Post processes per colony day (the landing crew).</summary>
        public const int CommandPostWastePerDay = 12;
        /// <summary>Extra waste each finished Habitat Domes processes per colony day (stand-in for a Recycler).</summary>
        public const int HabitatWastePerDay = 5;
        // ── Waste Recycler (PK item 67, TOP PRIORITY 2026-12-19). Starting values, TBD after Brian's Play check. ──
        /// <summary>Waste each finished, powered Waste Recycler processes per colony day.</summary>
        public const int WasteRecyclerPerDay = 20;
        public const int WasteRecyclerMineralCost = 14;
        public const int WasteRecyclerPowerKw = 4;
        // ── M85 Moderate Heater & M86 Water Pump (4X eXploit slice) ──
        public const int ModerateHeaterMineralCost = 18;
        public const int ModerateHeaterBuildWeeks = 2;
        public const int ModerateHeaterPowerKw = 8;
        public const float ModerateHeaterHeatTier0 = 3f;
        public const float ModerateHeaterHeatUpgrade = 1.5f;
        public const int WaterPumpMineralCost = 22;
        public const int WaterPumpBuildWeeks = 2;
        public const int WaterPumpPowerKw = 7;
        public const float WaterPumpMeltTier0 = 0.09f;
        public const float WaterPumpMeltUpgrade = 0.045f;

        // HGW-340: Outdoor Farm (open-air agriculture once outdoor plants, clean soil, and liquid water are viable).
        public const int OutdoorFarmMineralCost = 8;
        public const int OutdoorFarmBuildWeeks = 1;
        public const int OutdoorFarmRationsPerWeek = 140;
        public const int OutdoorFarmUpgradeMeals = 35;
        public const float OutdoorFarmMinSoilCleaned = 25f;
        public const float OutdoorFarmPlantCoverPerYear = 0.35f;
        public const float OutdoorFarmOxygenPerYear = 0.04f;

        // HGW-423: Standalone Hydroponics building (available at every camp, based on Command Center Hydroponics Rack logic).
        public const int HydroponicsMineralCost = 10;
        public const int HydroponicsBuildWeeks = 2;
        public const int HydroponicsPowerKw = 3;
        public const int HydroponicsWaterPerWeek = 2;
        public const int HydroponicsRationsPerWeek = 55;
        public const int HydroponicsUpgradeMeals = 15;
        // HGW-425: QRF Station (Brian 2026-12-31 7:11 AM). Fire-station base: each station houses one QRF team.
        public const int QrfStationMineralCost = 16;
        public const int QrfStationBuildWeeks = 3;
        public const int QrfStationPowerKw = 4;
        // HGW-431: Age II Foundry (20 Materials + 4 Iron, 48 crew-hours / 3 weeks, 5 kW Tier 1 / 15 kW Tier 2-3).
        public const int FoundryMineralCost = 20;
        public const int FoundryIronCost = 4;
        public const int FoundryBuildWeeks = 3;
        public const int FoundryPowerKw = 15;
        public const int WasteStorage = 40;
        public const int WasteMoraleLossPerDay = 2;
        /// <summary>Weeks in a row over waste storage before someone falls sick for a week.</summary>
        public const int WasteSickWeeks = 2;
        /// <summary>
        /// Drinking water is small: 1 unit per colonist per colony WEEK (about a seventh of a unit a day),
        /// far below the 1 ration a day of food. 12 colonists drink 12 a week; 18 drink 18.
        /// </summary>
        public const int WaterPerColonistPerWeek = 1;
        /// <summary>Landing water tanks.</summary>
        public const int LandingWater = 20;
        /// <summary>Command Post water reclaimer per week. Covers the landing 12 with room to spare.</summary>
        public const int CommandPostWaterPerWeek = 12;
        /// <summary>Processed waste returns 1 water per this many units (12 colonists ≈ 4 a week, 18 ≈ 6).</summary>
        public const int WastePerRecycledWater = 20;
        /// <summary>Water refined from 1 ice — only ice left AFTER the Atmosphere Processor took its weekly ice.</summary>
        public const int WaterPerIce = 2;
        /// <summary>A thirsty week: a bit worse than a fully hungry week (7 × 3 = 21).</summary>
        public const int ThirstyMoraleLoss = 24;
        public const int ThirstyFatigue = 10;
        public static int AirReserveFaithExtensionThreshold(int weeklyNeed) =>
            Math.Max(weeklyNeed, 1) * OxygenStoreTargetMult;

        public static MainGameBuildingInfo Get(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Aquifer => new(id, "Ice Aquifer", 2, 0, 0, true, 8, 0, 0),
            MainGameBuildingId.Oxygen => new(id, "Atmosphere Processor", 2, 0, 0, true, 0, 4, 12),
            MainGameBuildingId.Solar => new(id, "Solar Array", 1, 0, 5, false, 0, 0, 0),
            MainGameBuildingId.Habitat => new(id, "Habitat Domes", 2, 10, 0, true, 0, 0, 0),
            MainGameBuildingId.WindTurbine => new(id, "Windmill", 2, 0, 5, false, 0, 0, 0),
            MainGameBuildingId.CommandPost => new(id, "Command Post", 0, 0, 0, false, 0, 0, 0),
            MainGameBuildingId.Greenhouse => new(id, "Solar Greenhouse", 1, 0, 0, true, 0, 0, 0),
            MainGameBuildingId.Commons => new(id, "Urban Green Commons", 1, 0, 0, true, 0, 0, 0),
            MainGameBuildingId.RegolithProcessor => new(id, "Regolith Processor", 2, 0, 0, true, 0, 0, 0),
            MainGameBuildingId.Co2Collector => new(id, "CO2 Collector", 2, 0, 0, true, 0, 0, 0),
            MainGameBuildingId.ScienceLab => new(id, "Science Lab", 2, 0, 0, true, 0, 0, 0),
            MainGameBuildingId.SabatierPlant => new(id, "Sabatier Plant", 3, 0, 0, true, 0, 0, 0),
            MainGameBuildingId.SmallReactor => new(id, "Small Nuclear Reactor", SmallReactorBuildWeeks, 0, SmallReactorPowerOutput, false, 0, 0, 0),
            MainGameBuildingId.Kilopower => new(id, "Kilopower Unit", KilopowerBuildWeeks, 0, KilopowerPowerOutput, false, 0, 0, 0),
            MainGameBuildingId.ColonyReactor => new(id, "Colony Reactor", ColonyReactorBuildWeeks, 0, ColonyReactorPowerOutput, false, 0, 0, 0),
            MainGameBuildingId.PowerCable => new(id, "Power Cable", PowerCableBuildWeeks, 0, 0, false, 0, 0, 0),
            MainGameBuildingId.GhgFactory => new(id, "Greenhouse-Gas Factory", GhgFactoryBuildWeeks, 0, 0, true, 0, 0, 0),
            MainGameBuildingId.WasteRecycler => new(id, "Waste Recycler", 2, 0, 0, true, 0, 0, 0),
            MainGameBuildingId.ModerateHeater => new(id, "Moderate Heater", ModerateHeaterBuildWeeks, 0, 0, true, 0, 0, 0),
            MainGameBuildingId.WaterPump => new(id, "Water Pump", WaterPumpBuildWeeks, 0, 0, true, 0, 0, 0),
            MainGameBuildingId.OutdoorFarm => new(id, "Outdoor Farm", OutdoorFarmBuildWeeks, 0, 0, false, 0, 0, 0),
            MainGameBuildingId.Hydroponics => new(id, "Hydroponics", HydroponicsBuildWeeks, 0, 0, true, 0, 0, 0),
            MainGameBuildingId.QrfStation => new(id, "QRF Station", QrfStationBuildWeeks, 0, 0, false, 0, 0, 0),
            MainGameBuildingId.Foundry => new(id, "Foundry", FoundryBuildWeeks, 0, 0, false, 0, 0, 0),
            _ => new(MainGameBuildingId.None, "", 0, 0, 0, false, 0, 0, 0)
        };

        // ── Part C realistic job rates (APPROVED 2026-12-11, Brian). Builders walk out in real time, so the old
        // HaulWeeks distance penalty is gone. A job is a pile of crew-hours; every crew member on it does one an hour
        // in work hours (08:00-12:00, 13:00-17:00). ──
        /// <summary>Crew-hours per Material in a building or ship fit (Materials x 2 + 8).</summary>
        public const float CrewHoursPerMaterial = 2f;
        /// <summary>Fixed crew-hours on every build: site prep, hookup and checkout.</summary>
        public const float CrewHoursBase = 8f;
        /// <summary>The Kilopower comes from the cargo hold (0 Materials), already assembled: 8 crew-hours, half a workday with its 2 builders, so it is online on day 1 if placed in the morning (Brian 2026-12-16, t731u; was 48).</summary>
        public const float KilopowerCrewHours = 8f;
        /// <summary>Faster Build research: builds need this share of their crew-hours.</summary>
        public const float FasterBuildCrewHoursMult = 0.75f;
        /// <summary>Research: lab-hours a staffed Scientist works per research point (2 workdays).</summary>
        public const float LabHoursPerResearchPoint = 16f;
        /// <summary>Hazard repairs in crew-hours (quick / default / major), worked by 1-2 crew.</summary>
        public const int QuickRepairCrewHours = 8;
        public const int DefaultRepairCrewHours = 16;
        public const int MajorRepairCrewHours = 24;
        public const int MaxRepairCrew = 2;
        /// <summary>Survey Team EVA limit: suit air, water and rations for one sortie, in suit-hours (walk out + scan + walk back).</summary>
        public const float SurveyEvaSuitHours = 8f;
        /// <summary>Safety reserve the team keeps in the suits; a trail must fit inside the limit minus this.</summary>
        public const float SurveyEvaReserveHours = 0.5f;

        /// <summary>Crew-hours for a job costing <paramref name="materials"/> Materials: Materials x 2 + 8.</summary>
        public static float BuildCrewHours(int materials) => Math.Max(0, materials) * CrewHoursPerMaterial + CrewHoursBase;

        /// <summary>
        /// Prologue prefabs and inflatables (Brian t736u/t737u): unloading, anchoring, inflating and cabling takes
        /// 4 crew-hours for the light gear and 8 for the bigger units, instead of Materials x 2 + 8.
        /// </summary>
        public static float PrefabDeployCrewHours(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Solar => 4f,
            MainGameBuildingId.WindTurbine => 4f,
            MainGameBuildingId.Greenhouse => 6f,
            MainGameBuildingId.Aquifer => 8f,
            MainGameBuildingId.Oxygen => 8f,
            MainGameBuildingId.Habitat => 8f,
            MainGameBuildingId.Commons => 8f,
            MainGameBuildingId.ScienceLab => 8f,
            MainGameBuildingId.RegolithProcessor => 8f,
            MainGameBuildingId.Co2Collector => 8f,
            MainGameBuildingId.SabatierPlant => 8f,
            MainGameBuildingId.WasteRecycler => 8f,
            MainGameBuildingId.ModerateHeater => 8f,
            MainGameBuildingId.WaterPump => 8f,
            MainGameBuildingId.OutdoorFarm => 6f,
            MainGameBuildingId.Hydroponics => 8f,
            MainGameBuildingId.QrfStation => 8f,
            MainGameBuildingId.Foundry => 9f,
            _ => 0f
        };

        /// <summary>Crew-hours to build <paramref name="id"/> (0 for instant pads such as the Command Post).</summary>
        public static float CrewHoursFor(MainGameBuildingId id)
        {
            if (id == MainGameBuildingId.None || Get(id).BuildWeeks <= 0) return 0f;
            if (id == MainGameBuildingId.Kilopower) return KilopowerCrewHours;
            float prefab = PrefabDeployCrewHours(id);
            if (prefab > 0f) return prefab;
            return BuildCrewHours(MineralCost(id));
        }

        /// <summary>"2.5 workdays" for <paramref name="crewHours"/> split over <paramref name="crew"/> people (8 work hours a day).</summary>
        public static string WorkdaysText(float crewHours, int crew)
        {
            float days = crewHours / Math.Max(1, crew) / 8f;
            string d = days.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            return days > 0.999f && days < 1.001f ? "1 workday" : d + " workdays";
        }

        /// <summary>"40 crew-hours (about 2.5 workdays with 2 builders)".</summary>
        public static string BuildTimeText(float crewHours, int crew)
        {
            crew = Math.Max(1, crew);
            return $"{Math.Round(crewHours)} crew-hours (about {WorkdaysText(crewHours, crew)} with {crew} builder{(crew == 1 ? "" : "s")})";
        }

        /// <summary>Card / tooltip build time for a building at its normal crew size.</summary>
        public static string BuildTimeText(MainGameBuildingId id) => MainGameRealisticPlanetData.Enabled && id == MainGameBuildingId.GhgFactory
            ? BuildTimeText(CrewHoursFor(id), MainGameColony.BuildCrewSize(id)) + ", then 5 yrs for the 1 GW complex"
            : BuildTimeText(CrewHoursFor(id), MainGameColony.BuildCrewSize(id));

        /// <summary>Minerals spent when starting construction (0 = free / not buildable via hand).</summary>
        public static int MineralCost(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Aquifer => 16,
            MainGameBuildingId.Oxygen => 14,
            MainGameBuildingId.Solar => 10,
            MainGameBuildingId.Habitat => 12,
            MainGameBuildingId.WindTurbine => 18,
            MainGameBuildingId.Greenhouse => 10,
            MainGameBuildingId.Commons => 12,
            MainGameBuildingId.RegolithProcessor => RegolithProcessorMineralCost,
            MainGameBuildingId.Co2Collector => Co2CollectorMineralCost,
            MainGameBuildingId.ScienceLab => ScienceLabMineralCost,
            MainGameBuildingId.SabatierPlant => SabatierMineralCost,
            MainGameBuildingId.SmallReactor => SmallReactorMineralCost,
            MainGameBuildingId.Kilopower => KilopowerMineralCost,
            MainGameBuildingId.ColonyReactor => ColonyReactorMineralCost,
            MainGameBuildingId.PowerCable => PowerCableMineralCost,
            MainGameBuildingId.GhgFactory => GhgFactoryMineralCost,
            MainGameBuildingId.WasteRecycler => WasteRecyclerMineralCost,
            MainGameBuildingId.ModerateHeater => ModerateHeaterMineralCost,
            MainGameBuildingId.WaterPump => WaterPumpMineralCost,
            MainGameBuildingId.OutdoorFarm => OutdoorFarmMineralCost,
            MainGameBuildingId.Hydroponics => HydroponicsMineralCost,
            MainGameBuildingId.QrfStation => QrfStationMineralCost,
            MainGameBuildingId.Foundry => FoundryMineralCost,
            _ => 0
        };

        /// <summary>HGW-431: extra Iron cost to build a structure (Foundry = 4 Iron).</summary>
        public static int IronCost(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Foundry => FoundryIronCost,
            _ => 0
        };

        /// <summary>Colony weeks to complete a MainGame research project.</summary>
        public static int ResearchWeeks(MainGameResearchId id) => id switch
        {
            MainGameResearchId.FasterBuild => 2,
            MainGameResearchId.LongerPowerReach => 3,
            MainGameResearchId.ExtraScanType => 2,
            MainGameResearchId.ExtendedSurvey => 2,
            _ => 1
        };

        /// <summary>XP to raise this skill one step, or 0 at Expert.</summary>
        public static int SkillUpgradeXpCost(int skill)
        {
            if (skill >= ColonistSkillExpert) return 0;
            if (skill <= ColonistSkillRookie) return SkillXpRookieToTrained;
            if (skill == ColonistSkillTrained) return SkillXpTrainedToVeteran;
            return SkillXpVeteranToExpert;
        }

        /// <summary>Materials to raise a building from this tier to the next, or 0 at the cap.</summary>
        public static int BuildingUpgradeMaterialsCost(int tier) =>
            tier <= 0 ? BuildingUpgradeMaterialsTier1
                : tier == 1 ? BuildingUpgradeMaterialsTier2
                : 0;

        /// <summary>Old item-10 building XP cost. No longer charged since item 13 (points + Materials, no colonist payer).</summary>
        public static int BuildingUpgradeXpCost(int tier) =>
            tier <= 0 ? BuildingUpgradeXpTier1
                : tier == 1 ? BuildingUpgradeXpTier2
                : 0;

        /// <summary>Upgrade Points to raise a skill one step before any XP discount, or 0 at Expert (TBD).</summary>
        public static int SkillTrainPointCost(int skill)
        {
            if (skill >= ColonistSkillExpert) return 0;
            if (skill <= ColonistSkillRookie) return 2;
            if (skill == ColonistSkillTrained) return 3;
            return 4;
        }

        /// <summary>Upgrade Points to raise a building from this tier to the next, or 0 at the cap.</summary>
        public static int BuildingUpgradePointCost(int tier) =>
            tier <= 0 ? BuildingUpgradePointsTier1
                : tier == 1 ? BuildingUpgradePointsTier2
                : 0;

        /// <summary>Upgrade Points to raise an attribute one step from this value: 1, or 2 for the last step to 5; 0 at the cap.</summary>
        public static int AttributeRaisePointCost(int value)
        {
            if (value >= AttributeMax) return 0;
            return value >= AttributeMax - 1 ? 2 : 1;
        }

        public static bool IsUpgradableBuilding(MainGameBuildingId id) =>
            id == MainGameBuildingId.Oxygen
            || id == MainGameBuildingId.Solar
            || id == MainGameBuildingId.Habitat
            || id == MainGameBuildingId.WindTurbine
            || id == MainGameBuildingId.Greenhouse
            || id == MainGameBuildingId.Commons
            || id == MainGameBuildingId.ModerateHeater
            || id == MainGameBuildingId.WaterPump
            || id == MainGameBuildingId.OutdoorFarm
            || id == MainGameBuildingId.Hydroponics;
    }
}
