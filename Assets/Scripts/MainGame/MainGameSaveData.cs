using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    // Full save and load, phase 1 (PK item 16, approved Brian t659u): the colony itself.
    // Plain serializable records for JsonUtility (no dictionaries, no sets, no nulls that matter).

    [Serializable]
    public class MainGameTileSave
    {
        public int index;
        public bool hasCell;
        public int cellX;
        public int cellY;
        public int feature;
        public int depositLeft;
        public bool revealed;
        public bool lit;
        public int building;
        public bool broken;
        public int upgradeTier;
        // Card hazards: repair shifts left and what broke it.
        public int repairLeft;
        public int brokenBy;
        // Phase 2: the Survey Team walked this tile (dirt trail and "?" dismissals are rebuilt from it).
        public bool trail;
        // PK item 32 (b): a scrammed reactor's restart shifts left, and whether it already scrammed this storm. Old slots read 0 / false.
        public int scramLeft;
        public bool scrammedThisStorm;
        // PK t606u: piled foundation on thawed ground. Old slots read false.
        public bool piled;
        // Repair sign-off: player approved the repair / restart. Old slots have no repairSignoffSaved and load as approved.
        public bool repairApproved;
        // Breakdown decision events (Brian 2026-12-20): jury-rigged bypass, and the breakdown window already answered. Old slots read false.
        public bool bypassed;
        public bool breakdownDecided;
        // HGW-341: building lifespan (50-100 yrs) & era-evolving architecture. Older saves default to 0 / false.
        public float ageYears;
        public int builtEra;
        public bool endOfLifeWarned;
        // HGW-357: regolith burial (cosmic-ray shielding). Older saves default to false / 0.
        public bool regolithBuried;
        public bool burialOrdered;
        public float burialHoursDone;
        // HGW-358: buildable camp paths (old saves read false / 0).
        public bool campPath;
        public bool campPathOrdered;
        public float campPathHoursDone;
        public int campPathOrder;
        public int printTier;
        public bool bermBuilt;
        public bool pileOrdered;
    }

    [Serializable]
    public class MainGameSiteSave
    {
        public int tile;
        public int id;
        public int weeksDone;
        public int weeksTotal;
        public int order;
        /// <summary>PK item 37: work hours put in. Absent (0) in older saves = weeksDone x 56.</summary>
        public float workHours;
        /// <summary>Part C: crew-hours the job needs. Absent (0) in older saves = worked out from the building.</summary>
        public float crewHoursTotal;
        /// <summary>HGW-233: pad deploys a Ship Cargo prefab (1 builder). Absent (false) in older saves.</summary>
        public bool shipCargoDrop;
    }

    [Serializable]
    public class MainGameColonistSave
    {
        public int id;
        /// <summary>Camp sector this colonist is at, or -2 while travelling (derived from the rosters; recomputed on sync).</summary>
        public int currentLocation = -1;
        public string name = "";
        public int traits;
        public int morale;
        public int fatigue;
        public int skill;
        public int experience;
        /// <summary>Per-colonist Upgrade Points (item 19). Older saves have 0 here; their old shared pool became the colony building pool.</summary>
        public int upgradePoints;
        public int lastWorkedTile = -1;
        public int state;
        public int jobTile = -1;
        public int idleSinceWeek;
        public int restWeeksLeft;
        public int sickWeeksLeft;
        public bool hungry;
        public bool thirsty;
        public bool missedRest;
        public bool commonsDayOff;
        public bool hadDayOff;
        public int hungryDaysThisWeek;
        public int pendingMorale;
        public int endurance;
        public int temperament;
        public int sociability;
        public int resilience;
        public int curiosity;
        /// <summary>Gaps pass: age in years (0 in older saves = the default landing age).</summary>
        public int age;
        public float ageYears;
        public int generation;
        public bool bornOnMars;
        /// <summary>HGW-39/41: real seconds this builder still has to walk to their pad. Absent (0) in older saves = already on site.</summary>
        public float walkSecondsLeft;
        /// <summary>Brian 2026-12-20: role-learning XP for a role outside their specialty (1 XP per work hour covering it; 300 XP = learns it).</summary>
        public float roleXpBuilder, roleXpEngineer, roleXpSurveyor, roleXpScientist, roleXpGrower, roleXpHauler;
    }

    /// <summary>PR B (Item 74): an undirected Mars Rail / Maglev link between two founded camps.</summary>
    [Serializable]
    public class MainGameRailLinkSave
    {
        public int campA;
        public int campB;
    }

    /// <summary>PR B (Item 74 / M79): an in-transit inter-camp supply convoy.</summary>
    /// <summary>Fix #8: one colonist in transit from Home Base to an outpost (continuous real-time days).</summary>
    [Serializable]
    public class MainGameCrewTransferSave
    {
        public int toCamp;
        public int role;
        public int vehicle;
        public bool byRail;
        /// <summary>Fuel-free emergency electric flatbed crew trip (2026-12-20). Older saves load false.</summary>
        public bool emergency;
        public MainGameColonistSave colonist;
        public float travelDays;
        public float daysLeft;
    }

    [Serializable]
    public class MainGameSupplyConvoySave
    {
        public int fromCamp;
        public int toCamp;
        public int kind;
        public int amount;
        public int secondaryAmount;
        public int vehicle;
        public bool byRail;
        public bool emergency;
        public int shiftsLeft;
        public int totalShifts;
        /// <summary>Continuous real time (Brian 2026-12-19): travel time and time left in game days (fractions allowed).
        /// daysTimed is false in saves written before this change; those convoys migrate from the old shift counts.</summary>
        public bool daysTimed;
        public float travelDays;
        public float daysLeft;
    }

    [Serializable]
    public class MainGameImpendingHazardSave
    {
        public int kind;
        public int shiftsLeft;
        public string source = "";
    }

    [Serializable]
    public class MainGameStrainSave
    {
        public int key;
        public int strain;
        public int quiet;
    }

    [Serializable]
    public class MainGameIntPair
    {
        public int key;
        public int value;
    }

    [Serializable]
    public class MainGameStringIntPair
    {
        public string key = "";
        public int value;
    }

    /// <summary>The simulated colony: stocks, crew, board, sites, research, story flags, upgrade points.</summary>
    [Serializable]
    public class MainGameColonySnapshot
    {
        // Repair sign-off: written by new saves; false in old slots (their broken/scrammed buildings load as approved).
        public bool repairSignoffSaved;
        // Outpost Command Center: built on this outpost camp (per-camp snapshot). False in old slots: landing pad.
        public bool outpostCommandCenterBuilt;
        /// <summary>Part C (2026-12-11): tile repairs are stored in crew-hours (older saves stored weeks).</summary>
        public bool repairsInCrewHours;
        /// <summary>Part C: research lab-hours toward the next point.</summary>
        public float researchLabHours;
        // Core
        public int week;
        public int oxygen;
        public int iceStock;
        public int satisfaction;
        public int faith;
        public bool contractCancelled;
        public string contractMessage = "";
        public int mainGameStep;
        public int stepMarked;
        public bool secondIceObjectiveFound;
        public bool waterReserveSurveyCardOffered; // Brian 2026-12-24; old saves read false
        public bool dustStormActive;
        public int energy;
        /// <summary>Starship battery charge (2026-12-09). -1 = a save from before the battery: load with a full charge.</summary>
        public int shipBattery = -1;
        /// <summary>kW grid (2026-12-16): charge in kWh; -1 in older saves (scaled from shipBattery).</summary>
        public float shipBatteryKwh = -1f;
        public bool shipBatteryLowWarned;
        public bool shipBatteryEmptyNoted;
        /// <summary>Step 4 storm-power warning: end-of-week checks left before the contract is cancelled (-1 = no warning). Brian t294u.</summary>
        public int stormPowerGraceLeft = -1;
        /// <summary>PK t603u Earth Dependence contract deadline week (-1 = not set; older saves get it set on load in the chapter).</summary>
        public int dependenceDeadlineWeek = -1;
        /// <summary>PK t603u: end-of-week checks of grace left after CONTRACT AT RISK (-1 = no warning).</summary>
        public int dependenceGraceLeft = -1;
        public bool dependenceTermMet;
        /// <summary>PK item 48 FMV comms briefings: false on older saves (moments already passed are marked seen on load, silently).</summary>
        public bool fmvBriefingsSaved;
        /// <summary>PK item 48: briefing ids this save has already played (once per save).</summary>
        public List<string> fmvBriefingsPlayed = new List<string>();
        /// <summary>PK Phase 2 supply drops (Brian t638u). False on older saves: they load with the starting hold and the next drop one interval out.</summary>
        public bool supplyDropsSaved;
        public int nextSupplyDropWeek;
        public int lastSupplyDropWeek = -1;
        public int supplyDropsLanded;
        public int[] earthCargo;
        public int[] lastDropCargo;
        /// <summary>PK item 49 landed cargo pod. False on older saves: they load with no pod on the ground and a Balanced next manifest.</summary>
        public bool supplyPodSaved;
        public bool supplyPodActive;
        public bool supplyPodHasSpot;
        public float supplyPodX, supplyPodY, supplyPodZ;
        public float supplyPodWalkSeconds;
        public int supplyPodCratesTotal;
        public bool supplyPodSalvageOrdered;
        public int supplyPodFocus;
        public int supplyManifestFocus;
        public List<MainGameSupplyCrate> supplyPodCrates = new List<MainGameSupplyCrate>();
        /// <summary>PK item 49: spare prefabs Earth dropped (building id, count), on top of the Starship's starting stock.</summary>
        public List<MainGameIntPair> spareShipCargo = new List<MainGameIntPair>();
        public int shuttleLandWeek = -1;
        public bool shuttleLanded;
        public int stormLandWeek = -1;
        public List<int> unlocked = new();
        public List<int> knownResources = new();
        public List<MainGameIntPair> stocks = new();
        public bool materialsMinePending;

        // Board
        public List<MainGameTileSave> tiles = new();
        public List<MainGameSiteSave> sites = new();
        public List<int> firstIceTiles = new();
        public List<int> secondIceTiles = new();

        // Crew and needs
        public List<MainGameColonistSave> roster = new();
        public int rations;
        public int reservedRations;
        public int wasteBacklog;
        public int water;
        public int iceToWaterLastWeek;
        public int waterMadeLastWeek;
        public int crewRequestTrait;
        public int crewRequestArriveWeek = -1;
        public string crewRequestName = "";
        public int extraCrewTotal;
        public List<MainGameIntPair> extraCrewByType = new();
        public int wasteWeeksOver;
        /// <summary>PK item 44: rest, sick, scram and waste countdowns are in days (real-time clock). Older saves count weeks.</summary>
        public bool countdownsInDays;
        public int commonsFaithGain;
        public int siteOrderCounter;
        public int shuttleArrivals;
        public bool surveyReserved;

        // Upgrades (item 13). Item 19: this is now the colony BUILDING pool; colonists keep their own points (MainGameColonistSave.upgradePoints).
        public int upgradePoints;
        public int deepCoreUpgradeTier;
        public List<string> pendingUpgradeJunctures = new();
        public List<string> offeredUpgradeJunctures = new();
        public List<MainGameStringIntPair> upgradePointAwards = new();
        // HGW-178: last round's approval vote and satisfaction (missing in older saves = no previous round).
        public string roundVoteJuncture = "";
        public bool roundHasPrev;
        public int roundPrevSatisfaction;
        public int roundPrevApproval;
        public bool roundHasLast;
        public int roundLastSatisfaction;
        public int roundLastApproval;

        // Terraforming
        public bool terraformChapterActive;
        public int terraformMilestone;
        public float planetAtmosphere;
        public float planetTemperature;
        public float planetWater;
        public bool hasOutdoorPlants;
        public int iceHarvestedThisWeek;
        public int airProducedThisWeek;
        public string lastTerraformNote = "";

        // Planet map and outpost camps (PK item 18 phase 1). planetSaved is false in older saves.
        public bool planetSaved;
        public float planetOxygen;
        public List<MainGamePlanetSectorSave> planetSectors = new();
        // Playable outposts: which camp is in view, and whether it was just founded (flavor not applied yet).
        public int activeCamp;
        public bool freshCampPending;
        // PK 26 Mobility + PR B (Item 74) Transport: vehicles, rail links, and supply convoys.
        public bool mobilitySaved;
        public bool transportSaved;
        public bool hasFlatbed;
        public bool hasRover;
        public bool hasHopper;
        public int fuelMethaneBurned;
        public int fuelOxygenBurned;
        public List<MainGameRailLinkSave> railLinks = new();
        public List<MainGameSupplyConvoySave> activeConvoys = new();
        // Fix #8 (Brian 2026-12-19): colonists travelling from Home Base to an outpost by role request. Empty in older saves.
        public List<MainGameCrewTransferSave> crewTransfers = new();
        // M74–M77 Light Explore. exploreSaved is false in older saves.
        public bool exploreSaved;
        public int reconShiftsLeft;
        public bool reconWillSummary;
        public List<int> surveyAnomalyDone = new();
        public int pendingExploreKind;
        public int pendingExploreClusterKey;
        public string pendingExploreSpeaker = "";
        public string pendingExploreRole = "";
        public string pendingExploreSpeech = "";
        public string pendingExploreOptionA = "";
        public string pendingExploreOptionB = "";
        // 4X eXpand slice (M80 sector surveys, M81 immigration shuttle). expandSliceSaved is false in older saves.
        public bool expandSliceSaved;
        public int sectorSurveyedMask;
        public bool immigrationShuttleResolved;
        public bool immigrationShuttleHeld;
        // 4X eXploit slice (M83 processing selector). exploitSliceSaved is false in older saves.
        public bool exploitSliceSaved;
        public int processingMode;
        public int processingPendingMode = -1;
        public float processingRetargetHoursLeft;
        public string processingTradeoffLine = "";
        // 4X eXploit slice 2 (M86/M87): default 0 in older saves.
        public int corporateOrdersLogged;
        public int corporatePowerCores;
        public int corporateRelayNodes;
        public float waterPumpStallCooldownHours;
        // 4X eXterminate slice (M88-M92): exterminateSliceSaved is false in older saves (clean defaults).
        public bool exterminateSliceSaved;
        public float powerComplaintCooldownHours;
        public float envComplaintCooldownHours;
        public bool envComplaintPreferCold;
        public float roundEventHoursLeft;
        public int lastRoundEventId;
        public int activeRoundEventId;
        public float petitionHoursLeft;
        public int lastPetitionId;
        public int activePetitionId;
        public string activePetitionerName = "";
        public int petitionLoyaltyShift;
        public int rivalWarnedMask;
        public int activeRivalContestSector = -1;
        public List<float> rivalClaimProgress = new();
        // Card hazards (PK Card disasters). hazardsSaved is false in older saves.
        public bool hazardsSaved;
        public int hazardPauseShifts;
        public List<MainGameImpendingHazardSave> impendingHazards = new();
        public int roverRepairShifts;
        public int hopperRepairShifts;
        public List<MainGameIntPair> hazardCounts = new();
        // Stacking risk (t22s1): per-camp category strain and shared per-route trip strain. Absent in older saves: zero strain.
        public List<MainGameStrainSave> hazardStrain = new();
        public List<MainGameStrainSave> tripStrain = new();
        // Item 18 phases 2–7: planetary projects, biology, 12-year calendar, flood and the win. worksSaved is false in older saves.
        public bool worksSaved;
        public int year;
        public float yearFraction;
        public int skipsTaken;
        public float plantCover;
        public float polarCo2Left;
        public float frozenWaterReserve;
        public float planetMaterialsMined;
        public float soilCleaned;
        public bool livingPlanetWon;
        public bool livingPlanetCelebrated;
        public bool floodWarned;
        public bool flooded;
        public string lastSkipNote = "";
        public List<int> projectsBuilt = new();
        public List<MainGameIntPair> worksJobs = new();
        public List<MainGameIntPair> worksJobsHundredths = new();
        public List<MainGameStringIntPair> junctureYears = new();
        // Gaps pass (t682u): ladder version (2 = 25 goals with population), pacing, population, Ledger run id.
        public int ladderVersion;
        public string terraformGoalKey = "";
        public int shiftsSinceGoal;
        public bool populationSaved;
        public int nextShipWeek = -1;
        public float nextShipDays = -1f;
        public int settlersLanded;
        public int bornOnMars;
        public int retirements;
        public int nameCounter;
        public string lastPopulationNote = "";
        public string ledgerRunId = "";
        public List<string> ledgerAwarded = new();
        public int ledgerCrewCapBonus;

        // HGW-341: Mars eras, centuries-scale planetary population, Earth drop phase-out, Charter Laws & Institutions.
        public bool civSaved;
        public int currentEra;
        public long planetaryPopulation;
        public bool earthDropsPhasedOut;
        public int earthDropsPhasedOutYear = -1;
        public int lawGovernance;
        public int lawPopulation;
        public int lawEcology;
        public int lawCulture;
        public int institutionsMask;
        // HGW-340: highest announced atmosphere suit stage (0 = EVA, 1 = Breather Mask, 2 = Shirtsleeve). Older saves default to 0.
        public int suitStageAnnounced;
        public string lastCivilizationNote = "";
        // HGW-343: era deadline warning/missed alert masks (bit = target Age). Older saves default to 0.
        public int eraDeadlineWarnMask;
        public int eraDeadlineMissedMask;
        // HGW-409: critical path missions. Older saves have missionsSaved false.
        public bool missionsSaved;
        public List<int> missionDeadlineOverride = new();
        public List<int> missionWarnMask = new();
        public List<MainGameSideMissionSave> sideMissions = new();
        public float sideMissionQuietDays;
        public MainGameCardFlowSave cardFlow = new();
        // HGW-409 stage 4: realistic planet model. version 0 in older saves, which are migrated.
        public MainGameRealisticPlanetSave realisticPlanet = new();

        // Research
        public List<int> researchUnlocked = new();
        public int researchActive;
        public int researchWeeksRemaining;
        public int researchCuriosityProgress;

        // PK item 32 (a): first ship Hydroponics Rack. Defaults (0) mean ReadyToFit, so old slots stay compatible.
        public int hydroRackState;
        public int hydroRackWeeksDone;
        public int hydroRackWeeksTotal;
        // PK item 32 (a2): rack level and the second rack. Defaults (0) read as Mk I and a second kit ready to fit.
        public int hydroRackLevel;
        public bool hydroRackUpgrading;
        public int hydroRack2State;
        public int hydroRack2WeeksDone;
        public int hydroRack2WeeksTotal;
        public int hydroRack2Level;
        public bool hydroRack2Upgrading;
        // PK item 32 (a3): the rack stalled for water last shift. Old slots read false.
        public bool hydroRackNoWater;
        public bool hydroRack2NoWater;
        // PK item 32 (b) reactor tiers. Old slots read false: the colony is given the Kilopower and Power Cable cards
        // on load unless a Kilopower is already on the map.
        public bool reactorTiersSeen;
        public bool kilopowerDeployed;
        // PK item 30 (d), Brian t84u: Crew Quarters bays in the Starship (4 slots). Old slots read null = all four still packed.
        public int[] crewQuartersState;
        public int[] crewQuartersWeeksDone;
        public int[] crewQuartersWeeksTotal;
        // PK item 33 (Connect Power, Brian t108u/t109u): the cable crew's line in progress. Old slots read false = no job.
        public bool cableJobActive;
        public int cableJobTarget = -1;
        public int[] cableJobRoute;
        public int cableJobLaid;
        /// <summary>Work seconds into the cable job (t461u). -1 in older slots, which then resume from the laid tiles.</summary>
        public float cableJobElapsed = -1f;
        // PK item 46 (player power routing): buildings switched off or not at Normal priority, and the cable runs
        // (tiles, -1 between runs). Old slots read empty = everything on, Normal priority, no recorded runs.
        public int[] powerSetTiles = new int[0];
        public int[] powerSetIds = new int[0];
        public int[] powerSetOff = new int[0];
        public int[] powerSetPriority = new int[0];
        public int[] cableRunTiles = new int[0];
        // HGW-180: buildings the player disconnected, as (building tile, building id, linked tile) triples. Old slots read empty.
        public int[] powerUnplugged = new int[0];
        // Prologue power cords on the ship (Brian t737u). -1 in old slots = the full starting stock.
        public int shipCordsLeft = -1;
        // Ship cord tiles paid for the cable job in progress (for refunds). Old slots read 0.
        public int cableJobShipCords = 0;
        // Frostpunk-style decision windows & scientific discovery queue (per-site, real-time deadlines). Old slots read empty.
        public List<MainGameDecisionWindowEntry> decisionWindows = new();
        public List<MainGameDecisionCooldownSave> decisionCooldowns = new();
        // Outbreak Protocol treatment / cooldown per camp. Old slots read empty.
        public List<MainGameOutbreakSave> outbreakProtocol = new();
        // HGW-414: Wandering-Monster Encounter Director pacing state. Old slots default to clean 0/false.
        public float wanderingMonsterPeaceHours;
        public bool wanderingEncounterUsedThisLeg;
        public int wanderingEncountersThisAge;
        // HGW-342: per founded camp outpost crisis schedule & perimeter defenses. Old slots read empty = clean defaults.
        public List<MainGameOutpostCrisisSave> outpostCrises = new();
        // HGW-387: per-site, per-Age problems keyed by (siteIndex, age). Old slots read empty; records are created on the next tick.
        public List<MainGameSiteAgeProblemSave> siteAgeProblems = new();
        // HGW-398: 3D Mars globe "?" resource anomalies & active Geoscape scan. Old slots read empty; generated cleanly on load.
        public List<MainGameGlobeAnomalySave> globeAnomalies = new();
        public string activeGlobeScanId = "";
        // HGW-342: which founded camp the active round event / petition belongs to (-1 = legacy: the camp in view).
        public int activeRoundEventSite = -1;
        public int activePetitionSite = -1;
        public int roundEventRotation;
        public int petitionRotation;
        // HGW-337: rival introduction + late-era Martian Autonomy rebellion. Null in older saves = clean defaults.
        public MainGameRivalArcSave rivalArc;
        // HGW-344: branching multi-era storylines + persistent Martian Chronicle. Null in older saves = clean defaults.
        public MainGameChronicleSave chronicle;
        // HGW-338: bitmask of milestone FMV situation cards already shown. 0 in older saves = auto-seeded on restore.
        public int seenCutsceneFlags;
        // HGW-357: cosmic-ray exposure dose and burial complaint clock. 0 in older saves.
        public float cosmicDoseDays;
        public float burialExposedDays;
        public float burialComplaintDelayDays;
        public int burialComplaints;
        public int cosmicSickTotal;
        public bool cosmicPopupPending;
        public float cosmicPopupCooldownDays;
        public string cosmicPopupVictimName = "";
        // HGW-412: intuitive four-beat Prologue onboarding completion & spoken comms bitmasks. 0 in older saves = auto-seeded on restore.
        public int prologueGuideBeatsDone;
        public int prologueGuideSpoken;
        // HGW-424: Crew Deployment & Prevention Gamification. Old slots default to empty/0 cleanly.
        public List<MainGameCrewDeploymentSave> crewDeployments = new();
        public int totalDeploymentsCompleted;
        public int totalDeploymentsSucceeded;
        public List<MainGameCampStreakSave> campStreaks = new();
        public List<MainGameCommendationSave> crewCommendations = new();
        public int counterMissionsCompletedCount;
        public int unlockedDoctrinesMask;
        public int unlockedAchievementsMask;
        // HGW-425: standing QRF (Quick Reaction Force) emergency-response teams. Old slots default to empty.
        public List<MainGameQrfTeamSave> qrfTeams = new();
        public bool qrfFirstTeamFormed;
        // HGW-431: Local 3D-Printing Workshop & Foundry + QRF Corps of Engineers.
        public int workshopState;
        public int workshopHoursDone;
        public int workshopHoursTotal;
        public float foundryBurnInDone;
        public bool foundryCarbonUpgrading;
        public float foundryCarbonUpgradeDone;
        public bool foundryCarbonUpgraded;
        public int printOrderSeq;
        public List<MainGamePrintOrderSave> printOrders = new();
        public int qrfCivilJobSeq;
        public List<MainGameQrfCivilJobSave> qrfCivilJobs = new();
    }

    /// <summary>One world building, so the map shows what the colony owns after a load.</summary>
    [Serializable]
    public class MainGameWorldBuildingSave
    {
        public string definition = "";
        public float x;
        public float y;
        public float z;
        public float rotationY;
        public bool finished;
        public int localWeeks;
    }

    // Full save and load, phase 2 (PK item 16): the world around the colony.

    [Serializable]
    public class MainGameCellSave
    {
        public int x;
        public int y;
    }

    /// <summary>One resource pad: how much is left and whether the fog has lifted off it.</summary>
    [Serializable]
    public class MainGameDepositSave
    {
        public string supply = "";
        public float x;
        public float y;
        public float z;
        public int amount;
        public bool hasHidden;
        public bool discovered;
    }

    /// <summary>One sector node (deposit, feature, nexus) and its "?" state.</summary>
    [Serializable]
    public class MainGameNodeSave
    {
        public int sector;
        public int node;
        public int type;
        public float x;
        public float z;
        public bool explored;
        public bool discovered;
        public bool hasVisual;
        public bool visualActive;
    }

    [Serializable]
    public class MainGameSectorSave
    {
        public int sector;
        public bool locked;
        public bool explored;
        public bool discovered;
    }

    /// <summary>A Survey Team search that was still walking its path when the game saved.</summary>
    [Serializable]
    public class MainGameSurveySave
    {
        public bool searching;
        public List<MainGameCellSave> path = new();
        public float daysRequired;
        public float dayAccum;
        public int revealedThrough = -1;
        public int tileBudget;
    }

    [Serializable]
    public class MainGameWorldSnapshot
    {
        public List<MainGameDepositSave> deposits = new();
        public List<MainGameNodeSave> nodes = new();
        public List<MainGameSectorSave> sectors = new();
        /// <summary>Ground points of deposit "?" marks a survey already cleared.</summary>
        public List<MainGameDepositSave> clearedMarks = new();
        public List<string> discoveredTypes = new();
        public List<int> discoveredFeatures = new();
        public MainGameSurveySave survey = new();
    }

    /// <summary>Everything one slot needs to put the player back where they were.</summary>
    [Serializable]
    public class MainGameGameSnapshot
    {
        public int schemaVersion = 3;
        public MainGameColonySnapshot colony = new();
        public List<MainGameWorldBuildingSave> buildings = new();
        public int playsLeft = MainGamePlayBudget.Max;
        public float weekAccum;
        public bool openingBriefingShown = true;
        public bool prologueVictoryCelebrated;
        public bool hasLandingCell;
        public int landingCellX;
        public int landingCellY;
        // Phase 2. A save with seed 0 (schema 2) loads on whatever deposit layout the scene has.
        public int depositSeed;
        public MainGameWorldSnapshot world = new();
    }
}
