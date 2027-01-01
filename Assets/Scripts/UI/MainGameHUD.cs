using System.Collections.Generic;
using System.Text;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// On-screen MainGame chrome: top banner + bottom hint. Anchored to screen edges so it cannot scroll off.
    /// </summary>
    public class MainGameHUD : MonoBehaviour
    {
        public static MainGameHUD Instance { get; private set; }

        TextMeshProUGUI objectiveText;
        TextMeshProUGUI comingUpText;
        TextMeshProUGUI airText;
        TextMeshProUGUI statsText;
        TextMeshProUGUI weekReportText;
        TextMeshProUGUI hintText;
        TextMeshProUGUI timeLabel;
        TextMeshProUGUI fpsText;
        Button endWeekButton;
        Button scanButton;
        Button pauseButton;
        Button slowButton;
        Button normalButton;
        Button fastButton;
        Button fasterButton;
        Image weekProgressFill;
        MainGameTimelineUI timelineUi;
        ScrollRect statsScroll;
        RectTransform statsContent;
        GameObject rootPanel;
        GameObject bannerChromeGo;
        GameObject statsChromeGo;
        GameObject chromeChipGo;
        GameObject fpsChromeGo;
        Button chromeToggleButton;
        Button chipEndWeekButton;
        TextMeshProUGUI chromeToggleLabel;
        Button statsPanelToggleButton;
        TextMeshProUGUI statsPanelToggleLabel;
        GameObject statsScrollGo;
        bool chromeRetracted;
        bool statsDetailExpanded = false; // t559u: Details drawer starts collapsed
        /// <summary>FPS readout is a debug aid: hidden by default, F3 toggles it (t559u).</summary>
        public static bool ShowFps;
        string hintTag = "";
        string hintOverride;
        MainGameBriefingPanel briefing;
        MainGameUpgradePanel upgradePanel;
        MainGameResearchPickerUI researchPicker;
        float reportClearAt;
        float nextHudRefreshTime;
        string lastStatsSnapshot;
        bool actsChromeSuppressed;
        const float HudRefreshMinInterval = 0.33f;
        static float StatsPanelWidth => MainGameUiLayout.StatsPanelWidth;
        static float BannerHeight => MainGameUiLayout.BannerHeight;
        const float StatsHeaderHeight = 48f;
        static float BannerRightReserve => MainGameUiLayout.StatsPanelWidth + MainGameUiLayout.BannerRightReserveExtra;
        const int HudLayoutVersion = 27;
        const float LeftHudInset = 22f;
        static float AboveCardDockY => MainGameUiLayout.AboveCardDockY;
        static int builtHudLayoutVersion;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return; // web fast boot: the Boot title scene runs no game helpers (replayed when MainGame loads)
            if (Object.FindAnyObjectByType<MainGameHUD>() != null) return;
            var go = new GameObject("MainGameHUD");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameHUD>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (builtHudLayoutVersion != HudLayoutVersion || rootPanel == null)
            {
                ClearBuiltUi();
                BuildUi();
                builtHudLayoutVersion = HudLayoutVersion;
            }
        }

        void ClearBuiltUi()
        {
            timelineUi = null;
            statsScroll = null;
            lastStatsScrollSet = -1f;
            statsUserScrolled = false;
            statsContent = null;
            statsScrollGo = null;
            statsPanelToggleButton = null;
            statsPanelToggleLabel = null;
            if (rootPanel != null)
            {
                Destroy(rootPanel);
                rootPanel = null;
            }
            for (int i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void EnsureResearchPicker()
        {
            if (researchPicker != null || rootPanel == null) return;
            var researchPickerGo = new GameObject("ResearchPicker");
            researchPickerGo.transform.SetParent(rootPanel.transform, false);
            researchPicker = researchPickerGo.AddComponent<MainGameResearchPickerUI>();
            researchPicker.Build(rootPanel.transform);
            MainGameDecisionWindowUI.EnsureAttached();
        }

        GameObject hintBarGo;
        GameObject doThisJumpGo;
        Image doThisJumpBg;
        TextMeshProUGUI doThisJumpLabel;
        /// <summary>DO THIS bar is on screen (it then reserves room under the cards).</summary>
        public bool ObjectiveStripShown => hintBarGo != null && (hintBarGo.activeInHierarchy || (MainGamePrologueGlobe.Active && !chromeRetracted && !BriefingBlocksClicks && !PauseMenuUI.IsOpen));

        /// <summary>Objective line under the cards + bottom dock follows the auto-hide timeline (Brian 2026-12-21, t1484u).
        /// Runs every frame so the DO THIS bar, lower-right cluster and Status pill slide with the timeline.</summary>
        void SyncBottomDockFollow()
        {
            float cardBottom = MainGameUiLayout.LiveCardBottomMargin;
            if (hintBarGo != null)
            {
                var hrt = (RectTransform)hintBarGo.transform;
                float y0 = MainGameUiLayout.ObjectiveStripBottomY;
                float y1 = y0 + MainGameUiLayout.ObjectiveUnderCardsHeight;
                if (!Mathf.Approximately(hrt.offsetMin.y, y0) || !Mathf.Approximately(hrt.offsetMax.y, y1))
                {
                    hrt.offsetMin = new Vector2(hrt.offsetMin.x, y0);
                    hrt.offsetMax = new Vector2(hrt.offsetMax.x, y1);
                }
            }
            float rowY = cardBottom;
            if (statsChromeGo != null && !statsDetailExpanded)
            {
                var srt = (RectTransform)statsChromeGo.transform;
                if (srt.anchorMin.y == 0f && !Mathf.Approximately(srt.anchoredPosition.y, rowY))
                    srt.anchoredPosition = new Vector2(srt.anchoredPosition.x, rowY);
            }
            if (chromeChipGo != null)
            {
                var crt = (RectTransform)chromeChipGo.transform;
                if (!Mathf.Approximately(crt.anchoredPosition.y, rowY))
                    crt.anchoredPosition = new Vector2(crt.anchoredPosition.x, rowY);
            }
            if (fpsChromeGo != null)
            {
                var frt = (RectTransform)fpsChromeGo.transform;
                if (!Mathf.Approximately(frt.anchoredPosition.y, rowY))
                    frt.anchoredPosition = new Vector2(frt.anchoredPosition.x, rowY);
            }
        }

        /// <summary>
        /// Brian 2026-12-20 (t1402u): the building menu draws above the hint bar, and the bar ran under it, so the
        /// right end of each DO THIS line was hidden. While the menu overlaps the bar, narrow the bar to stop
        /// before the menu (or start after it when the menu is on the left) so the text wraps in the open part.
        /// </summary>
        void KeepHintClearOfBuildingMenu()
        {
            if (hintBarGo == null) return;
            var rt = hintBarGo.transform as RectTransform;
            var parent = rt != null ? rt.parent as RectTransform : null;
            if (parent == null) return;
            float left = LeftHudInset - 10f;
            // DO THIS bar now sits under the cards (t1484u); the lower-right cluster is above it, so it can span the width.
            float right = -16f;

            var menu = GameDevTV.RTS.UI.Containers.BuildingContextMenuUI.Instance;
            var panel = menu != null ? menu.OpenPanelRect : null;
            if (panel != null && hintBarGo.activeInHierarchy)
            {
                var menuCanvas = menu.MenuCanvas;
                Camera menuCam = menuCanvas != null && menuCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? menuCanvas.worldCamera : null;
                var hudCanvas = rt.GetComponentInParent<Canvas>();
                if (hudCanvas != null) hudCanvas = hudCanvas.rootCanvas;
                Camera hudCam = hudCanvas != null && hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? hudCanvas.worldCamera : null;

                var mc = new Vector3[4];
                panel.GetWorldCorners(mc);
                Vector2 mMin = RectTransformUtility.WorldToScreenPoint(menuCam, mc[0]);
                Vector2 mMax = RectTransformUtility.WorldToScreenPoint(menuCam, mc[2]);
                // Measure against the bar's full (un-narrowed) span so the bar does not flip back and forth.
                var savedMin = rt.offsetMin; var savedMax = rt.offsetMax;
                rt.offsetMin = new Vector2(left, savedMin.y);
                rt.offsetMax = new Vector2(right, savedMax.y);
                var hc = new Vector3[4];
                rt.GetWorldCorners(hc);
                rt.offsetMin = savedMin; rt.offsetMax = savedMax;
                Vector2 hMin = RectTransformUtility.WorldToScreenPoint(hudCam, hc[0]);
                Vector2 hMax = RectTransformUtility.WorldToScreenPoint(hudCam, hc[2]);

                bool overlapY = mMin.y < hMax.y && mMax.y > hMin.y;
                bool overlapX = mMin.x < hMax.x && mMax.x > hMin.x;
                if (overlapY && overlapX)
                {
                    if ((mMin.x + mMax.x) * 0.5f >= (hMin.x + hMax.x) * 0.5f)
                    {
                        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, new Vector2(mMin.x, mMin.y), hudCam, out Vector2 lp))
                            right = Mathf.Min(right, lp.x - 8f - parent.rect.xMax);
                    }
                    else
                    {
                        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, new Vector2(mMax.x, mMin.y), hudCam, out Vector2 lp))
                            left = Mathf.Max(left, lp.x + 8f - parent.rect.xMin);
                    }
                }
            }
            if (!Mathf.Approximately(rt.offsetMin.x, left)) rt.offsetMin = new Vector2(left, rt.offsetMin.y);
            if (!Mathf.Approximately(rt.offsetMax.x, right)) rt.offsetMax = new Vector2(right, rt.offsetMax.y);
        }

        /// <summary>HGW-195: the STEP hint bar hides while a briefing card or the pause menu is open, so it never bleeds through them.</summary>
        void OnGlobalDoThisJumpClicked()
        {
            var ctrl = MainGameController.Instance;
            var c = ctrl != null ? ctrl.Colony : null;
            if (c == null || !c.TerraformChapterActive) return;
            var ga = c.GetGlobalNextAction();
            if (!ga.HasAction) return;
            if (ga.OpenPlanetMap)
            {
                MainGamePlanetMapUI.OpenAt(ga.TargetSector);
                return;
            }
            if (ga.TargetSector != c.ActiveCampIndex)
            {
                if (ctrl.SwitchToCamp(ga.TargetSector, out string why))
                {
                    if (ga.OpenPlanPanel && !ga.IsCrisis)
                        MainGameWarmingPlanUI.Instance?.Close(); // Plan (G) stays tucked away; only G or the Plan button opens it
                }
                else if (!string.IsNullOrEmpty(why))
                {
                    PrependNote(why);
                }
                return;
            }
            if (ga.OpenPlanPanel)
                MainGameWarmingPlanUI.Instance?.Close(); // Plan (G) stays tucked away; only G or the Plan button opens it
        }

        bool hintInObjectiveBox;

        void SyncHintBarVisibility()
        {
            if (hintBarGo == null) return;
            bool inAgeIOrLater = MainGameController.Instance?.Colony?.TerraformChapterActive ?? false;
            bool hide = chromeRetracted || BriefingBlocksClicks || PauseMenuUI.IsOpen || MainGamePrologueGlobe.Active || hintInObjectiveBox || inAgeIOrLater;
            if (hintBarGo.activeSelf == hide) hintBarGo.SetActive(!hide);
        }

        void Update()
        {
            if (!MainGameController.IsActive)
            {
                if (rootPanel != null) rootPanel.SetActive(false);
                return;
            }
            SyncHintBarVisibility();
            SyncBottomDockFollow();
            KeepHintClearOfBuildingMenu();

            if (rootPanel != null) rootPanel.SetActive(true);
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.f3Key.wasPressedThisFrame) ShowFps = !ShowFps;
            if (fpsChromeGo != null && fpsChromeGo.activeSelf != ShowFps) fpsChromeGo.SetActive(ShowFps);

            if (!actsChromeSuppressed)
            {
                actsChromeSuppressed = true;
                SuppressActsUi();
                ForceHideActsResourceChrome();
            }

            if (Time.unscaledTime >= nextHudRefreshTime)
            {
                nextHudRefreshTime = Time.unscaledTime + HudRefreshMinInterval;
                RefreshTimeControls();
                UpdateWeekProgressBar();
                var colony = MainGameController.Instance?.Colony;
                if (colony != null)
                    RefreshInternal(colony);
                // HUD Slice 1: reveal the Details chip once the first Upgrade juncture is reached.
                if (statsChromeGo != null && colony != null && statsChromeGo.activeSelf != colony.HudStatsDetailShown)
                    ApplyStatsDetailLayout();
                UpdateBatteryReadout();
            }

            SyncChipEndWeekState();

            // Status entries stay in the scrollbox until the player dismisses or clears them (no 8-second auto-hide).
            SyncStatusBoxBounds();
            SyncWeekReportBackdrop();
            TickComplaintBubble();
            if ((Time.frameCount % 3) == 0)
                GameDevTV.RTS.UI.Components.BuildingNameHoverLabel.TickMainGameNameplates();
        }

        // ── Ship battery readout and lasting warning (Brian t725u) ─────────────
        GameObject batteryBox;
        TextMeshProUGUI batteryText;
        Image batteryBg;
        Button batteryRouteBtn;
        string lastBatteryText;
        int lastBatteryShowLvl = -1;
        bool lastBatteryRouteVisible;
        GameObject cachedCameraTeachBar;
        float nextCameraTeachLookup;

        void UpdateBatteryReadout()
        {
            var colony = MainGameController.Instance?.Colony;
            if (rootPanel == null) return;
            if (batteryBox == null)
            {
                batteryBox = new GameObject("ShipBatteryReadout");
                batteryBox.transform.SetParent(rootPanel.transform, false);
                batteryBg = batteryBox.AddComponent<Image>();
                batteryBg.raycastTarget = false;
                var rt = batteryBox.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 1f);
                rt.anchorMax = new Vector2(0.5f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = new Vector2(0f, -(BannerHeight + 16f));
                rt.sizeDelta = new Vector2(760f, 34f);
                var tg = new GameObject("Text");
                tg.transform.SetParent(batteryBox.transform, false);
                batteryText = tg.AddComponent<TextMeshProUGUI>();
                batteryText.fontSize = 18f;
                batteryText.fontStyle = FontStyles.Bold;
                batteryText.alignment = TextAlignmentOptions.Center;
                batteryText.raycastTarget = false;
                batteryText.textWrappingMode = TextWrappingModes.Normal;
                var trt = batteryText.rectTransform;
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(10f, 4f);
                trt.offsetMax = new Vector2(-10f, -4f);

                // Direct clickable Apply Best Power Route button inside the top SHIP BATTERY warning banner.
                var bgo = new GameObject("ApplyBestPowerRouteBtn", typeof(RectTransform), typeof(Image), typeof(Button));
                bgo.transform.SetParent(batteryBox.transform, false);
                var br = bgo.GetComponent<RectTransform>();
                br.anchorMin = new Vector2(1f, 0.5f);
                br.anchorMax = new Vector2(1f, 0.5f);
                br.pivot = new Vector2(1f, 0.5f);
                br.anchoredPosition = new Vector2(-10f, 0f);
                br.sizeDelta = new Vector2(210f, 34f);
                var bimg = bgo.GetComponent<Image>();
                bimg.color = new Color32(0xFF, 0xB7, 0x03, 255);
                bimg.raycastTarget = true;
                batteryRouteBtn = bgo.GetComponent<Button>();
                batteryRouteBtn.targetGraphic = bimg;
                batteryRouteBtn.onClick.AddListener(OnApplyBestPowerRouteBannerClicked);
                var blgo = new GameObject("Label", typeof(RectTransform));
                blgo.transform.SetParent(bgo.transform, false);
                var bl = blgo.AddComponent<TextMeshProUGUI>();
                if (TMP_Settings.defaultFontAsset != null) bl.font = TMP_Settings.defaultFontAsset;
                bl.text = "Apply Best Power Route";
                bl.fontSize = 14f;
                bl.fontStyle = FontStyles.Bold;
                bl.color = new Color32(0x0B, 0x1E, 0x3F, 255);
                bl.alignment = TextAlignmentOptions.Center;
                bl.raycastTarget = false;
                var blrt = bl.rectTransform;
                blrt.anchorMin = Vector2.zero; blrt.anchorMax = Vector2.one;
                blrt.offsetMin = new Vector2(4f, 2f); blrt.offsetMax = new Vector2(-4f, -2f);
                bgo.SetActive(false);
            }
            if (colony == null)
            {
                if (batteryBox.activeSelf) batteryBox.SetActive(false);
                return;
            }
            if (!batteryBox.activeSelf) batteryBox.SetActive(true);
            int lvl = colony.ShipBatteryAlertLevel();
            bool scrammed = colony.AnyReactorScrammed();
            int showLvl = scrammed ? System.Math.Max(lvl, 3) : lvl;
            string text = lvl > 0 ? colony.ShipBatteryAlertText() : colony.ShipBatteryReadout();
            if (scrammed)
            {
                string scramLine = colony.ReactorScramAlertText();
                if (!string.IsNullOrEmpty(scramLine) && !text.Contains("SCRAMMED"))
                    text = "<color=#FF7070>" + scramLine + "</color>\n" + text;
            }
            // t771u / HGW-197: always show the ship grid's supply vs use from the shared PowerSummary.
            string gridLine = colony.ShipGridSupplyText();
            if (!string.IsNullOrEmpty(gridLine))
            {
                // HGW-407 pass 2: the loose-generator note gets its own line and says what the cord crew is doing.
                int cut = gridLine.IndexOf(" · ", System.StringComparison.Ordinal);
                if (cut > 0 && gridLine.Contains("NOT CONNECTED"))
                {
                    string rest = gridLine.Substring(cut + 3);
                    bool cabling = colony.LooseGeneratorsBeingCabled();
                    text += "\n<color=#9FD8FF>" + gridLine.Substring(0, cut) + "</color>\n<color=#FF8A7A>" + rest
                        + (cabling ? " · cord crew is cabling" : " · use Apply Best Power Route") + "</color>";
                }
                else
                    text += "\n<color=#9FD8FF>" + gridLine + "</color>";
            }
            bool cablingLoose = colony.LooseGeneratorsBeingCabled();
            var psum = colony.GetPowerSummary();
            bool hasUnconnectedPower = psum != null && (psum.UnconnectedGenerators.Count > 0 || psum.UnconnectedConsumers.Count > 0);
            bool showRouteBtn = !MainGamePlanetMapUI.IsShowing && !cablingLoose && (showLvl > 0 || hasUnconnectedPower)
                && (hasUnconnectedPower || (!string.IsNullOrEmpty(gridLine) && gridLine.Contains("NOT CONNECTED")));
            if (batteryRouteBtn != null && batteryRouteBtn.gameObject.activeSelf != showRouteBtn)
                batteryRouteBtn.gameObject.SetActive(showRouteBtn);

            text = MainGameOutpostHub.Relabel(text); // outpost camps: no Starship wording
            var brt = (RectTransform)batteryBox.transform;
            if (text != lastBatteryText || showLvl != lastBatteryShowLvl || showRouteBtn != lastBatteryRouteVisible)
            {
                lastBatteryText = text;
                lastBatteryShowLvl = showLvl;
                lastBatteryRouteVisible = showRouteBtn;
                batteryText.text = text;
                var trt = batteryText.rectTransform;
                trt.offsetMax = new Vector2(showRouteBtn ? -228f : -10f, -4f);
                float w = showLvl > 0 ? 900f : 620f;
                float textW = w - (showRouteBtn ? 238f : 20f);
                float pref = batteryText.GetPreferredValues(text, textW, 0f).y + 10f;
                brt.sizeDelta = new Vector2(w, Mathf.Max(showLvl > 0 ? 56f : (showRouteBtn ? 44f : 34f), pref));
            }
            PlaceBatteryReadout(brt);
            batteryBg.color = showLvl >= 3 ? new Color(0.45f, 0.05f, 0.04f, 0.92f)
                : showLvl == 2 ? new Color(0.5f, 0.22f, 0.02f, 0.9f)
                : showLvl == 1 ? new Color(0.36f, 0.28f, 0.02f, 0.88f)
                : new Color(0.04f, 0.08f, 0.16f, 0.8f);
            batteryText.color = showLvl > 0 ? new Color(1f, 0.93f, 0.7f, 1f) : Color.white;
            TickBatteryAlarmAndFlash(colony, showLvl);
        }

        void OnApplyBestPowerRouteBannerClicked()
        {
            var col = MainGameController.Instance?.Colony;
            if (col == null) return;
            bool applied = col.ApplyBestPowerRoute(-1, out var buildToPlace, out string msg);
            if (!string.IsNullOrEmpty(msg)) PrependNote(msg);
            if (!applied && buildToPlace != MainGameBuildingId.None)
                MainGamePowerAdvisorUI.OpenRouting(-1);
        }

        /// <summary>
        /// The centred battery readout sits just under the banner, but the camera teach bar ("STEP 1 of 6 ...") is docked
        /// there on the left and overlapped it. While that bar shows, move the readout to its right; otherwise centre it.
        /// </summary>
        void PlaceBatteryReadout(RectTransform brt)
        {
            if (cachedCameraTeachBar == null && Time.unscaledTime >= nextCameraTeachLookup)
            {
                nextCameraTeachLookup = Time.unscaledTime + 1f;
                cachedCameraTeachBar = GameObject.Find("CameraTeachBar");
            }
            var teach = cachedCameraTeachBar;
            float x = 0f;
            if (teach != null && teach.activeInHierarchy)
            {
                var trt = teach.GetComponent<RectTransform>();
                float teachRight = trt.anchoredPosition.x + trt.rect.width;
                float canvasW = rootPanel.GetComponent<RectTransform>().rect.width;
                float want = teachRight + 12f + brt.sizeDelta.x * 0.5f;
                float maxCentre = canvasW - 170f - brt.sizeDelta.x * 0.5f; // keep clear of the Details button
                x = Mathf.Max(0f, Mathf.Min(want - canvasW * 0.5f, maxCentre - canvasW * 0.5f));
            }
            // HGW-407 pass 6: sit to the right of the Objective Box, narrowing if needed.
            var ob = MainGameObjectiveBoxUI.BoxRect;
            var parent = brt.parent as RectTransform;
            if (ob != null && parent != null && !MainGamePlanetMapUI.IsShowing)
            {
                var cv = parent.GetComponentInParent<Canvas>();
                float k = cv != null && cv.scaleFactor > 0f ? cv.scaleFactor : 1f;
                var oc = new Vector3[4];
                ob.GetWorldCorners(oc);
                var pc = new Vector3[4];
                parent.GetWorldCorners(pc);
                float left = (oc[2].x - pc[0].x) / k + 12f;
                float pw = parent.rect.width;
                float right = pw - 260f; // Menu and Cargo Pod buttons
                float baseW = lastBatteryShowLvl > 0 ? 900f : 620f;
                float w = Mathf.Clamp(right - left, 360f, baseW);
                if (!Mathf.Approximately(brt.sizeDelta.x, w))
                {
                    float pref = batteryText.GetPreferredValues(batteryText.text, w - 20f, 0f).y + 10f;
                    brt.sizeDelta = new Vector2(w, Mathf.Max(lastBatteryShowLvl > 0 ? 56f : 34f, pref));
                }
                float centre = Mathf.Max(pw * 0.5f + x, left + w * 0.5f);
                x = centre - pw * 0.5f;
            }
            else
            {
                float baseW = lastBatteryShowLvl > 0 ? 900f : 620f;
                if (!Mathf.Approximately(brt.sizeDelta.x, baseW))
                {
                    float pref = batteryText.GetPreferredValues(batteryText.text, baseW - 20f, 0f).y + 10f;
                    brt.sizeDelta = new Vector2(baseW, Mathf.Max(lastBatteryShowLvl > 0 ? 56f : 34f, pref));
                }
            }
            if (!Mathf.Approximately(brt.anchoredPosition.x, x)) brt.anchoredPosition = new Vector2(x, brt.anchoredPosition.y);
        }

        // ── t728u: audio alarm + flashing battery indicators ────────────────────
        string topRowRest;
        const string TopRowSep = "<color=#5B7899>   |   </color>";
        const string TopRowSepTight = "<color=#5B7899> </color><color=#5B7899>|</color><color=#5B7899> </color>";
        int batteryAlarmLevel;
        float batteryAlarmNextRepeat;
        // HGW-313: debounce single-frame alert flickers at high time speeds, and never beep while the clock is paused.
        float batteryAlarmRiseSince = -1f;
        int batteryAlarmPendingLevel;
        float batteryAlarmLastBeep = -100f;
        const float BatteryAlarmDwellSeconds = 2f;
        const float BatteryAlarmMinGapSeconds = 6f;
        AudioSource batteryAlarmSource;
        readonly AudioClip[] batteryAlarmClips = new AudioClip[5];

        /// <summary>Compact battery chip at the START of the top row, so it is never cut off, flashing by alert level.</summary>
        void PaintTopRowBattery(MainGameColony colony)
        {
            if (airText == null || colony == null || topRowRest == null) return;
            int lvl = colony.ShipBatteryAlertLevel();
            string chip = colony.ShipBatteryTopRowText();
            if (lvl > 0)
            {
                float hz = lvl >= 3 ? 3f : lvl == 2 ? 1.6f : 0.9f;
                float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * hz * 2f * Mathf.PI);
                Color c = lvl >= 3 ? new Color(1f, 0.2f, 0.15f) : lvl == 2 ? new Color(1f, 0.55f, 0.1f) : new Color(1f, 0.9f, 0.2f);
                c = Color.Lerp(c * 0.45f, c, wave);
                chip = "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + chip + (lvl >= 3 ? " !" : "") + "</color>";
            }
            // v2 (2026-12-16): tighter separators so the BATT chip and every stat, including materials, fit on one line.
            string rest = topRowRest.Replace(TopRowSep, TopRowSepTight);
            string text = chip + TopRowSepTight + rest;
            if (airText.text != text) airText.text = text;
        }

        void TickBatteryAlarmAndFlash(MainGameColony colony, int lvl)
        {
            PaintTopRowBattery(colony);
            // Pulse the centered box.
            if (batteryBox != null && lvl > 0)
            {
                float hz = lvl >= 3 ? 3f : lvl == 2 ? 1.6f : 0.9f;
                float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * hz * 2f * Mathf.PI);
                Color baseC = batteryBg.color;
                batteryBg.color = new Color(baseC.r * Mathf.Lerp(0.55f, 1.35f, wave), baseC.g * Mathf.Lerp(0.55f, 1.35f, wave),
                    baseC.b * Mathf.Lerp(0.55f, 1.35f, wave), Mathf.Lerp(0.6f, 0.95f, wave));
            }

            float now = Time.unscaledTime;
            // HGW-313: the alarm uses unscaled time, so it kept beeping every 6 s while the game was paused
            // (situation cards, pause menu, Space). Stay silent while paused.
            bool clockPaused = Time.timeScale <= 0.001f || PauseMenuUI.IsOpen
                || (MainGameTimeLapse.Instance != null && MainGameTimeLapse.Instance.IsPaused);
            if (clockPaused)
            {
                if (batteryAlarmSource != null && batteryAlarmSource.isPlaying) batteryAlarmSource.Stop();
                batteryAlarmRiseSince = -1f;
                batteryAlarmPendingLevel = 0;
                if (lvl < batteryAlarmLevel) batteryAlarmLevel = lvl;
                return;
            }

            if (lvl > batteryAlarmLevel)
            {
                // HGW-313: at 100,000x the deficit can flicker for a frame while the battery is still healthy.
                // Only sound a rise that holds for a short real-time dwell (critical level 3+ sounds at once).
                if (batteryAlarmRiseSince < 0f || lvl > batteryAlarmPendingLevel)
                {
                    if (batteryAlarmRiseSince < 0f) batteryAlarmRiseSince = now;
                    batteryAlarmPendingLevel = lvl;
                }
                bool held = now - batteryAlarmRiseSince >= BatteryAlarmDwellSeconds;
                if ((held || lvl >= 3) && now - batteryAlarmLastBeep >= BatteryAlarmMinGapSeconds)
                {
                    PlayBatteryAlarm(lvl);
                    batteryAlarmLastBeep = now;
                    batteryAlarmNextRepeat = now + 6f;
                    batteryAlarmLevel = lvl;
                    batteryAlarmRiseSince = -1f;
                    batteryAlarmPendingLevel = 0;
                }
                return;
            }
            batteryAlarmRiseSince = -1f;
            batteryAlarmPendingLevel = 0;
            if (lvl >= 3 && now >= batteryAlarmNextRepeat)
            {
                // 6 h left or empty: repeat, at most once every 6 real seconds, until the ship is on a generator.
                PlayBatteryAlarm(lvl);
                batteryAlarmLastBeep = now;
                batteryAlarmNextRepeat = now + 6f;
            }
            batteryAlarmLevel = lvl;
        }

        void PlayBatteryAlarm(int lvl)
        {
            if (!Application.isPlaying) return;
            if (MainGameFmvCommsUI.IsPlaying) return; // PK item 48: no alarm beeps over a Mission Director briefing
            var audio = GameDevTV.RTS.Audio.AudioManager.Instance;
            if (audio == null || audio.SfxVolume <= 0.001f) return;
            if (batteryAlarmSource == null)
            {
                batteryAlarmSource = gameObject.AddComponent<AudioSource>();
                batteryAlarmSource.playOnAwake = false;
                batteryAlarmSource.spatialBlend = 0f;
            }
            if (batteryAlarmClips[lvl] == null) batteryAlarmClips[lvl] = CreateBatteryAlarmClip(lvl);
            batteryAlarmSource.PlayOneShot(batteryAlarmClips[lvl], audio.SfxVolume * 0.8f);
        }

        /// <summary>
        /// Procedural alarm (no imported asset): level 1 two soft 660 Hz beeps, level 2 three 880 Hz beeps,
        /// level 3/4 a fast alternating 990/740 Hz klaxon (longer when empty). Sine tones with short fades.
        /// </summary>
        static AudioClip CreateBatteryAlarmClip(int lvl)
        {
            const int sr = 44100;
            float[] freqs = lvl <= 1 ? new[] { 660f, 660f } : lvl == 2 ? new[] { 880f, 880f, 880f } : new[] { 990f, 740f, 990f, 740f, 990f, 740f };
            float beep = lvl <= 1 ? 0.14f : lvl == 2 ? 0.12f : 0.1f;
            float gap = lvl <= 1 ? 0.1f : lvl == 2 ? 0.07f : 0.03f;
            if (lvl >= 4) freqs = new[] { 990f, 740f, 990f, 740f, 990f, 740f, 990f, 740f };
            int per = Mathf.RoundToInt((beep + gap) * sr);
            var data = new float[per * freqs.Length];
            for (int b = 0; b < freqs.Length; b++)
            {
                int n = Mathf.RoundToInt(beep * sr);
                int fade = Mathf.RoundToInt(0.008f * sr);
                for (int i = 0; i < n; i++)
                {
                    float env = Mathf.Min(1f, Mathf.Min(i, n - 1 - i) / (float)fade);
                    data[b * per + i] = 0.5f * env * Mathf.Sin(2f * Mathf.PI * freqs[b] * i / sr);
                }
            }
            var clip = AudioClip.Create("ShipBatteryAlarm" + lvl, data.Length, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ── White notes backdrop ─────────────────────────────────────────────────
        const float WeekReportWidth = 520f;
        const float WeekReportHeight = 180f;
        Image weekReportBg;
        string weekReportBgText;
        /// <summary>Left status feed as a dismissible scrollbox (replaces the 8-second corner note).</summary>
        MainGameStatusScrollbox statusBox;
        /// <summary>Repair sign-off: the left status scrollbox, so alerts can be added with a click-to-focus tile.</summary>
        public MainGameStatusScrollbox StatusBox => statusBox;

        void SyncWeekReportBackdrop()
        {
            if (weekReportBg == null || weekReportText == null) return;
            bool on = weekReportText.gameObject.activeSelf && !string.IsNullOrEmpty(weekReportText.text);
            if (weekReportBg.gameObject.activeSelf != on) weekReportBg.gameObject.SetActive(on);
            if (!on || weekReportBgText == weekReportText.text) return;
            weekReportBgText = weekReportText.text;
            Vector2 pref = weekReportText.GetPreferredValues(weekReportText.text, WeekReportWidth, 0f);
            float h = Mathf.Min(WeekReportHeight, pref.y) + 14f;
            float w = Mathf.Min(WeekReportWidth, pref.x) + 20f;
            weekReportBg.rectTransform.sizeDelta = new Vector2(w, h);
        }

        // ── Colonist complaint bubble (food, beds, rest) ─────────────────────────
        const float ComplaintBubbleSeconds = 14f;
        GameObject complaintBubble;
        CanvasGroup complaintBubbleGroup;
        TextMeshProUGUI complaintNameText;
        TextMeshProUGUI complaintBodyText;
        RectTransform complaintBubbleRt;
        readonly List<string> complaintKeys = new List<string>(3);
        // Bubbles stay until clicked (Brian t613u). Newest first; a click shows the next ones.
        readonly List<MainGameColony.ColonistComplaint> complaintQueue = new List<MainGameColony.ColonistComplaint>(6);
        const int ComplaintQueueMax = 6;
        int complaintShownCount;

        /// <summary>Speech bubble is up and visible (playtest probe).</summary>
        public static bool ComplaintBubbleVisible =>
            Instance != null && Instance.complaintBubble != null && Instance.complaintBubble.activeInHierarchy
            && (Instance.complaintBubbleGroup == null || Instance.complaintBubbleGroup.alpha > 0.01f);

        /// <summary>Screen center of the speech bubble, origin bottom-left (playtest probe).</summary>
        public static bool TryGetComplaintBubbleScreenCenter(out Vector2 center)
        {
            center = default;
            if (!ComplaintBubbleVisible) return false;
            Instance.complaintBubbleRt.GetWorldCorners(overlapCorners);
            center = (overlapCorners[0] + overlapCorners[2]) * 0.5f;
            return true;
        }

        /// <summary>Last complaint lines shown (newest first) — for playtests and probes.</summary>
        public static string LastComplaintLine { get; private set; } = "";

        static readonly Vector3[] overlapCorners = new Vector3[4];

        /// <summary>
        /// True when a screen-space box (center + half size, pixels, origin bottom-left) touches the
        /// colonist speech bubble or the white notes backdrop. OnGUI world labels (deposit names)
        /// draw above every canvas, so they use this to stay off those boxes (Brian t612u).
        /// </summary>
        public static bool OverlapsNotesOrComplaint(Vector2 center, float halfWidth, float halfHeight)
        {
            var hud = Instance;
            if (hud == null) return false;
            // Full-screen panels (Upgrade, Planet Map) and the report card cover the world: no OnGUI names over them (GB-46).
            if (hud.upgradePanel != null && hud.upgradePanel.IsOpen) return true;
            if (MainGamePlanetMapUI.IsShowing) return true;
            if (MainGameDecisionWindowUI.IsOpen) return true;
            if (GameOverUI.AnyVisible) return true;
            if (hud.briefing != null && hud.briefing.OverlapsLabelBox(center, halfWidth, halfHeight)) return true;
            if (hud.complaintBubbleRt != null && hud.complaintBubble.activeInHierarchy
                && (hud.complaintBubbleGroup == null || hud.complaintBubbleGroup.alpha > 0.01f)
                && BoxTouches(hud.complaintBubbleRt, center, halfWidth, halfHeight))
                return true;
            if (hud.statusBox != null && hud.statusBox.IsShown
                && BoxTouches(hud.statusBox.BoxRect, center, halfWidth, halfHeight))
                return true;
            if (hud.weekReportBg != null && hud.weekReportBg.gameObject.activeInHierarchy
                && BoxTouches(hud.weekReportBg.rectTransform, center, halfWidth, halfHeight))
                return true;
            return false;
        }

        static bool BoxTouches(RectTransform rt, Vector2 center, float halfWidth, float halfHeight)
        {
            // Screen Space Overlay: world corners are screen pixels.
            rt.GetWorldCorners(overlapCorners);
            float minX = overlapCorners[0].x, minY = overlapCorners[0].y;
            float maxX = overlapCorners[2].x, maxY = overlapCorners[2].y;
            return center.x + halfWidth > minX && center.x - halfWidth < maxX
                && center.y + halfHeight > minY && center.y - halfHeight < maxY;
        }

        void BuildComplaintBubble(Transform parent)
        {
            complaintBubble = new GameObject("ColonistComplaint", typeof(RectTransform));
            complaintBubble.transform.SetParent(parent, false);
            complaintBubbleRt = (RectTransform)complaintBubble.transform;
            complaintBubbleRt.anchorMin = complaintBubbleRt.anchorMax = new Vector2(0f, 0f);
            complaintBubbleRt.pivot = new Vector2(0f, 0f);
            complaintBubbleRt.anchoredPosition = new Vector2(LeftHudInset, AboveCardDockY + MainGameUiLayout.HintBarHeight + 8f + MainGameRadioChatterUI.ReservedHeight + WeekReportHeight + 22f);
            complaintBubbleRt.sizeDelta = new Vector2(WeekReportWidth, 110f);
            complaintBubbleGroup = complaintBubble.AddComponent<CanvasGroup>();
            complaintBubbleGroup.blocksRaycasts = true;
            complaintBubbleGroup.interactable = true;
            var bg = complaintBubble.AddComponent<Image>();
            bg.color = new Color(1f, 0.95f, 0.80f, 0.97f);
            // Click the bubble to dismiss it. A Button under the pointer also makes
            // UiPlaythroughUtil.PointerBlocksWorldInteraction true, so the click never selects,
            // places or surveys anything behind the bubble.
            bg.raycastTarget = true;
            var dismiss = complaintBubble.AddComponent<Button>();
            dismiss.transition = Selectable.Transition.None;
            var nav = dismiss.navigation;
            nav.mode = Navigation.Mode.None;
            dismiss.navigation = nav;
            dismiss.onClick.AddListener(DismissComplaintBubble);
            var border = complaintBubble.AddComponent<Outline>();
            border.effectColor = new Color(0.85f, 0.38f, 0.08f, 1f);
            border.effectDistance = new Vector2(3f, -3f);

            // Speech tail pointing down toward the colony / notes.
            var tail = new GameObject("Tail", typeof(RectTransform));
            tail.transform.SetParent(complaintBubble.transform, false);
            var tailImg = tail.AddComponent<Image>();
            tailImg.color = bg.color;
            tailImg.raycastTarget = false;
            var tailRt = (RectTransform)tail.transform;
            tailRt.anchorMin = tailRt.anchorMax = new Vector2(0f, 0f);
            tailRt.pivot = new Vector2(0.5f, 0.5f);
            tailRt.anchoredPosition = new Vector2(44f, 0f);
            tailRt.sizeDelta = new Vector2(22f, 22f);
            tailRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            tail.transform.SetAsFirstSibling();

            complaintNameText = MakeLabel(complaintBubble.transform, "Speaker", 18, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            var nameRt = complaintNameText.rectTransform;
            nameRt.pivot = new Vector2(0f, 1f);
            nameRt.offsetMin = new Vector2(14f, -34f);
            nameRt.offsetMax = new Vector2(-14f, -8f);
            complaintNameText.fontStyle = FontStyles.Bold;
            complaintNameText.color = new Color(0.62f, 0.22f, 0.02f, 1f);

            complaintBodyText = MakeLabel(complaintBubble.transform, "Says", 20, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            var bodyRt = complaintBodyText.rectTransform;
            bodyRt.pivot = new Vector2(0f, 1f);
            bodyRt.offsetMin = new Vector2(14f, 10f);
            bodyRt.offsetMax = new Vector2(-14f, -34f);
            complaintBodyText.color = new Color(0.10f, 0.07f, 0.05f, 1f);
            complaintBodyText.textWrappingMode = TextWrappingModes.Normal;
            complaintBubble.SetActive(false);
        }

        void ShowComplaints(List<MainGameColony.ColonistComplaint> complaints)
        {
            if (complaints == null || complaints.Count == 0) return;
            int noted = Mathf.Min(2, complaints.Count);
            for (int i = noted - 1; i >= 0; i--)
                PrependNote(complaints[i].Line);
            LastComplaintLine = complaints[0].Line;

            // New complaints go to the front; an older line about the same thing is replaced.
            for (int i = complaints.Count - 1; i >= 0; i--)
            {
                var c = complaints[i];
                complaintQueue.RemoveAll(q => q.Key == c.Key);
                complaintQueue.Insert(0, c);
            }
            if (complaintQueue.Count > ComplaintQueueMax)
                complaintQueue.RemoveRange(ComplaintQueueMax, complaintQueue.Count - ComplaintQueueMax);
            RenderComplaintBubble();
            var top = complaints[0];
            MainGameRadioChatter.OnComplaint(top.Speaker, top.Role, top.Text);
        }

        void RenderComplaintBubble()
        {
            if (complaintBubble == null) return;
            complaintKeys.Clear();
            complaintShownCount = 0;
            if (complaintQueue.Count == 0)
            {
                complaintBubble.SetActive(false);
                return;
            }
            var top = complaintQueue[0];
            complaintShownCount = Mathf.Min(2, complaintQueue.Count);
            complaintKeys.Add(top.Key);
            complaintNameText.text = MainGameUiText.SanitizeForTmp($"{top.Speaker.ToUpperInvariant()} · {top.Role} says:");
            string body = $"\"{top.Text}\"";
            if (complaintShownCount > 1)
            {
                var second = complaintQueue[1];
                complaintKeys.Add(second.Key);
                body += $"\n<size=17><b>{second.Speaker}:</b> \"{second.Text}\"</size>";
            }
            int more = complaintQueue.Count - complaintShownCount;
            body += more > 0
                ? $"\n<size=15><i>Click to dismiss · {more} more waiting</i></size>"
                : "\n<size=15><i>Click to dismiss</i></size>";
            complaintBodyText.text = MainGameUiText.SanitizeForTmp(body);
            Vector2 pref = complaintBodyText.GetPreferredValues(complaintBodyText.text, WeekReportWidth - 28f, 0f);
            complaintBubbleRt.sizeDelta = new Vector2(WeekReportWidth, Mathf.Clamp(pref.y + 50f, 80f, 290f));
            complaintBubble.SetActive(true);
            complaintBubble.transform.SetAsLastSibling();
            if (briefing != null) briefing.transform.SetAsLastSibling();
        }

        /// <summary>Bubble clicked: drop the lines it showed and show what is still waiting.</summary>
        public void DismissComplaintBubble()
        {
            if (complaintShownCount > 0)
                complaintQueue.RemoveRange(0, Mathf.Min(complaintShownCount, complaintQueue.Count));
            RenderComplaintBubble();
        }

        void TickComplaintBubble()
        {
            if (complaintBubble == null || !complaintBubble.activeSelf) return;
            // No timer: the bubble stays until clicked. Hidden (and click-through) under a briefing.
            bool hold = BriefingBlocksClicks;
            complaintBubbleGroup.alpha = hold ? 0f : 1f;
            complaintBubbleGroup.blocksRaycasts = !hold;
            complaintBubbleGroup.interactable = !hold;
        }

        /// <summary>A line whose problem is fixed leaves the bubble (it would be stale advice).</summary>
        void ClearSolvedComplaintBubble(MainGameColony colony)
        {
            if (complaintQueue.Count == 0 || colony == null) return;
            var live = new HashSet<string>();
            var current = new Dictionary<string, MainGameColony.ColonistComplaint>();
            foreach (var c in colony.ForecastComplaints()) { live.Add(c.Key); current[c.Key] = c; }
            int before = complaintQueue.Count;
            complaintQueue.RemoveAll(q => !live.Contains(q.Key));
            // HGW-407: a bubble that stays up follows the facts (e.g. "only 12 now" becomes "only 18 now" once bunks are fitted).
            bool changed = complaintQueue.Count != before;
            for (int i = 0; i < complaintQueue.Count; i++)
            {
                var q = complaintQueue[i];
                if (q == null || !current.TryGetValue(q.Key, out var now) || now == null) continue;
                if (q.Text != now.Text) { q.Text = now.Text; changed = true; }
            }
            if (changed) RenderComplaintBubble();
        }

        static string HandCardKeyForObjective(MainGameColony colony, MainGameBuildingId suggest, bool wantDrone)
        {
            if (wantDrone) return "Survey";
            switch (suggest)
            {
                case MainGameBuildingId.Aquifer: return "Aquifer";
                case MainGameBuildingId.Oxygen: return "Atmosphere";
                case MainGameBuildingId.Habitat: return "Habitat";
                case MainGameBuildingId.WindTurbine: return "Windmill";
                case MainGameBuildingId.Solar: return "Solar Array";
                case MainGameBuildingId.Greenhouse: return "Greenhouse";
                case MainGameBuildingId.Commons: return "Commons";
                case MainGameBuildingId.WasteRecycler: return "Waste Recycler";
            }
            if (colony != null && colony.AsksForMaterialsMine() && !colony.HasFinishedMaterialsMine()
                && !colony.MaterialsMineUnderConstruction)
                return "Deep-Core";
            return "";
        }

        // Stats scroll: stay where the player scrolled; only snap to the top when they are already there.
        float lastStatsScrollSet = -1f;
        bool statsUserScrolled;

        public void Refresh(MainGameColony colony) => Refresh(colony, force: false);

        /// <param name="force">Bypass throttle (prologue boot only).</param>
        public void Refresh(MainGameColony colony, bool force)
        {
            if (!force && Time.unscaledTime < nextHudRefreshTime) return;
            nextHudRefreshTime = Time.unscaledTime + HudRefreshMinInterval;
            RefreshInternal(colony);
        }

        void RefreshInternal(MainGameColony colony)
        {
            if (colony == null || objectiveText == null) return;

            MainGameConstruction.ReconcileActiveJobs();

            string obj = colony.ObjectiveText(out MainGameBuildingId suggest, out bool wantDrone);
            bool won = !colony.ContractCancelled
                        && colony.MainGameStep >= MainGameData.MainGameSteps;
            bool chapter = colony.TerraformChapterActive;
            objectiveText.text = MainGameUiText.SanitizeForTmp(colony.ContractCancelled
                ? "CONTRACT CANCELLED\n" + colony.ContractMessage
                : chapter
                    ? "TERRAFORMING\n" + MainGameUiText.TrimBannerObjective(obj)
                    : won
                    ? "PROLOGUE COMPLETE\nContract held. The corporation signs off on the opening mission."
                    : $"PROLOGUE - Step {colony.MainGameStep + 1}\n{MainGameUiText.TrimBannerObjective(obj)}");
            // t559u: the objective shows in ONE place, the hint pill above the cards. The banner row above stays
            // (hidden) so bots / diagnostics that read it keep working.
            bool dependenceRisk = chapter && colony.DependenceContractAtRisk;
            hintTag = colony.ContractCancelled ? "CONTRACT CANCELLED"
                : dependenceRisk ? "CONTRACT AT RISK"
                : chapter ? "TERRAFORMING"
                : won ? "PROLOGUE COMPLETE"
                : $"STEP {colony.MainGameStep + 1}";
            hintOverride = colony.ContractCancelled ? colony.ContractMessage
                : dependenceRisk ? colony.DependenceRiskLine()
                : won && !chapter ? "Contract held. The corporation signs off on the opening mission."
                : null;
            if (endWeekButton != null)
                endWeekButton.interactable = !colony.ContractCancelled && (!won || chapter);
            if (won && !chapter)
                MainGameController.Instance?.TryCelebrateMainGameVictory();
            if (!colony.ContractCancelled && (!won || chapter))
                GameDevTV.RTS.UI.Containers.BottomBarActionsUI.RequestRevealCard(
                    HandCardKeyForObjective(colony, suggest, wantDrone));

            var coming = new StringBuilder();
            if (!won && !colony.ContractCancelled && !colony.ShuttleLanded && colony.ShuttleLandWeek >= 0)
            {
                coming.Append("Shuttle in ").Append(MainGameColony.SpanText(colony.HoursUntilWeekMark(colony.ShuttleLandWeek)));
            }
            // No "coming up" once the run is over, and none for a storm that already passed.
            bool stormAhead = colony.DustStormActive || colony.StormLandWeek >= colony.Week;
            if (!won && !colony.ContractCancelled && colony.StormLandWeek >= 0 && stormAhead)
            {
                if (coming.Length > 0) coming.Append(" · ");
                coming.Append(colony.DustStormActive
                    ? "DUST STORM · ends in " + MainGameColony.SpanText(colony.HoursUntilWeekMark(colony.StormLandWeek + MainGameData.MainGameStormWeeks))
                    : "Storm in " + MainGameColony.SpanText(colony.HoursUntilWeekMark(colony.StormLandWeek)));
            }
            // PK Phase 2 supply drops (Brian t638u): next Earth drop, or that it landed this week.
            // Declutter pass (Brian 2026-12-21): the supply-drop countdown is not repeated here any more; the dedicated
            // SUPPLY DROP pill (top right) already shows it. Only the cargo-pod part stays on this line.
            string dropChip = (!won || chapter) && !colony.ContractCancelled ? colony.SupplyPodChip() : "";
            if (!string.IsNullOrEmpty(dropChip))
            {
                if (coming.Length > 0) coming.Append(" · ");
                coming.Append(dropChip);
            }
            string comingLine = coming.Length > 0
                ? $"Coming up: {coming}"
                : "";
            if (comingUpText != null)
                comingUpText.gameObject.SetActive(false);

            int need = colony.O2Need();
            double runway = colony.O2Runway();
            string runwayStr = runway > 1000 ? "inf" : runway.ToString("0.0");
            string crew = colony.ColonistsWorking ? "crew working" : "crew stopped";
            var meters = new StringBuilder();
            meters.Append("SAT ").Append(colony.Satisfaction)
                .Append(" · Faith ").Append(colony.Faith)
                .Append(" · ").Append(MainGameEarthDependence.MeterChip(colony)).Append(colony.DependenceBannerSuffix())
                .Append(" · AIR ").Append(colony.Oxygen).Append(" / ").Append(MainGameColony.PerDay(need)).Append(" per day")
                .Append(" · ").Append(runway > 1000 ? "inf" : (runway * MainGameColonyTime.DaysPerWeek).ToString("0")).Append(" days left")
                .Append(" · beds ").Append(colony.TotalBeds()).Append('/').Append(colony.Colonists)
                .Append(" · ").Append(PowerSourceStatus(colony));
            meters.Append(FormatTypedStocks(colony));

            if (colony.TerraformChapterActive)
            {
                meters.Append("\n").Append(colony.TerraformMetersLine());
            }
            if (!string.IsNullOrEmpty(comingLine))
                meters.Append("\n").Append(comingLine);
            airText.text = SpaceBannerStats(meters.ToString());
            topRowRest = airText.text;
            PaintTopRowBattery(colony);

            if (statsText != null)
            {
                string activity = null;
                var mission = MainGameSurveyMission.Instance;
                if (mission != null && mission.IsSearching)
                    activity = mission.TeamOnBreak
                        ? "Surveying · resting until work starts"
                        : mission.TeamWalking
                        ? "Surveying · on foot"
                        : $"Surveying · scanning {Mathf.Min(mission.DaysElapsed, mission.DaysRequired) * MainGameWorkday.WorkHoursPerShift:0.#}/{mission.DaysRequired * MainGameWorkday.WorkHoursPerShift:0.#} work h";
                string body = colony.StatsText(activity);
                if (body != lastStatsSnapshot)
                {
                    float scrollNow = statsScroll != null ? statsScroll.verticalNormalizedPosition : 1f;
                    if (lastStatsScrollSet >= 0f && Mathf.Abs(scrollNow - lastStatsScrollSet) > 0.02f)
                        statsUserScrolled = scrollNow < 0.98f;
                    lastStatsSnapshot = body;
                    statsText.text = MainGameUiText.SanitizeForTmp(body);
                    statsText.ForceMeshUpdate();
                    // Measure at the width left once the scrollbar shows (it shrinks the viewport),
                    // plus a line of slack, so the guide's last lines are never cut off.
                    float measureW = statsText.rectTransform.rect.width > 40f
                        ? statsText.rectTransform.rect.width - 18f
                        : StatsPanelWidth - 46f;
                    float prefH = statsText.GetPreferredValues(statsText.text, measureW, 0f).y;
                    float bodyH = Mathf.Max(160f, Mathf.Max(prefH, statsText.preferredHeight) + 30f);
                    var textRt = statsText.rectTransform;
                    if (textRt != null)
                        textRt.sizeDelta = new Vector2(-8f, bodyH);
                    if (statsContent != null)
                        statsContent.sizeDelta = new Vector2(0f, bodyH);
                    if (statsScroll != null)
                    {
                        float target = statsUserScrolled ? Mathf.Clamp01(scrollNow) : 1f;
                        statsScroll.verticalNormalizedPosition = target;
                        lastStatsScrollSet = target;
                    }
                }
            }

            // Colonists speak up about food / beds / rest (once per condition change, at most weekly).
            if (!won && !colony.ContractCancelled && !BriefingBlocksClicks)
            {
                var complaints = colony.TakeNewComplaints();
                if (complaints.Count > 0)
                    ShowComplaints(complaints);
            }
            if (won && complaintQueue.Count > 0)
            {
                complaintQueue.Clear();
                RenderComplaintBubble();
            }
            ClearSolvedComplaintBubble(colony);

            // Colonist early warnings: one new corner note at a time, never over a note already showing.
            if (!BriefingBlocksClicks && !colony.ContractCancelled)
            {
                // One-time tip: build a materials producer as soon as one can be built (Brian 2026-12-09).
                string materialsTip = colony.TakeMaterialsProducerTip();
                if (!string.IsNullOrEmpty(materialsTip))
                    ShowNote(new List<string> { materialsTip });
                var fresh = string.IsNullOrEmpty(materialsTip) ? colony.TakeNewAlerts(1) : new List<string>();
                if (fresh.Count > 0)
                    ShowNote(fresh);
            }

            if (scanButton != null)
                scanButton.gameObject.SetActive(false);

            // Brian t925u: outpost setup guide (numbered steps) while the loaded outpost is not online yet.
            string outpostTag = null, outpostBody = null; bool outpostGuide = !colony.ContractCancelled && (!won || chapter)
                && MainGameOutpostSetupGuide.TryGetHint(colony, out outpostTag, out outpostBody);
            if (outpostGuide) hintTag = outpostTag;
            string outpostOnline = MainGameOutpostSetupGuide.TakeOnlineNote(colony);
            if (!string.IsNullOrEmpty(outpostOnline)) ShowNote(new List<string> { outpostOnline });

            hintInObjectiveBox = false;
            if (hintText != null)
            {
                var mission = MainGameSurveyMission.Instance;
                if (mission != null && mission.IsSearching)
                {
                    bool paused = Time.timeScale <= 0.01f;
                    // PK 31: real progress of the on-foot team; once its find moved the story on, the next step's hint follows.
                    string prog = mission.ProgressLine();
                    string next = mission.StepAdvancedSinceStart(colony) ? " " + MainGameGuidance.ActionHint(colony, out _, out _) : "";
                    hintText.text = HintWithTag(paused
                        ? $"{prog} — time is PAUSED. {MainGameGuidance.RunTimeHint}{next}"
                        : $"{prog}.{next}");
                }
                else
                {
                    string baseHint = outpostGuide ? outpostBody : hintOverride ?? MainGameGuidance.ActionHint(colony, out _, out _);
                    bool showJump = false;
                    if (colony != null && colony.TerraformChapterActive && !colony.ContractCancelled && !outpostGuide && hintOverride == null)
                    {
                        var ga = colony.GetGlobalNextAction();
                        if (ga.HasAction)
                        {
                            // HGW-423: bottom-right camp switcher already has Home: Landing Basin & Next camp — remove duplicate Go to camp button.
                            showJump = false;
                            if (ga.IsCrisis || ga.TargetSector != colony.ActiveCampIndex || colony.IsCampAutoMode(colony.ActiveCampIndex))
                                baseHint = ga.ShortLabel != null && ga.ShortLabel.StartsWith("DO THIS:", System.StringComparison.Ordinal)
                                    ? ga.ShortLabel
                                    : "DO THIS: " + ga.ShortLabel;
                            if (doThisJumpBg != null && doThisJumpLabel != null)
                            {
                                doThisJumpBg.color = ga.IsCrisis
                                    ? new Color(0.75f, 0.22f, 0.18f, 1f)
                                    : new Color(1f, 0.72f, 0.25f, 1f);
                                doThisJumpLabel.color = ga.IsCrisis ? Color.white : new Color(0.059f, 0.102f, 0.180f, 1f);
                                doThisJumpLabel.text = ga.OpenPlanetMap
                                    ? "Planet Map >"
                                    : ga.TargetSector != colony.ActiveCampIndex
                                        ? "Go to " + ga.CampName + " >"
                                        : "Plan (G) >";
                            }
                            hintText.color = ga.IsCrisis ? new Color(1f, 0.62f, 0.48f, 1f) : new Color(1f, 0.96f, 0.45f, 1f);
                        }
                    }
                    else
                    {
                        hintText.color = new Color(1f, 0.96f, 0.45f, 1f);
                    }
                    if (doThisJumpGo != null && doThisJumpGo.activeSelf != showJump) doThisJumpGo.SetActive(showJump);
                    if (hintText != null)
                        hintText.rectTransform.offsetMax = new Vector2(showJump ? -226f : -12f, -4f);
                    if (colony != null && !outpostGuide && hintOverride == null
                        && GameDevTV.RTS.Audio.AudioManager.IsCrisis(colony, out _))
                    {
                        var reasons = GameDevTV.RTS.Audio.AudioManager.ActiveCrisisReasons(colony);
                        if (reasons.Count > 0)
                        {
                            baseHint = "ALERT: " + string.Join("  |  ", reasons);
                            hintText.color = new Color(1f, 0.58f, 0.44f, 1f);
                        }
                    }
                    hintText.text = HintWithTag(baseHint);
                    // HGW-407 pass 4: drop the bar only when the Objective Box already says exactly this.
                    if (colony != null && colony.TerraformChapterActive && MainGamePlanetMapUI.CleanGlobe && !outpostGuide && hintOverride == null
                        && colony.ActiveCampIndex == 0 && !MainGameSpectate.IsActive)
                    {
                        string same = MainGameGuidance.AgeOneLead(colony);
                        if (string.IsNullOrEmpty(same)) same = MainGameGuidance.AgeOneResearchLead(colony);
                        hintInObjectiveBox = !string.IsNullOrEmpty(same) && baseHint == "DO THIS: " + same;
                        // HGW-407 pass 5: a live Age I crisis is shown in the Objective Box.
                        if (!hintInObjectiveBox && MainGameObjectiveBoxUI.CrisisInBox(colony) && colony.GetGlobalNextAction().IsCrisis)
                            hintInObjectiveBox = true;
                        // HGW-407 pass 6: the Objective Box is the only instruction in Age I; it carries the CABLE line.
                        if (MainGameObjectiveBoxUI.CrisisInBox(colony)) hintInObjectiveBox = true;
                    }
                    // HGW-424: keep compact Prevention Readiness Grade + Streak pill refreshed at every camp.
                    if (colony != null) MainGamePreventionUI.RefreshHud(colony);
                    if (colony != null) MainGameQrfUI.RefreshHud(colony); // HGW-425
                    // HGW-409: at an outpost in Ages II-V the Objective Box carries the mission; a crisis keeps its bar.
                    if (colony != null && colony.ActiveCampIndex != 0 && colony.CurrentEra != MarsEra.FrontierLanding && colony.CriticalMission != null
                        && MainGamePlanetMapUI.CleanGlobe && !outpostGuide && hintOverride == null && !MainGameSpectate.IsActive
                        && !colony.GetGlobalNextAction().IsCrisis)
                        hintInObjectiveBox = true;
                }
            }

        }

        /// <summary>t559u: the one objective line, led by a small step tag.</summary>
        string HintWithTag(string body)
        {
            if (!string.IsNullOrEmpty(body))
            {
                while (body.StartsWith("DO THIS: DO THIS:", System.StringComparison.Ordinal))
                    body = body.Substring("DO THIS: ".Length);
            }
            string tag = string.IsNullOrEmpty(hintTag) ? "" : $"<color=#7FD8FF>{hintTag}</color>   ";
            string shown = MainGameUiText.SanitizeForTmp(PowerOnOwnLine(body));
            if (hintText != null && !string.IsNullOrEmpty(shown))
            {
                var rt = hintText.rectTransform.rect;
                if (rt.width > 100f && rt.height > 10f)
                {
                    // Measure at the smallest size; if even that overflows, drop the forced line break first.
                    bool auto = hintText.enableAutoSizing;
                    float fs = hintText.fontSize;
                    hintText.enableAutoSizing = false;
                    hintText.fontSize = hintText.fontSizeMin;
                    bool Fits(string s) => hintText.GetPreferredValues(tag + s, rt.width, 0f).y <= rt.height + 1f;
                    if (!Fits(shown)) shown = shown.Replace("\n", " ");
                    // Still too long: trim trailing sentences of the longest part.
                    for (int guard = 0; guard < 8 && !Fits(shown); guard++)
                    {
                        int cut = shown.LastIndexOf(". ", shown.Length - 2, System.StringComparison.Ordinal);
                        if (cut < 40) break;
                        shown = shown.Substring(0, cut + 1);
                    }
                    hintText.fontSize = fs;
                    hintText.enableAutoSizing = auto;
                }
            }
            return tag + shown;
        }

        /// <summary>v2 2026-12-16: start the POWER instruction on its own line so it is never cut off at the end of the hint.</summary>
        static string PowerOnOwnLine(string body)
        {
            if (string.IsNullOrEmpty(body)) return body;
            int i = body.IndexOf(" POWER: ", System.StringComparison.Ordinal);
            if (i <= 0) return body;
            return body.Substring(0, i) + "\n" + body.Substring(i + 1);
        }

        /// <summary>t559u: resource banner reads as spaced chips instead of a dotted wall of text.</summary>
        static string SpaceBannerStats(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            string s = MainGameUiText.SanitizeForTmp(raw.Replace(" · ", ""));
            return s.Replace("", "<color=#5B7899>   |   </color>");
        }

        public RectTransform GuideTimelineRect => timelineUi != null ? timelineUi.GuideRect : null;
        public RectTransform GuideFastForwardRect => timelineUi != null ? timelineUi.GuideFastForwardRect : null;
        /// <summary>HGW-419: the top-centre SHIP / OUTPOST BATTERY readout, so guide callouts can keep clear of it.</summary>
        public RectTransform GuideBatteryRect => batteryBox != null && batteryBox.activeInHierarchy ? (RectTransform)batteryBox.transform : null;
        public RectTransform GuideHintRect => hintBarGo != null && hintBarGo.activeInHierarchy ? (RectTransform)hintBarGo.transform : null;
        public RectTransform GuideAdvanceTimeOnGlobeRect => timelineUi != null ? timelineUi.GuideAdvanceTimeOnGlobeRect : null;

        public bool BriefingBlocksClicks =>
            (briefing != null && briefing.IsBlocking)
            || (upgradePanel != null && upgradePanel.IsOpen)
            || MainGamePlanetMapUI.IsShowing
            || MainGameDecisionWindowUI.IsOpen;

        public bool BriefingPanelBlocking => briefing != null && briefing.IsBlocking;

        public bool BriefingPointerBlocksWorldAtPointer() =>
            (upgradePanel != null && upgradePanel.PointerBlocksWorldClicks())
            || (briefing != null && briefing.PointerBlocksWorldClicks())
            || MainGamePlanetMapUI.IsShowing
            || MainGameDecisionWindowUI.IsOpen;

        public void RefreshTimeControls()
        {
            var clock = MainGameTimeLapse.Instance;
            if (timeLabel != null)
            {
                if (clock != null)
                {
                    int w = MainGameController.Instance?.Colony?.Week ?? 0;
                    string plays = clock.RunEnded || MainGamePlanetMapUI.CleanGlobe ? ""
                        : clock.DayStepActive ? "  ·  Plays: one hour passes"
                        : clock.IsPaused ? $"  ·  Plays {clock.PlaysLeft}/{MainGamePlayBudget.Max}"
                        : "  ·  Plays free";
                    timeLabel.text = MainGameUiText.SanitizeForTmp(
                        $"TIME  {clock.SpeedLabel()}   {MainGameWorkday.HudText(w, clock.DayIndex, clock.HourOfDay)}{plays}");
                }
                else
                    timeLabel.text = MainGameUiText.SanitizeForTmp("TIME  —");
            }

            if (fpsText != null)
            {
                int fps = MainGamePerformanceBudget.SmoothedFps();
                bool paused = clock != null && clock.IsPaused;
                fpsText.text = MainGameUiText.SanitizeForTmp(fps > 0
                    ? (paused ? $"PAUSED · {fps} fps" : $"FPS {fps}")
                    : (paused ? "PAUSED" : "FPS —"));
                fpsText.color = fps >= 45
                    ? new Color(0.55f, 0.95f, 0.65f, 1f)
                    : fps >= 30
                        ? new Color(0.95f, 0.88f, 0.45f, 1f)
                        : new Color(1f, 0.45f, 0.4f, 1f);
            }

            bool ended = clock != null && clock.RunEnded;
            RefreshTopClockPausePill(clock, ended);
            SetSpeedInteractable(pauseButton, !ended);
            SetSpeedInteractable(slowButton, !ended);
            SetSpeedInteractable(normalButton, !ended);
            SetSpeedInteractable(fastButton, !ended);
            SetSpeedInteractable(fasterButton, !ended);
            if (endWeekButton != null && MainGameController.Instance?.Colony != null)
                endWeekButton.interactable = !MainGameController.Instance.Colony.ContractCancelled;

            HighlightSpeedButton(MainGameTimeLapse.Speed.Pause, pauseButton);
            HighlightSpeedButton(MainGameTimeLapse.Speed.Fastest, slowButton);
            HighlightSpeedButton(MainGameTimeLapse.Speed.Normal, normalButton);
            HighlightSpeedButton(MainGameTimeLapse.Speed.Fast, fastButton);
            HighlightSpeedButton(MainGameTimeLapse.Speed.Faster, fasterButton);
        }

        static void SetSpeedInteractable(Button btn, bool interactable)
        {
            if (btn != null) btn.interactable = interactable;
        }

        /// <summary>Press-and-hold jog: advance only while the pointer is down on the speed button.</summary>
        static void WireJogHold(Button btn, MainGameTimeLapse.Speed speed)
        {
            if (btn == null) return;
            btn.onClick.RemoveAllListeners();
            var et = btn.gameObject.GetComponent<EventTrigger>() ?? btn.gameObject.AddComponent<EventTrigger>();
            et.triggers.Clear();
            void Add(EventTriggerType type, System.Action action)
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddListener(_ => action());
                et.triggers.Add(entry);
            }
            Add(EventTriggerType.PointerDown, () => MainGameTimeLapse.Instance?.BeginJog(speed, fromPointer: true));
            Add(EventTriggerType.PointerUp, () => MainGameTimeLapse.Instance?.EndJog());
            Add(EventTriggerType.PointerExit, () =>
            {
                var clock = MainGameTimeLapse.Instance;
                if (clock != null && clock.JogActive) clock.EndJog();
            });
        }

        void HighlightSpeedButton(MainGameTimeLapse.Speed speed, Button btn)
        {
            if (btn == null) return;
            var img = btn.GetComponent<Image>();
            if (img == null) return;
            bool on = MainGameTimeLapse.Instance != null && MainGameTimeLapse.Instance.CurrentSpeed == speed;
            img.color = on
                ? new Color(0.20f, 0.65f, 0.35f, 0.98f)
                : new Color(0.12f, 0.42f, 0.62f, 0.98f);
        }

        void UpdateWeekProgressBar()
        {
            if (weekProgressFill == null) return;
            var clock = MainGameTimeLapse.Instance;
            float p = clock != null ? clock.WeekProgress01 : 0f;
            weekProgressFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(p), 1f);
            var colony = MainGameController.Instance?.Colony;
            timelineUi?.Refresh(colony, clock);
            // t737u: the battery markers now live on the bottom timeline bar (MainGameTimelineUI.Battery.cs).
        }

        // ── t730u: red "battery empty" marker on the TIME row progress line ─────
        RectTransform batteryEmptyTick;
        TextMeshProUGUI batteryEmptyArrow;
        TextMeshProUGUI batteryEmptyLabel;
        const float WeekBarWidth = 320f;

        /// <summary>
        /// Brian t730u: red marker on the progress line under the TIME row at the projected game time the ship battery
        /// hits 0 at the current net drain, labelled "BATTERY EMPTY Day D · HH:MM". The line spans the current 7-day
        /// week; if the run-out is past the end of the line it is clamped to the right edge with an arrow.
        /// Hidden when the battery is not draining or the run-out is more than 7 days away. UI only.
        /// </summary>
        void UpdateBatteryEmptyMarker(MainGameColony colony, MainGameTimeLapse clock)
        {
            if (weekProgressFill == null) return;
            bool show = false;
            double hoursLeft = -1;
            bool empty = false;
            if (colony != null && clock != null && !colony.ContractCancelled)
            {
                empty = colony.ShipBatteryKwh <= 0.0001;
                hoursLeft = colony.ShipBatteryHoursLeft();
                show = empty ? colony.ShipBatteryAlertLevel() == 4 : (hoursLeft >= 0 && hoursLeft <= 7.0 * 24.0);
            }
            if (show && batteryEmptyTick == null) BuildBatteryEmptyMarker();
            if (batteryEmptyTick == null) return;
            if (batteryEmptyTick.gameObject.activeSelf != show) batteryEmptyTick.gameObject.SetActive(show);
            if (batteryEmptyLabel.gameObject.activeSelf != show) batteryEmptyLabel.gameObject.SetActive(show);
            if (!show)
            {
                if (batteryEmptyArrow.gameObject.activeSelf) batteryEmptyArrow.gameObject.SetActive(false);
                return;
            }

            double weekSec = MainGameTimeLapse.SecondsPerWeekNormal;
            double h = empty ? 0.0 : hoursLeft;
            double targetInWeek = clock.WeekProgress01 * weekSec + h * MainGameTimeLapse.SecondsPerHour;
            bool clamped = targetInWeek > weekSec;
            float frac = clamped ? 1f : Mathf.Clamp01((float)(targetInWeek / weekSec));
            batteryEmptyTick.anchorMin = batteryEmptyTick.anchorMax = new Vector2(frac, 0.5f);
            batteryEmptyTick.anchoredPosition = Vector2.zero;
            if (batteryEmptyArrow.gameObject.activeSelf != clamped) batteryEmptyArrow.gameObject.SetActive(clamped);

            double targetAbs = clock.AbsoluteGameSeconds + h * MainGameTimeLapse.SecondsPerHour;
            int day = (int)System.Math.Floor(targetAbs / MainGameTimeLapse.SecondsPerDay) + 1;
            float hourOfDay = (float)((targetAbs % MainGameTimeLapse.SecondsPerDay) / MainGameTimeLapse.SecondsPerHour);
            string text = empty ? "BATTERY EMPTY NOW" : $"BATTERY EMPTY Day {day} · {MainGameWorkday.ClockText(hourOfDay)}";
            if (clamped) text += "  (past this week)";
            text = MainGameUiText.SanitizeForTmp(text);
            if (batteryEmptyLabel.text != text) batteryEmptyLabel.text = text;
            // Sit just right of the TIME text (which changes width with speed and day), never on top of it.
            float timeRight = LeftHudInset + (timeLabel != null ? timeLabel.preferredWidth : 380f);
            float lx = Mathf.Max(LeftHudInset + WeekBarWidth + 18f, timeRight + 28f);
            if (!Mathf.Approximately(batteryEmptyLabel.rectTransform.anchoredPosition.x, lx))
                batteryEmptyLabel.rectTransform.anchoredPosition = new Vector2(lx, -71f);
        }

        void BuildBatteryEmptyMarker()
        {
            var bar = weekProgressFill.transform.parent; // WeekProgressBg
            var tickGo = new GameObject("BatteryEmptyTick");
            tickGo.transform.SetParent(bar, false);
            var tickImg = tickGo.AddComponent<Image>();
            tickImg.color = new Color(1f, 0.18f, 0.12f, 1f);
            tickImg.raycastTarget = false;
            batteryEmptyTick = tickImg.rectTransform;
            batteryEmptyTick.pivot = new Vector2(0.5f, 0.5f);
            batteryEmptyTick.sizeDelta = new Vector2(3f, 12f);

            var arrowGo = new GameObject("BatteryEmptyArrow");
            arrowGo.transform.SetParent(tickGo.transform, false);
            batteryEmptyArrow = arrowGo.AddComponent<TextMeshProUGUI>();
            batteryEmptyArrow.font = timeLabel != null ? timeLabel.font : batteryEmptyArrow.font;
            batteryEmptyArrow.fontSize = 14f;
            batteryEmptyArrow.fontStyle = FontStyles.Bold;
            batteryEmptyArrow.color = new Color(1f, 0.25f, 0.18f, 1f);
            batteryEmptyArrow.alignment = TextAlignmentOptions.MidlineLeft;
            batteryEmptyArrow.raycastTarget = false;
            batteryEmptyArrow.text = ">";
            var art = batteryEmptyArrow.rectTransform;
            art.anchorMin = art.anchorMax = new Vector2(1f, 0.5f);
            art.pivot = new Vector2(0f, 0.5f);
            art.anchoredPosition = new Vector2(1f, 0f);
            art.sizeDelta = new Vector2(14f, 16f);
            arrowGo.SetActive(false);

            var labelGo = new GameObject("BatteryEmptyLabel");
            labelGo.transform.SetParent(bar.parent, false);
            batteryEmptyLabel = labelGo.AddComponent<TextMeshProUGUI>();
            batteryEmptyLabel.font = timeLabel != null ? timeLabel.font : batteryEmptyLabel.font;
            batteryEmptyLabel.fontSize = 16f;
            batteryEmptyLabel.fontStyle = FontStyles.Bold;
            batteryEmptyLabel.color = new Color(1f, 0.36f, 0.28f, 1f);
            batteryEmptyLabel.outlineWidth = 0.22f;
            batteryEmptyLabel.outlineColor = new Color(0.2f, 0f, 0f, 1f);
            batteryEmptyLabel.alignment = TextAlignmentOptions.MidlineLeft;
            batteryEmptyLabel.raycastTarget = false;
            batteryEmptyLabel.textWrappingMode = TextWrappingModes.NoWrap;
            batteryEmptyLabel.overflowMode = TextOverflowModes.Overflow;
            var lrt = batteryEmptyLabel.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 1f);
            lrt.pivot = new Vector2(0f, 0.5f);
            lrt.anchoredPosition = new Vector2(LeftHudInset + WeekBarWidth + 18f, -71f);
            lrt.sizeDelta = new Vector2(420f, 20f);
        }

        public bool ChromeRetracted => chromeRetracted;

        public void ToggleChromeRetracted() => SetChromeRetracted(!chromeRetracted);

        public void ToggleStatsDetail() => SetStatsDetailExpanded(!statsDetailExpanded);

        /// <summary>True while the Details drawer is open (top right).</summary>
        public bool StatsDetailExpanded => statsDetailExpanded;

        public void SetStatsDetailExpanded(bool expanded)
        {
            // HUD Slice 1: Details drawer hidden until after the first Upgrade juncture.
            var discloseCol = MainGameController.Instance?.Colony;
            if (expanded && discloseCol != null && !discloseCol.HudStatsDetailShown) return;
            if (statsDetailExpanded == expanded && statsChromeGo != null) return;
            statsDetailExpanded = expanded;
            ApplyStatsDetailLayout();
        }

        void ApplyStatsDetailLayout()
        {
            if (statsChromeGo == null) return;
            var statsRt = statsChromeGo.GetComponent<RectTransform>();
            if (statsRt != null)
            {
                if (statsDetailExpanded)
                {
                    statsRt.anchorMin = new Vector2(1f, 0f);
                    statsRt.anchorMax = new Vector2(1f, 1f);
                    statsRt.pivot = new Vector2(1f, 1f);
                    statsRt.anchoredPosition = Vector2.zero;
                    statsRt.sizeDelta = Vector2.zero;
                    statsRt.offsetMin = new Vector2(-(StatsPanelWidth + 12f), MainGameUiLayout.StatsPanelBottomInset);
                    statsRt.offsetMax = new Vector2(-12f, -(BannerHeight + 12f));
                }
                else
                {
                    // Lower-right chrome cluster (Brian 2026-12-21): collapsed Details chip sits bottom right, above the
                    // timeline, between the Planet Map button and the Hide UI chip.
                    statsRt.anchorMin = statsRt.anchorMax = new Vector2(1f, 0f);
                    statsRt.pivot = new Vector2(1f, 0f);
                    statsRt.anchoredPosition = new Vector2(-(12f + 104f + 6f), MainGameUiLayout.TimelineStripHeight + 8f);
                    statsRt.sizeDelta = new Vector2(132f, 34f);
                }
            }
            if (statsPanelToggleButton != null)
            {
                var tRt = statsPanelToggleButton.GetComponent<RectTransform>();
                tRt.anchorMin = tRt.anchorMax = new Vector2(0f, 1f);
                tRt.pivot = new Vector2(0f, 1f);
                tRt.anchoredPosition = statsDetailExpanded ? new Vector2(10f, -8f) : new Vector2(4f, -4f);
                tRt.sizeDelta = statsDetailExpanded
                    ? new Vector2(150f, 34f)
                    : new Vector2(132f - 8f, 34f - 6f);
            }
            // HUD Slice 1: hide the whole ColonyStats chip (Details button) until disclosed.
            var discloseCol = MainGameController.Instance?.Colony;
            bool statsDisclosed = discloseCol == null || discloseCol.HudStatsDetailShown;
            if (statsChromeGo.activeSelf != statsDisclosed) statsChromeGo.SetActive(statsDisclosed);
            if (statsScrollGo != null)
                statsScrollGo.SetActive(statsDetailExpanded && statsDisclosed);
            // STATUS lives in the Details drawer: hide it with the drawer so it never spills out of the collapsed chip.
            if (statusBox != null && statusBox.BoxRect != null && statusBox.BoxRect.parent == statsChromeGo.transform)
                statusBox.BoxRect.gameObject.SetActive(statsDetailExpanded && statsDisclosed);
            if (statsPanelToggleLabel != null)
                statsPanelToggleLabel.text = statsDetailExpanded ? "Hide details" : "Details";
            if (endWeekButton != null)
            {
                var endRt = endWeekButton.GetComponent<RectTransform>();
                if (endRt != null)
                {
                    if (statsDetailExpanded)
                    {
                        endRt.anchorMin = endRt.anchorMax = new Vector2(1f, 1f);
                        endRt.pivot = new Vector2(1f, 1f);
                        endRt.anchoredPosition = new Vector2(-10f, -40f);
                        endRt.sizeDelta = new Vector2(176f, 46f);
                    }
                    else
                    {
                        endRt.anchorMin = endRt.anchorMax = new Vector2(1f, 0.5f);
                        endRt.pivot = new Vector2(1f, 0.5f);
                        endRt.anchoredPosition = new Vector2(-10f, 0f);
                        endRt.sizeDelta = new Vector2(196f, 42f);
                    }
                }
                var endLabel = endWeekButton.GetComponentInChildren<TextMeshProUGUI>();
                if (endLabel != null)
                    endLabel.fontSize = statsDetailExpanded ? 22f : 24f;
            }
        }

        public void SetChromeRetracted(bool retracted)
        {
            if (chromeRetracted == retracted && bannerChromeGo != null) return;
            chromeRetracted = retracted;
            ApplyChromeRetracted();
        }

        void ApplyChromeRetracted()
        {
            bool show = !chromeRetracted;
            if (bannerChromeGo != null) bannerChromeGo.SetActive(show);
            if (statsChromeGo != null) statsChromeGo.SetActive(show);
            if (hintText != null) hintText.gameObject.SetActive(show);
            SyncHintBarVisibility();
            if (chromeToggleLabel != null)
                chromeToggleLabel.text = chromeRetracted ? "Show UI (H)" : "Hide UI (H)";
            if (chromeChipGo != null)
            {
                var chipRt = chromeChipGo.GetComponent<RectTransform>();
                PlaceChromeChip(chipRt);
                LayoutChromeChipButtons();
                chromeChipGo.transform.SetAsLastSibling();
            }
            SyncChipEndWeekState();
        }

        void SyncChipEndWeekState()
        {
            if (chipEndWeekButton == null) return;
            var colony = MainGameController.Instance?.Colony;
            bool canEnd = colony != null && !colony.ContractCancelled
                && (colony.MainGameStep < MainGameData.MainGameSteps || colony.TerraformChapterActive);
            chipEndWeekButton.gameObject.SetActive(false);
            chipEndWeekButton.interactable = canEnd;
        }

        Button topPausePillBtn;
        Image topPausePillImg;
        TextMeshProUGUI topPausePillLabel;

        void BuildTopClockPausePill(Transform bannerParent)
        {
            var go = new GameObject("TopClockPausePill", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(bannerParent, false);
            // Globe Objective Box is sorting 1400 and covers this pill, so clicks never reached it.
            var pillCanvas = go.AddComponent<Canvas>();
            pillCanvas.overrideSorting = true;
            pillCanvas.sortingOrder = 1450;
            go.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(LeftHudInset + 390f, -57f);
            rt.sizeDelta = new Vector2(106f, 24f);
            topPausePillImg = go.GetComponent<Image>();
            topPausePillImg.color = new Color32(0x12, 0x2A, 0x57, 240);
            var ol = go.AddComponent<Outline>();
            ol.effectColor = new Color32(0x00, 0xC2, 0xFF, 190);
            ol.effectDistance = new Vector2(1f, -1f);
            topPausePillBtn = go.GetComponent<Button>();
            topPausePillBtn.targetGraphic = topPausePillImg;
            // HGW-423: disable UI keyboard navigation so Spacebar never double-fires this button alongside TimeLapse.
            topPausePillBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            topPausePillBtn.onClick.AddListener(() =>
            {
                var es = UnityEngine.EventSystems.EventSystem.current;
                if (es != null && es.currentSelectedGameObject == topPausePillBtn.gameObject)
                    es.SetSelectedGameObject(null);
                var clk = MainGameTimeLapse.Instance;
                if (clk == null || clk.RunEnded) return;
                // Globe time is owned by the scan control. The top pill used to ignore the click whenever
                // the Globe was open (hold "globe open" / "briefing open"), which felt like a huge pause delay.
                if (MainGamePlanetMapUI.IsShowing && MainGamePlanetMapUI.Instance != null
                    && !GameDevTV.RTS.UI.PauseMenuUI.IsOpen
                    && !MainGameDecisionWindowUI.IsOpen)
                {
                    MainGamePlanetMapUI.Instance.TogglePauseFromTopPill();
                    RefreshTimeControls();
                    return;
                }
                string hold = clk.PauseHoldReason();
                if (!string.IsNullOrEmpty(hold))
                {
                    RefreshTimeControls();
                    return;
                }
                if (clk.IsPaused) clk.SetSpeed(MainGameTimeLapse.Speed.Normal);
                else clk.ManualPause();
                RefreshTimeControls();
            });
            var lgo = new GameObject("Label", typeof(RectTransform));
            lgo.transform.SetParent(go.transform, false);
            topPausePillLabel = lgo.AddComponent<TextMeshProUGUI>();
            if (TMP_Settings.defaultFontAsset != null) topPausePillLabel.font = TMP_Settings.defaultFontAsset;
            topPausePillLabel.text = "II PAUSE";
            topPausePillLabel.fontSize = 13f;
            topPausePillLabel.fontStyle = FontStyles.Bold;
            topPausePillLabel.alignment = TextAlignmentOptions.Center;
            topPausePillLabel.color = Color.white;
            topPausePillLabel.raycastTarget = false;
            var lrt = topPausePillLabel.rectTransform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;
        }

        void RefreshTopClockPausePill(MainGameTimeLapse clock, bool ended)
        {
            if (topPausePillBtn == null) return;
            topPausePillBtn.interactable = !ended;
            bool paused = clock != null && clock.IsPaused;
            string hold = clock != null ? clock.PauseHoldReason() : "";
            bool held = !string.IsNullOrEmpty(hold);
            bool globePill = MainGamePlanetMapUI.IsShowing && MainGamePlanetMapUI.Instance != null
                && !GameDevTV.RTS.UI.PauseMenuUI.IsOpen && !MainGameDecisionWindowUI.IsOpen;
            if (globePill)
            {
                held = false;
                hold = "";
                paused = !MainGamePlanetMapUI.Instance.IsGeoscapeScanning;
            }
            if (topPausePillLabel != null)
            {
                topPausePillLabel.text = held ? $"PAUSED · {hold}" : (paused ? "> RESUME" : "II PAUSE");
                topPausePillLabel.color = (paused || held) ? new Color32(0x0B, 0x1E, 0x3F, 255) : Color.white;
            }
            if (topPausePillImg != null)
            {
                topPausePillImg.color = (paused || held) ? new Color32(0xFF, 0xB7, 0x03, 255) : new Color32(0x12, 0x2A, 0x57, 240);
                var prt = (RectTransform)topPausePillBtn.transform;
                // On the Globe the Objective Box covers the pill's camp position. Sit just to its right.
                float wantX = MainGamePlanetMapUI.IsShowing ? LeftHudInset + 700f : LeftHudInset + 390f;
                if (!Mathf.Approximately(prt.anchoredPosition.x, wantX)) prt.anchoredPosition = new Vector2(wantX, prt.anchoredPosition.y);
                float wantW = held ? 210f : 106f;
                if (!Mathf.Approximately(prt.sizeDelta.x, wantW)) prt.sizeDelta = new Vector2(wantW, 24f);
            }
        }

        void BuildChromeChip(Transform parent)
        {
            chromeChipGo = new GameObject("ChromeChip");
            chromeChipGo.transform.SetParent(parent, false);
            var chipImg = chromeChipGo.AddComponent<Image>();
            chipImg.color = new Color(0.03f, 0.05f, 0.08f, 0.55f);
            chipImg.raycastTarget = true;
            var chipRt = chromeChipGo.GetComponent<RectTransform>();
            PlaceChromeChip(chipRt);

            chromeToggleButton = MakeSizedButton(chromeChipGo.transform, "Hide UI",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(116f, 34f),
                ToggleChromeRetracted, new Vector2(0f, 0.5f));
            chromeToggleLabel = chromeToggleButton.GetComponentInChildren<TextMeshProUGUI>();
            if (chromeToggleLabel != null) { chromeToggleLabel.fontSize = 13f; chromeToggleLabel.text = "Hide UI (H)"; }

            chipEndWeekButton = MakeSizedButton(chromeChipGo.transform, "End Week",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(122f, 0f), new Vector2(164f, 34f),
                () => MainGameController.Instance?.EndWeek(), new Vector2(0f, 0.5f));
            // End Shift button removed (Brian t654u): shifts end when the week bar completes.
            chipEndWeekButton.gameObject.SetActive(false);
            LayoutChromeChipButtons();
        }

        /// <summary>t559u: Hide UI is a tiny corner chip (bottom-right, above the timeline), never in the play area.</summary>
        static void PlaceChromeChip(RectTransform chipRt)
        {
            chipRt.anchorMin = chipRt.anchorMax = new Vector2(1f, 0f);
            chipRt.pivot = new Vector2(1f, 0f);
            chipRt.anchoredPosition = new Vector2(-12f, MainGameUiLayout.TimelineStripHeight + 8f);
            chipRt.sizeDelta = new Vector2(104f, 26f);
        }

        void LayoutChromeChipButtons()
        {
            if (chromeToggleButton == null) return;
            var toggleRt = chromeToggleButton.GetComponent<RectTransform>();
            if (false)
            {
                toggleRt.anchorMin = new Vector2(0f, 0.5f);
                toggleRt.anchorMax = new Vector2(0f, 0.5f);
                toggleRt.pivot = new Vector2(0f, 0.5f);
                toggleRt.anchoredPosition = new Vector2(4f, 0f);
                toggleRt.sizeDelta = new Vector2(116f, 34f);
                if (chipEndWeekButton != null)
                {
                    var endRt = chipEndWeekButton.GetComponent<RectTransform>();
                    endRt.anchorMin = endRt.anchorMax = new Vector2(0f, 0.5f);
                    endRt.pivot = new Vector2(0f, 0.5f);
                    endRt.anchoredPosition = new Vector2(122f, 0f);
                    endRt.sizeDelta = new Vector2(164f, 34f);
                }
            }
            else
            {
                toggleRt.anchorMin = Vector2.zero;
                toggleRt.anchorMax = Vector2.one;
                toggleRt.pivot = new Vector2(0.5f, 0.5f);
                toggleRt.offsetMin = new Vector2(2f, 2f);
                toggleRt.offsetMax = new Vector2(-2f, -2f);
                toggleRt.anchoredPosition = Vector2.zero;
            }
        }

        public void PresentExploreDilemma(MainGameExploreDilemma dilemma)
        {
            if (MainMenuUI.IsOpen || dilemma == null) return;
            SetChromeRetracted(false);
            briefing?.PresentExploreDilemma(dilemma);
        }

        public void PresentExploreDilemmaIfPending(MainGameColony colony)
        {
            if (MainMenuUI.IsOpen || colony == null || !colony.HasPendingExploreDilemma) return;
            PresentExploreDilemma(colony.PeekExploreDilemma());
        }

        public void ShowOpeningBriefing()
        {
            if (MainMenuUI.IsOpen) return;
            SetChromeRetracted(false);
            var colony = MainGameController.Instance?.Colony;
            if (colony == null) return;
            // HGW-32: opening is still the FIND ICE card (Continue). Weekly reports stay radio + timeline only.
            var composed = MainGameWeekBriefing.Opening(colony);
            DeliverMaraReportAudio(colony, composed, "mara-open", "Mara · open");
            briefing?.PresentOpening(colony);
        }

        public void ShowWeekReport(List<string> log)
        {
            SetChromeRetracted(false);
            var colony = MainGameController.Instance?.Colony;
            if (colony == null) return;

            var composed = briefing != null
                ? briefing.ComposeForAudio(colony, log)
                : MainGameWeekBriefing.Compose(colony, log, default);

            // Crisis (contract cancel) still uses the full-screen cutscene that stops the clock.
            if (composed.Tone == MainGameBriefingTone.Crisis)
            {
                if (ShouldDeferBriefingForArmedCard(colony))
                {
                    ShowNote(log);
                    MainGameRadioChatter.OnMaraReport(composed, "mara-crisis-" + colony.Week);
                    return;
                }
                if (weekReportText != null) weekReportText.text = "";
                briefing?.Present(colony, log);
                return;
            }

            // Normal week report: radio + timeline mark + corner note. Does not HoldForBriefing.
            DeliverMaraReportAudio(colony, composed, "mara-week-" + colony.Week, "Mara · day " + (colony.Week * 7));
            ShowNote(log);
            PresentUpgradeIfPending();
        }

        void DeliverMaraReportAudio(
            MainGameColony colony, MainGameWeekBriefing composed, string key, string timelineLabel)
        {
            MainGameRadioChatter.OnMaraReport(composed, key);
            var clock = MainGameTimeLapse.Instance;
            double abs = MainGameTimeline.AbsoluteNow(colony, clock);
            MainGameTimeline.RecordComms(key, timelineLabel, composed.Speaker, composed.Role, composed.Speech, abs);
            timelineUi?.Refresh(colony, clock);
        }

        static bool ShouldDeferBriefingForArmedCard(MainGameColony colony)
        {
            if (colony.ContractCancelled) return false;

            if (GameDevTV.RTS.Player.PlayerInput.PickedHandIndex >= 0
                || GameDevTV.RTS.Player.PlayerInput.PlacementGhostActive)
                return true;

            var scan = MainGameDroneScan.Instance;
            return scan != null && (scan.AwaitingMarkPick || scan.ScanMode);
        }

        /// <summary>A short line in the corner. Does not bring a person on screen.</summary>
        public void ShowNote(List<string> log)
        {
            if (statusBox == null) return;
            statusBox.Push(MainGameOutpostHub.Relabel(log == null || log.Count == 0 ? "7-day report." : string.Join("\n", log)));
            if (briefing == null || !briefing.IsBlocking)
                PresentUpgradeIfPending();
        }

        /// <summary>Put one line above the corner note that is showing (or show it alone).</summary>
        public void PrependNote(string line)
        {
            if (statusBox == null || string.IsNullOrEmpty(line)) return;
            statusBox.Push(MainGameOutpostHub.Relabel(line));
        }

        /// <summary>
        /// Status scrollbox bottom sits above the yellow hint bar; its top stays below the top banner and the
        /// camera teach bar. The complaint bubble stacks just above whatever height the box currently has.
        /// </summary>
        void SyncStatusBoxBounds()
        {
            if (statusBox == null || rootPanel == null) return;
            // t1484u: the DO THIS bar moved under the cards, so the Status pill sits just above the card tops and follows them.
            float bottom = MainGameUiLayout.LiveCardDockTopY + 8f + MainGameRadioChatterUI.ReservedHeight;
            float rootH = ((RectTransform)rootPanel.transform).rect.height;
            if (rootH < 1f) rootH = 1080f;
            // Banner (8 + BannerHeight) + gap + camera teach bar (52) + gap.
            float topLimit = rootH - (BannerHeight + 16f + 52f + 10f);
            statusBox.SetBounds(bottom, topLimit);
            // 2026-12-19 UI fix: the Mission Control comms panel (top-left, drawn above the HUD) covered the left part
            // of the status entries. While it is open, slide the status box to the right of it.
            bool commsOpen = MainGameFmvCommsUI.IsPanelVisible;
            statusBox.SetLeft(commsOpen ? MainGameFmvCommsUI.PanelRightX + 12f : 16f);
            if (complaintBubbleRt != null)
            {
                float y = bottom + statusBox.ShownHeight + 14f;
                float cx = commsOpen ? MainGameFmvCommsUI.PanelRightX + 12f + (LeftHudInset - 16f) : LeftHudInset;
                if (!Mathf.Approximately(complaintBubbleRt.anchoredPosition.y, y) || !Mathf.Approximately(complaintBubbleRt.anchoredPosition.x, cx))
                    complaintBubbleRt.anchoredPosition = new Vector2(cx, y);
            }
        }

        public void BeginDroneScanFromUi()
        {
            if (MainGamePrologueGlobe.Active) { MainGamePrologueGlobe.OpenForSurvey(MainGameController.Instance.Colony); return; }
            var mission = MainGameSurveyMission.Instance
                          ?? new GameObject("MainGameSurveyMission").AddComponent<MainGameSurveyMission>();
            mission.BeginFromCard(MainGameSurveyMission.DefaultTileBudget, MainGameSurveyMission.DefaultDays);
        }

        static string FormatTypedStocks(MainGameColony colony)
        {
            if (colony == null) return "";
            var sb = new StringBuilder();
            foreach (var id in MainGameResourceIdUtil.All)
            {
                int n = colony.GetStock(id);
                if (n <= 0 && !colony.KnowsResource(id)) continue;
                sb.Append("  ·  ");
                sb.Append(MainGameResourceIdUtil.ToTypeName(id).ToLowerInvariant());
                sb.Append(' ');
                sb.Append(n);
            }
            return sb.ToString();
        }

        static string PowerStatus(MainGameColony colony)
        {
            if (colony == null) return "—";
            // Brian t261u: the Starship battery is always shown beside the power state.
            return PowerSourceStatus(colony) + " · " + colony.ShipBatteryStatus();
        }

        static string PowerSourceStatus(MainGameColony colony)
        {
            int processors = 0;
            int powered = 0;
            foreach (var t in colony.Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Oxygen || t.Broken) continue;
                processors++;
                if (colony.IsPowered(t.Index)) powered++;
            }
            if (processors == 0)
                return colony.SolarDarkened ? "storm (camp dark)" : $"camp · {colony.Energy} energy";
            if (powered == 0)
                return colony.SolarDarkened ? "processor DARK: needs a Windmill or the Kilopower on its line" : (colony.CableWorkPendingFor(MainGameBuildingId.Oxygen) ? "processor: cord crew cabling" : "processor NO POWER");
            var ship = colony.ShipGrid();
            var g = colony.ShipGrid();
            foreach (var t in colony.Board.Tiles)
                if (t.Building == MainGameBuildingId.Oxygen && !t.Broken && colony.IsPowered(t.Index)) { g = colony.PowerGridAt(t.Index); break; }
            if (g == null) return "processor on";
            string src = g.GeneratorKw > 0 ? $"generators {g.GeneratorKw} kW" : "ship battery";
            return g.RunningKw < g.WantedKw
                ? $"processor on {src} · grid load {g.WantedKw} kW ({g.RunningKw} kW powered)"
                : $"processor on {src} · grid load {g.WantedKw} kW";
        }

        static void SuppressActsUi()
        {
            var weeks = Object.FindAnyObjectByType<Containers.WeeksLeftUI>(FindObjectsInactive.Include);
            if (weeks != null) weeks.gameObject.SetActive(false);
            var acts = Object.FindAnyObjectByType<Containers.ActiveObjectivesUI>(FindObjectsInactive.Include);
            if (acts != null) acts.gameObject.SetActive(false);
            var shop = Object.FindAnyObjectByType<BetweenActShopUI>(FindObjectsInactive.Include);
            if (shop != null) shop.gameObject.SetActive(false);

            // RuntimeUI also hides its chrome; this is a hard backup every frame.
        }

        static void ForceHideActsResourceChrome()
        {
            var runtime = Object.FindAnyObjectByType<RuntimeUI>(FindObjectsInactive.Include);
            if (runtime == null) return;
            Canvas canvas = runtime.GetComponentInParent<Canvas>();
            Transform root = canvas != null ? canvas.transform : runtime.transform;
            string[] panels =
            {
                "Top Resource Bar", "Supplies Bar", "Active Objectives Panel", "Weeks Left Panel",
                "Generation Summary UI Controller", "Foundry Starvation UI", "Expansion Proposal UI",
                "Center Container Debug Box", "Center Container"
            };
            foreach (string name in panels)
            {
                Transform t = root.Find(name) ?? FindChildNamed(root, name);
                if (t != null && t.gameObject.activeSelf)
                    t.gameObject.SetActive(false);
            }
        }

        static Transform FindChildNamed(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform hit = FindChildNamed(root.GetChild(i), name);
                if (hit != null) return hit;
            }
            return null;
        }

        void BuildUi()
        {
            var canvasGo = new GameObject("MainGameHUD_Canvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            rootPanel = new GameObject("Root");
            rootPanel.transform.SetParent(canvasGo.transform, false);
            var rootRt = rootPanel.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            // Top banner: stretch left-right, fixed height under the top edge.
            bannerChromeGo = new GameObject("Banner");
            bannerChromeGo.transform.SetParent(rootPanel.transform, false);
            var bannerGo = bannerChromeGo;
            var bannerImg = bannerGo.AddComponent<Image>();
            bannerImg.color = new Color(0.04f, 0.06f, 0.09f, 0.68f);
            bannerImg.raycastTarget = false;
            var banner = bannerGo.GetComponent<RectTransform>();
            banner.anchorMin = new Vector2(0f, 1f);
            banner.anchorMax = new Vector2(1f, 1f);
            banner.pivot = new Vector2(0.5f, 1f);
            banner.anchoredPosition = new Vector2(0f, -8f);
            banner.sizeDelta = new Vector2(-(BannerRightReserve + 12f), BannerHeight);

            objectiveText = MakeBannerRow(bannerGo.transform, "Objective", 19, 6f, 44f, true,
                TextOverflowModes.Truncate);
            objectiveText.gameObject.SetActive(false); // t559u: objective lives in the hint pill only
            comingUpText = MakeBannerRow(bannerGo.transform, "ComingUp", 14, 52f, 1f, false);
            comingUpText.gameObject.SetActive(false);
            airText = MakeBannerRow(bannerGo.transform, "Air", 16, 10f, 46f, true);
            airText.lineSpacing = 4f;
            airText.textWrappingMode = TextWrappingModes.NoWrap;
            airText.overflowMode = TextOverflowModes.Overflow;
            airText.enableAutoSizing = true;
            airText.fontSizeMax = 16f;
            airText.fontSizeMin = 11f;
            timeLabel = MakeBannerRow(bannerGo.transform, "TimeLabel", 14, 60f, 18f, false);
            timeLabel.color = new Color(0.72f, 0.82f, 0.95f, 1f);
            // HGW-413: compact Pause toggle pill beside the top-bar clock (Spacebar still works too).
            BuildTopClockPausePill(bannerGo.transform);

            const float speedTop = 112f;
            const float speedStep = 54f;
            var speedSize = new Vector2(50f, 26f); // PK item 37: II stop, hold 1x/10x/100x/1000x jog shuttle
            pauseButton = MakeCornerButton(bannerGo.transform, "II", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(LeftHudInset, -speedTop), speedSize,
                () => MainGameTimeLapse.Instance?.ManualPause());
            normalButton = MakeCornerButton(bannerGo.transform, "1x", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(LeftHudInset + speedStep, -speedTop), speedSize, () => { });
            fastButton = MakeCornerButton(bannerGo.transform, "10x", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(LeftHudInset + speedStep * 2f, -speedTop), speedSize, () => { });
            fasterButton = MakeCornerButton(bannerGo.transform, "100x", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(LeftHudInset + speedStep * 3f, -speedTop), speedSize, () => { });
            // The old 0.5x button is now 1000x (field name kept for layout/bot references).
            slowButton = MakeCornerButton(bannerGo.transform, "1000x", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(LeftHudInset + speedStep * 4f, -speedTop), speedSize, () => { });
            WireJogHold(normalButton, MainGameTimeLapse.Speed.Normal);
            WireJogHold(fastButton, MainGameTimeLapse.Speed.Fast);
            WireJogHold(fasterButton, MainGameTimeLapse.Speed.Faster);
            WireJogHold(slowButton, MainGameTimeLapse.Speed.Fastest);
            // Removed top time-jog row (Brian t403u, 2026-12-10): the bottom timeline is the one time control.
            // Buttons are hidden, not deleted, so layout/bot references stay valid. Keyboard Space / 1-4 jog is unchanged.
            foreach (var b in new[] { pauseButton, normalButton, fastButton, fasterButton, slowButton })
                if (b != null) b.gameObject.SetActive(false);

            // Week progress bar under the speed buttons.
            var barBgGo = new GameObject("WeekProgressBg");
            barBgGo.transform.SetParent(bannerGo.transform, false);
            var barBg = barBgGo.AddComponent<Image>();
            barBg.color = new Color(0.08f, 0.12f, 0.16f, 0.95f);
            barBg.raycastTarget = false;
            var barBgRt = barBg.rectTransform;
            barBgRt.anchorMin = new Vector2(0f, 1f);
            barBgRt.anchorMax = new Vector2(0f, 1f);
            barBgRt.pivot = new Vector2(0f, 1f);
            barBgRt.anchoredPosition = new Vector2(LeftHudInset, -82f);
            barBgRt.sizeDelta = new Vector2(320f, 4f);

            var barFillGo = new GameObject("WeekProgressFill");
            barFillGo.transform.SetParent(barBgGo.transform, false);
            weekProgressFill = barFillGo.AddComponent<Image>();
            weekProgressFill.color = new Color(0.35f, 0.85f, 0.55f, 1f);
            weekProgressFill.raycastTarget = false;
            var fillRt = weekProgressFill.rectTransform;
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = new Vector2(0f, 1f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            fillRt.pivot = new Vector2(0f, 0.5f);

            // Full-width NLE-style timeline at the absolute bottom (cards sit above it).
            timelineUi = MainGameTimelineUI.Build(rootPanel.transform);

            statsChromeGo = new GameObject("ColonyStats");
            statsChromeGo.transform.SetParent(rootPanel.transform, false);
            var statsGo = statsChromeGo;
            var statsImg = statsGo.AddComponent<Image>();
            statsImg.color = new Color(0.04f, 0.06f, 0.09f, 0.72f);
            statsImg.raycastTarget = false;
            var statsRt = statsGo.GetComponent<RectTransform>();
            statsRt.anchorMin = new Vector2(1f, 0f);
            statsRt.anchorMax = new Vector2(1f, 1f);
            statsRt.pivot = new Vector2(1f, 1f);
            statsRt.offsetMin = new Vector2(-(StatsPanelWidth + 12f), MainGameUiLayout.StatsPanelBottomInset);
            statsRt.offsetMax = new Vector2(-12f, -(BannerHeight + 12f));

            statsPanelToggleButton = MakeCornerButton(statsGo.transform, "Details", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(4f, -4f), new Vector2(148f, 32f), ToggleStatsDetail, new Vector2(0f, 1f));
            statsPanelToggleLabel = statsPanelToggleButton.GetComponentInChildren<TextMeshProUGUI>();
            if (statsPanelToggleLabel != null)
                statsPanelToggleLabel.fontSize = 16f;

            endWeekButton = MakeCornerButton(statsGo.transform, "End Week", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-10f, -40f), new Vector2(176f, 46f),
                () => MainGameController.Instance?.EndWeek());
            // End Shift button removed (Brian t654u): kept hidden so layout and bot references stay valid.
            endWeekButton.gameObject.SetActive(false);
            var endWeekLabel = endWeekButton.GetComponentInChildren<TextMeshProUGUI>();
            if (endWeekLabel != null)
                endWeekLabel.fontSize = 22f;

            var scrollGo = new GameObject("StatsScroll");
            statsScrollGo = scrollGo;
            scrollGo.transform.SetParent(statsGo.transform, false);
            statsScroll = scrollGo.AddComponent<ScrollRect>();
            statsScroll.horizontal = false;
            statsScroll.vertical = true;
            statsScroll.movementType = ScrollRect.MovementType.Clamped;
            statsScroll.scrollSensitivity = 60f;
            var scrollRt = scrollGo.GetComponent<RectTransform>();
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(8f, 8f);
            scrollRt.offsetMax = new Vector2(-8f, -(StatsHeaderHeight + 4f));

            var viewportGo = new GameObject("Viewport");
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewportRt = viewportGo.AddComponent<RectTransform>();
            viewportRt.anchorMin = Vector2.zero;
            viewportRt.anchorMax = Vector2.one;
            viewportRt.offsetMin = viewportRt.offsetMax = Vector2.zero;
            viewportGo.AddComponent<RectMask2D>();
            // Invisible hit area: without a raycast target the wheel never reached the ScrollRect and zoomed the
            // camera instead (Brian t660u). Now the wheel scrolls the status text while the pointer is over it.
            var viewportHit = viewportGo.AddComponent<Image>();
            viewportHit.color = new Color(0f, 0f, 0f, 0f);
            viewportHit.raycastTarget = true;
            statsScroll.viewport = viewportRt;

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(viewportGo.transform, false);
            statsContent = contentGo.AddComponent<RectTransform>();
            statsContent.anchorMin = new Vector2(0f, 1f);
            statsContent.anchorMax = new Vector2(1f, 1f);
            statsContent.pivot = new Vector2(0.5f, 1f);
            statsContent.anchoredPosition = Vector2.zero;
            statsContent.sizeDelta = new Vector2(0f, 280f);
            statsScroll.content = statsContent;

            var scrollBar = CreateStatsScrollbar(scrollGo.transform);
            statsScroll.verticalScrollbar = scrollBar;
            statsScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;

            var statsLabelGo = new GameObject("Stats");
            statsLabelGo.transform.SetParent(contentGo.transform, false);
            statsText = statsLabelGo.AddComponent<TextMeshProUGUI>();
            statsText.fontSize = 20;
            statsText.lineSpacing = 6f;
            statsText.alignment = TextAlignmentOptions.TopLeft;
            statsText.color = Color.white;
            statsText.textWrappingMode = TextWrappingModes.Normal;
            statsText.raycastTarget = false;
            var statsTextRt = statsText.rectTransform;
            statsTextRt.anchorMin = new Vector2(0f, 1f);
            statsTextRt.anchorMax = new Vector2(1f, 1f);
            statsTextRt.pivot = new Vector2(0f, 1f);
            statsTextRt.anchoredPosition = Vector2.zero;
            statsTextRt.sizeDelta = new Vector2(-8f, 280f);
            // Legacy button kept hidden — Survey Team is played from the hand card.
            scanButton = MakeButton(bannerGo.transform, "Survey Team", new Vector2(1f, 1f), new Vector2(-100f, -96f),
                BeginDroneScanFromUi);
            scanButton.gameObject.SetActive(false);

            // Hint above the card dock. Dark bar + bold yellow + black outline so it stays readable.
            hintBarGo = new GameObject("HintBar");
            hintBarGo.transform.SetParent(rootPanel.transform, false);
            var hintBarBg = hintBarGo.AddComponent<Image>();
            hintBarBg.color = new Color(0.02f, 0.04f, 0.08f, 0.88f);
            hintBarBg.raycastTarget = false;
            var hintBarRt = hintBarGo.GetComponent<RectTransform>();
            hintBarRt.anchorMin = new Vector2(0f, 0f);
            hintBarRt.anchorMax = new Vector2(1f, 0f);
            hintBarRt.pivot = new Vector2(0.5f, 0f);
            // t1484u: DO THIS line moved under the hand cards, just above the timeline.
            hintBarRt.offsetMin = new Vector2(LeftHudInset - 10f, MainGameUiLayout.ObjectiveStripBottomY);
            hintBarRt.offsetMax = new Vector2(-16f, MainGameUiLayout.ObjectiveStripBottomY + MainGameUiLayout.ObjectiveUnderCardsHeight);

            hintText = MakeLabel(hintBarGo.transform, "Hint", 17, TextAlignmentOptions.MidlineLeft,
                new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            hintText.color = new Color(1f, 0.96f, 0.45f, 1f);
            hintText.fontStyle = FontStyles.Bold;
            hintText.overflowMode = TextOverflowModes.Ellipsis;
            hintText.textWrappingMode = TextWrappingModes.Normal;
            hintText.enableAutoSizing = false;
            hintText.outlineWidth = 0.25f;
            hintText.outlineColor = new Color(0f, 0f, 0f, 1f);
            var hintRt = hintText.rectTransform;
            hintRt.pivot = new Vector2(0.5f, 0f);
            hintRt.anchorMin = new Vector2(0f, 0f);
            hintRt.anchorMax = new Vector2(1f, 1f);
            hintRt.offsetMin = new Vector2(12f, 4f);
            hintRt.offsetMax = new Vector2(-12f, -4f);

            // Slice 3: compact global DO THIS jump button on the right end of the DO THIS bar (shown in 4X / Terraform phase).
            doThisJumpGo = new GameObject("DoThisJumpButton", typeof(RectTransform), typeof(Image), typeof(Button));
            doThisJumpGo.transform.SetParent(hintBarGo.transform, false);
            var jrt = (RectTransform)doThisJumpGo.transform;
            jrt.anchorMin = new Vector2(1f, 0.5f); jrt.anchorMax = new Vector2(1f, 0.5f); jrt.pivot = new Vector2(1f, 0.5f);
            jrt.sizeDelta = new Vector2(210f, 32f);
            jrt.anchoredPosition = new Vector2(-8f, 0f);
            doThisJumpBg = doThisJumpGo.GetComponent<Image>();
            doThisJumpBg.color = new Color(1f, 0.72f, 0.25f, 1f);
            doThisJumpGo.GetComponent<Button>().onClick.AddListener(OnGlobalDoThisJumpClicked);
            doThisJumpLabel = MakeLabel(doThisJumpGo.transform, "Label", 14, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            doThisJumpLabel.text = "DO THIS >";
            doThisJumpLabel.color = new Color(0.059f, 0.102f, 0.180f, 1f);
            doThisJumpLabel.fontStyle = FontStyles.Bold;
            doThisJumpLabel.enableAutoSizing = true; doThisJumpLabel.fontSizeMin = 10f; doThisJumpLabel.fontSizeMax = 14f;
            doThisJumpGo.SetActive(false);
            // HGW-407 pass 3: wrap and shrink to fit, and never draw past the bar.
            hintText.maxVisibleLines = 3;
            hintText.enableAutoSizing = true;
            hintText.fontSizeMax = 17f;
            hintText.fontSizeMin = 10f;
            hintText.lineSpacing = -12f;
            hintText.overflowMode = TextOverflowModes.Ellipsis;
            hintText.textWrappingMode = TextWrappingModes.Normal;
            hintBarGo.AddComponent<RectMask2D>();

            // First-run camera teaching bar (middle-mouse pan, right-mouse look); Brian t406u, 2026-12-10.
            var camTeachGo = new GameObject("CameraTeach", typeof(RectTransform));
            camTeachGo.transform.SetParent(rootPanel.transform, false);
            camTeachGo.AddComponent<MainGameCameraTeach>().Build();

            // Status feed: dismissible scrollbox on the left, fully ABOVE the yellow hint bar (bar spans AboveCardDockY..+100).
            statusBox = MainGameStatusScrollbox.Build(rootPanel.transform, 16f,
                MainGameUiLayout.LiveCardDockTopY + 8f + MainGameRadioChatterUI.ReservedHeight);
            // Brian t1560u: STATUS box buried in the Details drawer (bottom part), off the main HUD.
            if (statsScrollGo != null)
            {
                statusBox.DockInto(statsChromeGo.transform, 6f, 230f); // bottom of the Details drawer, below the shortened stats scroll
                var statsScrollRt = statsScrollGo.GetComponent<RectTransform>();
                statsScrollRt.offsetMin = new Vector2(statsScrollRt.offsetMin.x, 6f + 230f + 8f);
                ApplyStatsDetailLayout(); // sync STATUS visibility with the drawer from the start
            }

            BuildComplaintBubble(rootPanel.transform);

            var briefingGo = new GameObject("Briefing");
            briefingGo.transform.SetParent(rootPanel.transform, false);
            briefing = briefingGo.AddComponent<MainGameBriefingPanel>();
            var upgradeGo = new GameObject("UpgradePanel");
            upgradeGo.transform.SetParent(rootPanel.transform, false);
            upgradePanel = upgradeGo.AddComponent<MainGameUpgradePanel>();
            upgradePanel.EnsureBuilt();
            briefing.Build(rootPanel.transform);

            var researchPickerGo = new GameObject("ResearchPicker");
            researchPickerGo.transform.SetParent(rootPanel.transform, false);
            researchPicker = researchPickerGo.AddComponent<MainGameResearchPickerUI>();
            researchPicker.Build(rootPanel.transform);

            // FPS: own pill above the card strip — never under stats scroll / End Week.
            fpsChromeGo = new GameObject("FpsHud");
            fpsChromeGo.transform.SetParent(rootPanel.transform, false);
            var fpsGo = fpsChromeGo;
            var fpsBg = fpsGo.AddComponent<Image>();
            fpsBg.color = new Color(0.02f, 0.05f, 0.08f, 0.88f);
            fpsBg.raycastTarget = false;
            var fpsRt = fpsGo.GetComponent<RectTransform>();
            // Above the card dock (286px cards + ~48px bottom margin), not on the leftmost card.
            // t559u: debug readout, hidden by default (F3), parked beside the Hide UI chip when shown.
            fpsRt.anchorMin = new Vector2(1f, 0f);
            fpsRt.anchorMax = new Vector2(1f, 0f);
            fpsRt.pivot = new Vector2(1f, 0f);
            fpsRt.anchoredPosition = new Vector2(-124f, MainGameUiLayout.TimelineStripHeight + 8f);
            fpsRt.sizeDelta = new Vector2(132f, 26f);
            fpsText = MakePinnedLabel(fpsGo.transform, "FpsLabel", 16, TextAlignmentOptions.Center,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120f, 24f));
            fpsText.fontStyle = FontStyles.Bold;

            BuildChromeChip(rootPanel.transform);
            chromeRetracted = false;
            statsDetailExpanded = false; // t559u: Details drawer collapsed by default
            ApplyStatsDetailLayout();
            fpsGo.SetActive(ShowFps);
            ApplyChromeRetracted();

            RefreshTimeControls();
            GameDevTV.RTS.MainGame.MainGameRadioChatterUI.Ensure(rootPanel.transform);
            // Decision windows (Medical Alert, Breakdown, ...) must exist in live play: EnsureResearchPicker() returns
            // early once BuildUi created the picker, so attach the decision-window UI here whenever the HUD builds.
            MainGameDecisionWindowUI.EnsureAttached();
        }

        static TextMeshProUGUI MakeBannerRow(
            Transform parent, string name, float fontSize, float topInset, float height, bool bold,
            TextOverflowModes overflow = TextOverflowModes.Ellipsis)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = fontSize;
            tmp.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.color = Color.white;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = overflow;
            tmp.raycastTarget = false;
            var rt = tmp.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = new Vector2(LeftHudInset, -(topInset + height));
            rt.offsetMax = new Vector2(-BannerRightReserve, -topInset);
            return tmp;
        }

        static TextMeshProUGUI MakePinnedLabel(
            Transform parent, string name, float fontSize, TextAlignmentOptions align,
            Vector2 anchor, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.color = Color.white;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            var rt = tmp.rectTransform;
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = align switch
            {
                TextAlignmentOptions.TopRight => new Vector2(1f, 1f),
                TextAlignmentOptions.Center => new Vector2(0.5f, 0.5f),
                _ => new Vector2(0f, 1f)
            };
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return tmp;
        }

        static TextMeshProUGUI MakeLabel(
            Transform parent, string name, float fontSize, TextAlignmentOptions align,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.color = Color.white;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            var rt = tmp.rectTransform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, anchorMin.y > 0.5f ? 1f : 0f);
            if (anchorMin == anchorMax)
            {
                rt.pivot = align == TextAlignmentOptions.Center
                    ? new Vector2(0.5f, anchorMin.y)
                    : new Vector2(anchorMin.x, anchorMin.y > 0.5f ? 1f : 0f);
                rt.anchoredPosition = anchoredPos;
                rt.sizeDelta = sizeDelta;
            }
            else
            {
                rt.anchoredPosition = anchoredPos;
                rt.sizeDelta = sizeDelta;
            }
            return tmp;
        }

        static Button MakeButton(Transform parent, string label, Vector2 anchor, Vector2 anchoredPos, UnityEngine.Events.UnityAction onClick)
        {
            return MakeSizedButton(parent, label, anchor, anchoredPos, new Vector2(170f, 42f), onClick);
        }

        static Scrollbar CreateStatsScrollbar(Transform parent)
        {
            var go = new GameObject("StatsScrollbar");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-2f, 0f);
            rt.sizeDelta = new Vector2(12f, 0f);
            var bg = go.AddComponent<Image>();
            bg.color = new Color(1f, 1f, 1f, 0.18f);
            var sb = go.AddComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(go.transform, false);
            var handleImg = handleGo.AddComponent<Image>();
            handleImg.color = new Color(0.4f, 0.65f, 0.85f, 0.95f);
            var handleRt = handleGo.GetComponent<RectTransform>();
            handleRt.anchorMin = Vector2.zero;
            handleRt.anchorMax = Vector2.one;
            handleRt.offsetMin = new Vector2(2f, 2f);
            handleRt.offsetMax = new Vector2(-2f, -2f);
            sb.handleRect = handleRt;
            sb.targetGraphic = handleImg;
            return sb;
        }

        static Button MakeCornerButton(
            Transform parent, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos,
            Vector2 size, UnityEngine.Events.UnityAction onClick, Vector2? pivot = null)
        {
            var p = pivot ?? (anchorMin == anchorMax && anchorMin.x >= 0.5f ? new Vector2(1f, 1f) : new Vector2(0f, 1f));
            return MakeSizedButton(parent, label, anchorMin, anchorMax, anchoredPos, size, onClick, p);
        }

        static Button MakeSizedButton(
            Transform parent, string label, Vector2 anchor, Vector2 anchoredPos, Vector2 size,
            UnityEngine.Events.UnityAction onClick)
        {
            return MakeSizedButton(parent, label, anchor, anchor, anchoredPos, size, onClick,
                new Vector2(0.5f, 0.5f));
        }

        static Button MakeSizedButton(
            Transform parent, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size,
            UnityEngine.Events.UnityAction onClick, Vector2 pivot)
        {
            var go = new GameObject(label.Replace(" ", "") + "Button");
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.12f, 0.42f, 0.62f, 0.98f);
            var btn = go.AddComponent<Button>();
            btn.onClick.AddListener(onClick);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var textGo = new GameObject("Label");
            textGo.transform.SetParent(go.transform, false);
            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = Mathf.Clamp(size.y * 0.46f, 15f, 24f);
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            var trt = tmp.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            return btn;
        }

        public bool TryGetBriefingContinueScreenPoint(out Vector2 screenBottomLeft)
        {
            screenBottomLeft = default;
            if (briefing == null || !briefing.IsBlocking) return false;
            return briefing.TryGetContinueScreenPoint(out screenBottomLeft);
        }

        /// <summary>Save load (PK item 16): a loaded colony skips briefings it has already seen.</summary>
        public void DismissBriefingForLoad()
        {
            briefing?.Dismiss();
        }

        /// <summary>Before a scene reload (PK item 16, phase 3): the Upgrade screen lives on a canvas that outlives the scene, so close it.</summary>
        public static bool UpgradeScreenOpen =>
            Instance != null && Instance.upgradePanel != null && Instance.upgradePanel.IsOpen;

        public void HideUpgradeForReload() => upgradePanel?.Hide();

        /// <summary>Contract game over overlay replaces the weekly crisis card.</summary>
        public void HideBriefingForGameOver()
        {
            briefing?.ForceHideForGameOver();
            upgradePanel?.Hide();
        }

        /// <summary>Open the upgrade screen if a juncture is waiting and no briefing is in the way.</summary>
        public void PresentUpgradeIfPending()
        {
            var colony = MainGameController.Instance?.Colony;
            if (colony == null || !colony.HasPendingUpgradeJuncture) return;
            if (briefing != null && briefing.IsBlocking) return;
            if (MainGamePlanetMapUI.IsShowing) return; // shown when the planet map closes
            upgradePanel?.Present(colony);
        }

#if UNITY_EDITOR
        public void PlaytestDismissBriefing() => briefing?.DismissAndRunNextShift();

        public void PlaytestRebuildHud()
        {
            builtHudLayoutVersion = 0;
            ClearBuiltUi();
            BuildUi();
            builtHudLayoutVersion = HudLayoutVersion;
            chromeRetracted = false;
            statsDetailExpanded = false;
            ApplyStatsDetailLayout();
            ApplyChromeRetracted();
            var colony = MainGameController.Instance?.Colony;
            if (colony != null)
                Refresh(colony, force: true);
        }
#endif

        public bool TryGetEndWeekScreenPoint(out Vector2 screenBottomLeft) =>
            UiPlaythroughUtil.TryScreenCenter(endWeekButton, out screenBottomLeft);

        public bool TryGetSpeedButtonScreenPoint(string label, out Vector2 screenBottomLeft)
        {
            screenBottomLeft = default;
            Button btn = label switch
            {
                "1x" => normalButton,
                "10x" or "2x" => fastButton,
                "100x" or "4x" => fasterButton,
                "1000x" or "0.5x" => slowButton,
                "Pause" or "||" => pauseButton,
                _ => null
            };
            return UiPlaythroughUtil.TryScreenCenter(btn, out screenBottomLeft);
        }
    }
}
