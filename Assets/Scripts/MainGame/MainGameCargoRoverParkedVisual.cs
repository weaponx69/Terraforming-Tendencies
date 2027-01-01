using System.Collections.Generic;
using GameDevTV.RTS.Player;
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
            if (Time.unscaledTime < nextLook && commandPost != null)
            {
                SyncPose();
                // HGW-417: re-place from the park anchor, then keep the pressurized rover clear of the burial mound.
                var earlyCol = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
                if (earlyCol != null) SyncPressurized(earlyCol, earlyCol.HasFlatbed);
                return;
            }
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
            ClearPressurizedOfSolids();
        }

        // ── HGW-417 (Brian 2026-12-30): the parked pressurized rover sat nose-first inside the Starship's full-coverage
        // regolith burial mound. Push the parked pose straight out from the Starship until the rover's own bounds clear the
        // mound skirt (and nearby buildings) with visible breathing room. Re-checked continuously, so burying or
        // unburying the Starship moves the rover out or back to its usual spot. ──

        const float RoverClearance = 0.45f; // world units, ~1.1 m of breathing room
        static readonly List<Bounds> solidScratch = new List<Bounds>();
        static readonly List<Renderer> rendererScratch = new List<Renderer>();

        void ClearPressurizedOfSolids()
        {
            if (pressurizedRoot == null || commandPost == null) return;
            CollectSolids(commandPost);
            if (solidScratch.Count == 0) return;
            if (!TryBounds(pressurizedRoot.transform, out Bounds rb)) return;
            // Search outward from the normal park spot for the nearest pose whose bounds clear the mound and nearby
            // buildings (pushing straight away could run through a neighbouring building and end up far off).
            Vector3 shift = Vector3.zero;
            if (OverlapsSolid(rb))
            {
                bool found = false;
                float bestD = float.MaxValue;
                for (float r = 0.2f; r <= 14f && !found; r += 0.2f)
                {
                    for (int k = 0; k < 32; k++)
                    {
                        float a = k * Mathf.PI * 2f / 32f;
                        Vector3 cand = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                        Bounds cur = rb;
                        cur.center += cand;
                        if (OverlapsSolid(cur)) continue;
                        if (r < bestD) { bestD = r; shift = cand; found = true; }
                    }
                }
            }
            if (shift.sqrMagnitude < 1e-8f) return;
            Vector3 p = pressurizedRoot.transform.position + shift;
            pressurizedRoot.transform.position = p;
            MainGamePressurizedRoverMesh.SeatHome(pressurizedRoot.transform, pressurizedRoot.transform.eulerAngles.y);
        }

        static bool OverlapsSolid(Bounds rover)
        {
            for (int i = 0; i < solidScratch.Count; i++)
            {
                Bounds s = solidScratch[i];
                if (rover.max.x + RoverClearance < s.min.x || rover.min.x - RoverClearance > s.max.x) continue;
                if (rover.max.z + RoverClearance < s.min.z || rover.min.z - RoverClearance > s.max.z) continue;
                return true;
            }
            return false;
        }

        static bool TryBounds(Transform t, out Bounds b)
        {
            b = default;
            bool any = false;
            rendererScratch.Clear();
            t.GetComponentsInChildren(false, rendererScratch);
            for (int i = 0; i < rendererScratch.Count; i++)
            {
                var r = rendererScratch[i];
                if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }

        static bool UnderMound(Transform t, Transform stop)
        {
            for (var c = t; c != null && c != stop; c = c.parent)
                if (c.name == MainGameRegolithBurialVisuals.MoundName) return true;
            return false;
        }

        /// <summary>Starship burial mound + nearby finished buildings (XZ bounds). The bare Starship hull is left to the
        /// existing park anchor, which already sits outside it.</summary>
        void CollectSolids(Transform cp)
        {
            solidScratch.Clear();
            for (int i = 0; i < cp.childCount; i++)
            {
                var c = cp.GetChild(i);
                if (c.name == MainGameRegolithBurialVisuals.MoundName && c.gameObject.activeInHierarchy && TryBounds(c, out Bounds mb))
                    solidScratch.Add(mb);
            }
            var buildings = BaseBuilding.ActiveBuildings;
            for (int bi = 0; bi < buildings.Count; bi++)
            {
                var bb = buildings[bi];
                if (bb == null || !bb.isActiveAndEnabled) continue;
                if (bb.transform == cp || bb.transform.IsChildOf(cp) || cp.IsChildOf(bb.transform)) continue;
                if (bb.BuildingSO != null && bb.BuildingSO.Name.IndexOf("Command Post", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (bb.TryGetComponent<MainGameConstruction>(out var job) && !job.IsFinished) continue;
                if (ColonyTileGrid.HorizontalDistSq(bb.transform.position, cp.position) > 30f * 30f) continue;
                Bounds b = default;
                bool any = false;
                float baseY = bb.transform.position.y;
                rendererScratch.Clear();
                bb.GetComponentsInChildren(false, rendererScratch);
                for (int ri = 0; ri < rendererScratch.Count; ri++)
                {
                    var r = rendererScratch[ri];
                    if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
                    bool mound = UnderMound(r.transform, bb.transform);
                    if (!mound && r.bounds.min.y > baseY + 1.2f) continue;
                    string rn = r.gameObject.name;
                    if (!mound && (rn.IndexOf("label", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || rn.IndexOf("cable", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || rn.IndexOf("marker", System.StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                rendererScratch.Clear();
                if (any) solidScratch.Add(b);
            }
        }

        const float HomePressurizedBesideFlatbed = 3.3f;
    }
}