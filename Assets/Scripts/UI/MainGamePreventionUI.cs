using System;
using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// HGW-424 Feature 2 UI: Minimal Prevention Gamification HUD Pill + Prevention Command Panel.
    /// - Compact pill: Site Readiness Grade (A-F), Incident-Free Streak, Deployed Crew cue, Intel alert dot.
    /// - Expandable 4-tab panel: Readiness & Streaks | Early-Warning Intel | Doctrines | Commendations & Achievements.
    /// - Non-blocking toast for unlocked Doctrines, Commendations, Streaks, and Achievements.
    /// </summary>
    public sealed class MainGamePreventionUI : MonoBehaviour
    {
        static MainGamePreventionUI instance;
        public static bool IsPanelOpen => instance != null && instance.panelOverlay != null && instance.panelOverlay.activeSelf;

        static readonly Color NavyBg = new Color(0.055f, 0.095f, 0.165f, 0.97f);
        static readonly Color CardBg = new Color(0.095f, 0.160f, 0.265f, 0.96f);
        static readonly Color TabOnBg = new Color(0.16f, 0.44f, 0.64f, 1f);
        static readonly Color TabOffBg = new Color(0.10f, 0.17f, 0.28f, 0.95f);
        static readonly Color AccentCyan = new Color(0.32f, 0.88f, 1.00f, 1f);
        static readonly Color AccentGold = new Color(1.00f, 0.84f, 0.30f, 1f);
        static readonly Color AccentGreen = new Color(0.28f, 0.86f, 0.54f, 1f);
        static readonly Color AccentAmber = new Color(0.96f, 0.62f, 0.20f, 1f);
        static readonly Color AccentRed = new Color(0.92f, 0.32f, 0.28f, 1f);

        GameObject canvasGo;
        GameObject pillGo;
        Image pillGradeBg;
        TMP_Text pillGradeText;
        TMP_Text pillDetailText;
        Image pillIntelDot;

        GameObject panelOverlay;
        Transform contentRoot;
        readonly Image[] tabImgs = new Image[4];
        int activeTab;
        MainGameColony lastColony;
        float nextRefreshTime;

        GameObject toastGo;
        TMP_Text toastText;
        float toastHideAt;

        public static MainGamePreventionUI Ensure()
        {
            if (instance != null) return instance;
            var go = new GameObject("MainGamePreventionUI");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGamePreventionUI>();
            instance.BuildUi();
            return instance;
        }

        public static void RefreshHud(MainGameColony colony)
        {
            if (colony == null) return;
            var ui = Ensure();
            ui.lastColony = colony;
            if (ui.pillGo != null && !ui.pillGo.activeSelf) ui.pillGo.SetActive(true);
            ui.TickToast(colony);
            if (Time.unscaledTime < ui.nextRefreshTime && !IsPanelOpen) return;
            ui.nextRefreshTime = Time.unscaledTime + 0.5f;
            ui.RefreshPill(colony);
            if (IsPanelOpen) ui.RefreshPanelContent(colony);
        }

        public static void OpenTab(MainGameColony colony, int tabIndex)
        {
            var ui = Ensure();
            ui.lastColony = colony;
            ui.activeTab = Mathf.Clamp(tabIndex, 0, 3);
            ui.panelOverlay.SetActive(true);
            ui.panelOverlay.transform.SetAsLastSibling();
            ui.RefreshPill(colony);
            ui.RefreshPanelContent(colony);
        }

        public static void ClosePanel()
        {
            if (instance != null && instance.panelOverlay != null)
                instance.panelOverlay.SetActive(false);
        }

        void BuildUi()
        {
            canvasGo = new GameObject("PreventionHudCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var c = canvasGo.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 1380;
            var cs = canvasGo.GetComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920f, 1080f);
            cs.matchWidthOrHeight = 0.5f;

            // 1. Minimal HUD / Globe Readiness Pill (top-right, below existing top bar so it never collides)
            pillGo = MakeRect("ReadinessPill", canvasGo.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-148f, -138f), new Vector2(268f, 46f));
            var pImg = pillGo.AddComponent<Image>();
            pImg.color = NavyBg;
            AddOutline(pillGo, AccentCyan, 1.5f);
            var pBtn = pillGo.AddComponent<Button>();
            pBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            pBtn.onClick.AddListener(TogglePanel);

            var badge = MakeRect("GradeBadge", pillGo.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(24f, 0f), new Vector2(34f, 32f));
            pillGradeBg = badge.AddComponent<Image>();
            pillGradeBg.color = AccentGreen;
            pillGradeText = MakeText(badge.transform, "G", "A", 20f, FontStyles.Bold, new Color(0.05f, 0.08f, 0.14f, 1f), new Vector2(17f, 0f), new Vector2(34f, 32f), TextAlignmentOptions.Center);

            pillDetailText = MakeText(pillGo.transform, "Detail", "READINESS  -  0d CLEAN", 13f, FontStyles.Bold, Color.white, new Vector2(146f, 0f), new Vector2(196f, 36f), TextAlignmentOptions.Left);

            var dot = MakeRect("IntelDot", pillGo.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(10f, 10f));
            pillIntelDot = dot.AddComponent<Image>();
            pillIntelDot.color = AccentGold;
            pillIntelDot.gameObject.SetActive(false);

            // 2. Non-blocking Toast (top-center, below top bar)
            toastGo = MakeRect("PreventionToast", canvasGo.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(640f, 40f));
            toastGo.AddComponent<Image>().color = new Color(0.08f, 0.24f, 0.34f, 0.96f);
            AddOutline(toastGo, AccentGold, 1.5f);
            toastText = MakeText(toastGo.transform, "ToastTxt", "", 14f, FontStyles.Bold, AccentGold, new Vector2(320f, 0f), new Vector2(616f, 34f), TextAlignmentOptions.Center);
            toastGo.SetActive(false);

            // 3. Expandable Prevention Command Panel (4 clean tabs)
            panelOverlay = MakeRect("PreventionPanelOverlay", canvasGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            panelOverlay.AddComponent<Image>().color = new Color(0.02f, 0.04f, 0.08f, 0.72f);

            var card = MakeRect("PreventionCard", panelOverlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1020f, 640f));
            card.AddComponent<Image>().color = NavyBg;
            AddOutline(card, AccentCyan, 2f);

            var hdr = MakeRect("Hdr", card.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -32f), new Vector2(0f, 64f));
            hdr.AddComponent<Image>().color = new Color(0.07f, 0.14f, 0.25f, 1f);
            MakeText(hdr.transform, "Title", "COLONY PREVENTION COMMAND", 20f, FontStyles.Bold, Color.white, new Vector2(210f, 0f), new Vector2(380f, 32f), TextAlignmentOptions.Left);
            MakeButton(hdr.transform, "CloseBtn", "CLOSE", new Vector2(-62f, 0f), new Vector2(96f, 36f), new Color(0.24f, 0.28f, 0.36f, 1f), ClosePanel, out _, out _, rightCenter: true);

            // 4 Tab Buttons
            string[] tabLabels = { "READINESS & STREAKS", "EARLY-WARNING INTEL", "DOCTRINES", "COMMENDATIONS & ACHIEVEMENTS" };
            for (int i = 0; i < 4; i++)
            {
                int captured = i;
                float w = 238f;
                float x = 134f + i * (w + 8f);
                MakeButton(card.transform, $"Tab_{i}", tabLabels[i], new Vector2(x, -88f), new Vector2(w, 38f),
                    i == 0 ? TabOnBg : TabOffBg,
                    () => { activeTab = captured; RefreshPanelContent(lastColony); },
                    out tabImgs[i], out _, topLeft: true, fontSize: 12.5f);
            }

            // Content body
            var body = MakeRect("Body", card.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, -54f), new Vector2(-44f, -156f));
            var vlg = body.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 7f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            contentRoot = body.transform;

            panelOverlay.SetActive(false);
        }

        void TogglePanel()
        {
            if (panelOverlay == null || lastColony == null) return;
            bool next = !panelOverlay.activeSelf;
            panelOverlay.SetActive(next);
            if (next)
            {
                panelOverlay.transform.SetAsLastSibling();
                RefreshPanelContent(lastColony);
            }
        }

        void TickToast(MainGameColony colony)
        {
            if (!string.IsNullOrEmpty(colony.PendingPreventionToast))
            {
                toastText.text = MainGameUiText.SanitizeForTmp(colony.PendingPreventionToast);
                colony.ClearPendingPreventionToast();
                toastGo.SetActive(true);
                toastGo.transform.SetAsLastSibling();
                toastHideAt = Time.unscaledTime + 5.5f;
            }
            else if (toastGo != null && toastGo.activeSelf && Time.unscaledTime >= toastHideAt)
            {
                toastGo.SetActive(false);
            }
        }

        void RefreshPill(MainGameColony colony)
        {
            if (colony == null || pillGradeBg == null) return;
            var rep = colony.ComputeSiteReadiness(colony.ActiveCampIndex);
            pillGradeText.text = rep.Grade;
            pillGradeBg.color = GradeColor(rep.Grade);

            int streakDays = Mathf.FloorToInt(rep.IncidentFreeDays);
            int deployed = colony.CountDeployedColonistsAtActiveCamp();
            string line = deployed > 0
                ? $"GRADE {rep.Grade} ({rep.Score})  -  {streakDays}d CLEAN\n{deployed} CREW DEPLOYED"
                : $"GRADE {rep.Grade} ({rep.Score})  -  {streakDays}d CLEAN";
            pillDetailText.text = MainGameUiText.SanitizeForTmp(line);

            var intel = colony.GetEarlyWarningIntel();
            bool hasWarn = intel.Count > 0 && intel[0].Severity >= 1;
            pillIntelDot.gameObject.SetActive(hasWarn);
            if (hasWarn) pillIntelDot.color = intel[0].Severity >= 2 ? AccentRed : AccentGold;
        }

        void RefreshPanelContent(MainGameColony colony)
        {
            if (colony == null || contentRoot == null) return;
            for (int i = 0; i < 4; i++)
                if (tabImgs[i] != null) tabImgs[i].color = i == activeTab ? TabOnBg : TabOffBg;

            for (int i = contentRoot.childCount - 1; i >= 0; i--)
                Destroy(contentRoot.GetChild(i).gameObject);

            switch (activeTab)
            {
                case 0: BuildReadinessTab(colony); break;
                case 1: BuildIntelTab(colony); break;
                case 2: BuildDoctrinesTab(colony); break;
                default: BuildCommendationsTab(colony); break;
            }
        }

        void BuildReadinessTab(MainGameColony colony)
        {
            var reports = colony.GetAllFoundedSiteReadiness();
            int shown = Math.Min(reports.Count, 4);
            for (int i = 0; i < shown; i++)
            {
                var r = reports[i];
                var row = MakeRow(108f);

                var badge = MakeRect("Grade", row.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(44f, 0f), new Vector2(62f, 68f));
                badge.AddComponent<Image>().color = GradeColor(r.Grade);
                MakeText(badge.transform, "G", r.Grade, 34f, FontStyles.Bold, new Color(0.05f, 0.08f, 0.14f, 1f), new Vector2(31f, 0f), new Vector2(62f, 52f), TextAlignmentOptions.Center);

                int days = Mathf.FloorToInt(r.IncidentFreeDays);
                int best = Mathf.FloorToInt(r.BestIncidentFreeDays);
                string nextGoal = days < 30 ? "Next: 30d (+2 Sat)" : (days < 90 ? "Next: 90d (+5% Crew Odds)" : (days < 365 ? "Next: 365d Achievement" : "365d+ Elite Streak!"));
                MakeText(row.transform, "Camp", MainGameUiText.SanitizeForTmp($"{r.CampName}  -  Readiness {r.Score}/100"),
                    17f, FontStyles.Bold, Color.white, new Vector2(276f, 28f), new Vector2(380f, 26f), TextAlignmentOptions.Left);
                MakeText(row.transform, "Streak", MainGameUiText.SanitizeForTmp($"Incident-Free Streak: {days}d (Best {best}d)  -  {nextGoal}"),
                    13f, FontStyles.Bold, AccentGold, new Vector2(690f, 28f), new Vector2(460f, 24f), TextAlignmentOptions.Right);

                // 5 margin pillars
                AddMarginPill(row.transform, 152f, -18f, "POWER", r.PowerScore, r.PowerNote);
                AddMarginPill(row.transform, 326f, -18f, "FOOD", r.FoodScore, r.FoodNote);
                AddMarginPill(row.transform, 500f, -18f, "WATER/AIR", r.WaterAirScore, r.WaterAirNote);
                AddMarginPill(row.transform, 674f, -18f, "HEALTH", r.HealthScore, r.HealthNote);
                AddMarginPill(row.transform, 848f, -18f, "WASTE", r.WasteScore, r.WasteNote);
            }
        }

        void AddMarginPill(Transform parent, float x, float y, string label, int score, string note)
        {
            var box = MakeRect(label, parent, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, y), new Vector2(164f, 48f));
            box.AddComponent<Image>().color = new Color(0.06f, 0.11f, 0.19f, 1f);
            Color col = score >= 80 ? AccentGreen : (score >= 60 ? AccentGold : AccentRed);
            AddOutline(box, new Color(col.r, col.g, col.b, 0.65f), 1.2f);
            MakeText(box.transform, "L", $"{label} ({score})", 11.5f, FontStyles.Bold, col, new Vector2(82f, 11f), new Vector2(154f, 18f), TextAlignmentOptions.Center);
            MakeText(box.transform, "N", MainGameUiText.SanitizeForTmp(note), 12f, FontStyles.Normal, Color.white, new Vector2(82f, -10f), new Vector2(154f, 18f), TextAlignmentOptions.Center);
        }

        void BuildIntelTab(MainGameColony colony)
        {
            var items = colony.GetEarlyWarningIntel();
            int shown = Math.Min(items.Count, 6);
            for (int i = 0; i < shown; i++)
            {
                var it = items[i];
                var row = MakeRow(66f);
                Color sevCol = it.Severity >= 2 ? AccentRed : (it.Severity == 1 ? AccentGold : AccentGreen);
                string sevTag = it.Severity >= 2 ? "URGENT" : (it.Severity == 1 ? "CAUTION" : "CLEAR");

                var chip = MakeRect("Sev", row.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(54f, 0f), new Vector2(84f, 32f));
                chip.AddComponent<Image>().color = sevCol;
                MakeText(chip.transform, "S", sevTag, 12.5f, FontStyles.Bold, new Color(0.05f, 0.08f, 0.14f, 1f), new Vector2(42f, 0f), new Vector2(84f, 28f), TextAlignmentOptions.Center);

                MakeText(row.transform, "Title", MainGameUiText.SanitizeForTmp(it.Title), 15.5f, FontStyles.Bold, Color.white, new Vector2(360f, 12f), new Vector2(500f, 24f), TextAlignmentOptions.Left);
                MakeText(row.transform, "Detail", MainGameUiText.SanitizeForTmp(it.Detail), 13f, FontStyles.Normal, new Color(0.84f, 0.92f, 1f, 1f), new Vector2(510f, -12f), new Vector2(800f, 24f), TextAlignmentOptions.Left);
            }
        }

        void BuildDoctrinesTab(MainGameColony colony)
        {
            var docs = colony.GetAllDoctrines();
            for (int i = 0; i < docs.Count; i++)
            {
                var d = docs[i];
                var row = MakeRow(54f);
                var chip = MakeRect("State", row.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(64f, 0f), new Vector2(104f, 32f));
                chip.AddComponent<Image>().color = d.Unlocked ? AccentGreen : new Color(0.22f, 0.28f, 0.38f, 1f);
                MakeText(chip.transform, "St", d.Unlocked ? "ACTIVE" : $"{colony.CounterMissionsCompletedCount}/{d.CountersRequired} OPS",
                    12.5f, FontStyles.Bold, d.Unlocked ? new Color(0.05f, 0.08f, 0.14f, 1f) : Color.white, new Vector2(52f, 0f), new Vector2(100f, 28f), TextAlignmentOptions.Center);

                MakeText(row.transform, "Name", MainGameUiText.SanitizeForTmp(d.Name), 16f, FontStyles.Bold, d.Unlocked ? AccentGold : Color.white, new Vector2(360f, 12f), new Vector2(460f, 24f), TextAlignmentOptions.Left);
                MakeText(row.transform, "Bonus", MainGameUiText.SanitizeForTmp(d.BonusSummary), 13.5f, FontStyles.Normal, d.Unlocked ? AccentCyan : new Color(0.72f, 0.80f, 0.90f, 1f), new Vector2(480f, -12f), new Vector2(700f, 22f), TextAlignmentOptions.Left);
            }
        }

        void BuildCommendationsTab(MainGameColony colony)
        {
            // Top section: Crew Commendations summary
            var comms = colony.CrewCommendations;
            var commRow = MakeRow(112f);
            MakeText(commRow.transform, "CHdr", $"CREW COMMENDATIONS EARNED ({comms.Count})", 14f, FontStyles.Bold, AccentGold, new Vector2(210f, 38f), new Vector2(380f, 22f), TextAlignmentOptions.Left);
            if (comms.Count == 0)
            {
                MakeText(commRow.transform, "Empty", "Complete Globe Crew Deployments with high odds to earn Specialist Commendations (+3% odds each).",
                    13.5f, FontStyles.Normal, new Color(0.78f, 0.86f, 0.96f, 1f), new Vector2(470f, -4f), new Vector2(900f, 44f), TextAlignmentOptions.Left);
            }
            else
            {
                var lines = new List<string>();
                int start = Math.Max(0, comms.Count - 3);
                for (int i = comms.Count - 1; i >= start; i--)
                    lines.Add($"* {comms[i].colonistName} - {comms[i].ribbonName} ({comms[i].missionTitle}, Yr {comms[i].yearEarned}) [+3% odds]");
                MakeText(commRow.transform, "List", MainGameUiText.SanitizeForTmp(string.Join("\n", lines)),
                    13f, FontStyles.Normal, Color.white, new Vector2(476f, -12f), new Vector2(912f, 68f), TextAlignmentOptions.TopLeft);
            }

            // Bottom section: Prevention Achievements (2 columns x 4 rows inside compact rows)
            var achs = colony.GetAllPreventionAchievements();
            for (int i = 0; i < achs.Count; i += 2)
            {
                var row = MakeRow(54f);
                AddAchievementHalf(row.transform, achs[i], 240f);
                if (i + 1 < achs.Count) AddAchievementHalf(row.transform, achs[i + 1], 720f);
            }
        }

        void AddAchievementHalf(Transform parent, PreventionAchievementInfo a, float centerX)
        {
            var box = MakeRect($"Ach_{a.Id}", parent, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(centerX, 0f), new Vector2(458f, 44f));
            box.AddComponent<Image>().color = a.Unlocked ? new Color(0.11f, 0.28f, 0.24f, 0.96f) : new Color(0.06f, 0.10f, 0.18f, 0.95f);
            AddOutline(box, a.Unlocked ? AccentGreen : new Color(0.22f, 0.30f, 0.42f, 0.7f), 1.2f);
            string tag = a.Unlocked ? "[OK] " : "[ ] ";
            MakeText(box.transform, "Name", MainGameUiText.SanitizeForTmp(tag + a.Name), 13.5f, FontStyles.Bold, a.Unlocked ? AccentGold : Color.white, new Vector2(228f, 9f), new Vector2(436f, 20f), TextAlignmentOptions.Left);
            MakeText(box.transform, "Req", MainGameUiText.SanitizeForTmp(a.Requirement), 11.5f, FontStyles.Normal, new Color(0.76f, 0.86f, 0.96f, 1f), new Vector2(228f, -10f), new Vector2(436f, 18f), TextAlignmentOptions.Left);
        }

        GameObject MakeRow(float height)
        {
            var row = new GameObject("Row", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            row.transform.SetParent(contentRoot, false);
            row.GetComponent<LayoutElement>().preferredHeight = height;
            row.GetComponent<Image>().color = CardBg;
            return row;
        }

        static Color GradeColor(string grade) => grade switch
        {
            "A" => AccentGreen,
            "B" => AccentCyan,
            "C" => AccentGold,
            "D" => AccentAmber,
            _ => AccentRed
        };

        static GameObject MakeRect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return go;
        }

        static void AddOutline(GameObject go, Color c, float dist)
        {
            var ol = go.AddComponent<Outline>();
            ol.effectColor = c; ol.effectDistance = new Vector2(dist, -dist);
        }

        static TMP_Text MakeText(Transform parent, string name, string text, float size, FontStyles style, Color color,
            Vector2 pos, Vector2 sizeDelta, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f); rt.anchorMax = new Vector2(0f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = sizeDelta;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text; tmp.fontSize = size; tmp.fontStyle = style; tmp.color = color;
            tmp.alignment = align; tmp.textWrappingMode = TextWrappingModes.Normal; tmp.raycastTarget = false;
            return tmp;
        }

        static Button MakeButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color bg, Action onClick,
            out Image img, out TMP_Text txt, bool topLeft = false, bool rightCenter = false, float fontSize = 13f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            if (topLeft) { rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(0f, 1f); }
            else if (rightCenter) { rt.anchorMin = new Vector2(1f, 0.5f); rt.anchorMax = new Vector2(1f, 0.5f); }
            else { rt.anchorMin = new Vector2(0.5f, 0.5f); rt.anchorMax = new Vector2(0.5f, 0.5f); }
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            img = go.GetComponent<Image>(); img.color = bg;
            var btn = go.GetComponent<Button>();
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => onClick?.Invoke());

            var lgo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            lgo.transform.SetParent(go.transform, false);
            var lrt = lgo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            txt = lgo.GetComponent<TextMeshProUGUI>();
            txt.text = label; txt.fontSize = fontSize; txt.fontStyle = FontStyles.Bold; txt.color = Color.white;
            txt.alignment = TextAlignmentOptions.Center; txt.raycastTarget = false;
            return btn;
        }
    }
}
