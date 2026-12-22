using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// PK item 46 (Brian t726u, "All five"): the power panel. P (or "Power panel (P)" in a power building's right-click menu)
    /// opens it. One block per grid: its sources, supply, use, the ship battery, and its loads in the order they get power,
    /// each with Turn on/off and a priority button. Its own overlay canvas; the HUD is not touched.
    /// </summary>
    public class MainGamePowerPanelUI : MonoBehaviour
    {
        public static MainGamePowerPanelUI Instance { get; private set; }

        const float PanelWidth = 600f;
        const float PanelHeight = 460f; // maximum; the panel shrinks to fit its rows
        const float HeaderHeight = 46f;
        const float SwitchWidth = 84f;
        const float PriorityWidth = 84f;
        const float PlugWidth = 72f; // HGW-180

        sealed class Row
        {
            public GameObject Go;
            public TextMeshProUGUI Text;
            public LayoutElement Layout;
            public Button Switch;
            public TextMeshProUGUI SwitchLabel;
            public Button Priority;
            public TextMeshProUGUI PriorityLabel;
            public int Tile = -1;
            // HGW-180: Unplug / Plug in and Move on each building row.
            public Button Plug;
            public TextMeshProUGUI PlugLabel;
            public Button Move;
            public TextMeshProUGUI MoveLabel;
            public int PowerTile = -1;
            public int MovePick = -1;
            public Image Bg;
            public bool Header;
        }

        RectTransform panelRt;
        RectTransform contentRt;
        Button applyBestBtn;
        TextMeshProUGUI applyBestLbl;
        TextMeshProUGUI applyNote;
        string applyNoteText = "";
        float applyNoteSetAt;
        TMP_FontAsset font;
        bool built;
        float nextRefresh;
        readonly List<Row> rows = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureExists()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return;
            if (Instance != null) return;
            var go = new GameObject(nameof(MainGamePowerPanelUI));
            go.AddComponent<MainGamePowerPanelUI>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static bool IsOpen => Instance != null && Instance.panelRt != null && Instance.panelRt.gameObject.activeSelf;

        public static void Toggle()
        {
            if (Instance == null) EnsureExists();
            if (Instance != null) Instance.SetOpen(!IsOpen);
        }

        public static void RefreshNow()
        {
            if (IsOpen) Instance.Rebuild();
        }

        // HUD Slice 1: the Power Panel stays hidden until the power stage is reached.
        static bool PowerPanelDisclosed()
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            return col == null || col.HudPowerPanelShown;
        }

        void SetOpen(bool open)
        {
            if (open && !MainGameController.IsActive) return;
            if (open && !PowerPanelDisclosed()) return;
            EnsureBuilt();
            panelRt.gameObject.SetActive(open);
            if (open) { applyNoteText = ""; PlaceBelowGuideBar(); Rebuild(); }
        }

        void Update()
        {
            if (!MainGameController.IsActive)
            {
                if (IsOpen) panelRt.gameObject.SetActive(false);
                return;
            }
            var kb = Keyboard.current;
            if (IsOpen && !PowerPanelDisclosed()) panelRt.gameObject.SetActive(false);
            if (kb != null && kb.pKey.wasPressedThisFrame && !TypingInField()) SetOpen(!IsOpen);
            if (IsOpen)
            {
                PlaceBelowGuideBar();
                if (Time.unscaledTime >= nextRefresh) Rebuild();
            }
        }

        static bool TypingInField()
        {
            var es = EventSystem.current;
            var go = es != null ? es.currentSelectedGameObject : null;
            return go != null && (go.GetComponent<TMP_InputField>() != null || go.GetComponent<InputField>() != null);
        }

        // ── Content ─────────────────────────────────────────────────────────

        void Rebuild()
        {
            nextRefresh = Time.unscaledTime + 0.5f;
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null || contentRt == null) return;
            bool hasFix = col.HasBestPowerRouteFix();
            if (applyBestBtn != null) applyBestBtn.gameObject.SetActive(hasFix);
            if (hasFix && applyBestLbl != null)
                applyBestLbl.text = "<b>" + MainGameUiText.SanitizeForTmp(col.BestPowerRouteButtonLabel(-1)) + "</b>";
            if (!string.IsNullOrEmpty(applyNoteText) && (!hasFix || Time.unscaledTime - applyNoteSetAt > 15f))
                applyNoteText = "";
            if (applyNote != null)
            {
                applyNote.gameObject.SetActive(!string.IsNullOrEmpty(applyNoteText));
                if (!string.IsNullOrEmpty(applyNoteText)) applyNote.text = MainGameUiText.SanitizeForTmp(applyNoteText);
            }
            var grids = col.PowerPanelGrids();
            int r = 0;
            if (grids.Count == 0)
                SetRow(r++, "No power buildings yet. Deploy the Kilopower Unit, or build a Solar Array or Windmill.", true, null, null);
            foreach (var g in grids)
            {
                SetRow(r++, $"<b><color=#FFD84A>{g.Title}</color></b>\n<size=12><color=#B9C8DE>{g.Line}</color></size>", true, null, null);
                foreach (var l in g.Loads) SetRow(r++, LoadText(l), false, l, col);
            }
            for (; r < rows.Count; r++) rows[r].Go.SetActive(false);
            FitView();
        }

        static string LoadText(MainGameColony.PowerPanelLoad l)
        {
            string state = l.SwitchedOff ? "<color=#9AA4B0>OFF</color>"
                : l.Running ? "<color=#7CFF8A>ON</color>"
                : "<color=#FF6E6E>NO POWER</color>";
            string tail = l.Processor ? " · always first" : "";
            return $"{l.Name} · {l.Kw} kW · {state}{tail}";
        }

        void SetRow(int i, string text, bool header, MainGameColony.PowerPanelLoad load, MainGameColony col)
        {
            while (rows.Count <= i) rows.Add(MakeRow(rows.Count));
            var row = rows[i];
            row.Go.SetActive(true);
            row.Text.text = text;
            row.Text.fontSize = header ? 15f : 14f;
            row.Layout.preferredHeight = header ? 48f : 32f;
            row.Header = header;
            if (row.Bg != null)
                row.Bg.color = header ? new Color(0.09f, 0.16f, 0.31f, 0.95f) : new Color(1f, 1f, 1f, (i % 2 == 0) ? 0.035f : 0.0f);
            // HGW-180: Unplug / Plug in and Move on every building row (not the ship rooms).
            int pt = !header && load != null && col != null && load.Tile >= 0 && load.Tile < col.Board.Tiles.Count
                && col.Board.At(load.Tile).Building != MainGameBuildingId.CommandPost ? load.Tile : -1;
            bool canUnplug = pt >= 0 && col.CanUnplugBuilding(pt);
            bool unplugged = pt >= 0 && col.IsUnplugged(pt);
            row.PowerTile = pt;
            row.Plug.gameObject.SetActive(canUnplug || unplugged);
            if (canUnplug || unplugged) row.PlugLabel.text = canUnplug ? "Unplug" : "Plug in";
            row.MovePick = canUnplug ? col.BestMoveGridFor(pt, out _) : -1;
            row.Move.gameObject.SetActive(row.MovePick >= 0);
            bool canRoute = !header && load != null && col != null && col.CanRoutePower(load.Tile);
            row.Tile = canRoute ? load.Tile : -1;
            row.Switch.gameObject.SetActive(canRoute);
            row.Priority.gameObject.SetActive(canRoute);
            if (!canRoute) return;
            row.SwitchLabel.text = load.SwitchedOff ? "Turn on" : "Turn off";
            row.PriorityLabel.text = MainGameColony.PriorityText(load.Priority);
        }

        void OnSwitch(Row row)
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null || row.Tile < 0) return;
            string msg = col.TogglePowerSwitch(row.Tile);
            if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
            Rebuild();
        }

        void OnPlug(Row row)
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null || row.PowerTile < 0) return;
            string msg = col.CanUnplugBuilding(row.PowerTile) ? col.UnplugBuilding(row.PowerTile) : col.PlugBackIn(row.PowerTile);
            if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
            Rebuild();
        }

        void OnMove(Row row)
        {
            if (row.PowerTile < 0 || row.MovePick < 0) return;
            int tile = row.PowerTile, pick = row.MovePick;
            SetOpen(false);
            var menu = Containers.BuildingContextMenuUI.Instance;
            if (menu == null || !menu.ShowMovePreviewForTile(tile, pick))
                MainGameHUD.Instance?.PrependNote("Couldn't route that move. Right-click the building and choose Move to another power source.");
        }

        void OnPriority(Row row)
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null || row.Tile < 0) return;
            string msg = col.CyclePowerPriority(row.Tile);
            if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
            Rebuild();
        }

        void OnApplyBestRoute()
        {
            var ctrl = MainGameController.Instance;
            var col = ctrl != null ? ctrl.Colony : null;
            if (col == null) return;
            bool applied = col.ApplyBestPowerRoute(-1, out var buildToPlace, out string msg);
            MainGamePowerCableVisuals.Refresh(ctrl);
            if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
            if (!applied && buildToPlace != MainGameBuildingId.None)
            {
                string cardName = MainGameColony.GeneratorCardName(buildToPlace);
                if (Containers.BottomBarActionsUI.AdvisorPlayBuildingCard(cardName))
                {
                    SetOpen(false);
                    return;
                }
            }
            applyNoteText = msg;
            applyNoteSetAt = Time.unscaledTime;
            Rebuild();
        }

        // ── Build ───────────────────────────────────────────────────────────

        void EnsureBuilt()
        {
            if (built && panelRt != null) return;
            built = true;
            foreach (var tmp in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include))
            {
                if (tmp != null && tmp.font != null) { font = tmp.font; break; }
            }

            var canvasGo = new GameObject("Power Panel Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1150; // over the HUD (500), under the right-click menu (1200)
            // Same scaling as the HUD, so the panel keeps its proportions at every resolution.
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            DontDestroyOnLoad(canvasGo);

            var panelGo = new GameObject("Power Panel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            panelGo.transform.SetParent(canvasGo.transform, false);
            panelRt = panelGo.GetComponent<RectTransform>();
            // Top-left, just under the top banner: clear of the step/guide bar and the bottom hint bar.
            panelRt.anchorMin = panelRt.anchorMax = new Vector2(0f, 1f);
            panelRt.pivot = new Vector2(0f, 1f);
            panelRt.anchoredPosition = new Vector2(22f, -(MainGameUiLayout.BannerHeight + 16f));
            panelRt.sizeDelta = new Vector2(PanelWidth, PanelHeight);
            var bg = panelGo.GetComponent<Image>();
            bg.color = new Color(0.035f, 0.065f, 0.14f, 0.97f); // studio navy
            bg.raycastTarget = true;
            var outline = panelGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.36f, 0.52f, 0.78f, 0.7f);
            outline.effectDistance = new Vector2(2f, -2f);
            var vlg = panelGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 8, 12);
            vlg.spacing = 4f;
            vlg.childControlHeight = true;
            vlg.childControlWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childForceExpandWidth = true;
            var fit = panelGo.GetComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Header: POWER + key hint on the left, a small Close button at the top-right.
            var bar = new GameObject("Title Bar", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            bar.transform.SetParent(panelGo.transform, false);
            var barLe = bar.GetComponent<LayoutElement>();
            barLe.preferredHeight = HeaderHeight;
            barLe.minHeight = HeaderHeight;
            var hl = bar.GetComponent<HorizontalLayoutGroup>();
            hl.childControlHeight = true;
            hl.childControlWidth = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.spacing = 8f;
            var title = MakeLabel(bar.transform, "Title", 20f);
            title.text = "<b>POWER</b>  <size=11><color=#8FA6C6>(P)</color></size>\n<size=12><color=#AFC3E0>Who gets power first: processor, then High, Normal, Low, then oldest.</color></size>";
            title.textWrappingMode = TextWrappingModes.Normal;
            var titleLe = title.GetComponent<LayoutElement>();
            titleLe.flexibleWidth = 1f;
            // HGW-180: ask the game for the best power routing (why buildings have no power + one-click fixes).
            var routeBtn = MakeButton(bar.transform, "Best Power Routing", 160f, out var routeLabel);
            var routeLe = routeBtn.GetComponent<LayoutElement>();
            routeLe.preferredHeight = 30f;
            routeLe.minHeight = 30f;
            routeLe.flexibleHeight = 0f;
            routeBtn.GetComponent<Image>().color = new Color(0.55f, 0.4f, 0.05f, 1f);
            routeLabel.text = "<b>Best Power Routing</b>";
            routeLabel.richText = true;
            routeLabel.color = new Color(1f, 0.92f, 0.55f, 1f);
            routeBtn.onClick.AddListener(() => { SetOpen(false); MainGamePowerAdvisorUI.OpenRouting(-1); });
            var close = MakeButton(bar.transform, "Close", 64f, out var closeLabel);
            var closeLe = close.GetComponent<LayoutElement>();
            closeLe.preferredHeight = 26f;
            closeLe.minHeight = 26f;
            closeLe.flexibleHeight = 0f;
            close.GetComponent<Image>().color = new Color(0.16f, 0.24f, 0.4f, 1f);
            closeLabel.text = "Close";
            closeLabel.fontSize = 13f;
            close.onClick.AddListener(() => SetOpen(false));

            // Thin divider under the header.
            var div = new GameObject("Divider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            div.transform.SetParent(panelGo.transform, false);
            div.GetComponent<Image>().color = new Color(0.36f, 0.52f, 0.78f, 0.45f);
            div.GetComponent<Image>().raycastTarget = false;
            div.GetComponent<LayoutElement>().preferredHeight = 2f;

            // HGW-188: Prominent one-click "Apply Best Power Route" primary button + live confirmation note.
            applyBestBtn = MakeButton(panelGo.transform, "Apply Best Power Route", 200f, out applyBestLbl);
            var applyLe = applyBestBtn.GetComponent<LayoutElement>();
            applyLe.preferredHeight = 34f;
            applyLe.minHeight = 34f;
            applyLe.flexibleWidth = 1f;
            applyBestBtn.GetComponent<Image>().color = new Color(0.11f, 0.50f, 0.24f, 1f);
            var applyOut = applyBestBtn.gameObject.AddComponent<Outline>();
            applyOut.effectColor = new Color(1f, 0.85f, 0.30f, 0.95f);
            applyOut.effectDistance = new Vector2(1.5f, -1.5f);
            applyBestLbl.text = "<b>Apply Best Power Route</b>";
            applyBestLbl.richText = true;
            applyBestLbl.fontSize = 14f;
            applyBestLbl.color = Color.white;
            applyBestBtn.onClick.AddListener(OnApplyBestRoute);
            applyBestBtn.gameObject.SetActive(false);

            applyNote = MakeLabel(panelGo.transform, "Apply Note", 12f);
            applyNote.fontStyle = FontStyles.Italic;
            applyNote.color = new Color(0.7f, 1f, 0.75f, 1f);
            applyNote.textWrappingMode = TextWrappingModes.Normal;
            applyNote.gameObject.SetActive(false);

            // Scroll area (only needed when there are many grids and loads).
            var view = new GameObject("View", typeof(RectTransform), typeof(RectMask2D), typeof(ScrollRect), typeof(LayoutElement));
            view.transform.SetParent(panelGo.transform, false);
            viewLe = view.GetComponent<LayoutElement>();
            viewLe.flexibleHeight = 0f;
            contentRt = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter)).GetComponent<RectTransform>();
            contentRt.SetParent(view.transform, false);
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.sizeDelta = Vector2.zero;
            var cl = contentRt.GetComponent<VerticalLayoutGroup>();
            cl.padding = new RectOffset(0, 0, 4, 2);
            cl.spacing = 2f;
            cl.childControlHeight = true;
            cl.childControlWidth = true;
            cl.childForceExpandHeight = false;
            cl.childForceExpandWidth = true;
            contentRt.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = view.GetComponent<ScrollRect>();
            scroll.content = contentRt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 24f;
            scroll.viewport = view.GetComponent<RectTransform>();

            panelGo.SetActive(false);
        }

        LayoutElement viewLe;

        /// <summary>Sit just under the top banner, or under the step/guide bar ("STEP 1 of 6 ...") while that bar shows.</summary>
        void PlaceBelowGuideBar()
        {
            if (panelRt == null) return;
            float top = MainGameUiLayout.BannerHeight + 16f;
            if (teachBar == null || !teachBar) teachBar = GameObject.Find("CameraTeachBar");
            if (teachBar != null && teachBar.activeInHierarchy)
            {
                var trt = teachBar.GetComponent<RectTransform>();
                if (trt != null) top = Mathf.Max(top, -trt.anchoredPosition.y + trt.rect.height + 10f);
            }
            if (!Mathf.Approximately(panelRt.anchoredPosition.y, -top)) panelRt.anchoredPosition = new Vector2(panelRt.anchoredPosition.x, -top);
            panelTop = top;
        }

        GameObject teachBar;
        float panelTop = MainGameUiLayout.BannerHeight + 16f;

        /// <summary>Keep the list only as tall as its rows, up to the space above the bottom hint bar.</summary>
        void FitView()
        {
            if (viewLe == null || contentRt == null || panelRt == null) return;
            var canvasRt = panelRt.parent as RectTransform;
            float canvasH = canvasRt != null ? canvasRt.rect.height : 1080f;
            float top = panelTop;
            float bottomReserve = MainGameUiLayout.AboveCardDockY + MainGameUiLayout.HintBarHeight + 16f;
            float extraH = (applyBestBtn != null && applyBestBtn.gameObject.activeSelf ? 38f : 0f)
                + (applyNote != null && applyNote.gameObject.activeSelf ? 34f : 0f);
            float maxView = Mathf.Max(80f, canvasH - top - bottomReserve - HeaderHeight - extraH - 2f - 4f * 2f - 20f);
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRt);
            float want = LayoutUtility.GetPreferredHeight(contentRt);
            viewLe.preferredHeight = Mathf.Min(want, maxView);
        }

        Row MakeRow(int index)
        {
            var go = new GameObject("Row " + index, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(contentRt, false);
            var rowBg = go.GetComponent<Image>();
            rowBg.raycastTarget = false;
            var hl = go.GetComponent<HorizontalLayoutGroup>();
            hl.childControlHeight = true;
            hl.childControlWidth = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = true;
            hl.spacing = 6f;
            var row = new Row { Go = go, Layout = go.GetComponent<LayoutElement>(), Bg = rowBg };
            hl.padding = new RectOffset(10, 6, 2, 2);
            hl.childAlignment = TextAnchor.MiddleLeft;
            row.Text = MakeLabel(go.transform, "Text", 13f);
            row.Text.textWrappingMode = TextWrappingModes.Normal;
            row.Text.GetComponent<LayoutElement>().flexibleWidth = 1f;
            row.Switch = MakeButton(go.transform, "Switch", SwitchWidth, out row.SwitchLabel);
            row.Switch.onClick.AddListener(() => OnSwitch(row));
            row.Priority = MakeButton(go.transform, "Priority", PriorityWidth, out row.PriorityLabel);
            row.Priority.onClick.AddListener(() => OnPriority(row));
            row.Plug = MakeButton(go.transform, "Plug", PlugWidth, out row.PlugLabel);
            row.Plug.onClick.AddListener(() => OnPlug(row));
            row.Plug.gameObject.SetActive(false);
            row.Move = MakeButton(go.transform, "Move", PlugWidth, out row.MoveLabel);
            row.Move.onClick.AddListener(() => OnMove(row));
            row.MoveLabel.text = "Move";
            row.Move.gameObject.SetActive(false);
            return row;
        }

        TextMeshProUGUI MakeLabel(Transform parent, string name, float size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = size;
            tmp.color = new Color(0.9f, 0.94f, 1f, 1f);
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.raycastTarget = false;
            tmp.richText = true;
            return tmp;
        }

        Button MakeButton(Transform parent, string name, float width, out TextMeshProUGUI label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;
            go.GetComponent<Image>().color = new Color(0.14f, 0.19f, 0.3f, 1f);
            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(0.25f, 0.33f, 0.48f, 1f);
            colors.pressedColor = new Color(0.1f, 0.12f, 0.18f, 1f);
            btn.colors = colors;
            var lgo = new GameObject("Label", typeof(RectTransform));
            lgo.transform.SetParent(go.transform, false);
            var lrt = lgo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(4f, 0f);
            lrt.offsetMax = new Vector2(-4f, 0f);
            label = lgo.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.fontSize = 13f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.raycastTarget = false;
            return btn;
        }
    }
}
