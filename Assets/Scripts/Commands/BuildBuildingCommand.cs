using GameDevTV.RTS.Player;
using GameDevTV.RTS.TechTree;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Utilities;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using System.Linq;
using GameDevTV.RTS.EventBus;
using GameDevTV.RTS.Events;
using GameDevTV.RTS.VisualScriptingStubs;

namespace GameDevTV.RTS.Commands
{
    /// <summary>
    /// Building placement command. Heavy logic (NavMesh sampling, sector snapping,
    /// Physics.OverlapBox orbital-drop crushing, spiral search) stays in C#.
    /// VS reads <see cref="Building"/> and supply state.
    /// </summary>
    [IncludeInSettings(true)]
    [CreateAssetMenu(fileName = "Build Building", menuName = "Units/Commands/Build Building")]
    public class BuildBuildingCommand : BaseCommand, IUnlockableCommand
    {
        /// <summary>The BuildingSO this command constructs.</summary>
        [Inspectable]
        [field: SerializeField] public BuildingSO Building { get; set; }

        /// <summary>When ≥ 0, this placement came from a hand card — consume that card on success.</summary>
        public int HandIndex { get; set; } = -1;

        /// <summary>
        /// True for expansion Command Posts only (auto-claim next free sector).
        /// Sector Command Center is geology-gated and free-placed.
        /// </summary>
        public bool IsCommandBuilding =>
            BuildingSiteRegistry.IsCommandPostBuilding(Building);

        public Vector3 SnapToNearestSector(Vector3 point)
        {
            // Ghost preview: resolve pad without unlocking. Actual place unlocks in Handle.
            if (IsCommandBuilding
                && GameDevTV.RTS.Utilities.SectorColonization.TryResolveCommandPostTargetSector(
                    point, out var sector, out _)
                && GameDevTV.RTS.Utilities.SectorColonization.TryGetCommandPostFocusPosition(
                    sector, out Vector3 claimPos))
            {
                return claimPos;
            }

            return point;
        }

        string StarshipPlacementBlock(Vector3 world)
        {
            if (!GameDevTV.RTS.MainGame.MainGameController.IsActive || Building == null) return null;
            if (BuildingSiteRegistry.IsCommandPostBuilding(Building)) return null;
            var ctrl = GameDevTV.RTS.MainGame.MainGameController.Instance;
            if (ctrl == null) return null;
            bool mapped = GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(Building, out var id);
            if (mapped && id == GameDevTV.RTS.MainGame.MainGameBuildingId.PowerCable) return null;
            bool wind = (mapped && id == GameDevTV.RTS.MainGame.MainGameBuildingId.WindTurbine)
                || WindTurbineMeshBuilder.IsWindBuilding(Building);
            Vector3 center = ColonyTileGrid.CellToWorld(ColonyTileGrid.WorldToCell(world), 0f);
            if (GameDevTV.RTS.MainGame.MainGameZonedPlacementPads.OverlapsFoundationDressing(center)
                || GameDevTV.RTS.MainGame.MainGameZonedPlacementPads.OverlapsFoundationDressing(world))
                return "That spot is on a floodlight or HESCO barrier.";
            if (!ctrl.IsTooCloseToStarship(center, wind) && !ctrl.IsTooCloseToStarship(world, wind)) return null;
            return wind ? GameDevTV.RTS.MainGame.MainGameColony.StarshipWindClearanceReason
                        : GameDevTV.RTS.MainGame.MainGameColony.StarshipClearanceReason;
        }

        public override bool CanHandle(CommandContext context)
        {
            // If the commandable itself is a builder and is already building, abort
            if (context.Commandable is IBuildingBuilder b && b.IsBuilding) return false;

            if (context.Hit.collider != null && context.Button == UnityEngine.InputSystem.LowLevel.MouseButton.Right)
            {
                return context.Hit.collider.TryGetComponent(out BaseBuilding building)
                    && Building == building.BuildingSO
                       && (building.Progress.State == BuildingProgress.BuildingState.Paused
                           || building.Progress.State == BuildingProgress.BuildingState.Destroyed
                       );
            }

            // Removed maximum Command Center limit to allow building multiple bases.
            
            // Check horizontal distance
            Vector3 targetPos = SnapToNearestSector(context.Hit.point);
            if (HandIndex >= 0 && !BuildingSiteRegistry.IsCommandPostBuilding(Building))
                targetPos = ColonyTileGrid.SnapForPlacement(targetPos, context.Owner, out _);
            targetPos = ColonyTileGrid.ApplyGroundY(targetPos);

            // Card plays: Materials waived under Colony Acts / MainGame; power is optional (not a place gate).
            if (HandIndex >= 0)
            {
                bool prologue = GameDevTV.RTS.MainGame.MainGameController.IsActive;
                bool colonyActs = ColonyActManager.Instance != null;
                if (!prologue && !colonyActs && !PowerGridManager.CanPlayBuildingForPower(Building, context.Owner))
                    return false;
                if (!prologue && !HasEnoughMaterialsForCard(context.Owner))
                    return false;
                if (!prologue && !HasEnoughWeeksForCard())
                    return false;
                if (BuildingSiteRegistry.IsCommandPostBuilding(Building)
                    && !GameDevTV.RTS.Utilities.SectorColonization.TryResolveCommandPostTargetSector(
                        targetPos, out _, out _))
                    return false;
                if (BuildingSiteRegistry.IsMineBuilding(Building))
                {
                    if (!DiscoverySystem.HasDiscoveredMineDeposit(Building))
                        return false;
                    // Prefer snapping onto the deposit tile under/near the cursor before validating.
                    if (DiscoverySystem.TrySnapToMineDeposit(Building, targetPos, out Vector3 mineSnap, out _))
                        targetPos = mineSnap;
                    if (!DiscoverySystem.IsOnDiscoveredMineDeposit(Building, targetPos))
                        return false;
                    // Acts: mines cannot claim the Command Post tile. MainGame deposits often sit on home/CP.
                    if (!prologue
                        && GameDevTV.RTS.Utilities.SectorColonization.IsReservedCommandPostTile(targetPos))
                        return false;
                }
                // MainGame Aquifer / climate tiles use ice-range Preview, not Acts deposit reservation.
                else if (!prologue
                    && !BuildingSiteRegistry.IsCommandPostBuilding(Building)
                    && DiscoverySystem.IsOnAnyMineableDeposit(targetPos))
                {
                    return false;
                }
                // MainGame occupancy is MainGameColony.Preview — not Acts Command Post pads.
                if (!prologue
                    && !BuildingSiteRegistry.IsCommandPostBuilding(Building)
                    && GameDevTV.RTS.Utilities.SectorColonization.IsReservedCommandPostTile(targetPos))
                    return false;
                if (StarshipPlacementBlock(targetPos) != null) return false;
                // MainGame uses ice-range / deposit rules, not Acts sector-feature geology.
                if (!prologue
                    && DiscoverySystem.TryGetRequiredSectorFeature(Building, out _)
                    && !DiscoverySystem.IsOnRequiredSectorFeature(Building, targetPos))
                    return false;
                return AllRestrictionsPass(targetPos, context.Owner, requireWorker: false);
            }

            return HasEnoughSupplies(context) && AllRestrictionsPass(targetPos, context.Owner);
        }

        public override void Handle(CommandContext context)
        {
            IBuildingBuilder builder = context.Commandable as IBuildingBuilder;

            bool isCommandPost = BuildingSiteRegistry.IsCommandPostBuilding(Building);

            // Snap to sector / tile, then pin Y to the visible planet mesh height field.
            Vector3 targetPos = SnapToNearestSector(context.Hit.point);

            // Card tiles snap to the Combolands square grid (join edges with neighbors).
            // Command Posts claim the focused / clicked sector pad instead.
            if (HandIndex >= 0)
            {
                if (isCommandPost)
                {
                    if (!GameDevTV.RTS.Utilities.SectorColonization.TryGetFocusedCommandPostPlacement(
                            context.Hit.point, out Vector3 claimPos, out _, out string cpFail))
                    {
                        ExplorationManager.NotifyPlacementFailed(
                            cpFail ?? "Q/E to an unclaimed sector, then place the Command Post there.",
                            context.Hit.point);
                        return;
                    }
                    targetPos = ColonyTileGrid.ApplyGroundY(claimPos);
                }
                else
                {
                    targetPos = ColonyTileGrid.SnapForPlacement(targetPos, context.Owner, out _);
                    if (BuildingSiteRegistry.IsMineBuilding(Building)
                        && DiscoverySystem.TrySnapToMineDeposit(Building, context.Hit.point, out Vector3 mineSnap, out _))
                    {
                        targetPos = mineSnap;
                    }
                    targetPos = ColonyTileGrid.ApplyGroundY(targetPos);
                }
            }
            else
            {
                targetPos = ColonyTileGrid.ApplyGroundY(targetPos);
            }

            // Check if this is the player's very first Command Post
            bool isFirstCommandPost = false;
            if (isCommandPost)
            {
                int existingCount = 0;
                var buildings = FindObjectsByType<BaseBuilding>(FindObjectsInactive.Exclude);
                foreach (var b in buildings)
                {
                    if (b != null && b.Owner == context.Owner && b.BuildingSO != null
                        && BuildingSiteRegistry.IsCommandPostBuilding(b.BuildingSO))
                    {
                        // Check if it's a player-placed building (which Unity names with "(Clone)")
                        if (b.name.Contains("Clone", System.StringComparison.OrdinalIgnoreCase))
                        {
                            existingCount++;
                        }
                    }
                }

                // First Command Post if no player-placed Command Post exists yet.
                // GlobalCommander (Universal Command Center) is the editor-placed starting base,
                // not a player Command Post, so we ignore it for this check.
                if (existingCount == 0)
                {
                    isFirstCommandPost = true;
                }
            }

                if (HandIndex >= 0)
                {
                    // MainGame owns placement gates (Preview / TryPlaceImmediate in PlayerInput).
                    bool prologue = GameDevTV.RTS.MainGame.MainGameController.IsActive;
                    bool colonyActs = ColonyActManager.Instance != null;
                    if (!prologue && !colonyActs && !PowerGridManager.CanPlayBuildingForPower(Building, context.Owner))
                    {
                        string reason = ExplainCardPlacementFailure(targetPos, context.Owner)
                            ?? "Not enough spare power to place this card.";
                        ExplorationManager.NotifyPlacementFailed(reason, targetPos);
                        return;
                    }

                    if (!prologue && !HasEnoughMaterialsForCard(context.Owner))
                    {
                        string reason = ExplainCardPlacementFailure(targetPos, context.Owner)
                            ?? $"Need materials to place {Building.Name}.";
                        ExplorationManager.NotifyPlacementFailed(reason, targetPos);
                        return;
                    }

                    if (!prologue && !HasEnoughWeeksForCard())
                    {
                        string reason = ExplainCardPlacementFailure(targetPos, context.Owner)
                            ?? "Not enough weeks left to play this card.";
                        ExplorationManager.NotifyPlacementFailed(reason, targetPos);
                        return;
                    }

                    if (!prologue
                        && BuildingSiteRegistry.IsCommandPostBuilding(Building)
                        && !GameDevTV.RTS.Utilities.SectorColonization.TryResolveCommandPostTargetSector(
                            context.Hit.point, out _, out string cpGateFail))
                    {
                        ExplorationManager.NotifyPlacementFailed(
                            cpGateFail ?? "Q/E to an unclaimed sector, then place the Command Post there.",
                            context.Hit.point);
                        return;
                    }

                    // Mines always require a matching discovered deposit (MainGame + Acts).
                    // MainGame already committed the hex the ghost showed. Do not jump to a different pad.
                    if (BuildingSiteRegistry.IsMineBuilding(Building))
                    {
                        if (!prologue
                            && DiscoverySystem.TrySnapToMineDeposit(Building, targetPos, out Vector3 mineSnap, out _))
                            targetPos = mineSnap;
                        if (!DiscoverySystem.HasDiscoveredMineDeposit(Building))
                        {
                            DiscoverySystem.TryGetMineResourceType(Building, out string type);
                            ExplorationManager.NotifyPlacementFailed(
                                $"Discover a {type ?? "resource"} deposit before placing this mine.",
                                targetPos);
                            return;
                        }
                        if (!DiscoverySystem.IsOnDiscoveredMineDeposit(Building, targetPos))
                        {
                            ExplorationManager.NotifyPlacementFailed(
                                "Place this mine on a discovered deposit of the matching resource.",
                                targetPos);
                            return;
                        }
                        if (!prologue
                            && GameDevTV.RTS.Utilities.SectorColonization.IsReservedCommandPostTile(targetPos))
                        {
                            ExplorationManager.NotifyPlacementFailed(
                                "That tile is the Command Post pad — mine a deposit on another tile.",
                                targetPos);
                            return;
                        }
                    }
                    else if (!prologue
                        && !BuildingSiteRegistry.IsCommandPostBuilding(Building)
                        && DiscoverySystem.IsOnAnyMineableDeposit(targetPos))
                    {
                        ExplorationManager.NotifyPlacementFailed(
                            "Deposit tiles are reserved for mines — place elsewhere.",
                            targetPos);
                        return;
                    }

                    if (!prologue
                        && !BuildingSiteRegistry.IsCommandPostBuilding(Building)
                        && GameDevTV.RTS.Utilities.SectorColonization.IsReservedCommandPostTile(targetPos))
                    {
                        ExplorationManager.NotifyPlacementFailed(
                            "That tile is reserved for the Command Post — place on an adjacent tile.",
                            targetPos);
                        return;
                    }

                    if (!prologue
                        && DiscoverySystem.TryGetRequiredSectorFeature(Building, out var needFeature)
                        && !DiscoverySystem.IsOnRequiredSectorFeature(Building, targetPos))
                    {
                        ExplorationManager.NotifyPlacementFailed(
                            $"Place {Building.Name} in a {DiscoverySystem.DescribeSectorFeature(needFeature)} sector.",
                            targetPos);
                        return;
                    }

                    if (!prologue && !AllRestrictionsPass(targetPos, context.Owner, requireWorker: false))
                    {
                        string reason = ExplainCardPlacementFailure(targetPos, context.Owner)
                            ?? "Can't place here.";
                        ExplorationManager.NotifyPlacementFailed(reason, targetPos);
                        return;
                    }

                    if (!prologue && !ReservedSiteBuildUtility.TrySpendMaterials(Building, context.Owner))
                    {
                        int need = ReservedSiteBuildUtility.GetMaterialsCost(Building);
                        ExplorationManager.NotifyPlacementFailed(
                            $"Need {need} Materials to place {Building.Name}.",
                            targetPos);
                        return;
                    }

                    string starshipBlock = StarshipPlacementBlock(targetPos);
                    if (starshipBlock != null)
                    {
                        ExplorationManager.NotifyPlacementFailed(starshipBlock, targetPos);
                        return;
                    }

                    Quaternion cardRot = prologue && !isCommandPost
                        ? Quaternion.Euler(0f, GameDevTV.RTS.MainGame.MainGameZonedPlacementPads.GetPadFacingYaw(targetPos), 0f)
                        : Quaternion.identity;
                    GameObject cardInstance = Instantiate(Building.Prefab, targetPos, cardRot);
                    if (cardInstance.TryGetComponent(out BaseBuilding cardBuilding))
                    {
                        if (prologue && !isCommandPost)
                        {
                            // Scaffolding over build weeks on the colony clock. The sim site
                            // (TryPlace) finishes on the same week ticks.
                            cardBuilding.BindBuildingDefinition(Building);
                            int weeks = 1;
                            if (GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(Building, out var buildId))
                                weeks = Mathf.Max(1, GameDevTV.RTS.MainGame.MainGameData.Get(buildId).BuildWeeks);
                            cardBuilding.gameObject.AddComponent<GameDevTV.RTS.MainGame.MainGameConstruction>()
                                .Begin(context.Owner, weeks);
                        }
                        else
                        {
                            // Card tiles finish instantly (Combolands-style); week spend + score flush in ConsumeCardAfterBuild.
                            cardBuilding.CompleteInstantCardPlace(context.Owner, Building);
                        }
                        // Command Posts must stay replayable across sectors — do not draft-lock them.
                        if (!isCommandPost)
                            BlueprintDraftManager.LockBuilding(Building.Name);
                        if (isCommandPost)
                            PlayerInput.FocusCameraOnWorldPosition(targetPos);
                        if (CardDeckController.Instance != null)
                        {
                            CardDeckController.Instance.ConsumeCardAfterBuild(HandIndex);
                            HandIndex = -1;
                            if (isCommandPost)
                                CardDeckController.Instance.NotifyCommandPostPlaced();
                        }
                    }

                    return;
                }

            if (isFirstCommandPost)
            {
                builder = null;
            }
            else
            {
                // Prefer a drone when one is free; otherwise self-construct.
                if (builder == null)
                {
                    float closestDist = float.MaxValue;
                    Worker[] workers = FindObjectsByType<Worker>(FindObjectsInactive.Exclude);
                    
                    foreach (var w in workers)
                    {
                        if (w.Owner == context.Owner && !w.IsBuilding)
                        {
                            float dist = Vector3.Distance(w.transform.position, targetPos);
                            if (dist < closestDist)
                            {
                                closestDist = dist;
                                builder = w;
                            }
                        }
                    }
                }
            }

            if (builder == null)
            {
                // No drone: still place with construction animation.
                if (!AllRestrictionsPass(targetPos, context.Owner, requireWorker: false))
                {
                    ExplorationManager.NotifyExplorationFailed("Can't place here.");
                    return;
                }

                if (!HasEnoughSupplies(context) && !isFirstCommandPost)
                {
                    ExplorationManager.NotifyExplorationFailed("Not enough materials.");
                    return;
                }

                GameObject instance = Instantiate(Building.Prefab, targetPos, Quaternion.identity);
                if (instance.TryGetComponent(out BaseBuilding newBuilding))
                {
                    newBuilding.BeginSelfConstruction(context.Owner, Building, Building.PlacementMaterial);
                    BlueprintDraftManager.LockBuilding(Building.Name);
                    if (CardDeckController.Instance != null)
                        CardDeckController.Instance.DrawCard();
                    GameFlowManager.Instance?.PlayerActed();
                }

                return;
            }

            if (context.Hit.collider != null && context.Hit.collider.TryGetComponent(out BaseBuilding building))
            {
                builder.ResumeBuilding(building);
            }
            else if (HasEnoughSupplies(context))
            {
                bool pass = AllRestrictionsPass(targetPos, context.Owner);
                if (pass)
                {
                    builder.Build(Building, targetPos);

                    // Consume blueprint immediately on placement
                    BlueprintDraftManager.LockBuilding(Building.Name);
                    if (CardDeckController.Instance != null)
                    {
                        CardDeckController.Instance.DrawCard();
                    }

                    // Trigger PlayerActed event
                    if (GameFlowManager.Instance != null)
                    {
                        GameFlowManager.Instance.PlayerActed();
                    }
                }
                else
                {
                    Debug.LogWarning($"[BuildBuildingCommand] Silent failure: AllRestrictionsPass failed at {targetPos} for building {Building.Name}");
                }
            }
            else
            {
                Debug.LogWarning($"[BuildBuildingCommand] Silent failure: Insufficient resources to build {Building.Name}");
            }
        }

        public override bool AllRestrictionsPass(Vector3 point)
        {
            return AllRestrictionsPass(point, Owner.Player1);
        }

        public bool AllRestrictionsPass(Vector3 point, Owner owner, bool requireWorker = true)
        {
            // Prevent placing multiple Command Posts in the same sector.
            // Ignore GlobalCommander (editor-placed starting base) — only count player-built "(Clone)" buildings.
            if (BuildingSiteRegistry.IsCommandPostBuilding(Building))
            {
                var sectorManager = GameDevTV.RTS.Environment.SectorManager.Instance;
                var sector = sectorManager?.GetNearestSector(point);
                if (sector != null)
                {
                    var buildings = FindObjectsByType<BaseBuilding>(FindObjectsInactive.Include);
                    foreach (var b in buildings)
                    {
                        if (b != null && b.Owner == owner && b.BuildingSO != null
                            && BuildingSiteRegistry.IsCommandPostBuilding(b.BuildingSO)
                            && !b.name.Contains("Ghost", System.StringComparison.OrdinalIgnoreCase)
                            && b.name.Contains("Clone", System.StringComparison.OrdinalIgnoreCase))
                        {
                            if (b.Progress.State != BuildingProgress.BuildingState.Destroyed
                                && sectorManager.GetNearestSector(b.transform.position) == sector)
                            {
                                return false;
                            }
                        }
                    }
                }
            }

            // Evaluate restrictions directly to ignore NavMesh holes!
            // The ground is covered in rocks which have NavMeshObstacles. This creates holes in the NavMesh.
            // If we strictly check IsFullyOnNavMesh, players can never place buildings!
            if (Restrictions != null)
            {
                bool isCommandPostRestriction = BuildingSiteRegistry.IsCommandPostBuilding(Building);

                foreach (BuildingRestrictionSO restriction in Restrictions)
                {
                    Collider[] colliders = restriction.HitDetectionStyle switch
                    {
                        BuildingRestrictionSO.OverlapStyle.Sphere => Physics.OverlapSphere(point, restriction.Radius, restriction.LayerMask),
                        BuildingRestrictionSO.OverlapStyle.Box => Physics.OverlapBox(point, restriction.Extents, Quaternion.identity, restriction.LayerMask),
                        _ => System.Array.Empty<Collider>()
                    };

                    int activeHits = 0;
                    foreach (var col in colliders)
                    {
                        if (col == null) continue;

                        var commandable = col.GetComponentInParent<AbstractCommandable>();
                        if (commandable != null)
                        {
                            // If placing a Command Post, ignore any editor pre-placed buildings (e.g. Universal Command Center / UCC starting base)
                            if (isCommandPostRestriction && !commandable.name.Contains("Clone", System.StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            if (commandable is BaseBuilding bld && bld.Progress.State == BuildingProgress.BuildingState.Destroyed)
                            {
                                continue;
                            }
                        }

                        activeHits++;
                    }

                    if (activeHits > 0)
                    {
                        // Command posts crush supplies, so ignore those restrictions
                        bool isSuppliesRestriction = (restriction.LayerMask.value & LayerMask.GetMask("Supplies")) != 0;
                        if (isCommandPostRestriction && isSuppliesRestriction) continue;
                        
                        return false;
                    }
                }
            }

            // Enforce worker requirement for standard buildings (skipped for reserved-site card builds).
            if (requireWorker && !BuildingSiteRegistry.IsCommandPostBuilding(Building))
            {
                Worker[] workers = FindObjectsByType<Worker>(FindObjectsInactive.Exclude);
                bool hasWorker = false;
                foreach (var w in workers)
                {
                    if (w.Owner == owner)
                    {
                        hasWorker = true;
                        break;
                    }
                }

                if (!hasWorker) return false;
            }

            // MainGame: Unreal ice-range rules live in MainGameColony.Preview — not Acts geology.
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive)
                return true;

            // Deposit tiles are mine-only (Command Posts still claim their reserved pad).
            if (!BuildingSiteRegistry.IsMineBuilding(Building)
                && !BuildingSiteRegistry.IsCommandPostBuilding(Building)
                && DiscoverySystem.IsOnAnyMineableDeposit(point))
            {
                return false;
            }
            if (!BuildingSiteRegistry.IsCommandPostBuilding(Building)
                && GameDevTV.RTS.Utilities.SectorColonization.IsReservedCommandPostTile(point))
            {
                return false;
            }

            // Check sector feature requirement for themed buildings (legacy non-card path).
            // Card plays also require standing in the matching feature sector.
            if (HandIndex < 0)
            {
                if (DiscoverySystem.TryGetRequiredSectorFeature(Building, out var needFeature))
                {
                    var nearestSector = SectorManager.Instance?.GetNearestSector(new Vector3(point.x, 0, point.z));
                    if (nearestSector != null
                        && nearestSector.Feature != needFeature
                        && nearestSector.IsExplored)
                    {
                        return false;
                    }
                }
            }
            else
            {
                if (!DiscoverySystem.IsBuildingGeologicallyAvailable(Building))
                    return false;
                if (!DiscoverySystem.IsOnRequiredSectorFeature(Building, point))
                    return false;
            }

            return true;
        }

        /// <summary>Human-readable reason a card tile cannot be placed at <paramref name="point"/>.</summary>
        public string ExplainCardPlacementFailure(Vector3 point, Owner owner)
        {
            if (Building == null) return "No building on this card.";
            string starshipBlock = StarshipPlacementBlock(ColonyTileGrid.SnapForPlacement(point, owner, out _));
            if (starshipBlock != null) return starshipBlock;

            bool prologue = GameDevTV.RTS.MainGame.MainGameController.IsActive;
            bool colonyActs = ColonyActManager.Instance != null;
            if (!prologue && colonyActs && !HasEnoughWeeksForCard())
            {
                int need = CardDeckController.GetWeekCost(Building);
                int have = ColonyActManager.Instance != null ? ColonyActManager.Instance.WeeksRemaining : 0;
                return $"Need {need} week{(need == 1 ? "" : "s")} to play {Building.Name} (have {have}).";
            }

            if (!prologue && !colonyActs && !PowerGridManager.CanPlayBuildingForPower(Building, owner))
            {
                float gen = PowerGridManager.GetBoardPowerGeneration(owner);
                float used = PowerGridManager.GetBoardPowerUpkeep(owner);
                float need = PowerGridManager.GetBuildingPowerUpkeep(Building);
                float free = gen - used;
                return $"Not enough spare power for {Building.Name} " +
                       $"(needs +{need:0.#}; {gen:0.#} gen / {used:0.#} used / {free:0.#} free). " +
                       "Build more Solar or demolish consumers.";
            }

            if (!prologue)
            {
                int matCost = ReservedSiteBuildUtility.GetMaterialsCost(Building);
                int haveMats = Supplies.Materials != null && Supplies.Materials.TryGetValue(owner, out int m) ? m : 0;
                if (matCost > 0 && haveMats < matCost)
                    return $"Need {matCost} Materials (have {haveMats}).";
            }

            if (BuildingSiteRegistry.IsCommandPostBuilding(Building))
            {
                if (!GameDevTV.RTS.Utilities.SectorColonization.TryResolveCommandPostTargetSector(
                        point, out _, out string cpFail))
                {
                    return cpFail
                        ?? "Q/E to an unclaimed sector, then place the Command Post there.";
                }
            }

            if (BuildingSiteRegistry.IsMineBuilding(Building))
            {
                if (!DiscoverySystem.HasDiscoveredMineDeposit(Building))
                {
                    DiscoverySystem.TryGetMineResourceType(Building, out string type);
                    return $"Discover a {type ?? "resource"} deposit first.";
                }
                if (!DiscoverySystem.IsOnDiscoveredMineDeposit(Building, point))
                    return "Place this mine on the matching discovered deposit tile.";
                if (!prologue
                    && GameDevTV.RTS.Utilities.SectorColonization.IsReservedCommandPostTile(point))
                    return "That tile is the Command Post pad — mine a deposit on another tile.";
            }
            else if (!prologue
                && !BuildingSiteRegistry.IsCommandPostBuilding(Building)
                && DiscoverySystem.IsOnAnyMineableDeposit(point))
            {
                return "Deposit tiles are reserved for mines — place elsewhere.";
            }

            if (!BuildingSiteRegistry.IsCommandPostBuilding(Building)
                && GameDevTV.RTS.Utilities.SectorColonization.IsReservedCommandPostTile(point))
            {
                return "That tile is reserved for the Command Post — place on an adjacent tile.";
            }

            if (!GameDevTV.RTS.MainGame.MainGameController.IsActive
                && DiscoverySystem.TryGetRequiredSectorFeature(Building, out var feature))
            {
                string featureName = DiscoverySystem.DescribeSectorFeature(feature);
                if (!DiscoverySystem.IsSectorFeatureDiscovered(feature))
                    return $"Discover a {featureName} sector first (Q/E to scan sectors).";
                if (!DiscoverySystem.IsOnRequiredSectorFeature(Building, point))
                {
                    return $"Place {Building.Name} in a {featureName} sector — {DiscoverySystem.DescribeFeaturePlacementHint(feature)}.";
                }
            }

            if (!AllRestrictionsPass(point, owner, requireWorker: false))
            {
                // Overlap is the usual card-place blocker after power/materials.
                if (Restrictions != null)
                {
                    foreach (BuildingRestrictionSO restriction in Restrictions)
                    {
                        Collider[] colliders = restriction.HitDetectionStyle switch
                        {
                            BuildingRestrictionSO.OverlapStyle.Sphere =>
                                Physics.OverlapSphere(point, restriction.Radius, restriction.LayerMask),
                            BuildingRestrictionSO.OverlapStyle.Box =>
                                Physics.OverlapBox(point, restriction.Extents, Quaternion.identity, restriction.LayerMask),
                            _ => System.Array.Empty<Collider>()
                        };
                        foreach (var col in colliders)
                        {
                            if (col == null) continue;
                            var other = col.GetComponentInParent<BaseBuilding>();
                            if (other != null
                                && other.Progress.State != BuildingProgress.BuildingState.Destroyed)
                            {
                                string otherName = other.ResolvedBuildingSO != null
                                    ? other.ResolvedBuildingSO.Name
                                    : other.name;
                                return $"Blocked — too close to {otherName}. Move to an empty tile.";
                            }
                        }
                    }
                }

                // Grid-occupied neighbor / sticky cell occupied.
                var cell = ColonyTileGrid.WorldToCell(point);
                if (ColonyTileGrid.GetOccupiedCells(owner).Contains(cell))
                    return "That tile is already occupied. Move to an empty square.";

                return "Can't place here — tile blocked or invalid ground.";
            }

            return null;
        }

        public override bool IsLocked(CommandContext context)
        {
            if (Building == null) return false;

            // Check if the tech tree is unlocked (card plays bypass — unlock happens on consume).
            if (HandIndex < 0 && !BlueprintDraftManager.IsBuildingUnlocked(Building)) return true;

            // Expansion Command Posts: locked when every sector already has one.
            if (BuildingSiteRegistry.IsCommandPostBuilding(Building))
            {
                if (GameDevTV.RTS.Utilities.SectorColonization.GetNextFreeSectorIndex() < 0)
                    return true;

                // Hand card plays ignore tech-tree lock; Materials still apply until economy pivot.
                if (HandIndex >= 0)
                    return !HasEnoughMaterialsForCard(context.Owner) || !HasEnoughWeeksForCard();

                return !HasEnoughSupplies(context)
                    || (Building.TechTree != null && !Building.TechTree.IsUnlocked(context.Owner, Building));
            }
            if (HandIndex >= 0)
                return !HasEnoughMaterialsForCard(context.Owner) || !HasEnoughWeeksForCard();
            return !HasEnoughSupplies(context) || (Building.TechTree != null && !Building.TechTree.IsUnlocked(context.Owner, Building));
        }
        public UnlockableSO[] GetUnmetDependencies(Owner owner)
        {
            if (Building.TechTree == null) return new UnlockableSO[0];
            return Building.TechTree.GetUnmetDependencies(owner, Building);
        }

        private bool HasEnoughWeeksForCard()
        {
            if (ColonyActManager.Instance == null) return true;
            int need = CardDeckController.GetWeekCost(Building);
            return ColonyActManager.Instance.WeeksRemaining >= need;
        }

        private bool HasEnoughSupplies(CommandContext context)
        {
            return HasEnoughMaterialsForCard(context.Owner);
        }

        private bool HasEnoughMaterialsForCard(Owner owner)
        {
            if (Building == null) return true;
            int materialsCost = ReservedSiteBuildUtility.GetMaterialsCost(Building);
            if (materialsCost <= 0) return true;
            if (Supplies.Materials == null) return false;
            return Supplies.Materials.TryGetValue(owner, out int have) && have >= materialsCost;
        }
    }
}
