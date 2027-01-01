using System;
using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// XCOM 2 Geoscape-style rotatable 3D Mars globe for the Planet Map (HGW-396).
    /// Renders a ray-traced 3D Mars sphere with real NASA albedo + MOLA elevation, dynamic terraforming
    /// (polar caps, basins flooding into oceans, vegetation belts, atmospheric Fresnel rim glow, night city lights),
    /// curved 3D great-circle travel arcs, pulsing site Age problem rings, and 3D-projected clickable site pins.
    /// </summary>
    public sealed class MainGameMarsGlobe3D : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        public struct SectorCoord
        {
            public float LatDeg;
            public float LonDeg;
            public string ShortName;
        }

        // Real Martian geography matching MainGamePlanetData.Sectors order (0..5).
        public static readonly SectorCoord[] SectorCoords =
        {
            new SectorCoord { LatDeg =  38f, LonDeg =  -24f, ShortName = "Landing Basin" },   // 0: Acidalia / northern plain
            new SectorCoord { LatDeg =  74f, LonDeg =   -8f, ShortName = "North Polar" },     // 1: Planum Boreum
            new SectorCoord { LatDeg =   8f, LonDeg = -104f, ShortName = "Tharsis" },         // 2: Tharsis / Olympus Mons
            new SectorCoord { LatDeg =  -6f, LonDeg =   46f, ShortName = "Equatorial" },      // 3: Warm equatorial band
            new SectorCoord { LatDeg = -42f, LonDeg =   70f, ShortName = "Hellas" },          // 4: Hellas Planitia
            new SectorCoord { LatDeg = -72f, LonDeg =   18f, ShortName = "South Polar" },     // 5: Planum Australe
        };

        const float DefaultYaw = 8f;
        const float DefaultPitch = 10f;
        float DefaultCamDist = 2.15f;
        float MinCamDist = 1.68f;
        float MaxCamDist = 3.20f;
        /// <summary>HGW-408: full-screen Globe with compact pins sitting on the planet.</summary>
        public bool CleanLayout { get; private set; }
        public GameObject SectorBar => viewportRt != null ? viewportRt.Find("GlobeSectorBar")?.gameObject : null;
        public bool PinVisible(int i) => i >= 0 && i < pinRts.Count && facingDots[i] > 0.05f;
        public bool AnomalyInView(string id)
        {
            foreach (var p in anomalyPins) if (p.BoundId == id && p.Root != null && p.Root.activeSelf && p.Group.alpha > 0.6f) return true;
            return false;
        }
        public RectTransform AnomalyRect(string id)
        {
            foreach (var p in anomalyPins) if (p.BoundId == id && p.Root != null && p.Root.activeInHierarchy && p.Group.alpha > 0.35f) return p.Rt;
            return null;
        }
        public RectTransform PinRect(int i) => i >= 0 && i < pinRts.Count ? pinRts[i] : null;
        const float FovHalfDeg = 25.5f;
        static readonly float FovTan = Mathf.Tan(FovHalfDeg * Mathf.Deg2Rad);

        RectTransform viewportRt;
        RawImage globeImage;
        Material globeMat;
        MarsGlobeArcGraphic arcGraphic;

        // Interactive rotation & zoom state
        float yawDeg = DefaultYaw;
        float pitchDeg = DefaultPitch;
        float camDist = 2.15f;
        float targetCamDist = 2.15f;
        float velYaw;
        float velPitch;
        bool dragging;
        bool autoFocusing;
        float focusYaw;
        float focusPitch;

        // Bound sector pin cards from MainGamePlanetMapUI (kept as the exact GuideSectorTile RectTransforms)
        readonly List<RectTransform> pinRts = new();
        readonly List<RectTransform> claimRts = new();
        readonly List<CanvasGroup> pinGroups = new();
        readonly List<CanvasGroup> claimGroups = new();
        readonly List<(Image bg, TextMeshProUGUI label, Image dot, Button btn)> quickButtons = new();
        Action<int> onQuickSelect;
        Action<string> onSelectAnomaly;

        // HGW-398: Geoscape "?" resource anomaly pins & dynamic sweeping day/night sun
        struct AnomalyPinUi
        {
            public GameObject Root;
            public RectTransform Rt;
            public Image Bg;
            public Outline Ring;
            public TextMeshProUGUI Glyph;
            public Button Btn;
            public CanvasGroup Group;
            public string BoundId;
        }
        public struct AnomalyOverlayInfo
        {
            public Vector2 ScreenPos;
            public float Alpha;
            public float Progress01;
            public bool Selected;
            public bool Scanning;
            public bool Timed;
            public bool Discovered;
        }
        readonly List<AnomalyPinUi> anomalyPins = new();
        readonly List<AnomalyOverlayInfo> anomalyOverlays = new();
        Transform anomalyLayer;
        bool geoscapeScanning;
        float geoscapeSpeedMult = 1f;
        string selectedAnomalyId = "";
        string activeScanAnomalyId = "";
        float sunAngleRad = 0.58f; // starts at the pleasant default 3/4 Mars illumination

        // Cached per-frame projection buffers
        readonly Vector2[] anchorPos = new Vector2[8];
        readonly Vector2[] cardPos = new Vector2[8];
        readonly float[] facingDots = new float[8];
        readonly float[] viewZ = new float[8];
        readonly bool[] pinVisible = new bool[8];
        readonly int[] sortOrder = new int[8];

        // Shader property IDs
        static readonly int PropHeightTex = Shader.PropertyToID("_HeightTex");
        static readonly int PropRotX = Shader.PropertyToID("_RotX");
        static readonly int PropRotY = Shader.PropertyToID("_RotY");
        static readonly int PropRotZ = Shader.PropertyToID("_RotZ");
        static readonly int PropAspect = Shader.PropertyToID("_Aspect");
        static readonly int PropCamDist = Shader.PropertyToID("_CamDist");
        static readonly int PropFovTan = Shader.PropertyToID("_FovTan");
        static readonly int PropWaterLevel = Shader.PropertyToID("_WaterLevel");
        static readonly int PropSeaLevel = Shader.PropertyToID("_SeaLevel");
        // MarsGlobeHeight elevation (linear) that leaves each percent of the planet below it, 0% to 12%.
        static readonly float[] SeaLevelByCover = { 0.0052f, 0.0094f, 0.0138f, 0.0172f, 0.0189f, 0.0201f, 0.0212f, 0.0222f, 0.0233f, 0.0246f, 0.0262f, 0.0279f, 0.0297f };
        static float RealisticSeaLevel(float cover)
        {
            if (cover <= 0.01f) return 0f;
            float f = Mathf.Clamp(cover, 0f, SeaLevelByCover.Length - 1.001f);
            int i = (int)f;
            return Mathf.Lerp(SeaLevelByCover[i], SeaLevelByCover[i + 1], f - i);
        }
        static readonly int PropPlantsLevel = Shader.PropertyToID("_PlantsLevel");
        static readonly int PropAirLevel = Shader.PropertyToID("_AirLevel");
        static readonly int PropIceLevel = Shader.PropertyToID("_IceLevel");
        static readonly int PropEqThawLevel = Shader.PropertyToID("_EqThawLevel");
        static readonly int PropMicrobeLevel = Shader.PropertyToID("_MicrobeLevel");
        static readonly int PropAmberHazeLevel = Shader.PropertyToID("_AmberHazeLevel");
        static readonly int PropAerogelPos = Shader.PropertyToID("_AerogelPos");
        public const float AerogelOasisLatDeg = 22.0f;
        public const float AerogelOasisLonDeg = -28.0f;
        static readonly int PropTimeSec = Shader.PropertyToID("_TimeSec");
        static readonly int PropSunDir = Shader.PropertyToID("_SunDir");
        static readonly int[] PropCityPos =
        {
            Shader.PropertyToID("_CityPos0"),
            Shader.PropertyToID("_CityPos1"),
            Shader.PropertyToID("_CityPos2"),
            Shader.PropertyToID("_CityPos3"),
            Shader.PropertyToID("_CityPos4"),
            Shader.PropertyToID("_CityPos5"),
        };

        public float YawDeg => yawDeg;
        public float PitchDeg => pitchDeg;
        public float CamDist => camDist;

        public void Initialize(
            RectTransform viewport,
            List<(Image bg, TextMeshProUGUI label, Outline ring)> tiles,
            List<Image> claimFrames,
            Action<int> selectCallback)
        {
            viewportRt = viewport;
            onQuickSelect = selectCallback;

            // Ensure viewport clips cleanly
            if (viewport.GetComponent<RectMask2D>() == null)
                viewport.gameObject.AddComponent<RectMask2D>();

            // 1. Ray-traced 3D Mars RawImage layer (bottom-most inside viewport)
            var globeGo = new GameObject("MarsGlobe3D_Surface", typeof(RectTransform), typeof(RawImage));
            globeGo.transform.SetParent(viewport, false);
            globeGo.transform.SetAsFirstSibling();
            var grt = globeGo.GetComponent<RectTransform>();
            grt.anchorMin = Vector2.zero;
            grt.anchorMax = Vector2.one;
            grt.offsetMin = Vector2.zero;
            grt.offsetMax = Vector2.zero;

            globeImage = globeGo.GetComponent<RawImage>();
            globeImage.raycastTarget = true; // receives drag & scroll events routed up to this component

            var shader = Resources.Load<Shader>("TT/MarsGlobe3D") ?? Shader.Find("Hidden/TT/MarsGlobe3D");
            var albedo = Resources.Load<Texture2D>("TT/MarsGlobeAlbedo");
            var height = Resources.Load<Texture2D>("TT/MarsGlobeHeight");

            if (shader != null)
            {
                globeMat = new Material(shader);
                if (albedo != null)
                {
                    albedo.wrapMode = TextureWrapMode.Repeat;
                    globeImage.texture = albedo;
                    globeMat.mainTexture = albedo;
                }
                if (height != null)
                {
                    height.wrapMode = TextureWrapMode.Repeat;
                    globeMat.SetTexture(PropHeightTex, height);
                }
                globeMat.SetVector(PropSunDir, new Vector4(-0.66f, 0.34f, -0.67f, 0f).normalized);
                globeImage.material = globeMat;
            }
            else
            {
                globeImage.color = new Color(0.06f, 0.09f, 0.16f, 1f);
            }

            // 2. Curved 3D Travel Arcs, Convoys, Alert Rings, & Pin Leader Stems layer
            var arcGo = new GameObject("MarsGlobe3D_Arcs", typeof(RectTransform), typeof(CanvasRenderer), typeof(MarsGlobeArcGraphic));
            arcGo.transform.SetParent(viewport, false);
            arcGo.transform.SetSiblingIndex(1);
            var art = arcGo.GetComponent<RectTransform>();
            art.anchorMin = Vector2.zero;
            art.anchorMax = Vector2.one;
            art.offsetMin = Vector2.zero;
            art.offsetMax = Vector2.zero;
            arcGraphic = arcGo.GetComponent<MarsGlobeArcGraphic>();
            arcGraphic.raycastTarget = false;
            arcGraphic.Bind(this);

            // 3. Bind sector pin cards + claim frames with CanvasGroups for smooth back-face occlusion
            pinRts.Clear();
            claimRts.Clear();
            pinGroups.Clear();
            claimGroups.Clear();
            for (int i = 0; i < tiles.Count; i++)
            {
                var prt = (RectTransform)tiles[i].bg.transform;
                prt.sizeDelta = new Vector2(228f, 78f);
                if (tiles[i].label != null)
                {
                    tiles[i].label.enableAutoSizing = true;
                    tiles[i].label.fontSizeMin = 8.5f;
                    tiles[i].label.fontSizeMax = 14.5f;
                    tiles[i].label.overflowMode = TextOverflowModes.Ellipsis;
                }
                var rLbl = prt.Find("Rival Claim Bar/RivalLabel")?.GetComponent<TextMeshProUGUI>();
                if (rLbl != null)
                {
                    rLbl.enableAutoSizing = true;
                    rLbl.fontSizeMin = 7.5f;
                    rLbl.fontSizeMax = 10f;
                    rLbl.overflowMode = TextOverflowModes.Ellipsis;
                    ((RectTransform)rLbl.transform).sizeDelta = new Vector2(210f, 14f);
                }
                var pg = prt.GetComponent<CanvasGroup>(); if (pg == null) pg = prt.gameObject.AddComponent<CanvasGroup>();
                pinRts.Add(prt);
                pinGroups.Add(pg);

                if (i < claimFrames.Count && claimFrames[i] != null)
                {
                    var crt = (RectTransform)claimFrames[i].transform;
                    crt.sizeDelta = new Vector2(214f, 84f);
                    var cg = crt.GetComponent<CanvasGroup>(); if (cg == null) cg = crt.gameObject.AddComponent<CanvasGroup>();
                    claimRts.Add(crt);
                    claimGroups.Add(cg);
                }
                else
                {
                    claimRts.Add(null);
                    claimGroups.Add(null);
                }
            }

            // 4. Tactical Geoscape HUD overlay inside viewport (controls hint + sector quick-focus pills + Reset View)
            BuildOverlayControls(viewport);
        }

        public void EnableCleanLayout()
        {
            CleanLayout = true;
            DefaultCamDist = 3.05f; MinCamDist = 2.0f; MaxCamDist = 3.8f;
            camDist = targetCamDist = DefaultCamDist;
            var hint = viewportRt.Find("GlobeHint"); if (hint != null) hint.gameObject.SetActive(false);
            var reset = viewportRt.Find("Reset Globe View Button"); if (reset != null) reset.gameObject.SetActive(false);
            if (SectorBar != null) SectorBar.SetActive(false);
            foreach (var prt in pinRts)
            {
                var t = prt.Find("Text")?.GetComponent<TextMeshProUGUI>();
                if (t == null) continue;
                t.fontSizeMin = 12f; t.fontSizeMax = 17f;
                t.overflowMode = TextOverflowModes.Ellipsis;
            }
        }

        void BuildOverlayControls(RectTransform viewport)
        {
            // Top-left subtle Geoscape tactical readout
            var hintGo = new GameObject("GlobeHint", typeof(RectTransform), typeof(Image));
            hintGo.transform.SetParent(viewport, false);
            var hrt = hintGo.GetComponent<RectTransform>();
            hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0f, 1f);
            hrt.anchoredPosition = new Vector2(10f, -8f);
            hrt.sizeDelta = new Vector2(268f, 24f);
            var himg = hintGo.GetComponent<Image>();
            himg.color = new Color(0.04f, 0.08f, 0.16f, 0.78f);
            himg.raycastTarget = false;
            var htxt = MakeHudText(hintGo.transform, "DRAG TO SPIN  ·  SCROLL TO ZOOM", 11.5f, FontStyles.Bold, new Color(0.76f, 0.88f, 1f, 0.92f));
            htxt.alignment = TextAlignmentOptions.Center;

            // Top-right Reset View button
            var resetBtn = MakeMiniButton(viewport, "Reset Globe View Button", "Reset View",
                new Vector2(1f, 1f), new Vector2(-10f, -8f), new Vector2(96f, 24f),
                new Color(0.09f, 0.18f, 0.34f, 0.88f), ResetView, out _);
            var resetOl = resetBtn.gameObject.AddComponent<Outline>();
            resetOl.effectColor = new Color(0.95f, 0.72f, 0.25f, 0.65f);
            resetOl.effectDistance = new Vector2(1f, -1f);

            // Bottom quick-focus bar so every Martian sector (including far-side sectors) is 1 click away
            var barGo = new GameObject("GlobeSectorBar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(viewport, false);
            var brt = barGo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 0f);
            brt.anchorMax = new Vector2(0.5f, 0f);
            brt.pivot = new Vector2(0.5f, 0f);
            brt.anchoredPosition = new Vector2(0f, 6f);
            brt.sizeDelta = new Vector2(820f, 30f);
            var bimg = barGo.GetComponent<Image>();
            bimg.color = new Color(0.04f, 0.08f, 0.15f, 0.84f);
            bimg.raycastTarget = false;
            var bol = barGo.AddComponent<Outline>();
            bol.effectColor = new Color(0.24f, 0.46f, 0.72f, 0.55f);
            bol.effectDistance = new Vector2(1f, -1f);

            quickButtons.Clear();
            int n = Mathf.Min(SectorCoords.Length, MainGamePlanetData.Sectors.Length);
            float pillW = 130f;
            float gap = 5f;
            float totalW = n * pillW + (n - 1) * gap;
            float x0 = -totalW * 0.5f + pillW * 0.5f;
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                var btn = MakeMiniButton(barGo.transform, "QuickFocus_" + SectorCoords[i].ShortName, SectorCoords[i].ShortName,
                    new Vector2(0.5f, 0.5f), new Vector2(x0 + i * (pillW + gap), 0f), new Vector2(pillW, 24f),
                    new Color(0.08f, 0.15f, 0.28f, 0.95f), () =>
                    {
                        FocusSector(idx, false);
                        onQuickSelect?.Invoke(idx);
                    }, out var lbl);
                lbl.margin = new Vector4(12f, 0f, 4f, 0f);

                var dotGo = new GameObject("Dot", typeof(RectTransform), typeof(Image));
                dotGo.transform.SetParent(btn.transform, false);
                var drt = dotGo.GetComponent<RectTransform>();
                drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0f, 0.5f);
                drt.anchoredPosition = new Vector2(6f, 0f);
                drt.sizeDelta = new Vector2(8f, 8f);
                var dotImg = dotGo.GetComponent<Image>();
                dotImg.raycastTarget = false;
                dotImg.color = new Color(0.6f, 0.75f, 0.9f, 1f);

                quickButtons.Add((btn.GetComponent<Image>(), lbl, dotImg, btn));
            }
        }

        public void SetAnomalyCallback(Action<string> callback) => onSelectAnomaly = callback;

        public void SetGeoscapeState(bool scanning, float speedMult, string selectedId, string activeScanId)
        {
            geoscapeScanning = scanning;
            geoscapeSpeedMult = Mathf.Max(1f, speedMult);
            selectedAnomalyId = selectedId ?? "";
            activeScanAnomalyId = activeScanId ?? "";
        }

        public void FocusLatLon(float latDeg, float lonDeg, bool immediate = false)
        {
            float targetYaw = NormalizeAngle(lonDeg);
            float targetPitch = Mathf.Clamp(latDeg, -58f, 58f);
            velYaw = 0f;
            velPitch = 0f;
            if (immediate)
            {
                yawDeg = targetYaw;
                pitchDeg = targetPitch;
                autoFocusing = false;
            }
            else
            {
                focusYaw = targetYaw;
                focusPitch = targetPitch;
                autoFocusing = true;
            }
        }

        public void ResetView()
        {
            focusYaw = DefaultYaw;
            focusPitch = DefaultPitch;
            targetCamDist = DefaultCamDist;
            autoFocusing = true;
            velYaw = 0f;
            velPitch = 0f;
        }

        public void FocusSector(int index, bool immediate = false)
        {
            if (index < 0 || index >= SectorCoords.Length) return;
            var sc = SectorCoords[index];
            // Offset pitch slightly so polar caps stay gracefully framed
            float clampedPitch = Mathf.Clamp(sc.LatDeg * 0.82f, -58f, 58f);
            if (immediate)
            {
                yawDeg = sc.LonDeg;
                pitchDeg = clampedPitch;
                velYaw = 0f;
                velPitch = 0f;
                autoFocusing = false;
            }
            else
            {
                focusYaw = sc.LonDeg;
                focusPitch = clampedPitch;
                autoFocusing = true;
                velYaw = 0f;
                velPitch = 0f;
            }
        }

        public void FocusSectorIfNeeded(int index)
        {
            if (index < 0 || index >= SectorCoords.Length) return;
            if (facingDots[index] < 0.22f)
                FocusSector(index, false);
        }

        public void SetRotationImmediate(float yaw, float pitch, float zoomDist = -1f)
        {
            yawDeg = NormalizeAngle(yaw);
            pitchDeg = Mathf.Clamp(pitch, -68f, 68f);
            if (zoomDist > 0f)
            {
                camDist = Mathf.Clamp(zoomDist, MinCamDist, MaxCamDist);
                targetCamDist = camDist;
            }
            velYaw = 0f;
            velPitch = 0f;
            autoFocusing = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            dragging = true;
            autoFocusing = false;
            velYaw = 0f;
            velPitch = 0f;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!dragging) return;
            float sensitivity = 0.28f * (camDist / DefaultCamDist);
            float dYaw = -eventData.delta.x * sensitivity;
            float dPitch = -eventData.delta.y * sensitivity;
            yawDeg = NormalizeAngle(yawDeg + dYaw);
            pitchDeg = Mathf.Clamp(pitchDeg + dPitch, -68f, 68f);
            float dt = Mathf.Max(0.008f, Time.unscaledDeltaTime);
            velYaw = Mathf.Lerp(velYaw, dYaw / dt, 0.5f);
            velPitch = Mathf.Lerp(velPitch, dPitch / dt, 0.5f);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            dragging = false;
        }

        public void OnScroll(PointerEventData eventData)
        {
            float delta = eventData.scrollDelta.y;
            if (Mathf.Abs(delta) < 0.001f) return;
            targetCamDist = Mathf.Clamp(targetCamDist - delta * 0.16f, MinCamDist, MaxCamDist);
        }

        public void Tick(MainGameColony c, int selectedSector)
        {
            if (viewportRt == null) return;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);

            // Smooth zoom
            camDist = Mathf.Lerp(camDist, targetCamDist, 1f - Mathf.Exp(-10f * dt));

            // Smooth focus or inertia damping
            if (autoFocusing && !dragging)
            {
                float dYaw = Mathf.DeltaAngle(yawDeg, focusYaw);
                float dPitch = focusPitch - pitchDeg;
                float k = 1f - Mathf.Exp(-7.5f * dt);
                yawDeg = NormalizeAngle(yawDeg + dYaw * k);
                pitchDeg = Mathf.Clamp(pitchDeg + dPitch * k, -68f, 68f);
                if (Mathf.Abs(dYaw) < 0.25f && Mathf.Abs(dPitch) < 0.25f)
                {
                    yawDeg = NormalizeAngle(focusYaw);
                    pitchDeg = Mathf.Clamp(focusPitch, -68f, 68f);
                    autoFocusing = false;
                }
            }
            else if (!dragging)
            {
                if (Mathf.Abs(velYaw) > 0.05f || Mathf.Abs(velPitch) > 0.05f)
                {
                    yawDeg = NormalizeAngle(yawDeg + velYaw * dt);
                    pitchDeg = Mathf.Clamp(pitchDeg + velPitch * dt, -68f, 68f);
                    float damp = Mathf.Exp(-5.5f * dt);
                    velYaw *= damp;
                    velPitch *= damp;
                }
            }

            // Compute exact rotation matrices
            Quaternion localToView = Quaternion.Euler(-pitchDeg, 0f, 0f) * Quaternion.Euler(0f, yawDeg, 0f);
            Quaternion viewToLocal = Quaternion.Inverse(localToView);
            Matrix4x4 rotMat = Matrix4x4.Rotate(viewToLocal);

            Rect rect = viewportRt.rect;
            float w = Mathf.Max(1f, rect.width);
            float h = Mathf.Max(1f, rect.height);
            float aspect = w / h;

            // Update shader uniforms
            if (globeMat != null)
            {
                globeMat.SetVector(PropRotX, rotMat.GetRow(0));
                globeMat.SetVector(PropRotY, rotMat.GetRow(1));
                globeMat.SetVector(PropRotZ, rotMat.GetRow(2));
                globeMat.SetFloat(PropAspect, aspect);
                globeMat.SetFloat(PropCamDist, camDist);
                globeMat.SetFloat(PropFovTan, FovTan);
                globeMat.SetFloat(PropTimeSec, Time.unscaledTime);
                if (geoscapeScanning)
                {
                    float sweepRadPerSec = 0.85f + 0.38f * Mathf.Log(geoscapeSpeedMult + 1f);
                    sunAngleRad = Mathf.Repeat(sunAngleRad + dt * sweepRadPerSec, Mathf.PI * 2f);
                }
                Vector3 dynSun = new Vector3(-Mathf.Sin(sunAngleRad) * 0.94f, 0.32f, -Mathf.Cos(sunAngleRad) * 0.94f).normalized;
                globeMat.SetVector(PropSunDir, new Vector4(dynSun.x, dynSun.y, dynSun.z, 0f));

                if (c != null)
                {
                    float water = Mathf.Clamp01(c.WaterLook);
                    float plants = Mathf.Clamp01(c.PlantCover / 100f);
                    float air = Mathf.Clamp01(c.AirLook / 0.85f);
                    float ice = Mathf.Clamp01(1f - Mathf.InverseLerp(-55f, MainGameRealisticPlanetData.Enabled ? (float)MainGameRealisticPlanetData.WinTemperature : 18f, c.PlanetTemperature) * 0.80f);
                    if (c.HasPolarFrostRetreatMilestone) ice = Mathf.Min(ice, 0.52f);
                    float amberHaze = c.HasPolarFrostRetreatMilestone
                        ? Mathf.Clamp01(0.62f + Mathf.InverseLerp(-50f, -30f, c.PlanetTemperature) * 0.38f)
                        : Mathf.Clamp01(Mathf.InverseLerp(-56f, -49f, c.PlanetTemperature) * 0.25f);
                    float eqThaw = c.HasEquatorialThawMilestone
                        ? Mathf.Clamp01(0.82f + Mathf.InverseLerp(-40f, -25f, c.PlanetTemperature) * 0.18f)
                        : Mathf.Clamp01(Mathf.InverseLerp(-44f, -39f, c.PlanetTemperature) * 0.28f);
                    float microbesPct = c.RealisticMicrobesPercent;
                    float microbeLevel = c.HasMicrobeBloomMilestone
                        ? Mathf.Clamp01(0.62f + Mathf.Clamp01(microbesPct / 25f) * 0.38f)
                        : Mathf.Clamp01(microbesPct / 4f) * 0.28f;
                    globeMat.SetFloat(PropWaterLevel, water);
                    globeMat.SetFloat(PropSeaLevel, MainGameRealisticPlanetData.Enabled ? RealisticSeaLevel(c.PlanetWater) : 0f);
                    globeMat.SetFloat(PropPlantsLevel, plants);
                    globeMat.SetFloat(PropAirLevel, air);
                    globeMat.SetFloat(PropIceLevel, ice);
                    globeMat.SetFloat(PropEqThawLevel, eqThaw);
                    globeMat.SetFloat(PropMicrobeLevel, microbeLevel);
                    globeMat.SetFloat(PropAmberHazeLevel, amberHaze);
                    if (c.HasAerogelOasisMilestone)
                    {
                        Vector3 ap = LatLonToLocal(AerogelOasisLatDeg, AerogelOasisLonDeg);
                        float aw = Mathf.Clamp01(0.82f + 0.06f * Mathf.Min(3, c.AerogelCovers));
                        globeMat.SetVector(PropAerogelPos, new Vector4(ap.x, ap.y, ap.z, aw));
                    }
                    else
                    {
                        globeMat.SetVector(PropAerogelPos, Vector4.zero);
                    }

                    for (int i = 0; i < PropCityPos.Length; i++)
                    {
                        if (i < c.PlanetSectors.Count && i < SectorCoords.Length && c.PlanetSectors[i].Founded)
                        {
                            Vector3 lp = LatLonToLocal(SectorCoords[i].LatDeg, SectorCoords[i].LonDeg);
                            float intensity = c.PlanetSectors[i].IsHome ? 1.0f : 0.72f;
                            globeMat.SetVector(PropCityPos[i], new Vector4(lp.x, lp.y, lp.z, intensity));
                        }
                        else
                        {
                            globeMat.SetVector(PropCityPos[i], Vector4.zero);
                        }
                    }
                }
            }

            // Project sector pins into 2D viewport space
            int count = Mathf.Min(pinRts.Count, SectorCoords.Length);
            float horizonZ = -1f / camDist;
            for (int i = 0; i < count; i++)
            {
                Vector3 localPt = LatLonToLocal(SectorCoords[i].LatDeg, SectorCoords[i].LonDeg);
                Vector3 vp = localToView * localPt;
                viewZ[i] = vp.z;
                facingDots[i] = -vp.z - (1f / camDist); // > 0 means strictly in front of geometric horizon

                Vector2 proj = ProjectViewPoint(vp, w, h, aspect);
                anchorPos[i] = proj;
                pinVisible[i] = vp.z < horizonZ + 0.14f;
                if (i > 0 && MainGamePrologueGlobe.Active) { pinVisible[i] = false; facingDots[i] = -2f; }
                sortOrder[i] = i;

                // Size pin card generously when an active Site Age Problem badge + "Go to [Site]" button is attached
                bool hasProblem = c != null && c.ActiveSiteAgeProblem(i) != null;
                Vector2 targetSize = hasProblem ? new Vector2(236f, 106f) : new Vector2(220f, 76f);
                if (CleanLayout)
                {
                    bool owned = c != null && i < c.PlanetSectors.Count && c.PlanetSectors[i].Founded;
                    targetSize = hasProblem ? new Vector2(240f, 100f) : owned ? new Vector2(190f, 50f) : new Vector2(160f, 34f);
                }
                if (pinRts[i].sizeDelta != targetSize)
                {
                    pinRts[i].sizeDelta = targetSize;
                    if (claimRts[i] != null) claimRts[i].sizeDelta = targetSize + new Vector2(10f, 10f);
                }

                // Float callout cards cleanly onto the left & right flanks of the 3D Mars globe (XCOM 2 Geoscape style)
                // so the entire 3D Mars sphere, oceans, continents, and curved travel arcs stay unobstructed!
                float globeRadiusPx = (h * 0.5f) / (Mathf.Sqrt(Mathf.Max(0.2f, camDist * camDist - 1f)) * FovTan);
                float sideSign = proj.x >= 0f ? 1f : -1f;
                float flankX = sideSign * Mathf.Max(globeRadiusPx + targetSize.x * 0.5f + 26f, Mathf.Abs(proj.x) + 32f);
                float flankY = proj.y * 1.05f;
                cardPos[i] = CleanLayout ? proj + new Vector2(0f, targetSize.y * 0.5f + 18f) : new Vector2(flankX, flankY);
            }

            // Clamp visible pin cards safely inside viewport margins (avoiding top hint/reset & bottom quick bar)
            float minY = -h * 0.5f + (CleanLayout ? 210f : 86f);
            float maxY = h * 0.5f - (CleanLayout ? 130f : 66f);
            float maxX = w * 0.5f - 126f;
            for (int i = 0; i < count; i++)
            {
                if (!pinVisible[i]) continue;
                cardPos[i] = new Vector2(
                    Mathf.Clamp(cardPos[i].x, -maxX, maxX),
                    Mathf.Clamp(cardPos[i].y, minY, maxY));
            }

            // Clean vertical separation per flank so cards on the same side never overlap each other
            for (int pass = 0; pass < 5; pass++)
            {
                for (int a = 0; a < count; a++)
                {
                    if (!pinVisible[a]) continue;
                    for (int b = a + 1; b < count; b++)
                    {
                        if (!pinVisible[b]) continue;
                        Vector2 halfA = pinRts[a].sizeDelta * 0.5f + new Vector2(8f, 6f);
                        Vector2 halfB = pinRts[b].sizeDelta * 0.5f + new Vector2(8f, 6f);
                        float dx = cardPos[b].x - cardPos[a].x;
                        float dy = cardPos[b].y - cardPos[a].y;
                        float ox = (halfA.x + halfB.x) - Mathf.Abs(dx);
                        float oy = (halfA.y + halfB.y) - Mathf.Abs(dy);
                        if (ox > 0f && oy > 0f)
                        {
                            float push = oy * 0.54f * (dy >= 0f ? 1f : -1f);
                            cardPos[a].y = Mathf.Clamp(cardPos[a].y - push, minY, maxY);
                            cardPos[b].y = Mathf.Clamp(cardPos[b].y + push, minY, maxY);
                        }
                    }
                }
            }

            // Sort pins back-to-front so closer pins layer above farther ones
            Array.Sort(sortOrder, 0, count, Comparer<int>.Create((a, b) => viewZ[b].CompareTo(viewZ[a])));

            int baseSibling = 2; // 0 = MarsGlobe3D_Surface, 1 = MarsGlobe3D_Arcs
            for (int k = 0; k < count; k++)
            {
                int i = sortOrder[k];
                float f = facingDots[i];
                // Smooth back-face fade: full alpha in front, fades smoothly to 0 past the limb
                float alpha = Mathf.Clamp01(Mathf.InverseLerp(-0.14f, 0.08f, f));
                float scale = CleanLayout ? 1f : Mathf.Lerp(0.78f, 1.0f, Mathf.Clamp01(Mathf.InverseLerp(-0.08f, 0.45f, f)));
                bool interactable = f > -0.02f;

                if (claimRts[i] != null)
                {
                    claimRts[i].anchoredPosition = cardPos[i];
                    claimRts[i].localScale = Vector3.one * scale;
                    claimRts[i].SetSiblingIndex(baseSibling++);
                    claimGroups[i].alpha = alpha;
                    claimGroups[i].blocksRaycasts = false;
                }

                pinRts[i].anchoredPosition = cardPos[i];
                pinRts[i].localScale = Vector3.one * scale;
                pinRts[i].SetSiblingIndex(baseSibling++);
                pinGroups[i].alpha = alpha;
                pinGroups[i].interactable = interactable;
                pinGroups[i].blocksRaycasts = interactable;
            }

            // Update bottom quick-focus bar pills (status dot + pulsing red alert dot + selected highlight)
            UpdateQuickBar(c, selectedSector);

            UpdateAnomalyPins(c, localToView, w, h, aspect, horizonZ);
            if (CleanLayout) DeclutterAnomalies(count);

            // Redraw 3D travel arcs, convoys, pulsing alert rings, anomaly scan arcs, and pin leader stems
            if (arcGraphic != null)
                arcGraphic.UpdateFrame(c, selectedSector, localToView, w, h, aspect, camDist, FovTan, anchorPos, cardPos, facingDots, count, anomalyOverlays);
        }

        /// <summary>HGW-408: keep ? pins off each other and off the region labels.</summary>
        void DeclutterAnomalies(int count)
        {
            int oi = 0;
            var live = new List<AnomalyPinUi>();
            foreach (var p in anomalyPins) if (p.Root != null && p.Root.activeSelf) live.Add(p);
            for (int k = 0; k < live.Count; k++)
            {
                var rt = live[k].Rt;
                Vector2 pos = rt.anchoredPosition;
                Vector2 half = rt.sizeDelta * 0.5f + new Vector2(6f, 6f);
                for (int pass = 0; pass < 6; pass++)
                {
                    bool moved = false;
                    for (int i = 0; i < count; i++)
                    {
                        if (!pinVisible[i]) continue;
                        moved |= PushOut(ref pos, half, cardPos[i], pinRts[i].sizeDelta * 0.5f + new Vector2(6f, 6f));
                    }
                    for (int j = 0; j < k; j++)
                        moved |= PushOut(ref pos, half, live[j].Rt.anchoredPosition, live[j].Rt.sizeDelta * 0.5f + new Vector2(6f, 6f));
                    if (!moved) break;
                }
                rt.anchoredPosition = pos;
                if (oi < anomalyOverlays.Count) { var o = anomalyOverlays[oi]; o.ScreenPos = pos; anomalyOverlays[oi] = o; }
                oi++;
            }
            if (anomalyLayer != null) anomalyLayer.SetSiblingIndex(2 + count * 2);
        }

        static bool PushOut(ref Vector2 pos, Vector2 half, Vector2 other, Vector2 ohalf)
        {
            Vector2 d = pos - other;
            float ox = half.x + ohalf.x - Mathf.Abs(d.x), oy = half.y + ohalf.y - Mathf.Abs(d.y);
            if (ox <= 0f || oy <= 0f) return false;
            if (ox < oy) pos.x += (d.x >= 0f ? 1f : -1f) * (ox + 1f);
            else pos.y += (d.y >= 0f ? 1f : -1f) * (oy + 1f);
            return true;
        }

        void UpdateQuickBar(MainGameColony c, int selectedSector)
        {
            if (c == null) return;
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6.5f);
            for (int i = 0; i < quickButtons.Count && i < c.PlanetSectors.Count; i++)
            {
                var qb = quickButtons[i];
                bool sel = i == selectedSector;
                bool founded = c.PlanetSectors[i].Founded;
                bool problem = c.ActiveSiteAgeProblem(i) != null;
                bool front = facingDots[i] > 0f;

                qb.bg.color = sel
                    ? new Color(0.18f, 0.36f, 0.62f, 0.98f)
                    : problem
                        ? Color.Lerp(new Color(0.32f, 0.08f, 0.08f, 0.95f), new Color(0.56f, 0.12f, 0.12f, 0.98f), pulse)
                        : new Color(0.07f, 0.13f, 0.24f, front ? 0.95f : 0.72f);

                qb.dot.color = problem
                    ? Color.Lerp(new Color(1f, 0.22f, 0.22f, 1f), new Color(1f, 0.85f, 0.3f, 1f), pulse)
                    : i == 0
                        ? new Color(0.95f, 0.76f, 0.28f, 1f)
                        : founded
                            ? new Color(0.36f, 0.95f, 0.55f, 1f)
                            : c.SectorClaim(i) == MainGameSectorClaim.FrontierSurveyed
                                ? new Color(0.35f, 0.80f, 1f, 1f)
                                : new Color(0.70f, 0.58f, 0.38f, 0.85f);

                qb.label.color = sel ? new Color(1f, 0.94f, 0.72f, 1f) : new Color(0.88f, 0.93f, 1f, front ? 1f : 0.75f);
            }
        }

        public static Vector3 LatLonToLocal(float latDeg, float lonDeg)
        {
            float lat = latDeg * Mathf.Deg2Rad;
            float lon = lonDeg * Mathf.Deg2Rad;
            float cLat = Mathf.Cos(lat);
            return new Vector3(cLat * Mathf.Sin(lon), Mathf.Sin(lat), -cLat * Mathf.Cos(lon));
        }

        public Vector2 ProjectViewPoint(Vector3 vp, float w, float h, float aspect)
        {
            float relZ = Mathf.Max(0.15f, vp.z + camDist);
            float ndcX = vp.x / (relZ * aspect * FovTan);
            float ndcY = vp.y / (relZ * FovTan);
            return new Vector2(ndcX * (w * 0.5f), ndcY * (h * 0.5f));
        }

        public static bool IsPointOccludedBySphere(Vector3 pView, float camDist)
        {
            // Ray from camera (0,0,-camDist) to pView: check if unit sphere blocks it before t = 1
            Vector3 ro = new Vector3(0f, 0f, -camDist);
            Vector3 d = pView - ro;
            float lenSq = d.sqrMagnitude;
            if (lenSq < 1e-6f) return false;
            float b = Vector3.Dot(ro, d);
            float c = ro.sqrMagnitude - 0.985f; // tiny margin so surface points aren't self-occluded
            float disc = b * b - lenSq * c;
            if (disc <= 0f) return false;
            float t = (-b - Mathf.Sqrt(disc)) / lenSq;
            return t > 0.001f && t < 0.985f;
        }

        void EnsureAnomalyLayer()
        {
            if (anomalyLayer != null || viewportRt == null) return;
            var go = new GameObject("MarsGlobe3D_Anomalies", typeof(RectTransform));
            go.transform.SetParent(viewportRt, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            if (arcGraphic != null)
                go.transform.SetSiblingIndex(arcGraphic.transform.GetSiblingIndex() + 1);
            anomalyLayer = go.transform;
        }

        AnomalyPinUi GetOrCreateAnomalyPin(int idx)
        {
            EnsureAnomalyLayer();
            while (anomalyPins.Count <= idx)
            {
                int slot = anomalyPins.Count;
                var go = new GameObject($"GlobeAnomalyPin_{slot}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(CanvasGroup));
                go.transform.SetParent(anomalyLayer, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(30f, 30f);

                var bg = go.GetComponent<Image>();
                bg.color = new Color(0.10f, 0.16f, 0.26f, 0.96f);
                var ring = go.AddComponent<Outline>();
                ring.effectColor = new Color(1f, 0.82f, 0.22f, 0.96f);
                ring.effectDistance = new Vector2(2f, -2f);

                var txtGo = new GameObject("Glyph", typeof(RectTransform));
                txtGo.transform.SetParent(go.transform, false);
                var tmp = txtGo.AddComponent<TextMeshProUGUI>();
                tmp.text = "?";
                tmp.fontSize = 20f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = new Color(1f, 0.92f, 0.38f, 1f);
                tmp.raycastTarget = false;
                var trt = tmp.rectTransform;
                trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
                trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;

                var btn = go.GetComponent<Button>();
                btn.targetGraphic = bg;
                int captured = slot;
                btn.onClick.AddListener(() =>
                {
                    if (captured < anomalyPins.Count && !string.IsNullOrEmpty(anomalyPins[captured].BoundId))
                        onSelectAnomaly?.Invoke(anomalyPins[captured].BoundId);
                });

                anomalyPins.Add(new AnomalyPinUi
                {
                    Root = go,
                    Rt = rt,
                    Bg = bg,
                    Ring = ring,
                    Glyph = tmp,
                    Btn = btn,
                    Group = go.GetComponent<CanvasGroup>(),
                    BoundId = ""
                });
            }
            return anomalyPins[idx];
        }

        void UpdateAnomalyPins(MainGameColony c, Quaternion localToView, float w, float h, float aspect, float horizonZ)
        {
            anomalyOverlays.Clear();
            bool prologue = c != null && MainGamePrologueGlobe.Active;
            if (c == null || (!c.TerraformChapterActive && !prologue))
            {
                for (int i = 0; i < anomalyPins.Count; i++)
                    if (anomalyPins[i].Root != null && anomalyPins[i].Root.activeSelf)
                        anomalyPins[i].Root.SetActive(false);
                return;
            }
            if (!prologue) c.EnsureGlobeAnomalies();
            var list = prologue ? MainGamePrologueGlobe.Pins(c) : c.GlobeAnomalies;
            int used = 0;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.2f);
            for (int i = 0; i < list.Count; i++)
            {
                var a = list[i];
                if (a == null || !a.IsActiveOnGlobe) continue;
                if (CleanLayout && (prologue || MainGameRegionScan.HidesGlobePin(c, a))) continue;
                if (MainGameRegionScan.IsRegionScan(a)) continue;
                Vector3 localPt = LatLonToLocal(a.latDeg, a.lonDeg);
                Vector3 vp = localToView * localPt;
                float facing = -vp.z - (1f / camDist);
                bool visible = vp.z < horizonZ + 0.08f && facing > -0.08f;
                float alpha = Mathf.Clamp01(Mathf.InverseLerp(-0.08f, 0.09f, facing));

                var pin = GetOrCreateAnomalyPin(used);
                pin.BoundId = a.id;
                anomalyPins[used] = pin;
                used++;

                if (!visible || alpha <= 0.02f)
                {
                    if (pin.Root.activeSelf) pin.Root.SetActive(false);
                    continue;
                }

                Vector2 sp = ProjectViewPoint(vp, w, h, aspect);
                if (!pin.Root.activeSelf) pin.Root.SetActive(true);
                pin.Rt.anchoredPosition = sp;
                pin.Group.alpha = alpha;
                pin.Group.blocksRaycasts = alpha > 0.35f;

                bool isSel = a.id == selectedAnomalyId;
                bool isScanning = geoscapeScanning && a.id == activeScanAnomalyId && !a.completed;
                bool isDiscovered = a.completed && !a.isTimedOpportunity;
                bool isTimed = a.isTimedOpportunity && !a.completed;

                if (isDiscovered)
                {
                    pin.Rt.sizeDelta = CleanLayout ? new Vector2(54f, 26f) : new Vector2(44f, 22f);
                    pin.Glyph.fontSize = CleanLayout ? 14f : 11.5f;
                    pin.Glyph.text = MainGameColony.AnomalyShortTag(a.AnomalyType);
                    Color resCol = a.AnomalyType switch
                    {
                        MainGameGlobeAnomalyType.SubsurfaceIceAquifer => new Color(0.32f, 0.88f, 1f, 1f),
                        MainGameGlobeAnomalyType.OreVein => new Color(1f, 0.76f, 0.30f, 1f),
                        MainGameGlobeAnomalyType.GeothermalVent => new Color(1f, 0.44f, 0.24f, 1f),
                        MainGameGlobeAnomalyType.LavaTubeCavern => new Color(0.76f, 0.56f, 1f, 1f),
                        _ => new Color(0.62f, 0.96f, 0.64f, 1f)
                    };
                    pin.Bg.color = new Color(0.05f, 0.14f, 0.20f, 0.94f);
                    pin.Ring.effectColor = isSel ? Color.white : resCol;
                    pin.Glyph.color = resCol;
                }
                else if (isTimed)
                {
                    int daysLeft = Mathf.Max(1, Mathf.CeilToInt(a.expiresDaysRemaining));
                    bool isCounter = a.isCounterMission;
                    pin.Rt.sizeDelta = CleanLayout ? new Vector2(isCounter ? 92f : 84f, 40f) : new Vector2(isCounter ? 62f : 54f, 28f);
                    pin.Glyph.fontSize = CleanLayout ? 18f : 13f;
                    pin.Glyph.text = isCounter ? $"! OP {MainGameAgeEventData.Short(daysLeft)}" : $"! {MainGameAgeEventData.Short(daysLeft)}";
                    if (isScanning)
                    {
                        pin.Bg.color = new Color(0.28f, 0.10f, 0.34f, 0.98f);
                        pin.Ring.effectColor = Color.Lerp(new Color(0.32f, 0.96f, 1f, 1f), new Color(1f, 0.38f, 0.56f, 1f), pulse);
                        pin.Glyph.color = Color.white;
                    }
                    else if (isCounter)
                    {
                        pin.Bg.color = isSel ? new Color(0.58f, 0.10f, 0.12f, 0.99f) : new Color(0.40f, 0.08f, 0.10f, 0.96f);
                        pin.Ring.effectColor = Color.Lerp(new Color(1f, 0.26f, 0.22f, 1f), new Color(1f, 0.72f, 0.20f, 1f), pulse);
                        pin.Glyph.color = new Color(1f, 0.95f, 0.85f, 1f);
                    }
                    else
                    {
                        pin.Bg.color = isSel ? new Color(0.24f, 0.18f, 0.06f, 0.98f) : new Color(0.16f, 0.12f, 0.06f, 0.95f);
                        pin.Ring.effectColor = Color.Lerp(new Color(1f, 0.78f, 0.24f, 1f), new Color(0.36f, 0.88f, 1f, 1f), pulse);
                        pin.Glyph.color = new Color(1f, 0.94f, 0.72f, 1f);
                    }
                }
                else
                {
                    float sz = isScanning ? 34f : isSel ? 33f : 28f;
                    if (CleanLayout) sz += 14f;
                    pin.Rt.sizeDelta = new Vector2(sz, sz);
                    pin.Glyph.fontSize = CleanLayout ? 28f : 20f;
                    pin.Glyph.text = "?";
                    if (isScanning)
                    {
                        pin.Bg.color = new Color(0.08f, 0.32f, 0.44f, 0.98f);
                        pin.Ring.effectColor = Color.Lerp(new Color(0.28f, 0.94f, 1f, 1f), new Color(1f, 0.92f, 0.36f, 1f), pulse);
                        pin.Glyph.color = Color.white;
                    }
                    else if (isSel)
                    {
                        pin.Bg.color = new Color(0.24f, 0.20f, 0.07f, 0.98f);
                        pin.Ring.effectColor = new Color(1f, 0.92f, 0.35f, 1f);
                        pin.Glyph.color = new Color(1f, 0.96f, 0.52f, 1f);
                    }
                    else
                    {
                        pin.Bg.color = new Color(0.08f, 0.14f, 0.24f, 0.94f);
                        pin.Ring.effectColor = Color.Lerp(new Color(0.95f, 0.72f, 0.20f, 0.92f), new Color(0.32f, 0.86f, 1f, 0.95f), pulse * 0.45f);
                        pin.Glyph.color = new Color(1f, 0.88f, 0.34f, 1f);
                    }
                }

                anomalyOverlays.Add(new AnomalyOverlayInfo
                {
                    ScreenPos = sp,
                    Alpha = alpha,
                    Progress01 = a.Progress01,
                    Selected = isSel,
                    Scanning = isScanning,
                    Timed = isTimed,
                    Discovered = isDiscovered
                });
            }

            for (int i = used; i < anomalyPins.Count; i++)
                if (anomalyPins[i].Root != null && anomalyPins[i].Root.activeSelf)
                    anomalyPins[i].Root.SetActive(false);
        }

        static float NormalizeAngle(float deg)
        {
            deg %= 360f;
            if (deg > 180f) deg -= 360f;
            if (deg < -180f) deg += 360f;
            return deg;
        }

        static TextMeshProUGUI MakeHudText(Transform parent, string text, float size, FontStyles style, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        static Button MakeMiniButton(Transform parent, string name, string text, Vector2 anchor, Vector2 pos, Vector2 size,
            Color bgCol, Action onClick, out TextMeshProUGUI lbl)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = bgCol;
            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());
            lbl = MakeHudText(go.transform, text, 11.5f, FontStyles.Bold, new Color(0.92f, 0.96f, 1f, 1f));
            lbl.alignment = TextAlignmentOptions.Center;
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 8.5f;
            lbl.fontSizeMax = 11.5f;
            lbl.textWrappingMode = TextWrappingModes.NoWrap;
            return btn;
        }

        void OnDestroy()
        {
            if (globeMat != null) Destroy(globeMat);
        }
    }

    /// <summary>
    /// Procedural UI graphic drawing curved 3D great-circle travel arcs, animated supply/orbital pulses,
    /// glowing 3D surface pin anchors, leader stems, and pulsing red alert rings over the Mars globe.
    /// </summary>
    public sealed class MarsGlobeArcGraphic : MaskableGraphic
    {
        MainGameMarsGlobe3D globe;
        MainGameColony colony;
        int selectedSector;
        Quaternion localToView = Quaternion.identity;
        float viewW = 1120f;
        float viewH = 396f;
        float aspect = 2.8f;
        float camDist = 2.42f;
        float fovTan = 0.477f;
        Vector2[] anchorPos;
        Vector2[] cardPos;
        float[] facingDots;
        int sectorCount;
        List<MainGameMarsGlobe3D.AnomalyOverlayInfo> anomalies;

        public void Bind(MainGameMarsGlobe3D owner) => globe = owner;

        public void UpdateFrame(
            MainGameColony c, int sel, Quaternion l2v,
            float w, float h, float asp, float dist, float fTan,
            Vector2[] anchors, Vector2[] cards, float[] facing, int count,
            List<MainGameMarsGlobe3D.AnomalyOverlayInfo> anomalyList = null)
        {
            colony = c;
            selectedSector = sel;
            localToView = l2v;
            viewW = w;
            viewH = h;
            aspect = asp;
            camDist = dist;
            fovTan = fTan;
            anchorPos = anchors;
            cardPos = cards;
            facingDots = facing;
            sectorCount = count;
            anomalies = anomalyList;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (globe == null || colony == null || anchorPos == null) return;

            float time = Time.unscaledTime;

            // 1. Curved 3D Great-Circle Travel Arcs between Home (0) and founded outposts + Mars Rail links
            for (int i = 1; i < colony.PlanetSectors.Count && i < MainGameMarsGlobe3D.SectorCoords.Length; i++)
            {
                var sec = colony.PlanetSectors[i];
                if (!sec.Founded) continue;

                bool isRail = HasRail(colony, 0, i);
                Color arcCol = isRail
                    ? new Color(0.28f, 0.92f, 1.0f, 0.92f)
                    : new Color(0.98f, 0.76f, 0.28f, 0.78f);
                float thickness = isRail ? 3.2f : 2.1f;
                float arcLift = isRail ? 0.14f : 0.20f;

                if (!isRail && colony.HasOverlandRouteMilestone)
                    DrawOverlandRoverCorridor(vh, 0, i, time, i * 0.27f);
                else
                    DrawGreatCircleArc(vh, 0, i, arcLift, thickness, arcCol, time, isRail ? 0.45f : 0.28f, i * 0.23f);
            }

            // 1c. Sunlit Aerogel Oasis tactical surface reticle ring when unlocked
            if (colony.HasAerogelOasisMilestone)
            {
                Vector3 aeroLocal = MainGameMarsGlobe3D.LatLonToLocal(MainGameMarsGlobe3D.AerogelOasisLatDeg, MainGameMarsGlobe3D.AerogelOasisLonDeg);
                Vector3 aeroVp = localToView * aeroLocal;
                if (!MainGameMarsGlobe3D.IsPointOccludedBySphere(aeroVp, camDist))
                {
                    Vector2 sp = globe.ProjectViewPoint(aeroVp, viewW, viewH, aspect);
                    float pulse = 1f + 0.14f * Mathf.Sin(time * 2.6f);
                    AddRing(vh, sp, 13f * pulse, 2.0f, new Color(0.58f, 0.96f, 0.98f, 0.78f), 20);
                    AddCircle(vh, sp, 3.2f, new Color(0.88f, 0.99f, 1.0f, 0.95f), 10);
                }
            }

            // 1b. Non-hub Mars Rail links between two outposts
            if (colony.RailLinks != null)
            {
                foreach (var link in colony.RailLinks)
                {
                    if (link.a == 0 || link.b == 0) continue;
                    if (link.a < 0 || link.a >= MainGameMarsGlobe3D.SectorCoords.Length) continue;
                    if (link.b < 0 || link.b >= MainGameMarsGlobe3D.SectorCoords.Length) continue;
                    DrawGreatCircleArc(vh, link.a, link.b, 0.14f, 3.2f, new Color(0.28f, 0.92f, 1.0f, 0.92f), time, 0.45f, (link.a + link.b) * 0.17f);
                }
            }

            // 2. Active Supply Convoys gliding smoothly along their 3D great-circle routes
            if (colony.ActiveConvoys != null)
            {
                for (int ci = 0; ci < colony.ActiveConvoys.Count; ci++)
                {
                    var cv = colony.ActiveConvoys[ci];
                    if (cv.FromCamp < 0 || cv.FromCamp >= MainGameMarsGlobe3D.SectorCoords.Length) continue;
                    if (cv.ToCamp < 0 || cv.ToCamp >= MainGameMarsGlobe3D.SectorCoords.Length) continue;

                    float frac = MainGameColony.ConvoyProgress(cv);
                    Vector3 a = MainGameMarsGlobe3D.LatLonToLocal(MainGameMarsGlobe3D.SectorCoords[cv.FromCamp].LatDeg, MainGameMarsGlobe3D.SectorCoords[cv.FromCamp].LonDeg);
                    Vector3 b = MainGameMarsGlobe3D.LatLonToLocal(MainGameMarsGlobe3D.SectorCoords[cv.ToCamp].LatDeg, MainGameMarsGlobe3D.SectorCoords[cv.ToCamp].LonDeg);
                    Vector3 p = Vector3.Slerp(a, b, frac).normalized * (1.0f + Mathf.Sin(frac * Mathf.PI) * 0.20f);
                    Vector3 vp = localToView * p;
                    if (!MainGameMarsGlobe3D.IsPointOccludedBySphere(vp, camDist))
                    {
                        Vector2 sp = globe.ProjectViewPoint(vp, viewW, viewH, aspect);
                        Color dotCol = new Color(1f, 0.90f, 0.32f, 1f);
                        AddCircle(vh, sp, 7.5f, new Color(dotCol.r, dotCol.g, dotCol.b, 0.35f), 14);
                        AddCircle(vh, sp, 4.2f, dotCol, 12);
                    }
                }
            }

            // 2b. HGW-424: Active Crew Deployments (great-circle trajectory arcs & real-time moving crew pins)
            if (colony.ActiveCrewDeployments != null)
            {
                for (int di = 0; di < colony.ActiveCrewDeployments.Count; di++)
                {
                    var dep = colony.ActiveCrewDeployments[di];
                    if (dep == null || !dep.IsActive) continue;
                    bool isHop = dep.VehicleKind == MainGameVehicle.Hopper;
                    Color arcCol = isHop ? new Color(0.28f, 0.94f, 1.0f, 0.92f) : new Color(1.0f, 0.84f, 0.30f, 0.92f);
                    if (!string.IsNullOrEmpty(dep.qrfTeamId)) arcCol = new Color(1.0f, 0.46f, 0.18f, 0.95f); // HGW-425: QRF emergency response
                    Vector3 pFrom = MainGameMarsGlobe3D.LatLonToLocal(dep.fromLatDeg, dep.fromLonDeg);
                    Vector3 pTo = MainGameMarsGlobe3D.LatLonToLocal(dep.toLatDeg, dep.toLonDeg);

                    // Draw great-circle arc segments
                    const int segs = 18;
                    Vector2 prevSp = default;
                    bool hasPrev = false;
                    float arcLift = isHop ? 0.16f : 0.025f;
                    for (int s = 0; s <= segs; s++)
                    {
                        float f = (float)s / segs;
                        Vector3 pt = Vector3.Slerp(pFrom, pTo, f).normalized * (1.0f + Mathf.Sin(f * Mathf.PI) * arcLift);
                        Vector3 vpt = localToView * pt;
                        if (!MainGameMarsGlobe3D.IsPointOccludedBySphere(vpt, camDist))
                        {
                            Vector2 curSp = globe.ProjectViewPoint(vpt, viewW, viewH, aspect);
                            if (hasPrev) AddSegment(vh, prevSp, curSp, isHop ? 2.6f : 2.2f, new Color(arcCol.r, arcCol.g, arcCol.b, 0.70f));
                            prevSp = curSp;
                            hasPrev = true;
                        }
                        else hasPrev = false;
                    }

                    // Draw live crew pin at exact real-time game-speed position
                    MainGameColony.GetCrewDeploymentGlobeLatLon(dep, out float cLat, out float cLon);
                    float pinLift = dep.Phase == CrewDeployPhase.OnSite ? 0.02f : Mathf.Sin(dep.PhaseProgress01 * Mathf.PI) * arcLift;
                    Vector3 pinPt = MainGameMarsGlobe3D.LatLonToLocal(cLat, cLon).normalized * (1.0f + pinLift);
                    Vector3 pinVp = localToView * pinPt;
                    if (!MainGameMarsGlobe3D.IsPointOccludedBySphere(pinVp, camDist))
                    {
                        Vector2 sp = globe.ProjectViewPoint(pinVp, viewW, viewH, aspect);
                        AddCircle(vh, sp, 11.5f, new Color(arcCol.r, arcCol.g, arcCol.b, 0.32f), 16);
                        AddCircle(vh, sp, 6.2f, arcCol, 14);
                        AddCircle(vh, sp, 2.8f, Color.white, 10);
                    }
                }
            }

            // 3. 3D Surface Pin Anchors, Leader Stems, & Pulsing Red Alert Rings for active Site Age Problems
            for (int i = 0; i < sectorCount && i < colony.PlanetSectors.Count; i++)
            {
                float f = facingDots[i];
                if (f <= -0.10f) continue;
                float alpha = Mathf.Clamp01(Mathf.InverseLerp(-0.10f, 0.08f, f));

                Vector2 anc = anchorPos[i];
                Vector2 crd = cardPos[i];
                bool founded = colony.PlanetSectors[i].Founded;
                bool problem = colony.ActiveSiteAgeProblem(i) != null;
                bool sel = i == selectedSector;

                Color pinCol = problem
                    ? new Color(1f, 0.26f, 0.24f, alpha)
                    : i == 0
                        ? new Color(1f, 0.82f, 0.30f, alpha)
                        : founded
                            ? new Color(0.36f, 0.96f, 0.56f, alpha)
                            : colony.SectorClaim(i) == MainGameSectorClaim.FrontierSurveyed
                                ? new Color(0.36f, 0.82f, 1f, alpha)
                                : new Color(0.95f, 0.70f, 0.30f, alpha);

                // Crisp XCOM 2 angled tactical leader line from exact 3D Martian anchor point to flank pin card edge
                bool clean = globe != null && globe.CleanLayout;
                if (clean)
                {
                    var pr = globe.PinRect(i);
                    Vector2 half = pr != null ? pr.sizeDelta * 0.5f : new Vector2(80f, 20f);
                    Vector2 edge = new Vector2(Mathf.Clamp(anc.x, crd.x - half.x, crd.x + half.x), Mathf.Clamp(anc.y, crd.y - half.y, crd.y + half.y));
                    if ((edge - anc).sqrMagnitude > 4f) AddSegment(vh, anc, edge, sel ? 2.6f : 1.8f, new Color(pinCol.r, pinCol.g, pinCol.b, alpha * 0.85f));
                }
                else if ((crd - anc).sqrMagnitude > 25f)
                {
                    float edgeX = crd.x + (anc.x < crd.x ? -110f : 110f);
                    Vector2 cardEdge = new Vector2(edgeX, crd.y);
                    Vector2 elbow = new Vector2(Mathf.Lerp(anc.x, cardEdge.x, 0.58f), crd.y);
                    Color lineCol = new Color(pinCol.r, pinCol.g, pinCol.b, alpha * (sel ? 0.92f : 0.74f));
                    float lw = sel ? 2.4f : 1.6f;
                    AddSegment(vh, anc, elbow, lw, lineCol);
                    AddSegment(vh, elbow, cardEdge, lw, lineCol);
                    AddCircle(vh, elbow, 2.2f, lineCol, 8);
                }

                // Pulsing alert radar rings for sites with active Age problems
                if (problem)
                {
                    float t1 = Mathf.Repeat(time * 0.95f + i * 0.2f, 1f);
                    float t2 = Mathf.Repeat(time * 0.95f + i * 0.2f + 0.5f, 1f);
                    AddRing(vh, anc, Mathf.Lerp(7f, 34f, t1), 2.4f, new Color(1f, 0.22f, 0.20f, (1f - t1) * alpha * 0.95f), 22);
                    AddRing(vh, anc, Mathf.Lerp(7f, 34f, t2), 2.0f, new Color(1f, 0.72f, 0.22f, (1f - t2) * alpha * 0.85f), 22);
                }
                else if (sel)
                {
                    float pulse = 11f + 3f * Mathf.Sin(time * 4.5f);
                    AddRing(vh, anc, pulse, 1.8f, new Color(1f, 0.88f, 0.35f, alpha * 0.85f), 18);
                }

                // HGW-398 (Brian 2026-12-28): Miniature glowing colony footprint cluster on the 3D globe
                if (founded)
                {
                    var sec = colony.PlanetSectors[i];
                    int builtNodes = i == colony.ActiveCampIndex && colony.Board != null
                        ? Mathf.Clamp(CountActiveBuildings(colony), 3, 9)
                        : Mathf.Clamp(3 + sec.CivicDistricts + (sec.BgGhgCount > 0 ? 1 : 0) + (sec.BgMaterials > 0 ? 1 : 0), 3, 8);
                    float footR = i == 0 ? 13.5f : 10.5f;
                    AddRing(vh, anc, footR + 2.5f, 1.1f, new Color(0.36f, 0.88f, 1f, alpha * 0.32f), 18);
                    for (int bn = 0; bn < builtNodes; bn++)
                    {
                        float ang = (bn / (float)builtNodes) * Mathf.PI * 2f + i * 0.6f;
                        float r = footR * (bn % 2 == 0 ? 1.0f : 0.66f);
                        Vector2 bp = anc + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                        Color nodeCol = (bn % 3) switch
                        {
                            0 => new Color(0.38f, 0.90f, 1f, alpha * 0.92f),   // power / dome
                            1 => new Color(1f, 0.82f, 0.36f, alpha * 0.92f),   // habitat / civic
                            _ => new Color(0.46f, 0.96f, 0.62f, alpha * 0.90f) // extractor / hydro
                        };
                        AddSegment(vh, anc, bp, 1.0f, new Color(nodeCol.r, nodeCol.g, nodeCol.b, alpha * 0.35f));
                        AddCircle(vh, bp, 2.3f, nodeCol, 6);
                    }
                }

                // Crisp 3D surface anchor dot
                AddCircle(vh, anc, 6.2f, new Color(pinCol.r, pinCol.g, pinCol.b, alpha * 0.35f), 12);
                AddCircle(vh, anc, 3.6f, pinCol, 12);
                AddCircle(vh, anc, 1.6f, new Color(1f, 1f, 1f, alpha * 0.95f), 8);
            }

            // 4. HGW-398: "?" Anomaly glow rings & live radial scan progress arcs
            if (anomalies != null)
            {
                for (int ai = 0; ai < anomalies.Count; ai++)
                {
                    var an = anomalies[ai];
                    if (an.Alpha <= 0.02f) continue;
                    float rk = globe != null && globe.CleanLayout ? 1.45f : 1f;
                    if (an.Scanning)
                    {
                        float tWave = Mathf.Repeat(time * 1.15f, 1f);
                        AddRing(vh, an.ScreenPos, Mathf.Lerp(18f, 44f, tWave) * rk, 2.2f,
                            new Color(0.26f, 0.92f, 1f, (1f - tWave) * an.Alpha * 0.90f), 26);
                        AddRing(vh, an.ScreenPos, 23f * rk, 3.2f, new Color(0.08f, 0.16f, 0.25f, an.Alpha * 0.78f), 28);
                        AddArc(vh, an.ScreenPos, 23f * rk, 3.8f, an.Progress01,
                            new Color(0.32f, 0.96f, 0.68f, an.Alpha), 32);
                    }
                    else if (an.Selected)
                    {
                        float p = (21f + 3f * Mathf.Sin(time * 4.5f)) * rk;
                        AddRing(vh, an.ScreenPos, p, 2.2f, new Color(1f, 0.88f, 0.32f, an.Alpha * 0.92f), 22);
                        if (an.Progress01 > 0.01f)
                            AddArc(vh, an.ScreenPos, 21f * rk, 3.0f, an.Progress01, new Color(0.32f, 0.96f, 0.68f, an.Alpha), 24);
                    }
                    else if (an.Timed)
                    {
                        float tWave = Mathf.Repeat(time * 0.9f + ai * 0.35f, 1f);
                        AddRing(vh, an.ScreenPos, Mathf.Lerp(19f, 36f, tWave) * rk, 1.8f,
                            new Color(1f, 0.38f, 0.32f, (1f - tWave) * an.Alpha * 0.82f), 20);
                    }
                    else if (!an.Discovered)
                    {
                        float p = (18f + 2f * Mathf.Sin(time * 3.0f + ai * 0.9f)) * rk;
                        AddRing(vh, an.ScreenPos, p, 1.4f, new Color(1f, 0.80f, 0.26f, an.Alpha * 0.45f), 18);
                    }
                }
            }
        }

        static void AddArc(VertexHelper vh, Vector2 center, float radius, float thickness, float progress01, Color col, int totalSegs)
        {
            float p = Mathf.Clamp01(progress01);
            if (p <= 0.005f) return;
            int steps = Mathf.Max(2, Mathf.CeilToInt(totalSegs * p));
            float startAng = Mathf.PI * 0.5f;
            float sweep = Mathf.PI * 2f * p;
            Vector2 prev = center + new Vector2(Mathf.Cos(startAng), Mathf.Sin(startAng)) * radius;
            for (int i = 1; i <= steps; i++)
            {
                float a = startAng - sweep * (i / (float)steps);
                Vector2 next = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                AddSegment(vh, prev, next, thickness, col);
                prev = next;
            }
        }

        void DrawGreatCircleArc(VertexHelper vh, int fromIdx, int toIdx, float lift, float thickness, Color baseCol, float time, float speed, float phase)
        {
            Vector3 a = MainGameMarsGlobe3D.LatLonToLocal(MainGameMarsGlobe3D.SectorCoords[fromIdx].LatDeg, MainGameMarsGlobe3D.SectorCoords[fromIdx].LonDeg);
            Vector3 b = MainGameMarsGlobe3D.LatLonToLocal(MainGameMarsGlobe3D.SectorCoords[toIdx].LatDeg, MainGameMarsGlobe3D.SectorCoords[toIdx].LonDeg);

            const int steps = 28;
            Vector2 prevScreen = Vector2.zero;
            bool prevVis = false;
            float pulseT = Mathf.Repeat(time * speed + phase, 1f);

            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps;
                float alt = 1.0f + Mathf.Sin(t * Mathf.PI) * lift;
                Vector3 localP = Vector3.Slerp(a, b, t).normalized * alt;
                Vector3 vp = localToView * localP;
                bool vis = !MainGameMarsGlobe3D.IsPointOccludedBySphere(vp, camDist);
                Vector2 sp = globe.ProjectViewPoint(vp, viewW, viewH, aspect);

                // HGW-423: keep static route arcs subtle with no decorative unscaled-time rocket pulse.
                if (s > 0 && vis && prevVis)
                {
                    Color segCol = new Color(baseCol.r, baseCol.g, baseCol.b, baseCol.a * 0.55f);
                    AddSegment(vh, prevScreen, sp, thickness * 0.85f, segCol);
                }

                prevScreen = sp;
                prevVis = vis;
            }
        }

        /// <summary>
        /// Age I Overland Supply Route: draws a surface-hugging dashed logistics corridor between two founded sites
        /// with animated outbound and return pressurized rover convoy blips.
        /// </summary>
        void DrawOverlandRoverCorridor(VertexHelper vh, int fromIdx, int toIdx, float time, float phase)
        {
            Vector3 a = MainGameMarsGlobe3D.LatLonToLocal(MainGameMarsGlobe3D.SectorCoords[fromIdx].LatDeg, MainGameMarsGlobe3D.SectorCoords[fromIdx].LonDeg);
            Vector3 b = MainGameMarsGlobe3D.LatLonToLocal(MainGameMarsGlobe3D.SectorCoords[toIdx].LatDeg, MainGameMarsGlobe3D.SectorCoords[toIdx].LonDeg);

            const int steps = 36;
            const float surfaceLift = 0.016f;
            Vector2 prevScreen = Vector2.zero;
            bool prevVis = false;
            Color trackCol = new Color(1.0f, 0.80f, 0.30f, 0.82f);

            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps;
                float alt = 1.0f + Mathf.Sin(t * Mathf.PI) * surfaceLift;
                Vector3 vp = localToView * (Vector3.Slerp(a, b, t).normalized * alt);
                bool vis = !MainGameMarsGlobe3D.IsPointOccludedBySphere(vp, camDist);
                Vector2 sp = globe.ProjectViewPoint(vp, viewW, viewH, aspect);

                if (s > 0 && vis && prevVis && (s % 3 != 0))
                    AddSegment(vh, prevScreen, sp, 2.6f, trackCol);

                prevScreen = sp;
                prevVis = vis;
            }

            // HGW-423: decorative unscaled-time rover blips removed; real active convoys are drawn via ConvoyProgress.
        }

        void DrawRoverBlip(VertexHelper vh, Vector3 a, Vector3 b, float t, float lift, Color coreCol)
        {
            float alt = 1.0f + Mathf.Sin(t * Mathf.PI) * lift;
            Vector3 vp = localToView * (Vector3.Slerp(a, b, t).normalized * alt);
            if (MainGameMarsGlobe3D.IsPointOccludedBySphere(vp, camDist)) return;
            Vector2 hp = globe.ProjectViewPoint(vp, viewW, viewH, aspect);
            AddCircle(vh, hp, 7.6f, new Color(coreCol.r, coreCol.g, coreCol.b, 0.32f), 12);
            AddRing(vh, hp, 6.2f, 1.5f, new Color(coreCol.r, coreCol.g, coreCol.b, 0.78f), 12);
            AddCircle(vh, hp, 3.4f, new Color(1f, 0.99f, 0.92f, 1f), 10);
        }

        static int CountActiveBuildings(MainGameColony c)
        {
            if (c?.Board?.Tiles == null) return 3;
            int n = 0;
            for (int k = 0; k < c.Board.Tiles.Count; k++)
                if (c.Board.At(k).Building != MainGameBuildingId.None) n++;
            return n;
        }

        static bool HasRail(MainGameColony c, int a, int b)
        {
            if (c == null || c.RailLinks == null) return false;
            foreach (var link in c.RailLinks)
                if ((link.a == a && link.b == b) || (link.a == b && link.b == a)) return true;
            return false;
        }

        static void AddSegment(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color col)
        {
            Vector2 dir = b - a;
            float len = dir.magnitude;
            if (len < 0.01f) return;
            Vector2 n = new Vector2(-dir.y, dir.x) * (thickness * 0.5f / len);
            int idx = vh.currentVertCount;
            vh.AddVert(a - n, col, Vector2.zero);
            vh.AddVert(a + n, col, Vector2.zero);
            vh.AddVert(b + n, col, Vector2.zero);
            vh.AddVert(b - n, col, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }

        static void AddCircle(VertexHelper vh, Vector2 center, float radius, Color col, int segs)
        {
            int cIdx = vh.currentVertCount;
            vh.AddVert(center, col, Vector2.zero);
            for (int i = 0; i <= segs; i++)
            {
                float ang = (i / (float)segs) * Mathf.PI * 2f;
                vh.AddVert(center + new Vector2(Mathf.Cos(ang) * radius, Mathf.Sin(ang) * radius), col, Vector2.zero);
            }
            for (int i = 0; i < segs; i++)
                vh.AddTriangle(cIdx, cIdx + 1 + i, cIdx + 2 + i);
        }

        static void AddRing(VertexHelper vh, Vector2 center, float radius, float thickness, Color col, int segs)
        {
            float rIn = Mathf.Max(0.5f, radius - thickness * 0.5f);
            float rOut = radius + thickness * 0.5f;
            int baseIdx = vh.currentVertCount;
            for (int i = 0; i <= segs; i++)
            {
                float ang = (i / (float)segs) * Mathf.PI * 2f;
                Vector2 u = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                vh.AddVert(center + u * rIn, col, Vector2.zero);
                vh.AddVert(center + u * rOut, col, Vector2.zero);
            }
            for (int i = 0; i < segs; i++)
            {
                int k = baseIdx + i * 2;
                vh.AddTriangle(k, k + 1, k + 3);
                vh.AddTriangle(k, k + 3, k + 2);
            }
        }
    }
}
