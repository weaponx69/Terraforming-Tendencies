using System.Collections.Generic;
using GameDevTV.RTS.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-39: presentation for construction sites. A floating label over each pad ("Waiting for crew" /
    /// "Crew en route (Ava, Tomas)") and the radio callouts when a crew sets out and when it reaches the pad
    /// ("done" comes from the build finishing). Reads the colony; writes nothing to it.
    /// </summary>
    [DefaultExecutionOrder(200)] // after MainGameBillboardLabel scales the label, so the screen fit sees this frame's size
    public sealed class MainGameBuilderSites : MonoBehaviour
    {
        const float PollSeconds = 0.25f;
        const float LabelLift = 7f;

        sealed class Entry
        {
            public BuilderSiteStatus Status;
            public string Text = "";
            public GameObject Go;
            public TextMeshPro Tmp;
            public Transform Backdrop;
            public Vector3 Anchor;
            public bool HasAnchor;
        }

        static MainGameBuilderSites instance;
        readonly Dictionary<int, Entry> entries = new();
        readonly List<int> gone = new();
        float nextPoll;

        public static void Hook(MainGameController ctrl)
        {
            if (ctrl == null) return;
            if (instance == null)
            {
                var go = new GameObject("MainGameBuilderSites");
                instance = go.AddComponent<MainGameBuilderSites>();
            }
            instance.ClearAll();
        }

        void ClearAll()
        {
            foreach (var e in entries.Values)
                if (e.Go != null) Destroy(e.Go);
            entries.Clear();
        }

        void OnDestroy()
        {
            ClearAll();
            if (instance == this) instance = null;
        }

        void Update()
        {
            // PK item 36: builders walk in real time (Time.deltaTime already carries 2x/4x and is 0 while paused).
            if (MainGameController.IsActive && MainGameController.Instance != null && MainGameController.Instance.Colony != null)
            {
                var rtColony = MainGameController.Instance.Colony;
                rtColony.AdvanceBuilderWalk(MainGameTimeLapse.GameDelta); // PK item 37: colony clock seconds
                // t461u: cable laying runs on colony seconds too, in work hours only.
                if (MainGameTimeLapse.GameDelta > 0f && !MainGameWorkday.OffDuty && rtColony.AdvanceCableJob(MainGameTimeLapse.GameDelta))
                    MainGameController.Instance.StoryCheckAndAnnounce();
            }

            if (Time.unscaledTime < nextPoll) return;
            nextPoll = Time.unscaledTime + PollSeconds;
            var ctrl = MainGameController.Instance;
            var colony = ctrl != null ? ctrl.Colony : null;
            if (colony == null || !MainGameController.IsActive) { ClearAll(); return; }
            colony.PollCableStatus(); // t476u: the cable label says when the crew is walking, off duty or short-handed
            colony.RetryQueuedAutoCables(); // Fix #4: start auto-cables that waited for a free cable builder

            foreach (var site in colony.Board.Sites)
            {
                var status = colony.SiteStatus(site);
                string name = MainGameData.Get(site.Id).DisplayName;
                bool fresh = !entries.TryGetValue(site.Tile, out var e);
                if (fresh) { e = new Entry { Status = BuilderSiteStatus.WaitingForCrew }; entries[site.Tile] = e; }

                var crew = colony.SiteCrew(site.Tile);
                if (fresh || e.Status != status)
                {
                    // A brand-new pad starts quiet unless it was just crewed; saves loaded mid-build stay quiet.
                    bool fromWaiting = e.Status == BuilderSiteStatus.WaitingForCrew;
                    if (status == BuilderSiteStatus.CrewEnRoute && crew.Count > 0)
                        MainGameRadioChatter.OnBuildCrewEnRoute(crew, name);
                    else if (status == BuilderSiteStatus.Working && crew.Count > 0 && (!fresh || site.WeeksDone == 0) && (fromWaiting || e.Status == BuilderSiteStatus.CrewEnRoute))
                        MainGameRadioChatter.OnBuildCrewOnSite(crew, name);
                    e.Status = status;
                }

                string progress = SiteProgressLabel(colony, site);
                string text = status == BuilderSiteStatus.WaitingForCrew ? "Waiting for crew · " + progress
                    : status == BuilderSiteStatus.CrewEnRoute ? $"Crew en route ({colony.SiteCrewNames(site.Tile)}) · " + progress
                    : "Building · " + progress;
                SetLabel(ctrl, site.Tile, e, text, status);
            }

            gone.Clear();
            foreach (var kv in entries)
            {
                bool stillThere = false;
                foreach (var s in colony.Board.Sites) if (s.Tile == kv.Key) { stillThere = true; break; }
                if (!stillThere) gone.Add(kv.Key);
            }
            foreach (int t in gone)
            {
                if (entries[t].Go != null) Destroy(entries[t].Go);
                entries.Remove(t);
            }
        }

        /// <summary>
        /// Live pad progress, e.g. "12 of 48 crew-hours · 2 of 2 builders on site". Short of its crew:
        /// "12 of 48 crew-hours · needs 2 builders on the pad, 1 here".
        /// </summary>
        static string SiteProgressLabel(MainGameColony colony, MainGameSite site)
        {
            int total = Mathf.Max(1, Mathf.CeilToInt(MainGameColony.SiteWorkHoursTotal(site)));
            int done = Mathf.Clamp(Mathf.FloorToInt(site.WorkHours + 1e-3f), 0, total);
            int need = Mathf.Max(1, colony.BuildCrewSizeForSite(site)); // HGW-233: Ship Cargo drops need 1 builder
            var crew = colony.SiteCrew(site.Tile);
            int assigned = crew.Count;
            int here = 0;
            foreach (var c in crew)
                if (!(colony.BuilderTravelEnabled && c.WalkSecondsLeft > 0f)) here++;
            string hours = $"{done} of {total} crew-hours";
            if (colony.DustStormActive) hours += " · dust storm: 0.5x";
            if (assigned < need)
            {
                string wait = colony.SiteWaitingFor(site.Tile);
                if (!string.IsNullOrEmpty(wait)) return $"{hours}\nneeds {wait}";
                return $"{hours}\nneeds {need} builder{(need == 1 ? "" : "s")} on the pad ({assigned} here)";
            }
            return $"{hours}\n{here} of {need} builder{(need == 1 ? "" : "s")} on site";
        }

        static void SetLabel(MainGameController ctrl, int tile, Entry e, string text, BuilderSiteStatus status)
        {
            if (string.IsNullOrEmpty(text))
            {
                if (e.Go != null) Destroy(e.Go);
                e.Go = null; e.Tmp = null; e.Backdrop = null; e.Text = "";
                return;
            }
            if (e.Go == null)
            {
                e.Go = new GameObject("Build Site Label");
                var billboard = MainGameBillboardLabel.Ensure(e.Go);
                billboard.AnchorToGround = false;
                billboard.SetReadability(45f, 0.14f, 0.65f, 0.95f);
                e.Tmp = e.Go.AddComponent<TextMeshPro>();
                e.Tmp.fontSize = 2.8f;
                e.Tmp.fontStyle = FontStyles.Bold;
                e.Tmp.alignment = TextAlignmentOptions.Center;
                e.Tmp.textWrappingMode = TextWrappingModes.NoWrap;
                e.Tmp.outlineWidth = 0.28f;
                e.Tmp.outlineColor = new Color(0.1f, 0.07f, 0f, 1f);
                e.Tmp.raycastTarget = false;
                DrawLabelAboveWorldMarkers(e.Tmp);
                e.Backdrop = CreateLabelBackdrop(e.Go.transform);
                if (ctrl.TryGetCell(tile, out var cell))
                    e.Go.transform.position = ColonyTileGrid.CellToWorldOnGround(cell) + Vector3.up * LabelLift;
                e.Anchor = e.Go.transform.position;
                e.HasAnchor = true;
            }
            // Colony world labels sit metres above the pads; seen from inside the Starship / a building interior the
            // camera is close to them and they blow up across the screen ("Crew en route (Lena and..."). Hide them there.
            bool insideView = GameDevTV.RTS.UI.MainGameShipView3D.IsOpen || MainGameStarshipInterior.IsOpen
                || GameDevTV.RTS.UI.BuildingInteriorView.IsOpen || MainGameSpectate.IsInsideEnclosedInterior;
            if (e.Go.activeSelf == insideView) e.Go.SetActive(!insideView);
            e.Tmp.color = status == BuilderSiteStatus.CrewEnRoute
                ? new Color(1f, 0.88f, 0.3f, 1f)
                : status == BuilderSiteStatus.Working ? new Color(0.55f, 1f, 0.6f, 1f)
                : new Color(1f, 0.62f, 0.3f, 1f);
            if (e.Text != text) { e.Tmp.text = text; e.Text = text; }
            FitLabelBackdrop(e);
        }

        // HGW-276: the orange "Waiting for crew" text blended into the orange Martian soil. A dark navy plate sits just
        // behind the label (local +Z points away from the camera for a camera-aligned billboard), drawn in the same
        // overlay queue as the text but one step earlier, so the text always reads on top of it.
        static readonly Color BackdropColor = new(0.03f, 0.06f, 0.11f, 0.82f);
        const float BackdropPadX = 0.45f;
        const float BackdropPadY = 0.25f;
        const float BackdropDepth = 0.05f;
        static Material backdropMaterial;

        static Transform CreateLabelBackdrop(Transform parent)
        {
            if (backdropMaterial == null)
            {
                var shader = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
                if (shader == null) return null;
                backdropMaterial = new Material(shader) { name = "Build Site Label Backdrop" };
                if (backdropMaterial.HasProperty("_SurfaceType")) backdropMaterial.SetFloat("_SurfaceType", 1f); // transparent
                if (backdropMaterial.HasProperty("_BlendMode")) backdropMaterial.SetFloat("_BlendMode", 0f); // alpha
                if (backdropMaterial.HasProperty("_SrcBlend")) backdropMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (backdropMaterial.HasProperty("_DstBlend")) backdropMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (backdropMaterial.HasProperty("_SrcBlendAlpha")) backdropMaterial.SetInt("_SrcBlendAlpha", (int)UnityEngine.Rendering.BlendMode.One);
                if (backdropMaterial.HasProperty("_DstBlendAlpha")) backdropMaterial.SetInt("_DstBlendAlpha", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (backdropMaterial.HasProperty("_ZWrite")) backdropMaterial.SetInt("_ZWrite", 0);
                if (backdropMaterial.HasProperty("_Cull")) backdropMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                backdropMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                backdropMaterial.SetOverrideTag("RenderType", "Transparent");
                if (backdropMaterial.HasProperty("_UnlitColor")) backdropMaterial.SetColor("_UnlitColor", BackdropColor);
                else if (backdropMaterial.HasProperty("_BaseColor")) backdropMaterial.SetColor("_BaseColor", BackdropColor);
                if (backdropMaterial.HasProperty("_Color")) backdropMaterial.SetColor("_Color", BackdropColor);
                backdropMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
                backdropMaterial.renderQueue = LabelRenderQueue - 1;
            }
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Backdrop";
            var col = quad.GetComponent<Collider>();
            if (col != null) Destroy(col);
            quad.transform.SetParent(parent, false);
            var mr = quad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = backdropMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            quad.SetActive(false);
            return quad.transform;
        }

        static void FitLabelBackdrop(Entry e)
        {
            if (e.Backdrop == null || e.Tmp == null) return;
            e.Tmp.ForceMeshUpdate();
            Bounds b = e.Tmp.textBounds;
            bool show = !string.IsNullOrEmpty(e.Tmp.text) && b.size.x > 0.001f && b.size.y > 0.001f;
            if (e.Backdrop.gameObject.activeSelf != show) e.Backdrop.gameObject.SetActive(show);
            if (!show) return;
            e.Backdrop.localPosition = new Vector3(b.center.x, b.center.y, BackdropDepth);
            e.Backdrop.localRotation = Quaternion.identity;
            e.Backdrop.localScale = new Vector3(b.size.x + BackdropPadX * 2f, b.size.y + BackdropPadY * 2f, 1f);
        }

        // The purple "?" markers over unsurveyed deposits are world-space canvases. Depending on depth and camera angle
        // one could line up with the progress label and cover the text. Draw the label after the markers and without the
        // depth test, so the text always reads on top of them. Screen-space overlay HUD panels still draw on top of it.
        const int LabelRenderQueue = 4000;

        static void DrawLabelAboveWorldMarkers(TextMeshPro tmp)
        {
            var src = tmp.fontSharedMaterial;
            if (src == null) return;
            var mat = new Material(src) { name = src.name + " (site label on top)" };
            mat.renderQueue = LabelRenderQueue;
            mat.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            tmp.fontMaterial = mat;
            tmp.outlineWidth = tmp.outlineWidth; // keep the outline on the instance material
            foreach (var r in tmp.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i] != mat) { mats[i] = new Material(mats[i]) { renderQueue = LabelRenderQueue }; mats[i].SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always); }
                r.sharedMaterials = mats;
            }
        }

        // The floating progress label is world-space text drawn under the screen-space HUD, so near the top right the
        // CAMP panel covered its end, and near the left edge the screen cut it off. Keep the whole label on screen and
        // clear of the HUD panels by sliding it on screen; it stays over its own pad when nothing is in the way.
        static readonly Vector3[] labelCorners = new Vector3[4];
        static readonly List<Rect> blockers = new();
        static readonly List<Image> imageScratch = new();
        const float ScreenPad = 8f;

        void LateUpdate()
        {
            if (entries.Count == 0) return;
            var cam = PlayerInput.Instance != null ? PlayerInput.Instance.GameplayCamera : Camera.main;
            if (cam == null) return;
            CollectBlockers();
            foreach (var e in entries.Values)
            {
                if (e.Go == null || e.Tmp == null || !e.HasAnchor || !e.Go.activeInHierarchy) continue;
                e.Go.transform.position = e.Anchor;
                if (!TryLabelScreenRect(cam, e, out Rect r, out Vector3 anchorScreen)) continue;
                Vector2 shift = FindShift(r);
                // When the label is too wide to sit anywhere clear of the HUD panels and the other site labels
                // (for example a colonist speech bubble open beside the STATUS panel), shrink it just enough to fit
                // instead of leaving it across a panel where part of the text is hidden.
                if (!Fits(Shifted(r, shift)))
                {
                    Vector3 fullScale = e.Go.transform.localScale;
                    for (int k = 1; k <= 7; k++)
                    {
                        e.Go.transform.localScale = fullScale * (1f - 0.07f * k);
                        e.Go.transform.position = e.Anchor;
                        if (!TryLabelScreenRect(cam, e, out Rect small, out _)) break;
                        Vector2 smallShift = FindShift(small);
                        r = small;
                        shift = smallShift;
                        if (Fits(Shifted(small, smallShift))) break;
                    }
                }
                Rect placed = shift == Vector2.zero ? r : Shifted(r, shift);
                // Keep subsequent site labels from stacking on top of this one.
                blockers.Add(Rect.MinMaxRect(placed.xMin - 4f, placed.yMin - 4f, placed.xMax + 4f, placed.yMax + 4f));
                if (shift == Vector2.zero) continue;
                // Slide only across the camera plane, so the label keeps its distance from the camera and its original size.
                float depth = anchorScreen.z;
                Vector3 p0 = cam.ScreenToWorldPoint(new Vector3(0f, 0f, depth));
                Vector3 ux = cam.ScreenToWorldPoint(new Vector3(1f, 0f, depth)) - p0;
                Vector3 uy = cam.ScreenToWorldPoint(new Vector3(0f, 1f, depth)) - p0;
                Vector2 target = r.center + shift;
                Vector2 request = shift;
                for (int pass = 0; pass < 4; pass++)
                {
                    e.Go.transform.position = e.Anchor + ux * request.x + uy * request.y;
                    if (!TryLabelScreenRect(cam, e, out Rect got, out _)) break;
                    Vector2 err = target - got.center;
                    if (err.sqrMagnitude < 0.25f) break;
                    // Correct by how far the label actually moved on screen for the requested move.
                    Vector2 moved = got.center - r.center;
                    float kx = Mathf.Abs(request.x) > 0.5f && Mathf.Abs(moved.x) > 0.01f ? moved.x / request.x : 1f;
                    float ky = Mathf.Abs(request.y) > 0.5f && Mathf.Abs(moved.y) > 0.01f ? moved.y / request.y : 1f;
                    if (Mathf.Abs(kx) > 0.2f) err.x /= kx;
                    if (Mathf.Abs(ky) > 0.2f) err.y /= ky;
                    request += err;
                }
            }
        }

        static bool TryLabelScreenRect(Camera cam, Entry e, out Rect rect, out Vector3 anchorScreen)
        {
            rect = default;
            anchorScreen = cam.WorldToScreenPoint(e.Anchor);
            if (anchorScreen.z <= 0f) return false;
            e.Tmp.ForceMeshUpdate();
            Bounds b = e.Tmp.textBounds;
            if (b.size.x <= 0.001f) return false;
            var t = e.Go.transform;
            Vector3 c0 = cam.WorldToScreenPoint(t.TransformPoint(new Vector3(b.min.x, b.min.y, 0f)));
            Vector3 c1 = cam.WorldToScreenPoint(t.TransformPoint(new Vector3(b.max.x, b.min.y, 0f)));
            Vector3 c2 = cam.WorldToScreenPoint(t.TransformPoint(new Vector3(b.max.x, b.max.y, 0f)));
            Vector3 c3 = cam.WorldToScreenPoint(t.TransformPoint(new Vector3(b.min.x, b.max.y, 0f)));
            float minX = Mathf.Min(Mathf.Min(c0.x, c1.x), Mathf.Min(c2.x, c3.x));
            float maxX = Mathf.Max(Mathf.Max(c0.x, c1.x), Mathf.Max(c2.x, c3.x));
            float minY = Mathf.Min(Mathf.Min(c0.y, c1.y), Mathf.Min(c2.y, c3.y));
            float maxY = Mathf.Max(Mathf.Max(c0.y, c1.y), Mathf.Max(c2.y, c3.y));
            float pad = 4f; // outline
            rect = Rect.MinMaxRect(minX - pad, minY - pad, maxX + pad, maxY + pad);
            return true;
        }

        static readonly List<Canvas> cachedCanvases = new();
        static float nextCanvasScanTime;
        static float nextBlockerRefreshTime;
        static int lastBlockerScreenW;
        static int lastBlockerScreenH;

        static void CollectBlockers()
        {
            float now = Time.unscaledTime;
            int swi = Screen.width, shi = Screen.height;
            if (now < nextBlockerRefreshTime && swi == lastBlockerScreenW && shi == lastBlockerScreenH)
                return;
            nextBlockerRefreshTime = now + 0.2f;
            lastBlockerScreenW = swi;
            lastBlockerScreenH = shi;

            if (now >= nextCanvasScanTime || cachedCanvases.Count == 0)
            {
                nextCanvasScanTime = now + 1.0f;
                cachedCanvases.Clear();
                foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                    if (c != null && c.isRootCanvas && c.renderMode != RenderMode.WorldSpace)
                        cachedCanvases.Add(c);
            }

            blockers.Clear();
            float sw = swi, sh = shi;
            for (int ci = 0; ci < cachedCanvases.Count; ci++)
            {
                var canvas = cachedCanvases[ci];
                if (canvas == null || !canvas.isActiveAndEnabled || !canvas.isRootCanvas) continue;
                if (canvas.renderMode == RenderMode.WorldSpace) continue;
                imageScratch.Clear();
                canvas.GetComponentsInChildren(false, imageScratch);
                foreach (var img in imageScratch)
                {
                    if (img == null || !img.isActiveAndEnabled || img.color.a < 0.35f) continue;
                    var cg = img.GetComponentInParent<CanvasGroup>();
                    if (cg != null && cg.alpha < 0.35f) continue;
                    img.rectTransform.GetWorldCorners(labelCorners);
                    Camera uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                    Vector2 a = RectTransformUtility.WorldToScreenPoint(uiCam, labelCorners[0]);
                    Vector2 c = RectTransformUtility.WorldToScreenPoint(uiCam, labelCorners[2]);
                    var rect = Rect.MinMaxRect(Mathf.Min(a.x, c.x), Mathf.Min(a.y, c.y), Mathf.Max(a.x, c.x), Mathf.Max(a.y, c.y));
                    if (rect.width < 24f || rect.height < 14f) continue;
                    if (rect.width > sw * 0.92f && rect.height > sh * 0.92f) continue; // full-screen backdrop
                    blockers.Add(rect);
                }
            }
        }

        static bool Fits(Rect r)
        {
            if (r.xMin < ScreenPad || r.yMin < ScreenPad || r.xMax > Screen.width - ScreenPad || r.yMax > Screen.height - ScreenPad)
                return false;
            foreach (var b in blockers)
                if (r.Overlaps(b)) return false;
            return true;
        }

        static Rect Shifted(Rect r, Vector2 d) => new Rect(r.x + d.x, r.y + d.y, r.width, r.height);

        /// <summary>Smallest screen move that puts the label fully on screen and off every HUD panel. Zero if it already fits.</summary>
        static float[] shiftXs = new float[64];
        static float[] shiftYs = new float[64];

        static void EnsureShiftCapacity(ref float[] arr, int need)
        {
            if (arr.Length < need) arr = new float[Mathf.NextPowerOfTwo(need)];
        }

        /// <summary>Smallest screen move that puts the label fully on screen and off every HUD panel. Zero if it already fits.</summary>
        static Vector2 FindShift(Rect r)
        {
            if (Fits(r)) return Vector2.zero;
            Vector2 best = Vector2.zero;
            float bestCost = float.MaxValue;
            // Same candidate order as before: straight moves, then lining the label up beside or below each panel.
            int nx = 0, ny = 0;
            EnsureShiftCapacity(ref shiftXs, blockers.Count * 2 + 8);
            EnsureShiftCapacity(ref shiftYs, blockers.Count * 2 + 8);
            shiftXs[nx++] = 0f;
            shiftYs[ny++] = 0f;
            shiftXs[nx++] = ScreenPad - r.xMin;
            shiftXs[nx++] = Screen.width - ScreenPad - r.xMax;
            shiftYs[ny++] = ScreenPad - r.yMin;
            shiftYs[ny++] = Screen.height - ScreenPad - r.yMax;
            for (int bi = 0; bi < blockers.Count; bi++)
            {
                var b = blockers[bi];
                shiftXs[nx++] = b.xMin - 6f - r.xMax;
                shiftXs[nx++] = b.xMax + 6f - r.xMin;
                shiftYs[ny++] = b.yMin - 6f - r.yMax;
                shiftYs[ny++] = b.yMax + 6f - r.yMin;
            }
            for (int ix = 0; ix < nx; ix++)
            {
                float dx = shiftXs[ix];
                for (int iy = 0; iy < ny; iy++)
                {
                    float dy = shiftYs[iy];
                    if (dx == 0f && dy == 0f) continue;
                    float cost = Mathf.Sqrt(dx * dx + dy * dy);
                    // A farther candidate cannot beat the best fitting move, and equal cost keeps the earlier one.
                    if (cost >= bestCost) continue;
                    var d = new Vector2(dx, dy);
                    if (!Fits(Shifted(r, d))) continue;
                    bestCost = cost;
                    best = d;
                }
            }
            if (bestCost < float.MaxValue) return best;

            // Nothing fully clear: stay on screen and cover as little panel area as possible, preferring the smaller move.
            float bestPenalty = float.MaxValue;
            for (int ix = -30; ix <= 30; ix++)
            for (int iy = -20; iy <= 20; iy++)
            {
                var d = new Vector2(ix * 12f, iy * 12f);
                var sft = Shifted(r, d);
                if (sft.xMin < ScreenPad || sft.yMin < ScreenPad || sft.xMax > Screen.width - ScreenPad || sft.yMax > Screen.height - ScreenPad) continue;
                float overlap = 0f;
                for (int bi = 0; bi < blockers.Count; bi++)
                {
                    var b = blockers[bi];
                    float ox = Mathf.Min(sft.xMax, b.xMax) - Mathf.Max(sft.xMin, b.xMin);
                    float oy = Mathf.Min(sft.yMax, b.yMax) - Mathf.Max(sft.yMin, b.yMin);
                    if (ox > 0f && oy > 0f) overlap += ox * oy;
                }
                float penalty = overlap * 1000f + d.magnitude;
                if (penalty < bestPenalty) { bestPenalty = penalty; best = d; }
            }
            return best;
        }

    }
}
