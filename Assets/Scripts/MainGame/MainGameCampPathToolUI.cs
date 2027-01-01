using GameDevTV.RTS.Player;
using TMPro;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-358: "CAMP PATHS" build tool. Click the button (right side of the screen), then left-click or drag across
    /// camp tiles to order compacted paths; right-click a path tile to cancel / pull it up; Esc, right-click on empty
    /// ground, or the button again leaves the mode.
    /// </summary>
    public sealed class MainGameCampPathToolUI : MonoBehaviour
    {
        public static MainGameCampPathToolUI Instance { get; private set; }
        public static bool ModeActive => Instance != null && Instance.active;

        bool active;
        Canvas canvas;
        Button button;
        Image buttonImg;
        TextMeshProUGUI buttonLabel;
        GameObject hintPanel;
        TextMeshProUGUI hintLabel;
        int dragStartTile = -1;
        bool dragging;
        readonly List<int> dragStrokeTiles = new();
        readonly List<Vector3> dragStrokeCenters = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return;
            if (FindAnyObjectByType<MainGameCampPathToolUI>() != null) return;
            var go = new GameObject("MainGameCampPathToolUI");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameCampPathToolUI>();
        }

        void Awake() { Instance = this; BuildUi(); }
        void OnDestroy() { if (Instance == this) Instance = null; }

        void BuildUi()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            var bgo = new GameObject("Camp Paths Button", typeof(RectTransform), typeof(Image), typeof(Button));
            bgo.transform.SetParent(transform, false);
            var rt = bgo.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-14f, -40f);
            rt.sizeDelta = new Vector2(150f, 44f);
            buttonImg = bgo.GetComponent<Image>();
            buttonImg.color = new Color(0.10f, 0.16f, 0.30f, 0.94f);
            button = bgo.GetComponent<Button>();
            button.onClick.AddListener(ToggleMode);
            var outline = bgo.AddComponent<Outline>();
            outline.effectColor = new Color(0.85f, 0.48f, 0.12f, 1f);
            outline.effectDistance = new Vector2(2f, -2f);

            var lgo = new GameObject("Label", typeof(RectTransform));
            lgo.transform.SetParent(bgo.transform, false);
            var lrt = lgo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(6f, 2f); lrt.offsetMax = new Vector2(-6f, -2f);
            buttonLabel = lgo.AddComponent<TextMeshProUGUI>();
            buttonLabel.text = "CAMP PATHS";
            buttonLabel.fontSize = 20f;
            buttonLabel.fontStyle = FontStyles.Bold;
            buttonLabel.alignment = TextAlignmentOptions.Center;
            buttonLabel.color = Color.white;
            buttonLabel.raycastTarget = false;

            hintPanel = new GameObject("Camp Paths Hint", typeof(RectTransform), typeof(Image));
            hintPanel.transform.SetParent(transform, false);
            var hrt = hintPanel.GetComponent<RectTransform>();
            hrt.anchorMin = hrt.anchorMax = new Vector2(1f, 0.5f);
            hrt.pivot = new Vector2(1f, 1f);
            hrt.anchoredPosition = new Vector2(-14f, 94f);
            hrt.sizeDelta = new Vector2(330f, 118f);
            hintPanel.GetComponent<Image>().color = new Color(0.05f, 0.08f, 0.16f, 0.9f);
            hintPanel.GetComponent<Image>().raycastTarget = false;
            var tgo = new GameObject("Text", typeof(RectTransform));
            tgo.transform.SetParent(hintPanel.transform, false);
            var trt = tgo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(10f, 6f); trt.offsetMax = new Vector2(-10f, -6f);
            hintLabel = tgo.AddComponent<TextMeshProUGUI>();
            hintLabel.fontSize = 16f;
            hintLabel.color = new Color(0.95f, 0.92f, 0.86f, 1f);
            hintLabel.alignment = TextAlignmentOptions.TopLeft;
            hintLabel.raycastTarget = false;
            hintPanel.SetActive(false);
        }

        public void ToggleMode() => SetMode(!active);

        public void SetMode(bool on)
        {
            active = on && MainGameController.IsActive;
            dragging = false;
            dragStartTile = -1;
            dragStrokeTiles.Clear();
            dragStrokeCenters.Clear();
            MainGameCampPathVisuals.Instance?.ClearStrokePreview();
            if (!active) MainGameCampPathVisuals.Instance?.ShowPreview(null, false);
            if (hintPanel != null) hintPanel.SetActive(active);
            if (buttonImg != null) buttonImg.color = active ? new Color(0.78f, 0.45f, 0.18f, 0.96f) : new Color(0.10f, 0.16f, 0.30f, 0.94f);
            if (buttonLabel != null)
            {
                buttonLabel.text = active ? "PATHS: ON" : "CAMP PATHS";
                buttonLabel.color = active ? new Color(0.08f, 0.05f, 0.03f, 1f) : Color.white;
            }
            if (active) GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote("Camp Paths: left-click or drag to lay paths (1 Material per tile). Right-click a path to remove it. Esc to finish.");
        }

        bool PointerOverUi()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            return es != null && es.IsPointerOverGameObject();
        }

        bool CursorTile(out int tile, out Vector3 center)
        {
            tile = -1; center = default;
            var ctrl = MainGameController.Instance;
            var cam = Camera.main;
            if (ctrl == null || cam == null || Mouse.current == null) return false;
            Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            // HGW-423: pick ground/terrain only so buildings, mounds and markers never offset the chosen tile.
            int terrainMask = LayerMask.GetMask("Terrain", "Floor", "Ground", "Default");
            Vector3 p = default;
            bool gotHit = false;
            var hits = Physics.RaycastAll(ray, 5000f, terrainMask != 0 ? terrainMask : ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider == null) continue;
                if (h.collider.GetComponentInParent<GameDevTV.RTS.Units.BaseBuilding>() != null) continue;
                if (h.collider.GetComponentInParent<MainGameDistrictPlotClick>() != null) continue;
                if (h.collider.name.IndexOf("Burial", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                p = h.point;
                gotHit = true;
                break;
            }
            if (!gotHit)
            {
                float groundY = ctrl.TryGetCell(0, out var hc) ? ColonyTileGrid.SampleTerrainY(ColonyTileGrid.CellToWorld(hc, 0f)) : 0f;
                var plane = new Plane(Vector3.up, new Vector3(0f, groundY, 0f));
                if (!plane.Raycast(ray, out float enter)) return false;
                p = ray.GetPoint(enter);
            }
            if (!ctrl.TryGetExistingTileIndex(p, out tile)) return false;
            return MainGameCampPathVisuals.TryTileCenter(ctrl, tile, out center);
        }

        void BuildOrthogonalStroke(MainGameController ctrl, int fromTile, int toTile)
        {
            dragStrokeTiles.Clear();
            dragStrokeCenters.Clear();
            if (!ctrl.TryGetCell(fromTile, out var a) || !ctrl.TryGetCell(toTile, out var b)) return;
            // HGW-423: continuous 4-way axis-aligned Manhattan line from drag start to cursor (no gaps, no diagonals).
            int x = a.x, y = a.y;
            int dx = b.x - a.x, dy = b.y - a.y;
            int sx = dx >= 0 ? 1 : -1, sy = dy >= 0 ? 1 : -1;
            bool xFirst = Mathf.Abs(dx) >= Mathf.Abs(dy);
            void AddCell(int cx, int cy)
            {
                if (ctrl.TryGetExistingTileAtCell(new Vector2Int(cx, cy), out int idx)
                    && !dragStrokeTiles.Contains(idx)
                    && MainGameCampPathVisuals.TryTileCenter(ctrl, idx, out Vector3 c))
                {
                    dragStrokeTiles.Add(idx);
                    dragStrokeCenters.Add(c);
                }
            }
            AddCell(x, y);
            if (xFirst)
            {
                while (x != b.x) { x += sx; AddCell(x, y); }
                while (y != b.y) { y += sy; AddCell(x, y); }
            }
            else
            {
                while (y != b.y) { y += sy; AddCell(x, y); }
                while (x != b.x) { x += sx; AddCell(x, y); }
            }
        }

        void Update()
        {
            bool inGame = MainGameController.IsActive && MainGameController.Instance != null && MainGameController.Instance.Colony != null
                && !GameDevTV.RTS.UI.MainGameHUD.UpgradeScreenOpen
                && !MainGameMilestoneCutsceneUI.IsOpen
                && !GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing
                && !GameDevTV.RTS.UI.PauseMenuUI.IsOpen
                && !GameDevTV.RTS.UI.MainGameDecisionWindowUI.IsOpen
                && !GameDevTV.RTS.UI.MainMenuUI.IsOpen
                && !GameDevTV.RTS.UI.MainGameShipView3D.IsOpen
                && !GameDevTV.RTS.UI.BuildingInteriorView.IsOpen;
            if (canvas != null && canvas.enabled != inGame) canvas.enabled = inGame;
            if (!inGame) { if (active) SetMode(false); return; }
            if (!active) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { SetMode(false); return; }
            if (mouse == null) return;
            var col = MainGameController.Instance.Colony;

            bool overUi = PointerOverUi();
            bool haveTile = !overUi && CursorTile(out int tile, out Vector3 center);
            int hover = -1; Vector3 hoverC = default;
            if (haveTile) { CursorTile(out hover, out hoverC); }
            if (haveTile && hover >= 0)
            {
                bool ok = col.HasCampPath(hover) || col.IsCampPathOrdered(hover) || col.CanOrderCampPath(hover, out _);
                MainGameCampPathVisuals.Instance?.ShowPreview(hoverC, ok);
            }
            else MainGameCampPathVisuals.Instance?.ShowPreview(null, false);

            var ctrl = MainGameController.Instance;
            if (mouse.leftButton.wasPressedThisFrame && !overUi && haveTile && hover >= 0)
            {
                dragging = true;
                dragStartTile = hover;
                BuildOrthogonalStroke(ctrl, dragStartTile, hover);
            }
            if (dragging && mouse.leftButton.isPressed && haveTile && hover >= 0 && dragStartTile >= 0)
            {
                BuildOrthogonalStroke(ctrl, dragStartTile, hover);
                MainGameCampPathVisuals.Instance?.ShowStrokePreview(dragStrokeCenters, true);
            }
            if (mouse.leftButton.wasReleasedThisFrame && dragging)
            {
                dragging = false;
                MainGameCampPathVisuals.Instance?.ClearStrokePreview();
                int orderedNow = 0;
                string lastErr = "";
                foreach (int st in dragStrokeTiles)
                {
                    if (col.HasCampPath(st) || col.IsCampPathOrdered(st)) continue;
                    if (col.TryOrderCampPath(st, out string msg)) orderedNow++;
                    else lastErr = msg;
                }
                if (orderedNow > 0) MainGameCampPathVisuals.Instance?.ForceRefresh();
                else if (!string.IsNullOrEmpty(lastErr)) GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(lastErr);
                dragStartTile = -1;
                dragStrokeTiles.Clear();
                dragStrokeCenters.Clear();
            }

            if (mouse.rightButton.wasReleasedThisFrame && !overUi)
            {
                if (haveTile && hover >= 0 && (col.HasCampPath(hover) || col.IsCampPathOrdered(hover)))
                {
                    col.TryRemoveCampPath(hover, out string msg);
                    GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(msg);
                    MainGameCampPathVisuals.Instance?.ForceRefresh();
                }
                else SetMode(false);
            }

            if (hintLabel != null)
            {
                int mats = col.GetStock(MainGameResourceId.Minerals);
                hintLabel.text = $"<b>CAMP PATHS</b>  ({MainGameColony.CampPathMaterialsCost} Mat / tile, have {mats})\n"
                    + "Left-click or drag: lay path\nRight-click path: remove / cancel\nEsc or right-click ground: finish\n"
                    + $"<size=85%>Built {col.BuiltCampPathCount()} · grading {col.OrderedCampPathCount()}</size>";
            }
        }
    }
}
