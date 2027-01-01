using System.Text;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// PK item 49 Interactive Orbital Supply Drop &amp; Crew Unload (Brian t746u-t747u, approved 2026-12-16; built t756u).
    /// - A small navy status plate floats over the landed cargo pod (click it, or the pod itself, to inspect it).
    /// - The CARGO POD popup lists the crates still to unload, the unloading status (active / waiting for idle EVA crew /
    ///   Paused — Dust Storm / Empty — Ready to Salvage), who is out on EVA, the Salvage Pod button and the next drop's
    ///   manifest focus picker.
    /// - A SUPPLY DROP chip under the resource bar (left of the Details panel) opens the same popup any time, so the next
    ///   drop's manifest can be chosen before it launches.
    /// Navy palette matching MainGameFmvCommsUI. Reads and calls colony methods only; nothing else in the HUD changes.
    /// </summary>
    public class MainGameSupplyPodUI : MonoBehaviour
    {
        public static MainGameSupplyPodUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance.popup != null && Instance.popup.activeSelf;

        const float PopupW = 470f;
        static readonly Color PanelNavy = new(0.043f, 0.086f, 0.157f, 0.97f);   // #0B1628
        static readonly Color HeaderNavy = new(0.075f, 0.149f, 0.259f, 1f);    // #132642
        static readonly Color ButtonNavy = new(0.12f, 0.24f, 0.45f, 1f);
        static readonly Color Cyan = new(0.45f, 0.85f, 1f, 1f);
        static readonly Color Amber = new(1f, 0.78f, 0.28f, 1f);
        static readonly Color Green = new(0.45f, 1f, 0.55f, 1f);
        static readonly Color Body = new(0.9f, 0.95f, 1f, 1f);

        RectTransform canvasRt;
        RectTransform plateCanvasRt;
        GameObject popup;
        GameObject chip;
        TextMeshProUGUI chipText;
        GameObject plate;
        RectTransform plateRt;
        TextMeshProUGUI plateText;
        TextMeshProUGUI statusText, cratesText, crewText, focusBlurb, salvageLabel, footText;
        Button salvageBtn;
        GameObject podSection;
        readonly Button[] focusButtons = new Button[MainGameSupplyPodData.AllFocus.Length];
        readonly Outline[] focusOutlines = new Outline[MainGameSupplyPodData.AllFocus.Length];
        float nextRefresh;
        string flash;
        float flashUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureExists()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return;
            if (Instance != null) return;
            var go = new GameObject(nameof(MainGameSupplyPodUI));
            go.AddComponent<MainGameSupplyPodUI>();
        }

        /// <summary>Open the cargo pod / next drop popup (also used by the playtest screenshot check).</summary>
        public static void Open()
        {
            if (Instance == null || Instance.popup == null) return;
            if (GameOverUI.AnyVisible || MainMenuUI.IsOpen) return;
            Instance.popup.SetActive(true);
            Instance.nextRefresh = 0f;
        }

        public static void Close()
        {
            if (Instance != null && Instance.popup != null) Instance.popup.SetActive(false);
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Build();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        static MainGameColony LiveColony()
        {
            if (!MainGameController.IsActive || MainGameController.Instance == null) return null;
            return MainGameController.Instance.Colony;
        }

        void Update()
        {
            var col = LiveColony();
            bool covered = MainMenuUI.IsOpen || GameOverUI.AnyVisible || MainGamePlanetMapUI.IsShowing || MainGameStarshipInterior.IsOpen;
            if (col == null || covered)
            {
                if (chip.activeSelf) chip.SetActive(false);
                if (plate.activeSelf) plate.SetActive(false);
                if (col == null && popup.activeSelf) popup.SetActive(false);
                if (covered && popup.activeSelf) popup.SetActive(false);
                return;
            }
            if (!chip.activeSelf) chip.SetActive(!col.ContractCancelled);
            // While the Details drawer is open (top right, 304 wide) keep the chip left of it.
            {
                var hud = MainGameHUD.Instance;
                bool det = hud != null && hud.StatsDetailExpanded;
                var chipRt = (RectTransform)chip.transform;
                float wantX = det ? -(12f + MainGameUiLayout.StatsPanelWidth + 10f) : -16f;
                float wantY = det ? -(MainGameUiLayout.BannerHeight + 12f) : -68f;
                if (!Mathf.Approximately(chipRt.anchoredPosition.x, wantX) || !Mathf.Approximately(chipRt.anchoredPosition.y, wantY))
                    chipRt.anchoredPosition = new Vector2(wantX, wantY);
            }

            var vis = MainGameSupplyDropVisual.Instance;
            bool landed = vis != null && col.SupplyPodActive && vis.TryGetLandedPod(out _);
            Vector3 podPos = Vector3.zero;
            if (landed) vis.TryGetLandedPod(out podPos);
            PlacePlate(landed, podPos);
            if (landed) TryWorldClick(podPos);

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.25f;
                RefreshChip(col);
                if (landed) RefreshPlate(col);
                if (popup.activeSelf) RefreshPopup(col);
            }
        }

        // ── World plate and clicks ──────────────────────────────────────

        void PlacePlate(bool landed, Vector3 podPos)
        {
            var cam = Camera.main;
            if (!landed || cam == null || MainGameSpectate.IsActive || BuildingInteriorView.IsOpen) { if (plate.activeSelf) plate.SetActive(false); return; }
            Vector3 sp = cam.WorldToScreenPoint(podPos + Vector3.up * (MainGameSupplyDropVisual.PodScale * 3.3f));
            bool onScreen = sp.z > 0f && sp.x > 0f && sp.x < Screen.width && sp.y > 0f && sp.y < Screen.height;
            if (!onScreen) { if (plate.activeSelf) plate.SetActive(false); return; }
            if (!plate.activeSelf) plate.SetActive(true);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(plateCanvasRt != null ? plateCanvasRt : canvasRt, sp, null, out Vector2 local))
                plateRt.anchoredPosition = local;
        }

        void TryWorldClick(Vector3 podPos)
        {
            var mouse = Mouse.current;
            var cam = Camera.main;
            if (mouse == null || cam == null || !mouse.leftButton.wasPressedThisFrame) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            Vector3 centre = podPos + Vector3.up * MainGameSupplyDropVisual.ClickCentreHeight;
            Vector3 toC = centre - ray.origin;
            float along = Vector3.Dot(toC, ray.direction);
            if (along <= 0f) return;
            float miss = (toC - ray.direction * along).magnitude;
            if (miss <= MainGameSupplyDropVisual.ClickRadius) Open();
        }

        // ── Text ─────────────────────────────────────────────────────────

        static string NextDropEta(MainGameColony col) =>
            MainGameColony.SpanText(col.HoursUntilWeekMark(col.NextSupplyDropWeek));

        void RefreshChip(MainGameColony col)
        {
            if (col.EarthDropsPhasedOut && !col.SupplyPodActive)
            {
                chipText.text = $"<b><color=#73FF8C>SELF-SUFFICIENT</color></b>\n<size=11><color=#73D9FF>Earth drops ended (Yr {col.EarthDropsPhasedOutYear})</color></size>";
                return;
            }
            string top = col.SupplyPodActive
                ? (col.SupplyPodEmpty ? "<color=#73FF8C>CARGO POD EMPTY</color>" : $"CARGO POD {col.SupplyPodCratesDelivered}/{col.SupplyPodCratesTotal}")
                : $"SUPPLY DROP · {NextDropEta(col)}";
            string sub = col.EarthDropsPhasedOut
                ? $"Earth drops ended (Yr {col.EarthDropsPhasedOutYear})"
                : $"Next manifest: {MainGameSupplyPodData.FocusName(col.NextManifestFocus)}";
            chipText.text = $"<b>{top}</b>\n<size=11><color=#73D9FF>{sub}</color></size>";
        }

        void RefreshPlate(MainGameColony col)
        {
            string state;
            if (col.SupplyPodEmpty) state = col.SupplyPodSalvageOrdered ? "<color=#73FF8C>Salvaging</color>" : "<color=#73FF8C>Empty · Ready to Salvage</color>";
            else if (col.DustStormActive) state = "<color=#FFC847>Paused — Dust Storm</color>";
            else if (col.SupplyPodPauseReason() != null) state = "<color=#FFC847>Paused</color>";
            else if (col.SupplyPodCrewCount > 0) state = $"Unloading · {col.SupplyPodCratesLeft} crates left";
            else state = $"<color=#FFC847>Waiting for crew</color> · {col.SupplyPodCratesLeft} crates";
            plateText.text = $"<b><color=#73D9FF>CARGO POD</color></b>\n<size=11>{state}</size>";
        }

        void RefreshPopup(MainGameColony col)
        {
            bool pod = col.SupplyPodActive;
            podSection.SetActive(pod);
            if (pod)
            {
                string status = col.SupplyPodStatus();
                Color sc = col.SupplyPodEmpty ? Green : col.SupplyPodPauseReason() != null || col.SupplyPodCrewCount == 0 ? Amber : Cyan;
                statusText.color = sc;
                statusText.text = status;
                var sb = new StringBuilder();
                sb.Append("<b>Crates:</b> ").Append(col.SupplyPodCratesDelivered).Append(" of ").Append(col.SupplyPodCratesTotal)
                  .Append(" delivered to the Starship · ").Append(col.SupplyPodCratesLeft).Append(" left");
                if (col.SupplyPodFocus != SupplyManifestFocus.Balanced)
                    sb.Append("\n<color=#FFC847>Packed as: ").Append(MainGameSupplyPodData.FocusName(col.SupplyPodFocus)).Append("</color>");
                var lines = col.SupplyPodManifestLines();
                if (lines.Count == 0) sb.Append("\n<color=#9FB4CC>All cargo is in the Starship hold.</color>");
                else sb.Append("\n<size=12><color=#C8D6E6>").Append(string.Join("  ·  ", lines)).Append("</color></size>");
                cratesText.text = sb.ToString();
                var crew = col.SupplyPodCrewLines();
                crewText.text = crew.Count == 0
                    ? "<color=#9FB4CC>EVA crew: none outside right now (idle colonists suit up when they can, up to "
                      + MainGameSupplyPodData.MaxUnloadCrew + ")</color>"
                    : "<b>EVA crew:</b> " + string.Join(" · ", crew);
                bool canSalvage = col.SupplyPodEmpty && !col.SupplyPodSalvageOrdered;
                salvageBtn.interactable = canSalvage;
                var salvageRow = salvageBtn.transform.parent.gameObject;
                if (salvageRow.activeSelf != canSalvage) salvageRow.SetActive(canSalvage);
                salvageLabel.text = col.SupplyPodSalvageOrdered ? "SALVAGE ORDERED"
                    : $"SALVAGE POD  (+{MainGameSupplyPodData.SalvageIron} Iron, +{MainGameSupplyPodData.SalvageMaterials} Materials)";
                salvageBtn.GetComponent<Image>().color = canSalvage ? new Color(0.1f, 0.42f, 0.2f, 1f) : new Color(0.16f, 0.2f, 0.27f, 1f);
            }
            for (int i = 0; i < focusButtons.Length; i++)
            {
                bool blocked = col.IsManifestFocusBlockedByPrinter(MainGameSupplyPodData.AllFocus[i]);
                focusButtons[i].gameObject.SetActive(!blocked);
                focusButtons[i].interactable = !col.EarthDropsPhasedOut && !blocked;
                bool on = !col.EarthDropsPhasedOut && !blocked && MainGameSupplyPodData.AllFocus[i] == col.NextManifestFocus;
                focusButtons[i].GetComponent<Image>().color = on ? new Color(0.62f, 0.42f, 0.06f, 1f) : ButtonNavy;
                focusOutlines[i].effectColor = on ? new Color(Amber.r, Amber.g, Amber.b, 0.95f) : new Color(Cyan.r, Cyan.g, Cyan.b, 0.25f);
            }
            var focusGrid = focusButtons[0].transform.parent.gameObject;
            if (focusGrid.activeSelf == col.EarthDropsPhasedOut) focusGrid.SetActive(!col.EarthDropsPhasedOut);
            focusBlurb.text = col.EarthDropsPhasedOut ? "Earth supply drops have ended." : MainGameSupplyPodData.FocusBlurb(col.NextManifestFocus);
            string foot = col.EarthDropsPhasedOut ? $"The colony supplies itself since Year {col.EarthDropsPhasedOutYear}."
                : $"Next orbital drop lands in {NextDropEta(col)}. The focus can change any time before it lands.";
            if (!string.IsNullOrEmpty(flash) && Time.unscaledTime < flashUntil) foot = "<color=#FFC847>" + flash + "</color>";
            footText.text = foot;
        }

        void OnSalvage()
        {
            var col = LiveColony();
            if (col == null) return;
            col.OrderSupplyPodSalvage(out string msg);
            flash = msg;
            flashUntil = Time.unscaledTime + 5f;
            nextRefresh = 0f;
        }

        void OnFocus(int i)
        {
            var col = LiveColony();
            if (col == null) return;
            col.SetNextManifestFocus(MainGameSupplyPodData.AllFocus[i]);
            flash = null;
            nextRefresh = 0f;
        }

        // ── Build ────────────────────────────────────────────────────────

        void Build()
        {
            var canvasGo = new GameObject("Supply Pod Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1132; // under the FMV comms (1135), the Power advisor (1140) and the pause menu (1400)
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            DontDestroyOnLoad(canvasGo);
            canvasRt = canvasGo.GetComponent<RectTransform>();

            // World plate over the pod (a button: clicking it opens the popup).
            // HGW-390: the floating CARGO POD label lives on its own low canvas, behind the BUILDINGS OFFLINE alert (65),
            // the card hand (480) and the HUD (500), so it can never draw over HUD panels. The chip and popup stay at 1132.
            var plateCanvasGo = new GameObject("Cargo Pod Plate Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var plateCanvas = plateCanvasGo.GetComponent<Canvas>();
            plateCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            plateCanvas.sortingOrder = 40;
            var plateScaler = plateCanvasGo.GetComponent<CanvasScaler>();
            plateScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            plateScaler.referenceResolution = new Vector2(1920f, 1080f);
            plateScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            plateScaler.matchWidthOrHeight = 0.5f;
            DontDestroyOnLoad(plateCanvasGo);
            plateCanvasRt = plateCanvasGo.GetComponent<RectTransform>();
            plate = new GameObject("Cargo Pod Plate", typeof(RectTransform), typeof(Image), typeof(Button));
            plate.transform.SetParent(plateCanvasGo.transform, false);
            plateRt = plate.GetComponent<RectTransform>();
            plateRt.anchorMin = plateRt.anchorMax = new Vector2(0.5f, 0.5f);
            plateRt.pivot = new Vector2(0.5f, 0f);
            plateRt.sizeDelta = new Vector2(196f, 44f);
            plate.GetComponent<Image>().color = PanelNavy;
            AddOutline(plate, new Color(Cyan.r, Cyan.g, Cyan.b, 0.85f), 2f);
            plate.GetComponent<Button>().onClick.AddListener(Open);
            plateText = MakeText(plate.transform, 13f, FontStyles.Normal, Body);
            Fill(plateText.rectTransform, 4f);
            plateText.alignment = TextAlignmentOptions.Center;
            plateText.textWrappingMode = TextWrappingModes.NoWrap;
            plate.SetActive(false);

            // SUPPLY DROP chip: top right, left of the Details panel (clear of it even when Details is expanded).
            chip = new GameObject("Supply Drop Chip", typeof(RectTransform), typeof(Image), typeof(Button));
            chip.transform.SetParent(canvasGo.transform, false);
            var crt = chip.GetComponent<RectTransform>();
            crt.anchorMin = crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(1f, 1f);
            // Lower-right chrome cluster (Brian 2026-12-21): the Details chip moved to the bottom right, so the SUPPLY DROP
            // chip takes the slot under Menu (Esc), right edge -16 (see Update for the expanded-Details case).
            crt.anchoredPosition = new Vector2(-16f, -68f);
            crt.sizeDelta = new Vector2(232f, 42f);
            chip.GetComponent<Image>().color = PanelNavy;
            AddOutline(chip, new Color(Cyan.r, Cyan.g, Cyan.b, 0.7f), 1.5f);
            chip.GetComponent<Button>().onClick.AddListener(() => { if (IsOpen) Close(); else Open(); });
            chipText = MakeText(chip.transform, 13f, FontStyles.Normal, Body);
            Fill(chipText.rectTransform, 4f);
            chipText.alignment = TextAlignmentOptions.Center;
            chipText.textWrappingMode = TextWrappingModes.NoWrap;
            chipText.enableAutoSizing = true;
            chipText.fontSizeMin = 9f;
            chipText.fontSizeMax = 13f;
            chip.SetActive(false);

            // Popup
            popup = new GameObject("Cargo Pod Popup", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            popup.transform.SetParent(canvasGo.transform, false);
            var prt = popup.GetComponent<RectTransform>();
            // Top centre under the resource bar and ship battery strip, clear of the hint strip and cards below.
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 1f);
            prt.pivot = new Vector2(0.5f, 1f);
            prt.anchoredPosition = new Vector2(0f, -(MainGameUiLayout.BannerHeight + 64f));
            prt.sizeDelta = new Vector2(PopupW, 400f);
            popup.GetComponent<Image>().color = PanelNavy;
            AddOutline(popup, new Color(Cyan.r, Cyan.g, Cyan.b, 0.85f), 2f);
            var v = popup.GetComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(10, 10, 10, 12);
            v.spacing = 7f;
            v.childControlHeight = true;
            v.childControlWidth = true;
            v.childForceExpandHeight = false;
            v.childForceExpandWidth = true;
            popup.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var header = Row(popup.transform, 30f, HeaderNavy);
            var title = MakeText(header.transform, 15f, FontStyles.Bold, Cyan);
            title.text = "ORBITAL CARGO POD | <color=#FFC847>EARTH SUPPLY DROP</color>";
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var closeBtn = MakeButton(header.transform, "X", out _, 30f);
            closeBtn.onClick.AddListener(Close);

            podSection = new GameObject("Pod", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            podSection.transform.SetParent(popup.transform, false);
            var pv = podSection.GetComponent<VerticalLayoutGroup>();
            pv.spacing = 6f;
            pv.childControlHeight = true;
            pv.childControlWidth = true;
            pv.childForceExpandHeight = false;
            pv.childForceExpandWidth = true;
            statusText = MakeText(podSection.transform, 15f, FontStyles.Bold, Cyan);
            cratesText = MakeText(podSection.transform, 13f, FontStyles.Normal, Body);
            crewText = MakeText(podSection.transform, 12f, FontStyles.Normal, Body);
            var srow = Row(podSection.transform, 30f, new Color(0f, 0f, 0f, 0f));
            salvageBtn = MakeButton(srow.transform, "SALVAGE POD", out salvageLabel, 300f);
            salvageBtn.onClick.AddListener(OnSalvage);
            var sp = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            sp.transform.SetParent(srow.transform, false);
            sp.GetComponent<LayoutElement>().flexibleWidth = 1f;

            var mh = Row(popup.transform, 24f, HeaderNavy);
            var mt = MakeText(mh.transform, 13f, FontStyles.Bold, Cyan);
            mt.text = "NEXT DROP MANIFEST FOCUS";
            mt.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var grid = new GameObject("Focus", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
            grid.transform.SetParent(popup.transform, false);
            var gl = grid.GetComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2((PopupW - 20f - 8f) / 2f, 28f);
            gl.spacing = new Vector2(8f, 6f);
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gl.constraintCount = 2;
            grid.GetComponent<LayoutElement>().preferredHeight = 3 * 28f + 2 * 6f;
            for (int i = 0; i < focusButtons.Length; i++)
            {
                int k = i;
                var b = MakeButton(grid.transform, MainGameSupplyPodData.FocusName(MainGameSupplyPodData.AllFocus[i]), out _, 0f);
                b.onClick.AddListener(() => OnFocus(k));
                focusButtons[i] = b;
                focusOutlines[i] = AddOutline(b.gameObject, new Color(Cyan.r, Cyan.g, Cyan.b, 0.25f), 1f);
            }
            focusBlurb = MakeText(popup.transform, 13f, FontStyles.Italic, Amber);
            footText = MakeText(popup.transform, 12f, FontStyles.Normal, new Color(0.62f, 0.72f, 0.82f, 1f));
            popup.SetActive(false);
        }

        static GameObject Row(Transform parent, float h, Color bg)
        {
            var row = new GameObject("Row", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            var img = row.GetComponent<Image>();
            img.color = bg;
            img.raycastTarget = bg.a > 0f;
            row.GetComponent<LayoutElement>().preferredHeight = h;
            var hl = row.GetComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(8, 4, 2, 2);
            hl.spacing = 6f;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = true;
            return row;
        }

        static Outline AddOutline(GameObject go, Color c, float d)
        {
            var o = go.AddComponent<Outline>();
            o.effectColor = c;
            o.effectDistance = new Vector2(d, -d);
            return o;
        }

        static void Fill(RectTransform rt, float inset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset * 0.5f);
            rt.offsetMax = new Vector2(-inset, -inset * 0.5f);
        }

        static TextMeshProUGUI MakeText(Transform parent, float size, FontStyles style, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.raycastTarget = false;
            t.richText = true;
            t.textWrappingMode = TextWrappingModes.Normal;
            return t;
        }

        static Button MakeButton(Transform parent, string label, out TextMeshProUGUI text, float w)
        {
            var go = new GameObject("Button " + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = ButtonNavy;
            var le = go.GetComponent<LayoutElement>();
            if (w > 0f) { le.preferredWidth = w; le.minWidth = w; }
            le.preferredHeight = 24f;
            text = MakeText(go.transform, 12f, FontStyles.Bold, Color.white);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            Fill(text.rectTransform, 2f);
            text.text = label;
            return go.GetComponent<Button>();
        }
    }
}
