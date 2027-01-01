using System;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI.Containers;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// HGW-404 (Brian t2052u / t2057u / t2058u): unified top-left Objective Box for Ages I-V, shown in BOTH the Colony view
    /// and on the 3D Mars Globe. Three big phases for the current Age, ONE active Next Objective line with live progress,
    /// and ONE contextual action button (Go to Globe / Build [Card] / Scan ? Anomaly / Continue Scan / Return to Camp /
    /// Drop into [Camp]). Display + navigation only: no costs, rates, research locks or timelines change.
    /// The Prologue keeps its existing guided walkthrough (this box stays hidden until the terraform chapter is active).
    /// </summary>
    public sealed class MainGameObjectiveBoxUI : MonoBehaviour
    {
        public static MainGameObjectiveBoxUI Instance { get; private set; }

        public enum Action { None, GoToGlobe, BuildCard, ScanAnomaly, ContinueScan, ReturnToCamp, DropIntoCamp, OpenResearch, CloseGlobe, RestartReactor, AdvanceTime, CableLab, MissionRover, MissionSector, MissionProject, MissionRepair, MissionCable }

        public struct Model
        {
            public string AgeTitle;
            public string[] Phases;
            public bool[] PhaseDone;
            public int ActivePhase;
            public string Line;
            public string Button;
            public Action Act;
            public string CardKey;
            public int Sector;
            public bool Urgent;
            public bool Crisis;
            public bool Mission;
            public bool CriticalHeader;
            public MainGameMissionGuide Guide;
        }

        Canvas canvas;
        GameObject box;
        RectTransform boxRt;
        TextMeshProUGUI ageText;
        bool criticalObjectiveLayout;
        readonly Image[] pillBg = new Image[3];
        readonly TextMeshProUGUI[] pillText = new TextMeshProUGUI[3];
        TextMeshProUGUI lineText;
        Button actionBtn;
        Image actionImg;
        TextMeshProUGUI actionLabel;
        Button shuttleBtn;
        Model model;
        float nextRefresh;
        string pendingHighlightKey;
        float pendingHighlightUntil;

        static readonly Color Navy = new Color(0.035f, 0.07f, 0.15f, 0.95f);
        static readonly Color Gold = new Color(1f, 0.78f, 0.24f, 1f);
        static readonly Color PillIdle = new Color(0.10f, 0.16f, 0.27f, 1f);
        static readonly Color PillDone = new Color(0.10f, 0.36f, 0.28f, 1f);
        static readonly Color PillActive = new Color(0.62f, 0.44f, 0.10f, 1f);

        const float BoxW = 680f;
        const float BoxH = 76f;
        const float LineW = 456f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("MainGameObjectiveBox");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<MainGameObjectiveBoxUI>();
        }

        void Awake()
        {
            Instance = this;
            Build();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        static TextMeshProUGUI MakeText(Transform parent, string name, float size, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;
            t.fontSize = size;
            t.fontStyle = FontStyles.Bold;
            t.alignment = align;
            t.raycastTarget = false;
            t.color = Color.white;
            return t;
        }

        void Build()
        {
            var cgo = new GameObject("ObjectiveBoxCanvas", typeof(RectTransform), typeof(Canvas));
            cgo.transform.SetParent(transform, false);
            canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 1400; // above HUD (500), Planet Map (1350) and site alerts (1360); below guide spotlight (6100)
            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            cgo.AddComponent<GraphicRaycaster>();

            box = new GameObject("Objective Box", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(cgo.transform, false);
            boxRt = box.GetComponent<RectTransform>();
            boxRt.anchorMin = boxRt.anchorMax = boxRt.pivot = new Vector2(0f, 1f);
            boxRt.sizeDelta = new Vector2(BoxW, BoxH);
            box.GetComponent<Image>().color = Navy;
            box.GetComponent<Image>().raycastTarget = true;
            var outline = box.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.78f, 0.24f, 0.85f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var stripe = new GameObject("Gold Stripe", typeof(RectTransform), typeof(Image));
            stripe.transform.SetParent(box.transform, false);
            var srt = stripe.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 0f); srt.anchorMax = new Vector2(0f, 1f); srt.pivot = new Vector2(0f, 0.5f);
            srt.anchoredPosition = Vector2.zero; srt.sizeDelta = new Vector2(5f, 0f);
            stripe.GetComponent<Image>().color = Gold;
            stripe.GetComponent<Image>().raycastTarget = false;

            ageText = MakeText(box.transform, "Age", 13f, TextAlignmentOptions.MidlineLeft);
            ageText.color = Gold;
            Place(ageText.rectTransform, 14f, -4f, 124f, 20f);
            ageText.enableAutoSizing = true; ageText.fontSizeMin = 9f; ageText.fontSizeMax = 13f;

            const float pillW = 174f, pillGap = 5f;
            float px = 140f;
            for (int i = 0; i < 3; i++)
            {
                var p = new GameObject("Phase " + (i + 1), typeof(RectTransform), typeof(Image));
                p.transform.SetParent(box.transform, false);
                pillBg[i] = p.GetComponent<Image>();
                pillBg[i].raycastTarget = false;
                Place(p.GetComponent<RectTransform>(), px + i * (pillW + pillGap), -4f, pillW, 20f);
                pillText[i] = MakeText(p.transform, "Text", 12.5f, TextAlignmentOptions.Center);
                var trt = pillText[i].rectTransform;
                trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(3f, 0f); trt.offsetMax = new Vector2(-3f, 0f);
                pillText[i].enableAutoSizing = true; pillText[i].fontSizeMin = 9f; pillText[i].fontSizeMax = 12.5f;
            }

            lineText = MakeText(box.transform, "Next Objective", 16f, TextAlignmentOptions.MidlineLeft);
            lineText.color = new Color(0.95f, 0.97f, 1f, 1f);
            lineText.textWrappingMode = TextWrappingModes.Normal;
            lineText.enableAutoSizing = true; lineText.fontSizeMin = 11f; lineText.fontSizeMax = 16f;
            Place(lineText.rectTransform, 14f, -26f, LineW, 48f);

            var bgo = new GameObject("Objective Action Button", typeof(RectTransform), typeof(Image), typeof(Button));
            bgo.transform.SetParent(box.transform, false);
            actionImg = bgo.GetComponent<Image>();
            actionImg.color = new Color(0.16f, 0.46f, 0.70f, 1f);
            actionBtn = bgo.GetComponent<Button>();
            actionBtn.targetGraphic = actionImg;
            actionBtn.onClick.AddListener(OnAction);
            // HGW-409 stage 9: sits clear of the phase labels above it, even with the guide frame around it.
            Place(bgo.GetComponent<RectTransform>(), BoxW - 186f, -36f, 170f, 40f);
            actionLabel = MakeText(bgo.transform, "Label", 15f, TextAlignmentOptions.Center);
            var lrt = actionLabel.rectTransform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(4f, 2f); lrt.offsetMax = new Vector2(-4f, -2f);
            actionLabel.enableAutoSizing = true; actionLabel.fontSizeMin = 10f; actionLabel.fontSizeMax = 15f;
            actionLabel.textWrappingMode = TextWrappingModes.Normal;

            // HGW-409: a held Immigration Shuttle stays one click away.
            var sgo = new GameObject("Shuttle Button", typeof(RectTransform), typeof(Image), typeof(Button));
            sgo.transform.SetParent(box.transform, false);
            var simg = sgo.GetComponent<Image>();
            simg.color = new Color(0.20f, 0.28f, 0.42f, 1f);
            shuttleBtn = sgo.GetComponent<Button>();
            shuttleBtn.targetGraphic = simg;
            shuttleBtn.onClick.AddListener(OnShuttle);
            Place(sgo.GetComponent<RectTransform>(), BoxW - 190f, -78f, 178f, 24f);
            var sl = MakeText(sgo.transform, "Label", 12f, TextAlignmentOptions.Center);
            sl.rectTransform.anchorMin = Vector2.zero; sl.rectTransform.anchorMax = Vector2.one;
            sl.rectTransform.offsetMin = new Vector2(4f, 0f); sl.rectTransform.offsetMax = new Vector2(-4f, 0f);
            sl.text = "Immigration Shuttle (held)";
            sl.enableAutoSizing = true; sl.fontSizeMin = 9f; sl.fontSizeMax = 12f;
            sgo.SetActive(false);

            box.SetActive(false);
        }

        void OnShuttle()
        {
            var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (c == null || !c.ReopenImmigrationShuttle()) return;
            if (MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Instance.Close();
        }

        public void DebugClickShuttle() => OnShuttle();

        static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        void Update()
        {
            if (box == null) return;
            var ctrl = MainGameController.Instance;
            var c = ctrl != null ? ctrl.Colony : null;
            bool prologue = MainGamePrologueGlobe.Active;
            var hud = MainGameHUD.Instance;
            bool show = c != null && (c.TerraformChapterActive || prologue) && !c.ContractCancelled
                && !(prologue && (hud == null || hud.BriefingPanelBlocking || MainGameHUD.UpgradeScreenOpen || hud.ChromeRetracted))
                && !MainMenuUI.IsOpen && !PauseMenuUI.IsOpen && !GameOverUI.AnyVisible
                && !MainGameMilestoneCutsceneUI.IsOpen
                && !MainGameDecisionWindowUI.IsOpen && !MainGameWarmingPlanUI.IsOpen
                && !MainGameShipView3D.IsOpen && !MainGameStarshipInteriorUI.IsOpen;
            if (box.activeSelf != show) box.SetActive(show);
            if (!show) return;

            // Colony view: just under the top resource banner. Globe: the free strip above the Planet Map box.
            bool globe = MainGamePlanetMapUI.IsShowing;
            float y = globe ? (!prologue && c.TerraformChapterActive ? -10f : -3f) : -(MainGameUiLayout.BannerHeight + 24f);
            var want = new Vector2(globe ? 14f : 12f, y);
            if (boxRt.anchoredPosition != want) boxRt.anchoredPosition = want;

            if (!string.IsNullOrEmpty(pendingHighlightKey))
            {
                if (globe || Time.unscaledTime > pendingHighlightUntil) pendingHighlightKey = null;
                else
                {
                    BottomBarActionsUI.GuideInstance?.GuideScrollToHandCard(pendingHighlightKey);
                    MainGameGuideSpotlight.SpotlightHandCard(pendingHighlightKey, 1.5f);
                }
            }

            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.2f;
            model = ShownModel(c, prologue, globe);
            Render(model);
            FitPrologue(prologue || model.Crisis || model.Mission);
            bool shuttle = !prologue && c.ImmigrationShuttleWaiting;
            if (shuttleBtn.gameObject.activeSelf != shuttle) shuttleBtn.gameObject.SetActive(shuttle);
            if (shuttle)
            {
                float top = boxRt.sizeDelta.y;
                ((RectTransform)shuttleBtn.transform).anchoredPosition = new Vector2(14f, -top);
                float h = top + 30f;
                boxRt.sizeDelta = new Vector2(BoxW, h);
            }
        }

        /// <summary>The Objective Box model exactly as shown: the Age task, plus a crisis or scrammed reactor when one takes over.</summary>
        static Model ShownModel(MainGameColony c, bool prologue, bool globe)
        {
            Model model = prologue ? ComputePrologue(c, globe) : Compute(c, globe);
            if (!prologue) ApplyCrisis(c, globe, ref model);
            if (!prologue) ApplyShortage(c, globe, ref model);
            if (!prologue && !globe && CrisisInBox(c))
            {
                string extra = c.CableNoticeGuideLine();
                if (string.IsNullOrEmpty(extra) && c.ReactorNeedsCablesToColony() && !c.CableWorkPendingFor(MainGameBuildingId.Oxygen))
                    extra = "CABLE: Right-click the Atmosphere Processor and choose Connect Power.";
                if (c.NeedsGreenhouseForFood() && !c.GeoscapeShortageShown(MainGameColony.GeoscapeShortageKind.Food)) extra = (MainGameColony.StarvingGreenhouseLine + " " + extra).Trim();
                if (!string.IsNullOrEmpty(extra)) { model.Line += "\n" + extra; model.Crisis = true; }
            }
            int scram = c.ScramAwaitingRestart();
            if (scram >= 0 && !(globe && MainGamePlanetMapUI.Instance != null && MainGamePlanetMapUI.Instance.IsGeoscapeScanning)
                && model.Act != Action.DropIntoCamp)
            {
                int n = c.ScramsAwaitingRestartCount();
                string rn = MainGameColony.BuildingDisplayName(c.Board.At(scram));
                model.Line = (n > 1 ? $"{n} reactors are scrammed" : $"{rn} is scrammed") + " (0 kW). Restart to bring the power back.";
                model.Act = Action.RestartReactor;
                model.Button = n > 1 ? "Restart Reactors" : "Restart Reactor";
                model.CardKey = null;
                model.Urgent = true;
            }
            // HGW-414: one Critical-Path Mission header in the single Objective Box.
            if (!prologue && c.TerraformChapterActive)
            {
                string age = MainGameEraData.EraShortName(c.CurrentEra);
                int split = age.IndexOfAny(new[] { '·', '-' });
                if (split >= 0) age = age.Substring(0, split).Trim();
                model.AgeTitle = (age + " · " + c.CriticalPathMissionHeadline()).ToUpperInvariant();
                model.CriticalHeader = true;
            }
            // HGW-416: when sickness is cosmic-ray driven (waste is covered), explicitly tell the player to bury shelters.
            if (!prologue && c.ActiveSickCount() > 0 && c.IsRadiationDrivenSickness()
                && (model.Line == null || model.Line.IndexOf("Radiation sickness", StringComparison.OrdinalIgnoreCase) < 0))
                model.Line += "\n<size=94%><color=#FF9F43>Radiation sickness — bury shelters under regolith</color></size>";
            // HGW-425: first-time QRF cue (the pulsing QRF chip is the click target).
            if (!prologue && c.TerraformChapterActive && !c.QrfFirstTeamFormed)
            {
                if (c.CountQrfStations() <= 0 && c.QrfTeams.Count == 0)
                    model.Line += "\n<size=94%><color=#FFD166>Build a QRF Station</color></size>";
                else
                    model.Line += "\n<size=94%><color=#FFD166>Form your first QRF</color></size>";
            }
            // Prevention over firefighting (HGW-413 / HGW-414): surface calm early heads-up when no red crisis is active.
            if (!prologue && !model.Crisis && !model.Urgent && c.TryGetPreventionHeadsUp(out string headsUp))
                model.Line += "\n<size=94%><color=#FFD166>" + headsUp + "</color></size>";
            if (!prologue && model.Mission)
            {
                string side = MainGameRealisticPlanetData.Enabled ? c.ExpiringAgeEventLine() : "";
                if (side.Length == 0) side = c.UrgentSideMissionLine();
                if (side.Length > 0) model.Line += "\n" + side;
                // The header already names the active mission; keep a separate deadline only if there is no such header.
                if (!model.CriticalHeader)
                    model.Line += "\n<size=85%><color=" + (c.CriticalDeadlineNear ? "#ff8a7a" : "#ffc73d") + ">" + c.CriticalMissionLine() + "</color></size>";
            }
            else if (!prologue && MainGameRealisticPlanetData.Enabled && c.CriticalDeadlineYear > 0)
            {
                string side = c.ExpiringAgeEventLine();
                if (side.Length > 0 && !(model.Line ?? "").Contains("TROUBLE ·")) model.Line += "\n" + side;
                if (!model.CriticalHeader)
                    model.Line += "\n<size=85%><color=" + (c.CriticalDeadlineNear ? "#ff8a7a" : "#ffc73d") + ">" + c.RealisticDeadlineLine() + "</color></size>";
            }
            return model;
        }

        /// <summary>HGW-407 pass 7: the next step the Objective Box shows on the Globe, for the Globe PROJECTS "Next goal" line.</summary>
        public static string ShownNextStepOnGlobe(MainGameColony c)
        {
            if (c == null) return "";
            string line = ShownModel(c, MainGamePrologueGlobe.Active, true).Line ?? "";
            int nl = line.IndexOf('\n');
            if (nl >= 0) line = line.Substring(0, nl);
            if (line.StartsWith("Next: ", StringComparison.Ordinal)) line = line.Substring(6);
            else if (line.StartsWith("Scanning ", StringComparison.Ordinal))
            {
                int arrow = line.IndexOf(" \u2192 ", StringComparison.Ordinal);
                if (arrow >= 0) line = line.Substring(arrow + 3);
            }
            return line.Trim();
        }

        void Render(Model m)
        {
            ageText.text = MainGameUiText.SanitizeForTmp(m.AgeTitle ?? "");
            criticalObjectiveLayout = m.CriticalHeader;
            // The old step-tab row is gone, so the header can use the full width.
            ageText.textWrappingMode = TextWrappingModes.NoWrap;
            ageText.overflowMode = TextOverflowModes.Ellipsis;
            Place(ageText.rectTransform, 14f, criticalObjectiveLayout ? -7f : -4f, BoxW - 28f, criticalObjectiveLayout ? 24f : 20f);
            ageText.fontSizeMin = criticalObjectiveLayout ? 13f : 9f;
            ageText.fontSizeMax = criticalObjectiveLayout ? 16f : 13f;
            lineText.alignment = criticalObjectiveLayout ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft;
            lineText.lineSpacing = criticalObjectiveLayout ? 5f : 0f;
            lineText.paragraphSpacing = criticalObjectiveLayout ? 6f : 0f;
            lineText.rectTransform.anchoredPosition = new Vector2(14f, criticalObjectiveLayout ? -38f : -26f);
            // HGW-413: strip 1./2./3. step-tab row completely ("everything earns its place").
            for (int i = 0; i < 3; i++)
                if (pillBg[i] != null && pillBg[i].gameObject.activeSelf) pillBg[i].gameObject.SetActive(false);
            lineText.text = MainGameUiText.SanitizeForTmp(m.Line ?? "");
            bool hasBtn = m.Act != Action.None && !string.IsNullOrEmpty(m.Button);
            // HGW-413: remove duplicate Go to Globe button from Objective Box (single OPEN GLOBE (M) sits bottom-right).
            if (!MainGamePlanetMapUI.IsShowing && m.Act == Action.GoToGlobe) hasBtn = false;
            // HGW-408: the Globe has one Return to Camp button, which carries this action.
            if (MainGamePlanetMapUI.IsShowing && MainGamePlanetMapUI.CleanGlobe && (m.Act == Action.ReturnToCamp || m.Act == Action.CloseGlobe)) hasBtn = false;
            if (actionBtn.gameObject.activeSelf != hasBtn) actionBtn.gameObject.SetActive(hasBtn);
            float lw = !hasBtn ? BoxW - 28f : LineW;
            if (!Mathf.Approximately(lineText.rectTransform.sizeDelta.x, lw)) lineText.rectTransform.sizeDelta = new Vector2(lw, 48f);
            if (hasBtn)
            {
                actionLabel.text = MainGameUiText.SanitizeForTmp(m.Button);
                actionImg.color = m.Urgent ? new Color(0.70f, 0.18f, 0.16f, 1f)
                    : m.Act == Action.ReturnToCamp || m.Act == Action.BuildCard ? new Color(0.16f, 0.52f, 0.32f, 1f)
                    : m.Act == Action.ContinueScan ? new Color(0.70f, 0.46f, 0.10f, 1f)
                    : new Color(0.16f, 0.46f, 0.70f, 1f);
            }
        }

        // ── HGW-408 Prologue ────────────────────────────────────────────────────
        void FitPrologue(bool on)
        {
            float h = BoxH;
            ((RectTransform)actionBtn.transform).anchoredPosition = new Vector2(BoxW - 186f, criticalObjectiveLayout ? -42f : -36f);
            if (criticalObjectiveLayout)
            {
                bool hasAction = actionBtn.gameObject.activeSelf;
                float width = hasAction ? LineW : BoxW - 28f;
                lineText.enableAutoSizing = false;
                lineText.fontSize = 15f;
                lineText.overflowMode = TextOverflowModes.Overflow;
                float required = lineText.GetPreferredValues(lineText.text, width, 0f).y + 6f;
                float bodyHeight = Mathf.Max(44f, required);
                lineText.rectTransform.sizeDelta = new Vector2(width, bodyHeight);
                h = Mathf.Max(38f + bodyHeight + 10f, hasAction ? 96f : 0f);
                if (!Mathf.Approximately(boxRt.sizeDelta.y, h)) boxRt.sizeDelta = new Vector2(BoxW, h);
                return;
            }
            if (on)
            {
                bool btn = actionBtn.gameObject.activeSelf;
                float w = btn ? LineW : BoxW - 28f;
                lineText.enableAutoSizing = false;
                lineText.fontSize = 15f;
                float need = lineText.GetPreferredValues(lineText.text, w, 0f).y + 4f;
                float lh = Mathf.Clamp(need, 48f, 170f);
                lineText.enableAutoSizing = true; lineText.fontSizeMax = 15f; lineText.fontSizeMin = 11f;
                lineText.rectTransform.sizeDelta = new Vector2(w, lh);
                h = Mathf.Max(28f + lh, btn ? 88f : 0f);
            }
            else
            {
                lineText.fontSizeMax = 16f;
                lineText.rectTransform.sizeDelta = new Vector2(lineText.rectTransform.sizeDelta.x, 48f);
                if (actionBtn.gameObject.activeSelf) h = 88f;
            }
            if (!Mathf.Approximately(boxRt.sizeDelta.y, h)) boxRt.sizeDelta = new Vector2(BoxW, h);
        }

        /// <summary>Keeps the Prologue Objective Box to its first instructions.</summary>
        static string ShortPrologueLine(string line)
        {
            if (string.IsNullOrEmpty(line) || line.Length <= 150) return line;
            // HGW-407 pass 4: the POWER instruction is never trimmed away; only the lead is shortened.
            int pw = line.IndexOf("POWER: ", StringComparison.Ordinal);
            if (pw > 0)
            {
                string lead = line.Substring(0, pw).Trim();
                string power = line.Substring(pw).Trim();
                int prep = power.IndexOf(" Optional prep:", StringComparison.Ordinal);
                if (prep > 0) power = power.Substring(0, prep);
                power = power.Replace("The ship battery powers the camp for now. The Kilopower Unit is in the cargo hold. ", "")
                    .Replace(" Once it is online, the cord crew cables it to the Starship.", "");
                int setup = power.IndexOf(" Kilopower Unit being set up", StringComparison.Ordinal);
                if (setup > 0 && power.Contains("now.")) power = power.Substring(0, setup);
                int day1 = power.IndexOf("Day 1, deploy the Kilopower", StringComparison.Ordinal);
                if (day1 > 0) power = "POWER: " + power.Substring(day1);
                if (power.Length > 170)
                {
                    int dep = power.IndexOf("Deploy ", StringComparison.Ordinal);
                    if (dep < 0) dep = power.IndexOf("Build a Windmill now", StringComparison.Ordinal);
                    if (dep > 0)
                    {
                        int from = power.LastIndexOf(". ", dep - 2, StringComparison.Ordinal);
                        power = "POWER: " + power.Substring(from > 0 ? from + 2 : dep);
                    }
                    else power = TrimLead(power, 150);
                }
                string shortLead = TrimLead(lead, 110);
                if (shortLead.Length > 130)
                {
                    int first = shortLead.IndexOf(". ", StringComparison.Ordinal);
                    if (first > 15)
                    {
                        string head = shortLead.Substring(0, first + 1);
                        foreach (var tail in new[] { MainGameGuidance.RunTimeHint, "Press ADVANCE TIME.", "Time is running." })
                            if (lead.Contains(tail) && !head.Contains(tail)) { head += " " + tail; break; }
                        shortLead = head;
                    }
                }
                return shortLead + "\n" + power;
            }
            return TrimLead(line, 150);
        }

        static string TrimLead(string line, int max)
        {
            if (string.IsNullOrEmpty(line) || line.Length <= max) return line;
            int paren = line.IndexOf(" (", System.StringComparison.Ordinal);
            while (paren > 0)
            {
                int end = -1, depth = 0;
                for (int j = paren + 1; j < line.Length; j++)
                {
                    if (line[j] == '(') depth++;
                    else if (line[j] == ')' && --depth == 0) { end = j; break; }
                }
                if (end < 0) break;
                if (end - paren > 24)
                {
                    line = line.Remove(paren, end - paren + 1);
                    if (paren < line.Length && line[paren] == ' ' && paren + 1 < line.Length && char.IsUpper(line[paren + 1])) line = line.Insert(paren, ".");
                    else if (paren < line.Length && line[paren] == '\n') line = line.Insert(paren, ".");
                }
                paren = line.IndexOf(" (", end - paren > 24 ? paren : end, System.StringComparison.Ordinal);
            }
            if (line.Length <= max) return line;
            int cut = line.LastIndexOf(". ", max, System.StringComparison.Ordinal);
            if (cut < 50) cut = line.IndexOf(". ", 50, System.StringComparison.Ordinal);
            if (cut > 0 && cut < line.Length - 2)
            {
                string head = line.Substring(0, cut + 1);
                foreach (var tail in new[] { MainGameGuidance.RunTimeHint, "Press ADVANCE TIME.", "Time is running." })
                    if (line.Contains(tail) && !head.Contains(tail)) return head + " " + tail;
                return head;
            }
            return line;
        }

        public static Model ComputePrologue(MainGameColony c, bool globe)
        {
            int step = c.MainGameStep;
            int phase = step <= 1 ? 0 : step <= 3 ? 1 : 2;
            var m = new Model
            {
                AgeTitle = $"PROLOGUE · STEP {step + 1}",
                Phases = new[] { "Water", "Air & Beds", "Storm" },
                PhaseDone = new[] { phase > 0, phase > 1, false },
                ActivePhase = phase
            };
            string line = MainGameGuidance.ActionHint(c, out _, out _) ?? "";
            if (line.StartsWith("DO THIS:", System.StringComparison.Ordinal)) line = line.Substring(8).Trim();
            if (MainGamePrologueGlobe.Searching && MainGamePrologueGlobe.Wanted(c) != MainGamePrologueGlobe.Survey.None)
                line = MainGameSurveyMission.Instance.ProgressLine() + ".";
            else if (globe && MainGamePrologueGlobe.Wanted(c) == MainGamePrologueGlobe.Survey.None
                && MainGamePrologueGlobe.Current(c) == MainGamePrologueGlobe.Survey.SecondIce)
                line = MainGamePrologueGlobe.Searching ? MainGameSurveyMission.Instance.ProgressLine() + "."
                    : "Scan for the second ice deposit: click a ? on the map and press SCAN.";
            if (globe)
            {
                var gm = MainGamePlanetMapUI.Instance;
                bool running = gm != null && gm.IsGeoscapeScanning;
                string adv = running ? "Time is running." : "Press ADVANCE TIME.";
                line = line.Replace(MainGameGuidance.RunTimeHint, adv).Replace("open the Globe (M), ", "").Replace("Open the Globe (M), c", "C").Replace(" on the Globe (M)", "");
            }
            m.Line = ShortPrologueLine(line);
            MainGameGuideSpotlight.PrologueNext(c, out string card, out bool toGlobe, out bool survey, out _);
            var map = MainGamePlanetMapUI.Instance;
            if (globe)
            {
                if (map != null && map.IsGeoscapeScanning) return m;
                if (!toGlobe) { m.Act = Action.ReturnToCamp; m.Button = "Return to Camp"; m.CardKey = card; }
                return m;
            }
            if (toGlobe) { m.Act = Action.GoToGlobe; m.Button = survey ? "Go to Globe" : "Advance Time"; }
            else if (!string.IsNullOrEmpty(card)) { m.Act = Action.BuildCard; m.Button = MainGameGuideSpotlight.PrologueCardCue(c, card); m.CardKey = card; }
            return m;
        }

        /// <summary>HGW-407 pass 5: Age I crises show here instead of on a second DO THIS bar.</summary>
        public static bool CrisisInBox(MainGameColony c) =>
            c != null && MainGamePlanetMapUI.CleanGlobe && !MainGameSpectate.IsActive
            && c.TerraformChapterActive && (c.CurrentEra == MarsEra.FrontierLanding || c.CriticalMission != null) && c.ActiveCampIndex == 0;

        public static bool ShowsTrouble => Instance != null && Instance.model.Act == Action.DropIntoCamp && (Instance.model.Line ?? "").Contains("TROUBLE");

        /// <summary>HGW-407: a coming shortage and its fix, in every Age.</summary>
        static void ApplyShortage(MainGameColony c, bool globe, ref Model m)
        {
            if (MainGameSpectate.IsActive || !c.TryGetGeoscapeShortage(out var s)) return;
            bool scanning = globe && MainGamePlanetMapUI.Instance != null && MainGamePlanetMapUI.Instance.IsGeoscapeScanning;
            m.Crisis = true;
            if (scanning || m.Act == Action.DropIntoCamp || (m.Urgent && !string.IsNullOrEmpty(m.CardKey)))
            {
                m.Line += "\n" + s.Line;
                return;
            }
            m.Line = s.Line;
            m.Urgent = true;
            m.CardKey = s.CardKey;
            if (globe) { m.Act = Action.ReturnToCamp; m.Button = "Return to Camp"; }
            else if (!string.IsNullOrEmpty(s.CardKey)) { m.Act = Action.BuildCard; m.Button = s.Button; }
            else { m.Act = Action.None; m.Button = ""; }
        }

        static void ApplyCrisis(MainGameColony c, bool globe, ref Model m)
        {
            if (!CrisisInBox(c) || !c.TryGetAgeOneCrisis(out var cr)) return;
            m.Crisis = true;
            if (!cr.Actionable || m.Act == Action.DropIntoCamp)
            {
                m.Line += "\n" + cr.Line;
                return;
            }
            m.Line = cr.Line;
            m.Urgent = true;
            m.CardKey = cr.CardKey;
            if (cr.RemoteSector >= 0)
            {
                if (cr.Button == "Open Globe") { m.Act = globe ? Action.None : Action.GoToGlobe; m.Button = globe ? "" : cr.Button; }
                else { m.Act = Action.DropIntoCamp; m.Sector = cr.RemoteSector; m.Button = cr.Button; }
            }
            else if (globe) { m.Act = Action.ReturnToCamp; m.Button = "Return to Camp"; }
            else { m.Act = Action.BuildCard; m.Button = cr.Button; }
        }

        // ── Objective model ─────────────────────────────────────────────────────

        static bool BuiltOrQueued(MainGameColony c, MainGameBuildingId id)
        {
            return c.IsBuiltOrBuilding(id);
        }

        static bool ResearchDone(MainGameColony c, MainGameResearchId id) => c.Research != null && c.Research.IsUnlocked(id);

        struct Task
        {
            public int Phase;
            public string Name;
            public string CardKey;
            public MainGameBuildingId Building;
            public bool NeedsMaterials;
            public bool Research;
            public bool GlobeGoal;
            public bool WaitGoal;
            public bool IronGuide;
            public bool CableLab;
            public string Plain;
            public Action MissionAct;
            public string MissionButton;
        }

        static Task BuildTask(int phase, string name, string cardKey, MainGameBuildingId id) =>
            new Task { Phase = phase, Name = name, CardKey = cardKey, Building = id, NeedsMaterials = true };

        public static Model Compute(MainGameColony c, bool globe)
        {
            var m = new Model { Phases = new string[3], PhaseDone = new bool[3] };
            int era = (int)c.CurrentEra;
            m.AgeTitle = MainGameEraData.EraShortName(c.CurrentEra).ToUpperInvariant();
            Task t;
            switch (c.CurrentEra)
            {
                case MarsEra.FrontierLanding: t = AgeOne(c, m); break;
                default: t = c.CriticalMission != null ? AgeOne(c, m) : LaterAge(c, m); break;
            }
            if (c.CriticalMission != null) { m.Mission = true; m.Guide = c.CriticalNextStep(); }
            if (RoverPending(c))
            {
                bool earlier = !BuiltOrQueued(c, MainGameBuildingId.WasteRecycler)
                    || !(c.ScienceLabCount > 0 || BuiltOrQueued(c, MainGameBuildingId.ScienceLab))
                    || (!BuiltOrQueued(c, MainGameBuildingId.RegolithProcessor) && ResearchDone(c, MainGameResearchId.RegolithProcessing));
                if (!earlier || c.CriticalMission != null)
                {
                    int iron = c.GetStock(MainGameResourceId.Iron);
                    if (NeedsIronForRover(c))
                    {
                        string ironText = IronGuideText(c);
                        if (!globe && CanGuideIronExtractor(c))
                        {
                            int need = MainGameMobilityData.RoverIronCost - iron;
                            t = new Task { Phase = 2, Name = "Build Iron Ore Extractor", CardKey = IronCardKey,
                                Plain = $"Need {need} more Iron for Pressurized Rover — Build Iron Ore Extractor on a surveyed Iron deposit" };
                        }
                        else t = new Task { Phase = 2, Name = ironText, Plain = ironText, GlobeGoal = true, IronGuide = true };
                    }
                    else if (iron >= MainGameMobilityData.RoverIronCost
                        && c.GetStock(MainGameResourceId.Minerals) >= MainGameMobilityData.RoverMaterialsCost)
                    {
                        t = new Task { Phase = 2, Name = "Build Pressurized Rover", Plain = "Build Pressurized Rover (10 Iron + 20 Mat ready)", GlobeGoal = true };
                        if (c.CriticalMission != null) { t.MissionAct = Action.MissionRover; t.MissionButton = "Build Rover"; }
                    }
                    else if (iron >= MainGameMobilityData.RoverIronCost)
                    {
                        int need = MainGameMobilityData.RoverMaterialsCost - c.GetStock(MainGameResourceId.Minerals);
                        string text = $"Need {need} more Materials for Pressurized Rover — Advance Time on Globe";
                        t = new Task { Phase = 2, Name = text, Plain = text, GlobeGoal = true };
                    }
                }
            }
            _ = era;
            m.ActivePhase = Mathf.Clamp(t.Phase, 0, 2);

            int mats = c.GetStock(MainGameResourceId.Minerals);
            int cost = t.NeedsMaterials ? c.PlacementCost(t.Building) : 0;
            bool shortMats = t.NeedsMaterials && cost > 0 && mats < cost;
            string goal = t.NeedsMaterials && cost > 0 ? $"{t.Name} ({mats}/{cost} Mat)"
                : t.NeedsMaterials && c.ShipCargoLeft(t.Building) > 0 ? $"{t.Name} (free from ship cargo)" : t.Name;
            if (!string.IsNullOrEmpty(t.Plain)) goal = t.Plain;

            var map = MainGamePlanetMapUI.Instance;
            bool scanning = globe && map != null && map.IsGeoscapeScanning;
            var scan = c.ActiveGlobeAnomaly;

            // Urgent camp trouble first (TROUBLE · NNd) so emergencies are never missed.
            int troubleSite = -1; float troubleDays = float.MaxValue;
            for (int i = 0; i < c.PlanetSectors.Count; i++)
            {
                var p = c.ActiveSiteAgeProblem(i);
                if (p == null || !c.PlanetSectors[i].Founded) continue;
                if (MainGameRealisticPlanetData.Enabled && !c.SiteTroubleIsCritical(p)) continue;
                if (p.remainingDays < troubleDays) { troubleDays = p.remainingDays; troubleSite = i; }
            }

            if (globe && scan != null)
            {
                int pct = Mathf.RoundToInt(scan.Progress01 * 100f);
                m.Line = $"Scanning {(scan.isTimedOpportunity ? "!" : "?")} Anomaly ({pct}%) → {goal}";
            }
            else m.Line = "Next: " + goal;

            if (troubleSite >= 0)
            {
                string camp = c.PlanetSectors[troubleSite].Def.Name;
                m.Line += $"\nTROUBLE · {MainGameAgeEventData.Short(troubleDays)} · {camp}";
                m.Act = Action.DropIntoCamp;
                m.Sector = troubleSite;
                m.Button = $"Drop into {camp}";
                m.Urgent = true;
                return m;
            }

            if (globe && t.IronGuide)
            {
                if (scanning) { m.Act = Action.None; m.Button = ""; }
                else if (scan != null) { m.Act = Action.ContinueScan; m.Button = "Continue Scan"; }
                else if (IronScanWanted(c)) { m.Act = Action.ScanAnomaly; m.Button = "Scan for Iron"; }
                else if (FindIronAnomaly(c) != null) { m.Act = Action.ScanAnomaly; m.Button = "Scan ? Anomaly"; }
                else if (CanGuideIronExtractor(c))
                {
                    m.Act = Action.ReturnToCamp; m.Button = "Return to Camp"; m.CardKey = IronCardKey;
                }
                else { m.Act = Action.None; m.Button = ""; }
                return m;
            }

            if (t.CableLab) { m.Act = Action.CableLab; m.Button = "Cable Science Lab"; return m; }
            if (t.MissionAct != Action.None)
            {
                bool onGlobe = t.MissionAct == Action.MissionRover || t.MissionAct == Action.MissionSector || t.MissionAct == Action.MissionProject;
                if (onGlobe && scanning) { m.Act = Action.None; m.Button = ""; return m; }
                if (onGlobe && !globe) { m.Act = Action.GoToGlobe; m.Button = "Go to Globe"; return m; }
                if (globe && t.MissionAct == Action.MissionRover) { m.Act = Action.None; m.Button = ""; return m; }
                if (globe && m.Guide.Act == MainGameMissionAct.Hopper && map != null && map.GuideBuildHopperButton != null) { m.Act = Action.None; m.Button = ""; return m; }
                if (globe && t.MissionAct == Action.MissionSector && m.Guide.Act != MainGameMissionAct.Hopper && map != null && map.GuideSelected == m.Guide.Sector && map.GuideFoundButton != null) { m.Act = Action.None; m.Button = ""; return m; }
                m.Act = t.MissionAct; m.Button = t.MissionButton; m.Sector = m.Guide.Sector; return m;
            }
            if (globe)
            {
                if (t.NeedsMaterials && !shortMats)
                {
                    m.Act = Action.ReturnToCamp; m.Button = "Return to Camp"; m.CardKey = t.CardKey;
                }
                else if (t.Research)
                {
                    m.Act = Action.OpenResearch; m.Button = "Open Research";
                }
                else if (scanning)
                {
                    m.Act = Action.None; m.Button = "";
                }
                else if (scan != null)
                {
                    m.Act = Action.ContinueScan; m.Button = "Continue Scan";
                }
                else if (t.WaitGoal)
                {
                    m.Act = Action.AdvanceTime; m.Button = "Advance Time";
                    if (m.Mission && m.Guide.Speed > 0 && MainGameLongStepData.Enabled)
                        m.Button = "Fast-forward";
                }
                else if (shortMats || t.GlobeGoal)
                {
                    m.Act = Action.ScanAnomaly; m.Button = "Scan ? Anomaly";
                }
                else
                {
                    m.Act = Action.CloseGlobe; m.Button = "Return to Camp";
                }
                return m;
            }

            if (t.CardKey == IronCardKey && !t.NeedsMaterials)
            {
                m.Act = Action.BuildCard; m.Button = "Build " + IronCardKey; m.CardKey = IronCardKey;
                return m;
            }
            if (t.Research) { m.Act = Action.OpenResearch; m.Button = "Open Research"; }
            else if (shortMats) { m.Act = Action.GoToGlobe; m.Button = "Go to Globe"; }
            else if (t.NeedsMaterials) { m.Act = Action.BuildCard; m.Button = "Build " + t.CardKey; m.CardKey = t.CardKey; }
            else if (t.WaitGoal) { m.Act = Action.GoToGlobe; m.Button = "Advance Time"; }
            else if (t.GlobeGoal) { m.Act = Action.GoToGlobe; m.Button = "Go to Globe"; }
            else { m.Act = Action.None; m.Button = ""; }
            return m;
        }

        static Task AgeOne(MainGameColony c, Model m)
        {
            var cm = c.CriticalMission;
            if (cm == null) return LegacyAgeOne(c, m);
            for (int i = 0; i < 3; i++)
            {
                m.Phases[i] = cm.Phases[i];
                m.PhaseDone[i] = (c.ActiveCampIndex == 0 || cm.Era != MarsEra.FrontierLanding) && c.CriticalPhaseDone(i);
            }
            var g = c.CriticalNextStep();
            int ph = g.Phase;
            switch (g.Act)
            {
                case MainGameMissionAct.Build:
                {
                    var t = BuildTask(ph, g.Text, g.CardKey, g.Building);
                    int cost = c.PlacementCost(g.Building), mats = c.GetStock(MainGameResourceId.Minerals);
                    if (cost > 0 && mats < cost) t.Plain = $"{g.Text} — need {cost - mats} more Materials, advance time on the Globe";
                    return t;
                }
                case MainGameMissionAct.Research:
                {
                    var t = ResearchTask(c, ph, g.Research);
                    if (t.Research && g.Text.Contains("(needed for")) t.Plain = g.Text;
                    return t;
                }
                case MainGameMissionAct.Wait:
                    return new Task { Phase = ph, Name = g.Text, Plain = g.Text, GlobeGoal = true, WaitGoal = true };
                case MainGameMissionAct.Materials:
                    return new Task { Phase = ph, Name = g.Text, Plain = g.Text, GlobeGoal = true, WaitGoal = true };
                case MainGameMissionAct.Rover:
                    return new Task { Phase = ph, Name = g.Text, Plain = g.Text, MissionAct = Action.MissionRover, MissionButton = "Build Rover" };
                case MainGameMissionAct.Hopper:
                    return new Task { Phase = ph, Name = g.Text, Plain = g.Text, MissionAct = Action.MissionSector, MissionButton = "Show Hopper" };
                case MainGameMissionAct.Visit:
                    return new Task { Phase = ph, Name = g.Text, Plain = g.Text, MissionAct = Action.DropIntoCamp, MissionButton = "Go to " + c.PlanetSectors[g.Sector].Def.Name };
                case MainGameMissionAct.Sector:
                    return new Task { Phase = ph, Name = g.Text, Plain = g.Text, MissionAct = Action.MissionSector, MissionButton = "Show " + c.PlanetSectors[g.Sector].Def.Name };
                case MainGameMissionAct.Project:
                    return new Task { Phase = ph, Name = g.Text, Plain = g.Text, MissionAct = Action.MissionProject, MissionButton = "Open PROJECTS" };
                case MainGameMissionAct.Repair:
                    return new Task { Phase = ph, Name = g.Text, Plain = g.Text, MissionAct = Action.MissionRepair, MissionButton = "Approve Repair" };
                case MainGameMissionAct.Cable:
                    return new Task { Phase = ph, Name = g.Text, Plain = g.Text, MissionAct = Action.MissionCable, MissionButton = "Cable " + MainGameData.Get(g.Building).DisplayName };
                case MainGameMissionAct.HomeCamp:
                    return new Task { Phase = ph, Name = g.Text, Plain = g.Text, MissionAct = Action.DropIntoCamp, MissionButton = "Go to Landing Basin" };
                default:
                    return new Task { Phase = ph, Name = g.Text, Plain = g.Text };
            }
        }

        static Task LegacyAgeOne(MainGameColony c, Model m)
        {
            m.Phases[0] = "Stabilize Camp";
            m.Phases[1] = "Start Warming";
            m.Phases[2] = "Grow Colony";
            bool waste = BuiltOrQueued(c, MainGameBuildingId.WasteRecycler);
            bool lab = c.ScienceLabCount > 0 || c.CountStanding(MainGameBuildingId.ScienceLab) > 0;
            bool regolith = BuiltOrQueued(c, MainGameBuildingId.RegolithProcessor);
            bool ghg = c.ActiveGhgFactoryCount > 0 || c.GhgFactoryBuiltCount > 0 || c.GhgFactorySitesCount > 0;
            long pop = Math.Max(c.PlanetaryPopulation, c.Colonists);
            bool habitatDone = pop >= 50 || c.TotalBeds() > c.Colonists + 1;
            m.PhaseDone[0] = waste && lab;
            m.PhaseDone[1] = regolith && ghg;
            m.PhaseDone[2] = false;

            if (!waste) return BuildTask(0, "Build Waste Recycler", "Waste Recycler", MainGameBuildingId.WasteRecycler);
            if (!lab)
            {
                if (c.CountSitesOf(MainGameBuildingId.ScienceLab) > 0)
                    return new Task { Phase = 0, Name = "Science Lab is being built", Plain = "Science Lab is being built — advance time on the Globe", GlobeGoal = true, WaitGoal = true };
                return BuildTask(0, "Build Science Lab", "Science Lab", MainGameBuildingId.ScienceLab);
            }
            // HGW-408: Sabatier Fuel comes first; Greenhouse Gas Factories and the Pressurized Rover both need it.
            if (!ResearchDone(c, MainGameResearchId.SabatierFuel) && !ResearchDone(c, MainGameResearchId.GreenhouseGasFactories) && !ghg)
                return ResearchTask(c, 1, MainGameResearchId.SabatierFuel);
            if (!regolith)
            {
                if (!ResearchDone(c, MainGameResearchId.RegolithProcessing))
                    return ResearchTask(c, 1, MainGameResearchId.RegolithProcessing);
                return BuildTask(1, "Build Regolith Processor", "Regolith Processor", MainGameBuildingId.RegolithProcessor);
            }
            if (!ghg)
            {
                if (!ResearchDone(c, MainGameResearchId.GreenhouseGasFactories))
                    return ResearchTask(c, 1, MainGameResearchId.GreenhouseGasFactories);
                return BuildTask(1, "Build GHG Factory", "GHG Factory", MainGameBuildingId.GhgFactory);
            }
            if (!habitatDone) return BuildTask(2, c.CountFinished(MainGameBuildingId.Habitat) > 0 ? "Build another Modular Habitat Dome" : "Build Modular Habitat Dome", "Habitat", MainGameBuildingId.Habitat);

            // Age I terraforming / outpost target: the real Age II gate (founded sites, warming, -50 C, air).
            if (c.FoundedCampCount < 2)
                return new Task { Phase = 2, Name = "Found a 2nd camp (outpost)", GlobeGoal = true };
            if (c.TerraformMilestone <= MainGameWorksData.GoalIndex("warming"))
                return new Task { Phase = 2, Name = $"Warm Mars to {MainGameAgeOneMission.WarmGoal:0}°C (now {c.PlanetTemperature:0.0}°C)", GlobeGoal = true };
            return new Task { Phase = 2, Name = $"Reach Age II: {c.NextEraRequirementSummary()}", GlobeGoal = true };
        }

        static Task ResearchTask(MainGameColony c, int phase, MainGameResearchId id)
        {
            string name = MainGameResearch.DisplayName(id);
            bool active = c.Research != null && c.Research.Active == id;
            // HGW-407 pass 6: say why research is stuck instead of claiming the lab is working.
            string stall = c.ResearchStallLine();
            if (stall.Length > 0)
            {
                int lab = c.UnpoweredLab();
                if (c.LabNeedsCable())
                    return new Task { Phase = phase, Name = "Power the Science Lab", CableLab = true, Plain = stall };
                if (lab >= 0 && !c.CableWorkPending(lab) && !c.IsUnplugged(lab) && !c.PowerSwitchedOff(lab))
                    return new Task { Phase = phase, Name = "Power the Science Lab", CardKey = "Windmill", Building = MainGameBuildingId.WindTurbine, NeedsMaterials = true, Plain = stall };
                if (lab >= 0 && c.CableWorkPending(lab))
                    return new Task { Phase = phase, Name = "Power the Science Lab", WaitGoal = true, Plain = stall + " Advance time on the Globe." };
                if (active || lab >= 0)
                    return new Task { Phase = phase, Name = "Research " + name, Plain = stall };
            }
            return new Task { Phase = phase, Name = "Research " + name, Research = !active, WaitGoal = active,
                Plain = active ? $"Researching {name} — advance time on the Globe" : $"Research {name} (Science Lab)" };
        }

        static Task LaterAge(MainGameColony c, Model m)
        {
            int Goal(string key) => MainGameWorksData.GoalIndex(key);
            int ms = c.TerraformMilestone;
            bool past(string key) => ms > Goal(key);
            if (MainGameRealisticPlanetData.Enabled)
            {
                var r = c.RealisticPlanet;
                switch (c.CurrentEra)
                {
                    case MarsEra.IndustrialOutposts:
                        m.Phases[0] = "Seed Microbes"; m.Phases[1] = "Algae & Polar CO2"; m.Phases[2] = "Grow the Colony";
                        m.PhaseDone[0] = c.MicrobesSeeded;
                        m.PhaseDone[1] = c.AgeTwoLifeMet && c.PolarReleaseRunning;
                        m.PhaseDone[2] = c.PlanetaryPopulation >= MainGameEraData.EraMinPopulation(MarsEra.AtmosphericDawn);
                        break;
                    case MarsEra.AtmosphericDawn:
                        m.Phases[0] = "Build Oxygen"; m.Phases[1] = "Lichen & Moss"; m.Phases[2] = "Grow Population";
                        m.PhaseDone[0] = r.S.o2 >= MainGameRealisticPlanetData.LichenMinO2 || c.LichenSeeded;
                        m.PhaseDone[1] = c.AgeThreeLichenMet;
                        m.PhaseDone[2] = c.PlanetaryPopulation >= MainGameEraData.EraMinPopulation(MarsEra.GreenFrontier);
                        break;
                    case MarsEra.GreenFrontier:
                        m.Phases[0] = "Plants 50%"; m.Phases[1] = "Oxygen 3 kPa"; m.Phases[2] = "Grow Population";
                        m.PhaseDone[0] = r.S.plants >= MainGameRealisticPlanetData.AgeFourPlants;
                        m.PhaseDone[1] = r.S.o2 >= MainGameRealisticPlanetData.AgeFourO2;
                        m.PhaseDone[2] = c.PlanetaryPopulation >= MainGameEraData.EraMinPopulation(MarsEra.LivingWorld);
                        break;
                    default:
                        m.Phases[0] = "Breathable Air"; m.Phases[1] = "Seas & Plant Cover"; m.Phases[2] = "Living Planet";
                        m.PhaseDone[0] = r.Breathable;
                        m.PhaseDone[1] = r.WaterCover >= MainGameRealisticPlanetData.WinWater && r.S.plants >= MainGameRealisticPlanetData.WinPlants;
                        m.PhaseDone[2] = c.LivingPlanetWon;
                        break;
                }
            }
            else switch (c.CurrentEra)
            {
                case MarsEra.IndustrialOutposts:
                    m.Phases[0] = "Expand Outposts"; m.Phases[1] = "Local Industry"; m.Phases[2] = "Thicken Air";
                    m.PhaseDone[0] = c.FoundedCampCount >= 3;
                    m.PhaseDone[1] = past("mining");
                    m.PhaseDone[2] = past("armstrong");
                    break;
                case MarsEra.AtmosphericDawn:
                    m.Phases[0] = "Magnetic Shield"; m.Phases[1] = "Thaw & Standing Water"; m.Phases[2] = "Clean Soil";
                    m.PhaseDone[0] = past("shield");
                    m.PhaseDone[1] = past("thaw");
                    m.PhaseDone[2] = past("soil");
                    break;
                case MarsEra.GreenFrontier:
                    m.Phases[0] = "Seed Plants"; m.Phases[1] = "Grow Biosphere"; m.Phases[2] = "Thicken Air & Seas";
                    m.PhaseDone[0] = past("plants");
                    m.PhaseDone[1] = past("oxygen5");
                    m.PhaseDone[2] = past("water30");
                    break;
                default:
                    m.Phases[0] = "Breathable Air"; m.Phases[1] = "Seas & Plant Cover"; m.Phases[2] = "Living Planet";
                    m.PhaseDone[0] = past("oxygen10");
                    m.PhaseDone[1] = past("plants70");
                    m.PhaseDone[2] = c.LivingPlanetWon;
                    break;
            }
            int phase = !m.PhaseDone[0] ? 0 : !m.PhaseDone[1] ? 1 : 2;
            if (c.CurrentEra == MarsEra.IndustrialOutposts && phase == 0 && c.FoundedCampCount < 3)
                return new Task { Phase = 0, Name = $"Found outposts ({c.FoundedCampCount}/3 camps)", GlobeGoal = true };
            string goal = ms < MainGameWorksData.Goals.Length ? MainGameWorksData.Goals[ms].Title : "Mars is a living planet";
            if (MainGameRealisticPlanetData.Enabled && ms < MainGameWorksData.Goals.Length) goal = c.GoalProgress(ms);
            if (c.ActiveCampIndex > 0)
            {
                string campSteps = c.TerraformObjectiveText();
                if (!string.IsNullOrEmpty(campSteps)) goal = campSteps;
            }
            return new Task { Phase = phase, Name = goal, Plain = goal, GlobeGoal = true };
        }

        // ── Iron before the Pressurized Rover (display + navigation only) ──
        public const string IronCardKey = "Iron Ore Extractor";

        public static bool RoverPending(MainGameColony c) =>
            c != null && c.TerraformChapterActive && c.CurrentEra == MarsEra.FrontierLanding
            && ResearchDone(c, MainGameResearchId.PressurizedRover)
            && !c.HasRover && (c.CriticalMission != null ? c.CriticalNextStep().Act == MainGameMissionAct.Rover : c.FoundedCampCount < 2);

        public static bool NeedsIronForRover(MainGameColony c)
        {
            if (!RoverPending(c) || c.GetStock(MainGameResourceId.Iron) >= MainGameMobilityData.RoverIronCost) return false;
            // The Regolith Processor still comes first when it is unlocked and not built or queued.
            if (c.CriticalMission == null && ResearchDone(c, MainGameResearchId.RegolithProcessing)
                && !BuiltOrQueued(c, MainGameBuildingId.RegolithProcessor)) return false;
            return true;
        }

        static float ironCheckAt = -1f;
        static MainGameColony ironCheckColony;
        static int ironCheckCamp = -1;
        static bool ironCheckResult;

        public static bool CanGuideIronExtractor(MainGameColony c)
        {
            if (c == null || c.GetStock(MainGameResourceId.Minerals) < MainGameData.MineMineralCost) return false;
            if (ironCheckColony == c && ironCheckCamp == c.ActiveCampIndex
                && Time.unscaledTime >= ironCheckAt && Time.unscaledTime < ironCheckAt + 0.25f)
                return ironCheckResult;
            ironCheckColony = c;
            ironCheckCamp = c.ActiveCampIndex;
            ironCheckAt = Time.unscaledTime;
            ironCheckResult = false;
            var deck = GameDevTV.RTS.Player.CardDeckController.Instance;
            if (deck == null) return false;
            foreach (var card in deck.Hand)
            {
                if (card is GameDevTV.RTS.Player.UnlockBuildingCardSO u && u.cardName == IronCardKey && u.buildingToUnlock != null)
                {
                    ironCheckResult = MainGameZonedPlacementPads.GetValidPads(u.buildingToUnlock).Count > 0;
                    break;
                }
            }
            return ironCheckResult;
        }

        // Only the timed Orbital Salvage opportunity grants Iron directly; regular Ore Veins reveal a deposit.
        public static bool AnomalyGivesIron(MainGameGlobeAnomalySave a) =>
            a != null && a.isTimedOpportunity && a.id != null && a.id.StartsWith("opp_salvage", StringComparison.Ordinal);

        public static MainGameGlobeAnomalySave FindIronAnomaly(MainGameColony c)
        {
            if (c == null) return null;
            MainGameGlobeAnomalySave best = null;
            int bestRank = int.MaxValue;
            foreach (var a in c.GlobeAnomalies)
            {
                if (a == null || a.completed || a.expired) continue;
                if (MainGameRegionScan.HidesGlobePin(c, a)) continue;
                int rank;
                if (AnomalyGivesIron(a)) rank = 0;
                else if (!a.isTimedOpportunity && a.AnomalyType == MainGameGlobeAnomalyType.OreVein) rank = 2;
                else continue;
                if (a.sectorIndex != c.ActiveCampIndex) rank++;
                if (rank < bestRank) { best = a; bestRank = rank; }
            }
            return best;
        }

        /// <summary>HGW-408 stage 3: point the player into the regional view while no Iron deposit is known here.</summary>
        public static bool IronScanWanted(MainGameColony c)
        {
            if (c == null || !MainGamePlanetMapUI.CleanGlobe || !c.TerraformChapterActive) return false;
            if (MainGameRegionScan.NearestHidden(c, MainGameRegionDepositKind.Iron) == null) return false;
            return !MainGameRegionScan.AnyFound(c, MainGameRegionDepositKind.Iron) || !CanGuideIronExtractor(c);
        }

        public static string IronGuideText(MainGameColony c)
        {
            int need = Mathf.Max(0, MainGameMobilityData.RoverIronCost - c.GetStock(MainGameResourceId.Iron));
            string prefix = $"Need {need} more Iron for Pressurized Rover — ";
            if (IronScanWanted(c))
                return prefix + "scan the ? sites in your region on the Globe to find Iron";
            if (AnomalyGivesIron(FindIronAnomaly(c)))
                return prefix + "Scan Orbital Salvage ! (+40 Iron) or Advance Time";
            if (c.CountFinished(MainGameBuildingId.RegolithProcessor) > 0)
                return prefix + "Advance Time on Globe for Regolith Processor Iron";
            if (BuiltOrQueued(c, MainGameBuildingId.RegolithProcessor))
                return prefix + "Advance Time on Globe to finish and run Regolith Processor";
            return prefix + "Advance Time on Globe or build an Iron Ore Extractor";
        }

        // ── Actions ─────────────────────────────────────────────────────────────

        public static RectTransform BoxRect =>
            Instance != null && Instance.box != null && Instance.box.activeInHierarchy ? Instance.boxRt : null;

        public static RectTransform GuideActionRect =>
            Instance != null && Instance.actionBtn != null && Instance.actionBtn.gameObject.activeInHierarchy ? (RectTransform)Instance.actionBtn.transform : null;

        void OnAction()
        {
            var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (c == null) return;
            var map = MainGamePlanetMapUI.Instance;
            switch (model.Act)
            {
                case Action.GoToGlobe:
                    if (!MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Open();
                    break;
                case Action.BuildCard:
                    BottomBarActionsUI.GuideInstance?.GuideScrollToHandCard(model.CardKey);
                    MainGameGuideSpotlight.SpotlightHandCard(model.CardKey, 8f);
                    break;
                case Action.ScanAnomaly:
                    map?.FocusNearestUnscannedAnomaly();
                    break;
                case Action.ContinueScan:
                    map?.ContinueGeoscapeScan();
                    break;
                case Action.ReturnToCamp:
                case Action.CloseGlobe:
                    if (MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Instance.Close();
                    if (!string.IsNullOrEmpty(model.CardKey))
                    {
                        pendingHighlightKey = model.CardKey;
                        pendingHighlightUntil = Time.unscaledTime + 8f;
                        BottomBarActionsUI.GuideInstance?.GuideScrollToHandCard(model.CardKey);
                        MainGameGuideSpotlight.SpotlightHandCard(model.CardKey, 8f);
                    }
                    break;
                case Action.OpenResearch:
                    if (MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Instance.Close();
                    MainGameResearchPickerUI.Instance?.Open();
                    break;
                case Action.RestartReactor:
                {
                    string done = c.RestartWaitingReactors();
                    if (!string.IsNullOrEmpty(done)) MainGameHUD.Instance?.PrependNote(done);
                    MainGamePowerPanelUI.RefreshNow();
                    break;
                }
                case Action.CableLab:
                {
                    string done = c.CableLab();
                    if (!string.IsNullOrEmpty(done)) MainGameHUD.Instance?.PrependNote(done);
                    MainGamePowerCableVisuals.Refresh(MainGameController.Instance);
                    MainGamePowerPanelUI.RefreshNow();
                    break;
                }
                case Action.AdvanceTime:
                    if (map != null && model.Mission && model.Guide.Speed > 0) map.GuideFastForward(model.Guide.Speed - 1);
                    map?.StartGeoscapeScan();
                    break;
                case Action.MissionRover:
                    map?.GuidePressBuildRover();
                    break;
                case Action.MissionSector:
                    MainGamePlanetMapUI.OpenAt(model.Guide.Sector);
                    break;
                case Action.MissionProject:
                    map?.GuideOpenProject(model.Guide.Project);
                    break;
                case Action.MissionRepair:
                {
                    string done = c.MissionRepair(model.Guide.Tile);
                    if (!string.IsNullOrEmpty(done)) MainGameHUD.Instance?.PrependNote(done);
                    break;
                }
                case Action.MissionCable:
                {
                    string done = c.MissionCable(model.Guide.Tile);
                    if (!string.IsNullOrEmpty(done)) MainGameHUD.Instance?.PrependNote(done);
                    MainGamePowerCableVisuals.Refresh(MainGameController.Instance);
                    MainGamePowerPanelUI.RefreshNow();
                    break;
                }
                case Action.DropIntoCamp:
                    DropIntoCamp(c, model.Sector);
                    break;
            }
            nextRefresh = 0f;
        }

        static void DropIntoCamp(MainGameColony c, int site)
        {
            if (site < 0 || site >= c.PlanetSectors.Count) return;
            if (site != c.ActiveCampIndex && string.IsNullOrEmpty(c.WhyCannotSwitchTo(site)))
            {
                MainGameController.Instance.SwitchToCamp(site, out _);
                return;
            }
            if (MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Instance.Close();
        }

        /// <summary>World-space bottom of the visible Objective Box (overlay canvas), for panels stacked below it.</summary>
        public static bool TryGetVisibleBounds(out Vector3 bottomLeft, out Vector3 topRight)
        {
            bottomLeft = topRight = Vector3.zero;
            var i = Instance;
            if (i == null || i.box == null || !i.box.activeInHierarchy || i.boxRt == null) return false;
            var corners = new Vector3[4];
            i.boxRt.GetWorldCorners(corners);
            bottomLeft = corners[0];
            topRight = corners[2];
            return true;
        }

        /// <summary>HGW-408: the Globe's Return to Camp button runs the Objective Box's return action when that is current.</summary>
        public static bool TryReturnFromGlobe()
        {
            var i = Instance;
            if (i == null || i.box == null || !i.box.activeInHierarchy) return false;
            if (i.model.Act != Action.ReturnToCamp && i.model.Act != Action.CloseGlobe) return false;
            i.OnAction();
            return true;
        }

        /// <summary>HGW-407 pass 3: the visible Open Research button, for the guide spotlight.</summary>
        public static RectTransform GuideResearchButton
        {
            get
            {
                var i = Instance;
                if (i == null || i.box == null || !i.box.activeInHierarchy || i.actionBtn == null) return null;
                if (i.model.Act != Action.OpenResearch || !i.actionBtn.gameObject.activeInHierarchy) return null;
                return (RectTransform)i.actionBtn.transform;
            }
        }

        public float CanvasScale => canvas != null ? canvas.scaleFactor : 1f;

        /// <summary>Verification: current rendered text.</summary>
        public string DebugSummary => box == null ? "nobox" : $"shown={box.activeSelf} pos={boxRt.anchoredPosition} line='{(lineText != null ? lineText.text : "")}' btn='{(actionBtn != null && actionBtn.gameObject.activeSelf ? actionLabel.text : "")}' phases='{pillText[0]?.text}|{pillText[1]?.text}|{pillText[2]?.text}'";
        public void DebugClickAction() => OnAction();
    }
}


