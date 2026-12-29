using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// HUD camp switcher (Brian 2026-12-18: "I can't find the initial landing zone"). Q/E outside the Planet Map only
    /// cycles local sectors of the current camp, so this top-right panel, just under the Planet Map button, always shows
    /// "CAMP: <name>" and, once 2+ camps are founded, offers one-click "Home: Landing Basin" (at an outpost),
    /// and "Next camp". (HGW-287: the duplicate "Planet Map" button in this box was removed.)
    /// </summary>
    public sealed class MainGameCampSwitcherUI : MonoBehaviour
    {
        static MainGameCampSwitcherUI instance;
        GameObject panel;
        TextMeshProUGUI campLabel, autoLabel, homeLabel, nextLabel, noteLabel;
        GameObject autoButton, homeButton, nextButton;
        TextMeshProUGUI campsCountLabel;
        GameObject expandHint;
        TextMeshProUGUI expandHintLabel;
        Image autoBg;
        static readonly Color AutoOnGreen = new Color(0.14f, 0.48f, 0.30f, 0.96f);
        float nextTick;
        string note = "";
        float noteUntil;

        static readonly Color Navy = new Color(0.05f, 0.10f, 0.20f, 0.94f);
        static readonly Color ButtonNavy = new Color(0.15f, 0.32f, 0.5f, 0.95f);
        static readonly Color Amber = new Color(1f, 0.78f, 0.36f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("MainGameCampSwitcher_Canvas");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameCampSwitcherUI>();
        }

        void Awake()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1340;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            // HUD declutter pass (Brian 2026-12-21: "the screen is getting busy again"): slim single-row bar, instead of the old
            // stacked box floating mid-right at (-424, -190). Its own "Planet Map" button is removed: the top-right
            // Planet Map button under Menu (Esc) is the one Planet Map button.
            panel = new GameObject("CampSwitcher", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            panel.transform.SetParent(transform, false);
            var rt = (RectTransform)panel.transform;
            // Lower-right chrome cluster (Brian 2026-12-21: "Can we move some chrome there?"): docked bottom right,
            // right edge -12, sitting on top of the Planet Map / Details / Hide UI row (row top = timeline 112 + 8 + 34).
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-12f, MainGameUiLayout.LiveCardBottomMargin + 34f + 6f);
            rt.sizeDelta = new Vector2(0f, 36f);
            panel.GetComponent<Image>().color = Navy;
            var h = panel.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(10, 8, 4, 4);
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            var fit = panel.GetComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            campLabel = MakeText(panel.transform, "CampLabel", "CAMP: Landing Basin", 16f, Amber, 28f);
            campLabel.fontStyle = FontStyles.Bold;
            // M78: live "Camps x/6" count in the camp bar (shown once Keep Playing starts the terraform chapter).
            campsCountLabel = MakeText(panel.transform, "CampsCount", "CAMPS 1/6", 15f, new Color(0.62f, 0.95f, 0.70f, 1f), 28f);
            campsCountLabel.fontStyle = FontStyles.Bold;
            FitWidth(campsCountLabel, 8f);
            // M78: one-line discoverability hint above the camp bar until the first outpost is founded.
            expandHint = new GameObject("ExpandHint", typeof(RectTransform), typeof(Image));
            expandHint.transform.SetParent(transform, false);
            var hrt = (RectTransform)expandHint.transform;
            hrt.anchorMin = hrt.anchorMax = new Vector2(1f, 0f);
            hrt.pivot = new Vector2(1f, 0f);
            hrt.anchoredPosition = new Vector2(-12f, MainGameUiLayout.LiveCardBottomMargin + 34f + 6f + 36f + 4f);
            hrt.sizeDelta = new Vector2(470f, 28f);
            expandHint.GetComponent<Image>().color = Navy;
            expandHint.GetComponent<Image>().raycastTarget = false;
            expandHintLabel = MakeText(expandHint.transform, "ExpandHintLabel", "Open Planet Map to scout and found a second camp.", 14f, Color.white, 24f);
            var hlrt = expandHintLabel.rectTransform;
            hlrt.anchorMin = Vector2.zero; hlrt.anchorMax = Vector2.one; hlrt.offsetMin = Vector2.zero; hlrt.offsetMax = Vector2.zero;
            expandHint.SetActive(false);
            autoButton = MakeButton(panel.transform, "AutoCampButton", "AUTO: OFF", ToggleAuto, out autoLabel);
            autoBg = autoButton.GetComponent<Image>();
            FitButton(autoButton, autoLabel);
            var ale = autoButton.GetComponent<LayoutElement>();
            if (ale != null) { ale.minWidth = 108f; ale.preferredWidth = 114f; }
            homeButton = MakeButton(panel.transform, "HomeCampButton", "Home", GoHome, out homeLabel);
            nextButton = MakeButton(panel.transform, "NextCampButton", "Next camp >", NextCamp, out nextLabel);
            noteLabel = MakeText(panel.transform, "CampNote", "", 14f, new Color(1f, 0.6f, 0.5f, 1f), 28f);
            panel.AddComponent<MainGameCampSwitcherDrag>();
            panel.SetActive(false);
        }

        static TextMeshProUGUI MakeText(Transform parent, string name, string text, float size, Color color, float height)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = height;
            le.preferredWidth = t.GetPreferredValues(text).x + 4f;
            return t;
        }

        static GameObject MakeButton(Transform parent, string name, string text, UnityEngine.Events.UnityAction onClick, out TextMeshProUGUI label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = ButtonNavy;
            go.GetComponent<Button>().onClick.AddListener(onClick);
            var ble = go.GetComponent<LayoutElement>();
            ble.preferredHeight = 28f;
            ble.minWidth = 64f;
            label = MakeText(go.transform, "Label", text, 16f, Color.white, 32f);
            label.fontStyle = FontStyles.Bold;
            var lrt = label.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            return go;
        }

        void Update()
        {
            if (Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + 0.25f;
            var ctrl = MainGameController.Instance;
            var c = ctrl != null ? ctrl.Colony : null;
            bool show = MainGameController.IsActive && c != null && c.TerraformChapterActive && !c.ContractCancelled
                        && !MainGamePlanetMapUI.IsShowing && !MainGameShipView3D.IsOpen && !MainGameStarshipInteriorUI.IsOpen
                        && !BuildingInteriorView.IsOpen // HGW-329: the bottom-right camp bar covered the interior EXIT button
                        && !MainMenuUI.IsOpen;
            if (panel.activeSelf != show) panel.SetActive(show);
            if (!show)
            {
                if (expandHint != null && expandHint.activeSelf) expandHint.SetActive(false);
                return;
            }

            int active = c.ActiveCampIndex;
            string name = c.ActiveCamp.Def.Name;
            bool isAuto = c.IsCampAutoMode(active);
            string want = name + (active == 0 ? " (Home)" : "");
            if (campLabel.text != want) { campLabel.text = want; FitWidth(campLabel, 0f); }
            if (autoButton != null)
            {
                string at = isAuto ? "AUTO: ON" : "AUTO: OFF";
                if (autoLabel.text != at) { autoLabel.text = at; FitButton(autoButton, autoLabel); }
                if (autoBg != null) autoBg.color = isAuto ? AutoOnGreen : ButtonNavy;
            }

            int founded = 0;
            foreach (var s in c.PlanetSectors) if (s.Founded) founded++;
            bool multi = founded >= 2;
            if (campsCountLabel != null)
            {
                string ct = $"CAMPS {founded}/{MainGameColony.MaxPlanetCamps}";
                if (campsCountLabel.text != ct) { campsCountLabel.text = ct; FitWidth(campsCountLabel, 0f); }
            }
            if (expandHint != null)
            {
                // HGW-407: only once the Pressurized Rover is researched, when a second camp is the next goal.
                bool hintOn = founded < 2 && c.Research != null && c.Research.IsUnlocked(MainGameResearchId.PressurizedRover);
                if (expandHint.activeSelf != hintOn) expandHint.SetActive(hintOn);
                if (hintOn)
                {
                    var hrt2 = (RectTransform)expandHint.transform;
                    float hy = MainGameUiLayout.LiveCardBottomMargin + 34f + 6f + 36f + 4f;
                    var prt2 = (RectTransform)panel.transform;
                    hrt2.anchoredPosition = new Vector2(prt2.anchoredPosition.x, hy);
                }
            }
            bool wantHome = multi && active != 0;
            if (homeButton.activeSelf != wantHome) homeButton.SetActive(wantHome);
            if (wantHome) FitButton(homeButton, homeLabel);
            if (nextButton.activeSelf != multi) nextButton.SetActive(multi);
            if (multi)
            {
                int nx = NextFounded(c, active);
                string nt = nx >= 0 ? "Next: " + c.PlanetSectors[nx].Def.Name + " >" : "Next >";
                if (nextLabel.text != nt) { nextLabel.text = nt; FitButton(nextButton, nextLabel); }
            }
            string crisisSummary = "";
            bool hasRemoteCrisis = multi && c.AnyRemoteSiteHasCrisis(out _, out crisisSummary);
            bool noteOn = (note.Length > 0 && Time.unscaledTime < noteUntil) || hasRemoteCrisis;
            string shownNote = (note.Length > 0 && Time.unscaledTime < noteUntil) ? note : (hasRemoteCrisis ? "ALERT · " + crisisSummary : "");
            if (noteLabel.gameObject.activeSelf != noteOn) noteLabel.gameObject.SetActive(noteOn);
            if (noteOn && noteLabel.text != shownNote) { noteLabel.text = MainGameUiText.SanitizeForTmp(shownNote); FitWidth(noteLabel, 0f); }
        }

        /// <summary>Row layout: size a label (or a button, via its child label) to its text.</summary>
        static void FitWidth(TextMeshProUGUI t, float minWidth)
        {
            if (t == null) return;
            var le = t.GetComponent<LayoutElement>();
            if (le == null) return;
            le.preferredWidth = Mathf.Max(minWidth, t.GetPreferredValues(t.text).x + 20f);
        }

        static void FitButton(GameObject button, TextMeshProUGUI label)
        {
            if (button == null || label == null) return;
            var le = button.GetComponent<LayoutElement>();
            if (le == null) return;
            le.preferredWidth = Mathf.Max(110f, label.GetPreferredValues(label.text).x + 22f);
        }

        static int NextFounded(MainGameColony c, int from)
        {
            int n = c.PlanetSectors.Count;
            for (int k = 1; k <= n; k++)
            {
                int i = (from + k) % n;
                if (i != from && c.PlanetSectors[i].Founded) return i;
            }
            return -1;
        }

        void ToggleAuto()
        {
            var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (c == null) return;
            c.ToggleCampAutoMode(c.ActiveCampIndex, out string msg);
            if (!string.IsNullOrEmpty(msg)) ShowNote(msg);
            nextTick = 0f;
        }

        void GoHome() => Switch(0);

        void NextCamp()
        {
            var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (c == null) return;
            int from = c.ActiveCampIndex;
            int n = c.PlanetSectors.Count;
            string lastWhy = "";
            for (int k = 1; k <= n; k++)
            {
                int i = (from + k) % n;
                if (i == from || !c.PlanetSectors[i].Founded) continue;
                string why = c.WhyCannotSwitchTo(i);
                if (why.Length == 0) { Switch(i); return; }
                lastWhy = c.PlanetSectors[i].Def.Name + ": " + why;
            }
            ShowNote(lastWhy.Length > 0 ? lastWhy : "No other founded camp.");
        }

        void Switch(int index)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return;
            if (!ctrl.SwitchToCamp(index, out string why)) ShowNote(why);
        }

        void ShowNote(string text)
        {
            note = MainGameUiText.SanitizeForTmp(text ?? "");
            noteUntil = Time.unscaledTime + 5f;
            nextTick = 0f;
        }
    }

    /// <summary>
    /// Lets the player drag the camp switching box (Brian 2026-12-20: "Just do the camp switching box.").
    /// Grab the "CAMP:" title or any empty part of the box and drag. Buttons keep their normal clicks: a drag only
    /// starts after the pointer moves past the EventSystem drag threshold, and a drag cancels the pending click.
    /// The box stays fully on screen. The camp switcher never repositions the box itself, so a drag is kept.
    /// </summary>
    public sealed class MainGameCampSwitcherDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        /// <summary>True while the player is dragging the camp switching box.</summary>
        public static bool IsDragging { get; private set; }

        RectTransform rt;
        RectTransform parent;
        Vector2 grabOffset;
        bool dragging;

        void Awake()
        {
            rt = (RectTransform)transform;
            parent = rt.parent as RectTransform;
        }

        bool PointerInParent(PointerEventData e, out Vector2 local)
        {
            local = Vector2.zero;
            return parent != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                parent, e.position, e.pressEventCamera, out local);
        }

        Vector2 PivotInParent() => parent.InverseTransformPoint(rt.position);

        public void OnBeginDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            if (!PointerInParent(e, out var local)) return;
            grabOffset = PivotInParent() - local;
            dragging = true;
            IsDragging = true;
        }

        public void OnDrag(PointerEventData e)
        {
            if (!dragging) return;
            if (!PointerInParent(e, out var local)) return;
            rt.anchoredPosition += (local + grabOffset) - PivotInParent();
            ClampToParent();
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!dragging) return;
            dragging = false;
            IsDragging = false;
            ClampToParent();
        }

        void OnDisable()
        {
            if (!dragging) return;
            dragging = false;
            IsDragging = false;
        }

        void LateUpdate()
        {
            // t1484u: ride on top of the Planet Map / Details / Hide UI row, which follows the cards and the auto-hide timeline.
            if (rt != null)
            {
                float wantY = MainGameUiLayout.LiveCardBottomMargin + 34f + 6f;
                if (!Mathf.Approximately(rt.anchoredPosition.y, wantY))
                    rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, wantY);
            }
            // Keep the box on screen if the window or the box size changes (buttons appear or disappear).
            ClampToParent();
        }

        void ClampToParent()
        {
            if (parent == null || rt == null) return;
            var b = RectTransformUtility.CalculateRelativeRectTransformBounds(parent, rt);
            Rect pr = parent.rect;
            Vector2 shift = Vector2.zero;
            if (b.size.x >= pr.width) shift.x = pr.center.x - b.center.x;
            else if (b.min.x < pr.xMin) shift.x = pr.xMin - (float)b.min.x;
            else if (b.max.x > pr.xMax) shift.x = pr.xMax - (float)b.max.x;
            if (b.size.y >= pr.height) shift.y = pr.center.y - b.center.y;
            else if (b.min.y < pr.yMin) shift.y = pr.yMin - (float)b.min.y;
            else if (b.max.y > pr.yMax) shift.y = pr.yMax - (float)b.max.y;
            if (shift.sqrMagnitude > 0.0001f) rt.anchoredPosition += shift;
        }
    }
}
