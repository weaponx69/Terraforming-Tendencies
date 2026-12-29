using System;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.UI;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>M90: Post-Goal-4 round event deck (continuous real-time rolls).</summary>
    public enum MainGameRoundEventId
    {
        None = 0,
        DustCloggedIntake = 1,
        OrbitalSupplyWindow = 2,
        RivalTelemetryPing = 3,
        SubsurfaceTremor = 4,
        SolarFlareWarning = 5,
        ThawFoundations = 6 // HGW-409 stage 9: pile foundations across the camp
    }

    /// <summary>M92: Post-Keep-Playing colonist petition deck.</summary>
    public enum MainGamePetitionId
    {
        None = 0,
        ExtraRestShift = 1,
        ScienceLabFunding = 2,
        MemorialMoraleRally = 3,
        FreshHydroponicsRations = 4
    }

    /// <summary>
    /// M75: Tharsis glacier bonus survey targets.
    /// Seeds 1-2 optional flank-glacier '?' targets ONLY on Tharsis Highlands (MineralHighlands),
    /// leaving HasNearSurfaceIce(MineralHighlands) == false and Landing Basin (prologue) completely untouched.
    /// </summary>
    public static class MainGameTharsisGlacier
    {
        public const string Tag = "TharsisGlacier";
        public const int MaxBonusTargets = 2;
        public const int BonusIceYield = 8;
        public const int BonusWaterYield = 4;
        public const int GlacierDepositSize = 900;

        static readonly HashSet<SectorNode> glacierNodes = new();
        static readonly HashSet<int> grantedKeys = new();

        public static int SeededCount => glacierNodes.Count;
        public static bool IsGlacierTarget(SectorNode node) => node != null && glacierNodes.Contains(node);

        public static void ResetForNewRun()
        {
            glacierNodes.Clear();
            grantedKeys.Clear();
        }

        /// <summary>Called after MainGameExploitSlice.SpawnPads during sector-0 bootstrap.</summary>
        public static void SpawnBonusTargets(MainGameController ctrl, MainGameColony colony)
        {
            if (ctrl == null || colony == null) return;
            if (SectorManager.Instance?.Sectors == null || SectorManager.Instance.Sectors.Count == 0) return;
            var sector = SectorManager.Instance.Sectors[0];
            if (sector?.Nodes == null) return;

            // Drop stale nodes from earlier scene loads.
            var stale = new List<SectorNode>();
            foreach (var n in glacierNodes)
                if (n == null || !sector.Nodes.Contains(n)) stale.Add(n);
            foreach (var n in stale) glacierNodes.Remove(n);

            // Strictly Tharsis Highlands only — never Landing Basin (prologue untouched).
            if (MainGameCampFlavor.Current != MainGameSectorSpecialty.MineralHighlands) return;
            if (glacierNodes.Count >= MaxBonusTargets) return;

            int homeTile = 0;
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
                if (colony.Board.At(i).Building == MainGameBuildingId.CommandPost) { homeTile = i; break; }
            if (!ctrl.TryGetCell(homeTile, out Vector2Int homeCell)) homeCell = Vector2Int.zero;

            var claimed = new HashSet<Vector2Int>();
            foreach (var node in sector.Nodes)
                if (node != null) claimed.Add(ColonyTileGrid.WorldToCell(node.position));

            var planet = PlanetGenerator.Instance;
            int placed = 0;
            // Deterministic outer-ring candidate offsets (7-12 hexes from Command Post: flank glacier sites).
            var candidates = new List<Vector2Int>();
            for (int dx = -12; dx <= 12; dx++)
            {
                for (int dy = -12; dy <= 12; dy++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Max(Math.Abs(dy), Math.Abs(dx + dy)));
                    if (dist < 7 || dist > 12) continue;
                    var c = new Vector2Int(homeCell.x + dx, homeCell.y + dy);
                    if (claimed.Contains(c)) continue;
                    candidates.Add(c);
                }
            }

            // Pick well-separated flank sites on opposite sides of Tharsis camp.
            var rng = new System.Random(75021 + colony.ActiveCampIndex * 97);
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }

            var picked = new List<Vector2Int>();
            foreach (var cell in candidates)
            {
                if (glacierNodes.Count >= MaxBonusTargets) break;
                bool tooClose = false;
                foreach (var p in picked)
                {
                    int sep = Math.Max(Math.Abs(cell.x - p.x), Math.Abs(cell.y - p.y));
                    if (sep < 6) { tooClose = true; break; }
                }
                if (tooClose) continue;

                Vector3 ground = ColonyTileGrid.CellToWorldOnHighestGround(cell);
                if (planet != null) ground.y = planet.SampleGroundY(ground);

                var node = new SectorNode(
                    SectorNode.NodeType.Feature,
                    ground,
                    "Tharsis flank glacier: optional buried-ice pocket in volcanic shadow.");
                node.isExplored = false;
                node.isDiscovered = true;
                sector.Nodes.Add(node);
                glacierNodes.Add(node);
                picked.Add(cell);
                claimed.Add(cell);

                MainGameSectorDepositBootstrap.EnsureQuestionMarkForNode(node);
                placed++;
            }

            if (placed > 0)
                Debug.Log($"[M75] Seeded {placed} Tharsis glacier bonus survey target(s) (total {glacierNodes.Count}).");
        }

        /// <summary>Called when a SectorNode is revealed during survey.</summary>
        public static void OnNodeRevealed(MainGameController ctrl, SectorNode node)
        {
            if (node == null || !glacierNodes.Contains(node)) return;
            Vector2Int cell = ColonyTileGrid.WorldToCell(node.position);
            int key = MainGameExploreData.PackClusterKey(cell);
            if (!grantedKeys.Add(key)) return;

            if (ctrl?.Colony != null)
                ctrl.Colony.GrantTharsisGlacierSurveyBonus(ctrl, cell);
        }
    }

    /// <summary>
    /// Final 4X stretch (M75, M88, M89, M90, M91, M92):
    /// - M75: Tharsis glacier bonus survey reward
    /// - M88: Power shortage complaint (throttled continuous real-time hours)
    /// - M89: Thin-air / cold complaints after Keep Playing (throttled continuous real-time hours)
    /// - M90: Round event roll after Goal 4 (continuous real-time timer -> Frostpunk decision window)
    /// - M91: Rival claim bar + sector contest on Planet Map (continuous real-time progression)
    /// - M92: Colonist petition cards after Keep Playing (continuous real-time timer -> Frostpunk decision window)
    /// </summary>
    public sealed partial class MainGameColony
    {
        public const float PowerComplaintCooldownHours = 18f;
        public const float EnvComplaintCooldownHours = 24f;
        public const float RoundEventIntervalHours = 72f;   // 3.0 continuous game days
        public const float PetitionIntervalHours = 96f;     // 4.0 continuous game days
        public const float RivalClaimWarnThreshold = 75f;
        public const float RivalClaimContestPushback = 45f;

        bool exterminateSliceSaved;
        float powerComplaintCooldownHours;
        float envComplaintCooldownHours;
        bool envComplaintPreferCold;
        string lastPowerComplaint = "";
        string lastEnvComplaint = "";

        float roundEventHoursLeft = RoundEventIntervalHours;
        int lastRoundEventId;
        int activeRoundEventId;

        float petitionHoursLeft = PetitionIntervalHours;
        int lastPetitionId;
        int activePetitionId;
        string activePetitionerName = "";
        int petitionLoyaltyShift;

        readonly float[] rivalClaimProgress = new float[6];
        // HGW-342: round events & petitions rotate across ALL founded camps (-1 = legacy save: camp in view).
        int activeRoundEventSite = -1;
        int activePetitionSite = -1;
        int roundEventRotation;
        int petitionRotation;

        int NextFoundedCampInRotation(ref int rotation)
        {
            var founded = new List<int>();
            for (int i = 0; i < planetSectors.Count; i++)
                if (planetSectors[i].Founded && IsSiteInhabited(i)) founded.Add(i);
            if (founded.Count == 0) return ActiveCampIndex;
            int pick = founded[((rotation % founded.Count) + founded.Count) % founded.Count];
            rotation++;
            return pick;
        }

        int EventSiteOrActive(int site) =>
            site >= 0 && site < planetSectors.Count && planetSectors[site].Founded && IsSiteInhabited(site) ? site : ActiveCampIndex;

        bool HasWindowOfKindAnywhere(MainGameEventCardKind kind)
        {
            if (openDecisionWindow != null && openDecisionWindow.Kind == kind) return true;
            foreach (var kv in siteEventQueues)
                for (int i = 0; i < kv.Value.Count; i++)
                    if (kv.Value[i] != null && kv.Value[i].Kind == kind) return true;
            return false;
        }
        int rivalWarnedMask;
        int rivalLockedNotifiedMask;
        int activeRivalContestSector = -1;

        public string LastPowerComplaint => lastPowerComplaint;
        public string LastEnvComplaint => lastEnvComplaint;
        public float RoundEventHoursLeft => roundEventHoursLeft;
        public MainGameRoundEventId ActiveRoundEvent => (MainGameRoundEventId)activeRoundEventId;
        public float PetitionHoursLeft => petitionHoursLeft;
        public MainGamePetitionId ActivePetition => (MainGamePetitionId)activePetitionId;
        public string ActivePetitionerName => string.IsNullOrEmpty(activePetitionerName) ? "Colonist Council" : activePetitionerName;
        public int PetitionLoyaltyShift => petitionLoyaltyShift;
        public int ActiveRivalContestSector => activeRivalContestSector;

        public bool RoundEventsEligible => TerraformChapterActive && !ContractCancelled && TerraformMilestone >= 4;
        public bool PetitionsEligible => TerraformChapterActive && !ContractCancelled;
        // HGW-350: rival claims and the Helios Extraction Combine intro start in Age II (Industrial Outposts); Age I stays uncontested.
        bool RivalRoundEventAllowed => activeRoundEventId != (int)MainGameRoundEventId.RivalTelemetryPing || RivalClaimsEligible;

        public bool RivalClaimsEligible => TerraformChapterActive && !ContractCancelled && CurrentEra >= MarsEra.IndustrialOutposts;

        // HGW-350: reads 0 while rival claims are not eligible (Age I), so saved claim progress stays hidden until Age II.
        public float RivalClaimProgress(int sector) =>
            RivalClaimsEligible && sector >= 0 && sector < rivalClaimProgress.Length ? rivalClaimProgress[sector] : 0f;

        public bool IsSectorRivalContested(int sector) =>
            sector > 0 && sector < planetSectors.Count && !planetSectors[sector].Founded && RivalClaimProgress(sector) > 0.01f;

        public bool IsSectorRivalClaimed(int sector) =>
            sector > 0 && sector < planetSectors.Count && !planetSectors[sector].Founded && RivalClaimProgress(sector) >= 100f;

        // ── M75: Tharsis glacier bonus survey yield ─────────────────────────

        public void GrantTharsisGlacierSurveyBonus(MainGameController ctrl, Vector2Int cell)
        {
            IceStock += MainGameTharsisGlacier.BonusIceYield;
            Water += MainGameTharsisGlacier.BonusWaterYield;

            if (ctrl != null && ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorldOnHighestGround(cell), out int tileIdx))
            {
                var tile = Board.At(tileIdx);
                if (tile != null)
                {
                    tile.Feature = MainGameFeature.Glacier;
                    tile.DepositLeft = Math.Max(tile.DepositLeft, MainGameTharsisGlacier.GlacierDepositSize);
                }
            }

            PickExterminateSpeaker(ColonistTrait.Surveyor, out string speaker, out string role);
            string line = $"{speaker} ({role}): Tharsis flank glacier confirmed! Core samples yielded +{MainGameTharsisGlacier.BonusIceYield} Ice and +{MainGameTharsisGlacier.BonusWaterYield} Water.";
            LastTerraformNote = line;
            MainGameRadioChatter.OnComplaint(speaker, role, line);
            MainGameHUD.Instance?.PrependNote(line);
            Debug.Log($"[M75] {line}");
        }

        // ── Continuous Real-Time Hourly Tick (M88-M92) ──────────────────────

        void TickExterminateSliceHour()
        {
            if (ContractCancelled) return;
            TickPowerShortageComplaint(); // M88
            TickEnvComplaints();          // M89
            TickRoundEventTimer();        // M90 (strictly after Goal 4 / Keep Playing)
            TickRivalClaimsHour();        // M91 (strictly after Keep Playing)
            TickPetitionTimer();          // M92 (strictly after Keep Playing)
        }

        void PickExterminateSpeaker(ColonistTrait preferred, out string name, out string role)
        {
            MainGameColonist picked = null;
            foreach (var c in Roster)
            {
                if (c == null) continue;
                if (c.Has(preferred)) { picked = c; break; }
                if (picked == null) picked = c;
            }
            if (picked == null) { name = "Mara Voss"; role = "Operations"; return; }
            name = !string.IsNullOrEmpty(picked.Name) ? picked.Name : picked.FirstName;
            role = preferred.ToString();
        }

        // ── M88: Power Shortage Complaint ───────────────────────────────────

        void TickPowerShortageComplaint()
        {
            if (powerComplaintCooldownHours > 0f)
                powerComplaintCooldownHours = Mathf.Max(0f, powerComplaintCooldownHours - 1f);

            var sum = GetPowerSummary();
            bool shortfall = ShipBatteryDrawKw() > 0 || sum.SplitGridShortKw > 0 || sum.UnconnectedConsumers.Count > 0;
            if (!shortfall || powerComplaintCooldownHours > 0f) return;

            PickExterminateSpeaker(ColonistTrait.Engineer, out string speaker, out string role);
            string detail = ShipBatteryDrawKw() > 0
                ? $"Battery is draining at {ShipBatteryDrawKw()} kW"
                : sum.SplitGridShortKw > 0
                    ? $"Grid is short {sum.SplitGridShortKw} kW"
                    : $"{sum.UnconnectedConsumers.Count} building(s) have no power link";
            string line = $"{detail} — route power cables, shed load, or add Solar/Wind generation before systems stall.";
            lastPowerComplaint = $"{speaker}: {line}";
            LastTerraformNote = lastPowerComplaint;
            powerComplaintCooldownHours = PowerComplaintCooldownHours;
            MainGameRadioChatter.OnComplaint(speaker, role, line);
            Debug.Log($"[M88] Power shortage complaint: {lastPowerComplaint}");
        }

        // ── M89: Thin-Air / Cold Complaints ─────────────────────────────────

        void TickEnvComplaints()
        {
            if (!TerraformChapterActive) return; // After contract only; never cancels contract alone.
            if (envComplaintCooldownHours > 0f)
                envComplaintCooldownHours = Mathf.Max(0f, envComplaintCooldownHours - 1f);
            if (envComplaintCooldownHours > 0f) return;

            bool thinAir = MainGameRealisticPlanetData.Enabled ? CurrentSuitStage == AtmosphereSuitStage.FullEvaSpacesuit : PlanetAtmosphere < 0.15f;
            bool bitterCold = PlanetTemperature < -40f;
            if (!thinAir && !bitterCold) return;

            bool reportCold = bitterCold && (!thinAir || envComplaintPreferCold);
            envComplaintPreferCold = !reportCold;

            PickExterminateSpeaker(reportCold ? ColonistTrait.Engineer : ColonistTrait.Scientist, out string speaker, out string role);
            string line = reportCold
                ? $"It is {PlanetTemperature:0}°C outside and habitat heaters are straining — build a Moderate Heater or Greenhouse to warm the planet."
                : $"Air pressure is still thin ({PlanetAtmosphere:0.00} atm), so every shift requires full pressure suits — build CO2/O2 release or a Reservoir.";
            if (MainGameRealisticPlanetData.Enabled) line = reportCold
                ? $"It is {PlanetTemperature:0}°C outside. Nanorod lofts and solar sails will warm Mars over decades."
                : $"Air pressure is only {MainGameRealisticWorks.Pa(realisticPlanet.Pressure)}, so every shift needs a full pressure suit.";
            lastEnvComplaint = $"{speaker}: {line}";
            envComplaintCooldownHours = EnvComplaintCooldownHours;
            MainGameRadioChatter.OnComplaint(speaker, role, line);
            Debug.Log($"[M89] Env complaint: {lastEnvComplaint}");
        }

        // ── M90: Round Event Roll after Goal 4 ──────────────────────────────

        void TickRoundEventTimer()
        {
            if (AgeEventsOn) return; // HGW-409 stage 9: quiet build-ups on Globe time
            if (!RoundEventsEligible) return;
            // HGW-350: drop a pending Helios telemetry event saved from Age I so the round-event deck keeps rolling.
            if (!RivalRoundEventAllowed) { activeRoundEventId = 0; activeRoundEventSite = -1; }
            if (activeRoundEventId != 0) return;

            roundEventHoursLeft = Mathf.Max(0f, roundEventHoursLeft - 1f);
            if (roundEventHoursLeft > 0f) return;

            int next = 1 + ((lastRoundEventId + Week + roundEventRotation) % 5);
            if (next == lastRoundEventId) next = (next % 5) + 1;
            // HGW-350: no Helios rival telemetry event before rival claims begin (Age II).
            if (next == (int)MainGameRoundEventId.RivalTelemetryPing && !RivalClaimsEligible) next = (int)MainGameRoundEventId.SubsurfaceTremor;
            activeRoundEventId = next;
            activeRoundEventSite = NextFoundedCampInRotation(ref roundEventRotation); // HGW-342
            lastRoundEventId = next;
            roundEventHoursLeft = RoundEventIntervalHours;

            GetRoundEventText((MainGameRoundEventId)activeRoundEventId, out string title, out _, out _, out _, out _, out _, out _);
            PickExterminateSpeaker(ColonistTrait.Scientist, out string speaker, out string role);
            MainGameRadioChatter.OnComplaint(speaker, role, $"Colony alert: {title}. Review the event briefing.");
            Debug.Log($"[M90] Rolled round event: {(MainGameRoundEventId)activeRoundEventId}");
        }

        public static void GetRoundEventText(
            MainGameRoundEventId id,
            out string title,
            out string counterBuilding,
            out string body,
            out string choiceALabel,
            out string choiceACaption,
            out string choiceBLabel,
            out string choiceBCaption)
        {
            switch (id)
            {
                case MainGameRoundEventId.ThawFoundations:
                    title = "PILED FOUNDATIONS";
                    counterBuilding = "Piled Foundations";
                    body = "Softening ground is straining the camp's foundations. The crew has patched the small shifts, but the buildings that carry the colony's work need piled foundations.";
                    choiceALabel = "PILE FOUNDATIONS";
                    choiceACaption = "Piles the camp's foundations, +4 Satisfaction.";
                    choiceBLabel = "LEAVE THEM UNPILED";
                    choiceBCaption = "-3 Satisfaction.";
                    break;
                case MainGameRoundEventId.OrbitalSupplyWindow:
                    title = "ORBITAL SUPPLY WINDOW";
                    counterBuilding = "Depot / Solar Array";
                    body = "A commercial freighter passing Mars orbit offers a brief transfer window. We can barter surplus Materials for ice and rations, or transmit clean audit telemetry to Earth HQ.";
                    choiceALabel = "BUY SURPLUS CARGO (-10 MAT)";
                    choiceACaption = "+8 Ice, +8 Food, +2 Satisfaction.";
                    choiceBLabel = "SEND AUDIT TELEMETRY";
                    choiceBCaption = "+5 Faith, +6 Materials rebate.";
                    break;
                case MainGameRoundEventId.RivalTelemetryPing:
                    title = "RIVAL TELEMETRY PING";
                    counterBuilding = "Pressurized Rover / Outpost";
                    body = "Long-range receivers picked up a Helios Extraction Combine beacon scanning unclaimed sectors near our frontier. Our comms team can jam their survey sweep or ignore it and keep crews on production.";
                    choiceALabel = "JAM & COUNTER-SURVEY (-6 MAT)";
                    choiceACaption = "Push all rival sector claims back -15%, +3 Faith.";
                    choiceBLabel = "FOCUS ON PRODUCTION (+10 MAT)";
                    choiceBCaption = "+10 Materials, but rival claims advance +6%.";
                    break;
                case MainGameRoundEventId.SubsurfaceTremor:
                    title = "SUBSURFACE TREMOR";
                    counterBuilding = "Repair Bay / Foundation Bracing";
                    body = "A shallow Marsquake rattled the regolith shelf under our outpost. Engineers recommend reinforcing habitat foundations immediately, while Earth HQ wants raw seismic logs first.";
                    choiceALabel = "REINFORCE FOUNDATIONS (-10 MAT)";
                    choiceACaption = "+5 Satisfaction, crew feels secure.";
                    choiceBLabel = "LOG SEISMIC DATA ONLY";
                    choiceBCaption = "+4 Faith with HQ, -4 Satisfaction.";
                    break;
                case MainGameRoundEventId.SolarFlareWarning:
                    title = "SOLAR FLARE WARNING";
                    counterBuilding = "Crew Quarters / Shielded Habitat";
                    body = "Solar observatories flagged a coronal mass ejection arriving within hours. Sheltering crews inside habitats slows output, while pushing outdoor shifts risks morale.";
                    choiceALabel = "SHELTER CREW INDOORS (-4 MAT)";
                    choiceACaption = "+5 Satisfaction, zero radiation exposure.";
                    choiceBLabel = "KEEP SHIFTS RUNNING (+8 MAT)";
                    choiceBCaption = "+8 Materials, +2 Faith, -5 Satisfaction.";
                    break;
                default: // DustCloggedIntake
                    title = "DUST-CLOGGED INTAKE";
                    counterBuilding = "Regolith Processor / Air Scrubber";
                    body = "Fine electrostatic Martian dust has coated the outer air and processor intakes. Running an emergency filter purge burns spare Materials, while throttling intakes slows crew comfort.";
                    choiceALabel = "EMERGENCY FILTER PURGE (-8 MAT)";
                    choiceACaption = "+4 Satisfaction, intakes cleared immediately.";
                    choiceBLabel = "THROTTLE INTAKES";
                    choiceBCaption = "+2 Faith (saves stock), -3 Satisfaction.";
                    break;
            }
        }

        public static int RoundEventChoiceAMaterialCost(MainGameRoundEventId id) => id switch
        {
            MainGameRoundEventId.OrbitalSupplyWindow => 10,
            MainGameRoundEventId.RivalTelemetryPing => 6,
            MainGameRoundEventId.SubsurfaceTremor => 10,
            MainGameRoundEventId.SolarFlareWarning => 4,
            MainGameRoundEventId.DustCloggedIntake => 8,
            MainGameRoundEventId.ThawFoundations => MainGameThawData.PileMaterials,
            _ => 0
        };

        public bool CanAffordRoundEventChoiceA(MainGameRoundEventId id, out string reason)
        {
            int cost = RoundEventChoiceAMaterialCost(id);
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < cost)
            {
                reason = $"Need {cost} Materials (have {have}).";
                return false;
            }
            reason = "";
            return true;
        }

        public bool ResolveRoundEvent(bool choiceA, out string outcome) => ResolveRoundEvent(choiceA, ActiveCampIndex, out outcome);

        public bool ResolveRoundEvent(bool choiceA, int site, out string outcome)
        {
            if (AgeEventsOn && !quietResolving && cardFlow.quietKind == (int)MainGameEventCardKind.RoundEvent) return ResolveQuietRound(choiceA, site, out outcome);
            var id = (MainGameRoundEventId)activeRoundEventId;
            if (id == MainGameRoundEventId.None) id = MainGameRoundEventId.DustCloggedIntake;
            activeRoundEventId = 0;
            activeRoundEventSite = -1;
            int satBefore = Satisfaction;

            if (choiceA && !CanAffordRoundEventChoiceA(id, out string whyNot))
            {
                Satisfaction = Math.Clamp(Satisfaction - 4, 0, 100);
                Faith = Math.Clamp(Faith - 3, 0, 100);
                outcome = $"{id}: could not afford Materials ({whyNot}) — shortfall hit morale (-4 Satisfaction, -3 Faith).";
                MoveSatisfactionDeltaToSite(site, satBefore, ref outcome);
                LastTerraformNote = outcome;
                Debug.Log($"[M90] {outcome}");
                return true;
            }

            bool colonyBroke = GetStock(MainGameResourceId.Minerals) <= 0 && !HasWorkingMaterialsIncome();

            switch (id)
            {
                case MainGameRoundEventId.OrbitalSupplyWindow:
                    if (choiceA)
                    {
                        TrySpendStock(MainGameResourceId.Minerals, 10);
                        IceStock += 8;
                        Rations += 8;
                        Satisfaction = Math.Clamp(Satisfaction + 2, 0, 100);
                        outcome = "Orbital Supply Window: bartered 10 Materials for +8 Ice, +8 Food, +2 Satisfaction.";
                    }
                    else
                    {
                        Faith = Math.Clamp(Faith + (colonyBroke ? -2 : 5), 0, 100);
                        AddStock(MainGameResourceId.Minerals, 6);
                        outcome = colonyBroke
                            ? "Orbital Supply Window: HQ flagged empty stock during audit (-2 Faith, +6 Materials)."
                            : "Orbital Supply Window: clean audit sent (+5 Faith, +6 Materials).";
                    }
                    break;
                case MainGameRoundEventId.RivalTelemetryPing:
                    if (choiceA)
                    {
                        TrySpendStock(MainGameResourceId.Minerals, 6);
                        for (int i = 1; i < rivalClaimProgress.Length; i++)
                            rivalClaimProgress[i] = Mathf.Max(0f, rivalClaimProgress[i] - 15f);
                        Faith = Math.Clamp(Faith + 3, 0, 100);
                        outcome = "Rival Telemetry Ping: jammed rival sweep (-6 Materials, all rival claims -15%, +3 Faith).";
                    }
                    else
                    {
                        AddStock(MainGameResourceId.Minerals, 10);
                        for (int i = 1; i < rivalClaimProgress.Length && i < planetSectors.Count; i++)
                            if (!planetSectors[i].Founded) rivalClaimProgress[i] = Mathf.Min(100f, rivalClaimProgress[i] + 6f);
                        outcome = "Rival Telemetry Ping: crews stayed on production (+10 Materials, rival claims +6%).";
                    }
                    break;
                case MainGameRoundEventId.SubsurfaceTremor:
                    if (choiceA)
                    {
                        TrySpendStock(MainGameResourceId.Minerals, 10);
                        Satisfaction = Math.Clamp(Satisfaction + 5, 0, 100);
                        outcome = "Subsurface Tremor: foundations reinforced (-10 Materials, +5 Satisfaction).";
                    }
                    else
                    {
                        Faith = Math.Clamp(Faith + (colonyBroke ? -2 : 4), 0, 100);
                        Satisfaction = Math.Clamp(Satisfaction - 4, 0, 100);
                        outcome = colonyBroke
                            ? "Subsurface Tremor: unreinforced tremor rattled bankrupt camp (-2 Faith, -4 Satisfaction)."
                            : "Subsurface Tremor: seismic logs sent to HQ (+4 Faith, -4 Satisfaction).";
                    }
                    break;
                case MainGameRoundEventId.SolarFlareWarning:
                    if (choiceA)
                    {
                        TrySpendStock(MainGameResourceId.Minerals, 4);
                        Satisfaction = Math.Clamp(Satisfaction + 5, 0, 100);
                        outcome = "Solar Flare Warning: crews sheltered safely (-4 Materials, +5 Satisfaction).";
                    }
                    else
                    {
                        AddStock(MainGameResourceId.Minerals, 8);
                        Faith = Math.Clamp(Faith + (colonyBroke ? -2 : 2), 0, 100);
                        Satisfaction = Math.Clamp(Satisfaction - 5, 0, 100);
                        outcome = "Solar Flare Warning: shifts pushed through shielding (+8 Materials, -5 Satisfaction).";
                    }
                    break;
                default: // DustCloggedIntake
                    if (choiceA)
                    {
                        TrySpendStock(MainGameResourceId.Minerals, 8);
                        Satisfaction = Math.Clamp(Satisfaction + 4, 0, 100);
                        outcome = "Dust-Clogged Intake: emergency filter purge complete (-8 Materials, +4 Satisfaction).";
                    }
                    else
                    {
                        Faith = Math.Clamp(Faith + (colonyBroke ? -2 : 2), 0, 100);
                        Satisfaction = Math.Clamp(Satisfaction - 3, 0, 100);
                        outcome = colonyBroke
                            ? "Dust-Clogged Intake: intakes throttled with empty stores (-2 Faith, -3 Satisfaction)."
                            : "Dust-Clogged Intake: intakes throttled to save Materials (+2 Faith, -3 Satisfaction).";
                    }
                    break;
            }

            LastTerraformNote = outcome;
            MoveSatisfactionDeltaToSite(site, satBefore, ref outcome);
            Debug.Log($"[M90] {outcome}");
            return true;
        }

        /// <summary>HGW-342: a round event / petition at another founded camp changes THAT camp's Satisfaction.</summary>
        void MoveSatisfactionDeltaToSite(int site, int satBefore, ref string outcome)
        {
            if (site == ActiveCampIndex || site < 0 || site >= planetSectors.Count) return;
            int delta = Satisfaction - satBefore;
            if (delta == 0) return;
            Satisfaction = satBefore;
            AdjustSiteSatisfaction(site, delta);
            outcome = $"[{planetSectors[site].Def.Name}] " + outcome;
        }

        // ── M91: Rival Claim Bar + Sector Contest ───────────────────────────

        // HGW-337: rival claims advance per YEAR (multi-decade pacing) in AdvanceRivalClaimsYears, called from
        // AdvanceRivalArcYears on continuous real-time hours and during multi-year Time Skips.

        void TickRivalClaimsHour()
        {
            if (!RivalClaimsEligible) return;

            for (int i = 1; i < planetSectors.Count && i < rivalClaimProgress.Length; i++)
            {
                var s = planetSectors[i];
                if (s.Founded)
                {
                    // Win by founding first: clear rival claim.
                    rivalClaimProgress[i] = 0f;
                    rivalWarnedMask &= ~(1 << i);
                    rivalLockedNotifiedMask &= ~(1 << i);
                    if (activeRivalContestSector == i) activeRivalContestSector = -1;
                }
            }
        }

        public void ContestSectorCost(int sector, out int materials, out int faith)
        {
            bool advantage = HasRover || HasHopper || IsSectorSurveyed(sector);
            materials = advantage ? 6 : 12;
            faith = advantage ? 1 : 2;
        }

        public string WhyCannotContestSector(int sector)
        {
            if (!TerraformChapterActive) return "Rival claims begin after the prologue contract.";
            if (!RivalClaimsEligible && !ContractCancelled) return "Rival claims begin in Age II (Industrial Outposts).";
            if (ContractCancelled) return "Contract is cancelled.";
            if (sector <= 0 || sector >= planetSectors.Count) return "Home sector cannot be contested.";
            if (planetSectors[sector].Founded) return "You already own this sector.";
            if (RivalClaimProgress(sector) <= 0.01f) return "No rival claim activity in this sector.";
            ContestSectorCost(sector, out int mat, out int faith);
            int haveMat = GetStock(MainGameResourceId.Minerals);
            if (haveMat < mat) return $"Need {mat} Materials to contest (have {haveMat}).";
            if (Faith - faith < 5) return $"Faith too low ({Faith}) to challenge the Helios Extraction Combine.";
            return "";
        }

        public bool TryContestSector(int sector, out string message)
        {
            message = WhyCannotContestSector(sector);
            if (message.Length > 0) return false;

            ContestSectorCost(sector, out int mat, out int faith);
            TrySpendStock(MainGameResourceId.Minerals, mat);
            Faith = Math.Max(0, Faith - faith);
            rivalClaimProgress[sector] = Mathf.Max(0f, rivalClaimProgress[sector] - RivalClaimContestPushback);
            if (rivalClaimProgress[sector] < 60f) rivalWarnedMask &= ~(1 << sector);
            if (rivalClaimProgress[sector] < 95f) rivalLockedNotifiedMask &= ~(1 << sector);
            if (activeRivalContestSector == sector) activeRivalContestSector = -1;

            string sName = planetSectors[sector].Def.Name;
            message = $"Contested {sName} (-{mat} Materials, -{faith} Faith): rival claim pushed back to {rivalClaimProgress[sector]:0}%.";
            LastPlanetNote = message;
            LastTerraformNote = message;
            Debug.Log($"[M91] {message}");
            return true;
        }

        /// <summary>For verification / diagnostics: adjust rival claim progress on a non-home sector in memory.</summary>
        public void SetRivalClaimProgressForDebug(int sector, float percent)
        {
            if (sector <= 0 || sector >= rivalClaimProgress.Length) return;
            rivalClaimProgress[sector] = Mathf.Clamp(percent, 0f, 100f);
        }

        // ── M92: Colonist Petition Cards ────────────────────────────────────

        void TickPetitionTimer()
        {
            if (AgeEventsOn) return; // HGW-409 stage 9: quiet build-ups on Globe time
            if (!PetitionsEligible) return;
            if (activePetitionId != 0) return;

            petitionHoursLeft = Mathf.Max(0f, petitionHoursLeft - 1f);
            if (petitionHoursLeft > 0f) return;

            int next = 1 + ((lastPetitionId + Week + TerraformMilestone) % 4);
            if (next == lastPetitionId) next = (next % 4) + 1;
            activePetitionId = next;
            activePetitionSite = NextFoundedCampInRotation(ref petitionRotation); // HGW-342
            lastPetitionId = next;
            petitionHoursLeft = PetitionIntervalHours;
            PickExterminateSpeaker(ColonistTrait.Grower, out activePetitionerName, out _);
            Debug.Log($"[M92] Colonist petition opened: {(MainGamePetitionId)activePetitionId} by {activePetitionerName}");
        }

        public static void GetPetitionText(
            MainGamePetitionId id,
            string petitioner,
            out string title,
            out string faction,
            out string body,
            out string grantLabel,
            out string grantCaption,
            out string compromiseLabel,
            out string compromiseCaption,
            out string declineLabel,
            out string declineCaption)
        {
            string who = string.IsNullOrEmpty(petitioner) ? "Colonist Council" : petitioner;
            switch (id)
            {
                case MainGamePetitionId.ScienceLabFunding:
                    title = "SCIENCE LAB FUNDING";
                    faction = "SCIENCE TEAM PETITION";
                    body = $"{who} and the Science Team request dedicated workshop Materials to calibrate atmospheric sensors and accelerate colony research morale.";
                    grantLabel = "GRANT FULL FUNDING (-10 MAT)";
                    grantCaption = "+6 Satisfaction, +4 Faith, Loyalty +2.";
                    compromiseLabel = "MODEST STIPEND (-4 MAT)";
                    compromiseCaption = "+2 Satisfaction, +2 Faith, Loyalty +1.";
                    declineLabel = "DECLINE PETITION";
                    declineCaption = "+4 Materials saved, -5 Satisfaction, Loyalty -2.";
                    break;
                case MainGamePetitionId.MemorialMoraleRally:
                    title = "MEMORIAL & MORALE RALLY";
                    faction = "COLONY COMMONS PETITION";
                    body = $"{who} asks to host a colony-wide commons gathering with extra rations to celebrate survival on Mars and lift spirits across the shifts.";
                    grantLabel = "HOST FULL RALLY (-6 FOOD)";
                    grantCaption = "+9 Satisfaction, +2 Faith, Loyalty +2.";
                    compromiseLabel = "QUIET GATHERING (-2 FOOD)";
                    compromiseCaption = "+4 Satisfaction, Loyalty +1.";
                    declineLabel = "DECLINE PETITION";
                    declineCaption = "+2 Faith (strict schedule), -5 Satisfaction, Loyalty -2.";
                    break;
                case MainGamePetitionId.FreshHydroponicsRations:
                    title = "FRESH HYDROPONICS RATIONS";
                    faction = "GROWERS & MEDICS PETITION";
                    body = $"{who} proposes diverting a small batch of colony stock into fresh greenhouse greens to combat ration fatigue across the habitats.";
                    grantLabel = "APPROVE FRESH GREENS (-6 MAT)";
                    grantCaption = "+8 Satisfaction, Loyalty +2.";
                    compromiseLabel = "WEEKEND ROTATION (-3 MAT)";
                    compromiseCaption = "+4 Satisfaction, Loyalty +1.";
                    declineLabel = "DECLINE PETITION";
                    declineCaption = "+2 Faith, -6 Satisfaction, Loyalty -2.";
                    break;
                default: // ExtraRestShift
                    title = "EXTRA HABITAT REST SHIFT";
                    faction = "ENGINEERING & HAB CREW PETITION";
                    body = $"{who} brought a signed petition from the hab crews asking for an extra paid rest rotation after long continuous maintenance shifts.";
                    grantLabel = "GRANT REST SHIFT (-6 MAT)";
                    grantCaption = "+8 Satisfaction, Loyalty +2.";
                    compromiseLabel = "STAGGERED BREAKS (-2 MAT)";
                    compromiseCaption = "+4 Satisfaction, +1 Faith, Loyalty +1.";
                    declineLabel = "DECLINE PETITION";
                    declineCaption = "+3 Faith with HQ, -6 Satisfaction, Loyalty -2.";
                    break;
            }
        }

        public void DismissRivalContestModal()
        {
            activeRivalContestSector = -1;
        }

        public static void GetPetitionChoiceCosts(MainGamePetitionId id, int choice, out int matCost, out int foodCost)
        {
            matCost = 0;
            foodCost = 0;
            if (choice == 0)
            {
                switch (id)
                {
                    case MainGamePetitionId.ScienceLabFunding: matCost = 10; break;
                    case MainGamePetitionId.MemorialMoraleRally: foodCost = 6; break;
                    case MainGamePetitionId.FreshHydroponicsRations: matCost = 6; break;
                    default: matCost = 6; break;
                }
            }
            else if (choice == 1)
            {
                switch (id)
                {
                    case MainGamePetitionId.ScienceLabFunding: matCost = 4; break;
                    case MainGamePetitionId.MemorialMoraleRally: foodCost = 2; break;
                    case MainGamePetitionId.FreshHydroponicsRations: matCost = 3; break;
                    default: matCost = 2; break;
                }
            }
        }

        public bool CanAffordPetitionChoice(MainGamePetitionId id, int choice, out string reason)
        {
            GetPetitionChoiceCosts(id, choice, out int matCost, out int foodCost);
            if (matCost > 0)
            {
                int have = GetStock(MainGameResourceId.Minerals);
                if (have < matCost)
                {
                    reason = $"Need {matCost} Materials (have {have}).";
                    return false;
                }
            }
            if (foodCost > 0 && Rations < foodCost)
            {
                reason = $"Need {foodCost} Food (have {Rations}).";
                return false;
            }
            reason = "";
            return true;
        }

        /// <summary>choice: 0 = Grant, 1 = Compromise, 2 = Decline.</summary>
        public bool ResolveColonistPetition(int choice, out string outcome) => ResolveColonistPetition(choice, ActiveCampIndex, out outcome);

        public bool ResolveColonistPetition(int choice, int site, out string outcome)
        {
            if (AgeEventsOn && !quietResolving && cardFlow.quietKind == (int)MainGameEventCardKind.ColonistPetition) return ResolveQuietPetition(choice, site, out outcome);
            var id = (MainGamePetitionId)activePetitionId;
            if (id == MainGamePetitionId.None) id = MainGamePetitionId.ExtraRestShift;
            string who = ActivePetitionerName;
            activePetitionId = 0;
            activePetitionSite = -1;
            int satBefore = Satisfaction;

            if ((choice == 0 || choice == 1) && !CanAffordPetitionChoice(id, choice, out string whyNot))
            {
                petitionLoyaltyShift -= 2;
                Satisfaction = Math.Clamp(Satisfaction - 6, 0, 100);
                Faith = Math.Clamp(Faith - 2, 0, 100);
                outcome = $"Could not fund {who}'s petition ({whyNot}) — crew morale fell (-6 Satisfaction, -2 Faith, Loyalty -2).";
                MoveSatisfactionDeltaToSite(site, satBefore, ref outcome);
                LastTerraformNote = outcome;
                Debug.Log($"[M92] {outcome}");
                return true;
            }

            if (choice == 0) // Grant
            {
                petitionLoyaltyShift += 2;
                switch (id)
                {
                    case MainGamePetitionId.ScienceLabFunding:
                        TrySpendStock(MainGameResourceId.Minerals, 10);
                        Satisfaction = Math.Clamp(Satisfaction + 6, 0, 100);
                        Faith = Math.Clamp(Faith + 4, 0, 100);
                        outcome = $"Granted {who}'s Science Lab Funding (-10 Materials, +6 Satisfaction, +4 Faith, Loyalty +2).";
                        break;
                    case MainGamePetitionId.MemorialMoraleRally:
                        Rations -= 6;
                        Satisfaction = Math.Clamp(Satisfaction + 9, 0, 100);
                        Faith = Math.Clamp(Faith + 2, 0, 100);
                        outcome = $"Granted {who}'s Memorial & Morale Rally (-6 Food, +9 Satisfaction, +2 Faith, Loyalty +2).";
                        break;
                    case MainGamePetitionId.FreshHydroponicsRations:
                        TrySpendStock(MainGameResourceId.Minerals, 6);
                        Satisfaction = Math.Clamp(Satisfaction + 8, 0, 100);
                        outcome = $"Granted {who}'s Fresh Hydroponics Rations (-6 Materials, +8 Satisfaction, Loyalty +2).";
                        break;
                    default:
                        TrySpendStock(MainGameResourceId.Minerals, 6);
                        Satisfaction = Math.Clamp(Satisfaction + 8, 0, 100);
                        outcome = $"Granted {who}'s Extra Habitat Rest Shift (-6 Materials, +8 Satisfaction, Loyalty +2).";
                        break;
                }
            }
            else if (choice == 1) // Compromise
            {
                petitionLoyaltyShift += 1;
                switch (id)
                {
                    case MainGamePetitionId.ScienceLabFunding:
                        TrySpendStock(MainGameResourceId.Minerals, 4);
                        Satisfaction = Math.Clamp(Satisfaction + 2, 0, 100);
                        Faith = Math.Clamp(Faith + 2, 0, 100);
                        outcome = $"Compromised on {who}'s Science Lab Funding (-4 Materials, +2 Satisfaction, +2 Faith, Loyalty +1).";
                        break;
                    case MainGamePetitionId.MemorialMoraleRally:
                        Rations -= 2;
                        Satisfaction = Math.Clamp(Satisfaction + 4, 0, 100);
                        outcome = $"Compromised on {who}'s Memorial Rally (-2 Food, +4 Satisfaction, Loyalty +1).";
                        break;
                    case MainGamePetitionId.FreshHydroponicsRations:
                        TrySpendStock(MainGameResourceId.Minerals, 3);
                        Satisfaction = Math.Clamp(Satisfaction + 4, 0, 100);
                        outcome = $"Compromised on {who}'s Fresh Greens (-3 Materials, +4 Satisfaction, Loyalty +1).";
                        break;
                    default:
                        TrySpendStock(MainGameResourceId.Minerals, 2);
                        Satisfaction = Math.Clamp(Satisfaction + 4, 0, 100);
                        Faith = Math.Clamp(Faith + 1, 0, 100);
                        outcome = $"Compromised on {who}'s Rest Shift (-2 Materials, +4 Satisfaction, +1 Faith, Loyalty +1).";
                        break;
                }
            }
            else // Decline
            {
                petitionLoyaltyShift -= 2;
                bool healthy = GetStock(MainGameResourceId.Minerals) > 0 && Satisfaction >= 30;
                if (id == MainGamePetitionId.ScienceLabFunding)
                {
                    AddStock(MainGameResourceId.Minerals, 4);
                    Satisfaction = Math.Clamp(Satisfaction - 5, 0, 100);
                    outcome = $"Declined {who}'s Science Lab Funding (+4 Materials, -5 Satisfaction, Loyalty -2).";
                }
                else
                {
                    int faithDelta = healthy ? 2 : -2;
                    Faith = Math.Clamp(Faith + faithDelta, 0, 100);
                    Satisfaction = Math.Clamp(Satisfaction - 5, 0, 100);
                    outcome = healthy
                        ? $"Declined {who}'s petition (+2 Faith, -5 Satisfaction, Loyalty -2)."
                        : $"Declined {who}'s petition amid colony strain (-2 Faith, -5 Satisfaction, Loyalty -2).";
                }
            }

            LastTerraformNote = outcome;
            MoveSatisfactionDeltaToSite(site, satBefore, ref outcome);
            Debug.Log($"[M92] {outcome}");
            return true;
        }

        // ── Decision Window Triggers & Validation (M90 / M91 / M92) ─────────

        void EvaluateExterminateSliceTriggers()
        {
            if (ContractCancelled || !TerraformChapterActive) return;
            int site = ActiveCampIndex;
            // HGW-342: round events and petitions belong to a rotating founded camp, not only the camp in view.
            int roundSite = EventSiteOrActive(activeRoundEventSite);
            int petitionSite = EventSiteOrActive(activePetitionSite);

            if (AgeEventsOn) { SyncQuietSide(); QueueQuietSide(); }
            else if (activeRoundEventId != 0 && RoundEventsEligible && RivalRoundEventAllowed
                && !HasWindowOfKindAnywhere(MainGameEventCardKind.RoundEvent)
                && !IsOnCooldown(roundSite, MainGameEventCardKind.RoundEvent))
            {
                EnqueueEventWindow(new MainGameDecisionWindowEntry
                {
                    kind = (int)MainGameEventCardKind.RoundEvent,
                    siteIndex = roundSite,
                    siteName = SiteDisplayName(roundSite),
                    hasDeadline = false,
                    priority = 1,
                    createdWeek = Week
                });
            }

            if (RivalClaimsEligible && activeRivalContestSector > 0 && activeRivalContestSector < planetSectors.Count
                && !planetSectors[activeRivalContestSector].Founded
                && RivalClaimProgress(activeRivalContestSector) >= RivalClaimWarnThreshold
                && !(RivalClaimProgress(activeRivalContestSector) >= 99.5f && WhyCannotContestSector(activeRivalContestSector).Length > 0)
                && !HasWindowFor(site, MainGameEventCardKind.RivalContest)
                && !IsOnCooldown(site, MainGameEventCardKind.RivalContest)
                && RivalContestDue(activeRivalContestSector))
            {
                NoteRivalContest(activeRivalContestSector);
                EnqueueEventWindow(new MainGameDecisionWindowEntry
                {
                    kind = (int)MainGameEventCardKind.RivalContest,
                    siteIndex = site,
                    siteName = planetSectors[activeRivalContestSector].Def.Name,
                    tileIndex = activeRivalContestSector,
                    hasDeadline = AgeEventsOn,
                    deadlineHoursLeft = AgeEventsOn ? AgeEventExpiryDays(7f) * 24f : -1f,
                    priority = 1,
                    createdWeek = Week
                });
            }

            if (!AgeEventsOn && activePetitionId != 0 && PetitionsEligible
                && !HasWindowOfKindAnywhere(MainGameEventCardKind.ColonistPetition)
                && !IsOnCooldown(petitionSite, MainGameEventCardKind.ColonistPetition))
            {
                EnqueueEventWindow(new MainGameDecisionWindowEntry
                {
                    kind = (int)MainGameEventCardKind.ColonistPetition,
                    siteIndex = petitionSite,
                    siteName = SiteDisplayName(petitionSite),
                    hasDeadline = false,
                    priority = 2,
                    createdWeek = Week
                });
            }
        }

        bool ExterminateWindowValid(MainGameDecisionWindowEntry e)
        {
            if (e == null || !TerraformChapterActive || ContractCancelled) return false;
            if (AgeEventsOn && IsQuietKind(e.Kind))
            {
                SyncQuietSide();
                return cardFlow.quietKind == e.kind && e.hasDeadline;
            }
            return e.Kind switch
            {
                MainGameEventCardKind.RoundEvent => activeRoundEventId != 0 && RoundEventsEligible && RivalRoundEventAllowed,
                MainGameEventCardKind.RivalContest => RivalClaimsEligible && e.tileIndex > 0 && e.tileIndex < planetSectors.Count && !planetSectors[e.tileIndex].Founded,
                MainGameEventCardKind.ColonistPetition => activePetitionId != 0 && PetitionsEligible,
                _ => false
            };
        }

        // ── Save / Load (clean defaults for older saves) ────────────────────

        internal void CaptureExterminateSlice(MainGameColonySnapshot snap)
        {
            if (snap == null) return;
            snap.exterminateSliceSaved = true;
            snap.powerComplaintCooldownHours = powerComplaintCooldownHours;
            snap.envComplaintCooldownHours = envComplaintCooldownHours;
            snap.envComplaintPreferCold = envComplaintPreferCold;
            snap.roundEventHoursLeft = roundEventHoursLeft;
            snap.lastRoundEventId = lastRoundEventId;
            snap.activeRoundEventId = activeRoundEventId;
            snap.petitionHoursLeft = petitionHoursLeft;
            snap.lastPetitionId = lastPetitionId;
            snap.activePetitionId = activePetitionId;
            snap.activePetitionerName = activePetitionerName ?? "";
            snap.petitionLoyaltyShift = petitionLoyaltyShift;
            snap.rivalWarnedMask = rivalWarnedMask;
            snap.activeRivalContestSector = activeRivalContestSector;
            snap.rivalClaimProgress.Clear();
            for (int i = 0; i < rivalClaimProgress.Length; i++)
                snap.rivalClaimProgress.Add(rivalClaimProgress[i]);
            snap.activeRoundEventSite = activeRoundEventSite;
            snap.activePetitionSite = activePetitionSite;
            snap.roundEventRotation = roundEventRotation;
            snap.petitionRotation = petitionRotation;
        }

        internal void RestoreExterminateSlice(MainGameColonySnapshot snap)
        {
            if (snap == null || !snap.exterminateSliceSaved)
            {
                exterminateSliceSaved = false;
                powerComplaintCooldownHours = 0f;
                envComplaintCooldownHours = 0f;
                envComplaintPreferCold = false;
                lastPowerComplaint = "";
                lastEnvComplaint = "";
                roundEventHoursLeft = RoundEventIntervalHours;
                lastRoundEventId = 0;
                activeRoundEventId = 0;
                petitionHoursLeft = PetitionIntervalHours;
                lastPetitionId = 0;
                activePetitionId = 0;
                activePetitionerName = "";
                petitionLoyaltyShift = 0;
                rivalWarnedMask = 0;
                activeRivalContestSector = -1;
                activeRoundEventSite = -1;
                activePetitionSite = -1;
                roundEventRotation = 0;
                petitionRotation = 0;
                for (int i = 0; i < rivalClaimProgress.Length; i++) rivalClaimProgress[i] = 0f;
                MainGameTharsisGlacier.ResetForNewRun();
                return;
            }

            exterminateSliceSaved = true;
            powerComplaintCooldownHours = Mathf.Max(0f, snap.powerComplaintCooldownHours);
            envComplaintCooldownHours = Mathf.Max(0f, snap.envComplaintCooldownHours);
            envComplaintPreferCold = snap.envComplaintPreferCold;
            roundEventHoursLeft = snap.roundEventHoursLeft > 0f ? snap.roundEventHoursLeft : RoundEventIntervalHours;
            lastRoundEventId = snap.lastRoundEventId;
            activeRoundEventId = snap.activeRoundEventId;
            petitionHoursLeft = snap.petitionHoursLeft > 0f ? snap.petitionHoursLeft : PetitionIntervalHours;
            lastPetitionId = snap.lastPetitionId;
            activePetitionId = snap.activePetitionId;
            activePetitionerName = snap.activePetitionerName ?? "";
            petitionLoyaltyShift = snap.petitionLoyaltyShift;
            rivalWarnedMask = snap.rivalWarnedMask;
            activeRivalContestSector = snap.activeRivalContestSector;
            activeRoundEventSite = snap.activeRoundEventSite;
            activePetitionSite = snap.activePetitionSite;
            roundEventRotation = Math.Max(0, snap.roundEventRotation);
            petitionRotation = Math.Max(0, snap.petitionRotation);
            for (int i = 0; i < rivalClaimProgress.Length; i++)
                rivalClaimProgress[i] = (snap.rivalClaimProgress != null && i < snap.rivalClaimProgress.Count)
                    ? Mathf.Clamp(snap.rivalClaimProgress[i], 0f, 100f)
                    : 0f;
        }
    }
}
