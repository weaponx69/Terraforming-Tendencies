using UnityEngine;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK Phase 2 supply drops (Brian t638u): the Earth cargo pod in the camp view. When a drop lands, a white pod with an orange
    /// band falls under an orange-and-white parachute onto open ground beside the Starship; the chute folds away and the pod stays
    /// until its crates are unloaded and it is salvaged (PK item 49). A saved landed pod loads in place. No colliders: the pod UI
    /// tests clicks against it (MainGameSupplyPodUI).
    /// Parachute fix (Brian t691u, 2026-12-16: "the supply drop parachute looks weird and doesn't seem to do anything"): the
    /// suspension lines were children of the chute, whose scale is flattened (3.8, 1.4, 3.8), so they were stretched and pushed
    /// out sideways, starting above and outside the canopy and ending beside the pod instead of on it; they and the pod also cast
    /// long dark streaks across the ground. The canopy was a squashed sphere (a flat disc). Now the canopy is a domed
    /// orange-and-white parachute, the lines are siblings of the chute and run from the canopy rim down to the top of the pod,
    /// nothing on the drop casts shadows, and after landing the chute settles down onto the pod and shrinks away instead of
    /// sliding off to the side as a flat blob.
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
        /// <summary>Beacon flash (Brian t694u): real seconds for one lit-and-dim cycle, and the share of it the light is lit.</summary>
        const float BeaconFlashSeconds = 1.2f, BeaconLitShare = 0.45f;
        // Chute drawn a bit smaller than first built (5.5 wide, 6.5 up) so the whole canopy fits in the camp camera's view.
        const float ChuteLocalY = 4.6f, ChuteWide = 3.8f, ChuteTall = 1.4f, ChuteRadiusLocal = ChuteWide * 0.5f, MinFallMeters = 7f, TopOfFallViewport = 0.82f;

        /// <summary>PK item 49: the live supply-drop visual (the pod UI reads the landed pod's position from it).</summary>
        public static MainGameSupplyDropVisual Instance { get; private set; }
        /// <summary>PK item 49: crates drawn stacked beside the landed pod (at most this many, fewer as the crew hauls them).</summary>
        const int CrateSlots = 6;
        readonly System.Collections.Generic.List<GameObject> crateProps = new System.Collections.Generic.List<GameObject>();
        int shownVersion = int.MinValue;

        GameObject pod;
        GameObject chute;
        GameObject beacon;
        Material beaconMat;
        readonly System.Collections.Generic.List<Transform> lines = new System.Collections.Generic.List<Transform>();
        readonly System.Collections.Generic.List<Vector3> lineRim = new System.Collections.Generic.List<Vector3>();
        float fallT = -1f;
        Vector3 landAt;
        float nextCheck;
        int lastCamp = -1;
        bool fallPending;
        float dropFrom = DropHeightMeters;
        MainGameBriefingPanel briefingPanel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("Main Game Supply Drop");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<MainGameSupplyDropVisual>();
        }

        /// <summary>PK item 49: the pod is down on the ground (not falling, not hidden).</summary>
        public bool TryGetLandedPod(out Vector3 position)
        {
            position = landAt;
            return pod != null && pod.activeSelf && fallT < 0f && !fallPending;
        }

        /// <summary>World-space centre and radius the pod can be clicked within.</summary>
        public static float ClickRadius => 1.5f * PodScale;
        public static float ClickCentreHeight => 1.2f * PodScale;

        void Update()
        {
            if (fallT >= 0f) Animate();
            else if (fallPending) TryStartFall();
            FlashBeacon();
            var cc = MainGameController.IsActive ? MainGameController.Instance : null;
            // PK item 49: the crew unloads on colony time (real time at 1x, 0 while paused).
            if (cc != null && cc.Colony != null && MainGameTimeLapse.GameDelta > 0f) cc.Colony.AdvanceSupplyPod(MainGameTimeLapse.GameDelta, requireSpot: true);
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.25f;
            var c = cc;
            var col = c != null ? c.Colony : null;
            // PK item 49: the pod stays on the ground while it holds crates or waits for salvage; salvaged = removed.
            if (col == null || !col.SupplyPodActive || c.CommandPostObject == null)
            {
                if (pod != null) pod.SetActive(false);
                shownVersion = int.MinValue;
                fallT = -1f;
                fallPending = false;
                return;
            }
            if ((pod == null && shownVersion != int.MinValue) || col.ActiveCampIndex != lastCamp)
            {
                lastCamp = col.ActiveCampIndex;
                shownVersion = int.MinValue;
                fallT = -1f;
                fallPending = false;
                if (pod != null) pod.SetActive(false);
            }
            if (pod != null && pod.activeSelf && fallT < 0f && !fallPending)
            {
                SyncCrates(col);
                if (c.CommandPostObject != null) SeatLandedPod(col, c.CommandPostObject);
            }
            if (col.SupplyPodVersion == shownVersion) return;
            bool firstSight = shownVersion == int.MinValue;
            shownVersion = col.SupplyPodVersion;
            if (pod == null) BuildPod();
            bool hasSpot = col.TryGetSupplyPodSpot(out Vector3 savedSpot);
            // Landed this week and seen live: fall once the player can see the camp. Loaded from a save or seen later: already down.
            if (!firstSight || (col.LastSupplyDropWeek == col.Week && !hasSpot))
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
                if (hasSpot) landAt = savedSpot;
                else
                {
                    landAt = PickLandingSpot(c.CommandPostObject, out dropFrom);
                    ReportSpot(col, c.CommandPostObject);
                }
                // A saved spot keeps the height it landed at; if the terrain under it changed since, seat the pod on the ground you see.
                SeatLandedPod(col, c.CommandPostObject);
                pod.SetActive(true);
                chute.SetActive(false);
                SetLinesVisible(false);
                beacon.SetActive(true);
                pod.transform.position = landAt;
                SyncCrates(col);
            }
        }

        /// <summary>Keep a landed pod's base flush with the Mars ground (terrain or the Starship pad) under its saved spot.</summary>
        void SeatLandedPod(MainGameColony col, GameObject cp)
        {
            float gy = ColonyTileGrid.SampleGroundY(landAt);
            if (float.IsNaN(gy) || Mathf.Abs(gy - landAt.y) < 0.05f) return;
            landAt.y = gy;
            if (pod != null) pod.transform.position = landAt;
            ReportSpot(col, cp);
        }

        /// <summary>PK item 49: tell the colony where the pod is and how far the walk from the Starship door is.</summary>
        void ReportSpot(MainGameColony col, GameObject cp)
        {
            if (col == null || cp == null) return;
            Vector3 door = GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship
                ? GameDevTV.RTS.Units.StarshipCommandPostMesh.DoorSpot(cp.transform, 0)
                : cp.transform.position;
            Vector3 d = landAt - door;
            d.y = 0f;
            col.SetSupplyPodSpot(landAt, d.magnitude);
        }

        /// <summary>PK item 49: crates stacked beside the pod, one prop per crate still in it (up to six).</summary>
        void SyncCrates(MainGameColony col)
        {
            if (crateProps.Count == 0) return;
            int n = Mathf.Min(CrateSlots, col.SupplyPodCratesInPod);
            for (int i = 0; i < crateProps.Count; i++)
                if (crateProps[i] != null && crateProps[i].activeSelf != (i < n)) crateProps[i].SetActive(i < n);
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
            if (c == null || c.CommandPostObject == null || pod == null || chute == null || beacon == null || !CampInView()) return;
            fallPending = false;
            // Pick the spot now, with the camera where the player left it.
            landAt = PickLandingSpot(c.CommandPostObject, out dropFrom);
            pod.SetActive(true);
            fallT = 0f;
            chute.SetActive(true);
            beacon.SetActive(false);
            chute.transform.localScale = Vector3.one;
            chute.transform.localPosition = new Vector3(0f, ChuteLocalY, 0f);
            SetLinesVisible(true);
            UpdateLines();
            pod.transform.position = landAt + Vector3.up * dropFrom;
        }

        void Animate()
        {
            if (pod == null || chute == null || beacon == null)
            {
                fallT = -1f;
                fallPending = false;
                shownVersion = int.MinValue;
                return;
            }
            fallT += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(fallT / FallSeconds);
            if (k < 1f)
            {
                // Eases in at the end like a chute slowing the pod before touchdown.
                float h = dropFrom * (1f - Mathf.Sin(k * Mathf.PI * 0.5f));
                pod.transform.position = landAt + Vector3.up * h + new Vector3(Mathf.Sin(fallT * 1.3f), 0f, 0f) * 0.4f * (1f - k);
                return;
            }
            landAt.y = ColonyTileGrid.SampleGroundY(landAt);
            pod.transform.position = landAt;
            float fold = Mathf.Clamp01((fallT - FallSeconds) / 1.2f);
            // Settles straight down onto the top of the pod and shrinks away.
            float shrink = 1f - fold * 0.85f;
            chute.transform.localScale = new Vector3(shrink, shrink, shrink);
            chute.transform.localPosition = new Vector3(0f, Mathf.Lerp(ChuteLocalY, PodTopLocalY + 0.1f, fold), 0f);
            UpdateLines();
            if (fold >= 1f)
            {
                chute.SetActive(false);
                SetLinesVisible(false);
                chute.transform.localScale = Vector3.one;
                chute.transform.localPosition = new Vector3(0f, ChuteLocalY, 0f);
                beacon.SetActive(true);
                fallT = -1f;
                var c = MainGameController.IsActive ? MainGameController.Instance : null;
                if (c != null) { ReportSpot(c.Colony, c.CommandPostObject); if (c.Colony != null) SyncCrates(c.Colony); }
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
            float chuteTop = (ChuteLocalY + ChuteTall) * PodScale; // domed canopy: apex is ChuteTall above the rim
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
            float podHalf = 1.05f * PodScale, chuteHalf = ChuteRadiusLocal * PodScale, chuteTop = (ChuteLocalY + ChuteTall) * PodScale;
            int hidden = 0;
            // Landed pod: foot, sides, top, and the small beacon on the pod.
            hidden += Covered(cam, ground) + Covered(cam, ground + side * podHalf) + Covered(cam, ground - side * podHalf);
            hidden += Covered(cam, ground + Vector3.up * 2.6f * PodScale);
            float beaconTop = 3.4f * PodScale;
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

        /// <summary>Top of the pod in pod-local units (the dome cap ends at 2.65).</summary>
        const float PodTopLocalY = 2.62f;
        const int LineCount = 6;
        const float LineWidthLocal = 0.045f;

        void SetLinesVisible(bool on)
        {
            foreach (var l in lines) if (l != null) l.gameObject.SetActive(on);
        }

        /// <summary>Each suspension line runs from its point on the canopy rim (which moves and shrinks with the chute) to the pod top.</summary>
        void UpdateLines()
        {
            if (chute == null || pod == null) return;
            var anchor = new Vector3(0f, PodTopLocalY, 0f);
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                if (l == null) continue;
                var rim = chute.transform.localPosition + chute.transform.localRotation * Vector3.Scale(lineRim[i], chute.transform.localScale);
                var d = rim - anchor;
                float len = d.magnitude;
                if (len < 0.01f) { l.gameObject.SetActive(false); continue; }
                l.localPosition = (rim + anchor) * 0.5f;
                l.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
                // The cylinder primitive is 2 units tall.
                l.localScale = new Vector3(LineWidthLocal, len * 0.5f, LineWidthLocal);
            }
        }

        /// <summary>Upper half of a sphere, radius 0.5, rim on y = 0, apex at y = 0.5 (dome canopy).</summary>
        static Mesh DomeMesh(int segments, int rings)
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float phi = (float)r / rings * Mathf.PI * 0.5f; // 0 at apex, 90 deg at rim
                float y = Mathf.Cos(phi) * 0.5f, rad = Mathf.Sin(phi) * 0.5f;
                for (int sgm = 0; sgm <= segments; sgm++)
                {
                    float a = (float)sgm / segments * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad));
                }
            }
            int stride = segments + 1;
            for (int r = 0; r < rings; r++)
                for (int sgm = 0; sgm < segments; sgm++)
                {
                    int i0 = r * stride + sgm, i1 = i0 + 1, i2 = i0 + stride, i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            var mesh = new Mesh { name = "Supply Chute Dome" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>One gore (panel) of the dome canopy between two angles, radius 0.5.</summary>
        static Mesh GoreMesh(float a0, float a1, int steps, int rings)
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float phi = (float)r / rings * Mathf.PI * 0.5f;
                float y = Mathf.Cos(phi) * 0.5f, rad = Mathf.Sin(phi) * 0.5f;
                for (int sgm = 0; sgm <= steps; sgm++)
                {
                    float a = Mathf.Lerp(a0, a1, (float)sgm / steps);
                    verts.Add(new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad));
                }
            }
            int stride = steps + 1;
            for (int r = 0; r < rings; r++)
                for (int sgm = 0; sgm < steps; sgm++)
                {
                    int i0 = r * stride + sgm, i1 = i0 + 1, i2 = i0 + stride, i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            var mesh = new Mesh { name = "Supply Chute Gore" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static GameObject MeshPart(Mesh mesh, Transform parent, Vector3 pos, Vector3 scale, Material m)
        {
            var go = new GameObject(mesh.name);
            go.layer = 2;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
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
            // Beacon: a small flashing orange light on top of the landed pod so it can be spotted through dust and at night.
            // Replaces the tall glowing orange column (Brian t694u: "It's odd. Maybe you can add a flashing beacon on it").
            beaconMat = Mat(BeaconLit);
            // Sits on the dome cap (top 2.65) so the whole light shows above the pod.
            beacon = Part(PrimitiveType.Sphere, pod.transform, new Vector3(0f, 2.65f + 0.2f, 0f),
                new Vector3(0.62f, 0.5f, 0.62f), beaconMat);
            beacon.name = "Beacon Light";
            beacon.SetActive(false);
            // PK item 49: cargo crates stacked on the pod's skirt, hidden one by one as the crew hauls them away.
            crateProps.Clear();
            var crateMat = Mat(new Color(0.78f, 0.62f, 0.32f));
            for (int i = 0; i < CrateSlots; i++)
            {
                int row = i / 3, col = i % 3;
                var cr = Part(PrimitiveType.Cube, pod.transform,
                    new Vector3(1.25f + row * 0.34f, 0.24f, (col - 1) * 0.36f), new Vector3(0.3f, 0.34f, 0.3f), crateMat);
                cr.name = "Cargo Crate";
                cr.SetActive(false);
                crateProps.Add(cr);
            }
            chute = new GameObject("Chute");
            chute.layer = 2;
            chute.transform.SetParent(pod.transform, false);
            chute.transform.localPosition = new Vector3(0f, ChuteLocalY, 0f);
            chute.transform.localScale = Vector3.one;
            // Domed canopy: orange dome with white gores over it, slightly larger so the panels read from the camp camera.
            var domeScale = new Vector3(ChuteWide, ChuteTall * 2f, ChuteWide);
            MeshPart(DomeMesh(32, 8), chute.transform, Vector3.zero, domeScale, orange);
            const int gores = 8;
            for (int g = 0; g < gores; g += 2)
            {
                float a0 = g * Mathf.PI * 2f / gores, a1 = (g + 1) * Mathf.PI * 2f / gores;
                MeshPart(GoreMesh(a0, a1, 4, 8), chute.transform, Vector3.zero, domeScale * 1.015f, white);
            }
            // Suspension lines: children of the pod (uniform scale), not of the chute, so the chute scale never stretches them.
            lines.Clear();
            lineRim.Clear();
            float rimR = ChuteWide * 0.47f;
            for (int i = 0; i < LineCount; i++)
            {
                float a = i * Mathf.PI * 2f / LineCount + Mathf.PI / LineCount;
                var line = Part(PrimitiveType.Cylinder, pod.transform, Vector3.zero, Vector3.one, dark);
                line.name = "Chute Line";
                lines.Add(line.transform);
                lineRim.Add(new Vector3(Mathf.Cos(a) * rimR, 0.05f, Mathf.Sin(a) * rimR));
            }
            SetLinesVisible(false);
            UpdateLines();
        }

        static readonly Color BeaconLit = new Color(1f, 0.62f, 0.08f);
        static readonly Color BeaconDim = new Color(0.32f, 0.14f, 0.04f);
        static readonly Color EmptyLit = new Color(0.3f, 1f, 0.45f);
        static readonly Color EmptyDim = new Color(0.06f, 0.26f, 0.1f);

        /// <summary>Blinks the small beacon on the landed pod (real time, so it flashes at any game speed and while paused).</summary>
        void FlashBeacon()
        {
            if (beacon == null || beaconMat == null || !beacon.activeInHierarchy) return;
            bool lit = Mathf.Repeat(Time.unscaledTime, BeaconFlashSeconds) < BeaconFlashSeconds * BeaconLitShare;
            // PK item 49: green once the pod is empty and ready to salvage.
            var col = MainGameController.IsActive && MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            bool empty = col != null && col.SupplyPodEmpty;
            var c = empty ? (lit ? EmptyLit : EmptyDim) : (lit ? BeaconLit : BeaconDim);
            if (beaconMat.HasProperty("_UnlitColor")) beaconMat.SetColor("_UnlitColor", c);
            else if (beaconMat.HasProperty("_BaseColor")) beaconMat.SetColor("_BaseColor", c);
            if (beaconMat.HasProperty("_Color")) beaconMat.SetColor("_Color", c);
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
            var rend = go.GetComponent<Renderer>();
            rend.sharedMaterial = m;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
            return go;
        }

        static Material Mat(Color c)
        {
            // Unlit, so the pod stays bright at night and in the dust storm instead of going the colour of the ground.
            var shader = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color");
            var m = new Material(shader);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }
    }
}

