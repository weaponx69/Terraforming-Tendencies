using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Full save and load, phase 1 (PK item 16, approved Brian t659u). Capture and restore the simulated colony.
    /// Transient things are not saved: alerts and complaints already shown, notes, mine-source delegates (rebuilt
    /// when mines finish), site wait reasons.
    /// </summary>
    public sealed partial class MainGameColony
    {
        readonly HashSet<int> surveyTrailTiles = new();

        /// <summary>Tiles a Survey Team has walked (phase 2 of PK item 16), so a load can repaint trails and clear "?" marks.</summary>
        public IReadOnlyCollection<int> SurveyTrailTiles => surveyTrailTiles;

        /// <summary>After a load: put the terraform meters back into Supplies and the outdoor plants back on the map.</summary>
        public void RestoreTerraformWorld()
        {
            SyncClimateToSupplies();
            if (HasOutdoorPlants) TrySpawnOutdoorPlants();
            UpdatePlanetLook();
        }

        public void NoteSurveyTrail(IReadOnlyList<int> tiles)
        {
            if (tiles == null) return;
            for (int i = 0; i < tiles.Count; i++)
                if (tiles[i] >= 0) surveyTrailTiles.Add(tiles[i]);
        }

        /// <param name="cellOf">Board index to hex cell, so a load can map tiles even if the board order differs.</param>
        public MainGameColonySnapshot CaptureSnapshot(Func<int, Vector2Int?> cellOf)
        {
            var s = new MainGameColonySnapshot
            {
                week = Week,
                oxygen = Oxygen,
                iceStock = IceStock,
                satisfaction = Satisfaction,
                faith = Faith,
                contractCancelled = ContractCancelled,
                contractMessage = ContractMessage ?? "",
                mainGameStep = MainGameStep,
                stepMarked = stepMarked,
                secondIceObjectiveFound = SecondIceObjectiveFound,
                waterReserveSurveyCardOffered = WaterReserveSurveyCardOffered,
                dustStormActive = DustStormActive,
                energy = Energy,
                shuttleLandWeek = ShuttleLandWeek,
                shuttleLanded = ShuttleLanded,
                stormLandWeek = StormLandWeek,
                materialsMinePending = materialsMinePending,

                rations = Rations,
                reservedRations = ReservedRations,
                wasteBacklog = WasteBacklog,
                water = Water,
                iceToWaterLastWeek = IceToWaterLastWeek,
                waterMadeLastWeek = WaterMadeLastWeek,
                crewRequestTrait = (int)crewRequestTrait,
                crewRequestArriveWeek = crewRequestArriveWeek,
                crewRequestName = crewRequestName ?? "",
                extraCrewTotal = extraCrewTotal,
                wasteWeeksOver = wasteWeeksOver,
                countdownsInDays = RealtimeClock,
                repairSignoffSaved = true, // repair sign-off
                outpostCommandCenterBuilt = OutpostCommandCenterBuilt,
                commonsFaithGain = commonsFaithGain,
                siteOrderCounter = siteOrderCounter,
                shuttleArrivals = shuttleArrivals,
                surveyReserved = surveyReserved,

                upgradePoints = UpgradePoints,
                deepCoreUpgradeTier = DeepCoreUpgradeTier,

                terraformChapterActive = TerraformChapterActive,
                terraformMilestone = TerraformMilestone,
                planetAtmosphere = PlanetAtmosphere,
                planetTemperature = PlanetTemperature,
                planetWater = PlanetWater,
                hasOutdoorPlants = HasOutdoorPlants,
                iceHarvestedThisWeek = IceHarvestedThisWeek,
                airProducedThisWeek = AirProducedThisWeek,
                lastTerraformNote = LastTerraformNote ?? ""
            };

            CapturePlanet(s);
            CaptureHazards(s);
            CaptureExplore(s);
            CaptureExpandSlice(s);
            CaptureExploitSlice(s);
            CaptureExploitBuildings(s);
            CaptureExterminateSlice(s);
            CaptureDecisionWindows(s);
            CaptureOutpostCrises(s);
            CaptureSiteAgeProblems(s); // HGW-387
            CaptureGlobeAnomalies(s); // HGW-398
            CaptureCrewDeployments(s); // HGW-424
            CapturePreventionGamification(s); // HGW-424
            CaptureQrfTeams(s); // HGW-425
            CaptureFabricationInto(s); // HGW-431
            CaptureQrfCivilWorkInto(s); // HGW-431
            CaptureRivalArc(s); // HGW-337
            CaptureChronicle(s); // HGW-344
            CaptureMilestoneCutscenes(s); // HGW-338
            CapturePrologueGuide(s); // HGW-412
            foreach (var id in Unlocked) s.unlocked.Add((int)id);
            foreach (var id in KnownResources) s.knownResources.Add((int)id);
            foreach (var kv in stocks) s.stocks.Add(new MainGameIntPair { key = (int)kv.Key, value = kv.Value });
            foreach (var kv in extraCrewByType) s.extraCrewByType.Add(new MainGameIntPair { key = (int)kv.Key, value = kv.Value });
            s.pendingUpgradeJunctures.AddRange(pendingUpgradeJunctures);
            s.offeredUpgradeJunctures.AddRange(offeredUpgradeJunctures);
            foreach (var kv in upgradePointAwards) s.upgradePointAwards.Add(new MainGameStringIntPair { key = kv.Key, value = kv.Value });

            foreach (var t in Board.Tiles)
            {
                var cell = cellOf?.Invoke(t.Index);
                s.tiles.Add(new MainGameTileSave
                {
                    index = t.Index,
                    hasCell = cell.HasValue,
                    cellX = cell.HasValue ? cell.Value.x : 0,
                    cellY = cell.HasValue ? cell.Value.y : 0,
                    feature = (int)t.Feature,
                    depositLeft = t.DepositLeft,
                    revealed = t.Revealed,
                    lit = t.Lit,
                    building = (int)t.Building,
                    broken = t.Broken,
                    upgradeTier = t.UpgradeTier,
                    repairLeft = t.RepairLeft,
                    brokenBy = t.BrokenBy,
                    trail = surveyTrailTiles.Contains(t.Index),
                    scramLeft = t.ScramLeft,
                    scrammedThisStorm = t.ScrammedThisStorm,
                    piled = t.Piled,
                    repairApproved = t.RepairApproved,
                    bypassed = t.Bypassed,
                    breakdownDecided = t.BreakdownDecided,
                    ageYears = t.AgeYears,
                    builtEra = t.BuiltEra,
                    endOfLifeWarned = t.EndOfLifeWarned,
                    regolithBuried = t.RegolithBuried,
                    burialOrdered = t.BurialOrdered,
                    burialHoursDone = t.BurialHoursDone,
                    campPath = t.CampPath,
                    campPathOrdered = t.CampPathOrdered,
                    campPathHoursDone = t.CampPathHoursDone,
                    campPathOrder = t.CampPathOrder,
                    printTier = t.PrintTier,
                    bermBuilt = t.BermBuilt,
                    pileOrdered = t.PileOrdered
                });
            }
            foreach (var site in Board.Sites)
            {
                s.sites.Add(new MainGameSiteSave
                {
                    tile = site.Tile,
                    id = (int)site.Id,
                    weeksDone = site.WeeksDone,
                    weeksTotal = site.WeeksTotal,
                    order = site.Order,
                    workHours = site.WorkHours,
                    crewHoursTotal = site.CrewHoursTotal,
                    shipCargoDrop = site.ShipCargoDrop
                });
            }
            s.firstIceTiles.AddRange(Board.FirstIceTiles);
            s.secondIceTiles.AddRange(Board.SecondIceTiles);

            foreach (var c in Roster)
            {
                s.roster.Add(new MainGameColonistSave
                {
                    id = c.Id,
                    name = c.Name ?? "",
                    traits = (int)c.Traits,
                    morale = c.Morale,
                    fatigue = c.Fatigue,
                    skill = c.Skill,
                    experience = c.Experience,
                    upgradePoints = c.UpgradePoints,
                    lastWorkedTile = c.LastWorkedTile,
                    state = (int)c.State,
                    jobTile = c.JobTile,
                    idleSinceWeek = c.IdleSinceWeek,
                    restWeeksLeft = c.RestWeeksLeft,
                    sickWeeksLeft = c.SickWeeksLeft,
                    hungry = c.Hungry,
                    thirsty = c.Thirsty,
                    missedRest = c.MissedRest,
                    commonsDayOff = c.CommonsDayOff,
                    hadDayOff = c.HadDayOff,
                    hungryDaysThisWeek = c.HungryDaysThisWeek,
                    pendingMorale = c.PendingMorale,
                    endurance = c.Endurance,
                    temperament = c.Temperament,
                    sociability = c.Sociability,
                    resilience = c.Resilience,
                    curiosity = c.Curiosity,
                    age = c.Age,
                    ageYears = c.AgeYears,
                    generation = Math.Max(1, c.Generation),
                    bornOnMars = c.BornOnMars,
                    walkSecondsLeft = c.WalkSecondsLeft,
                    roleXpBuilder = c.RoleXpBuilder, roleXpEngineer = c.RoleXpEngineer, roleXpSurveyor = c.RoleXpSurveyor,
                    roleXpScientist = c.RoleXpScientist, roleXpGrower = c.RoleXpGrower, roleXpHauler = c.RoleXpHauler
                });
            }

            if (Research != null)
                Research.CaptureInto(s);
            CaptureHydroInto(s);
            CaptureCrewQuartersInto(s);
            CaptureReactorsInto(s);
            CaptureConnectPowerInto(s);
            CaptureRoundVoteInto(s);
            CaptureRegolithBurial(s); // HGW-357
            CapturePrologueCargoInto(s);
            CaptureShipBattery(s);
            CaptureStormPower(s);
            CaptureDependenceContract(s);
            CaptureFmvBriefings(s);
            CaptureSupplyDrops(s);
            return s;
        }

        /// <summary>
        /// Overwrite this colony with a snapshot. <paramref name="tileFor"/> maps a saved tile to a board index on this
        /// board (it may add tiles); it returns -1 when the tile can't be placed. Safe to call twice.
        /// </summary>
        public void ApplySnapshot(MainGameColonySnapshot s, Func<MainGameTileSave, int> tileFor)
        {
            if (s == null) return;
            OutpostCommandCenterBuilt = s.outpostCommandCenterBuilt;
            var map = new Dictionary<int, int>();
            surveyTrailTiles.Clear();
            campPathOrderCounter = 0; // HGW-358
            foreach (var ts in s.tiles)
            {
                int index = tileFor != null ? tileFor(ts) : ts.index;
                if (index < 0) continue;
                while (Board.Tiles.Count <= index)
                    Board.Tiles.Add(new MainGameTile { Index = Board.Tiles.Count });
                var t = Board.At(index);
                t.Feature = (MainGameFeature)ts.feature;
                t.DepositLeft = ts.depositLeft;
                t.Revealed = ts.revealed;
                t.Lit = ts.lit;
                t.Building = (MainGameBuildingId)ts.building;
                t.Broken = ts.broken;
                t.UpgradeTier = ts.upgradeTier;
                // Breakdown decision events: a jury-rigged (bypassed) building is not broken but still keeps its repair crew-hours.
                t.RepairLeft = ts.broken || ts.bypassed ? ts.repairLeft : 0;
                t.BrokenBy = ts.broken ? ts.brokenBy : 0;
                t.ScramLeft = MainGameColony.IsReactor(t.Building) ? System.Math.Max(0, ts.scramLeft) : 0;
                t.ScrammedThisStorm = ts.scrammedThisStorm;
                t.Piled = ts.piled && t.Building != MainGameBuildingId.None;
                // Repair sign-off: old slots (saved before sign-off existed) keep their old auto-repair behaviour.
                t.RepairApproved = !s.repairSignoffSaved || ts.repairApproved;
                t.Bypassed = ts.bypassed && t.Building != MainGameBuildingId.None && !t.Broken;
                t.BreakdownDecided = ts.breakdownDecided;
                t.AgeYears = Math.Max(0f, ts.ageYears);
                t.BuiltEra = Math.Clamp(ts.builtEra, 0, (int)MarsEra.LivingWorld);
                t.EndOfLifeWarned = ts.endOfLifeWarned;
                t.RegolithBuried = ts.regolithBuried && t.Building != MainGameBuildingId.None;
                t.BurialOrdered = ts.burialOrdered && !t.RegolithBuried && t.Building != MainGameBuildingId.None;
                t.BurialHoursDone = t.BurialOrdered ? Math.Max(0f, ts.burialHoursDone) : 0f;
                t.CampPath = ts.campPath;
                t.CampPathOrdered = ts.campPathOrdered && !ts.campPath;
                t.CampPathHoursDone = t.CampPathOrdered ? Math.Max(0f, ts.campPathHoursDone) : (t.CampPath ? CampPathCrewHoursPerTile : 0f);
                t.CampPathOrder = ts.campPathOrder;
                t.PrintTier = ts.printTier;
                t.BermBuilt = ts.bermBuilt;
                t.PileOrdered = ts.pileOrdered;
                if (t.CampPathOrder > campPathOrderCounter) campPathOrderCounter = t.CampPathOrder;
                if (ts.trail) surveyTrailTiles.Add(index);
                map[ts.index] = index;
            }
            int Map(int oldIndex) => oldIndex >= 0 && map.TryGetValue(oldIndex, out int n) ? n : -1;

            Board.Sites.Clear();
            foreach (var ss in s.sites)
            {
                int tile = Map(ss.tile);
                if (tile < 0) continue;
                Board.Sites.Add(new MainGameSite
                {
                    Tile = tile,
                    Id = (MainGameBuildingId)ss.id,
                    WeeksDone = ss.weeksDone,
                    WeeksTotal = ss.weeksTotal,
                    Order = ss.order,
                    WorkHours = ss.workHours > 0f ? ss.workHours : ss.weeksDone * WorkHoursPerBuildWeek,
                    CrewHoursTotal = ss.crewHoursTotal,
                    // HGW-233: older saves have no flag; a Kilopower pad is always a Ship Cargo unit.
                    ShipCargoDrop = ss.shipCargoDrop || (MainGameBuildingId)ss.id == MainGameBuildingId.Kilopower
                });
            }
            Board.FirstIceTiles.Clear();
            foreach (int i in s.firstIceTiles) { int n = Map(i); if (n >= 0) Board.FirstIceTiles.Add(n); }
            Board.SecondIceTiles.Clear();
            foreach (int i in s.secondIceTiles) { int n = Map(i); if (n >= 0) Board.SecondIceTiles.Add(n); }

            Week = s.week;
            Oxygen = s.oxygen;
            IceStock = s.iceStock;
            Satisfaction = s.satisfaction;
            Faith = s.faith;
            ContractCancelled = s.contractCancelled;
            ContractMessage = s.contractMessage ?? "";
            MainGameStep = s.mainGameStep;
            stepMarked = s.stepMarked;
            SecondIceObjectiveFound = s.secondIceObjectiveFound;
            WaterReserveSurveyCardOffered = s.waterReserveSurveyCardOffered;
            DustStormActive = s.dustStormActive;
            Energy = s.energy;
            ShuttleLandWeek = s.shuttleLandWeek;
            ShuttleLanded = s.shuttleLanded;
            StormLandWeek = s.stormLandWeek;
            // PK 54 part 1: saves stuck in the permanent post-prologue storm (step 6+ with the prologue storm week kept)
            // recover on load: the prologue storm is over.
            if (MainGameStep >= 6 && StormLandWeek >= 0)
            {
                StormLandWeek = -1;
                DustStormActive = false;
            }
            ApplyShipBattery(s);
            ApplyStormPower(s);
            materialsMinePending = s.materialsMinePending;

            Unlocked.Clear();
            foreach (int id in s.unlocked) Unlocked.Add((MainGameBuildingId)id);
            // PK 26: the Regolith Processor and CO2 Collector moved behind research (no step-3 grant). See MigrateResearchTree.
            bool hadRegolithCard = Unlocked.Contains(MainGameBuildingId.RegolithProcessor);
            bool hadCo2Card = Unlocked.Contains(MainGameBuildingId.Co2Collector);
            KnownResources.Clear();
            foreach (int id in s.knownResources) KnownResources.Add((MainGameResourceId)id);
            foreach (var kv in s.stocks) stocks[(MainGameResourceId)kv.key] = kv.value;
            // PK 25 (b): Mars has no gas. Old Gas stock becomes Materials 1:1 and Gas is forgotten (no Gas Well card).
            if (!MainGameMarsResources.GasOnPlanet)
            {
                int oldGas = GetStock(MainGameResourceId.Gas);
                stocks[MainGameResourceId.Gas] = 0;
                AddStock(MainGameResourceId.Minerals, oldGas);
                KnownResources.Remove(MainGameResourceId.Gas);
            }

            Rations = s.rations;
            ReservedRations = s.reservedRations;
            WasteBacklog = s.wasteBacklog;
            Water = s.water;
            IceToWaterLastWeek = s.iceToWaterLastWeek;
            WaterMadeLastWeek = s.waterMadeLastWeek;
            crewRequestTrait = (ColonistTrait)s.crewRequestTrait;
            crewRequestArriveWeek = s.crewRequestArriveWeek;
            crewRequestName = s.crewRequestName ?? "";
            extraCrewTotal = s.extraCrewTotal;
            extraCrewByType.Clear();
            foreach (var kv in s.extraCrewByType) extraCrewByType[(ColonistTrait)kv.key] = kv.value;
            wasteWeeksOver = s.wasteWeeksOver;
            // PK item 44: countdowns saved in weeks (older saves) become days on the real-time clock, and back.
            if (s.countdownsInDays != RealtimeClock)
            {
                int Conv(int v) => v <= 0 ? v : (RealtimeClock ? v * DaysPerOldWeek : Math.Max(1, (v + DaysPerOldWeek - 1) / DaysPerOldWeek));
                wasteWeeksOver = Conv(wasteWeeksOver);
            }
            commonsFaithGain = s.commonsFaithGain;
            siteOrderCounter = s.siteOrderCounter;
            shuttleArrivals = s.shuttleArrivals;
            surveyReserved = s.surveyReserved;
            siteWaitReason.Clear();

            UpgradePoints = s.upgradePoints;
            DeepCoreUpgradeTier = s.deepCoreUpgradeTier;
            pendingUpgradeJunctures.Clear();
            pendingUpgradeJunctures.AddRange(s.pendingUpgradeJunctures);
            offeredUpgradeJunctures.Clear();
            foreach (string j in s.offeredUpgradeJunctures) offeredUpgradeJunctures.Add(j);
            upgradePointAwards.Clear();
            foreach (var kv in s.upgradePointAwards)
                if (!string.IsNullOrEmpty(kv.key)) upgradePointAwards[kv.key] = kv.value;

            TerraformChapterActive = s.terraformChapterActive;
            ApplyRoundVote(s);
            ApplyDependenceContract(s);
            ApplyFmvBriefings(s);
            ApplySupplyDrops(s);
            TerraformMilestone = s.terraformMilestone;
            PlanetAtmosphere = s.planetAtmosphere;
            PlanetTemperature = s.planetTemperature;
            PlanetWater = s.planetWater;
            HasOutdoorPlants = s.hasOutdoorPlants;
            IceHarvestedThisWeek = s.iceHarvestedThisWeek;
            AirProducedThisWeek = s.airProducedThisWeek;
            LastTerraformNote = s.lastTerraformNote ?? "";
            RestorePlanet(s);
            RestoreHazards(s);
            RestoreExplore(s);
            RestoreExpandSlice(s);
            RestoreExploitSlice(s);
            RestoreExploitBuildings(s);
            RestoreExterminateSlice(s);
            RestoreDecisionWindows(s);
            RestoreOutpostCrises(s);
            RestoreSiteAgeProblems(s); // HGW-387
            RestoreGlobeAnomalies(s); // HGW-398
            RestoreCrewDeployments(s); // HGW-424
            RestorePreventionGamification(s); // HGW-424
            RestoreQrfTeams(s); // HGW-425
            RestoreFabricationFrom(s); // HGW-431
            RestoreQrfCivilWorkFrom(s); // HGW-431
            RestoreRivalArc(s); // HGW-337
            RestoreChronicle(s); // HGW-344
            RestoreMilestoneCutscenes(s); // HGW-338
            RestorePrologueGuide(s); // HGW-412
            ApplyCampFloodAfterLoad(); // PK t606u: a flooded camp loads with its buildings offline; a drained one comes back

            Roster.Clear();
            foreach (var cs in s.roster)
            {
                var c = new MainGameColonist
                {
                    Id = cs.id,
                    Name = cs.name ?? "",
                    Traits = (ColonistTrait)cs.traits,
                    Morale = cs.morale,
                    Fatigue = cs.fatigue,
                    Skill = cs.skill,
                    Experience = cs.experience,
                    UpgradePoints = Math.Max(0, cs.upgradePoints),
                    LastWorkedTile = Map(cs.lastWorkedTile),
                    IdleSinceWeek = cs.idleSinceWeek,
                    RestWeeksLeft = cs.restWeeksLeft,
                    SickWeeksLeft = cs.sickWeeksLeft,
                    Hungry = cs.hungry,
                    Thirsty = cs.thirsty,
                    MissedRest = cs.missedRest,
                    CommonsDayOff = cs.commonsDayOff,
                    HadDayOff = cs.hadDayOff,
                    HungryDaysThisWeek = cs.hungryDaysThisWeek,
                    PendingMorale = cs.pendingMorale,
                    Endurance = cs.endurance,
                    Temperament = cs.temperament,
                    Sociability = cs.sociability,
                    Resilience = cs.resilience,
                    Curiosity = cs.curiosity,
                    Age = cs.age,
                    AgeYears = cs.ageYears > 0f ? cs.ageYears : cs.age,
                    Generation = cs.generation > 0 ? cs.generation : 1,
                    BornOnMars = cs.bornOnMars,
                    WalkSecondsLeft = Math.Max(0f, cs.walkSecondsLeft),
                    RoleXpBuilder = cs.roleXpBuilder, RoleXpEngineer = cs.roleXpEngineer, RoleXpSurveyor = cs.roleXpSurveyor,
                    RoleXpScientist = cs.roleXpScientist, RoleXpGrower = cs.roleXpGrower, RoleXpHauler = cs.roleXpHauler
                };
                c.RestoreStateFromSave((ColonistState)cs.state, Map(cs.jobTile));
                Roster.Add(c);
            }

            Research ??= new MainGameResearch();
            Research.RestoreFrom(s);
            WireResearchGate();
            MigrateResearchTree(hadRegolithCard, hadCo2Card);
            // HGW-409 stage 11: Solar Sails is retired. Stop it if it was under way, and keep aerosol research for saves that used it.
            if (Research.Active == MainGameResearchId.SolarSails) Research.Grant(MainGameResearchId.SolarSails);
            if (MainGameRealisticPlanetData.Enabled && (s.realisticPlanet == null || s.realisticPlanet.agePlan < MainGameRealisticPlanetData.AgePlan)
                && Built(MainGamePlanetProject.NanorodLoft) > 0)
                Research.Grant(MainGameResearchId.NanorodAerosols);
            // Brian 2026-12-08: the Atmosphere Processor unlocks when ice is found (step 1+). Saves made
            // under the old gate (after the finished aquifer) get the card on load.
            if (MainGameStep >= 1)
                Unlocked.Add(MainGameBuildingId.Oxygen);
            // PK item 67: saves made before the Waste Recycler get its card on load once Habitat Domes are unlocked.
            if (MainGameStep >= 3)
                Unlocked.Add(MainGameBuildingId.WasteRecycler);
            RestoreHydroFrom(s);
            RestoreCrewQuartersFrom(s);
            RestoreRegolithBurial(s); // HGW-357
            RestoreReactorsFrom(s);
            RestoreConnectPowerFrom(s, Map);
            RestorePrologueCargoFrom(s);
            if (s.countdownsInDays != RealtimeClock)
            {
                int Conv(int v) => v <= 0 ? v : (RealtimeClock ? v * DaysPerOldWeek : Math.Max(1, (v + DaysPerOldWeek - 1) / DaysPerOldWeek));
                foreach (var c in Roster) { c.RestWeeksLeft = Conv(c.RestWeeksLeft); c.SickWeeksLeft = Conv(c.SickWeeksLeft); }
                foreach (var t in Board.Tiles) t.ScramLeft = Conv(t.ScramLeft);
            }
            RestoreOutbreakProtocol(s);
            RestoreCriticalPathAndWandering(s);
            // Camp switches reload the scene: re-check every camp once the roster is restored, so a pending sickness
            // window is queued (and pops) right away instead of waiting for the next half-hour evaluation.
            EvaluateAllSiteEventTriggers();
        }
    }
}
