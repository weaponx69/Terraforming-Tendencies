using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Parks the procedural cargo flatbed rover beside the Home Camp Command Post when <see cref="MainGameMobility.HasRover"/> is true.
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
        Transform commandPost;
        float nextLook;
        bool unparented;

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
                commandPost = null;
                return;
            }
            if (MainGameOutpostHub.IsOutpost)
            {
                Hide();
                if (commandPost == null)
                    commandPost = StarshipCommandPostMesh.FindCommandPost();
                var outpostCol = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
                if (outpostCol != null && outpostCol.HasRover && commandPost != null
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
            bool want = col != null && col.HasRover;
            if (!want || commandPost == null)
            {
                Hide();
                return;
            }
            if (roverRoot == null)
            {
                roverRoot = CargoRoverVehicleMesh.Spawn(commandPost, Vector3.zero, 0f, snapToGround: false);
                unparented = false;
            }
            if (!unparented)
            {
                roverRoot.transform.SetParent(null, true);
                unparented = true;
            }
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
    }
}