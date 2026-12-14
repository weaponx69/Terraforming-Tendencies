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
        const float CanvasScale = 0.062f;

        static readonly Color TextColor = new(1f, 0.86f, 0.2f, 1f);
        static readonly Color PlateColor = new(0.16f, 0.03f, 0.02f, 1f);
        // Brian t478u: while a crew is on the line the marker turns into a CONNECTING POWER sign with the live crew status.
        public const string ConnectingText = "CONNECTING POWER";
        static readonly Color ConnectingTextColor = new(1f, 0.9f, 0.25f, 1f);
        static readonly Color ConnectingPlateColor = new(0.04f, 0.1f, 0.24f, 1f);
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
        }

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
            if (t.Building != MainGameBuildingId.Oxygen || t.Broken) return false;
            foreach (var s in colony.Board.Sites)
                if (s.Tile == tile) return false; // still under construction
            return !colony.PowerBesideOxygen();
        }

        /// <summary>0..1 pulse phase from real time (unscaled), PulseHz cycles per second.</summary>
        public static float PulseWave(float unscaledTime) =>
            0.5f + 0.5f * Mathf.Sin(unscaledTime * PulseHz * 2f * Mathf.PI);

        void OnDisable() => Running = false;

        void Update()
        {
            Running = true;
            if (!MainGameController.IsActive || MainGameController.Instance == null || MainGameController.Instance.Colony == null)
            {
                HideAll();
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
                if (!connecting && !ShowsFor(colony, t.Index)) continue;
                if (!ctrl.TryGetCell(t.Index, out Vector2Int cell)) continue;
                want.Add(t.Index);
                if (!markers.TryGetValue(t.Index, out var m) || m.Root == null)
                {
                    m = Create();
                    markers[t.Index] = m;
                }
                if (m.Connecting != connecting)
                {
                    m.Connecting = connecting;
                    m.Root.GetComponent<RectTransform>().sizeDelta = connecting ? new Vector2(500f, 70f) : new Vector2(150f, 40f);
                    if (!connecting) m.Text.text = MarkerText;
                }
                if (connecting) m.Text.text = ConnectingLabel(colony);
                Vector3 p = ColonyTileGrid.CellToWorldOnGround(cell);
                p.y = RoofY(cell, p.y) + HeightAboveRoof;
                m.Root.transform.position = p;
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
            rt.sizeDelta = new Vector2(150f, 40f);
            root.transform.localScale = Vector3.one * CanvasScale;

            var plateGo = new GameObject("Plate");
            plateGo.transform.SetParent(root.transform, false);
            var plate = plateGo.AddComponent<UnityEngine.UI.Image>();
            plate.color = PlateColor;
            plate.raycastTarget = false;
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
            tmp.outlineWidth = 0.2f;
            tmp.outlineColor = new Color(0.25f, 0.02f, 0.02f, 1f);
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
                    distScale = Mathf.Clamp(dist / 42f, 0.7f, 2.6f);
                }
                float pulse = Mathf.Lerp(0.88f, 1.22f, w);
                m.Root.transform.localScale = Vector3.one * (CanvasScale * distScale * pulse);
                var c = m.Connecting ? ConnectingTextColor : TextColor;
                c.a = m.Connecting ? Mathf.Lerp(0.8f, 1f, w) : Mathf.Lerp(0.55f, 1f, w);
                m.Text.color = c;
                var pc = m.Connecting ? ConnectingPlateColor : PlateColor;
                // t478u: the connecting sign stays see-through so the crew and cable below it can still be watched.
                pc.a = m.Connecting ? 0.45f : Mathf.Lerp(0.7f, 0.95f, w);
                m.Plate.color = pc;
            }
        }
    }
}
