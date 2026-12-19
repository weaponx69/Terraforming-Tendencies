using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK 26 / Mars hopper: when the loaded camp owns a hopper, park the procedural lander on the landing zone beside the hub
    /// (Starship landing pad at Home Camp, Outpost Landing Pad / Command Center at outposts). Cosmetic only.
    /// </summary>
    public sealed class MainGameHopperCampVisual : MonoBehaviour
    {
        public const string VisualChild = "CampHopperVisual";
        /// <summary>Outpost landing pad deck height in hub-local metres (matches OutpostHubVisual pad trim).</summary>
        public const float OutpostDeckLocalY = 0.29f;
        static MainGameHopperCampVisual instance;
        Transform cp;
        GameObject hopper;
        bool shown;
        int repairShown = -1;
        int lastCamp = -1;
        int lastLayout = -1; // 0 home, 1 outpost pad, 2 outpost command center
        float nextLook;

        // Hub-root offsets in upright metres (cleared of the outpost rover and off the main foot traffic line).
        static readonly Vector3 HomePadOffset = new Vector3(7.5f, 0f, 4.8f);
        static readonly float HomeYaw = -24f;
        // HGW-254: was (-2.4, 0, 2.2), which overlapped the landing pad supply module; now on the open +Z side of the pad,
        // clear of the supply module, crates, beacon mast and both parked rovers.
        static readonly Vector3 OutpostPadOffset = new Vector3(0f, 0f, 2.8f);
        static readonly float OutpostYaw = 35f;
        // HGW-254: was (-3.6, 0, -2.8) (4.6 from the hub centre), inside the inflatable Command Center body (scaled 1.25 it
        // reaches about 6-8 units), so the hopper was hidden inside the building. Now on the open +Z apron outside it, clear of
        // the parked flatbed (+X side) and the parked pressurized rover (-X side).
        static readonly Vector3 OutpostCcOffset = new Vector3(0f, 0f, 7.6f);
        static readonly float OutpostCcYaw = 15f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("MainGameHopperCampVisual");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameHopperCampVisual>();
        }

        public static void Refresh()
        {
            if (instance != null)
            {
                instance.shown = false;
                instance.repairShown = -1;
                instance.nextLook = 0f;
                instance.Tick();
            }
        }

        void LateUpdate() => Tick();

        void Tick()
        {
            if (!MainGameController.IsActive)
            {
                cp = null;
                Hide();
                return;
            }
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null || !col.HasHopper)
            {
                Hide();
                lastCamp = -1;
                return;
            }
            if (col.ActiveCampIndex != lastCamp)
            {
                lastCamp = col.ActiveCampIndex;
                cp = null;
                shown = false;
                repairShown = -1;
                if (hopper != null) { Destroy(hopper); hopper = null; }
            }
            if (cp == null)
            {
                if (Time.unscaledTime < nextLook) return;
                nextLook = Time.unscaledTime + 0.5f;
                cp = StarshipCommandPostMesh.FindCommandPost();
                if (cp == null) return;
                shown = false;
                repairShown = -1;
            }
            int layout = MainGameOutpostHub.IsOutpost ? (MainGameOutpostHub.CommandCenterBuilt ? 2 : 1) : 0;
            if (layout != lastLayout)
            {
                lastLayout = layout;
                shown = false;
                repairShown = -1;
                if (hopper != null) { Destroy(hopper); hopper = null; }
            }
            int repair = col.HopperRepairShifts;
            if (hopper != null && shown && repairShown == repair) return;
            EnsureHopper(col, repair);
        }

        void Hide()
        {
            shown = false;
            repairShown = -1;
            if (hopper != null) hopper.SetActive(false);
        }

        void EnsureHopper(MainGameColony col, int repairShifts)
        {
            bool repair = repairShifts > 0;
            if (hopper == null)
            {
                var existing = cp.Find(VisualChild);
                if (existing != null) hopper = existing.gameObject;
            }
            if (hopper == null || repairShown != repairShifts)
            {
                if (hopper != null) Destroy(hopper);
                var root = NewCampRoot(cp);
                hopper = root;
                bool outpost = MainGameOutpostHub.IsOutpost;
                bool cc = outpost && MainGameOutpostHub.CommandCenterBuilt;
                Vector3 pos = cc ? OutpostCcOffset : outpost ? OutpostPadOffset : HomePadOffset;
                float yaw = cc ? OutpostCcYaw : outpost ? OutpostYaw : HomeYaw;
                HopperVehicleMesh.CreateInstance(root.transform, pos, yaw, repair);
                bool onOutpostPad = outpost && !cc;
                SnapToGround(root.transform, pos, onOutpostPad);
            }
            if (hopper != null && !hopper.activeSelf) hopper.SetActive(true);
            shown = true;
            repairShown = repairShifts;
        }

        static GameObject NewCampRoot(Transform commandPost)
        {
            var go = new GameObject(VisualChild);
            go.transform.SetParent(commandPost, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.rotation = Quaternion.Euler(0f, commandPost.eulerAngles.y, 0f);
            Vector3 ls = commandPost.lossyScale;
            go.transform.localScale = new Vector3(
                1f / Mathf.Max(0.05f, Mathf.Abs(ls.x)),
                1f / Mathf.Max(0.05f, Mathf.Abs(ls.y)),
                1f / Mathf.Max(0.05f, Mathf.Abs(ls.z)));
            return go;
        }

        static void SnapToGround(Transform root, Vector3 localPos, bool onOutpostLandingPad)
        {
            var hop = root.Find(HopperVehicleMesh.RootName);
            if (hop == null) return;
            Vector3 world = root.TransformPoint(localPos);
            bool skipStarshipPad = MainGameOutpostHub.IsOutpost;
            float groundY = SampleFootingY(world, skipStarshipPad);
            // HGW-254: beside the Command Center the hopper now parks outside the foundation skirt on the bare terrain, so
            // it is seated on the terrain under its feet (no longer lifted to the raised hub base).
            if (onOutpostLandingPad)
                groundY = Mathf.Max(groundY, OutpostDeckWorldY(root, localPos));
            else if (!MainGameOutpostHub.IsOutpost && StarshipCommandPostMesh.LandingPadHeightAt(world, out float padY) && padY > groundY)
                groundY = padY;
            float scale = hop.lossyScale.y;
            float rx = HopperVehicleMesh.FootprintRadiusM * scale * 0.72f;
            float rz = rx;
            Quaternion rot = hop.rotation;
            Vector3[] corners =
            {
                rot * new Vector3(-rx, 0f, -rz),
                rot * new Vector3( rx, 0f, -rz),
                rot * new Vector3(-rx, 0f,  rz),
                rot * new Vector3( rx, 0f,  rz),
            };
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 p = world + corners[i];
                float gy = SampleFootingY(p, skipStarshipPad);
                if (onOutpostLandingPad)
                    gy = Mathf.Max(gy, OutpostDeckWorldY(root, localPos));
                groundY = Mathf.Max(groundY, gy);
            }
            float footWorldY = hop.TransformPoint(new Vector3(0f, HopperVehicleMesh.FootPadContactY, 0f)).y;
            hop.position += Vector3.up * (groundY - footWorldY);
        }

        /// <summary>Deck height of the outpost landing pad. Fix #2: the hub is seated on the highest terrain under its footprint
        /// (MainGameOutpostHubVisual), so read the deck from the hub itself instead of the unseated Command Post root.</summary>
        static float OutpostHubBaseWorldY(Transform root, float fallback)
        {
            var hub = root.parent != null ? root.parent.Find("OutpostHubVisual") : null;
            return hub != null ? hub.position.y : fallback;
        }

        static float OutpostDeckWorldY(Transform root, Vector3 localPos)
        {
            var hub = root.parent != null ? root.parent.Find("OutpostHubVisual") : null;
            if (hub != null) return hub.TransformPoint(new Vector3(localPos.x, OutpostDeckLocalY, localPos.z)).y;
            return root.TransformPoint(new Vector3(localPos.x, OutpostDeckLocalY, localPos.z)).y;
        }

        static float SampleFootingY(Vector3 world, bool skipStarshipPad)
        {
            if (skipStarshipPad) return ColonyTileGrid.SampleTerrainY(world);
            return ColonyTileGrid.SampleGroundY(world);
        }
    }
}