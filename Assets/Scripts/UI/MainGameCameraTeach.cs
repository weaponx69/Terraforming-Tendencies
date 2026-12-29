using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GameDevTV.RTS.MainGame;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// First-run camera teaching (Brian t406u, 2026-12-10): right after the opening briefing is dismissed, a small bar
    /// teaches the two main camera controls. Each prompt completes when the player really does it (a real middle-mouse
    /// drag, a real right-mouse look drag, reported by PlayerInput). UI and onboarding only: no sim or balance effect.
    /// </summary>
    public class MainGameCameraTeach : MonoBehaviour
    {
        public const string PanText = "CONTROLS 1 of 6 - PAN THE MAP: hold the MIDDLE mouse button (the wheel) and drag. (W A S D or the arrow keys also move the view.)";
        public const string LookText = "CONTROLS 2 of 6 - LOOK AROUND: hold the RIGHT mouse button and drag.";
        public const string TimeText = "CONTROLS 3 of 6 - RUN TIME: hold the LEFT mouse on the timeline bar at the bottom of the screen, to the right of NOW, to let the days pass. The HOLD SPEED buttons above the bar set how fast. Let go to stop. (Holding Space runs at the HOLD SPEED you picked; 1-4 also work.)";
        public const string ZoomText = "CONTROLS 4 of 6 - ZOOM: scroll the mouse wheel. Scroll up zooms in, scroll down zooms out.";
        public const string SelectText = "CONTROLS 5 of 6 - SELECT: LEFT-click a colonist, a building or the Starship to select it.";
        public const string BuildText = "CONTROLS 6 of 6 - BUILD: click the Ice Aquifer card in your hand at the bottom left, then LEFT-click a lit pad beside the ice to place it. (Other cards work the same way.)";
        public const string ArrowText = "v  v  HOLD THE TIMELINE HERE  v  v";
        public const string DoneText = "Nice. You know the basics: pan with the middle mouse, look with the right mouse, run time from the bottom timeline, zoom with the wheel, click to select, and play a card to build.";
        const float PanDragPixels = 120f;
        const int ZoomTicksNeeded = 3;

        enum Lesson { None, Pan, Look, Time, Zoom, Select, Build, Final }

        static bool panDone;
        static bool lookDone;
        static bool timeDone;
        static bool zoomDone;
        static bool selectDone;
        static bool buildDone;
        static bool skipped;
        static float panAccum;
        static int zoomTicks;
        static float doneShownUntil = -1f;
        static Lesson current = Lesson.None;

        GameObject panel;
        TextMeshProUGUI label;
        Button skipButton;

        public static bool AllDone => (panDone && lookDone && timeDone && zoomDone && selectDone && buildDone) || skipped;
        public static bool TimeDone => timeDone;
        public static bool PanDone => panDone;
        public static bool LookDone => lookDone;

        /// <summary>Real middle-mouse drag movement this frame (pixels). Counts only while the pan lesson is up.</summary>
        public static void NoteMiddleDrag(float pixels)
        {
            if (current != Lesson.Pan) return;
            panAccum += pixels;
            if (panAccum >= PanDragPixels) panDone = true;
        }

        /// <summary>A real right-mouse look drag has engaged. Counts only while the look lesson is up.</summary>
        public static void NoteRightLook()
        {
            if (current == Lesson.Look) lookDone = true;
        }

        /// <summary>The player really held the bottom timeline and the clock ran (MainGameTimelineUI). Counts only on the time lesson.</summary>
        public static void NoteTimelineHold()
        {
            if (current == Lesson.Time) timeDone = true;
        }

        /// <summary>A real mouse-wheel zoom tick (PlayerInput.HandleZooming). Counts only on the zoom lesson.</summary>
        public static void NoteZoomScroll()
        {
            if (current != Lesson.Zoom) return;
            if (++zoomTicks >= ZoomTicksNeeded) zoomDone = true;
        }

        /// <summary>A real left-click selected a colonist, building or ship (PlayerInput.HandleLeftClick). Counts only on the select lesson.</summary>
        public static void NoteSelect()
        {
            if (current == Lesson.Select) selectDone = true;
        }

        /// <summary>A card building was really placed (PlayerInput placement). Counts only on the build lesson.</summary>
        public static void NoteBuildPlaced()
        {
            if (current == Lesson.Build) buildDone = true;
        }

        GameObject arrow;
        TextMeshProUGUI arrowLabel;

        public void Build()
        {
            var rt = GetComponent<RectTransform>();
            if (rt == null) rt = gameObject.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            panel = new GameObject("CameraTeachBar", typeof(RectTransform));
            panel.transform.SetParent(transform, false);
            var bg = panel.AddComponent<Image>();
            bg.color = new Color(0.04f, 0.09f, 0.20f, 0.90f);
            bg.raycastTarget = false;
            var prt = panel.GetComponent<RectTransform>();
            // t559u: docked just under the resource banner on the left, compact, instead of floating mid-map.
            prt.anchorMin = prt.anchorMax = new Vector2(0f, 1f);
            prt.pivot = new Vector2(0f, 1f);
            prt.anchoredPosition = new Vector2(14f, -(MainGameUiLayout.BannerHeight + 16f));
            prt.sizeDelta = new Vector2(720f, 52f);

            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(panel.transform, false);
            label = textGo.AddComponent<TextMeshProUGUI>();
            label.fontSize = 15f;
            label.fontStyle = FontStyles.Bold;
            label.color = new Color(1f, 0.96f, 0.45f, 1f);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            var lrt = label.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(12f, 4f);
            lrt.offsetMax = new Vector2(-74f, -4f);

            var btnGo = new GameObject("SkipButton", typeof(RectTransform));
            btnGo.transform.SetParent(panel.transform, false);
            var img = btnGo.AddComponent<Image>();
            img.color = new Color(0.12f, 0.42f, 0.62f, 0.98f);
            skipButton = btnGo.AddComponent<Button>();
            skipButton.onClick.AddListener(() => skipped = true);
            var brt = btnGo.GetComponent<RectTransform>();
            brt.anchorMin = brt.anchorMax = new Vector2(1f, 0.5f);
            brt.pivot = new Vector2(1f, 0.5f);
            brt.anchoredPosition = new Vector2(-8f, 0f);
            brt.sizeDelta = new Vector2(58f, 26f);
            var bt = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            bt.transform.SetParent(btnGo.transform, false);
            bt.text = "Skip";
            bt.fontSize = 15f;
            bt.alignment = TextAlignmentOptions.Center;
            bt.color = Color.white;
            bt.raycastTarget = false;
            var btr = bt.rectTransform;
            btr.anchorMin = Vector2.zero;
            btr.anchorMax = Vector2.one;
            btr.offsetMin = btr.offsetMax = Vector2.zero;
            panel.SetActive(false);

            // Arrow strip just above the bottom timeline (step 3 only).
            arrow = new GameObject("TimelineArrow", typeof(RectTransform));
            arrow.transform.SetParent(transform, false);
            var abg = arrow.AddComponent<Image>();
            abg.color = new Color(0.02f, 0.04f, 0.08f, 0.92f);
            abg.raycastTarget = false;
            var art = arrow.GetComponent<RectTransform>();
            art.anchorMin = art.anchorMax = new Vector2(0.5f, 0f);
            art.pivot = new Vector2(0.5f, 0f);
            art.anchoredPosition = new Vector2(0f, MainGameUiLayout.TimelineStripHeight + 4f);
            art.sizeDelta = new Vector2(380f, 26f);
            var agoText = new GameObject("Text", typeof(RectTransform));
            agoText.transform.SetParent(arrow.transform, false);
            arrowLabel = agoText.AddComponent<TextMeshProUGUI>();
            arrowLabel.fontSize = 16f;
            arrowLabel.fontStyle = FontStyles.Bold;
            arrowLabel.color = new Color(1f, 0.96f, 0.45f, 1f);
            arrowLabel.alignment = TextAlignmentOptions.Center;
            arrowLabel.raycastTarget = false;
            arrowLabel.text = MainGameUiText.SanitizeForTmp(ArrowText);
            var alr = arrowLabel.rectTransform;
            alr.anchorMin = Vector2.zero;
            alr.anchorMax = Vector2.one;
            alr.offsetMin = alr.offsetMax = Vector2.zero;
            arrow.SetActive(false);
        }

        void Update()
        {
            current = PickLesson(out string text);
            bool show = current != Lesson.None;
            bool onTime = current == Lesson.Time;
            if (arrow != null)
            {
                if (arrow.activeSelf != onTime) arrow.SetActive(onTime);
                if (onTime && arrowLabel != null)
                {
                    var c = arrowLabel.color;
                    c.a = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f));
                    arrowLabel.color = c;
                }
            }
            if (panel != null && panel.activeSelf != show) panel.SetActive(show);
            if (show && panel != null)
            {
                // HGW-407: sit under the comms panel or the Objective Box instead of behind them.
                var prt = (RectTransform)panel.transform;
                var parent = prt.parent as RectTransform;
                float top = -(MainGameUiLayout.BannerHeight + 16f);
                if (parent != null)
                {
                    if (MainGameObjectiveBoxUI.TryGetVisibleBounds(out Vector3 ob, out _))
                        top = Mathf.Min(top, parent.InverseTransformPoint(ob).y - parent.rect.yMax - 10f);
                    if (MainGameFmvCommsUI.TryGetPanelBottom(out Vector3 fb))
                        top = Mathf.Min(top, parent.InverseTransformPoint(fb).y - parent.rect.yMax - 10f);
                }
                if (Mathf.Abs(prt.anchoredPosition.y - top) > 0.01f)
                    prt.anchoredPosition = new Vector2(prt.anchoredPosition.x, top);
            }
            if (show && label != null)
            {
                string t = MainGameUiText.SanitizeForTmp(text);
                if (label.text != t)
                {
                    label.text = t;
                    // HGW-407 pass 2: grow the bar to fit every line instead of cutting the text off.
                    var bar = (RectTransform)panel.transform;
                    float need = label.GetPreferredValues(t, bar.sizeDelta.x - 86f, 0f).y + 14f;
                    bar.sizeDelta = new Vector2(bar.sizeDelta.x, Mathf.Max(52f, Mathf.Ceil(need)));
                }
            }
        }

        /// <summary>
        /// Which lesson shows now. Camera, time, zoom and select lessons run in order during the Find-ice step. The build lesson
        /// appears only when the quest asks for a build (step 1, Ice Aquifer), ahead of any lesson not yet done. After the
        /// build, the closing line shows once for 4 s.
        /// </summary>
        Lesson PickLesson(out string text)
        {
            text = "";
            if (skipped || !MainGameController.IsActive) return Lesson.None;
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (colony == null) return Lesson.None;
            var hud = MainGameHUD.Instance;
            if (hud == null || hud.BriefingBlocksClicks) return Lesson.None;
            if (PauseMenuUI.IsOpen || MainMenuUI.IsOpen) return Lesson.None;

            int step = colony.MainGameStep;
            if (buildDone)
            {
                if (doneShownUntil < 0f) doneShownUntil = Time.unscaledTime + 8f;
                if (Time.unscaledTime > doneShownUntil) return Lesson.None;
                text = DoneText;
                return Lesson.Final;
            }
            if (step == 1) { text = BuildText; return Lesson.Build; }
            if (step != 0) return Lesson.None;
            if (!panDone) { text = PanText; return Lesson.Pan; }
            if (!lookDone) { text = LookText; return Lesson.Look; }
            if (!timeDone) { text = TimeText; return Lesson.Time; }
            if (!zoomDone) { text = ZoomText; return Lesson.Zoom; }
            if (!selectDone) { text = SelectText; return Lesson.Select; }
            return Lesson.None; // all five done: wait for the quest to ask for a build
        }
    }
}
