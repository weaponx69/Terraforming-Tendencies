using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Brian t730u/t737u (2026-12-16): yellow (battery LOW, 24 h of charge left) and red (BATTERY EMPTY) markers on the
    /// bottom timeline bar at the projected times, at the current net drain. Past the visible window they sit on the right
    /// edge with ">". Hidden while the battery is not draining. UI only.
    /// </summary>
    public partial class MainGameTimelineUI
    {
        sealed class BatteryMark
        {
            public RectTransform Rt;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Arrow;
        }

        BatteryMark batteryLowMark;
        BatteryMark batteryEmptyMark;
        const double BatteryLowHoursAhead = 24.0;

        void UpdateBatteryMarks()
        {
            var col = cachedColony;
            var clock = cachedClock;
            bool draining = col != null && clock != null && root != null && !col.ContractCancelled
                && spanEnd > spanStart + 1 && col.ShipBatteryKwh > 0.0001 && col.ShipBatteryHoursLeft() >= 0;
            if (!draining)
            {
                SetMark(batteryLowMark, false);
                SetMark(batteryEmptyMark, false);
                return;
            }
            if (batteryLowMark == null || batteryLowMark.Rt == null || batteryLowMark.Label == null
                || batteryEmptyMark == null || batteryEmptyMark.Rt == null || batteryEmptyMark.Label == null)
            {
                if (batteryLowMark?.Rt != null) Object.Destroy(batteryLowMark.Rt.gameObject);
                if (batteryEmptyMark?.Rt != null) Object.Destroy(batteryEmptyMark.Rt.gameObject);
                batteryLowMark = BuildBatteryMark("BatteryLowMark", new Color(1f, 0.85f, 0.2f, 1f));
                batteryEmptyMark = BuildBatteryMark("BatteryEmptyMark", new Color(1f, 0.2f, 0.15f, 1f));
            }
            double now = MainGameTimeline.AbsoluteNow(col, clock);
            double emptyH = col.ShipBatteryHoursLeft();
            double lowH = emptyH - BatteryLowHoursAhead;
            if (lowH > 0.01)
                PlaceBatteryMark(batteryLowMark, now + lowH * MainGameTimeLapse.SecondsPerHour, "BATTERY LOW");
            else
                SetMark(batteryLowMark, false);
            PlaceBatteryMark(batteryEmptyMark, now + emptyH * MainGameTimeLapse.SecondsPerHour, "BATTERY EMPTY");
            SeparateBatteryLabels();
        }

        /// <summary>
        /// 2026-12-18: past the visible window both marks pin to the right edge, and nearby projections put the two red
        /// labels on top of each other. When their label spans are within ~140 px, lift BATTERY LOW onto its own line
        /// above BATTERY EMPTY so both stay readable.
        /// </summary>
        void SeparateBatteryLabels()
        {
            if (batteryLowMark == null || batteryEmptyMark == null) return;
            var low = batteryLowMark.Label.rectTransform;
            var empty = batteryEmptyMark.Label.rectTransform;
            float baseY = MainGameUiLayout.TimelineStripHeight - 40f + 3f;
            low.anchoredPosition = new Vector2(low.anchoredPosition.x, baseY);
            empty.anchoredPosition = new Vector2(empty.anchoredPosition.x, baseY);
            if (!batteryLowMark.Rt.gameObject.activeSelf || !batteryEmptyMark.Rt.gameObject.activeSelf) return;
            GetLabelSpan(batteryLowMark, out float l0, out float l1);
            GetLabelSpan(batteryEmptyMark, out float e0, out float e1);
            // Gap between the two label spans (negative when they overlap).
            float gap = Mathf.Max(l0, e0) - Mathf.Min(l1, e1);
            if (gap < 12f || Mathf.Abs((l0 + l1) - (e0 + e1)) * 0.5f < 140f)
                low.anchoredPosition = new Vector2(low.anchoredPosition.x, baseY + 20f);
        }

        void GetLabelSpan(BatteryMark mk, out float left, out float right)
        {
            var lrt = mk.Label.rectTransform;
            float tickX = mk.Rt.anchorMin.x * root.rect.width + mk.Rt.anchoredPosition.x;
            float w = Mathf.Max(mk.Label.GetPreferredValues(mk.Label.text).x, 0f);
            w = Mathf.Min(w, lrt.rect.width > 0f ? lrt.rect.width : w);
            float px = lrt.pivot.x;
            left = tickX + lrt.anchoredPosition.x - px * w;
            right = left + w;
        }

        static void SetMark(BatteryMark mk, bool on)
        {
            if (mk != null && mk.Rt != null && mk.Rt.gameObject.activeSelf != on) mk.Rt.gameObject.SetActive(on);
        }

        void PlaceBatteryMark(BatteryMark mk, double abs, string label)
        {
            SetMark(mk, true);
            float f = (float)((abs - spanStart) / (spanEnd - spanStart));
            bool past = f > 1f;
            f = Mathf.Clamp01(f);
            mk.Rt.anchorMin = mk.Rt.anchorMax = new Vector2(f, 0f);
            mk.Rt.anchoredPosition = Vector2.zero;
            int day = (int)System.Math.Floor(abs / MainGameTimeLapse.SecondsPerDay) + 1;
            float hour = (float)((abs % MainGameTimeLapse.SecondsPerDay) / MainGameTimeLapse.SecondsPerHour);
            string text = $"{label} D{day} {MainGameWorkday.ClockText(hour)}";
            text = MainGameUiText.SanitizeForTmp(text);
            if (mk.Label.text != text) mk.Label.text = text;
            if (mk.Arrow.gameObject.activeSelf != past) mk.Arrow.gameObject.SetActive(past);
            // Keep the label inside the bar at either end.
            var lrt = mk.Label.rectTransform;
            lrt.pivot = new Vector2(f > 0.85f ? 1f : f < 0.08f ? 0f : 0.5f, 0f);
            lrt.anchoredPosition = Vector2.zero;
        }

        BatteryMark BuildBatteryMark(string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var rt = go.AddComponent<RectTransform>();
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(3f, 40f);
            var tick = go.AddComponent<Image>();
            tick.color = color;
            tick.raycastTarget = false;

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(go.transform, false);
            var label = labelGo.AddComponent<TextMeshProUGUI>();
            if (label.font == null && TMP_Settings.defaultFontAsset != null) label.font = TMP_Settings.defaultFontAsset;
            label.fontSize = 15f; // readability (t769u); 2026-12-18 bigger
            label.fontStyle = FontStyles.Bold;
            label.color = color;
            label.alignment = TextAlignmentOptions.Bottom;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            if (label.font != null && label.fontSharedMaterial != null)
            {
                label.outlineWidth = 0.25f;
                label.outlineColor = new Color(0f, 0f, 0f, 1f);
            }
            var lrt = label.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 1f);
            lrt.pivot = new Vector2(0.5f, 0f);
            // The tick is 40 tall but the strip (with the HOLD SPEED row at its top right) is 76 tall: lift the label
            // above the whole strip so "BATTERY LOW" never sits on the speed buttons.
            lrt.anchoredPosition = new Vector2(0f, MainGameUiLayout.TimelineStripHeight - 40f + 3f);
            lrt.sizeDelta = new Vector2(230f, 20f);

            var arrowGo = new GameObject("PastArrow");
            arrowGo.transform.SetParent(go.transform, false);
            var arrow = arrowGo.AddComponent<TextMeshProUGUI>();
            if (arrow.font == null && TMP_Settings.defaultFontAsset != null) arrow.font = TMP_Settings.defaultFontAsset;
            arrow.fontSize = 14f;
            arrow.fontStyle = FontStyles.Bold;
            arrow.color = color;
            arrow.text = ">";
            arrow.alignment = TextAlignmentOptions.MidlineLeft;
            arrow.raycastTarget = false;
            var art = arrow.rectTransform;
            art.anchorMin = art.anchorMax = new Vector2(1f, 0.5f);
            art.pivot = new Vector2(0f, 0.5f);
            art.anchoredPosition = new Vector2(1f, 0f);
            art.sizeDelta = new Vector2(14f, 16f);
            arrowGo.SetActive(false);
            return new BatteryMark { Rt = rt, Label = label, Arrow = arrow };
        }
    }
}

