using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Parks the procedural cargo flatbed rover beside the Home Camp Command Post when the colony owns a flatbed, and
    /// (HGW-254) the Blender pressurized Mars rover (TT_MarsRover) beside it when the colony owns a pressurized rover.
    /// Outpost camps use <see cref="MainGameOutpostHubVisual"/> instead. Convoy PR B can read <see cref="LogisticsAnchor"/>.
    /// </summary>
    public sealed class MainGameCargoRoverParkedVisual : MonoBehaviour
    {
        public static MainGameCargoRoverParkedVisual Instance { get; private set; }

        /// <summary>Last world pose used for the parked rover (valid when <see cref="HasParkedBody"/>).</summary>
        public static Vector3 LogisticsAnchor { get; private set; }
        public static float LogisticsYaw { get; private set; }
        public static bool HasParkedBody => Instance != null && Instance.roverRoot != null && Instance.roverRoot.activeSelf;

        GameObject roverRoot;
        GameObject pressurizedRoot;
        Transform commandPost;
        float nextLook;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("MainGameCargoRoverParkedVisual");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<MainGameCargoRoverParkedVisual>();
        }

        public static void Refresh()
        {
            if (Instance != null) { Instance.nextLook = 0f; Instance.Tick(); }
            MainGameOutpostHubVisual.Refresh();
        }

        void LateUpdate() => Tick();

        void Tick()
        {
            if (!MainGameController.IsActive)
            {
                Hide();
                HidePressurized();
                commandPost = null;
                return;
            }
            if (MainGameOutpostHub.IsOutpost)
            {
                Hide();
                HidePressurized();
                if (commandPost == null)
                    commandPost = StarshipCommandPostMesh.FindCommandPost();
                var outpostCol = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
                if (outpostCol != null && (outpostCol.HasFlatbed || outpostCol.HasRover) && commandPost != null
                    && CargoRoverVehicleMesh.TryGetParkAnchor(commandPost, outpostCamp: true, out Vector3 ap, out float ay))
                {
                    LogisticsAnchor = ap;
                    LogisticsYaw = ay;
                }
                return;
            }
            if (Time.unscaledTime < nextLook && commandPost != null) { SyncPose(); return; }
            nextLook = Time.unscaledTime + 0.35f;

            if (commandPost == null)
                commandPost = StarshipCommandPostMesh.FindCommandPost();

            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            // HGW-254: the flatbed slot only shows the flatbed; owning only the pressurized rover no longer shows a flatbed.
            bool want = col != null && col.HasFlatbed;
            SyncPressurized(col, want);
            if (!want || commandPost == null)
            {
                Hide();
                return;
            }
            if (roverRoot == null)
                roverRoot = CargoRoverVehicleMesh.Spawn(null, Vector3.zero, 0f, snapToGround: false);
            if (!roverRoot.activeSelf) roverRoot.SetActive(true);
            SyncPose();
        }

        void SyncPose()
        {
            if (roverRoot == null || commandPost == null) return;
            if (!CargoRoverVehicleMesh.TryGetParkAnchor(commandPost, outpostCamp: false, out Vector3 pos, out float yaw))
                return;
            roverRoot.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            CargoRoverVehicleMesh.SnapToGround(roverRoot.transform, CargoRoverVehicleMesh.SharedMesh);
            LogisticsAnchor = roverRoot.transform.position;
            LogisticsYaw = roverRoot.transform.eulerAngles.y;
        }

        void Hide()
        {
            if (roverRoot != null && roverRoot.activeSelf) roverRoot.SetActive(false);
        }

        void HidePressurized()
        {
            if (pressurizedRoot != null && pressurizedRoot.activeSelf) pressurizedRoot.SetActive(false);
        }

        /// <summary>HGW-254: parked pressurized rover at Home Camp. Alone it takes the flatbed's parking spot; with the flatbed
        /// parked it stands beside it, further along the same side of the Starship, clear of the flatbed and the hopper pad spot.</summary>
        void SyncPressurized(MainGameColony col, bool flatbedShown)
        {
            if (col == null || !col.HasRover || commandPost == null)
            {
                HidePressurized();
                return;
            }
            if (pressurizedRoot == null)
                pressurizedRoot = MainGamePressurizedRoverMesh.Spawn(null, MainGamePressurizedRoverMesh.HomeParkedName);
            if (pressurizedRoot == null) return;
            if (!pressurizedRoot.activeSelf) pressurizedRoot.SetActive(true);
            if (!CargoRoverVehicleMesh.TryGetParkAnchor(commandPost, outpostCamp: false, out Vector3 pos, out float yaw))
                return;
            if (flatbedShown)
            {
                Vector3 along = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                along.y = 0f;
                if (along.sqrMagnitude > 0.001f) along.Normalize();
                pos += along * HomePressurizedBesideFlatbed;
            }
            pressurizedRoot.transform.position = pos;
            MainGamePressurizedRoverMesh.SeatHome(pressurizedRoot.transform, yaw);
        }

        const float HomePressurizedBesideFlatbed = 3.3f;
    }
}