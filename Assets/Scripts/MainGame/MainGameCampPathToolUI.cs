using GameDevTV.RTS.Player;
using TMPro;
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
        int lastDragTile = -1;
        bool dragging;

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
            lastDragTile = -1;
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
            var hits = Physics.RaycastAll(ray, 5000f, ~0, QueryTriggerInteraction.Ignore);
            if (hits.Length == 0) return false;
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            Vector3 p = hits[0].point;
            if (!ctrl.TryGetExistingTileIndex(p, out tile)) return false;
            return MainGameCampPathVisuals.TryTileCenter(ctrl, tile, out center);
        }

        void Update()
        {
            bool inGame = MainGameController.IsActive && MainGameController.Instance != null && MainGameController.Instance.Colony != null;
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

            if (mouse.leftButton.wasPressedThisFrame && !overUi)
            {
                dragging = true;
                lastDragTile = -1;
            }
            if (dragging && mouse.leftButton.isPressed && haveTile && hover >= 0 && hover != lastDragTile)
            {
                lastDragTile = hover;
                if (!col.HasCampPath(hover) && !col.IsCampPathOrdered(hover))
                {
                    if (col.TryOrderCampPath(hover, out string msg)) MainGameCampPathVisuals.Instance?.ForceRefresh();
                    else GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(msg);
                }
            }
            if (mouse.leftButton.wasReleasedThisFrame) { dragging = false; lastDragTile = -1; }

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
