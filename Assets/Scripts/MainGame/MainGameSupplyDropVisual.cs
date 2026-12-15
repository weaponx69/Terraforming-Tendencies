using UnityEngine;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK Phase 2 supply drops (Brian t638u): the Earth cargo pod in the camp view. When a drop lands, a white pod with an orange
    /// band falls under an orange-and-white parachute onto open ground beside the Starship; the chute folds away and the pod stays
    /// until the next drop replaces it. A save with a past drop shows the pod already landed. No colliders, so clicks pass.
    /// Visibility fix (Brian t648u, 2026-12-15): the fall waits until the week report is closed, starts just under the banner
    /// instead of off the top of the screen, and the spot is scored so the pod, the open chute, the whole fall and the beacon stay
    /// in the open view, clear of Details, the cards, the banner and the corner note.
    /// </summary>
    public sealed class MainGameSupplyDropVisual : MonoBehaviour
    {
        /// <summary>STARTING VALUES (2026-12-15): fall height and time (real seconds, so it plays at any game speed), clearance.</summary>
        public const float DropHeightMeters = 70f; // highest start; the real start is just under the banner in the player's view
        public const float FallSeconds = 7f;
        public const float ClearMetersFromShip = 7f;
        public const float ClearMetersFromBuildings = 6f;
        /// <summary>STARTING VALUE: the pod is drawn this many times its base size (about 2 m wide) so it reads from the camp camera.</summary>
        public const float PodScale = 2.2f;
        public const float BeaconHeightMeters = 11f;
        // Chute drawn a bit smaller than first built (5.5 wide, 6.5 up) so the whole canopy fits in the camp camera's view.
        const float ChuteLocalY = 4.6f, ChuteWide = 3.8f, ChuteTall = 1.4f, ChuteRadiusLocal = ChuteWide * 0.5f, MinFallMeters = 7f, TopOfFallViewport = 0.82f;

        GameObject pod;
        GameObject chute;
        GameObject beacon;
        int shownWeek = int.MinValue;
        float fallT = -1f;
        Vector3 landAt;
        float nextCheck;
        bool fallPending;
        float dropFrom = DropHeightMeters;
        MainGameBriefingPanel briefingPanel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("Main Game Supply Drop");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameSupplyDropVisual>();
        }

        void Update()
        {
            if (fallT >= 0f) Animate();
            else if (fallPending) TryStartFall();
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.5f;
            var c = MainGameController.IsActive ? MainGameController.Instance : null;
            var col = c != null ? c.Colony : null;
            if (col == null || col.LastSupplyDropWeek < 0 || c.CommandPostObject == null)
            {
                if (pod != null) pod.SetActive(false);
                shownWeek = int.MinValue;
                fallPending = false;
                return;
            }
            if (col.LastSupplyDropWeek == shownWeek) return;
            bool firstSight = shownWeek == int.MinValue;
            shownWeek = col.LastSupplyDropWeek;
            if (pod == null) BuildPod();
            // Landed this week and seen live: fall once the player can see the camp. Loaded from a save or seen later: already down.
            if (!firstSight || col.LastSupplyDropWeek == col.Week)
            {
                fallT = -1f;
                fallPending = true;
                pod.SetActive(false);
                TryStartFall();
            }
            else
            {
                fallT = -1f;
                fallPending = false;
                landAt = PickLandingSpot(c.CommandPostObject, out dropFrom);
                pod.SetActive(true);
                chute.SetActive(false);
                beacon.SetActive(true);
                pod.transform.position = landAt;
            }
        }

        /// <summary>The camp is in view: no week report card, Planet Map or Starship cutaway covering it.</summary>
        bool CampInView()
        {
            if (briefingPanel == null) briefingPanel = FindFirstObjectByType<MainGameBriefingPanel>();
            if (briefingPanel != null && briefingPanel.IsBlocking) return false;
            if (MainGamePlanetMapUI.IsShowing || MainGameStarshipInterior.IsOpen) return false;
            return Camera.main != null;
        }

        void TryStartFall()
        {
            var c = MainGameController.IsActive ? MainGameController.Instance : null;
            if (c == null || c.CommandPostObject == null || pod == null || !CampInView()) return;
            fallPending = false;
            // Pick the spot now, with the camera where the player left it.
            landAt = PickLandingSpot(c.CommandPostObject, out dropFrom);
            pod.SetActive(true);
            fallT = 0f;
            chute.SetActive(true);
            beacon.SetActive(false);
            chute.transform.localScale = new Vector3(ChuteWide, ChuteTall, ChuteWide);
            chute.transform.localPosition = new Vector3(0f, ChuteLocalY, 0f);
            pod.transform.position = landAt + Vector3.up * dropFrom;
        }

        void Animate()
        {
            fallT += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(fallT / FallSeconds);
            if (k < 1f)
            {
                // Eases in at the end like a chute slowing the pod before touchdown.
                float h = dropFrom * (1f - Mathf.Sin(k * Mathf.PI * 0.5f));
                pod.transform.position = landAt + Vector3.up * h + new Vector3(Mathf.Sin(fallT * 1.3f), 0f, 0f) * 0.4f * (1f - k);
                return;
            }
            pod.transform.position = landAt;
            float fold = Mathf.Clamp01((fallT - FallSeconds) / 1.2f);
            chute.transform.localScale = new Vector3(ChuteWide * (1f - fold * 0.7f), ChuteTall * (1f - fold), ChuteWide * (1f - fold * 0.7f));
            chute.transform.localPosition = new Vector3(2f * fold, ChuteLocalY * (1f - fold) + 0.3f, 0f);
            if (fold >= 1f)
            {
                chute.SetActive(false);
                chute.transform.localPosition = new Vector3(0f, ChuteLocalY, 0f);
                beacon.SetActive(true);
                fallT = -1f;
            }
        }

        /// <summary>
        /// Screen areas (viewport 0-1, y up) the player's own UI covers in the camp view: the corner note on the left, the Details
        /// panel on the right, the hand of cards and the hint strip below, and the banner above (matched to the 2026-12-15 player
        /// screenshots). The week report is not listed: the fall waits until it is closed.
        /// </summary>
        static readonly Rect[] CoveredByUi =
        {
            new Rect(0f, 0.27f, 0.29f, 0.58f),
            new Rect(0.83f, 0.06f, 0.17f, 0.94f),
            new Rect(0f, 0f, 1f, 0.37f),
            new Rect(0f, 0.86f, 1f, 0.14f),
        };

        static int Covered(Camera cam, Vector3 world)
        {
            var vp = cam.WorldToViewportPoint(world);
            if (vp.z <= 0f) return 1;
            const float pad = 0.015f;
            if (vp.x < 0.02f || vp.x > 0.98f || vp.y < 0.02f || vp.y > 0.98f) return 1;
            foreach (var r in CoveredByUi)
                if (vp.x > r.xMin - pad && vp.x < r.xMax + pad && vp.y > r.yMin - pad && vp.y < r.yMax + pad) return 1;
            return 0;
        }

        /// <summary>Height to start the fall from so the top of the open chute sits just under the banner.</summary>
        static float StartHeight(Camera cam, Vector3 ground)
        {
            float chuteTop = (ChuteLocalY + ChuteTall * 0.5f) * PodScale;
            float lo = MinFallMeters, hi = DropHeightMeters;
            if (cam.WorldToViewportPoint(ground + Vector3.up * (lo + chuteTop)).y >= TopOfFallViewport) return lo;
            for (int i = 0; i < 18; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (cam.WorldToViewportPoint(ground + Vector3.up * (mid + chuteTop)).y < TopOfFallViewport) lo = mid; else hi = mid;
            }
            return lo;
        }

        /// <summary>How many sample points of the pod, chute, fall column and beacon the UI or the screen edge would hide.</summary>
        static int HiddenPoints(Camera cam, Vector3 ground, float from)
        {
            if (cam == null) return 0;
            Vector3 side = cam.transform.right; side.y = 0f; side = side.sqrMagnitude > 0.001f ? side.normalized : Vector3.right;
            float podHalf = 1.05f * PodScale, chuteHalf = ChuteRadiusLocal * PodScale, chuteTop = (ChuteLocalY + ChuteTall * 0.5f) * PodScale;
            int hidden = 0;
            // Landed pod: foot, sides, top, and the beacon up to its tip.
            hidden += Covered(cam, ground) + Covered(cam, ground + side * podHalf) + Covered(cam, ground - side * podHalf);
            hidden += Covered(cam, ground + Vector3.up * 2.6f * PodScale);
            float beaconTop = BeaconHeightMeters + 2f * PodScale;
            for (int i = 1; i <= 3; i++) hidden += Covered(cam, ground + Vector3.up * (2.6f * PodScale + (beaconTop - 2.6f * PodScale) * i / 3f));
            // The fall: pod and open chute (top and both edges) from the start height down to touchdown.
            for (int i = 0; i <= 5; i++)
            {
                var p = ground + Vector3.up * (from * i / 5f);
                var chuteMid = p + Vector3.up * ChuteLocalY * PodScale;
                hidden += Covered(cam, p + Vector3.up * PodScale) + Covered(cam, p + Vector3.up * chuteTop);
                hidden += Covered(cam, chuteMid + side * chuteHalf) + Covered(cam, chuteMid - side * chuteHalf);
            }
            return hidden;
        }

        static Vector3 PickLandingSpot(GameObject ship, out float from)
        {
            var b = new Bounds(ship.transform.position, Vector3.one * 4f);
            foreach (var r in ship.GetComponentsInChildren<Renderer>())
                if (r.enabled && r.bounds.size.magnitude < 200f) b.Encapsulate(r.bounds);
            Vector3 c = b.center;
            float baseR = Mathf.Max(b.extents.x, b.extents.z) + ClearMetersFromShip;
            float clear2 = ClearMetersFromBuildings * ClearMetersFromBuildings;
            var cam = Camera.main;
            float groundY = ColonyTileGrid.SampleGroundY(c);
            var candidates = new System.Collections.Generic.List<Vector3>();
            // Ring points around the Starship, plus points under open parts of the player's screen near the ship.
            for (int ring = 0; ring < 6; ring++)
            {
                float radius = baseR + ring * 5f;
                for (int k = 0; k < 24; k++)
                {
                    float a = k * Mathf.PI * 2f / 24f;
                    candidates.Add(new Vector3(c.x + Mathf.Cos(a) * radius * 1.4f, 0f, c.z + Mathf.Sin(a) * radius * 0.8f));
                }
            }
            if (cam != null)
            {
                var plane = new Plane(Vector3.up, new Vector3(0f, groundY, 0f));
                for (float vx = 0.32f; vx <= 0.80f; vx += 0.04f)
                    for (float vy = 0.40f; vy <= 0.80f; vy += 0.04f)
                    {
                        var ray = cam.ViewportPointToRay(new Vector3(vx, vy, 0f));
                        if (plane.Raycast(ray, out float d)) candidates.Add(ray.GetPoint(d));
                    }
            }
            Vector3 best = new Vector3(c.x + baseR, groundY, c.z);
            float bestFrom = DropHeightMeters, bestScore = float.MaxValue;
            float maxR = baseR + 45f;
            foreach (var cand in candidates)
            {
                var p = cand; p.y = 0f;
                // Outside the Starship's footprint plus clearance, but still beside it.
                float dx = Mathf.Max(0f, Mathf.Abs(p.x - c.x) - b.extents.x), dz = Mathf.Max(0f, Mathf.Abs(p.z - c.z) - b.extents.z);
                float gap = Mathf.Sqrt(dx * dx + dz * dz);
                if (gap < ClearMetersFromShip || gap > maxR) continue;
                bool blocked = false;
                foreach (var bb in BaseBuilding.ActiveBuildings)
                {
                    if (bb == null || !bb.enabled || bb.gameObject == ship || bb.transform.IsChildOf(ship.transform)) continue;
                    if (ColonyTileGrid.HorizontalDistSq(bb.transform.position, p) < clear2) { blocked = true; break; }
                }
                if (blocked) continue;
                var g = new Vector3(p.x, ColonyTileGrid.SampleGroundY(p), p.z);
                float h = cam != null ? StartHeight(cam, g) : DropHeightMeters;
                float score = HiddenPoints(cam, g, h) * 1000f + gap;
                if (score < bestScore) { bestScore = score; best = g; bestFrom = h; }
            }
            from = bestFrom;
            return best;
        }

        void BuildPod()
        {
            pod = new GameObject("Earth Supply Pod");
            pod.layer = 2;
            pod.transform.localScale = Vector3.one * PodScale;
            var white = Mat(new Color(1f, 1f, 0.96f));
            var orange = Mat(new Color(1f, 0.42f, 0.02f));
            var dark = Mat(new Color(0.2f, 0.22f, 0.26f));
            Part(PrimitiveType.Cylinder, pod.transform, new Vector3(0f, 1.1f, 0f), new Vector3(1.8f, 1.1f, 1.8f), white);
            Part(PrimitiveType.Cylinder, pod.transform, new Vector3(0f, 1.3f, 0f), new Vector3(1.84f, 0.18f, 1.84f), orange);
            Part(PrimitiveType.Sphere, pod.transform, new Vector3(0f, 2.2f, 0f), new Vector3(1.8f, 0.9f, 1.8f), white);
            Part(PrimitiveType.Cylinder, pod.transform, new Vector3(0f, 0.08f, 0f), new Vector3(2.1f, 0.08f, 2.1f), dark);
            // Beacon: a tall glowing orange column over the landed pod so it can be spotted through dust and at night.
            beacon = Part(PrimitiveType.Cylinder, pod.transform, new Vector3(0f, BeaconHeightMeters / PodScale * 0.5f + 2f, 0f),
                new Vector3(0.22f, BeaconHeightMeters / PodScale * 0.5f, 0.22f), Mat(new Color(1f, 0.55f, 0.1f)));
            beacon.SetActive(false);
            chute = new GameObject("Chute");
            chute.layer = 2;
            chute.transform.SetParent(pod.transform, false);
            chute.transform.localPosition = new Vector3(0f, ChuteLocalY, 0f);
            Part(PrimitiveType.Sphere, chute.transform, Vector3.zero, Vector3.one, orange);
            Part(PrimitiveType.Sphere, chute.transform, new Vector3(0f, 0.12f, 0f), new Vector3(0.55f, 0.9f, 0.55f), white);
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                var line = Part(PrimitiveType.Cylinder, pod.transform, new Vector3(Mathf.Cos(a) * 1.2f, 3.4f, Mathf.Sin(a) * 1.2f),
                    new Vector3(0.04f, 1.15f, 0.04f), dark);
                line.transform.localRotation = Quaternion.Euler(Mathf.Sin(a) * 27f, 0f, -Mathf.Cos(a) * 27f);
                line.transform.SetParent(chute.transform, true);
            }
        }

        static GameObject Part(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(t);
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.layer = 2;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        static Material Mat(Color c)
        {
            // Unlit, so the pod stays bright at night and in the dust storm instead of going the colour of the ground.
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }
    }
}

