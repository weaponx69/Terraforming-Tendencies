using System;
using System.Collections.Generic;
using System.Text;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    public sealed partial class MainGameColony
    {
        public MainGameBoardState Board { get; } = new();
        /// <summary>Outpost Command Center (Brian 2026-12-18): built on this outpost camp's hub. Saved per camp.</summary>
        public bool OutpostCommandCenterBuilt { get; set; }
        public int Week { get; private set; }
        public int Oxygen { get; private set; } = MainGameData.LandingOxygen;
        public int IceStock { get; private set; }
        /// <summary>Head count of the named roster (MainGameColonists.cs). O2, beds and contract math read this.</summary>
        public int Colonists => Roster.Count;
        public int Satisfaction { get; private set; } = MainGameData.SatisfactionStart;
        public int Faith { get; private set; } = MainGameData.FaithStart;
        public bool ContractCancelled { get; private set; }
        public string ContractMessage { get; private set; } = "";
        public bool ColonistsWorking => Satisfaction >= MainGameData.WorkThreshold;
        public int MainGameStep { get; private set; }
        /// <summary>
        /// Step 4: the player surveyed and found the second ice (not an early leak).
        /// Until then the HUD asks for Survey, not a second aquifer.
        /// </summary>
        public bool SecondIceObjectiveFound { get; private set; }
        /// <summary>Brian 2026-12-24: the post-Deep-Core "water reserve running low again" survey card was already offered (saved).</summary>
        public bool WaterReserveSurveyCardOffered { get; set; }
        int stepMarked;
        public bool DustStormActive { get; private set; }
        public bool SolarDarkened => DustStormActive;
        /// <summary>Dust storm: outdoor construction runs at half speed (takes 2x as long). Brian t907u, 2026-12-18. Indoor Starship fits are unaffected.</summary>
        public float OutdoorStormBuildMult => DustStormActive ? 0.5f : 1f;
        public int Energy { get; private set; }
        public int ShuttleLandWeek { get; private set; } = -1;
        public bool ShuttleLanded { get; private set; }
        public int StormLandWeek { get; private set; } = -1;
        public HashSet<MainGameBuildingId> Unlocked { get; } = new();
        public MainGameResearch Research { get; private set; }

        /// <summary>Deposit types uncovered by Survey (seats matching mine cards).</summary>
        public HashSet<MainGameResourceId> KnownResources { get; } = new();

        readonly Dictionary<MainGameResourceId, int> stocks = new()
        {
            { MainGameResourceId.Minerals, 0 },
            { MainGameResourceId.Gas, 0 },
            { MainGameResourceId.Iron, 0 },
            { MainGameResourceId.Regolith, 0 },
            { MainGameResourceId.Co2, 0 }
        };

        /// <summary>
        /// Test/runtime mine sources: take up to <c>want</c> from the linked deposit, return gained.
        /// </summary>
        readonly List<(MainGameResourceId type, Func<int, int> take)> mineSources = new();
        bool materialsMinePending;

        /// <summary>One-time materials-producer tip shown this run (not saved; Brian 2026-12-09).</summary>
        bool materialsProducerTipShown;

        int blackoutDays;
        int insolventDays;

        public bool IsShipGridBlackout() => ShipBatteryKwh <= 0.0001 && ShipBatteryDrawKw() > 0;

        public bool HasWorkingMaterialsIncome()
        {
            foreach (var (type, take) in mineSources)
                if (type == MainGameResourceId.Minerals && take != null) return true;
            foreach (var t in Board.Tiles)
            {
                if (t.Broken) continue;
                if (t.Building == MainGameBuildingId.RegolithProcessor && IsPowered(t.Index)) return true;
            }
            if (MaterialsMineUnderConstruction) return true;
            foreach (var s in Board.Sites)
            {
                if (s.Id == MainGameBuildingId.RegolithProcessor)
                    return true;
            }
            return false;
        }

        Func<int, int, int> _dist = (a, b) => a == b ? 0 : 99;
        Func<int, int> _supply;

        public int GetStock(MainGameResourceId id) =>
            stocks.TryGetValue(id, out int v) ? v : 0;

        public void AddStock(MainGameResourceId id, int amount)
        {
            if (amount <= 0) return;
            stocks[id] = GetStock(id) + amount;
        }

        public bool TrySpendStock(MainGameResourceId id, int amount)
        {
            if (amount <= 0) return true;
            if (GetStock(id) < amount) return false;
            stocks[id] = GetStock(id) - amount;
            if (longStepSampling && id == MainGameResourceId.Minerals) longSampledMaterialSpend += amount;
            return true;
        }

        public void MarkResourceKnown(MainGameResourceId id)
        {
            // PK 25 (b): Mars has no gas to drill, so a Gas deposit never becomes known (no Gas Well card).
            if (id == MainGameResourceId.Gas && !MainGameMarsResources.GasOnPlanet) return;
            KnownResources.Add(id);
        }

        public bool KnowsResource(MainGameResourceId id) => KnownResources.Contains(id);

        public void RegisterMineSource(MainGameResourceId type, Func<int, int> takeFromDeposit)
        {
            if (takeFromDeposit == null) return;
            mineSources.Add((type, takeFromDeposit));
            if (type == MainGameResourceId.Minerals)
                materialsMinePending = false;
        }

        public void UnregisterMineSource(Func<int, int> takeFromDeposit)
        {
            mineSources.RemoveAll(m => ReferenceEquals(m.take, takeFromDeposit));
        }

        public void ClearMineSources()
        {
            mineSources.Clear();
            materialsMinePending = false;
        }

        /// <summary>A finished Deep-Core Mining Laser is credited as a Materials mine source.</summary>
        public bool HasFinishedMaterialsMine()
        {
            foreach (var (type, take) in mineSources)
            {
                if (type == MainGameResourceId.Minerals && take != null)
                    return true;
            }
            return MainGameMineExtractor.AnyCompletedMaterialsMineBuilding();
        }

        public bool MaterialsMineUnderConstruction =>
            materialsMinePending && !HasFinishedMaterialsMine();

        /// <summary>HGW-407 pass 4: clears a lost Deep-Core build and refunds it.</summary>
        public void RecoverLostMaterialsMine()
        {
            if (!materialsMinePending) return;
            materialsMinePending = false;
            AddStock(MainGameResourceId.Minerals, MainGameData.MineMineralCost);
        }

        public void NotifyMineConstructionStarted(MainGameResourceId type)
        {
            if (type == MainGameResourceId.Minerals)
                materialsMinePending = true;
        }

        /// <summary>
        /// Atmosphere Processor is online, but the first Deep-Core is not finished.
        /// Step 4 (second ice) is unchanged; this gate stays on step 2.
        /// </summary>
        public bool AsksForMaterialsMine() =>
            MainGameStep == 2 && AnyPoweredOxygen() && !HasFinishedMaterialsMine();

        public bool HasSurveyedMineralsDeposit()
        {
            if (KnowsResource(MainGameResourceId.Minerals)) return true;
            return DiscoverySystem.HasDiscoveredDepositOfType("Minerals");
        }

        /// <summary>How many still-needed prologue buildings current Materials can pay for, cheapest first.</summary>
        public int AffordableNeededBuildingCount()
        {
            int stock = GetStock(MainGameResourceId.Minerals);
            int n = 0;
            foreach (int cost in NeededBuildingCosts())
            {
                if (cost <= 0 || stock < cost) break;
                stock -= cost;
                n++;
            }
            return n;
        }

        public List<int> NeededBuildingCosts()
        {
            var costs = new List<int>();
            bool hasOxygen = HasBuilding(MainGameBuildingId.Oxygen) || AnyPoweredOxygen();
            int aquifers = 0;
            int habitats = 0;
            int greenhouses = 0;
            bool hasCommons = false;
            bool hasStormPower = PowerBesideOxygen();
            foreach (var t in Board.Tiles)
            {
                if (t.Broken || t.Building == MainGameBuildingId.None) continue;
                if (t.Building == MainGameBuildingId.Aquifer) aquifers++;
                else if (t.Building == MainGameBuildingId.Habitat) habitats++;
                else if (t.Building == MainGameBuildingId.Greenhouse) greenhouses++;
                else if (t.Building == MainGameBuildingId.Commons) hasCommons = true;
            }
            foreach (var s in Board.Sites)
            {
                if (s.Id == MainGameBuildingId.Aquifer) aquifers++;
                else if (s.Id == MainGameBuildingId.Habitat) habitats++;
                else if (s.Id == MainGameBuildingId.Greenhouse) greenhouses++;
                else if (s.Id == MainGameBuildingId.Commons) hasCommons = true;
            }

            if (aquifers < 1)
                costs.Add(MainGameData.MineralCost(MainGameBuildingId.Aquifer));
            if (!hasOxygen)
                costs.Add(MainGameData.MineralCost(MainGameBuildingId.Oxygen));
            if (!HasFinishedMaterialsMine() && !materialsMinePending)
                costs.Add(MainGameData.MineMineralCost);
            int beds = ShipBunks() + habitats * MainGameData.Get(MainGameBuildingId.Habitat).Beds;
            while (beds < MainGameData.BedsGoal)
            {
                costs.Add(MainGameData.MineralCost(MainGameBuildingId.Habitat));
                beds += MainGameData.Get(MainGameBuildingId.Habitat).Beds;
            }
            while (greenhouses < 2)
            {
                costs.Add(MainGameData.MineralCost(MainGameBuildingId.Greenhouse));
                greenhouses++;
            }
            if (!hasCommons)
                costs.Add(MainGameData.MineralCost(MainGameBuildingId.Commons));
            if (aquifers < 2)
                costs.Add(MainGameData.MineralCost(MainGameBuildingId.Aquifer));
            if (!hasStormPower)
                costs.Add(MainGameData.MineralCost(MainGameBuildingId.WindTurbine));
            return costs;
        }

        public string EngineersMaterialsWarning()
        {
            int have = GetStock(MainGameResourceId.Minerals);
            int afford = AffordableNeededBuildingCount();
            if (afford > MainGameData.MaterialsWarnBuildingLimit) return "";
            if (HasFinishedMaterialsMine())
            {
                return afford <= 1
                    ? $"Engineers: we only have materials for {afford} more building (have {have}). The Deep-Core brings in {MainGameColony.PerDay(MainGameData.MineHarvestPerWeek)} a day."
                    : $"Engineers: we only have materials for about {afford} more buildings (have {have}). The Deep-Core brings in {MainGameColony.PerDay(MainGameData.MineHarvestPerWeek)} a day.";
            }
            return afford <= 1
                ? $"Engineers: we only have materials for {afford} more building (have {have}). Build a Deep-Core Mining Laser on the Minerals pad before we run out."
                : $"Engineers: we only have materials for about {afford} more buildings (have {have}). Build a Deep-Core Mining Laser on the Minerals pad before we run out.";
        }

        /// <summary>
        /// The one-time "Tip: Build a Deep-Core Mining Laser..." line, or null. Marks it shown when returned,
        /// so it never repeats this run.
        /// </summary>
        public string TakeMaterialsProducerTip()
        {
            if (materialsProducerTipShown) return null;
            string tip = MainGameGuidance.MaterialsProducerTip(this);
            if (tip == null) return null;
            materialsProducerTipShown = true;
            return tip;
        }

        public string MaterialsReserveNote(int spend)
        {
            if (spend <= 0 || HasFinishedMaterialsMine() || materialsMinePending) return "";
            int have = GetStock(MainGameResourceId.Minerals);
            int after = have - spend;
            if (have >= MainGameData.MineMineralCost && after < MainGameData.MineMineralCost)
                return $"Engineers: that would leave us {after} materials — short of a Deep-Core Mining Laser (need {MainGameData.MineMineralCost}).";
            return "";
        }

        public static MainGameColony CreateLanding()
        {
            var c = new MainGameColony();
            for (int i = 0; i < 16; i++)
                c.Board.Tiles.Add(new MainGameTile { Index = i, Lit = false, Revealed = false });
            c.Board.At(0).Building = MainGameBuildingId.CommandPost;
            c.Oxygen = MainGameData.LandingOxygen;
            c.ResetRosterForLanding();
            c.AddStock(MainGameResourceId.Minerals, MainGameData.StartingMinerals);
            c.Research = new MainGameResearch();
            c.WireResearchGate();
            c.RefillEnergy();
            return c;
        }

        public void SetDistanceFn(Func<int, int, int> fn) => _dist = fn;

        public void SetSupplyDistanceFn(Func<int, int> fn) => _supply = fn;

        public int Dist(int a, int b) => _dist(a, b);

        /// <summary>Hexes from this tile to the nearest finished building that can stage a haul.</summary>
        public int SupplyDistance(int tile)
        {
            if (_supply != null) return _supply(tile);
            int best = int.MaxValue;
            foreach (var t in Board.Tiles)
            {
                if (t.Index == tile || t.Building == MainGameBuildingId.None || t.Broken) continue;
                int d = Dist(tile, t.Index);
                if (d < best) best = d;
            }
            return best == int.MaxValue ? 0 : best;
        }

        public void DebugPlaceComplete(int tile, MainGameBuildingId id)
        {
            Board.At(tile).Building = id;
            Board.At(tile).Revealed = true;
            StampNewBuildingEra(Board.At(tile));
        }

        public void DebugForceStorm(bool on) => DustStormActive = on;

        public void StartMainGame()
        {
            NewLedgerRun();
            MainGameStep = 0;
            Unlocked.Clear();
            KnownResources.Clear();
            ClearMineSources();
            materialsProducerTipShown = false;
            blackoutDays = 0;
            insolventDays = 0;
            ResetShipBattery();
            StormPowerGraceLeft = -1;
            ResetDependenceContract();
            ResetSupplyDrops();
            ResetFmvBriefings();
            foreach (var id in MainGameResourceIdUtil.All)
                stocks[id] = 0;
            AddStock(MainGameResourceId.Minerals, MainGameData.StartingMinerals);
            ShuttleLandWeek = -1;
            ShuttleLanded = false;
            StormLandWeek = -1;
            DustStormActive = false;
            Satisfaction = MainGameData.SatisfactionStart;
            Faith = MainGameData.FaithStart;
            ContractCancelled = false;
            ContractMessage = "";
            stepMarked = 0;
            Board.FirstIceTiles.Clear();
            Board.SecondIceTiles.Clear();
            SecondIceObjectiveFound = false;
            ResetNeedsForNewRun();
            ResetHydroForNewRun();
            ResetCrewQuartersForNewRun();
            ResetReactorsForNewRun();
            ResetPrologueCargo();
            ResetConnectPowerForNewRun();
            ResetTerraformForNewRun();
            DeepCoreUpgradeTier = 0;
            foreach (var t in Board.Tiles)
                t.UpgradeTier = 0;
            RefillEnergy();
        }

        /// <summary>
        /// One Survey Team stroke from camp (5 hex) plus harvest reach (3) — a second
        /// ice pad beyond this is not a reliable step-4 find from the Command Post.
        /// </summary>
        public const int SecondIceSurveyReachHex =
            LandingSiteResourceLayout.FirstObjectiveIceMaxHex + 2;

        /// <summary>Track non-first ice so step 4 drill / survey bots aim at the right deposit.</summary>
        public void RefreshSecondIceTiles()
        {
            EnsureSingleFirstIceAnchor();
            Board.SecondIceTiles.Clear();
            foreach (var t in Board.Tiles)
            {
                if (t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (Board.FirstIceTiles.Contains(t.Index)) continue;
                Board.SecondIceTiles.Add(t.Index);
            }
        }

        /// <summary>
        /// Step 4: if a non-first ice pad leaked Revealed without the find flag,
        /// hide it again so a yellow ? can spawn and a survey can officially find it.
        /// Returns true when the board still has no hidden non-first ice within
        /// <see cref="SecondIceSurveyReachHex"/> of camp (caller should seed one).
        /// </summary>
        public bool PrepareSecondIceForSurvey()
        {
            if (!SecondIceSurveyOpen || SecondIceObjectiveFound || SecondIceDrill())
                return false;

            RefreshSecondIceTiles();
            foreach (var t in Board.Tiles)
            {
                if (t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (Board.FirstIceTiles.Contains(t.Index)) continue;
                if (!t.Revealed) continue;
                t.Revealed = false;
                t.Lit = false;
            }

            RefreshSecondIceTiles();
            int hidden = NewIceTile();
            if (hidden < 0) return true;
            int home = HomeTileIndex();
            if (home >= 0 && Dist(home, hidden) > SecondIceSurveyReachHex)
                return true;
            return false;
        }

        int HomeTileIndex()
        {
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                if (Board.At(i).Building == MainGameBuildingId.CommandPost)
                    return i;
            }
            return Board.Tiles.Count > 0 ? 0 : -1;
        }

        /// <summary>Step 0 paths can reveal two pads — only the opening aquifer ice stays "first".</summary>
        void EnsureSingleFirstIceAnchor()
        {
            if (Board.FirstIceTiles.Count <= 1) return;
            int home = HomeTileIndex();
            int keep = -1;
            int bestD = int.MaxValue;
            foreach (int idx in Board.FirstIceTiles)
            {
                int d = home >= 0 ? Dist(home, idx) : 0;
                if (d < bestD)
                {
                    bestD = d;
                    keep = idx;
                }
            }
            if (keep < 0) return;
            Board.FirstIceTiles.Clear();
            Board.FirstIceTiles.Add(keep);
        }

        public int EnergyGeneration()
        {
            int gen = SolarDarkened ? 0 : MainGameData.CampEnergyGeneration;
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                // Sites still building do not generate.
                bool underConstruction = false;
                foreach (var s in Board.Sites)
                    if (s.Tile == t.Index) { underConstruction = true; break; }
                if (underConstruction) continue;
                // The energy pool keeps its old weekly figures; kW ratings are the grid's.
                int output = PowerFor(t) > 0 ? MainGameData.LegacyEnergyOutput(t.Building) + (PowerFor(t) - MainGameData.Get(t.Building).PowerOutput) : 0;
                if (SolarDarkened && t.Building == MainGameBuildingId.Solar)
                    continue;
                gen += output;
            }
            return gen;
        }

        public bool TrySpendEnergy(int amount)
        {
            if (amount <= 0) return true;
            if (Energy < amount) return false;
            Energy -= amount;
            return true;
        }

        void RefillEnergy()
        {
            Energy = EnergyGeneration();
        }

        /// <summary>Playtest / CLI probes — corporation pulls the contract without simulating a full week.</summary>
        public void DebugCancelContract(string message)
        {
            CancelContract(string.IsNullOrEmpty(message)
                ? "The corporation cancelled the contract."
                : message);
        }

        public void DebugSetCrew(int satisfaction, int faith)
        {
            Satisfaction = satisfaction;
            Faith = faith;
            SetAllMorale(satisfaction);
        }

        public void DebugSetOxygen(int oxygen) => Oxygen = oxygen;

        public void DebugSetIce(int ice) => IceStock = ice;

        public void DebugScheduleStorm(int landWeek) => StormLandWeek = landWeek;

        public void DebugSetProgress(int step, int week)
        {
            MainGameStep = step;
            Week = week;
            stepMarked = step;
        }

        public void DebugLandShuttle() => ShuttleLanded = true;

        public void DebugSetShuttleLandWeek(int landWeek)
        {
            ShuttleLandWeek = landWeek;
            ShuttleLanded = false;
        }

        /// <summary>
        /// Set by the controller: true for a board tile under the Starship Command Post's hull. Derived from the seated
        /// ship at board sync (never saved), so old saves just get it again. Null in tests / before the ship is seated.
        /// </summary>
        public Func<int, bool> HullBlocked;

        /// <summary>
        /// Set by the controller: true for a board tile beside the Starship where a new building or its construction
        /// scaffolding would overlap the ship's clearance zone (hull, flaps, airbags, crew lift). Derived from the seated
        /// ship (never saved). Only gates new placement; buildings already standing or under construction are untouched.
        /// </summary>
        public Func<int, bool> StarshipClearanceBlocked;
        /// <summary>Live, building-specific Starship clearance (Wind Turbines need room for their full rotor sweep).</summary>
        public Func<int, MainGameBuildingId, bool> StarshipBuildingClearanceBlocked;
        public const string StarshipWindClearanceReason = "Too close to the Starship — leave room for the Wind Turbine tower and blades.";
        public const string StarshipClearanceReason = "Too close to the Starship — leave room for the scaffolding.";

        public bool Preview(int tile, MainGameBuildingId id, out string reason) =>
            PreviewCore(tile, id, false, false, false, out reason);

        /// <summary>
        /// The placement rules. <paramref name="forecast"/> asks "could the player place this if they had the Materials, had it
        /// unlocked, and (for the Kilopower) first took the deployed one down?" — used by the storm-power check so the contract
        /// is never judged impossible on a tile placement itself would refuse, nor possible on one it would accept.
        /// </summary>
        bool PreviewCore(int tile, MainGameBuildingId id, bool ignoreCost, bool ignoreUnlock, bool assumeKilopowerPacked, out string reason)
        {
            var cell = Board.At(tile);
            if (cell.Building != MainGameBuildingId.None || SiteOnTile(tile))
            {
                reason = "That tile is already taken.";
                return false;
            }
            // Approved 2026-12-31 5:01 PM ET: hexes under a multi-hex building's true footprint are occupied.
            if (IsFootprintClaimed(tile))
            {
                reason = "That ground is under another building's footprint.";
                return false;
            }
            if (IsCableRouteTile(tile))
            {
                reason = "A cable crew is laying a power line across this tile.";
                return false;
            }
            if (IsUnsurveyedPadOrDeposit(tile))
            {
                reason = "Survey this spot first.";
                return false;
            }
            if (HullBlocked != null && HullBlocked(tile))
            {
                reason = "The Starship Command Post is here.";
                return false;
            }
            // Brian t549u: keep buildings and their construction scaffolding off the Starship (hull, airbags, flaps, crew lift).
            if (StarshipClearanceBlocked != null && StarshipClearanceBlocked(tile))
            {
                reason = StarshipClearanceReason;
                return false;
            }
            if (StarshipBuildingClearanceBlocked != null && StarshipBuildingClearanceBlocked(tile, id))
            {
                reason = id == MainGameBuildingId.WindTurbine ? StarshipWindClearanceReason : StarshipClearanceReason;
                return false;
            }
            if (id == MainGameBuildingId.Kilopower && !KilopowerInCargo && !assumeKilopowerPacked)
            {
                reason = ReactorSitingReason(tile, id);
                return false;
            }
            if (id == MainGameBuildingId.GhgFactory && !CampShowsBuildingCard(id))
            {
                reason = GhgOutpostReason;
                return false;
            }
            if (id == MainGameBuildingId.GhgFactory && (MainGameRealisticPlanetData.Enabled ? GhgFactoryTotalCount + GhgExpansionQueued : GhgFactoryTotalHere) >= MainGameWorksData.GreenhouseFactoryMax)
            {
                reason = $"Maximum {MainGameWorksData.GreenhouseFactoryMax} Greenhouse-Gas Factories at Landing Basin. Deploy Remote Warming Rigs to outposts from Plan (G).";
                return false;
            }
            if (!ignoreUnlock && !Unlocked.Contains(id)
                && !(id == MainGameBuildingId.Hydroponics && HydroponicsBuildingUnlocked)
                && !(id == MainGameBuildingId.QrfStation && QrfStationUnlocked)
                && !(id == MainGameBuildingId.Foundry && FoundryUnlocked))
            {
                reason = "Not yet: finish your current objective first";
                return false;
            }
            // Refuse only when no one in the colony could ever staff this job; busy crews just mean the pad waits.
            if (!CanEverStaff(id, out string crewReason))
            {
                reason = crewReason;
                return false;
            }
            // PK 32 (b): reactor exclusion rings (reactors keep clear of homes and the ship, and homes keep clear of reactors).
            string sitingReason = ReactorSitingReason(tile, id, assumeKilopowerPacked);
            if (sitingReason != null)
            {
                reason = sitingReason;
                return false;
            }
            if (id == MainGameBuildingId.Aquifer)
            {
                if (ExtraAquiferHeldByProgression())
                {
                    reason = ExtraAquiferHeldReason;
                    return false;
                }
                if (cell.Feature == MainGameFeature.Ice || cell.Feature == MainGameFeature.Glacier)
                {
                    reason = "Place the Ice Aquifer on the hex beside the deposit — not on the ice.";
                    return false;
                }
                if (!HasIceInHarvestRange(tile))
                {
                    reason = $"Ice Aquifer must be within {MainGameData.HarvestRange} tiles of revealed ice";
                    return false;
                }
                string takenReason = AquiferDepositTakenReason(tile);
                if (takenReason.Length > 0)
                {
                    reason = takenReason;
                    return false;
                }
                // Step 4+: wait for Survey to find the new ice, then place beside it.
                if (SecondIceSurveyOpen && !SecondIceDrill())
                {
                    if (!SecondIceObjectiveFound)
                    {
                        reason = "Find the new ice with Survey Team first";
                        return false;
                    }
                    if (!ReachesNewIce(tile))
                    {
                        reason = $"Build this Ice Aquifer within {MainGameData.HarvestRange} tiles of the newly found ice";
                        return false;
                    }
                }
            }
            // Brian t726u (2026-12-16): Solar Arrays and Windmills may go on any open tile placement accepts.
            // The old "within 2 tiles of the Atmosphere Processor" gate (and "Build the Atmosphere Processor first")
            // came from the proximity-power days (2026-11-27); with Connect Power cables (items 33 and 43) the
            // generator is placed where it is needed and then cabled.
            int mineralCost = PlacementCost(id); // ship cargo stock is free; corporation drops cost Materials (t737u)
            if (!ignoreCost && mineralCost > 0 && GetStock(MainGameResourceId.Minerals) < mineralCost)
            {
                reason = $"Need {mineralCost} materials (have {GetStock(MainGameResourceId.Minerals)})";
                return false;
            }
            if (IsMultiHexBuilding(id))
            {
                string footprintReason = FootprintPlacementBlock(tile, id);
                if (footprintReason != null)
                {
                    reason = footprintReason;
                    return false;
                }
            }
            reason = "";
            return true;
        }

        public bool TryPlace(int tile, MainGameBuildingId id, out string reason)
        {
            LastPlacementNote = "";
            if (!Preview(tile, id, out reason)) return false;
            int mineralCost = PlacementCost(id);
            // HGW-233: remember whether this placement comes out of the Ship Cargo hold (checked before the site is added).
            bool shipCargoDrop = IsShipCargoDropNow(id);
            string reserveNote = MaterialsReserveNote(mineralCost);
            int ironCost = MainGameData.IronCost(id);
            if (ironCost > 0 && GetStock(MainGameResourceId.Iron) < ironCost)
            {
                reason = $"Need {ironCost} Iron";
                return false;
            }
            if (mineralCost > 0 && !TrySpendStock(MainGameResourceId.Minerals, mineralCost))
            {
                reason = $"Need {mineralCost} materials";
                return false;
            }
            if (ironCost > 0) TrySpendStock(MainGameResourceId.Iron, ironCost);
            int buildWeeks = WeeksForJob(id, tile);
            if (buildWeeks <= 0)
            {
                Board.At(tile).Building = id;
            }
            else
            {
                Board.Sites.Add(new MainGameSite
                {
                    Tile = tile,
                    Id = id,
                    WeeksDone = 0,
                    WeeksTotal = buildWeeks,
                    CrewHoursTotal = CrewHoursForJob(id),
                    Order = ++siteOrderCounter,
                    ShipCargoDrop = shipCargoDrop,
                    PrintOrderId = (LocalPrintingMandatory && !shipCargoDrop && mineralCost > 0)
                        ? EnqueueBuildingPrintOrder(tile, id, mineralCost, ironCost).orderId : ""
                });
            }
            Board.At(tile).Revealed = true;
            OnReactorPlaced(id);
            if (buildWeeks > 0)
                LastPlacementNote = CrewNoteForNewSite(tile, id);
            if (!string.IsNullOrEmpty(reserveNote))
            {
                LastPlacementNote = string.IsNullOrEmpty(LastPlacementNote)
                    ? reserveNote
                    : LastPlacementNote + " " + reserveNote;
            }
            if (id == MainGameBuildingId.Aquifer)
                MainGameRevealGhosts.PruneCoveredIceGhosts();
            StoryCheck(new List<string>());
            reason = "";
            return true;
        }

        /// <summary>
        /// Tests / cheats: finish construction immediately (still pays mineral cost via Preview/spend).
        /// </summary>
        public bool TryDemolishTile(int tile, MainGameBuildingId id, bool underConstruction, bool refund, out int mineralsBack, out string reason)
        {
            mineralsBack = 0;
            if (tile < 0 || tile >= Board.Tiles.Count)
            {
                reason = "Off the map.";
                return false;
            }

            if (id == MainGameBuildingId.None)
            {
                for (int i = 0; i < Board.Sites.Count; i++)
                {
                    if (Board.Sites[i].Tile != tile) continue;
                    id = Board.Sites[i].Id;
                    underConstruction = true;
                    break;
                }
            }

            if (id == MainGameBuildingId.None)
                id = Board.At(tile).Building;

            if (id == MainGameBuildingId.None)
            {
                reason = "Nothing to demolish here.";
                return false;
            }

            if (id == MainGameBuildingId.CommandPost)
            {
                reason = "The Command Post stays — demolish other buildings for materials.";
                return false;
            }

            bool hasSite = false;
            for (int i = Board.Sites.Count - 1; i >= 0; i--)
            {
                if (Board.Sites[i].Tile != tile) continue;
                hasSite = true;
                if (Board.Sites[i].Id != MainGameBuildingId.None)
                    id = Board.Sites[i].Id;
                Board.Sites.RemoveAt(i);
            }

            underConstruction |= hasSite;

            int cost = MainGameData.MineralCost(id);
            // Ship-stock prefabs were free: taking one down puts it back in the hold instead of paying Materials.
            if (id != MainGameBuildingId.Kilopower && ShipCargoStart(id) > 0 && !FabricationResearched
                && CountOnMapOrSites(id) + (hasSite ? 1 : 0) <= ShipCargoStart(id)) cost = 0;
            if (refund && cost > 0)
            {
                float rate = underConstruction ? 0.75f : 0.5f;
                mineralsBack = Mathf.Max(0, Mathf.RoundToInt(cost * rate));
                AddStock(MainGameResourceId.Minerals, mineralsBack);
            }

            var cell = Board.At(tile);
            cell.Building = MainGameBuildingId.None;
            cell.Broken = false;
            cell.RepairLeft = 0;
            cell.BrokenBy = 0;
            cell.ScramLeft = 0;
            cell.ScrammedThisStorm = false;
            cell.Piled = false;
            cell.RepairApproved = false;
            cell.Bypassed = false;
            cell.BreakdownDecided = false;
            ClearRegolithBurial(cell); // HGW-357
            OnReactorRemoved(id);
            MainGameCampLights.RemovePadLight(tile);
            StoryCheck(new List<string>());
            reason = "";
            return true;
        }

        public bool TryPlaceImmediate(int tile, MainGameBuildingId id, out string reason)
        {
            if (!Preview(tile, id, out reason)) return false;
            int mineralCost = PlacementCost(id);
            if (mineralCost > 0 && !TrySpendStock(MainGameResourceId.Minerals, mineralCost))
            {
                reason = $"Need {mineralCost} materials";
                return false;
            }
            Board.At(tile).Building = id;
            Board.At(tile).Revealed = true;
            StampNewBuildingEra(Board.At(tile));
            Board.Sites.RemoveAll(s => s.Tile == tile);
            OnReactorPlaced(id);
            TryAutoCableOnFinished(tile, null);
            StoryCheck(new List<string>());
            reason = "";
            return true;
        }

        public void RevealTiles(IEnumerable<int> path)
        {
            var newlyRevealed = new List<int>();
            foreach (int index in path)
            {
                var t = Board.At(index);
                bool wasRevealed = t.Revealed;
                bool holdSecondaryIce = ShouldHoldSecondaryIce(index);

                if (!holdSecondaryIce)
                {
                    t.Revealed = true;
                    t.Lit = true;
                }
                if (MainGameStep == 0
                    && (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier)
                    && t.DepositLeft > 0
                    && Board.FirstIceTiles.Count == 0)
                {
                    Board.FirstIceTiles.Add(index);
                }
                if (SecondIceSurveyOpen
                    && !holdSecondaryIce
                    && (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier)
                    && t.DepositLeft > 0
                    && !Board.FirstIceTiles.Contains(index))
                    SecondIceObjectiveFound = true;
                if (!wasRevealed && !holdSecondaryIce)
                    newlyRevealed.Add(index);
            }

            if (newlyRevealed.Count > 0)
                MainGameSearchedTiles.Instance?.ExtendForTiles(newlyRevealed);

            if (MainGameStep >= 4)
            {
                RefreshSecondIceTiles();
                MainGameController.Instance?.RefreshHandUnlocks();
            }

            StoryCheck(new List<string>());
        }

        /// <summary>Survey complete — uncover ice, but hold the second pad until step 4 (same as <see cref="RevealTiles"/>).</summary>
        public void RevealIceTilesForSurvey(IReadOnlyList<int> indices)
        {
            if (indices == null || indices.Count == 0) return;
            var lit = new List<int>(indices.Count);
            for (int i = 0; i < indices.Count; i++)
            {
                int index = indices[i];
                if (index < 0 || index >= Board.Tiles.Count) continue;
                var t = Board.At(index);
                if (t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (SecondIceSurveyOpen && Board.FirstIceTiles.Contains(index)) continue;

                bool holdSecondaryIce = ShouldHoldSecondaryIce(index);
                bool was = t.Revealed;
                if (!holdSecondaryIce)
                {
                    t.Revealed = true;
                    t.Lit = true;
                }
                if (SecondIceSurveyOpen
                    && !holdSecondaryIce
                    && !Board.FirstIceTiles.Contains(index))
                    SecondIceObjectiveFound = true;
                if (!was && !holdSecondaryIce)
                    lit.Add(index);
            }

            if (lit.Count > 0)
            {
                MainGameSearchedTiles.Instance?.ExtendForTiles(lit);
                MainGameRadioChatter.OnIceFound(this);
            }
            if (MainGameStep >= 4)
            {
                RefreshSecondIceTiles();
                MainGameController.Instance?.RefreshHandUnlocks();
            }
            // Ice found beside the survey trail (not on it) used to be revealed here without a story
            // check, so step 0 never advanced and the Ice Aquifer card stayed locked.
            if (lit.Count > 0)
            {
                int stepBefore = MainGameStep;
                var storyLog = new List<string>();
                StoryCheck(storyLog);
                if (MainGameStep != stepBefore)
                {
                    if (storyLog.Count > 0)
                        GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(storyLog);
                    MainGameController.Instance?.RefreshHandUnlocks();
                }
            }
        }

        /// <summary>
        /// Opening map and Survey Team both hold layout second ice (or any non-first ice pad)
        /// while the step is still below 4, so the second deposit cannot leak early.
        /// </summary>
        /// <summary>
        /// Brian 2026-12-24: the next ice opens right after the Deep-Core Mining Laser is built (the water-reserve
        /// situation card invites a Survey Team), not only from step 4. Step 4+ stays open for old saves.
        /// </summary>
        public bool SecondIceSurveyOpen => MainGameStep >= 4 || HasFinishedMaterialsMine();

        public bool ShouldHoldSecondaryIce(int index)
        {
            if (SecondIceSurveyOpen) return false;
            if (index < 0 || index >= Board.Tiles.Count) return false;
            var t = Board.At(index);
            if (t.DepositLeft <= 0) return false;
            if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) return false;
            if (Board.FirstIceTiles.Contains(index)) return false;
            if (TryIsLayoutSecondaryIce(index)) return true;
            return Board.FirstIceTiles.Count > 0;
        }

        bool TryIsLayoutSecondaryIce(int index)
        {
            int home = HomeTileIndex();
            var ctrl = MainGameController.Instance;
            if (home < 0 || ctrl == null || !ctrl.TryGetCell(home, out Vector2Int homeCell))
                return false;
            if (!ctrl.TryGetCell(index, out Vector2Int cell))
                return false;
            var layout = LandingSiteResourceLayout.ForHomeCell(homeCell);
            return cell == layout.IceSecondary;
        }

        /// <summary>
        /// Aquifer ghost: first ice may show once revealed; the second ice waits until
        /// step 4 and a survey has found it (even if the pad leaked revealed earlier).
        /// </summary>
        public bool ShouldShowAquiferGhost(int tileIndex)
        {
            if (!MainGameExplore.CampAllowsIceAquifer(this)) return false;
            if (tileIndex < 0 || tileIndex >= Board.Tiles.Count) return false;
            var t = Board.At(tileIndex);
            if (t.DepositLeft <= 0) return false;
            if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) return false;
            if (!t.Revealed) return false;
            if (Board.FirstIceTiles.Contains(tileIndex) || Board.FirstIceTiles.Count == 0)
                return true;
            if (!SecondIceSurveyOpen) return false;
            return SecondIceObjectiveFound || SecondIceDrill();
        }

        public bool CanPlaceAnywhere(MainGameBuildingId id)
        {
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                if (Preview(i, id, out _)) return true;
            }
            return false;
        }

        // Storm power for the Atmosphere Processor: HasStormPowerPad, CanAffordStormPowerOption, ReadyForStormChapter and the
        // grace period live in MainGameStormPower.cs (Brian t294u).

        public string ObjectiveText(out MainGameBuildingId suggestBuild, out bool wantDrone)
        {
            string step = StepObjectiveText(out suggestBuild, out wantDrone);
            // HGW-407 pass 2: use the waiting stretch to get the Waste Recycler up before the shuttle.
            if (suggestBuild == MainGameBuildingId.None && !wantDrone && PrologueWantsWasteRecycler())
            {
                suggestBuild = MainGameBuildingId.WasteRecycler;
                string meanwhile = MainGameStep == 4 ? "The second Ice Aquifer keeps building meanwhile."
                    : DustStormActive ? "Keep the Atmosphere Processor powered through the storm."
                    : "Do it before the dust storm.";
                return PrologueWasteRecyclerLine() + " " + meanwhile;
            }
            if (MainGameStep >= 4 && MainGameStep < MainGameData.MainGameSteps
                && IsUnderConstruction(MainGameBuildingId.WasteRecycler))
                return step + " The Waste Recycler is being built.";
            return step;
        }

        string StepObjectiveText(out MainGameBuildingId suggestBuild, out bool wantDrone)
        {
            suggestBuild = MainGameBuildingId.None;
            wantDrone = false;
            switch (MainGameStep)
            {
                case 0:
                    wantDrone = true;
                    return "FIND ICE FIRST: open the Globe (M), click Landing Basin, pick a ? pin and press SCAN to send a Survey Team"
                        + $" (on foot: {MainGameSurveyMission.TripSummary(MainGameSurveyMission.DefaultTileBudget)})."
                        ;
                case 1:
                    // HGW-407: check what is already built / being built before suggesting it.
                    if (IsUnderConstruction(MainGameBuildingId.Aquifer))
                    {
                        suggestBuild = MainGameBuildingId.None;
                        return "Ice Aquifer being built. " + MainGameGuidance.RunTimeHint;
                    }
                    if (BuildPresence(MainGameBuildingId.Aquifer) == MainGameBuildPresence.Built)
                    {
                        suggestBuild = MainGameBuildingId.None;
                        return "The Ice Aquifer is built. Make sure it is hooked up to power so it pumps ice.";
                    }
                    suggestBuild = MainGameBuildingId.Aquifer;
                    return $"Build Ice Aquifer on a lit pad by the ice ({BuildCostNote(MainGameBuildingId.Aquifer)}, {MainGameData.BuildTimeText(MainGameBuildingId.Aquifer)}). The Atmosphere Processor card is unlocked too: build it now or after the drill, but it only makes air once it is powered and has ice from an aquifer.";
                case 2:
                    if (AnyPoweredOxygen() && !HasFinishedMaterialsMine())
                    {
                        suggestBuild = MainGameBuildingId.None;
                        if (MaterialsMineUnderConstruction)
                            return "Deep-Core Mining Laser being built (+1 material a day after). " + MainGameGuidance.FastForwardHint + ProloguePrepLine();
                        if (!HasSurveyedMineralsDeposit())
                        {
                            wantDrone = true;
                            return "Find the Minerals deposit: scan a ? pin in Landing Basin on the Globe (M). Then place a Deep-Core Mining Laser on that pad.";
                        }
                        return $"Build a Deep-Core Mining Laser on the Minerals pad ({MainGameData.MineMineralCost} materials, then about +{MainGameColony.PerDay(MainGameData.MineHarvestPerWeek)} materials a day).";
                    }
                    suggestBuild = MainGameBuildingId.Oxygen;
                    if (CountFinished(MainGameBuildingId.Oxygen) == 0 && IsUnderConstruction(MainGameBuildingId.Oxygen))
                    {
                        suggestBuild = MainGameBuildingId.None;
                        return "Atmosphere Processor being built; the cord crew cables it after. " + MainGameGuidance.RunTimeHint;
                    }
                    if (CountFinished(MainGameBuildingId.Oxygen) > 0 && !AnyPoweredOxygen())
                    {
                        suggestBuild = MainGameBuildingId.None;
                        // Already cabled to the Starship but the ship battery is empty: laying cable again does nothing.
                        // Tell the player to bring the Kilopower online (Brian 2026-12-23).
                        string kiloHint = AtmosphereProcessorCabledBatteryEmptyHint();
                        if (kiloHint != null) return kiloHint;
                        if (CableWorkPendingFor(MainGameBuildingId.Oxygen))
                            return "The cord crew is cabling the Atmosphere Processor. " + MainGameGuidance.RunTimeHint;
                        return "Hook the Atmosphere Processor up to power: right-click it and choose Connect Power (a crew lays cable from the Starship).";
                    }
                    return $"Build Atmosphere Processor ({BuildCostNote(MainGameBuildingId.Oxygen)}, {MainGameData.BuildTimeText(MainGameBuildingId.Oxygen)})";
                case 3:
                    suggestBuild = MainGameBuildingId.None;
                    {
                        int beds = TotalBeds();
                        int goal = MainGameData.BedsGoal;
                        string bedsLine = CrewQuartersJobActive
                            ? $"Reach {goal} beds ({beds} ready): Crew Quarters are being fitted in the Starship. " + MainGameGuidance.RunTimeHint
                            : $"Reach {goal} beds ({beds} ready): click the Starship to open it, then click a glowing Crew Quarters bay to fit it ({MainGameData.CrewQuartersPowerKw} kW each from the ship).";
                        if (!CrewQuartersJobActive && CountSitesOf(MainGameBuildingId.Habitat) > 0 && BedsReadyOrComing() >= goal)
                            bedsLine = $"Reach {goal} beds ({beds} ready): the Habitat Dome is being built. " + MainGameGuidance.RunTimeHint;
                        int darkBeds = DarkDomeBeds();
                        if (!CrewQuartersJobActive && darkBeds > 0 && beds + darkBeds >= goal)
                            bedsLine = $"Reach {goal} beds ({beds} ready): {DarkDomeLine()}"
                                + (CableWorkPendingFor(MainGameBuildingId.Habitat) ? " " + MainGameGuidance.RunTimeHint : "");
                        if (ShuttleLandWeek >= 0)
                            return bedsLine + $" Shuttle lands in {SpanText(HoursUntilWeekMark(ShuttleLandWeek))}.";
                        return bedsLine;
                    }
                case 4:
                {
                    RefreshSecondIceTiles();
                    if (SecondAquiferConstructionOnNewIce())
                    {
                        if (TryGetSecondAquiferBuildWeeks(out int done, out int total))
                        {
                            string left = SecondAquiferProgressText() ?? "";
                            string pace = ColonistsWorking
                                ? MainGameGuidance.FastForwardHint + ProloguePrepLine()
                                : "Crew stopped — raise Satisfaction so builds advance.";
                            return $"Second Ice Aquifer — {left}. {pace}";
                        }
                        return "Second Ice Aquifer being built. " + MainGameGuidance.FastForwardHint + ProloguePrepLine();
                    }
                    if (SecondIceDrill())
                    {
                        if (!PowerBesideOxygen())
                        {
                            // Brian t294u: list every way to secure the processor; warn (with a countdown) when none is open.
                            return StormPowerObjective(out suggestBuild);
                        }
                        if (IsSecondAquiferUnderConstruction())
                            return "Second aquifer still building. " + MainGameGuidance.FastForwardHint + ProloguePrepLine();
                        return "Storm power ready. " + MainGameGuidance.FastForwardHint + ProloguePrepLine();
                    }
                    if (!SecondIceObjectiveFound)
                    {
                        wantDrone = true;
                        return "Find more ice: scan the ? pin in Landing Basin on the Globe (M).";
                    }
                    suggestBuild = MainGameBuildingId.Aquifer;
                    return "Build a second Ice Aquifer on a lit pad by the new ice (not the first deposit).";
                }
                case 5:
                {
                    if (PowerBesideOxygen())
                        if (DustStormActive) return "Dust storm in progress. " + MainGameGuidance.FastForwardHint + ProloguePrepLine();
                        if (StormLandWeek >= 0 && HoursUntilWeekMark(StormLandWeek) > 0)
                            return $"Dust storm in {SpanText(HoursUntilWeekMark(StormLandWeek))}. " + MainGameGuidance.FastForwardHint + ProloguePrepLine();
                        return "Ride out the dust storm. " + MainGameGuidance.FastForwardHint + ProloguePrepLine();
                    int windCost = MainGameData.MineralCost(MainGameBuildingId.WindTurbine);
                    int solarCost = MainGameData.MineralCost(MainGameBuildingId.Solar);
                    int minerals = GetStock(MainGameResourceId.Minerals);
                    bool affordWind = minerals >= windCost;
                    bool affordSolar = minerals >= solarCost;
                    bool padWind = CanPlaceAnywhere(MainGameBuildingId.WindTurbine);
                    bool padSolar = CanPlaceAnywhere(MainGameBuildingId.Solar);
                    if (!affordWind && !affordSolar)
                    {
                        suggestBuild = MainGameBuildingId.None;
                        int need = Mathf.Min(windCost, solarCost);
                        return $"Need {need} materials for storm power (have {minerals}). " + MainGameGuidance.FastForwardHint;
                    }
                    if (!padWind && !padSolar)
                    {
                        suggestBuild = MainGameBuildingId.None;
                        return "No open tile within 2 hex of the Atmosphere Processor — clear space, then add a Windmill, or cable the Kilopower to it (Connect Power).";
                    }
                    if (affordWind && padWind)
                        suggestBuild = MainGameBuildingId.WindTurbine;
                    else if (affordSolar && padSolar)
                        suggestBuild = MainGameBuildingId.Solar;
                    else
                        suggestBuild = affordWind ? MainGameBuildingId.WindTurbine : MainGameBuildingId.Solar;
                    return "Place a Windmill near the Atmosphere Processor; the cord crew cables it once it is finished (only wind works in the dust storm)";
                }
                default:
                    return TerraformChapterActive ? TerraformObjectiveText() : "Prologue complete";
            }
        }

        public bool HasUnrevealedIce()
        {
            foreach (var t in Board.Tiles)
            {
                if (t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (t.Revealed) continue;
                if (ShouldHoldSecondaryIce(t.Index)) continue;
                return true;
            }
            return false;
        }

        /// <summary>Seat/play Orbital Scan — unrevealed targets or step-4 second ice still in fog.</summary>
        public bool WantsOrbitalScanCard()
        {
            if (ContractCancelled) return false;
            // Brian 2026-12-16 (t690u): the satellite card stays hidden until the Orbital Scan research is finished.
            if (Research == null || !Research.IsUnlocked(MainGameResearchId.OrbitalScan)) return false;
            if (HasUnrevealedTargets()) return true;
            if (MainGameStep >= 4 && !SecondIceDrill())
            {
                RefreshSecondIceTiles();
                if (HasUnrevealedIce()) return true;
                int ice = SecondIceTargetTile();
                return ice >= 0 && !Board.At(ice).Revealed;
            }
            return false;
        }

        /// <summary>Ice pads or unexplored deposit "?" still worth an Orbital ping.</summary>
        public bool HasUnrevealedTargets()
        {
            if (HasUnrevealedIce()) return true;
            var ctrl = MainGameController.Instance;
            if (ctrl == null || SectorManager.Instance?.Sectors == null
                || SectorManager.Instance.Sectors.Count == 0)
                return false;

            int homeTile = -1;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                if (Board.At(i).Building == MainGameBuildingId.CommandPost)
                {
                    homeTile = i;
                    break;
                }
            }
            if (homeTile < 0) homeTile = 0;

            foreach (var node in SectorManager.Instance.Sectors[0].Nodes)
            {
                if (node == null) continue;
                if (!MainGameResourceFog.IsActiveMysteryTarget(ctrl, node)) continue;
                if (!ctrl.TryGetTileIndex(node.position, out int tile)) continue;
                if (Dist(homeTile, tile) > 8) continue;
                return true;
            }
            return false;
        }

        public bool AnyRevealedNonFirstIce()
        {
            foreach (int idx in Board.SecondIceTiles)
            {
                var t = Board.At(idx);
                if (t.Revealed && t.DepositLeft > 0) return true;
            }
            foreach (var t in Board.Tiles)
            {
                if (!t.Revealed || t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (Board.FirstIceTiles.Contains(t.Index)) continue;
                return true;
            }
            return false;
        }

        public int NewIceTile()
        {
            int home = HomeTileIndex();
            int best = -1;
            int bestDist = int.MaxValue;

            void Consider(int tile)
            {
                if (tile < 0 || tile >= Board.Tiles.Count) return;
                var pad = Board.At(tile);
                if (pad.Revealed || pad.DepositLeft <= 0) return;
                if (pad.Feature != MainGameFeature.Ice && pad.Feature != MainGameFeature.Glacier) return;
                if (Board.FirstIceTiles.Contains(tile)) return;
                int d = home >= 0 ? Dist(home, tile) : 0;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = tile;
                }
            }

            foreach (int idx in Board.SecondIceTiles)
                Consider(idx);
            foreach (var t in Board.Tiles)
                Consider(t.Index);
            return best;
        }

        /// <summary>Step 4 target ice: unrevealed new pad, or already-revealed non-first ice.</summary>
        public int SecondIceTargetTile()
        {
            int hidden = NewIceTile();
            if (hidden >= 0) return hidden;
            foreach (int idx in Board.SecondIceTiles)
            {
                var t = Board.At(idx);
                if (!t.Revealed || t.DepositLeft <= 0) continue;
                return idx;
            }
            foreach (var t in Board.Tiles)
            {
                if (!t.Revealed || t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (Board.FirstIceTiles.Contains(t.Index)) continue;
                return t.Index;
            }
            return -1;
        }

        /// <summary>Geometry only — no <see cref="SecondIceDrill"/> (avoids HUD stack overflow).</summary>
        bool AquiferTileReachesNonFirstIce(int cell)
        {
            RefreshSecondIceTiles();
            foreach (var t in Board.Tiles)
            {
                if (!t.Revealed || t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (Board.FirstIceTiles.Contains(t.Index)) continue;
                if (Dist(cell, t.Index) <= MainGameData.HarvestRange)
                    return true;
            }
            return false;
        }

        public bool ReachesNewIce(int cell)
        {
            if (!SecondIceSurveyOpen || SecondIceDrill())
                return true;
            if (!AnyRevealedNonFirstIce())
                return false;

            return AquiferTileReachesNonFirstIce(cell);
        }

        /// <summary>
        /// Brian t466u: the find flag can be set while the new ice pad itself is still hidden on the board (an old save, or a
        /// pad re-hidden after the find). The hand then offers the second Ice Aquifer and its ghost, but every spot beside the
        /// ghost fails "within 3 tiles of revealed ice" because no revealed ice is near it. Once the flag says the ice was
        /// found, the pad must be uncovered. Returns the tile it uncovered, or -1 when nothing needed fixing.
        /// </summary>
        public int HealFoundSecondIce()
        {
            if (!SecondIceSurveyOpen || !SecondIceObjectiveFound || SecondIceDrill()) return -1;
            RefreshSecondIceTiles();
            if (AnyRevealedNonFirstIce()) return -1;
            int ice = NewIceTile();
            if (ice < 0) return -1;
            var t = Board.At(ice);
            t.Revealed = true;
            t.Lit = true;
            MainGameSearchedTiles.Instance?.ExtendForTiles(new List<int> { ice });
            RefreshSecondIceTiles();
            return ice;
        }

        public int FinishedAquiferCount()
        {
            int n = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.Aquifer && !t.Broken) n++;
            }
            return n;
        }

        public bool SecondIceDrill()
        {
            RefreshSecondIceTiles();
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Aquifer || t.Broken) continue;
                if (AquiferTileReachesNonFirstIce(t.Index) || AquiferReachesOtherIce(t.Index))
                    return true;
            }
            return false;
        }

        public bool SecondAquiferConstructionOnNewIce()
        {
            foreach (var s in Board.Sites)
            {
                if (s.Id != MainGameBuildingId.Aquifer) continue;
                if (ReachesNewIce(s.Tile)) return true;
            }
            return false;
        }

        public bool IsSecondAquiferUnderConstruction() =>
            MainGameStep == 4 && SecondAquiferConstructionOnNewIce();

        public bool TryGetSecondAquiferBuildWeeks(out int weeksDone, out int weeksTotal)
        {
            weeksDone = 0;
            weeksTotal = 0;
            foreach (var s in Board.Sites)
            {
                if (s.Id != MainGameBuildingId.Aquifer || !ReachesNewIce(s.Tile)) continue;
                weeksDone = s.WeeksDone;
                weeksTotal = Mathf.Max(1, s.WeeksTotal);
                return true;
            }
            return false;
        }

        public int O2Need()
        {
            if (Colonists <= 0) return 0;
            float factor = SuitOxygenDrainFactor;
            if (factor <= 0f) return 0;
            return Math.Max(1, (int)Math.Ceiling(Colonists * MainGameData.O2PerColonist * factor));
        }

        public double O2Runway()
        {
            int need = O2Need();
            return need <= 0 ? 1e9 : (double)Oxygen / need;
        }

        /// <summary>
        /// What the crew is doing, and each prologue goal against the number it needs.
        /// extraActivity is a live job the board does not store, such as a survey in progress.
        /// </summary>
        public string StatsText(string extraActivity = null)
        {
            var sb = new StringBuilder();
            if (ContractCancelled)
                sb.AppendLine(ContractMessage);
            else if (MainGameStep >= MainGameData.MainGameSteps)
            {
                sb.AppendLine(TerraformChapterActive
                    ? "The contract is held. Terraforming is underway."
                    : "Prologue complete. The contract is held.");
            }
            else
            {
                // Needs, crew, and the most urgent warnings first, so they show without scrolling.
                AppendColonyAtAGlance(sb);
                MainGameGuidance.AppendGuideBlock(sb, this);
            }

            AppendCivilizationSummary(sb);
            sb.AppendLine(MainGameEarthDependence.DetailBlock(this));
            sb.AppendLine(SupplyDropDetail());
            sb.AppendLine();
            AppendHazardSummary(sb);
            sb.AppendLine("COLONISTS");
            sb.Append(Colonists).Append(" people · ");
            sb.AppendLine(ColonistsWorking ? "working" : "stopped");
            sb.Append("Satisfaction ").Append(Satisfaction).Append(" · Faith ").Append(Faith);
            if (!ColonistsWorking)
                sb.Append(" · work resumes at ").Append(MainGameData.WorkThreshold);
            sb.AppendLine();
            if (ContractCancelled || MainGameStep >= MainGameData.MainGameSteps)
            {
                AppendNeedsSummary(sb);
                AppendRegolithSummary(sb);
                AppendCo2Summary(sb);
                AppendTechSummary(sb);
            }
            AppendNeedsAndRoster(sb);
            AppendCrewSkills(sb);
            AppendJobs(sb);
            sb.AppendLine();

            sb.AppendLine("LAST 7 DAYS");
            if (!string.IsNullOrEmpty(extraActivity))
                sb.AppendLine(extraActivity);
            if (Board.Sites.Count == 0 && string.IsNullOrEmpty(extraActivity))
                sb.AppendLine(ColonistsWorking ? "No build on the board." : "The crew is not working.");
            float weekFrac = MainGameTimeLapse.Instance != null
                ? MainGameTimeLapse.Instance.WeekProgress01
                : 0f;
            foreach (var site in Board.Sites)
            {
                string name = MainGameData.Get(site.Id).DisplayName;
                if (string.IsNullOrEmpty(name)) name = site.Id.ToString();
                bool crewed = SiteCrewOnSiteNow(site);
                string verb = !ColonistsWorking && !SiteWorksDuringStrike(site) ? "Waiting on" : crewed ? "Building" : SiteCrewAssigned(site) ? "Crew en route:" : "Needs crew:"; // HGW-233
                string left = SiteProgressText(site);
                sb.Append(verb).Append(' ').Append(name)
                    .Append(" · ").Append(left)
                    .AppendLine();
            }
            AppendOxygenWork(sb);
            sb.AppendLine(CurrentGoalLine());
            sb.AppendLine();

            sb.AppendLine("GOALS");
            sb.AppendLine(GoalMark(0) + " FIND ICE FIRST");
            sb.AppendLine(GoalMark(1) + " Drill ice within 3");
            sb.AppendLine(GoalMark(2) + " Power the Atmosphere Processor");
            sb.Append(GoalMark(3)).Append(" Beds ").Append(TotalBeds()).Append("/").Append(MainGameData.BedsGoal);
            if (ShuttleLandWeek >= 0 && !ShuttleLanded)
                sb.Append(" · shuttle in ").Append(SpanText(HoursUntilWeekMark(ShuttleLandWeek)));
            else if (ShuttleLanded)
                sb.Append(" · shuttle landed");
            sb.AppendLine();
            sb.AppendLine(GoalMark(4) + " Second ice drill");
            int aqDone = FinishedAquiferCount();
            int aqBuilding = 0;
            foreach (var site in Board.Sites)
                if (site.Id == MainGameBuildingId.Aquifer) aqBuilding++;
            if (aqDone > 0 || aqBuilding > 0)
            {
                sb.Append("  ").Append(aqDone).Append(" aquifer");
                if (aqDone != 1) sb.Append('s');
                sb.Append(" online");
                if (aqBuilding > 0)
                    sb.Append(", ").Append(aqBuilding).Append(" still building on the map");
                sb.AppendLine();
            }
            sb.AppendLine(GoalMark(5) + " " + StormGoalLine());
            sb.AppendLine();
            if (MainGameStep >= MainGameData.MainGameSteps)
            {
                AppendTerraformGoals(sb);
                sb.AppendLine();
            }

            int need = O2Need();
            double runway = O2Runway();
            string runwayStr = runway > 1000 ? "inf" : runway.ToString("0.0");
            sb.Append("Air ").Append(Oxygen).Append(" · need ").Append(MainGameColony.PerDay(need)).Append(" a day · ").Append(runway > 1000 ? "inf" : (runway * MainGameColonyTime.DaysPerWeek).ToString("0")).AppendLine(" days left");
            sb.Append("Ice ").Append(IceStock)
                .Append(" · Minerals ").Append(GetStock(MainGameResourceId.Minerals)).Append(" on hand");
            return sb.ToString();
        }

        void AppendOxygenWork(StringBuilder sb)
        {
            int processors = 0;
            int powered = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Oxygen || t.Broken) continue;
                processors++;
                if (IsPowered(t.Index)) powered++;
            }
            if (processors == 0) return;
            int iceUse = 0, airOut = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Oxygen || t.Broken) continue;
                if (!IsPowered(t.Index)) continue;
                iceUse += IceConsumedFor(t);
                airOut += OxygenProducedFor(t);
            }
            if (powered == 0)
            {
                sb.AppendLine(SolarDarkened
                    ? "Atmosphere Processor has no power. The ship battery is offline in the storm: it needs a Windmill or the Kilopower on its line."
                    : CableWorkPendingFor(MainGameBuildingId.Oxygen)
                        ? "Atmosphere Processor has no power yet. The cord crew is cabling it."
                        : "Atmosphere Processor has no power. Right-click it and choose Connect Power.");
                return;
            }
            sb.AppendLine(SolarDarkened
                ? "Storm power: a generator is feeding the Atmosphere Processor."
                : (HasGeneratorPath(FirstProcessorTile()) ? "Generator power is feeding the Atmosphere Processor." : "The ship battery is feeding the Atmosphere Processor."));
            if (!ColonistsWorking)
                sb.AppendLine("Atmosphere Processor is idle. The crew is not running it.");
            else if (IceStock < iceUse)
                sb.Append("Atmosphere Processor needs ").Append(iceUse)
                    .Append(" ice. Stock is ").Append(IceStock).AppendLine(".");
            else
                sb.Append("Atmosphere Processor will make ").Append(airOut)
                    .Append(" air from ").Append(iceUse).AppendLine(" ice.");
        }

        string CurrentGoalLine()
        {
            switch (MainGameStep)
            {
                case 0: return "The crew needs a surveyed ice deposit.";
                case 1: return "The drill has to sit within 3 tiles of that ice.";
                case 2: return "The Atmosphere Processor has to be powered and fed ice.";
                case 3: return "The shuttle needs " + MainGameData.BedsGoal + " beds. " + TotalBeds() + " are ready.";
                case 4: return "A second drill has to reach a new ice deposit.";
                case 5: return Oxygen > 0
                    ? "Keep the air above zero until the storm passes."
                    : "The air is gone.";
                default: return TerraformChapterActive ? TerraformObjectiveText() : "The contract is held.";
            }
        }

        string StormGoalLine()
        {
            if (MainGameStep > 5) return "Held air through the storm";
            if (StormLandWeek < 0) return "Hold air through the storm";
            if (!DustStormActive && Week < StormLandWeek)
                return "Hold air through the storm · in " + SpanText(HoursUntilWeekMark(StormLandWeek));
            return "Hold air through the storm · " + SpanText(HoursUntilWeekMark(StormLandWeek + MainGameData.MainGameStormWeeks))
                + " to go · air " + Oxygen;
        }

        string GoalMark(int step)
        {
            if (MainGameStep > step || MainGameStep >= MainGameData.MainGameSteps) return "[OK]";
            if (MainGameStep == step) return ">";
            return "·";
        }

        public int TotalBeds()
        {
            int beds = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                if (t.Building == MainGameBuildingId.Habitat && !IsPowered(t.Index)) continue; // a dark dome is not livable (30 kW)
                beds += BedsFor(t);
            }
            return beds;
        }

        /// <summary>Beds with no upgrade bonus. Step 3 still uses this so one upgraded dome cannot skip the beds goal.</summary>
        public int BaseBeds()
        {
            int beds = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                if (t.Building == MainGameBuildingId.Habitat && !IsPowered(t.Index)) continue;
                beds += t.Building == MainGameBuildingId.CommandPost ? ShipBunks() : MainGameData.Get(t.Building).Beds;
            }
            return beds;
        }

        public bool IsPowered(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return false;
            var b = Board.At(tile).Building;
            if (b == MainGameBuildingId.None) return false;
            var info = MainGameData.Get(b);
            if (!info.NeedsPower) return true;
            // kW grid (MainGameShipBattery.cs): hooked up to a source with room for its load.
            return PoweredBySolve(tile);
        }

        /// <summary>
        /// Part C (2026-12-11): 1 when <paramref name="id"/> needs a build site, 0 for an instant pad. The real timer is
        /// <see cref="CrewHoursForJob"/>; there is no haul penalty (builders walk out in real time).
        /// </summary>
        public int WeeksForJob(MainGameBuildingId id, int tile) =>
            MainGameData.CrewHoursFor(id) > 0f ? ApplyFasterBuild(Math.Max(1, MainGameData.Get(id).BuildWeeks)) : 0;

        /// <summary>Crew-hours a new job needs: Materials x 2 + 8, less with Faster Build.</summary>
        public float CrewHoursForJob(MainGameBuildingId id) => ApplyFasterBuildHours(MainGameData.CrewHoursFor(id));

        /// <summary>Faster Build: builds need <see cref="MainGameData.FasterBuildCrewHoursMult"/> of their crew-hours.</summary>
        public float ApplyFasterBuildHours(float crewHours)
        {
            if (crewHours <= 0f) return 0f;
            if (Research != null && Research.IsUnlocked(MainGameResearchId.FasterBuild))
                return Math.Max(1f, (float)Math.Round(crewHours * MainGameData.FasterBuildCrewHoursMult));
            return crewHours;
        }

        /// <summary>Crew-hours a pad gains each work hour: one per builder on it (at least 1 once crewed).</summary>
        public int SiteCrewRate(MainGameSite site) =>
            site == null ? 0 : Math.Max(1, CountCrew(site.Tile, ColonistState.Building));

        /// <summary>"1 workday 4 h of work left" — wall-clock work time with the crew on (or due on) the pad.</summary>
        public string SiteProgressText(MainGameSite site)
        {
            if (site == null) return "";
            float left = SiteWorkHoursTotal(site) - site.WorkHours;
            if (left <= 0.05f) return "finishing";
            int crew = Math.Max(1, Math.Max(CountCrew(site.Tile, ColonistState.Building), BuildCrewSizeForSite(site)));
            if (DustStormActive) // outdoor builds run at 0.5x in a dust storm
                return $"{MainGameWorkday.WorkLeftText(left / crew / OutdoorStormBuildMult)} of work left · dust storm: 0.5x";
            return $"{MainGameWorkday.WorkLeftText(left / crew)} of work left";
        }

        /// <summary>Progress text for the second aquifer, or null.</summary>
        public string SecondAquiferProgressText()
        {
            foreach (var s in Board.Sites)
                if (s.Id == MainGameBuildingId.Aquifer && ReachesNewIce(s.Tile)) return SiteProgressText(s);
            return null;
        }

        /// <summary>FasterBuild: −1 week when unlocked; leave 0 instant jobs alone; otherwise clamp ≥ 1.</summary>
        public int ApplyFasterBuild(int weeks)
        {
            if (weeks <= 0) return 0;
            if (Research != null && Research.IsUnlocked(MainGameResearchId.FasterBuild))
                return Math.Max(1, weeks - 1);
            return weeks;
        }

        /// <summary>
        /// Connected power BFS. MainGame: 2-tile reach by default (3 with Longer Power Reach).
        /// Camp powers consumers until the dust storm; during storm only
        /// non-solar generators count as sources.
        /// </summary>
        bool HasPowerPath(int startTile)
        {
            if (Board.At(startTile).Building == MainGameBuildingId.CommandPost) return ShipRoomsPoweredBySolve();
            return PoweredBySolve(startTile);
        }

        bool HasPowerPathOld(int startTile)
        {
            int reach = 2;
            if (Research != null && Research.IsUnlocked(MainGameResearchId.LongerPowerReach))
                reach = 3;
            var q = new Queue<int>();
            var seen = new HashSet<int>();
            q.Enqueue(startTile);
            seen.Add(startTile);
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                var curB = Board.At(cur).Building;
                if (curB == MainGameBuildingId.None || Board.At(cur).Broken) continue;
                if (IsEnergySource(cur)) return true;
                foreach (var t in Board.Tiles)
                {
                    if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                    if (seen.Contains(t.Index)) continue;
                    if (Dist(cur, t.Index) > reach) continue;
                    // Under-construction sites do not conduct yet.
                    bool building = false;
                    foreach (var s in Board.Sites)
                        if (s.Tile == t.Index) { building = true; break; }
                    if (building) continue;
                    seen.Add(t.Index);
                    q.Enqueue(t.Index);
                }
            }
            return false;
        }

        bool IsEnergySource(int tile)
        {
            var b = Board.At(tile).Building;
            if (b == MainGameBuildingId.Solar && SolarDarkened)
                return false;
            // PowerFor: upgrades count, and a scrammed reactor (PK 32 (b)) makes nothing.
            if (b != MainGameBuildingId.None && PowerFor(Board.At(tile)) > 0)
                return true;
            // Camp is a virtual source until the storm, and only while the Starship battery has charge (Brian t261u).
            return ShipBatteryOnline;
        }

        public bool AquiferReachesIce(int aquiferTile)
        {
            foreach (var t in Board.Tiles)
            {
                if (!t.Revealed || t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (Dist(aquiferTile, t.Index) <= MainGameData.HarvestRange) return true;
            }
            return false;
        }

        /// <summary>Empty build hex beside ice (prefer adjacent) where an aquifer may sit (ignores mineral stock).</summary>
        public bool TryFindAquiferPadNearIce(int iceTile, out int padTile) =>
            TryFindAquiferPadScored(iceTile, CanPlaceAquiferPad, out padTile);

        /// <summary>Suggest pad for reveal ghost — geometry only (no step-4 reach / unlock gates).</summary>
        public bool TryFindAquiferPadNearIceForGhost(int iceTile, out int padTile) =>
            TryFindAquiferPadScored(iceTile, pad => CanSuggestAquiferPadTile(pad, iceTile), out padTile);

        bool TryFindAquiferPadScored(int iceTile, System.Func<int, bool> padOk, out int padTile)
        {
            padTile = -1;
            if (iceTile < 0 || iceTile >= Board.Tiles.Count) return false;

            var ctrl = MainGameController.Instance;
            if (ctrl == null || !ctrl.TryGetCell(iceTile, out Vector2Int iceCell))
                return false;
            float iceY = ColonyTileGrid.SampleGroundY(ColonyTileGrid.CellToWorld(iceCell, 0f));

            int bestScore = int.MaxValue;
            for (int ring = 1; ring <= MainGameData.HarvestRange; ring++)
            {
                // Walk the hexes of the ring, not just the board's registered tiles: the board only holds cells that already
                // carry a deposit, site or building, so the old scan could only ever offer a hex hiding another deposit
                // (Brian t466u). TryGetTileIndex registers a plain empty hex on demand.
                foreach (Vector2Int ringCell in ColonyTileGrid.HexRing(iceCell, ring))
                {
                    if (!ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorld(ringCell, 0f), out int i)) continue;
                    if (i < 0 || i >= Board.Tiles.Count || Dist(iceTile, i) > MainGameData.HarvestRange) continue;
                    if (!padOk(i)) continue;
                    if (!ctrl.TryGetCell(i, out Vector2Int padCell)) continue;
                    float padY = ColonyTileGrid.SampleGroundY(ColonyTileGrid.CellToWorld(padCell, 0f));
                    int iceDelta = Mathf.RoundToInt(Mathf.Abs(padY - iceY) * 25f);
                    int localSlope = Mathf.RoundToInt(ColonyTileGrid.HexLocalSlopeMeters(padCell) * 40f);
                    int score = ring * 1000 + iceDelta * 2 + localSlope * 3;
                    if (score >= bestScore) continue;
                    bestScore = score;
                    padTile = i;
                }
            }
            return padTile >= 0;
        }

        static bool CanSuggestAquiferPadTile(int padTile, int iceTile)
        {
            var colony = MainGameController.Instance?.Colony;
            return colony != null && colony.CanSuggestAquiferPad(padTile, iceTile);
        }

        /// <summary>
        /// A hex the Ice Aquifer ghost may sit on. Geometry plus the tile rules that placement itself checks first: the ghost
        /// used to land on a hex that still hid another deposit, and building on it answered "Survey this spot first"
        /// (Brian t466u).
        /// </summary>
        public bool CanSuggestAquiferPad(int padTile, int iceTile)
        {
            if (padTile < 0 || iceTile < 0 || padTile >= Board.Tiles.Count || iceTile >= Board.Tiles.Count) return false;
            var cell = Board.At(padTile);
            foreach (var s in Board.Sites)
            {
                if (s.Tile == padTile) return false;
            }
            if (cell.Building != MainGameBuildingId.None) return false;
            if (cell.Feature == MainGameFeature.Ice || cell.Feature == MainGameFeature.Glacier) return false;
            if (IsUnsurveyedPadOrDeposit(padTile) || IsCableRouteTile(padTile)) return false;
            if (HullBlocked != null && HullBlocked(padTile)) return false;
            if (StarshipClearanceBlocked != null && StarshipClearanceBlocked(padTile)) return false;
            return Dist(padTile, iceTile) <= MainGameData.HarvestRange;
        }

        /// <summary>Tile rules for an aquifer pad (no mineral check — hand UI shows cost).</summary>
        public bool CanPlaceAquiferPad(int tile)
        {
            var cell = Board.At(tile);
            if (cell.Building != MainGameBuildingId.None || SiteOnTile(tile)) return false;
            if (!Unlocked.Contains(MainGameBuildingId.Aquifer)) return false;
            if (cell.Feature == MainGameFeature.Ice || cell.Feature == MainGameFeature.Glacier) return false;
            if (IsUnsurveyedPadOrDeposit(tile) || IsCableRouteTile(tile)) return false;
            if (HullBlocked != null && HullBlocked(tile)) return false;
            if (StarshipClearanceBlocked != null && StarshipClearanceBlocked(tile)) return false;
            if (ExtraAquiferHeldByProgression()) return false;
            if (!HasIceInHarvestRange(tile)) return false;
            if (AquiferDepositTakenReason(tile).Length > 0) return false;
            if (SecondIceSurveyOpen && !SecondIceDrill())
            {
                if (!SecondIceObjectiveFound) return false;
                if (SecondIceTargetTile() >= 0 && !ReachesNewIce(tile)) return false;
            }
            return true;
        }

        /// <summary>
        /// HGW-318 (Brian 2026-12-24): true when a Water Ice Aquifer could legally go on some hex right now, i.e. there is a
        /// surveyed ice deposit with no aquifer yet and the second ice is not still waiting on its survey. Used by the
        /// water early-warning card and event-card building checks so the aquifer is never offered before it can be placed.
        /// </summary>
        // Per-frame memo: the hand rebuild asks this several times per frame; the full-board scan runs once.
        int openAquiferDepositFrame = -1;
        bool openAquiferDepositValue;

        public bool HasOpenSurveyedAquiferDeposit()
        {
            if (!Unlocked.Contains(MainGameBuildingId.Aquifer)) return false;
            if (Application.isPlaying && openAquiferDepositFrame == Time.frameCount)
                return openAquiferDepositValue;
            bool result = false;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                if (CanPlaceAquiferPad(i))
                {
                    result = true;
                    break;
                }
            }
            openAquiferDepositFrame = Time.frameCount;
            openAquiferDepositValue = result;
            return result;
        }

        /// <summary>
        /// Brian 2026-12-24 ("hide being able to build another aquifer ... first. Everything has to proceed in order."):
        /// once a Water Ice Aquifer is built or building, another one waits until step 4, when surveying the next ice is
        /// on the main track. The first aquifer (none built or building yet) is never gated.
        /// </summary>
        public bool ExtraAquiferHeldByProgression() =>
            !SecondIceSurveyOpen && (FinishedAquiferCount() > 0 || AquiferUnderConstruction() || AnyAquiferTile());

        bool AnyAquiferTile()
        {
            foreach (var t in Board.Tiles)
                if (t.Building == MainGameBuildingId.Aquifer) return true;
            return false;
        }

        /// <summary>Hand filter: hide the Water Ice Aquifer card once one exists and no open surveyed deposit can take another.</summary>
        public bool ExtraAquiferCardHidden() =>
            (FinishedAquiferCount() > 0 || AquiferUnderConstruction() || AnyAquiferTile()) && !HasOpenSurveyedAquiferDeposit();

        public const string ExtraAquiferHeldReason = "Not yet: finish your current objective first";

        /// <summary>HGW-318: a Water Ice Aquifer is under construction anywhere on the board.</summary>
        public bool AquiferUnderConstruction()
        {
            foreach (var site in Board.Sites)
                if (site.Id == MainGameBuildingId.Aquifer) return true;
            return false;
        }

        public int NearestRevealedIceTile(int fromTile)
        {
            int best = -1;
            int bestD = int.MaxValue;
            foreach (var t in Board.Tiles)
            {
                if (!t.Revealed || t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                int d = Dist(fromTile, t.Index);
                if (d >= bestD) continue;
                bestD = d;
                best = t.Index;
            }
            return best;
        }

        void SettleSites(List<string> log, bool advance)
        {
            for (int i = Board.Sites.Count - 1; i >= 0; i--)
            {
                var s = Board.Sites[i];
                if (IsSiteWaitingForPrint(s)) continue;
                // A pad advances only with a full crew on it.
                if (!SiteCrewed(s))
                {
                    if (advance && SiteCrewAssigned(s))
                        log?.Add($"{MainGameData.Get(s.Id).DisplayName} waited — the crew is still walking out.");
                    else if (advance)
                    {
                        string need = SiteWaitingFor(s.Tile);
                        log?.Add(string.IsNullOrEmpty(need)
                            ? $"{MainGameData.Get(s.Id).DisplayName} waited — no crew free."
                            : $"{MainGameData.Get(s.Id).DisplayName} waited — needs {need}.");
                    }
                    continue;
                }
                // The weekly lump model (unit-test colonies only; the game always runs the real-time clock, where pads
                // finish on crew-hours in TickHour) keeps its legacy week count.
                if (advance) s.WeeksDone++;
                if (s.WeeksDone < s.WeeksTotal) continue;
                CompleteSite(s, log);
            }

            if (MainGameStep == 4 && SecondIceDrill())
                StoryCheck(log);
        }

        void CompleteSite(MainGameSite s, List<string> log)
        {
            if (s == null) return;
            Board.At(s.Tile).Building = s.Id;
            StampNewBuildingEra(Board.At(s.Tile));
            log?.Add($"Completed {MainGameData.Get(s.Id).DisplayName}");
            BeginGhgCommissioning(s.Id, log);
            Board.Sites.RemoveAll(x => x.Tile == s.Tile);
            MainGameConstruction.CompleteVisualAtTile(s.Tile);
            if (s.Id != MainGameBuildingId.CommandPost && MainGameController.Instance != null
                && MainGameController.Instance.TryGetCell(s.Tile, out var cell))
                MainGameCampLights.EnsurePadLight(s.Tile, ColonyTileGrid.CellToWorldOnGround(cell));
            TryAutoCableOnFinished(s.Tile, log);
        }

        /// <summary>Time-lapse reached 100% before the next End Week — match board state to the pad.</summary>
        public bool TryCompleteSiteFromConstruction(int tile)
        {
            for (int i = 0; i < Board.Sites.Count; i++)
            {
                var s = Board.Sites[i];
                if (s.Tile != tile) continue;
                if (!SiteCrewed(s)) return false;
                CompleteSite(s, null);
                // Freed builders claim the next waiting pad right away.
                AssignJobs(null);
                return true;
            }
            return false;
        }

        int rtWasteForWeek, rtOverWasteForWeek;

        public List<string> EndWeek()
        {
            var log = new List<string>();
            if (ContractCancelled)
            {
                log.Add(ContractMessage);
                return log;
            }
            if (MainGameStep >= MainGameData.MainGameSteps && !TerraformChapterActive)
            {
                Week++;
                log.Add("Prologue complete");
                return log;
            }

            // PK item 44: on the real-time clock nothing is settled in a weekly lump; the 7-day mark only reports.
            if (RealtimeClock) return EndWeekRealtime();

            // PK item 37: in real-time mode life support already ran hour by hour this week.
            bool rtAirCrit = false, rtProc = false;
            if (RealtimeClock)
                TakeRealtimeWeek(log, out rtAirCrit, out rtProc, out rtWasteForWeek, out rtOverWasteForWeek);
            else
            {
                IceHarvestedThisWeek = 0;
                AirProducedThisWeek = 0;
            }
            ResetRegolithWeek();
            ResetCo2Week();
            ResetSabatierWeek();
            bool crewWorking = ColonistsWorking;
            bool processorProducedThisWeek = false;
            if (!crewWorking)
                log.Add("Colonists stopped. Satisfaction is too low to work.");

            // 0) Idle colonists claim jobs (life support, latest order, construction, research).
            AssignJobs(log);

            // 1) Advance sites when the crew is working. A closer finished building shortens the haul mid-job.
            // Card hazards: a solar radiation storm keeps crews indoors (no construction, no repairs) this shift.
            if (crewWorking && OutdoorWorkPaused && Board.Sites.Count > 0)
                log.Add(CampFlooded ? "Construction paused — the camp is under flood water." : "Construction paused — crews are sheltering from the solar radiation storm.");
            SettleSites(log, advance: !RealtimeClock && crewWorking && !OutdoorWorkPaused);
            SettleSites(log, advance: false);
            TickCableJob(log, crewWorking);
            SettleRepairs(log, crewWorking && !RealtimeClock);
            // Part C: in real-time mode ship fits and repairs advance hour by hour (TickHour); End Week only settles.
            TickHydroRack(log, advance: !RealtimeClock && crewWorking && !OutdoorWorkPaused);
            TickCrewQuarters(log, advance: !RealtimeClock && crewWorking && !OutdoorWorkPaused);
            TickWorkshop(log, advance: !RealtimeClock && crewWorking && !OutdoorWorkPaused);
            // PK 32 (b): reactor restarts, rare dust-storm scrams, caution-ring morale.
            SettleReactors(log, crewWorking);

            if (crewWorking)
            {
                // 2) Harvest ice from aquifers (real-time mode: hourly, MainGameRealtimeClock)
                foreach (var t in Board.Tiles)
                {
                    if (RealtimeClock) break;
                    if (t.Building != MainGameBuildingId.Aquifer || t.Broken) continue;
                    if (!IsPowered(t.Index)) { log.Add("Ice Aquifer unpowered"); continue; }
                    int gained = 0;
                    bool hasDepletedIce = false;
                    int cap = MainGameData.Get(MainGameBuildingId.Aquifer).IceHarvestPerWeek;
                    if (t.Bypassed) cap /= 2; // breakdown decision events: jury-rigged, half output
                    foreach (var ice in Board.Tiles)
                    {
                        if (!ice.Revealed) continue;
                        if (ice.Feature != MainGameFeature.Ice && ice.Feature != MainGameFeature.Glacier) continue;
                        if (Dist(t.Index, ice.Index) > MainGameData.HarvestRange) continue;
                        if (ice.DepositLeft <= 0) { hasDepletedIce = true; continue; }
                        int take = Math.Min(cap - gained, ice.DepositLeft);
                        ice.DepositLeft -= take;
                        gained += take;
                        if (gained >= cap) break;
                    }
                    if (gained < cap && hasDepletedIce)
                    {
                        gained = cap;
                    }
                    IceStock += gained;
                    IceHarvestedThisWeek += gained;
                }

                // 2b) Typed mines on uncovered deposits (individual stocks, not Materials).
                foreach (var (type, take) in mineSources)
                {
                    if (take == null) continue;
                    int gained = take(MineHarvestWanted(type));
                    if (gained <= 0) continue;
                    CreditMineOutput(type, gained);
                    log.Add($"+{gained} {MainGameResourceIdUtil.ToTypeName(type)} from mine");
                }

                // 3) Oxygen processors
                foreach (var t in Board.Tiles)
                {
                    if (RealtimeClock) break;
                    if (t.Building != MainGameBuildingId.Oxygen || t.Broken) continue;
                    if (!IsPowered(t.Index)) { log.Add("Atmosphere Processor unpowered"); continue; }
                    int iceUse = IceConsumedFor(t);
                    if (IceStock < iceUse) { log.Add("Atmosphere Processor starved for ice"); continue; }
                    IceStock -= iceUse;
                    int air = OxygenProducedFor(t);
                    Oxygen += air;
                    AirProducedThisWeek += air;
                    processorProducedThisWeek = true;
                    log.Add($"+{air} air. Colonists ran the Atmosphere Processor.");
                }

                // 3b) Regolith Processors (PK 25 (a)): powered and staffed, a small steady Materials and iron yield.
                SettleRegolithProcessors(log);
                // 3c) CO2 Collectors (PK 25 (b)): powered and staffed, CO2 from the thin air into the CO2 stock.
                SettleCo2Collectors(log);
                SettleSabatierPlants(log);
            }

            // 4) Breathe (real-time mode: hourly)
            if (RealtimeClock) processorProducedThisWeek = rtProc;
            int need = O2Need();
            int breathed = RealtimeClock ? need : Math.Min(need, Oxygen);
            if (!RealtimeClock) Oxygen -= breathed;
            bool airCritical = RealtimeClock ? rtAirCrit : breathed < need;
            if (airCritical && !RealtimeClock)
            {
                log.Add("AIR CRITICAL: not enough oxygen");
                MainGameRadioChatter.OnLowAir(this);
            }

            // 4b) Daily needs: food, a day off, waste (counted per colony day). Fatigue, rest, sickness.
            SettleNeeds(log, crewWorking);

            // 4c) Starship battery (Brian t261u): drain for the buildings it powered this week; no drain in a storm.
            SettleShipBattery(log);

            // 5) Shuttle
            if (!ShuttleLanded && ShuttleLandWeek >= 0 && Week + 1 >= ShuttleLandWeek)
            {
                ShuttleLanded = true;
                AddShuttleColonists(MainGameData.MainGameShuttleSize);
                log.Add($"{MainGameData.MainGameShuttleSize} colonists landed");
                MainGameRadioChatter.OnShuttleLanded(this, MainGameData.MainGameShuttleSize);
            }

            ArriveRequestedCrew(log);

            // 5b) PK Phase 2 orbital supply drop from Earth (MainGameSupplyDrops.cs; Brian t638u).
            LandSupplyDrop(log);

            // 6) Storm start (PK 54 part 1: prologue storm only, never after step 5)
            if (MainGameStep <= 5 && StormLandWeek >= 0 && !DustStormActive && StormLandWeek - Week <= 3 && Week + 1 < StormLandWeek)
                MainGameRadioChatter.OnDustStormIncoming(this);
            if (MainGameStep <= 5 && StormLandWeek >= 0 && Week + 1 >= StormLandWeek)
            {
                bool stormArrived = !DustStormActive;
                DustStormActive = true;
                if (stormArrived) MainGameRadioChatter.OnDustStormHere(this);
            }

            // Camp→grid energy pool refills after storm flags (storm darkens camp gen).
            RefillEnergy();

            // 7) Research progresses each End Week (independent of crew work).
            // Curious researchers (item 13) can take a shift off the project.
            Research?.AddCuriosityProgress(CuriosityResearchBonus());
            // PK 26: points from the field bench plus Science Labs; finished nodes put their buildings in the hand.
            TickResearch(log);

            // 8) Advance week
            Week++;

            ApplySatisfaction(airCritical);
            ApplyFaith(airCritical, processorProducedThisWeek);
            // Freed and rested colonists claim jobs for the coming week.
            AssignJobs(log);
            // Brian 2026-12-23: the loss conditions work in every stage, not only the prologue, until Mars is a living planet.
            if (!LivingPlanetWon)
            {
                if (Satisfaction <= 0)
                    CancelContract("The corporation cancelled the contract. Colonist satisfaction is too low.");
                else if (Faith <= 0 && !TryExtendContractForAirReserves(need, log))
                    CancelContract("The corporation lost faith in this mission and cancelled the contract.");
            }

            if (ContractCancelled)
            {
                log.Add(ContractMessage);
                stepMarked = MainGameStep;
                MainGameRadioChatter.OnWeekLog(this, log);
                return log;
            }

            stormGraceEndOfWeekPass = true;
            try { StoryCheck(log); }
            finally { stormGraceEndOfWeekPass = false; }
            stepMarked = MainGameStep;
            if (TerraformChapterActive)
            {
                TickTerraform(log);
                TickHazards(log);
                // PK t606u: Hellas flood in the camp view, then soft ground after the thaw (MainGameThawGround.cs).
                TickCampGround(log);
                // PK t603u: Earth Dependence deadline, warning, then cancel (MainGameDependenceContract.cs).
                RunDependenceContract(log);
                CheckWarmingDeadline(log); // Slice 1: 100-year warming deadline to 0 C
            }

            if (Oxygen <= 0 && !LivingPlanetWon)
            {
                CancelContract("The corporation cancelled the contract. The mission ran out of air.");
                log.Add(ContractMessage);
            }
            // Early warnings for the coming week, while there is still time to act.
            if (!ContractCancelled)
                AppendHeadsUp(log);
            MainGameRadioChatter.OnWeekLog(this, log);
            return log;
        }

        void ApplySatisfaction(bool airCritical)
        {
            // Colony-wide rules apply to every colonist; personal needs (hunger, day off, waste) were queued in SettleNeeds.
            int delta = 0;
            if (airCritical)
                delta -= MainGameData.AirCriticalSatisfactionLoss;
            if (ShuttleLanded && TotalBeds() < Colonists)
                delta -= MainGameData.UnhousedSatisfactionLoss;
            bool bedsCovered = !ShuttleLanded || TotalBeds() >= Colonists;
            // Brian 2026-12-23: hungry colonists are not "needs met", so the +8 no longer cancels the hunger loss
            // and a starving colony's morale keeps falling to 0 (it sat at Satisfaction 1 for weeks with 0 rations).
            bool anyoneHungry = false;
            foreach (var c in Roster) if (c.Hungry) { anyoneHungry = true; break; }
            if (!airCritical && bedsCovered && !anyoneHungry)
                delta += MainGameData.NeedsMetSatisfactionGain + RealisticHeaterComfort();
            // Temperament and Sociability (item 13) adjust each colonist's own pending morale.
            ApplyAttributeMoods();
            // Satisfaction = average colonist morale (each clamped 0–100). PK item 44: a weekly amount, sliced per day.
            ApplyMoraleAndRecompute(Slice("sat", delta));
        }

        void ApplyFaith(bool airCritical, bool processorProducedThisWeek)
        {
            // PK item 44: a step finished since the last settle pays its full bonus once; the steady/quiet and deadline
            // amounts are weekly rates, sliced per day on the real-time clock.
            int delta = 0;
            if (MainGameStep != stepMarked)
                Faith += MainGameData.StepAdvancedFaithGain;
            else if (MainGameStep < MainGameData.MainGameSteps && StepIsComplete(MainGameStep))
                delta += MainGameData.StepAdvancedFaithGain;
            else if (HadSteadyWeek(airCritical, processorProducedThisWeek))
                delta += MainGameData.SteadyWeekFaithGain;
            else if (!(MainGameStep == 4 && !SecondIceDrill()))
                delta -= MainGameData.QuietWeekFaithLoss;

            int window = MainGameData.DeadlinePressureWeeks;
            if (ShuttleLandWeek >= 0 && !ShuttleLanded
                && ShuttleLandWeek - Week <= window
                && TotalBeds() < MainGameData.BedsGoal)
                delta -= MainGameData.DeadlineFaithLoss;
            if (StormLandWeek >= 0
                && StormLandWeek - Week <= window
                && !PowerBesideOxygen())
                delta -= MainGameData.DeadlineFaithLoss;
            if (commonsFaithGain != 0)
            {
                delta += commonsFaithGain;
                commonsFaithGain = 0;
            }
            Faith = Math.Clamp(Faith + Slice("faith", delta), 0, 100);
        }

        /// <summary>Weekly life-support win without a story beat — builds corporation faith back.</summary>
        bool HadSteadyWeek(bool airCritical, bool processorProducedThisWeek)
        {
            if (!ColonistsWorking || airCritical) return false;
            bool bedsOk = !ShuttleLanded || TotalBeds() >= Colonists;
            if (!bedsOk) return false;
            if (processorProducedThisWeek) return true;
            return O2Runway() >= 2.0;
        }

        /// <summary>Enough stored air + working crew: auditor extends instead of cancelling at 0 Faith.</summary>
        bool TryExtendContractForAirReserves(int weeklyNeed, List<string> log)
        {
            int reserve = MainGameData.AirReserveFaithExtensionThreshold(weeklyNeed);
            if (Oxygen < reserve || Satisfaction < MainGameData.WorkThreshold)
                return false;
            Faith = MainGameData.FaithRecoveryFloor;
            log.Add(
                $"Corporation holds the contract: {Oxygen} air in reserve (target {reserve}). "
                + $"Faith reset to {Faith} — keep life-support and storm objectives on track.");
            return true;
        }

        void CancelContract(string message)
        {
            ContractCancelled = true;
            ContractMessage = message;
        }

        int FirstProcessorTile()
        {
            foreach (var t in Board.Tiles)
                if (t.Building == MainGameBuildingId.Oxygen && !t.Broken && IsPowered(t.Index)) return t.Index;
            return -1;
        }

        /// <summary>kW grid: a processor shares a grid with a running generator (cabled, or the generator beside it).</summary>
        public bool PowerBesideOxygen()
        {
            foreach (var oxygen in Board.Tiles)
            {
                if (oxygen.Building != MainGameBuildingId.Oxygen || oxygen.Broken) continue;
                if (HasGeneratorPath(oxygen.Index)) return true;
            }
            return false;
        }

        public bool PowerBesideOxygenOld()
        {
            int reach = 2;
            foreach (var oxygen in Board.Tiles)
            {
                if (oxygen.Building != MainGameBuildingId.Oxygen || oxygen.Broken) continue;
                foreach (var plant in Board.Tiles)
                {
                    if (plant.Building == MainGameBuildingId.None || plant.Broken) continue;
                    if (plant.Building == MainGameBuildingId.Solar && SolarDarkened) continue;
                    if (MainGameData.Get(plant.Building).PowerOutput <= 0) continue;
                    if (plant.ScramLeft > 0 && IsReactor(plant.Building)) continue;
                    if (Dist(oxygen.Index, plant.Index) <= reach) return true;
                }
                // PK 32 (b), Brian t81u: a connected source (through cables and finished buildings) counts too.
                if (HasGeneratorPath(oxygen.Index)) return true;
            }
            return false;
        }

        bool StepIsComplete(int step) => step switch
        {
            0 => AnyRevealedIce(),
            1 => AnyCompleteAquiferReachingIce(),
            2 => AnyPoweredOxygen(),
            3 => BaseBeds() >= MainGameData.BedsGoal,
            4 => SecondIceDrill(),
            5 => StormLandWeek >= 0
                && Week >= StormLandWeek + MainGameData.MainGameStormWeeks
                && Oxygen > 0,
            _ => false
        };

        public void StoryCheck(List<string> log)
        {
            log ??= new List<string>();
            // Re-attach finished mines after step 2 as well: a save loaded at step 3 or later never rebound its
            // Deep-Core, so the mine produced no Materials and a second Crew Quarters (8 Materials) stayed out of reach.
            if (MainGameStep >= 2 && !(MainGameController.Instance != null && MainGameController.Instance.SkipStoryMineRebind))
                MainGameMineExtractor.RebindFinishedMines();
            bool advanced;
            do
            {
                advanced = false;
                switch (MainGameStep)
                {
                    case 0:
                        if (StepIsComplete(0))
                        {
                            if (Board.FirstIceTiles.Count == 0)
                                PopulateFirstIceTiles();
                            Unlocked.Add(MainGameBuildingId.Aquifer);
                            // Brian 2026-12-08: the Atmosphere Processor unlocks with the Ice Aquifer when ice is found.
                            Unlocked.Add(MainGameBuildingId.Oxygen);
                            MainGameStep = 1;
                            log.Add(MainGameGuidance.StepAdvancedNarration(MainGameStep));
                            advanced = true;
                        }
                        break;
                    case 1:
                        if (StepIsComplete(1))
                        {
                            Unlocked.Add(MainGameBuildingId.Oxygen);
                            MainGameStep = 2;
                            EnqueueUpgradeJuncture("prologue:2");
                            log.Add(MainGameGuidance.StepAdvancedNarration(MainGameStep));
                            advanced = true;
                        }
                        break;
                    case 2:
                        if (StepIsComplete(2))
                        {
                            if (!HasFinishedMaterialsMine())
                            {
                                MainGameController.Instance?.EnsureMaterialsSurveyTarget();
                                break;
                            }
                            Unlocked.Add(MainGameBuildingId.Habitat);
                            Unlocked.Add(MainGameBuildingId.WasteRecycler); // PK item 67: with the Habitat Domes, before the shuttle crew arrives
                            if (ShuttleLandWeek < 0)
                                ShuttleLandWeek = Week + MainGameData.MainGameShuttleWeeks;
                            MainGameStep = 3;
                            EnqueueUpgradeJuncture("prologue:3");
                            log.Add(MainGameGuidance.StepAdvancedNarration(MainGameStep));
                            advanced = true;
                        }
                        break;
                    case 3:
                        if (StepIsComplete(3))
                        {
                            Unlocked.Add(MainGameBuildingId.Solar);
                            Unlocked.Add(MainGameBuildingId.WindTurbine);
                            // Colonist needs: food and day-off buildings once the shuttle beds are ready.
                            Unlocked.Add(MainGameBuildingId.Greenhouse);
                            Unlocked.Add(MainGameBuildingId.Commons);
                            // PK 26: the Regolith Processor and CO2 Collector now come from research (Regolith
                            // Processing; Sabatier Fuel). Brian 2026-12-16 (t690u): the Science Lab card opens here, no research.
                            Unlocked.Add(MainGameBuildingId.ScienceLab);
                            MainGameStep = 4;
                            EnqueueUpgradeJuncture("prologue:4");
                            log.Add(MainGameGuidance.StepAdvancedNarration(MainGameStep));
                            // Ensure a second hidden ice pad exists for the drone objective.
                            MainGameController.Instance?.EnsureSecondIceSurveyTarget();
                            RefreshSecondIceTiles();
                            advanced = true;
                        }
                        break;
                    case 4:
                        if (StepIsComplete(4))
                        {
                            if (!PowerBesideOxygen())
                            {
                                // Brian t294u: never cancel on the spot. While a way to power the processor is still open the
                                // player stays on this step; with none open they get a warning and one more week.
                                RunStormPowerGrace(log);
                                break;
                            }
                            StormPowerGraceLeft = -1;
                            if (StormLandWeek < 0)
                                StormLandWeek = Week + MainGameData.MainGameStormWeeks;
                            MainGameStep = 5;
                            EnqueueUpgradeJuncture("prologue:5");
                            log.Add(MainGameGuidance.StepAdvancedNarration(MainGameStep));
                            advanced = true;
                        }
                        break;
                    case 5:
                        if (StepIsComplete(5))
                        {
                            DustStormActive = false;
                            // PK 54 part 1: the prologue storm is over; forget its landing week so it never restarts.
                            StormLandWeek = -1;
                            MainGameStep = 6;
                            EnqueueUpgradeJuncture("prologue:6");
                            log.Add(MainGameGuidance.StepAdvancedNarration(MainGameStep));
                            advanced = true;
                        }
                        break;
                }
            } while (advanced && MainGameStep < MainGameData.MainGameSteps);
        }

        bool SiteOnTile(int tile)
        {
            foreach (var s in Board.Sites)
            {
                if (s.Tile == tile) return true;
            }
            return false;
        }

        public bool HasIceInHarvestRange(int tile)
        {
            foreach (var t in Board.Tiles)
            {
                if (!t.Revealed || t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (Dist(tile, t.Index) <= MainGameData.HarvestRange) return true;
            }
            return false;
        }

        /// <summary>
        /// Brian t471u/t472u/t473u: one Ice Aquifer per ice deposit. The deposit an aquifer tile draws from is the nearest
        /// revealed ice pad within harvest range (ties go to the lower index), so an aquifer between two deposits locks only
        /// the one it is closest to. Returns -1 when no revealed ice is in range.
        /// </summary>
        public int ServedIceTile(int tile)
        {
            int best = -1, bestDist = int.MaxValue;
            foreach (var t in Board.Tiles)
            {
                if (!t.Revealed || t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                int d = Dist(tile, t.Index);
                if (d > MainGameData.HarvestRange || d >= bestDist) continue;
                best = t.Index;
                bestDist = d;
            }
            return best;
        }

        /// <summary>True when an Ice Aquifer (finished, broken or still under construction) already serves this ice deposit.</summary>
        public bool IceDepositHasAquifer(int iceTile)
        {
            if (iceTile < 0 || iceTile >= Board.Tiles.Count) return false;
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.Aquifer && ServedIceTile(t.Index) == iceTile) return true;
            }
            foreach (var site in Board.Sites)
            {
                if (site.Id == MainGameBuildingId.Aquifer && ServedIceTile(site.Tile) == iceTile) return true;
            }
            return false;
        }

        /// <summary>The deposit a new Ice Aquifer on this tile would serve already has one. Empty string when the tile is open.</summary>
        public string AquiferDepositTakenReason(int tile)
        {
            int ice = ServedIceTile(tile);
            if (ice < 0 || !IceDepositHasAquifer(ice)) return "";
            return "This ice deposit already has an Ice Aquifer. Pick a hex beside a different deposit"
                + (MainGameStep >= 4 ? " (find new ice with Survey Team)." : ".");
        }

        public bool HasSurveyedIce() => AnyRevealedIce();

        /// <summary>
        /// HGW-34 (t99u): a resource pad or ice/mineral deposit the survey has not uncovered yet.
        /// Empty tiles stay free for reactors, cables, habitats and other siting that never needed a deposit.
        /// </summary>
        public bool IsUnsurveyedPadOrDeposit(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return false;
            var t = Board.At(tile);
            if (t.Revealed) return false;
            if (t.DepositLeft > 0) return true;
            if (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier
                || t.Feature == MainGameFeature.Minerals)
                return true;
            return MainGameResourceFog.HasUnsurveyedPadAt(tile);
        }

        /// <summary>
        /// HGW-32 (Brian t95u): until ice is found, the hand shows only Survey Team (Orbital Scan once researched, t690u), and the cargo-hold
        /// Kilopower / Power Cable (so food racks and ship bunks in the cutaway, and starting power, stay usable).
        /// </summary>
        public bool FindIceHandOnly => !ContractCancelled && MainGameStep == 0 && !AnyRevealedIce();


        bool AnyRevealedIce()
        {
            foreach (var t in Board.Tiles)
            {
                if (!t.Revealed) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                return true; // DepositLeft>0 preferred; zero-deposit ice still advances 0→1
            }
            return false;
        }

        void PopulateFirstIceTiles()
        {
            if (Board.FirstIceTiles.Count > 0)
            {
                EnsureSingleFirstIceAnchor();
                return;
            }
            int home = HomeTileIndex();
            int best = -1;
            int bestD = int.MaxValue;
            foreach (var t in Board.Tiles)
            {
                if (!t.Revealed || t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                int d = home >= 0 ? Dist(home, t.Index) : 0;
                if (d < bestD)
                {
                    bestD = d;
                    best = t.Index;
                }
            }
            if (best >= 0)
                Board.FirstIceTiles.Add(best);
        }

        /// <summary>Finished Ice Aquifer within harvest range of revealed ice (Earth Dependence water recipe, t601u).</summary>
        public bool AnyCompleteAquiferReachingIce()
        {
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Aquifer || t.Broken) continue;
                if (AquiferReachesIce(t.Index)) return true;
            }
            return false;
        }

        /// <summary>Step 2 DO THIS when a finished Atmosphere Processor is already hooked to the Starship but the ship
        /// battery is empty (and no generator feeds the ship grid). Null when that is not the case.</summary>
        public string AtmosphereProcessorCabledBatteryEmptyHint()
        {
            if (ShipBatteryOnline || ShipOnGeneratorPower()) return null;
            bool cabled = false;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Oxygen || t.Broken || SiteOnTile(t.Index)) continue;
                var g = PowerGridAt(t.Index);
                if (g != null && g.HasShip) { cabled = true; break; }
            }
            if (!cabled) return null;
            if (KilopowerOnShipGrid()) return null;
            if (CountFinished(MainGameBuildingId.Kilopower) > 0)
                return "The Atmosphere Processor is cabled to the Starship, but the ship battery is empty. Cable the Kilopower to the Starship so it powers the ship grid again.";
            foreach (var site in Board.Sites)
                if (site.Id == MainGameBuildingId.Kilopower)
                    return "The Atmosphere Processor is cabled to the Starship, but the ship battery is empty. The Kilopower is being set up. " + MainGameGuidance.RunTimeHint;
            if (KilopowerInCargo)
                return "The Atmosphere Processor is cabled to the Starship, but the ship battery is empty. Deploy the Kilopower Unit from the cargo hold near the ship (at least 4 tiles from the ship and homes).";
            return null;
        }

        public bool AnyPoweredOxygen()
        {
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Oxygen || t.Broken) continue;
                if (IsPowered(t.Index)) return true;
            }
            return false;
        }

        public bool HasBuilding(MainGameBuildingId id)
        {
            foreach (var t in Board.Tiles)
            {
                if (t.Building == id && !t.Broken) return true;
            }
            foreach (var s in Board.Sites)
            {
                if (s.Id == id) return true;
            }
            return false;
        }

        bool TryGetOxygenProcessorTile(out int tile)
        {
            tile = -1;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Oxygen || t.Broken) continue;
                tile = t.Index;
                return true;
            }
            foreach (var s in Board.Sites)
            {
                if (s.Id != MainGameBuildingId.Oxygen) continue;
                tile = s.Tile;
                return true;
            }
            return false;
        }

        bool FirstIceDepleted()
        {
            if (Board.FirstIceTiles.Count == 0) return false;
            foreach (int idx in Board.FirstIceTiles)
            {
                if (Board.At(idx).DepositLeft > 0) return false;
            }
            return true;
        }

        bool AquiferReachesOtherIce(int aquiferTile)
        {
            foreach (var t in Board.Tiles)
            {
                if (!t.Revealed || t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (Board.FirstIceTiles.Contains(t.Index)) continue;
                if (Dist(aquiferTile, t.Index) <= MainGameData.HarvestRange) return true;
            }
            return false;
        }
    }
}
