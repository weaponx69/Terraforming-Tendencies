using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>HGW-409: faster Globe speeds and longer skips on the long-step simulator.</summary>
    public sealed partial class MainGamePlanetMapUI
    {
        int longSpeed = -1; // -1 = the ordinary speeds
        double longSpeedOwed;

        bool LongSpeedOn => MainGameLongStepData.Enabled && longSpeed >= 0 && !prologueMode;

        static int LongSpeedsOpen(MainGameColony c)
        {
            int n = 0;
            if (!MainGameLongStepData.Enabled || c == null) return 0;
            foreach (var s in MainGameLongStepData.FastSpeeds) if (c.CurrentEra >= s.from) n++;
            return n;
        }

        /// <summary>The top speed button steps up through the faster speeds each time it is pressed.</summary>
        void PressGeoscapeSpeed(int idx)
        {
            if (idx == 2 && geoscapeSpeedIdx == 2 && !prologueMode)
            {
                int open = LongSpeedsOpen(Colony);
                if (open > 0) { SetLongSpeed(longSpeed + 1 >= open ? -1 : longSpeed + 1); return; }
            }
            longSpeed = -1;
            SetGeoscapeSpeed(idx);
        }

        public void SetLongSpeed(int idx)
        {
            longSpeed = MainGameLongStepData.Enabled ? Mathf.Clamp(idx, -1, MainGameLongStepData.FastSpeeds.Length - 1) : -1;
            longSpeedOwed = 0;
            if (longSpeed >= 0) geoscapeSpeedIdx = 2;
            RefreshGeoscapeUi(Colony);
        }

        /// <summary>Raises the Globe speed to the one the mission suggests; never lowers a faster choice.</summary>
        public void GuideFastForward(int idx)
        {
            int open = LongSpeedsOpen(Colony);
            if (open <= 0) return;
            idx = Mathf.Clamp(idx, 0, open - 1);
            if (idx > longSpeed) SetLongSpeed(idx);
        }

        bool AdvanceLongSpeed(MainGameColony c, float dt, out MainGameGeoscapeEvent evt)
        {
            evt = default;
            longSpeedOwed += dt * (double)MainGameLongStepData.FastSpeeds[longSpeed].daysPerSec;
            // Batch the work into about ten steps a second.
            if (longSpeedOwed < MainGameLongStepData.FastSpeeds[longSpeed].daysPerSec * 0.1) return true;
            double days = longSpeedOwed;
            longSpeedOwed = 0;
            return c.AdvanceGeoscapeLong(days, out evt);
        }

        void RefreshLongSpeedUi(MainGameColony c)
        {
            if (geoscapeSpeedBtns[2] == null) return;
            var lbl = geoscapeSpeedBtns[2].GetComponentInChildren<TextMeshProUGUI>();
            if (lbl == null) return;
            int open = LongSpeedsOpen(c);
            if (longSpeed >= open) longSpeed = open - 1;
            if (LongSpeedOn)
            {
                string l = MainGameLongStepData.FastSpeeds[longSpeed].label;
                lbl.enableAutoSizing = true; lbl.fontSizeMin = 9f; lbl.fontSizeMax = 20f;
                lbl.text = l.Replace(" ", "\n");
                if (speedCaption != null) speedCaption.text = l.ToUpperInvariant();
            }
            else
            {
                lbl.text = GeoscapeSpeedLabels[2];
                if (speedCaption != null) speedCaption.text = open > 0 && geoscapeSpeedIdx == 2 ? "PRESS 20x FOR FASTER" : "SPEED";
            }
            if (speedCaption != null) { speedCaption.enableAutoSizing = true; speedCaption.fontSizeMin = 9f; speedCaption.fontSizeMax = 14f; }
        }

        float MapSkipYears(int slot) => MainGameLongStepData.RealisticSkip(Colony != null ? Colony.CurrentEra : MarsEra.FrontierLanding, slot);

        void RefreshLongSkipLabels()
        {
            var c = Colony;
            if (c == null || mapTimeSkipButtons.Count == 0) return;
            var btn = mapTimeSkipButtons[0];
            var lbl = btn != null ? btn.GetComponentInChildren<TextMeshProUGUI>() : null;
            if (lbl == null) return;
            string want = MainGameUiText.SanitizeForTmp(c.NextMissionAdvanceLabel());
            if (lbl.text != want) lbl.text = want;
        }

        void BuildLongSkipButtons(Transform pbox)
        {
            // HGW-414: XCOM 2-style Mission-Driven Time Progression — single prominent Mission Advance button
            // replacing arbitrary +10/+20/+100/+1,000 Yr manual skip buttons.
            mapTimeSkipButtons.Clear();
            var ne = MakeButton(pbox, "PlanetMap Mission Advance Button", "ADVANCE TO NEXT MISSION EVENT",
                new Vector2(0.5f, 0.5f), new Vector2(0f, 263f), new Vector2(590f, 34f),
                new Color(0.16f, 0.42f, 0.62f, 1f), RunMissionAdvance, 14f, out var nt);
            nt.enableAutoSizing = true; nt.fontSizeMin = 10f; nt.fontSizeMax = 15f;
            mapTimeSkipButtons.Add(ne);
        }
        TextMeshProUGUI cleanProjectsMaterials;
        bool cleanMissionLabelStyle;
        readonly Vector3[] projectsLayoutCorners = new Vector3[4];

        static Camera LayoutCanvasCamera(Transform t)
        {
            var cv = t.GetComponentInParent<Canvas>();
            if (cv == null) return null;
            cv = cv.rootCanvas;
            return cv.renderMode == RenderMode.ScreenSpaceOverlay ? null : cv.worldCamera;
        }

        static void SetProjectsChild(Transform t, float y, float w, float h)
        {
            var rt = t as RectTransform;
            if (rt == null) return;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>Keeps the clean Globe's Projects drawer below the Objective Box as that box grows or shrinks.</summary>
        void FitCleanProjectsPanel()
        {
            if (!clean || projectsBox == null || !projectsBox.activeInHierarchy || projectsContent == null) return;
            var pr = (RectTransform)projectsBox.transform;
            var parent = pr.parent as RectTransform;
            if (parent == null) return;

            float height = pr.rect.height;
            if (MainGameObjectiveBoxUI.TryGetVisibleBounds(out Vector3 bottomLeft, out _))
            {
                var objective = MainGameObjectiveBoxUI.BoxRect;
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(LayoutCanvasCamera(objective), bottomLeft);
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, LayoutCanvasCamera(parent), out Vector2 local))
                {
                    pr.GetWorldCorners(projectsLayoutCorners);
                    float bottom = parent.InverseTransformPoint(projectsLayoutCorners[0]).y;
                    float top = Mathf.Min(parent.rect.yMax - 9f, local.y - 9f);
                    float wanted = Mathf.Clamp(top - bottom, 240f, 860f + Mathf.Max(0f, parent.rect.height - 1080f));
                    if (Mathf.Abs(wanted - height) > 0.25f)
                    {
                        pr.sizeDelta = new Vector2(pr.sizeDelta.x, wanted);
                        height = wanted;
                    }
                }
            }

            var background = projectsBox.GetComponent<Image>();
            if (background != null && background.color.a < 1f)
            {
                var color = background.color;
                color.a = 1f;
                background.color = color;
            }

            float half = height * 0.5f;
            var title = pr.Find("Projects Title");
            SetProjectsChild(title, half - 10f - 18f, 500f, 36f);

            if (cleanProjectsMaterials == null)
            {
                cleanProjectsMaterials = Label(pr, "Projects Materials", "", 14f, FontStyles.Normal,
                    Vector2.zero, new Vector2(590f, 22f), TextAlignmentOptions.MidlineLeft);
                cleanProjectsMaterials.color = projectsHeader.color;
                var c = Colony;
                if (c != null)
                    cleanProjectsMaterials.text = MainGameUiText.SanitizeForTmp($"Materials here: {c.GetStock(MainGameResourceId.Minerals)}");
            }

            bool terraform = Colony != null && Colony.TerraformChapterActive;
            float headerH = Colony != null && Colony.TerraformChapterActive ? 25f : 48f;
            float cursor = 54f;
            SetProjectsChild(projectsHeader.transform, half - cursor - headerH * 0.5f, 590f, headerH);
            projectsHeader.textWrappingMode = TextWrappingModes.Normal;
            projectsHeader.alignment = TextAlignmentOptions.MidlineLeft;
            projectsHeader.lineSpacing = 3f;
            projectsHeader.paragraphSpacing = 5f;
            cursor += headerH + 4f;
            cleanProjectsMaterials.gameObject.SetActive(terraform);
            if (terraform)
            {
                cleanProjectsMaterials.textWrappingMode = TextWrappingModes.NoWrap;
                SetProjectsChild(cleanProjectsMaterials.transform, half - cursor - 11f, 590f, 22f);
                cursor += 22f + 8f;
            }
            else cursor += 4f;

            const float advanceH = 74f;
            foreach (var button in mapTimeSkipButtons)
            {
                if (button == null) continue;
                SetProjectsChild(button.transform, half - cursor - advanceH * 0.5f, 590f, advanceH);
                var label = button.GetComponentInChildren<TextMeshProUGUI>();
                if (label != null)
                {
                    label.enableAutoSizing = false;
                    label.fontSize = 22f;
                    label.lineSpacing = 2f;
                    label.textWrappingMode = TextWrappingModes.Normal;
                    label.overflowMode = TextOverflowModes.Overflow;
                }
            }
            cursor += advanceH + 10f;

            float footerTop = 10f + 44f;
            if (tradeButton != null) SetProjectsChild(tradeButton.transform, -half + 10f + 22f, 590f, 44f);
            if (charterLawButton != null) SetProjectsChild(charterLawButton.transform, -half + 10f + 22f, 590f, 44f);

            float viewH = Mathf.Max(40f, height - cursor - footerTop - 10f);
            SetProjectsChild(projectsContent.parent, half - cursor - viewH * 0.5f, 600f, viewH);
            RefreshLongSkipLabels();
        }

    }
}
