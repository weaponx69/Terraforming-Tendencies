using System.Collections.Generic;
using GameDevTV.RTS.Units;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-410: visual for the Graphene disk loft (MainGamePlanetProject.NanorodLoft).
    /// The model is a headless-Blender kitbash of the ice-drill lattice derrick, made taller, with a central
    /// aerosol loft chimney, flared dispersion nozzles, amber top beacons, and the ground plant
    /// (CO2 intake skids, electrolysis tank, O2 vent manifold) on a bolted regolith-concrete pad.
    /// Shows in the Colony view at the home colony and as a miniature tower on the Globe once the loft is built.
    /// Visual only: no gameplay, cost or balance effect.
    /// </summary>
    public sealed class MainGameGrapheneLoftVisual : MonoBehaviour
    {
        const string ModelResource = "Models/GrapheneDiskLoft/GrapheneDiskLoft";
        const string ColonyRootName = "Graphene Disk Loft";
        const int PreviewLayer = 31;
        const float FootprintRadius = 6.6f;

        static MainGameGrapheneLoftVisual instance;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");

        GameObject colonyRoot;
        Transform colonyAnchorPost;
        Material amberMat;
        Light beaconLight;
        ParticleSystem plume;
        float nextCheck;
        float nextPlaceTry;

        // Globe marker
        GameObject globeStage;
        GameObject globeModel;
        Camera globeCam;
        RenderTexture globeRt;
        RectTransform globeMarker;
        RawImage globeImage;
        TextMeshProUGUI globeLabel;
        readonly List<Camera> maskedCameras = new List<Camera>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("MainGameGrapheneLoftVisual");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameGrapheneLoftVisual>();
        }

        /// <summary>True once at least one Graphene disk loft is built.</summary>
        public static bool LoftBuilt
        {
            get
            {
                var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
                return c != null && c.Built(MainGamePlanetProject.NanorodLoft) > 0;
            }
        }

        public static GameObject ColonyInstance => instance != null ? instance.colonyRoot : null;

        void LateUpdate()
        {
            TickColony();
            TickGlobe();
            TickBeacons();
        }

        // ───────────────────────────── Colony view ─────────────────────────────

        void TickColony()
        {
            bool want = MainGameController.IsActive && LoftBuilt && !MainGameOutpostHub.IsOutpost;
            if (!want)
            {
                if (colonyRoot != null) Destroy(colonyRoot);
                colonyRoot = null;
                colonyAnchorPost = null;
                return;
            }
            var cp = StarshipCommandPostMesh.FindCommandPost();
            if (colonyRoot != null && colonyAnchorPost == cp) return;
            if (colonyRoot != null) { Destroy(colonyRoot); colonyRoot = null; }
            if (cp == null) return;
            if (Time.unscaledTime < nextPlaceTry) return;
            nextPlaceTry = Time.unscaledTime + 1f;
            colonyRoot = SpawnColony(cp);
            colonyAnchorPost = cp;
        }

        GameObject SpawnColony(Transform cp)
        {
            var prefab = Resources.Load<GameObject>(ModelResource);
            if (prefab == null) { Debug.LogWarning("[GrapheneLoft] model missing: " + ModelResource); return null; }
            Vector3 spot = FindClearSpot(cp.position);
            var root = new GameObject(ColonyRootName);
            var model = Instantiate(prefab, root.transform);
            model.name = "Graphene Disk Loft Model";
            model.transform.localPosition = Vector3.zero;
            // Face the front (intakes, steps) toward the command post.
            Vector3 toCp = cp.position - spot; toCp.y = 0f;
            if (toCp.sqrMagnitude > 0.01f) model.transform.rotation = Quaternion.LookRotation(toCp.normalized, Vector3.up) * model.transform.rotation;
            root.transform.position = spot;
            TuneMaterials(root);
            AddPlume(root, model.transform);
            foreach (var col in root.GetComponentsInChildren<Collider>()) col.enabled = false;
            return root;
        }

        Vector3 FindClearSpot(Vector3 home)
        {
            var blockers = new List<Bounds>();
            foreach (var bb in FindObjectsByType<BaseBuilding>(FindObjectsInactive.Exclude))
            {
                if (bb == null) continue;
                bool any = false;
                var b = new Bounds(bb.transform.position, Vector3.zero);
                foreach (var r in bb.GetComponentsInChildren<Renderer>())
                {
                    if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
                    if (r.name.StartsWith("BermRock")) continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                if (!any) b = new Bounds(bb.transform.position, new Vector3(3f, 3f, 3f));
                blockers.Add(b);
            }
            // Starship hull / command post and its landing pad.
            var cpT = StarshipCommandPostMesh.FindCommandPost();
            if (cpT != null)
            {
                bool any = false;
                var b = new Bounds(cpT.position, Vector3.zero);
                foreach (var r in cpT.GetComponentsInChildren<Renderer>())
                {
                    if (r == null || r is ParticleSystemRenderer || r.name == "Vision") continue;
                    if (r.bounds.size.x > 120f || r.bounds.size.z > 120f) continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                if (any) { b.Expand(new Vector3(6f, 0f, 6f)); blockers.Add(b); }
            }
            // Power cable ground lines and camp paths.
            foreach (var r in FindObjectsByType<LineRenderer>(FindObjectsInactive.Exclude))
                if (r != null && r.enabled) blockers.Add(r.bounds);
            Vector3 best = home + new Vector3(18f, 0f, 0f);
            float bestScore = float.MaxValue;
            for (float radius = 16f; radius <= 70f; radius += 2.5f)
            {
                for (int k = 0; k < 36; k++)
                {
                    float a = k * Mathf.PI * 2f / 36f + radius * 0.13f;
                    Vector3 p = home + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                    if (!IsClear(p, blockers, out float slope)) continue;
                    float score = radius + slope * 30f;
                    if (score < bestScore) { bestScore = score; best = p; }
                }
                if (bestScore < float.MaxValue && radius >= 24f) break;
            }
            best.y = GroundAt(best) - 0.04f;
            return best;
        }

        static float GroundAt(Vector3 p) => GameDevTV.RTS.Player.ColonyTileGrid.SampleTerrainY(p);

        bool IsClear(Vector3 p, List<Bounds> blockers, out float slope)
        {
            slope = 0f;
            if (StarshipCommandPostMesh.LandingPadHeightAt(p, out _)) return false;
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < 9; i++)
            {
                Vector3 q = p;
                if (i > 0)
                {
                    float a = (i - 1) * Mathf.PI / 4f;
                    q += new Vector3(Mathf.Cos(a) * FootprintRadius, 0f, Mathf.Sin(a) * FootprintRadius);
                }
                if (StarshipCommandPostMesh.LandingPadHeightAt(q, out _)) return false;
                float y = GroundAt(q);
                minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
            slope = maxY - minY;
            if (slope > 1.2f) return false;
            var foot = new Bounds(new Vector3(p.x, (minY + maxY) * 0.5f + 6f, p.z), new Vector3(FootprintRadius * 2f + 2f, 30f, FootprintRadius * 2f + 2f));
            foreach (var b in blockers)
                if (b.Intersects(foot)) return false;
            return true;
        }

        void TuneMaterials(GameObject root)
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    var m = new Material(src) { name = src.name };
                    string n = src.name;
                    float metal = 0.45f, smooth = 0.45f;
                    Color baseCol = m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : Color.gray;
                    if (n.Contains("Steel") && !n.Contains("Chimney")) { metal = 0.40f; smooth = 0.50f; baseCol = new Color(0.74f, 0.77f, 0.80f); }
                    else if (n.Contains("ChimneySteel")) { metal = 0.35f; smooth = 0.38f; baseCol = new Color(0.50f, 0.52f, 0.55f); }
                    else if (n.Contains("Gunmetal")) { metal = 0.45f; smooth = 0.42f; baseCol = new Color(0.36f, 0.38f, 0.41f); }
                    else if (n.Contains("Chrome")) { metal = 0.92f; smooth = 0.78f; baseCol = new Color(0.84f, 0.87f, 0.90f); }
                    else if (n.Contains("Copper")) { metal = 0.88f; smooth = 0.64f; baseCol = new Color(0.80f, 0.54f, 0.19f); }
                    else if (n.Contains("DarkMatte")) { metal = 0.18f; smooth = 0.22f; baseCol = new Color(0.10f, 0.11f, 0.13f); }
                    else if (n.Contains("Navy")) { metal = 0.30f; smooth = 0.48f; baseCol = new Color(0.078f, 0.145f, 0.290f); }
                    else if (n.Contains("HazardOrange")) { metal = 0.22f; smooth = 0.42f; baseCol = new Color(0.902f, 0.408f, 0.157f); }
                    else if (n.Contains("ThermalWhite")) { metal = 0.08f; smooth = 0.44f; baseCol = new Color(0.87f, 0.85f, 0.82f); }
                    else if (n.Contains("RegolithConcrete")) { metal = 0.02f; smooth = 0.15f; baseCol = new Color(0.50f, 0.43f, 0.37f); }
                    else if (n.Contains("AmberBeacon")) { metal = 0.10f; smooth = 0.70f; baseCol = new Color(0.95f, 0.55f, 0.15f); }
                    if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, baseCol);
                    if (m.HasProperty(MetallicId)) m.SetFloat(MetallicId, metal);
                    if (m.HasProperty(SmoothnessId)) m.SetFloat(SmoothnessId, smooth);
                    if (n.Contains("AmberBeacon"))
                    {
                        m.EnableKeyword("_EMISSION");
                        if (m.HasProperty(EmissiveId)) m.SetColor(EmissiveId, new Color(1f, 0.48f, 0.10f) * 6f);
                        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                        if (amberMat == null || r.transform.IsChildOf(colonyRoot != null ? colonyRoot.transform : r.transform)) amberMat = m;
                    }
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
        }

        void AddPlume(GameObject root, Transform model)
        {
            var nozzle = FindDeep(model, "LoftNozzleTop");
            var plumeGo = new GameObject("Graphene Aerosol Plume");
            plumeGo.transform.SetParent(root.transform, false);
            if (nozzle != null) plumeGo.transform.position = nozzle.position + Vector3.up * 0.1f;
            else plumeGo.transform.localPosition = new Vector3(0f, 12f, 0f);
            plumeGo.transform.rotation = Quaternion.LookRotation(Vector3.up);

            plume = plumeGo.AddComponent<ParticleSystem>();
            plume.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = plume.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.1f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.62f, 0.64f, 0.68f, 1f);
            main.maxParticles = 80;
            var emission = plume.emission;
            emission.rateOverTime = 7f;
            var shape = plume.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9f;
            shape.radius = 0.55f;
            var col = plume.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.55f, 0.57f, 0.61f), 0f), new GradientColorKey(new Color(0.66f, 0.67f, 0.70f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.32f, 0.12f), new GradientAlphaKey(0.16f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);
            var size = plume.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 3.2f));
            var vel = plume.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.35f);
            vel.z = new ParticleSystem.MinMaxCurve(0.12f);
            vel.y = new ParticleSystem.MinMaxCurve(0f);
            var noise = plume.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 0.35f;
            var psr = plumeGo.GetComponent<ParticleSystemRenderer>();
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.sharedMaterial = PlumeMaterial();
            plume.Play();

            // Soft amber glow from the top beacons.
            var lightGo = new GameObject("Graphene Loft Beacon Glow");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.position = (nozzle != null ? nozzle.position : root.transform.position + Vector3.up * 11f) + Vector3.down * 0.6f;
            beaconLight = lightGo.AddComponent<Light>();
            beaconLight.type = LightType.Point;
            beaconLight.color = new Color(1f, 0.55f, 0.15f);
            beaconLight.range = 7f;
            beaconLight.intensity = 400f;
            beaconLight.shadows = LightShadows.None;
            var hd = lightGo.AddComponent<HDAdditionalLightData>();
            hd.EnableShadows(false);
        }

        static Material plumeMat;
        static Texture2D plumeTex;
        static Material PlumeMaterial()
        {
            if (plumeMat != null) return plumeMat;
            const int n = 64;
            plumeTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "GraphenePlumePuff", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[n * n];
            float h = (n - 1) * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x - h) / h, dy = (y - h) / h;
                    float rr = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - rr), 1.6f);
                    float lump = Mathf.PerlinNoise(x * 0.12f + 2.3f, y * 0.12f + 9.1f);
                    a *= Mathf.Lerp(1f, Mathf.SmoothStep(0.2f, 0.8f, lump) * 1.3f, 0.45f);
                    px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            plumeTex.SetPixels32(px);
            plumeTex.Apply(false, true);
            var sh = Shader.Find("HDRP/Unlit");
            var m = new Material(sh) { name = "GraphenePlumeMat", hideFlags = HideFlags.HideAndDontSave };
            if (m.HasProperty("_SurfaceType")) m.SetFloat("_SurfaceType", 1f);
            if (m.HasProperty("_BlendMode")) m.SetFloat("_BlendMode", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            if (m.HasProperty("_UnlitColorMap")) m.SetTexture("_UnlitColorMap", plumeTex);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", Color.white);
            plumeMat = m;
            return m;
        }

        void TickBeacons()
        {
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 2.4f);
            if (beaconLight != null) beaconLight.intensity = 150f + 500f * pulse;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var f = FindDeep(t.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }

        // ───────────────────────────── Globe view ─────────────────────────────

        void TickGlobe()
        {
            bool want = MainGameController.IsActive && LoftBuilt && UI.MainGamePlanetMapUI.IsShowing;
            var surface = want ? GameObject.Find("MarsGlobe3D_Surface") : null;
            if (!want || surface == null)
            {
                if (globeMarker != null && globeMarker.gameObject.activeSelf) globeMarker.gameObject.SetActive(false);
                return;
            }
            var globe = surface.GetComponentInParent<UI.MainGameMarsGlobe3D>();
            var viewport = surface.transform.parent as RectTransform;
            if (globe == null || viewport == null) return;
            EnsureGlobeMarker(viewport);
            
            if (globeMarker == null) return;

            // Site: just off the home Landing Basin pin, on open northern plain.
            Vector3 local = UI.MainGameMarsGlobe3D.LatLonToLocal(30f, -14f);
            Quaternion localToView = Quaternion.Euler(-globe.PitchDeg, 0f, 0f) * Quaternion.Euler(0f, globe.YawDeg, 0f);
            Vector3 vp = localToView * local;
            Rect rect = viewport.rect;
            float w = Mathf.Max(1f, rect.width), h = Mathf.Max(1f, rect.height);
            float aspect = w / h;
            Vector3 lifted = localToView * (local * 1.10f);
            Vector2 basePos = globe.ProjectViewPoint(vp, w, h, aspect);
            Vector2 topPos = globe.ProjectViewPoint(lifted, w, h, aspect);
            bool occluded = UI.MainGameMarsGlobe3D.IsPointOccludedBySphere(vp, globe.CamDist) || vp.z > 0.25f;
            float facing = -vp.normalized.z; // 1 = facing camera
            if (occluded || facing < -0.05f)
            {
                if (globeMarker.gameObject.activeSelf) globeMarker.gameObject.SetActive(false);
                return;
            }
            if (!globeMarker.gameObject.activeSelf) globeMarker.gameObject.SetActive(true);
            globeMarker.SetAsLastSibling();

            float pxHeight = Mathf.Max(64f, (topPos - basePos).magnitude * 2.6f);
            pxHeight = Mathf.Min(pxHeight, 150f);
            globeMarker.anchoredPosition = basePos;
            globeMarker.sizeDelta = new Vector2(pxHeight, pxHeight);
            Vector2 up = topPos - basePos;
            float ang = up.sqrMagnitude > 0.01f ? Mathf.Atan2(up.y, up.x) * Mathf.Rad2Deg - 90f : 0f;
            globeMarker.localRotation = Quaternion.Euler(0f, 0f, ang);
            globeImage.color = new Color(1f, 1f, 1f, Mathf.Clamp01(facing * 3f + 0.15f));

            if (globeLabel != null) globeLabel.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -ang);
        }

        void EnsureGlobeMarker(RectTransform viewport)
        {
            if (globeMarker != null && globeMarker.parent == viewport) return;
            if (globeMarker != null) Destroy(globeMarker.gameObject);
            var go = new GameObject("Graphene Disk Loft Globe Marker", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            go.transform.SetParent(viewport, false);
            globeMarker = go.GetComponent<RectTransform>();
            globeMarker.anchorMin = globeMarker.anchorMax = new Vector2(0.5f, 0.5f);
            globeMarker.pivot = new Vector2(0.5f, 0.06f);
            globeImage = go.GetComponent<RawImage>();
            globeImage.raycastTarget = false;
            var sprite = Resources.Load<Texture2D>("Models/GrapheneDiskLoft/GrapheneDiskLoftGlobe");
            if (sprite != null) globeImage.texture = sprite;
            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            globeLabel = labelGo.AddComponent<TextMeshProUGUI>();
            globeLabel.text = "Graphene disk loft";
            globeLabel.fontSize = 13f;
            globeLabel.alignment = TextAlignmentOptions.Center;
            globeLabel.color = new Color(0.92f, 0.95f, 1f, 0.95f);
            globeLabel.raycastTarget = false;
            globeLabel.enableWordWrapping = false;
            var lrt = globeLabel.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0f);
            lrt.pivot = new Vector2(0.5f, 1f);
            lrt.anchoredPosition = new Vector2(0f, -2f);
            lrt.sizeDelta = new Vector2(150f, 18f);
        }

        void EnsureGlobeStage()
        {
            if (globeStage != null) return;
            var prefab = Resources.Load<GameObject>(ModelResource);
            if (prefab == null) return;
            globeStage = new GameObject("GrapheneLoftGlobeStage");
            DontDestroyOnLoad(globeStage);
            globeStage.transform.position = new Vector3(0f, -4000f, 0f);
            globeModel = Instantiate(prefab, globeStage.transform);
            globeModel.transform.localPosition = Vector3.zero;
            TuneMaterials(globeModel);
            SetLayer(globeStage, PreviewLayer);

            globeRt = new RenderTexture(384, 384, 24, RenderTextureFormat.ARGB32) { name = "GrapheneLoftGlobeRT", antiAliasing = 4 };
            globeRt.Create();
            var camGo = new GameObject("GrapheneLoftGlobeCamera");
            camGo.transform.SetParent(globeStage.transform, false);
            globeCam = camGo.AddComponent<Camera>();
            var hd = camGo.AddComponent<HDAdditionalCameraData>();
            hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            hd.backgroundColorHDR = new Color(0f, 0f, 0f, 0f);
            hd.volumeLayerMask = 0;
            globeCam.clearFlags = CameraClearFlags.SolidColor;
            globeCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            globeCam.orthographic = true;
            globeCam.orthographicSize = 7.4f;
            globeCam.nearClipPlane = 0.3f;
            globeCam.farClipPlane = 120f;
            globeCam.cullingMask = 1 << PreviewLayer;
            globeCam.targetTexture = globeRt;
            globeCam.allowHDR = true;

            var keyGo = new GameObject("GrapheneLoftGlobeKeyLight");
            keyGo.transform.SetParent(globeStage.transform, false);
            var key = keyGo.AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 60000f;
            key.color = new Color(1f, 0.93f, 0.84f);
            key.cullingMask = 1 << PreviewLayer;
            keyGo.transform.rotation = Quaternion.Euler(42f, -30f, 0f);
            keyGo.AddComponent<HDAdditionalLightData>();
            SetLayer(globeStage, PreviewLayer);
            if (globeImage != null) { }
        }

        static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayer(t.gameObject, layer);
        }

        void OnDestroy()
        {
            if (colonyRoot != null) Destroy(colonyRoot);
            if (globeStage != null) Destroy(globeStage);
            if (globeMarker != null) Destroy(globeMarker.gameObject);
            if (globeRt != null) globeRt.Release();
            if (instance == this) instance = null;
        }
    }
}

