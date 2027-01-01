using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Research card overlay — no pause menu; pick a project and OK to close.
    /// </summary>
    public class MainGameResearchPickerUI : MonoBehaviour
    {
        public static MainGameResearchPickerUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance.panel != null && Instance.panel.activeSelf;

        GameObject panel;
        TextMeshProUGUI headerLabel;
        TextMeshProUGUI hintLabel;
        readonly List<MainGameResearchId> rowIds = new();
        readonly List<Button> rowButtons = new();
        readonly List<TextMeshProUGUI> rowLabels = new();
        // The HUD notes sit under this panel, so a note raised while it is open was cut off by the tree.
        // Show the answer on the hint line instead, and raise the HUD note once the panel closes.
        string feedback = "";
        List<string> noteAfterClose;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureHook()
        {
            if (MainGameHUD.Instance != null)
                MainGameHUD.Instance.EnsureResearchPicker();
        }

        public void Build(Transform parent)
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            panel = new GameObject("ResearchPickerPanel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(parent, false);
            // Draw above the objective banner and the hand (they sat on top of the tree rows).
            var sortCanvas = panel.AddComponent<Canvas>();
            sortCanvas.overrideSorting = true;
            sortCanvas.sortingOrder = 5000;
            panel.AddComponent<GraphicRaycaster>();
            var bg = panel.GetComponent<Image>();
            bg.color = new Color(0.04f, 0.06f, 0.1f, 1f);
            bg.raycastTarget = true;

            var rt = panel.GetComponent<RectTransform>();
            // t607u: the expanded tree is two columns so every branch fits on one screen.
            // 2026-12-15: fill the screen (small margin) instead of a fixed 1680 x 880 so the text can be larger
            // on a small Game view (about 1253 x 629) without clipping rows or the OK button.
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(20f, 12f);
            rt.offsetMax = new Vector2(-20f, -12f);

            var vlg = panel.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 3f;
            vlg.padding = new RectOffset(20, 20, 18, 18);
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            headerLabel = MakeLabel(panel.transform, "Choose research", 24f, FontStyles.Bold);
            hintLabel = MakeLabel(panel.transform, "", 16f, FontStyles.Italic);
            hintLabel.color = new Color(0.78f, 0.84f, 0.92f, 1f);

            // PK 26 + t607u: the whole tree, branch by branch, in two columns. Planned nodes show greyed with "not in the game yet".
            var cols = new GameObject("Columns", typeof(RectTransform));
            cols.transform.SetParent(panel.transform, false);
            var hlg = cols.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 24f;
            hlg.childAlignment = TextAnchor.UpperLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            var colsLe = cols.AddComponent<LayoutElement>();
            colsLe.flexibleHeight = 1f;
            var left = MakeColumn(cols.transform, "Left");
            var right = MakeColumn(cols.transform, "Right");
            foreach (MainGameTechTier tier in System.Enum.GetValues(typeof(MainGameTechTier)))
            {
                var col = tier <= MainGameTechTier.Industry ? left : right;
                string tierAges = MainGameTechAge.TierAgeBadge(tier);
                var th = MakeLabel(col, MainGameTechTree.TierName(tier) + (tierAges.Length > 0 ? $"   <color=#8FC4FF>[{tierAges}]</color>" : ""), 18f, FontStyles.Bold);
                th.color = new Color(0.55f, 0.78f, 1f, 1f);
                if (tier == MainGameTechTier.Survival) AddRow(col, MainGameResearchId.None, tier1: true);
                foreach (var node in MainGameTechTree.Nodes)
                    if (node.Tier == tier) AddRow(col, node.Id, tier1: false);
                string later = MainGameTechTree.ComingLater(tier);
                if (!string.IsNullOrEmpty(later))
                {
                    var cl = MakeLabel(col, "Coming later: " + later, 14f, FontStyles.Italic);
                    cl.color = new Color(0.55f, 0.6f, 0.68f, 1f);
                }
            }

            var okGo = new GameObject("OK", typeof(RectTransform), typeof(Image), typeof(Button));
            okGo.transform.SetParent(panel.transform, false);
            var okLe = okGo.AddComponent<LayoutElement>();
            okLe.minHeight = 40f;
            okLe.preferredHeight = 42f;
            var okImg = okGo.GetComponent<Image>();
            okImg.color = new Color(0.15f, 0.45f, 0.28f, 1f);
            var okBtn = okGo.GetComponent<Button>();
            okBtn.targetGraphic = okImg;
            var okLabel = MakeLabel(okGo.transform, "OK", 20f, FontStyles.Bold);
            okLabel.alignment = TextAlignmentOptions.Center;
            Stretch(okLabel.rectTransform);
            okBtn.onClick.AddListener(Close);

            panel.SetActive(false);
        }

        static Transform MakeColumn(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<VerticalLayoutGroup>();
            v.spacing = 2f;
            v.childAlignment = TextAnchor.UpperLeft;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 600f;
            return go.transform;
        }

        void AddRow(Transform parent, MainGameResearchId id, bool tier1)
        {
            var row = new GameObject(tier1 ? "Tier1" : id.ToString(), typeof(RectTransform));
            row.transform.SetParent(parent, false);
            var le = row.AddComponent<LayoutElement>();
            le.minHeight = 25f;
            le.preferredHeight = 27f;

            var img = row.AddComponent<Image>();
            img.color = new Color(0.11f, 0.14f, 0.2f, 0.98f);
            var btn = row.AddComponent<Button>();
            btn.targetGraphic = img;

            var label = MakeLabel(row.transform, "", 15f, FontStyles.Normal);
            Stretch(label.rectTransform, 10f, 2f);

            // Age badges (2026-12-25): shrink the row text a little before it would be cut off with "...".
            label.enableAutoSizing = true;
            label.fontSizeMax = 15f;
            label.fontSizeMin = 10f;

            rowIds.Add(id);
            rowButtons.Add(btn);
            rowLabels.Add(label);

            int capture = rowIds.Count - 1;
            btn.onClick.AddListener(() => OnRowClicked(capture));
        }

        public void Open()
        {
            if (panel == null) return;
            // HUD Slice 1: research tree hidden until a Science Lab is finished (or research is under way / done).
            var discloseCol = MainGameController.Instance?.Colony;
            if (discloseCol != null && !discloseCol.HudResearchShown) return;
            panel.transform.SetAsLastSibling();
            feedback = "";
            noteAfterClose = null;
            panel.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            if (panel != null) panel.SetActive(false);
            if (noteAfterClose != null)
            {
                var note = noteAfterClose;
                noteAfterClose = null;
                MainGameHUD.Instance?.ShowNote(note);
            }
        }

        void Refresh()
        {
            var research = MainGameController.Instance?.Colony?.Research;
            if (research == null) return;

            bool canStart = research.Active == MainGameResearchId.None;
            var colony = MainGameController.Instance?.Colony;
            int pts = colony != null ? colony.ResearchPointsPerShift() : 1;
            if (hintLabel != null)
            {
                hintLabel.text = canStart
                    ? $"Tap a project to begin. +{MainGameColony.PerDay(pts)} research pts/day — each staffed Scientist makes 1 point per {MainGameData.LabHoursPerResearchPoint:0} lab-hours (2 workdays). Time keeps running."
                    : $"In progress: {MainGameResearch.DisplayName(research.Active)} — {research.WeeksRemaining} pts left at +{MainGameColony.PerDay(pts)}/day";
                string stall = colony != null ? colony.ResearchStallLine() : "";
                if (!canStart && stall.Length > 0) hintLabel.text += ". " + stall;
                if (!string.IsNullOrEmpty(feedback))
                    hintLabel.text = $"<b><color=#FFE08A>{feedback}</color></b>   {hintLabel.text}";
            }

            float evaHours = research.EvaSuitHours();
            if (headerLabel != null)
                headerLabel.text = $"Research tree  ·  {MainGameTechAge.AgeTitle(research.AgeNow)}  (Survey Team EVA limit: {evaHours:0.#} suit-hours)";

            for (int i = 0; i < rowIds.Count; i++)
            {
                var id = rowIds[i];
                var label = rowLabels[i];
                var btn = rowButtons[i];
                if (label == null || btn == null) continue;

                if (id == MainGameResearchId.None)
                {
                    label.text = "DONE  Connected Power  >  landing kit";
                    label.color = new Color(0.55f, 0.95f, 0.65f, 1f);
                    btn.interactable = false;
                    continue;
                }

                label.text = research.NodeLine(id, out int state);
                // Age badges (2026-12-25): drop the trailing "  >  what it unlocks" detail so the Age badge and lock reason
                // stay at full size instead of shrinking or being cut off.
                int detail = label.text.IndexOf("  >  ", System.StringComparison.Ordinal);
                if (detail > 0) label.text = label.text.Substring(0, detail);
                label.color = state switch
                {
                    0 => new Color(0.55f, 0.95f, 0.65f, 1f),
                    1 => new Color(0.95f, 0.85f, 0.4f, 1f),
                    2 => new Color(0.92f, 0.95f, 1f, 1f),
                    4 => new Color(0.45f, 0.5f, 0.58f, 1f),
                    5 => new Color(0.95f, 0.62f, 0.32f, 1f),
                    _ => new Color(0.6f, 0.64f, 0.72f, 1f)
                };
                label.fontStyle = state == 4 ? FontStyles.Italic : FontStyles.Normal;
                btn.interactable = state == 2;
            }
        }

        void OnRowClicked(int index)
        {
            if (index < 0 || index >= rowIds.Count) return;
            var id = rowIds[index];
            if (id == MainGameResearchId.None) return;

            var colony = MainGameController.Instance?.Colony;
            if (colony?.Research == null) return;

            if (!colony.Research.TryBegin(id, out var reason))
            {
                feedback = reason ?? "Cannot research";
                Refresh();
                return;
            }

            colony.AssignJobs(null); // HGW-407 pass 6: staff the lab now, not at the next midnight
            CardDeckController.Instance?.ConsumeResearchCardFromHand();
            string started = $"Research started: {MainGameResearch.DisplayName(id)} ({MainGameResearch.PointsFor(id)} research points).";
            feedback = started;
            noteAfterClose = new List<string> { started };
            Refresh();
        }

        static TextMeshProUGUI MakeLabel(Transform parent, string text, float size, FontStyles style)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = size + 8f;
            le.preferredHeight = size + 12f;
            return tmp;
        }

        static void Stretch(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    
        // ── HGW-388 guide spotlight: the row button for one research node (read-only) ──
        public RectTransform GuideRowFor(MainGameResearchId id)
        {
            for (int i = 0; i < rowIds.Count; i++)
                if (rowIds[i] == id && rowButtons[i] != null && rowButtons[i].gameObject.activeInHierarchy)
                    return (RectTransform)rowButtons[i].transform;
            return null;
        }
}
}