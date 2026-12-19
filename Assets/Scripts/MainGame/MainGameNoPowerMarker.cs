using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using TMPro;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Brian t287u / t288u: a pulsing "NO POWER" marker floating over a finished Atmosphere Processor that has no
    /// storm-proof power, using the same rule as the story check (<see cref="MainGameColony.PowerBesideOxygen"/>:
    /// a power source within 2 hexes, or a generator reached through finished buildings and cables). UI only.
    /// The old floating "LOW POWER" tag (UnpoweredIndicator) was retired in t705u; this brings the warning back for
    /// the processor only. The pulse runs on unscaled (real) time, so it keeps going while paused or at high speed.
    /// </summary>
    public sealed class MainGameNoPowerMarker : MonoBehaviour
    {
        public const string MarkerText = "NO POWER";
        public const float PulseHz = 1.25f;
        const float CheckSeconds = 0.25f;
        const float HeightAboveRoof = 2.2f;
        /// <summary>v2 2026-12-16: the reason line was hidden behind the Starship hull and the bottom hint bar. The marker is
        /// now drawn on top of buildings, lifted above the roof, and kept above the bottom HUD panels on screen.</summary>
        const float ExtraLift = 3.0f;
        const float BottomHudScreenFraction = 0.36f; // card dock + hint bar take roughly the bottom third
        static Material overlayMaterial;
        const float CanvasScale = 0.062f;
        // HGW-180 (Brian t804u): the badge keeps a fixed on-screen width at every zoom (it used to fill half the screen).
        const float MarkerScreenWidthPx = 190f; // at 1080p
        const float MarkerRectWidth = 300f;

        static readonly Color TextColor = new(1f, 0.86f, 0.2f, 1f);
        static readonly Color PlateColor = new(0.16f, 0.03f, 0.02f, 1f);
        // Brian t478u: while a crew is on the line the marker turns into a CONNECTING POWER sign with the live crew status.
        public const string ConnectingText = "CONNECTING POWER";
        static readonly Color ConnectingTextColor = new(1f, 0.9f, 0.25f, 1f);
        static readonly Color ConnectingPlateColor = new(0.04f, 0.1f, 0.24f, 1f);
        // t771u: NOT CONNECTED over an unhooked generator, in a calmer amber.
        static readonly Color LooseTextColor = new(1f, 0.72f, 0.3f, 1f);
        static readonly Color LoosePlateColor = new(0.14f, 0.07f, 0.01f, 1f);
        /// <summary>True while a marker component is running (the old small cable label stands down).</summary>
        public static bool Running { get; private set; }

        /// <summary>Marker text for a building a cable crew is connecting: the headline plus the live status line.</summary>
        public static string ConnectingLabel(MainGameColony colony) =>
            ConnectingText + "\n<size=60%>" + (colony != null ? colony.CableStatusText() : "") + "</size>";

        readonly Dictionary<int, Marker> markers = new();
        readonly List<int> remove = new();
        float nextCheck;

        sealed class Marker
        {
            public GameObject Root;
            public TextMeshProUGUI Text;
            public UnityEngine.UI.Image Plate;
            public bool Connecting;
            public bool LooseGen;
        }

        /// <summary>t771u: a finished generator whose grid has neither the Starship nor any building that uses power.</summary>
        public static bool GeneratorLoose(MainGameColony colony, int tile) =>
            colony != null && colony.GeneratorNotConnected(tile);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return; // web fast boot: the Boot title scene runs no game helpers (replayed when MainGame loads)
            if (Object.FindAnyObjectByType<MainGameNoPowerMarker>() != null) return;
            var go = new GameObject("MainGameNoPowerMarker");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameNoPowerMarker>();
        }

        /// <summary>True when a finished Atmosphere Processor stands on <paramref name="tile"/> with no storm-proof power.</summary>
        public static bool ShowsFor(MainGameColony colony, int tile)
        {
            if (colony == null || tile < 0 || tile >= colony.Board.Tiles.Count) return false;
            var t = colony.Board.At(tile);
            // kW grid: any finished building that needs power and is not running (not hooked up, overloaded, or dark).
            if (t.Building == MainGameBuildingId.None || t.Broken || !MainGameData.Get(t.Building).NeedsPower) return false;
            foreach (var s in colony.Board.Sites)
                if (s.Tile == tile) return false; // still under construction
            return !colony.IsPowered(tile);
        }

        /// <summary>Brian t725u: "NO POWER" plus the reason (SHIP BATTERY EMPTY, NOT CABLED, OVERLOADED, STORM: SHIP OFFLINE).</summary>
        public static string MarkerLabel(MainGameColony colony, int tile)
        {
            string why = colony != null ? colony.NoPowerShortReason(tile) : "";
            // HGW-173 (Brian t787u/t789u): name the building this marker is over, so "NO POWER / OVERLOADED" says which building.
            string name = BuildingNameFor(colony, tile);
            string label = string.IsNullOrEmpty(name) ? MarkerText : MarkerText + "\n<size=56%>" + name + "</size>";
            return string.IsNullOrEmpty(why) ? label : label + "\n<size=56%>" + why + "</size>";
        }

        /// <summary>HGW-173: display name of the finished building on the tile (the Starship for the Command Post), upper case.</summary>
        public static string BuildingNameFor(MainGameColony colony, int tile)
        {
            if (colony == null || tile < 0 || tile >= colony.Board.Tiles.Count) return "";
            var id = colony.Board.At(tile).Building;
            if (id == MainGameBuildingId.None) return "";
            string n = id == MainGameBuildingId.CommandPost ? MainGameOutpostHub.HubName : MainGameData.Get(id).DisplayName;
            return string.IsNullOrEmpty(n) ? "" : n.ToUpperInvariant();
        }

        /// <summary>0..1 pulse phase from real time (unscaled), PulseHz cycles per second.</summary>
        public static float PulseWave(float unscaledTime) =>
            0.5f + 0.5f * Mathf.Sin(unscaledTime * PulseHz * 2f * Mathf.PI);

        void OnDisable() => Running = false;

        void Update()
        {
            Running = true;
            if (!MainGameController.IsActive || MainGameController.Instance == null || MainGameController.Instance.Colony == null
                || MainGameSpectate.IsInsideEnclosedInterior)
            {
                HideAll();
                nextCheck = 0f;
                return;
            }
            if (Time.unscaledTime >= nextCheck)
            {
                nextCheck = Time.unscaledTime + CheckSeconds;
                Refresh();
            }
            Animate();
        }

        void Refresh()
        {
            var ctrl = MainGameController.Instance;
            var colony = ctrl.Colony;
            var want = new HashSet<int>();
            foreach (var t in colony.Board.Tiles)
            {
                bool connecting = colony.CableJobActive && colony.CableJobTarget == t.Index;
                bool looseGen = !connecting && GeneratorLoose(colony, t.Index); // t771u
                if (!connecting && !looseGen && !ShowsFor(colony, t.Index)) continue;
                if (!ctrl.TryGetCell(t.Index, out Vector2Int cell)) continue;
                want.Add(t.Index);
                if (!markers.TryGetValue(t.Index, out var m) || m.Root == null)
                {
                    m = Create();
                    markers[t.Index] = m;
                }
                if (m.LooseGen != looseGen)
                {
                    m.LooseGen = looseGen;
                    m.Root.name = looseGen ? "NotConnectedMarker" : "NoPowerMarker";
                }
                if (m.Connecting != connecting || m.LooseGen != looseGen)
                {
                    m.Connecting = connecting;
                    m.Root.GetComponent<RectTransform>().sizeDelta = connecting ? new Vector2(500f, 70f) : looseGen ? new Vector2(300f, 62f) : new Vector2(300f, 86f); // t771u, HGW-173 (name line)
                    if (!connecting) m.Text.text = MarkerLabel(colony, t.Index);
                }
                if (connecting) m.Text.text = ConnectingLabel(colony);
                else if (looseGen) m.Text.text = "NOT CONNECTED\n<size=58%>right-click: Connect to Ship Grid</size>";
                else m.Text.text = MarkerLabel(colony, t.Index);
                Vector3 p = ColonyTileGrid.CellToWorldOnGround(cell);
                p.y = RoofY(cell, p.y) + HeightAboveRoof + ExtraLift;
                m.Root.transform.position = p;
                KeepAboveNameplate(m, cell, cam0());
                KeepAboveBottomHud(m, cam0());
                if (!m.Root.activeSelf) m.Root.SetActive(true);
            }
            remove.Clear();
            foreach (var kv in markers)
                if (!want.Contains(kv.Key)) remove.Add(kv.Key);
            foreach (int k in remove)
            {
                if (markers[k].Root != null) Destroy(markers[k].Root);
                markers.Remove(k);
            }
        }

        static Camera cam0() => PlayerInput.Instance != null && PlayerInput.Instance.GameplayCamera != null
            ? PlayerInput.Instance.GameplayCamera : Camera.main;

        /// <summary>Raise the marker along the camera's up axis until its bottom edge is above the bottom HUD panels.</summary>
        static void KeepAboveBottomHud(Marker m, Camera cam)
        {
            if (cam == null || m.Root == null) return;
            var rt = m.Root.GetComponent<RectTransform>();
            float halfH = rt.rect.height * 0.5f * Mathf.Max(0.0001f, m.Root.transform.lossyScale.y);
            Vector3 up = cam.transform.up;
            for (int i = 0; i < 12; i++)
            {
                Vector3 bottom = m.Root.transform.position - up * halfH * 1.25f; // include the pulse growth
                Vector3 sp = cam.WorldToScreenPoint(bottom);
                if (sp.z <= 0f) return;
                float minY = Screen.height * BottomHudScreenFraction;
                if (sp.y >= minY) return;
                // Move up in world space by the screen deficit converted through the camera.
                float worldPerPixel = 2f * sp.z * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
                if (cam.orthographic) worldPerPixel = 2f * cam.orthographicSize / Mathf.Max(1, Screen.height);
                m.Root.transform.position += up * ((minY - sp.y) * worldPerPixel + 0.05f);
            }
        }

        static readonly Vector3[] plateCorners = new Vector3[4];

        /// <summary>Lift the marker along the camera's up axis so its bottom edge sits above the building's always-on
        /// nameplate ("URBAN GREEN COMMONS", "SCIENCE LAB") instead of covering it.</summary>
        static void KeepAboveNameplate(Marker m, Vector2Int cell, Camera cam)
        {
            if (cam == null || m.Root == null) return;
            RectTransform plate = null;
            foreach (var b in MainGameBuildingRegistry.PlacedBuildings)
            {
                if (b == null) continue;
                if (ColonyTileGrid.WorldToCell(b.transform.position) != cell) continue;
                foreach (var c in b.GetComponentsInChildren<Canvas>(true))
                {
                    if (c == null || !c.gameObject.activeInHierarchy) continue;
                    if (c.name != "Label Canvas" && c.GetComponentInChildren<Canvas>(true) != c) continue;
                    var tmp = c.GetComponentInChildren<TextMeshProUGUI>(false);
                    if (tmp == null || !tmp.gameObject.activeInHierarchy) continue;
                    plate = tmp.rectTransform;
                    break;
                }
                if (plate != null) break;
            }
            if (plate == null) return;
            plate.GetWorldCorners(plateCorners);
            float plateTop = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 sp = cam.WorldToScreenPoint(plateCorners[i]);
                if (sp.z <= 0f) return;
                plateTop = Mathf.Max(plateTop, sp.y);
            }
            var rt = m.Root.GetComponent<RectTransform>();
            float halfH = rt.rect.height * 0.5f * Mathf.Max(0.0001f, m.Root.transform.lossyScale.y);
            Vector3 up = cam.transform.up;
            Vector3 bottom = m.Root.transform.position - up * halfH * 1.25f; // include the pulse growth
            Vector3 bsp = cam.WorldToScreenPoint(bottom);
            if (bsp.z <= 0f) return;
            float gap = 6f * Screen.height / 1080f;
            float want = plateTop + gap;
            if (bsp.y >= want) return;
            float worldPerPixel = 2f * bsp.z * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
            if (cam.orthographic) worldPerPixel = 2f * cam.orthographicSize / Mathf.Max(1, Screen.height);
            m.Root.transform.position += up * ((want - bsp.y) * worldPerPixel);
        }

        static void MakeOverlay(UnityEngine.UI.Graphic g)
        {
            if (g == null) return;
            if (overlayMaterial == null)
            {
                var baseMat = g.materialForRendering != null ? g.materialForRendering : g.defaultMaterial;
                overlayMaterial = new Material(baseMat) { name = "NoPowerMarkerOverlay" };
                overlayMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
                overlayMaterial.renderQueue = 4000;
            }
            g.material = overlayMaterial;
        }

        void HideAll()
        {
            foreach (var kv in markers)
                if (kv.Value.Root != null && kv.Value.Root.activeSelf) kv.Value.Root.SetActive(false);
        }

        static float RoofY(Vector2Int cell, float groundY)
        {
            float top = groundY;
            foreach (var b in MainGameBuildingRegistry.PlacedBuildings)
            {
                if (b == null) continue;
                if (ColonyTileGrid.WorldToCell(b.transform.position) != cell) continue;
                foreach (var r in b.GetComponentsInChildren<Renderer>())
                {
                    if (r is SpriteRenderer || r is ParticleSystemRenderer) continue;
                    if (r.GetComponentInParent<Canvas>() != null) continue;
                    if (r.bounds.max.y > top) top = r.bounds.max.y;
                }
            }
            return top;
        }

        Marker Create()
        {
            var root = new GameObject("NoPowerMarker");
            root.transform.SetParent(transform, false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 50;
            var rt = root.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(300f, 86f); // HGW-173: room for the building name line
            root.transform.localScale = Vector3.one * CanvasScale;

            var plateGo = new GameObject("Plate");
            plateGo.transform.SetParent(root.transform, false);
            var plate = plateGo.AddComponent<UnityEngine.UI.Image>();
            plate.color = PlateColor;
            plate.raycastTarget = false;
            MakeOverlay(plate);
            var prt = plate.rectTransform;
            prt.anchorMin = Vector2.zero;
            prt.anchorMax = Vector2.one;
            prt.offsetMin = Vector2.zero;
            prt.offsetMax = Vector2.zero;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(root.transform, false);
            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            tmp.text = MarkerText;
            tmp.fontSize = 28f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = TextColor;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.enableAutoSizing = true; // HGW-173: long building names shrink to fit the plate instead of spilling
            tmp.fontSizeMax = 28f;
            tmp.fontSizeMin = 14f;
            tmp.outlineWidth = 0.2f;
            tmp.outlineColor = new Color(0.25f, 0.02f, 0.02f, 1f);
            var overlayShader = Shader.Find("TextMeshPro/Distance Field Overlay");
            if (overlayShader != null) tmp.fontSharedMaterial = new Material(tmp.fontSharedMaterial) { shader = overlayShader };
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            if (font != null) tmp.font = font;
            var trt = tmp.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            return new Marker { Root = root, Text = tmp, Plate = plate };
        }

        void Animate()
        {
            var cam = PlayerInput.Instance != null ? PlayerInput.Instance.GameplayCamera : Camera.main;
            float w = PulseWave(Time.unscaledTime);
            foreach (var kv in markers)
            {
                var m = kv.Value;
                if (m.Root == null || !m.Root.activeSelf) continue;
                float distScale = 1f;
                if (cam != null)
                {
                    m.Root.transform.rotation = cam.transform.rotation;
                    float dist = Vector3.Distance(cam.transform.position, m.Root.transform.position);
                    float worldPerPixel = cam.orthographic
                        ? 2f * cam.orthographicSize / Mathf.Max(1, Screen.height)
                        : 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
                    float wantWorldWidth = MarkerScreenWidthPx * (Screen.height / 1080f) * worldPerPixel;
                    distScale = wantWorldWidth / (MarkerRectWidth * CanvasScale);
                }
                float pulse = Mathf.Lerp(0.95f, 1.08f, w);
                m.Root.transform.localScale = Vector3.one * (CanvasScale * distScale * pulse);
                var c = m.Connecting ? ConnectingTextColor : m.LooseGen ? LooseTextColor : TextColor;
                c.a = m.Connecting ? Mathf.Lerp(0.8f, 1f, w) : Mathf.Lerp(0.55f, 1f, w);
                m.Text.color = c;
                var pc = m.Connecting ? ConnectingPlateColor : m.LooseGen ? LoosePlateColor : PlateColor;
                // t478u: the connecting sign stays see-through so the crew and cable below it can still be watched.
                pc.a = m.Connecting ? 0.45f : Mathf.Lerp(0.7f, 0.95f, w);
                m.Plate.color = pc;
            }
        }
    }
}
