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
            if (!MainGameRealisticPlanetData.Enabled || !MainGameLongStepData.Enabled) return;
            for (int i = 0; i < MainGameLongStepData.LongSkips.Length && i < mapTimeSkipButtons.Count; i++)
            {
                var lbl = mapTimeSkipButtons[i] != null ? mapTimeSkipButtons[i].GetComponentInChildren<TextMeshProUGUI>() : null;
                string want = "+" + MapSkipYears(i).ToString("N0") + " Yr";
                if (lbl != null && lbl.text != want) lbl.text = want;
            }
        }

        void BuildLongSkipButtons(Transform pbox)
        {
            mapTimeSkipButtons.Clear();
            var specs = MainGameLongStepData.LongSkips;
            float x = -295f;
            for (int i = 0; i < specs.Length; i++)
            {
                float yrs = specs[i].years;
                int slot = i;
                float w = 108f;
                var sb = MakeButton(pbox, "PlanetMap TimeSkip " + specs[i].label + " Button", specs[i].label + " Yr",
                    new Vector2(0.5f, 0.5f), new Vector2(x + w / 2f, 263f), new Vector2(w, 34f),
                    new Color(0.12f, 0.24f, 0.38f, 1f), () => RunMapTimeSkip(MainGameRealisticPlanetData.Enabled ? MapSkipYears(slot) : yrs, false), 14f, out var t);
                t.enableAutoSizing = true; t.fontSizeMin = 9f; t.fontSizeMax = 14f;
                mapTimeSkipButtons.Add(sb);
                x += w + 6f;
            }
            var ne = MakeButton(pbox, "PlanetMap TimeSkip Next Event Button", "Next Event",
                new Vector2(0.5f, 0.5f), new Vector2((x + 295f) / 2f, 263f), new Vector2(295f - x, 34f),
                new Color(0.18f, 0.36f, 0.50f, 1f), () => RunMapTimeSkip(0f, true), 14f, out var nt);
            nt.enableAutoSizing = true; nt.fontSizeMin = 9f; nt.fontSizeMax = 14f;
            mapTimeSkipButtons.Add(ne);
        }
    }
}
