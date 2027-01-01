using System;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Mine building on a discovered deposit — weekly typed stock credit + harvest drone VFX.
    /// </summary>
    public class MainGameMineExtractor : MonoBehaviour
    {
        public MainGameResourceId ResourceType { get; private set; }
        public GatherableSupply Deposit { get; private set; }

        MainGameHarvestDrones drones;
        Func<int, int> takeDelegate;
        bool registered;

        public void Bind(MainGameResourceId type, GatherableSupply deposit)
        {
            Unregister();
            ResourceType = type;
            Deposit = deposit;
            takeDelegate ??= TakeFromDeposit;
            Register();
            EnsureDrones();
        }

        void OnEnable()
        {
            if (Deposit != null) Register();
        }

        void OnDisable() => Unregister();

        void OnDestroy()
        {
            Unregister();
            if (drones != null)
            {
                drones.Clear();
                Destroy(drones);
                drones = null;
            }
        }

        void Register()
        {
            if (registered || Deposit == null) return;
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (colony == null) return;
            takeDelegate ??= TakeFromDeposit;
            colony.RegisterMineSource(ResourceType, takeDelegate);
            registered = true;
        }

        void Unregister()
        {
            if (!registered) return;
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (takeDelegate != null)
                colony?.UnregisterMineSource(takeDelegate);
            registered = false;
        }

        // M84: fractional carry for the Secondary Deep Vein once the primary deposit is worked out.
        double deepVeinCarry;

        /// <summary>This mine's pad is worked out and now draws on its Secondary Deep Vein (M84).</summary>
        public bool OnDeepVein => MainGameDeepVein.IsDeepVein(Deposit);

        int TakeFromDeposit(int want)
        {
            if (Deposit == null || want <= 0) return 0;
            // M84: a depleted pad keeps producing from its endless Secondary Deep Vein at a reduced share.
            if (Deposit.Amount <= 0)
                return MainGameDeepVein.Take(Deposit, want, ref deepVeinCarry);
            int g = Mathf.Min(want, Mathf.Max(0, Deposit.Amount));
            if (g <= 0) return 0;
            Deposit.Amount -= g;
            if (Deposit.Amount <= 0)
            {
                MainGameDeepVein.Announce(Deposit, ResourceType);
                deepVeinCarry += (want - g) * (double)MainGameDeepVein.Share(MainGameController.Instance != null ? MainGameController.Instance.Colony : null);
            }
            return g;
        }

        void EnsureDrones()
        {
            if (drones == null)
                drones = gameObject.AddComponent<MainGameHarvestDrones>();
            drones.Begin(transform.position, 2);
        }

        /// <summary>Find a discovered deposit of this type on the same colony tile as <paramref name="world"/>.</summary>
        public static GatherableSupply FindDepositAt(Vector3 world, MainGameResourceId type)
        {
            var cell = ColonyTileGrid.WorldToCell(world);
            GatherableSupply best = null;
            float bestDist = float.MaxValue;
            foreach (var hr in UnityEngine.Object.FindObjectsByType<HiddenResource>(FindObjectsInactive.Exclude))
            {
                if (hr == null || !hr.IsDiscovered) continue;
                if (!MainGameResourceIdUtil.NamesMatch(type, hr.ResourceTypeName))
                    continue;
                if (ColonyTileGrid.WorldToCell(hr.transform.position) != cell) continue;
                if (!hr.TryGetComponent(out GatherableSupply gs)) continue;
                float d = (hr.transform.position - world).sqrMagnitude;
                if (d >= bestDist) continue;
                bestDist = d;
                best = gs;
            }
            return best;
        }

        public static bool TryAttachToBuilding(BaseBuilding building, BuildingSO so, bool refreshHand = true)
        {
            if (!MainGameController.IsActive || building == null || so == null) return false;
            if (!DiscoverySystem.TryGetMineResourceType(so, out string typeName)) return false;
            if (!MainGameResourceIdUtil.TryParse(typeName, out var id)) return false;

            var deposit = FindDepositAt(building.transform.position, id);
            if (deposit == null) return false;

            var existing = building.GetComponent<MainGameMineExtractor>();
            if (existing == null) existing = building.gameObject.AddComponent<MainGameMineExtractor>();
            existing.Bind(id, deposit);

            var colony = MainGameController.Instance?.Colony;
            if (colony != null)
            {
                colony.MarkResourceKnown(id);
                if (refreshHand)
                    MainGameController.Instance.RefreshHandUnlocks();
            }
            return true;
        }

        /// <summary>
        /// Re-attach extractors on finished mine buildings. Self-heals a Deep-Core that
        /// completed before the Minerals/Materials name match was fixed.
        /// </summary>
        static BaseBuilding[] cachedSceneBuildings;
        static int cachedSceneBuildingVersion = -1;

        static BaseBuilding[] SceneBuildings()
        {
            int v = BaseBuilding.SceneBuildingVersion;
            if (cachedSceneBuildings == null || cachedSceneBuildingVersion != v)
            {
                cachedSceneBuildings = UnityEngine.Object.FindObjectsByType<BaseBuilding>(FindObjectsInactive.Exclude);
                cachedSceneBuildingVersion = v;
            }
            return cachedSceneBuildings;
        }

        public static int RebindFinishedMines()
        {
            if (!MainGameController.IsActive) return 0;
            int bound = 0;
            foreach (var building in SceneBuildings())
            {
                if (building == null || building.Owner != Owner.Player1) continue;
                if (building.Progress.State != BuildingProgress.BuildingState.Completed) continue;
                var so = building.ResolvedBuildingSO != null ? building.ResolvedBuildingSO : building.BuildingSO;
                if (so == null) continue;
                var existing = building.GetComponent<MainGameMineExtractor>();
                if (existing != null && existing.Deposit != null)
                {
                    bound++;
                    continue;
                }
                if (TryAttachToBuilding(building, so, refreshHand: false))
                    bound++;
            }
            return bound;
        }

        /// <summary>A completed Deep-Core (Materials mine) exists in the world, even if it is not bound yet.</summary>
        public static bool AnyCompletedMaterialsMineBuilding()
        {
            if (!MainGameController.IsActive) return false;
            foreach (var building in SceneBuildings())
            {
                if (building == null || building.Owner != Owner.Player1) continue;
                if (building.Progress.State != BuildingProgress.BuildingState.Completed) continue;
                var so = building.ResolvedBuildingSO != null ? building.ResolvedBuildingSO : building.BuildingSO;
                if (so == null) continue;
                if (!DiscoverySystem.TryGetMineResourceType(so, out string typeName)) continue;
                if (MainGameResourceIdUtil.NamesMatch(MainGameResourceId.Minerals, typeName))
                    return true;
            }
            return false;
        }
    }
}
