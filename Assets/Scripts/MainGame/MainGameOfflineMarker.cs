using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Repair sign-off (Brian 2026-12-18): a pulsing world-space OFFLINE / BROKEN (or SCRAMMED) marker over every broken
    /// or scrammed building, styled like <see cref="MainGameNoPowerMarker"/> and lifted above the building's name label.
    /// Also owns the click-to-focus helpers and the on-screen alert list (one row per offline building: click the row to
    /// fly the camera to it and open its right-click menu; the Approve Repair / Restart Reactor button signs off).
    /// </summary>
    public sealed class MainGameOfflineMarker : MonoBehaviour
    {
        public static MainGameOfflineMarker Instance { get; private set; }
        const float CheckSeconds = 0.25f;
        const float HeightAboveRoof = 2.2f;
        const float ExtraLift = 3.0f;
        const float CanvasScale = 0.062f;
        const float MarkerScreenWidthPx = 210f;
        const float MarkerRectWidth = 320f;
        static Material overlayMaterial;

        static readonly Color BrokenText = new(1f, 0.42f, 0.36f, 1f);
        static readonly Color BrokenPlate = new(0.2f, 0.02f, 0.02f, 1f);
        static readonly Color ScramText = new(1f, 0.62f, 0.25f, 1f);
        static readonly Color ScramPlate = new(0.18f, 0.08f, 0.01f, 1f);
        static readonly Color ApprovedText = new(1f, 0.86f, 0.35f, 1f);

        /// <summary>
        /// HGW-316: the SCRAMMED / OFFLINE marker and the BUILDINGS OFFLINE alert rows say "right-click: Restart Reactor",
        /// but right-clicks over UI are ignored, so right-clicking them did nothing. Right-click now flies to the
        /// building and opens its right-click menu, where Restart Reactor / Approve Repair is.
        /// </summary>
        sealed class OfflineRightClick : MonoBehaviour, IPointerClickHandler
        {
            public int Tile;
            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData == null || eventData.button != PointerEventData.InputButton.Right) return;
                FocusTile(Tile, openMenu: true);
            }
        }

        sealed class Marker
        {
            public GameObject Root;
            public Canvas Canvas;
            public TextMeshProUGUI Text;
            public Image Plate;
            public bool Scram;
            public bool Approved;
        }

        readonly Dictionary<int, Marker> markers = new();
        readonly List<int> remove = new();
        readonly HashSet<int> announced = new();
        float nextCheck;

        // Alert list UI
        Canvas alertCanvas;
        RectTransform alertPanel;
        readonly Dictionary<int, RectTransform> alertRows = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return;
            if (Object.FindAnyObjectByType<MainGameOfflineMarker>() != null) return;
            var go = new GameObject("MainGameOfflineMarker");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameOfflineMarker>();
        }

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        static MainGameColony Colony =>
            MainGameController.IsActive && MainGameController.Instance != null ? MainGameController.Instance.Colony : null;

        void Update()
        {
            var colony = Colony;
            if (colony == null || MainGameSpectate.IsInsideEnclosedInterior)
            {
                HideAll();
                if (alertPanel != null && alertPanel.parent != null && alertPanel.parent.gameObject.activeSelf) alertPanel.parent.gameObject.SetActive(false);
                nextCheck = 0f;
                return;
            }
            if (Time.unscaledTime >= nextCheck)
            {
                nextCheck = Time.unscaledTime + CheckSeconds;
                Refresh(colony);
                RefreshAlerts(colony);
            }
            Animate();
        }

        void Refresh(MainGameColony colony)
        {
            var ctrl = MainGameController.Instance;
            var cam = Cam();
            var want = new HashSet<int>();
            foreach (int tile in colony.OfflineBuildingTiles())
            {
                if (!ctrl.TryGetCell(tile, out Vector2Int cell)) continue;
                want.Add(tile);
                if (!markers.TryGetValue(tile, out var m) || m.Root == null)
                {
                    m = Create(tile);
                    markers[tile] = m;
                }
                var t = colony.Board.At(tile);
                m.Scram = colony.IsScrammed(tile) && !t.Broken;
                m.Approved = t.RepairApproved && !colony.NeedsRepairSignoff(tile);
                string name = MainGameColony.BuildingDisplayName(t).ToUpperInvariant();
                m.Text.text = colony.OfflineMarkerHeadline(tile) + "\n<size=56%>" + name + "</size>\n<size=48%>"
                    + StatusShort(colony, tile) + "</size>";
                m.Root.name = m.Scram ? "ScrammedMarker" : "OfflineBrokenMarker";
                Vector3 p = ColonyTileGrid.CellToWorldOnGround(cell);
                p.y = RoofY(cell, p.y) + HeightAboveRoof + ExtraLift;
                m.Root.transform.position = p;
                if (cam != null) m.Root.transform.rotation = cam.transform.rotation;
                KeepAboveNameplate(m.Root, cell, cam);
                StackAboveNoPower(m.Root, tile, cam);
                if (!m.Root.activeSelf) m.Root.SetActive(true);

                if (announced.Add(tile))
                    PushStatusAlert(colony, tile);
            }
            remove.Clear();
            foreach (var kv in markers)
                if (!want.Contains(kv.Key)) remove.Add(kv.Key);
            foreach (int k in remove)
            {
                if (markers[k].Root != null) Destroy(markers[k].Root);
                markers.Remove(k);
            }
            announced.RemoveWhere(k => !want.Contains(k));
        }

        static string StatusShort(MainGameColony colony, int tile)
        {
            var t = colony.Board.At(tile);
            if (colony.IsScrammed(tile) && !t.Broken)
                return t.RepairApproved ? "restart approved" : "right-click: Restart Reactor";
            if (t.Broken && t.BrokenBy == (int)MainGameHazard.Flood) return "flooded - drains on its own";
            if (colony.IsBypassed(tile))
                return !t.RepairApproved ? "50% output - right-click: Approve Full Repair"
                    : colony.CrewAt(tile, ColonistState.Building).Count > 0 ? "50% output - repairing" : "50% output - full repair approved";
            if (!t.RepairApproved) return "click: Approve Repair";
            return colony.CrewAt(tile, ColonistState.Building).Count > 0 ? "repairing" : "repair approved";
        }

        void PushStatusAlert(MainGameColony colony, int tile)
        {
            var hud = GameDevTV.RTS.UI.MainGameHUD.Instance;
            if (hud == null || hud.StatusBox == null) return;
            var t = colony.Board.At(tile);
            string name = MainGameColony.BuildingDisplayName(t);
            string text;
            if (colony.IsScrammed(tile) && !t.Broken)
                text = $"REACTOR SCRAMMED: the {name} is offline. Click here to go to it, then approve the restart.";
            else if (t.Broken && t.BrokenBy == (int)MainGameHazard.Flood)
                text = $"OFFLINE: the {name} is under flood water. Click here to go to it.";
            else if (colony.IsBypassed(tile))
                text = $"JURY-RIGGED: the {name} runs at 50% output. Click here to go to it, then approve the full repair.";
            else
                text = $"OFFLINE / BROKEN: the {name} is down. Click here to go to it, then approve the repair.";
            hud.StatusBox.PushForTile(text, tile);
        }

        // ── Click-to-focus ────────────────────────────────────────────────────

        /// <summary>Smoothly fly the camera to the building on <paramref name="tile"/> and open its right-click menu.</summary>
        public static bool FocusTile(int tile, bool openMenu = true)
        {
            var colony = Colony;
            var ctrl = MainGameController.Instance;
            if (colony == null || tile < 0 || tile >= colony.Board.Tiles.Count) return false;
            if (!ctrl.TryGetCell(tile, out Vector2Int cell)) return false;
            if (MainGameSpectate.IsActive) return false;
            Vector3 world = ColonyTileGrid.CellToWorldOnGround(cell);
            PlayerInput.FlyCameraToWorldPosition(world, 0.9f);
            if (openMenu)
            {
                var b = BuildingOnCell(cell);
                var menu = GameDevTV.RTS.UI.Containers.BuildingContextMenuUI.Instance;
                var cam = Cam();
                if (b != null && menu != null && cam != null)
                {
                    Vector3 sp = cam.WorldToScreenPoint(b.transform.position);
                    menu.Show(b, new Vector2(sp.x + 40f, sp.y));
                }
            }
            return true;
        }

        public static BaseBuilding BuildingOnCell(Vector2Int cell)
        {
            foreach (var b in MainGameBuildingRegistry.PlacedBuildings)
            {
                if (b == null) continue;
                if (ColonyTileGrid.WorldToCell(b.transform.position) == cell) return b;
            }
            return null;
        }

        // ── Alert list (top right) ────────────────────────────────────────────

        void RefreshAlerts(MainGameColony colony)
        {
            var tiles = colony.OfflineBuildingTiles();
            if (tiles.Count == 0)
            {
                if (alertPanel != null && alertPanel.parent != null && alertPanel.parent.gameObject.activeSelf) alertPanel.parent.gameObject.SetActive(false);
                return;
            }
            EnsureAlertPanel();
            if (alertPanel.parent != null && !alertPanel.parent.gameObject.activeSelf) alertPanel.parent.gameObject.SetActive(true);
            var want = new HashSet<int>(tiles);
            remove.Clear();
            foreach (var kv in alertRows)
                if (!want.Contains(kv.Key)) remove.Add(kv.Key);
            foreach (int k in remove)
            {
                if (alertRows[k] != null) Destroy(alertRows[k].gameObject);
                alertRows.Remove(k);
            }
            foreach (int tile in tiles)
            {
                if (!alertRows.TryGetValue(tile, out var row) || row == null)
                {
                    row = BuildAlertRow(tile);
                    alertRows[tile] = row;
                }
                var t = colony.Board.At(tile);
                bool scram = colony.IsScrammed(tile) && !t.Broken;
                bool jury = colony.IsBypassed(tile);
                var label = row.Find("Label").GetComponent<TextMeshProUGUI>();
                label.text = $"<b>{colony.OfflineMarkerHeadline(tile)}</b>  {MainGameColony.BuildingDisplayName(t)}\n<size=80%>{colony.OfflineStatusLine(tile)}  (click to go there)</size>";
                var btn = row.Find("Action").GetComponent<Button>();
                bool needs = colony.NeedsRepairSignoff(tile);
                btn.gameObject.SetActive(needs);
                if (needs) btn.GetComponentInChildren<TextMeshProUGUI>().text = scram ? "Restart\nReactor" : jury ? "Approve\nFull Repair" : "Approve\nRepair";
            }
        }

        void EnsureAlertPanel()
        {
            if (alertPanel != null) return;
            var cgo = new GameObject("OfflineAlertsCanvas", typeof(RectTransform));
            cgo.transform.SetParent(transform, false);
            alertCanvas = cgo.AddComponent<Canvas>();
            alertCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            alertCanvas.sortingOrder = 65;
            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            cgo.AddComponent<GraphicRaycaster>();

            // Scrollable bounded container so BUILDINGS OFFLINE never overflows over bottom-right Camp/Map/Plan buttons.
            var frame = new GameObject("OfflineAlertsFrame", typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(RectMask2D));
            frame.transform.SetParent(cgo.transform, false);
            var frt = (RectTransform)frame.transform;
            frt.anchorMin = frt.anchorMax = new Vector2(1f, 1f);
            frt.pivot = new Vector2(1f, 1f);
            frt.anchoredPosition = new Vector2(-16f, -250f);
            frt.sizeDelta = new Vector2(400f, 250f);
            frame.GetComponent<Image>().color = new Color(0.03f, 0.06f, 0.11f, 0.9f);

            var pgo = new GameObject("OfflineAlerts", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            pgo.transform.SetParent(frame.transform, false);
            alertPanel = (RectTransform)pgo.transform;
            alertPanel.anchorMin = new Vector2(0f, 1f);
            alertPanel.anchorMax = new Vector2(1f, 1f);
            alertPanel.pivot = new Vector2(0.5f, 1f);
            alertPanel.anchoredPosition = Vector2.zero;
            alertPanel.sizeDelta = new Vector2(0f, 0f);
            var vlg = pgo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            pgo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = frame.GetComponent<ScrollRect>();
            sr.viewport = frt;
            sr.content = alertPanel;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 28f;

            var title = MakeText(alertPanel, "Title", "BUILDINGS OFFLINE", 17f, new Color(1f, 0.78f, 0.36f, 1f));
            title.alignment = TextAlignmentOptions.Center;
            title.gameObject.AddComponent<LayoutElement>().preferredHeight = 24f;
        }

        RectTransform BuildAlertRow(int tile)
        {
            var rgo = new GameObject("OfflineAlertRow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(Button));
            rgo.transform.SetParent(alertPanel, false);
            rgo.GetComponent<Image>().color = new Color(0.22f, 0.05f, 0.05f, 0.92f);
            rgo.AddComponent<LayoutElement>().preferredHeight = 58f;
            var h = rgo.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(8, 6, 4, 4);
            h.spacing = 6f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = true;
            int captured = tile;
            rgo.GetComponent<Button>().onClick.AddListener(() => FocusTile(captured));
            rgo.AddComponent<OfflineRightClick>().Tile = captured; // HGW-316: right-click opens the building menu too

            var label = MakeText(rgo.transform, "Label", "", 17f, Color.white);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var bgo = new GameObject("Action", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            bgo.transform.SetParent(rgo.transform, false);
            bgo.GetComponent<Image>().color = new Color(0.95f, 0.62f, 0.10f, 1f);
            var le = bgo.GetComponent<LayoutElement>();
            le.preferredWidth = 122f;
            le.minWidth = 122f;
            var bt = MakeText(bgo.transform, "Text", "Approve Repair", 16f, new Color(0.06f, 0.06f, 0.08f, 1f));
            bt.alignment = TextAlignmentOptions.Center;
            bt.fontStyle = FontStyles.Bold;
            var brt = bt.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one; brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bgo.GetComponent<Button>().onClick.AddListener(() =>
            {
                var colony = Colony;
                if (colony == null) return;
                colony.ApproveRepair(captured, out string msg);
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(msg);
                FocusTile(captured, openMenu: false);
                nextCheck = 0f;
            });
            return (RectTransform)rgo.transform;
        }

        static TextMeshProUGUI MakeText(Transform parent, string name, string text, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            if (font != null) tmp.font = font;
            return tmp;
        }

        // ── Marker drawing (mirrors MainGameNoPowerMarker) ───────────────────

        static Camera Cam() => PlayerInput.Instance != null && PlayerInput.Instance.GameplayCamera != null
            ? PlayerInput.Instance.GameplayCamera : Camera.main;

        void HideAll()
        {
            foreach (var kv in markers)
                if (kv.Value.Root != null && kv.Value.Root.activeSelf) kv.Value.Root.SetActive(false);
        }

        static readonly Vector3[] corners = new Vector3[4];

        static float ScreenTop(RectTransform rt, Camera cam, out bool ok)
        {
            ok = false;
            float top = float.MinValue;
            rt.GetWorldCorners(corners);
            for (int i = 0; i < 4; i++)
            {
                Vector3 sp = cam.WorldToScreenPoint(corners[i]);
                if (sp.z <= 0f) return 0f;
                top = Mathf.Max(top, sp.y);
            }
            ok = true;
            return top;
        }

        static void LiftAbove(GameObject root, float wantBottomY, Camera cam)
        {
            var rt = root.GetComponent<RectTransform>();
            float halfH = rt.rect.height * 0.5f * Mathf.Max(0.0001f, root.transform.lossyScale.y);
            Vector3 up = cam.transform.up;
            Vector3 bsp = cam.WorldToScreenPoint(root.transform.position - up * halfH * 1.25f);
            if (bsp.z <= 0f) return;
            if (bsp.y >= wantBottomY) return;
            float worldPerPixel = cam.orthographic
                ? 2f * cam.orthographicSize / Mathf.Max(1, Screen.height)
                : 2f * bsp.z * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
            root.transform.position += up * ((wantBottomY - bsp.y) * worldPerPixel);
        }

        /// <summary>Lift above the building's always-on name label so the marker never covers its text.</summary>
        static void KeepAboveNameplate(GameObject root, Vector2Int cell, Camera cam)
        {
            if (cam == null || root == null) return;
            foreach (var b in MainGameBuildingRegistry.PlacedBuildings)
            {
                if (b == null || ColonyTileGrid.WorldToCell(b.transform.position) != cell) continue;
                foreach (var c in b.GetComponentsInChildren<Canvas>(true))
                {
                    if (c == null || !c.gameObject.activeInHierarchy) continue;
                    var tmp = c.GetComponentInChildren<TextMeshProUGUI>(false);
                    if (tmp == null || !tmp.gameObject.activeInHierarchy) continue;
                    if (c.name != "Label Canvas" && !tmp.text.Equals(tmp.text.ToUpperInvariant())) continue;
                    float top = ScreenTop(tmp.rectTransform, cam, out bool ok);
                    if (!ok) return;
                    LiftAbove(root, top + 6f * Screen.height / 1080f, cam);
                    return;
                }
            }
        }

        /// <summary>If a NO POWER / NOT CONNECTED marker floats over the same tile, sit above it.</summary>
        static void StackAboveNoPower(GameObject root, int tile, Camera cam)
        {
            if (cam == null) return;
            var np = Object.FindAnyObjectByType<MainGameNoPowerMarker>();
            if (np == null) return;
            foreach (Transform child in np.transform)
            {
                if (!child.gameObject.activeInHierarchy) continue;
                // Only markers near this one on screen horizontally and below it belong to the same building.
                Vector3 a = cam.WorldToScreenPoint(child.position);
                Vector3 b = cam.WorldToScreenPoint(root.transform.position);
                if (a.z <= 0f || b.z <= 0f || Mathf.Abs(a.x - b.x) > 120f * Screen.height / 1080f) continue;
                var rt = child as RectTransform;
                if (rt == null) continue;
                float top = ScreenTop(rt, cam, out bool ok);
                if (ok && top > a.y - 5f) LiftAbove(root, top + 6f * Screen.height / 1080f, cam);
            }
        }

        static float RoofY(Vector2Int cell, float groundY)
        {
            float top = groundY;
            foreach (var b in MainGameBuildingRegistry.PlacedBuildings)
            {
                if (b == null || ColonyTileGrid.WorldToCell(b.transform.position) != cell) continue;
                foreach (var r in b.GetComponentsInChildren<Renderer>())
                {
                    if (r is SpriteRenderer || r is ParticleSystemRenderer) continue;
                    if (r.GetComponentInParent<Canvas>() != null) continue;
                    if (r.bounds.max.y > top) top = r.bounds.max.y;
                }
            }
            return top;
        }

        static void MakeOverlay(Graphic g)
        {
            if (g == null) return;
            if (overlayMaterial == null)
            {
                var baseMat = g.materialForRendering != null ? g.materialForRendering : g.defaultMaterial;
                overlayMaterial = new Material(baseMat) { name = "OfflineMarkerOverlay" };
                overlayMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
                overlayMaterial.renderQueue = 4000;
            }
            g.material = overlayMaterial;
        }

        Marker Create(int tile)
        {
            var root = new GameObject("OfflineBrokenMarker");
            root.transform.SetParent(transform, false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 51;
            canvas.worldCamera = Cam();
            root.AddComponent<GraphicRaycaster>();
            var rt = root.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(MarkerRectWidth, 96f);
            root.transform.localScale = Vector3.one * CanvasScale;

            var plateGo = new GameObject("Plate");
            plateGo.transform.SetParent(root.transform, false);
            var plate = plateGo.AddComponent<Image>();
            plate.color = BrokenPlate;
            plate.raycastTarget = true;
            MakeOverlay(plate);
            var btn = plateGo.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            int capturedTile = tile;
            btn.onClick.AddListener(() => FocusTile(capturedTile, openMenu: true));
            plateGo.AddComponent<OfflineRightClick>().Tile = capturedTile; // HGW-316
            var prt = plate.rectTransform;
            prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = Vector2.zero; prt.offsetMax = Vector2.zero;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(root.transform, false);
            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = 28f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = BrokenText;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMax = 28f;
            tmp.fontSizeMin = 12f;
            tmp.outlineWidth = 0.2f;
            tmp.outlineColor = new Color(0.25f, 0.02f, 0.02f, 1f);
            var overlayShader = Shader.Find("TextMeshPro/Distance Field Overlay");
            if (overlayShader != null) tmp.fontSharedMaterial = new Material(tmp.fontSharedMaterial) { shader = overlayShader };
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            if (font != null) tmp.font = font;
            var trt = tmp.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
            return new Marker { Root = root, Canvas = canvas, Text = tmp, Plate = plate };
        }

        void Animate()
        {
            var cam = Cam();
            float w = MainGameNoPowerMarker.PulseWave(Time.unscaledTime);
            foreach (var kv in markers)
            {
                var m = kv.Value;
                if (m.Root == null || !m.Root.activeSelf) continue;
                float distScale = 1f;
                if (cam != null)
                {
                    if (m.Canvas != null && m.Canvas.worldCamera != cam) m.Canvas.worldCamera = cam;
                    m.Root.transform.rotation = cam.transform.rotation;
                    float dist = Vector3.Distance(cam.transform.position, m.Root.transform.position);
                    float worldPerPixel = cam.orthographic
                        ? 2f * cam.orthographicSize / Mathf.Max(1, Screen.height)
                        : 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
                    float wantWorldWidth = MarkerScreenWidthPx * (Screen.height / 1080f) * worldPerPixel;
                    distScale = wantWorldWidth / (MarkerRectWidth * CanvasScale);
                }
                m.Root.transform.localScale = Vector3.one * (CanvasScale * distScale * Mathf.Lerp(0.95f, 1.08f, w));
                var c = m.Approved ? ApprovedText : m.Scram ? ScramText : BrokenText;
                c.a = Mathf.Lerp(0.55f, 1f, w);
                m.Text.color = c;
                var pc = m.Approved ? new Color(0.08f, 0.16f, 0.06f, 1f) : m.Scram ? ScramPlate : BrokenPlate;
                pc.a = Mathf.Lerp(0.7f, 0.95f, w);
                m.Plate.color = pc;
            }
            // Pulsate every visible Approve Repair / Restart Reactor button so it stands out unmistakably.
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f);
            Color btnCol = Color.Lerp(new Color(0.86f, 0.42f, 0.05f, 1f), new Color(1f, 0.82f, 0.18f, 1f), pulse);
            float btnScale = Mathf.Lerp(0.98f, 1.07f, pulse);
            foreach (var kv in alertRows)
            {
                if (kv.Value == null) continue;
                var act = kv.Value.Find("Action");
                if (act == null || !act.gameObject.activeSelf) continue;
                var img = act.GetComponent<Image>();
                if (img != null) img.color = btnCol;
                act.localScale = Vector3.one * btnScale;
            }
        }
    }
}
