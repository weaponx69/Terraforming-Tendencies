using System;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Which kind of sector the loaded hex map is (PK item 18 phase 1, playable outposts). Set before a camp switch or a
    /// Continue reloads the scene, so deposit scatter for an outpost gets its flavor. The home camp is
    /// <see cref="MainGameSectorSpecialty.HomeCamp"/>, which leaves the prologue layout exactly as it was.
    /// </summary>
    public static class MainGameCampFlavor
    {
        public static MainGameSectorSpecialty Current = MainGameSectorSpecialty.HomeCamp;

        /// <summary>How many "?" deposits to keep near an outpost's camp.</summary>
        public static int NearCampTarget(int homeTarget) => Current switch
        {
            MainGameSectorSpecialty.MineralHighlands => homeTarget + 4,
            MainGameSectorSpecialty.LowlandBasin => homeTarget + 2,
            _ => homeTarget
        };

        public static int GuardCap(int homeCap) => Current == MainGameSectorSpecialty.HomeCamp ? homeCap : homeCap + 6;

        /// <summary>Extra deposit types: highlands are metal-rich, basins hold loose fill (PK 25 (b): no gas on Mars), poles mostly regolith.</summary>
        public static SectorNode.NodeType PickExtraType(int index, SectorNode.NodeType homeType) => Current switch
        {
            MainGameSectorSpecialty.MineralHighlands => index % 2 == 0 ? SectorNode.NodeType.Minerals : SectorNode.NodeType.Iron,
            MainGameSectorSpecialty.LowlandBasin => (index % 3) switch { 0 => MainGameMarsResources.RealType(SectorNode.NodeType.Gas), 1 => SectorNode.NodeType.Regolith, _ => SectorNode.NodeType.Minerals },
            MainGameSectorSpecialty.PolarIce => index % 2 == 0 ? SectorNode.NodeType.Regolith : SectorNode.NodeType.Minerals,
            _ => homeType
        };

        /// <summary>Extra ice pads laid on a newly founded outpost's map: poles are ice-rich, basins collect a little.</summary>
        public static int ExtraIcePads(MainGameSectorSpecialty s) => s switch
        {
            MainGameSectorSpecialty.PolarIce => 4,
            MainGameSectorSpecialty.LowlandBasin => 1,
            _ => 0
        };

        /// <summary>
        /// PK 26 ice pass: where near-surface water ice is real. The landing basin is the northern mid-latitude survival
        /// site (buried Arcadia/Utopia-style ice), the poles are caps, Hellas has rim glaciers and buried mid-latitude ice.
        /// Tharsis plains and the Equatorial Belt (about +/-30 deg) have no stable near-surface ice: no aquifers there.
        /// </summary>
        public static bool HasNearSurfaceIce(MainGameSectorSpecialty s) => s switch
        {
            MainGameSectorSpecialty.WarmEquator => false,
            MainGameSectorSpecialty.MineralHighlands => false,
            _ => true
        };

        /// <summary>True when the loaded camp map may hold ice pads at all.</summary>
        public static bool AllowsIce => HasNearSurfaceIce(Current);

        /// <summary>
        /// How many of a camp map's local geology cells may be Glacier / Water Deposit. Home and the poles keep the old
        /// budget; Hellas keeps two (rim glacier plus buried ice); dry sectors get none.
        /// </summary>
        public static int LocalIceFeatureBudget(MainGameSectorSpecialty s, int defaultBudget) => s switch
        {
            MainGameSectorSpecialty.WarmEquator => 0,
            MainGameSectorSpecialty.MineralHighlands => 0,
            MainGameSectorSpecialty.LowlandBasin => Math.Min(2, defaultBudget),
            _ => defaultBudget
        };

        public static MainGameSectorSpecialty FromSnapshot(MainGameGameSnapshot snap)
        {
            var c = snap?.colony;
            if (c == null || !c.planetSaved) return MainGameSectorSpecialty.HomeCamp;
            int i = c.activeCamp;
            if (i < 0 || i >= MainGamePlanetData.Sectors.Length) return MainGameSectorSpecialty.HomeCamp;
            return MainGamePlanetData.Sectors[i].Specialty;
        }
    }

    /// <summary>
    /// Playable outposts and camp switching (PK item 18 phase 1, Brian t678s2521). Each camp keeps a full game snapshot
    /// while the player is elsewhere; switching stores the camp in view and loads the other one on its own deposit seed.
    /// Planet meters and the planet map always travel with the camp in view.
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>Index of the sector whose hex map is loaded (0 = home).</summary>
        public int ActiveCampIndex { get; private set; }
        /// <summary>Last shift's line for the report card about camps not in view and outpost landing kits.</summary>
        public string LastCampReport { get; private set; } = "";
        /// <summary>Set on a newly founded outpost's first load; the controller lays its flavor (extra ice) once.</summary>
        public bool FreshCampPending { get; private set; }

        public MainGamePlanetSector ActiveCamp => planetSectors[ActiveCampIndex];

        public bool TakeFreshCampPending()
        {
            bool v = FreshCampPending;
            FreshCampPending = false;
            return v;
        }

        /// <summary>People at a camp: the roster for the camp in view, the stored crew for the others.</summary>
        public int CampCrewCount(int index) =>
            index == ActiveCampIndex ? Roster.Count : planetSectors[index].Crew.Count;

        public string WhyCannotSwitchTo(int index)
        {
            if (!TerraformChapterActive) return "Finish the prologue contract first.";
            if (index < 0 || index >= planetSectors.Count) return "No such sector.";
            var s = planetSectors[index];
            if (!s.Founded) return "Found a camp here first.";
            if (index == ActiveCampIndex) return "You are here.";
            if (s.Crew.Count == 0) return "Nobody is at that camp.";
            return "";
        }

        /// <summary>A deposit seed for a sector's hex map: fixed per sector, never 0, never the home seed.</summary>
        public static int SeedForSector(int homeSeed, int index)
        {
            unchecked
            {
                int s = (homeSeed * 31 + 0x5EC7) ^ ((index + 1) * (int)0x9E3779B1 >> 3);
                if (s == 0 || s == homeSeed) s = index + 1;
                return s;
            }
        }

        /// <summary>
        /// Store the camp in view (<paramref name="current"/> is its full snapshot) and build the snapshot to load for
        /// <paramref name="target"/>: its stored state, or a new outpost map for a camp never visited. The result
        /// carries the planet meters, the map and every other camp. Null with <paramref name="why"/> when refused.
        /// </summary>
        public MainGameGameSnapshot PrepareCampSwitch(int target, MainGameGameSnapshot current, out int seed, out string why)
        {
            seed = 0;
            why = WhyCannotSwitchTo(target);
            if (why.Length > 0) return null;
            if (current?.colony == null) { why = "The camp isn't ready yet."; return null; }

            // 1. Store the camp being left, with its numbers for the background simulation.
            var src = planetSectors[ActiveCampIndex];
            // Brian 2026-12-25: founded camps automatically switch to AUTO when the player leaves them.
            if (src.Founded && !src.AutoMode)
            {
                src.AutoMode = true; // HGW-342: trade routes stay a player decision
            }
            src.Seed = current.depositSeed != 0 ? current.depositSeed : src.Seed;
            src.Crew.Clear();
            src.Crew.AddRange(current.colony.roster);
            src.Rations = current.colony.rations;
            src.BgHeat = TerraformHeatThisWeek();
            src.BgAir = AirProducedThisWeek * MainGameData.TerraformAtmospherePerAir;
            src.BgIce = IceHarvestedThisWeek;
            src.BgMaterials = RegolithMaterialsThisWeek;
            src.BgRations = ForecastFoodYield();
            src.BgGhgCount = GhgFactoryCountHere;
            src.BgGhgPowered = GhgFactoryPoweredCountHere;
            src.BgGhgSites = GhgFactorySitesCountHere;
            src.Stalled = false;
            var stored = JsonUtility.FromJson<MainGameGameSnapshot>(JsonUtility.ToJson(current));
            stored.colony.planetSectors.Clear(); // the planet travels with the camp in view, not inside stored camps
            stored.colony.planetSaved = false;
            src.SnapshotJson = JsonUtility.ToJson(stored);

            // 2. The camp to load.
            var tgt = planetSectors[target];
            // Keep manual control on the camp the player is actively viewing (can still toggle AUTO manually).
            tgt.AutoMode = false;
            int homeSeed = planetSectors[0].Seed != 0 ? planetSectors[0].Seed : (current.depositSeed != 0 ? current.depositSeed : 1);
            if (tgt.Seed == 0) tgt.Seed = SeedForSector(homeSeed, target);
            seed = tgt.Seed;
            MainGameGameSnapshot next;
            bool fresh = string.IsNullOrEmpty(tgt.SnapshotJson);
            if (!fresh)
                next = JsonUtility.FromJson<MainGameGameSnapshot>(tgt.SnapshotJson);
            else
                next = NewOutpostSnapshot(current);
            tgt.SnapshotJson = "";

            // 3. Things that are shared or that changed while away.
            var c = next.colony;
            c.week = Week;
            c.roster.Clear();
            c.roster.AddRange(tgt.Crew);
            // Guarantee starter rations on the first visit to a fresh outpost so background weeks before
            // arrival never leave the crew starving below 40 Satisfaction during Steps 1-4 setup.
            c.rations = fresh ? Math.Max(tgt.Rations, MainGamePlanetData.OutpostStarterRations) : tgt.Rations;
            if (fresh) tgt.Rations = c.rations;
            c.terraformChapterActive = TerraformChapterActive;
            c.terraformMilestone = TerraformMilestone;
            c.planetAtmosphere = PlanetAtmosphere;
            c.planetTemperature = PlanetTemperature;
            c.planetWater = PlanetWater;
            c.hasOutdoorPlants = HasOutdoorPlants;
            c.lastTerraformNote = LastTerraformNote ?? "";
            c.faith = Faith;
            ShareAcrossCamps(current.colony, c);
            if (AgeEventsOn) c.petitionLoyaltyShift = petitionLoyaltyShift;
            ShareDecisionWindowsAcrossCamps(current.colony, c);
            ShareOutpostCrisesAcrossCamps(current.colony, c);
            ShareSiteAgeProblemsAcrossCamps(current.colony, c); // HGW-387
            ShareGlobeAnomaliesAcrossCamps(current.colony, c); // HGW-398
            ShareCrewDeploymentsAcrossCamps(current.colony, c); // HGW-424
            SharePreventionGamificationAcrossCamps(current.colony, c); // HGW-424
            ShareQrfTeamsAcrossCamps(current.colony, c); // HGW-425
            // Trade goods that arrived while away (item 18 phase 7).
            if (tgt.InboxMaterials > 0)
            {
                var pair = c.stocks.Find(x => x.key == (int)MainGameResourceId.Minerals);
                if (pair != null) pair.value += tgt.InboxMaterials;
                else c.stocks.Add(new MainGameIntPair { key = (int)MainGameResourceId.Minerals, value = tgt.InboxMaterials });
            }
            c.iceStock += tgt.InboxIce;
            tgt.InboxMaterials = 0;
            tgt.InboxIce = 0;
            next.playsLeft = current.playsLeft;
            next.weekAccum = current.weekAccum;
            next.openingBriefingShown = true;
            next.prologueVictoryCelebrated = true;

            int was = ActiveCampIndex;
            bool wasFresh = FreshCampPending;
            ActiveCampIndex = target;
            FreshCampPending = fresh;
            CapturePlanet(c);
            ActiveCampIndex = was;
            FreshCampPending = wasFresh;
            LastPlanetNote = $"Travelling to {tgt.Def.Name}.";
            return next;
        }

        /// <summary>
        /// Gaps pass (t682u): the colony building pool and finished research belong to the whole colony, not to the camp that earned
        /// them (item 19: each colonist's own points travel with that colonist instead). The building pool, finished research,
        /// Upgrade screens still waiting and the award bookkeeping go with you.
        /// A research project still running stays at its camp (its scientists are there); if the same research finished
        /// elsewhere meanwhile, that camp's project is dropped.
        /// </summary>
        static void ShareAcrossCamps(MainGameColonySnapshot from, MainGameColonySnapshot to)
        {
            if (from == null || to == null) return;
            to.upgradePoints = from.upgradePoints;
            to.deepCoreUpgradeTier = Math.Max(to.deepCoreUpgradeTier, from.deepCoreUpgradeTier);
            // Unlocks and known resources belong to the whole colony.
            foreach (int u in from.unlocked)
                if (!to.unlocked.Contains(u)) to.unlocked.Add(u);
            foreach (int kr in from.knownResources)
                if (!to.knownResources.Contains(kr)) to.knownResources.Add(kr);
            // Finished AND active research belong to the whole colony so switching camps never erases research progress.
            foreach (int r in from.researchUnlocked)
                if (!to.researchUnlocked.Contains(r)) to.researchUnlocked.Add(r);
            if (from.researchActive != 0 && !to.researchUnlocked.Contains(from.researchActive))
            {
                to.researchActive = from.researchActive;
                to.researchWeeksRemaining = from.researchWeeksRemaining;
                to.researchLabHours = from.researchLabHours;
                to.researchCuriosityProgress = from.researchCuriosityProgress;
            }
            else if (to.researchActive != 0 && to.researchUnlocked.Contains(to.researchActive))
            {
                to.researchActive = 0;
                to.researchWeeksRemaining = 0;
                to.researchLabHours = 0f;
                to.researchCuriosityProgress = 0;
            }
            foreach (string j in from.pendingUpgradeJunctures)
                if (!to.pendingUpgradeJunctures.Contains(j)) to.pendingUpgradeJunctures.Add(j);
            foreach (string j in from.offeredUpgradeJunctures)
                if (!to.offeredUpgradeJunctures.Contains(j)) to.offeredUpgradeJunctures.Add(j);
            foreach (var kv in from.upgradePointAwards)
                if (to.upgradePointAwards.Find(x => x.key == kv.key) == null)
                    to.upgradePointAwards.Add(new MainGameStringIntPair { key = kv.key, value = kv.value });
            to.ledgerRunId = from.ledgerRunId;
            to.ledgerCrewCapBonus = from.ledgerCrewCapBonus;
            if (from.ledgerAwarded != null)
            {
                to.ledgerAwarded ??= new List<string>();
                foreach (var la in from.ledgerAwarded)
                    if (!string.IsNullOrEmpty(la) && !to.ledgerAwarded.Contains(la)) to.ledgerAwarded.Add(la);
            }
            // Wandering-monster peace, cutscenes, and Prologue guide state.
            to.wanderingMonsterPeaceHours = from.wanderingMonsterPeaceHours;
            to.wanderingEncounterUsedThisLeg = from.wanderingEncounterUsedThisLeg;
            to.wanderingEncountersThisAge = from.wanderingEncountersThisAge;
            to.seenCutsceneFlags |= from.seenCutsceneFlags;
            to.prologueGuideBeatsDone |= from.prologueGuideBeatsDone;
            to.prologueGuideSpoken |= from.prologueGuideSpoken;
            // Rival arc & planetary rival claim progress.
            if (from.rivalArc != null)
                to.rivalArc = UnityEngine.JsonUtility.FromJson<MainGameRivalArcSave>(UnityEngine.JsonUtility.ToJson(from.rivalArc));
            if (from.exterminateSliceSaved)
            {
                to.exterminateSliceSaved = true;
                to.rivalWarnedMask |= from.rivalWarnedMask;
                to.activeRivalContestSector = from.activeRivalContestSector;
                to.rivalClaimProgress = from.rivalClaimProgress != null ? new List<float>(from.rivalClaimProgress) : new List<float>();
                to.roundEventRotation = from.roundEventRotation;
                to.petitionRotation = from.petitionRotation;
                to.activeRoundEventSite = from.activeRoundEventSite;
                to.activePetitionSite = from.activePetitionSite;
                to.roundEventHoursLeft = from.roundEventHoursLeft;
                to.petitionHoursLeft = from.petitionHoursLeft;
                to.lastRoundEventId = from.lastRoundEventId;
                to.lastPetitionId = from.lastPetitionId;
                to.activeRoundEventId = from.activeRoundEventId;
                to.activePetitionId = from.activePetitionId;
                to.activePetitionerName = from.activePetitionerName ?? "";
            }
            // Earth dependence contract & supply drop cadence.
            to.dependenceDeadlineWeek = from.dependenceDeadlineWeek;
            to.dependenceGraceLeft = from.dependenceGraceLeft;
            to.dependenceTermMet = from.dependenceTermMet || to.dependenceTermMet;
            if (from.supplyDropsSaved)
            {
                to.supplyDropsSaved = true;
                to.nextSupplyDropWeek = from.nextSupplyDropWeek;
                to.lastSupplyDropWeek = from.lastSupplyDropWeek;
                to.supplyDropsLanded = Math.Max(to.supplyDropsLanded, from.supplyDropsLanded);
                if (from.earthCargo != null) to.earthCargo = (int[])from.earthCargo.Clone();
                if (from.lastDropCargo != null) to.lastDropCargo = (int[])from.lastDropCargo.Clone();
            }
            // Shared vehicle repairs & trip strain.
            if (from.hazardsSaved)
            {
                to.hazardsSaved = true;
                to.roverRepairShifts = from.roverRepairShifts;
                to.hopperRepairShifts = from.hopperRepairShifts;
                to.hazardPauseShifts = from.hazardPauseShifts;
                if (from.tripStrain != null)
                {
                    to.tripStrain = new List<MainGameStrainSave>();
                    foreach (var ts in from.tripStrain)
                        if (ts != null) to.tripStrain.Add(UnityEngine.JsonUtility.FromJson<MainGameStrainSave>(UnityEngine.JsonUtility.ToJson(ts)));
                }
            }
            // Played FMV briefings belong to the whole playthrough: carry the camp being left's list into the camp being
            // loaded, so the loaded snapshot itself already knows every briefing seen (once per playthrough, not per camp).
            if (from.fmvBriefingsSaved)
            {
                if (!to.fmvBriefingsSaved) { to.fmvBriefingsSaved = true; to.fmvBriefingsPlayed = new List<string>(); }
                to.fmvBriefingsPlayed ??= new List<string>();
                if (from.fmvBriefingsPlayed != null)
                    foreach (var id in from.fmvBriefingsPlayed)
                        if (!string.IsNullOrEmpty(id) && !to.fmvBriefingsPlayed.Contains(id)) to.fmvBriefingsPlayed.Add(id);
            }
            // HGW-420: colony-wide Charter Laws, Narrative Missions / cardFlow, Martian Chronicle, and Side Missions
            // belong to the whole colony and must travel across camp switches so visiting an outpost never wipes them.
            to.lawGovernance = from.lawGovernance;
            to.lawPopulation = from.lawPopulation;
            to.lawEcology = from.lawEcology;
            to.lawCulture = from.lawCulture;
            if (from.cardFlow != null)
                to.cardFlow = UnityEngine.JsonUtility.FromJson<MainGameCardFlowSave>(UnityEngine.JsonUtility.ToJson(from.cardFlow));
            if (from.chronicle != null)
                to.chronicle = UnityEngine.JsonUtility.FromJson<MainGameChronicleSave>(UnityEngine.JsonUtility.ToJson(from.chronicle));
            if (from.missionsSaved)
            {
                to.missionsSaved = true;
                to.sideMissionQuietDays = from.sideMissionQuietDays;
                to.missionDeadlineOverride = from.missionDeadlineOverride != null ? new List<int>(from.missionDeadlineOverride) : new List<int>();
                to.missionWarnMask = from.missionWarnMask != null ? new List<int>(from.missionWarnMask) : new List<int>();
                to.sideMissions = new List<MainGameSideMissionSave>();
                if (from.sideMissions != null)
                    foreach (var sm in from.sideMissions)
                        if (sm != null)
                            to.sideMissions.Add(UnityEngine.JsonUtility.FromJson<MainGameSideMissionSave>(UnityEngine.JsonUtility.ToJson(sm)));
            }
        }

        /// <summary>A first visit: the outpost crew land on a fresh map with the prologue finished and the home camp's unlocks.</summary>
        static MainGameGameSnapshot NewOutpostSnapshot(MainGameGameSnapshot home)
        {
            var h = home.colony;
            var fresh = CreateLanding().CaptureSnapshot(null);
            // Keep the scene's own new board: no saved tiles, sites or story ice.
            fresh.tiles.Clear();
            fresh.sites.Clear();
            fresh.firstIceTiles.Clear();
            fresh.secondIceTiles.Clear();
            fresh.mainGameStep = h.mainGameStep;
            fresh.stepMarked = h.stepMarked;
            // Outposts are past the prologue: the step-4 "find the new ice first" wait must not block their first Ice Aquifer.
            fresh.secondIceObjectiveFound = true;
            fresh.shuttleLanded = true;
            fresh.shuttleLandWeek = h.shuttleLandWeek;
            fresh.shuttleArrivals = h.shuttleArrivals;
            fresh.stormLandWeek = h.stormLandWeek;
            fresh.dustStormActive = false;
            fresh.materialsMinePending = false;
            fresh.contractCancelled = false;
            fresh.contractMessage = "";
            fresh.satisfaction = h.satisfaction;
            fresh.unlocked.Clear(); fresh.unlocked.AddRange(h.unlocked);
            fresh.knownResources.Clear(); fresh.knownResources.AddRange(h.knownResources);
            fresh.researchUnlocked.Clear(); fresh.researchUnlocked.AddRange(h.researchUnlocked);
            fresh.researchActive = 0;
            fresh.researchWeeksRemaining = 0;
            fresh.upgradePoints = 0;
            fresh.pendingUpgradeJunctures.Clear();
            fresh.offeredUpgradeJunctures.Clear(); fresh.offeredUpgradeJunctures.AddRange(h.offeredUpgradeJunctures);
            fresh.upgradePointAwards.Clear(); fresh.upgradePointAwards.AddRange(h.upgradePointAwards);
            fresh.stocks.Clear();
            fresh.stocks.Add(new MainGameIntPair { key = (int)MainGameResourceId.Minerals, value = MainGamePlanetData.CampMaterialsCost });
            fresh.extraCrewByType.Clear();
            fresh.extraCrewTotal = 0;
            return new MainGameGameSnapshot
            {
                colony = fresh,
                depositSeed = 0, // the scene's layout is the outpost's own; recorded on first save or switch
                openingBriefingShown = true,
                prologueVictoryCelebrated = true
            };
        }

        static MainGameColonistSave SaveOf(MainGameColonist c) => new MainGameColonistSave
        {
            id = c.Id, name = c.Name ?? "", traits = (int)c.Traits, morale = c.Morale, fatigue = c.Fatigue,
            skill = c.Skill, experience = c.Experience, upgradePoints = c.UpgradePoints, idleSinceWeek = c.IdleSinceWeek,
            endurance = c.Endurance, temperament = c.Temperament, sociability = c.Sociability,
            resilience = c.Resilience, curiosity = c.Curiosity, age = c.Age,
            ageYears = c.AgeYears, generation = Math.Max(1, c.Generation), bornOnMars = c.BornOnMars,
            roleXpBuilder = c.RoleXpBuilder, roleXpEngineer = c.RoleXpEngineer, roleXpSurveyor = c.RoleXpSurveyor,
            roleXpScientist = c.RoleXpScientist, roleXpGrower = c.RoleXpGrower, roleXpHauler = c.RoleXpHauler
        };

        static MainGameColonist ColonistOf(MainGameColonistSave cs, int week)
        {
            var c = new MainGameColonist
            {
                Id = cs.id, Name = cs.name ?? "", Traits = (ColonistTrait)cs.traits, Morale = cs.morale, Fatigue = cs.fatigue,
                Skill = cs.skill, Experience = cs.experience, UpgradePoints = Math.Max(0, cs.upgradePoints), LastWorkedTile = -1, IdleSinceWeek = week,
                Endurance = cs.endurance, Temperament = cs.temperament, Sociability = cs.sociability,
                Resilience = cs.resilience, Curiosity = cs.curiosity, Age = cs.age,
                AgeYears = cs.ageYears > 0f ? cs.ageYears : cs.age,
                Generation = cs.generation > 0 ? cs.generation : 1,
                BornOnMars = cs.bornOnMars,
                RoleXpBuilder = cs.roleXpBuilder, RoleXpEngineer = cs.roleXpEngineer, RoleXpSurveyor = cs.roleXpSurveyor,
                RoleXpScientist = cs.roleXpScientist, RoleXpGrower = cs.roleXpGrower, RoleXpHauler = cs.roleXpHauler
            };
            c.RestoreStateFromSave(ColonistState.Idle, -1);
            return c;
        }

        public string WhyCannotRecall(int outpost)
        {
            if (outpost < 0 || outpost >= planetSectors.Count) return "No such sector.";
            var s = planetSectors[outpost];
            if (!s.Founded || s.IsHome) return "No outpost here.";
            if (outpost == ActiveCampIndex)
            {
                foreach (var c in Roster) if (c.State == ColonistState.Idle) return "";
                return Roster.Count == 0 ? "Nobody is here." : "Everyone here is busy. Wait for an idle colonist.";
            }
            if (s.Crew.Count == 0) return "Nobody is left at this outpost.";
            foreach (var cs in s.Crew) if ((ColonistState)cs.state == ColonistState.Idle) return "";
            return "Everyone there is busy. Wait for an idle colonist.";
        }

        /// <summary>Bring one idle colonist from an outpost back to the home camp.</summary>
        public bool TryRecallColonist(int outpost, List<string> log = null)
        {
            string why = WhyCannotRecall(outpost);
            if (why.Length > 0) { LastPlanetNote = why; log?.Add(why); return false; }
            var s = planetSectors[outpost];
            var home = planetSectors[0];
            MainGameColonistSave moving = null;
            if (outpost == ActiveCampIndex)
            {
                foreach (var c in Roster)
                    if (c.State == ColonistState.Idle) { moving = SaveOf(c); Roster.Remove(c); break; }
            }
            else
            {
                foreach (var cs in s.Crew)
                    if ((ColonistState)cs.state == ColonistState.Idle) { moving = cs; break; }
                s.Crew.Remove(moving);
            }
            if (moving == null) return false;
            moving.state = (int)ColonistState.Idle;
            moving.jobTile = -1;
            if (ActiveCampIndex == 0) Roster.Add(ColonistOf(moving, Week));
            else home.Crew.Add(moving);
            SyncColonistLocations(); // recalled: now on the home camp roster
            LastPlanetNote = $"{moving.name} is heading home from {s.Def.Name}.";
            log?.Add(LastPlanetNote);
            return true;
        }
    
        // ── Brian 2026-12-20 (t1390u): a roster for every location, plus a travelling roster ──

        /// <summary>CurrentLocation value for a colonist who is travelling between camps.</summary>
        public const int TravellingLocation = -2;

        /// <summary>True while this outpost's founding crew is still on the way (its Crew list holds travelling colonists).</summary>
        public bool IsFoundingCrewTravelling(int sector) =>
            sector > 0 && sector < planetSectors.Count && !planetSectors[sector].Founded && planetSectors[sector].TravelShiftsLeft > 0;

        /// <summary>
        /// The roster of colonists who are at camp <paramref name="camp"/> right now. The camp in view keeps its crew in
        /// Roster; every other camp keeps its crew in its sector Crew list. Empty while that camp's founding crew is travelling.
        /// </summary>
        public List<int> LocationRosterIds(int camp)
        {
            var ids = new List<int>();
            if (camp < 0 || camp >= planetSectors.Count) return ids;
            if (camp == ActiveCampIndex) { foreach (var c in Roster) if (c != null) ids.Add(c.Id); }
            else if (!IsFoundingCrewTravelling(camp)) { foreach (var cs in planetSectors[camp].Crew) if (cs != null) ids.Add(cs.id); }
            return ids;
        }

        /// <summary>The travelling roster: crew transfers between Home Base and an outpost, plus founding crews still on the way.</summary>
        public List<int> TravellingRosterIds()
        {
            var ids = new List<int>();
            foreach (var t in crewTransfers) if (t?.Colonist != null) ids.Add(t.Colonist.id);
            for (int i = 1; i < planetSectors.Count; i++)
                if (IsFoundingCrewTravelling(i)) foreach (var cs in planetSectors[i].Crew) if (cs != null) ids.Add(cs.id);
            return ids;
        }

        /// <summary>
        /// Update every colonist's CurrentLocation from the roster they belong to: the camp in view's Roster, another camp's
        /// Crew list, or the travelling roster. Called whenever colonists move between rosters and on each dots refresh.
        /// </summary>
        public void SyncColonistLocations()
        {
            foreach (var c in Roster)
                if (c != null) c.CurrentLocation = ActiveCampIndex;
            for (int i = 0; i < planetSectors.Count; i++)
            {
                if (i == ActiveCampIndex) continue; // the camp in view's crew live in Roster; its sector Crew is a stored copy
                int loc = IsFoundingCrewTravelling(i) ? TravellingLocation : i;
                foreach (var cs in planetSectors[i].Crew)
                    if (cs != null) cs.currentLocation = loc;
            }
            foreach (var t in crewTransfers)
                if (t?.Colonist != null) t.Colonist.currentLocation = TravellingLocation;
        }

        /// <summary>CurrentLocation of the colonist with this id, from whichever roster holds them (-1 if none).</summary>
        public int ColonistCurrentLocation(int id)
        {
            foreach (var c in Roster)
                if (c != null && c.Id == id) return c.CurrentLocation;
            for (int i = 0; i < planetSectors.Count; i++)
            {
                if (i == ActiveCampIndex) continue;
                foreach (var cs in planetSectors[i].Crew)
                    if (cs != null && cs.id == id) return cs.currentLocation;
            }
            foreach (var t in crewTransfers)
                if (t?.Colonist != null && t.Colonist.id == id) return t.Colonist.currentLocation;
            return -1;
        }
    }
}
