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
    /// "Next camp" and "Planet Map".
    /// </summary>
    public sealed class MainGameCampSwitcherUI : MonoBehaviour
    {
        static MainGameCampSwitcherUI instance;
        GameObject panel;
        TextMeshProUGUI campLabel, homeLabel, nextLabel, noteLabel;
        GameObject homeButton, nextButton, mapButton;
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

            panel = new GameObject("CampSwitcher", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            panel.transform.SetParent(transform, false);
            var rt = (RectTransform)panel.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            // Fix #7 (Brian 2026-12-19: camp selector sitting on top of other HUD elements). At (-16, -116) this panel sat
            // directly on the collapsed Details chip (top right, y -(BannerHeight + 12) = -104, 156 x 40, ends at -144), and
            // with 2+ camps it also reached the BUILDINGS OFFLINE list (y -250). New slot: left of the right-hand column,
            // right edge at -424 (left of the expanded Details panel at -316 and the 400-wide BUILDINGS OFFLINE list at -416),
            // top at -190 (below the SUPPLY DROP chip, which ends at -146, and the battery readout, which reaches about
            // -178 for its three lines and gets wider and taller on a battery alert).
            rt.anchoredPosition = new Vector2(-424f, -190f);
            rt.sizeDelta = new Vector2(300f, 0f);
            panel.GetComponent<Image>().color = Navy;
            var v = panel.GetComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(8, 8, 6, 8);
            v.spacing = 5f;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            var fit = panel.GetComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            campLabel = MakeText(panel.transform, "CampLabel", "CAMP: Landing Basin", 18f, Amber, 28f);
            campLabel.fontStyle = FontStyles.Bold;
            homeButton = MakeButton(panel.transform, "HomeCampButton", "Home: Landing Basin", GoHome, out homeLabel);
            nextButton = MakeButton(panel.transform, "NextCampButton", "Next camp >", NextCamp, out nextLabel);
            mapButton = MakeButton(panel.transform, "CampPlanetMapButton", "Planet Map", () => MainGamePlanetMapUI.Open(), out _);
            noteLabel = MakeText(panel.transform, "CampNote", "", 14f, new Color(1f, 0.6f, 0.5f, 1f), 22f);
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
            go.GetComponent<LayoutElement>().preferredHeight = height;
            return t;
        }

        static GameObject MakeButton(Transform parent, string name, string text, UnityEngine.Events.UnityAction onClick, out TextMeshProUGUI label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = ButtonNavy;
            go.GetComponent<Button>().onClick.AddListener(onClick);
            go.GetComponent<LayoutElement>().preferredHeight = 32f;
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
                        && !MainMenuUI.IsOpen;
            if (panel.activeSelf != show) panel.SetActive(show);
            if (!show) return;

            int active = c.ActiveCampIndex;
            string name = c.ActiveCamp.Def.Name;
            string want = "CAMP: " + name + (active == 0 ? " (Home)" : "");
            if (campLabel.text != want) campLabel.text = want;

            int founded = 0;
            foreach (var s in c.PlanetSectors) if (s.Founded) founded++;
            bool multi = founded >= 2;
            bool wantHome = multi && active != 0;
            if (homeButton.activeSelf != wantHome) homeButton.SetActive(wantHome);
            if (nextButton.activeSelf != multi) nextButton.SetActive(multi);
            if (mapButton.activeSelf != multi) mapButton.SetActive(multi);
            if (multi)
            {
                int nx = NextFounded(c, active);
                string nt = nx >= 0 ? "Next camp: " + c.PlanetSectors[nx].Def.Name + " >" : "Next camp >";
                if (nextLabel.text != nt) nextLabel.text = nt;
            }
            string crisisSummary = "";
            bool hasRemoteCrisis = multi && c.AnyRemoteSiteHasCrisis(out _, out crisisSummary);
            bool noteOn = (note.Length > 0 && Time.unscaledTime < noteUntil) || hasRemoteCrisis;
            string shownNote = (note.Length > 0 && Time.unscaledTime < noteUntil) ? note : (hasRemoteCrisis ? "ALERT · " + crisisSummary : "");
            if (noteLabel.gameObject.activeSelf != noteOn) noteLabel.gameObject.SetActive(noteOn);
            if (noteOn && noteLabel.text != shownNote) noteLabel.text = MainGameUiText.SanitizeForTmp(shownNote);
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
