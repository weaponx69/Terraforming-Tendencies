using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.UI.Containers;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// HGW-388 (Brian 2026-12-28): visual guided walkthrough. Pulses a gold/cyan outline around the ONE thing to click
    /// next (hand card, hand scroll arrow, Research node, Planet Map button / rover / sector / Found).
    /// v2 (Brian 2026-12-28 6:23 AM: "Use pulsing, screen switching, and callouts to help players play the game too."):
    /// stronger rhythmic outer pulse + glow halo, a compact clickable dark-navy/gold callout pill with a 2-5 word cue,
    /// click-to-switch (Research panel, Planet Map, hand scroll, camera to the recommended zoned pad, other sick camp),
    /// and a pulsing recommended zoned pad + "Click a lit pad" callout while a guided building card is armed.
    /// Presentation only: never changes gameplay, balance, sickness or satisfaction, and never moves the camera unasked.
    /// </summary>
    public sealed class MainGameGuideSpotlight : MonoBehaviour
    {
        enum Kind { None, HandCard, ResearchCard, ResearchNode, PlanetMapButton, MapBuildRover, MapSector, MapFound, ZonedPad, RemoteSickCamp, RemoteSiteAgeProblem, TimeBar, SurveyMark, SurveyConfirm, WorldBuilding, ShipInteriorAction, AdvanceGlobe, GeoscapeAction, PrologueGlobe }

        struct Target
        {
            public Kind Kind;
            public string CardKey;
            public MainGameResearchId Node;
            public int Sector;
            public MainGameBuildingId Building;
            public string CustomCue;
        }

        static MainGameGuideSpotlight instance;
        Canvas canvas;
        RectTransform frame;
        readonly Image[] edges = new Image[4];
        readonly Image[] glow = new Image[4];
        readonly Image[] halo = new Image[4];
        readonly Image[] outerPulse = new Image[4];
        RectTransform current;
        Target shown;
        bool worldTarget;
        Vector2 worldTargetScreen;
        string cue = "";
        string shownKey = "";
        string mutedKey = "";

        RectTransform callout;
        Image calloutBg, calloutBorder, pointer, pointerInner;
        TextMeshProUGUI calloutText;
        Button calloutButton;
        RectTransform mute;
        TextMeshProUGUI muteText;

        // HGW-404: the Objective Box "Build [Card]" / "Return to Camp" button spotlights that hand card for a few seconds.
        static string forcedHandCard;
        static float forcedHandCardUntil;
        public static void SpotlightHandCard(string key, float seconds = 8f)
        {
            forcedHandCard = key;
            forcedHandCardUntil = Time.unscaledTime + Mathf.Max(0.5f, seconds);
        }

        /// <summary>Debug/verification: what the spotlight is pointing at right now.</summary>
        public static string CurrentTargetLabel { get; private set; } = "";
        /// <summary>Debug/verification: callout cue currently shown ("" when hidden).</summary>
        public static string CurrentCalloutCue { get; private set; } = "";

        /// <summary>HGW-407 pass 2: screen rect of the visible callout (with its x), so world labels keep clear of it.</summary>
        public static bool TryGetCalloutScreenRect(out Rect r)
        {
            r = default;
            if (instance == null || instance.callout == null || !instance.callout.gameObject.activeInHierarchy) return false;
            Vector2 c = instance.callout.anchoredPosition, s = instance.callout.sizeDelta;
            r = new Rect(c.x - s.x * 0.5f - 6f, c.y - s.y * 0.5f - 10f, s.x + 38f, s.y + 16f);
            return true;
        }

        /// <summary>HGW-407 pass 3: the highlighted pad / guide frame, so world labels keep off it.</summary>
        public static bool TryGetFrameScreenRect(out Rect r)
        {
            r = default;
            if (instance == null || instance.frame == null || !instance.frame.gameObject.activeInHierarchy) return false;
            const float m = 22f;
            Vector2 bl = instance.frameBl, tr = instance.frameTr;
            r = Rect.MinMaxRect(bl.x - m, bl.y - m, tr.x + m, tr.y + m);
            return r.width > 0f && r.height > 0f;
        }

        static readonly Color Gold = new(1f, 0.80f, 0.20f, 1f);
        static readonly Color Cyan = new(0.25f, 0.95f, 1f, 1f);
        static readonly Color Navy = new(0.035f, 0.07f, 0.16f, 0.96f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("MainGameGuideSpotlight");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameGuideSpotlight>();
        }

        void Awake()
        {
            instance = this;
            var cgo = new GameObject("GuideSpotlightCanvas", typeof(RectTransform), typeof(Canvas));
            cgo.transform.SetParent(transform, false);
            canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 6100; // above the Research panel (5000) and Planet Map (1350)
            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            cgo.AddComponent<GraphicRaycaster>();

            var fgo = new GameObject("GuideSpotlightFrame", typeof(RectTransform));
            fgo.transform.SetParent(cgo.transform, false);
            frame = (RectTransform)fgo.transform;
            frame.anchorMin = frame.anchorMax = Vector2.zero;
            frame.pivot = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < 4; i++)
            {
                outerPulse[i] = MakeEdge(frame, "OuterPulse" + i);
                halo[i] = MakeEdge(frame, "Halo" + i);
                glow[i] = MakeEdge(frame, "Glow" + i);
                edges[i] = MakeEdge(frame, "Edge" + i);
            }
            frame.gameObject.SetActive(false);
            BuildCallout(cgo.transform);
        }

        static Image MakeEdge(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            return img;
        }

        static TextMeshProUGUI MakeText(Transform parent, string name, float size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;
            t.fontSize = size;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            var rt = t.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            return t;
        }

        void BuildCallout(Transform parent)
        {
            // Pointer diamond sits behind the pill; half of it shows as a small triangle toward the target.
            var pgo = new GameObject("GuideCalloutPointer", typeof(RectTransform), typeof(Image));
            pgo.transform.SetParent(parent, false);
            pointer = pgo.GetComponent<Image>();
            pointer.color = Gold;
            pointer.raycastTarget = false;
            var prt = pointer.rectTransform;
            prt.anchorMin = prt.anchorMax = Vector2.zero;
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(16f, 16f);
            prt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var pigo = new GameObject("Inner", typeof(RectTransform), typeof(Image));
            pigo.transform.SetParent(pgo.transform, false);
            pointerInner = pigo.GetComponent<Image>();
            pointerInner.color = Navy;
            pointerInner.raycastTarget = false;
            var pirt = pointerInner.rectTransform;
            pirt.anchorMin = pirt.anchorMax = new Vector2(0.5f, 0.5f);
            pirt.sizeDelta = new Vector2(12f, 12f);

            var cgo = new GameObject("GuideCallout", typeof(RectTransform), typeof(Image), typeof(Button));
            cgo.transform.SetParent(parent, false);
            callout = (RectTransform)cgo.transform;
            callout.anchorMin = callout.anchorMax = Vector2.zero;
            callout.pivot = new Vector2(0.5f, 0.5f);
            calloutBorder = cgo.GetComponent<Image>();
            calloutBorder.color = Gold;
            calloutButton = cgo.GetComponent<Button>();
            calloutButton.targetGraphic = calloutBorder;
            calloutButton.onClick.AddListener(OnCalloutClicked);

            var bgo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            bgo.transform.SetParent(cgo.transform, false);
            calloutBg = bgo.GetComponent<Image>();
            calloutBg.color = Navy;
            calloutBg.raycastTarget = false;
            var brt = calloutBg.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(2.5f, 2.5f); brt.offsetMax = new Vector2(-2.5f, -2.5f);

            calloutText = MakeText(cgo.transform, "Cue", 19f);
            calloutText.color = new Color(1f, 0.93f, 0.70f, 1f);

            var mgo = new GameObject("GuideCalloutMute", typeof(RectTransform), typeof(Image), typeof(Button));
            mgo.transform.SetParent(parent, false);
            mute = (RectTransform)mgo.transform;
            mute.anchorMin = mute.anchorMax = Vector2.zero;
            mute.pivot = new Vector2(0.5f, 0.5f);
            mute.sizeDelta = new Vector2(22f, 22f);
            var mimg = mgo.GetComponent<Image>();
            mimg.color = new Color(0.035f, 0.07f, 0.16f, 0.92f);
            var mb = mgo.GetComponent<Button>();
            mb.targetGraphic = mimg;
            mb.onClick.AddListener(() => mutedKey = shownKey);
            muteText = MakeText(mgo.transform, "X", 15f);
            muteText.text = "x";
            muteText.color = new Color(1f, 0.80f, 0.20f, 0.9f);

            SetCalloutVisible(false);
        }

        void SetCalloutVisible(bool on)
        {
            if (callout.gameObject.activeSelf != on) callout.gameObject.SetActive(on);
            if (pointer.gameObject.activeSelf != on) pointer.gameObject.SetActive(on);
            if (mute.gameObject.activeSelf != on) mute.gameObject.SetActive(on);
            if (!on) CurrentCalloutCue = "";
        }

        void LateUpdate()
        {
            current = null;
            worldTarget = false;
            cue = "";
            MainGameZonedPlacementPads.GuidePulseRecommended = false;
            var colony = MainGameController.IsActive ? MainGameController.Instance?.Colony : null;
            bool inPrologue = colony != null && !colony.TerraformChapterActive && colony.MainGameStep < MainGameData.MainGameSteps;
            bool inTerraform = colony != null && colony.TerraformChapterActive;
            if (colony != null && (inPrologue || inTerraform) && !colony.ContractCancelled
                && !MainGameSpectate.IsActive && !PauseMenuUI.IsOpen && !MainMenuUI.IsOpen && !MainGameMilestoneCutsceneUI.IsOpen
                && !MainGameHUD.UpgradeScreenOpen
                && !(MainGameHUD.Instance != null && MainGameHUD.Instance.BriefingBlocksClicks && !MainGamePlanetMapUI.IsShowing)
                && !MainGameDecisionWindowUI.IsOpen
                && !ShipHudDeclutter.Active
                && !MainGameShipView3D.IsOpen
                && !GameOverUI.AnyVisible
                && !MainGameCrewDeployUI.IsOpen) // HGW-425: no guide callouts or highlights over the Crew Select / QRF modal
            {
                colony.TickPrologueOnboardingComms(MainGamePlanetMapUI.IsShowing);
                var t = inPrologue ? (MainGamePrologueGlobe.Active ? ChoosePrologueGlobe(colony) : ChoosePrologue(colony)) : Choose(colony);
                if (!inPrologue && !string.IsNullOrEmpty(forcedHandCard) && Time.unscaledTime < forcedHandCardUntil
                    && !MainGamePlanetMapUI.IsShowing && !PlayerInput.PlacementGhostActive)
                    t = Card(forcedHandCard, forcedHandCard == "Outbreak Protocol" ? "Play Outbreak Protocol" : "Build " + forcedHandCard);
                shown = t;
                if (t.Kind == Kind.ZonedPad || t.Kind == Kind.RemoteSickCamp || t.Kind == Kind.RemoteSiteAgeProblem
                    || t.Kind == Kind.SurveyMark || t.Kind == Kind.SurveyConfirm || t.Kind == Kind.WorldBuilding)
                {
                    ResolveWorldOrRemote(colony, t);
                }
                else
                {
                    current = Resolve(colony, t);
                    cue = CueFor(t, CurrentTargetLabel);
                }
            }
            else
            {
                shown = default;
            }
            shownKey = shown.Kind + "|" + shown.CardKey + "|" + shown.Node + "|" + shown.Sector + "|" + shown.Building + "|" + shown.CustomCue;
            bool muted = mutedKey == shownKey && mutedKey != "";
            if (mutedKey != "" && mutedKey != shownKey) mutedKey = "";

            if ((current == null && !worldTarget) || muted)
            {
                if (frame.gameObject.activeSelf) frame.gameObject.SetActive(false);
                SetCalloutVisible(false);
                if (current == null && !worldTarget) CurrentTargetLabel = "";
                return;
            }
            if (worldTarget) DrawWorldMarker(worldTargetScreen);
            else Draw(current);
            if (!frame.gameObject.activeSelf) { SetCalloutVisible(false); return; }
            DrawCallout();
        }

        // ── What to point at ─────────────────────────────────────────────────────
        static bool HasSite(MainGameColony c, MainGameBuildingId id)
        {
            foreach (var s in c.Board.Sites) if (s.Id == id) return true;
            return false;
        }

        static bool BuiltOrQueued(MainGameColony c, MainGameBuildingId id) => c.IsBuiltOrBuilding(id);

        static Target Card(string key, string customCue = null) => new Target { Kind = Kind.HandCard, CardKey = key, CustomCue = customCue };
        static Target Wait(string customCue) =>
            MainGamePrologueGlobe.Active ? new Target { Kind = Kind.TimeBar, CustomCue = customCue }
            : IsTimePaused() ? TimeBar(customCue) : default;

        static Target Globe(int what, string cue) => new Target { Kind = Kind.PrologueGlobe, Sector = what, CustomCue = cue };
        const int GOpen = 0, GPin = 1, GAction = 2, GClose = 3, GEvent = 4, GResume = 5, GRun = 6, GRegion = 7, GObjective = 8, GProject = 9;

        /// <summary>HGW-408: one Prologue control at a time across camp and Globe.</summary>
        static Target ChoosePrologueGlobe(MainGameColony c)
        {
            var t = ChoosePrologueWithPower(c);
            bool map = MainGamePlanetMapUI.IsShowing;
            var ui = MainGamePlanetMapUI.Instance;
            var survey = MainGamePrologueGlobe.Current(c);
            bool searching = MainGamePrologueGlobe.Scanning(c);
            bool surveyCard = t.Kind == Kind.HandCard && t.CardKey == "Survey Team";
            bool wait = t.Kind == Kind.TimeBar;
            if (c.ScramAwaitingRestart() >= 0 && t.Kind != Kind.ZonedPad && t.Kind != Kind.None
                && !(map && ui.IsGeoscapeScanning) && MainGameObjectiveBoxUI.GuideActionRect != null)
                return Globe(GObjective, "Restart Reactor");
            if (map)
            {
                if (ui.IsGeoscapeScanning) return default;
                bool campJob = t.Kind == Kind.HandCard && !surveyCard || t.Kind == Kind.WorldBuilding;
                if (ui.EventBannerVisible)
                {
                    if (ui.EventKind == MainGameGeoscapeEventKind.ResearchComplete) return Globe(GEvent, "Pick Next Research");
                    // HGW-407 pass 4: a finished scan only sends the player to camp when the next step is there.
                    if (campJob || (ui.EventKind == MainGameGeoscapeEventKind.ScanComplete && !surveyCard && !wait)) return Globe(GEvent, "Return to Camp");
                    if (surveyCard && !searching) return Globe(GResume, "Find the next ?");
                    return Globe(GResume, "Keep advancing time");
                }
                if (campJob) return Globe(GClose, "Return to Camp (M)");
                if (searching && !wait) return Globe(GClose, "Return to Camp (M)");
                if (survey != MainGamePrologueGlobe.Survey.None && !searching)
                {
                    if (!ui.RegionViewOpen) return Globe(GRegion, "Zoom Landing Basin");
                    return ui.PrologueSurveySelected ? Globe(GAction, "Press SCAN") : Globe(GPin, "Click a ?");
                }
                if (searching) return Globe(GAction, "Continue Scan");
                if (wait || MainGamePrologueGlobe.WorkPending(c)) return Globe(GAction, "Advance Time");
                return Globe(GClose, "Return to Camp (M)");
            }
            if (surveyCard)
                return Globe(GOpen, "Open Globe (M)");
            if (wait)
            {
                if (MainGamePrologueGlobe.ShortWait(c)) return IsTimePaused() ? Globe(GRun, "Resume Time") : default;
                return Globe(GOpen, "Open Globe (M)");
            }
            return t;
        }

        /// <summary>HGW-408: what the Prologue guide wants next, for the Objective Box.</summary>
        public static void PrologueNext(MainGameColony c, out string card, out bool globe, out bool survey, out bool waiting)
        {
            var t = ChoosePrologueWithPower(c);
            card = t.Kind == Kind.HandCard && t.CardKey != "Survey Team" ? t.CardKey : null;
            survey = t.Kind == Kind.HandCard && t.CardKey == "Survey Team";
            waiting = t.Kind == Kind.TimeBar && !MainGamePrologueGlobe.ShortWait(c);
            globe = survey || waiting;
        }

        /// <summary>HGW-407 pass 6: true when the Prologue guide only wants more time to pass.</summary>
        public static bool PrologueOnlyWaiting(MainGameColony c)
        {
            var t = ChoosePrologueWithPower(c);
            return t.Kind == Kind.TimeBar;
        }

        /// <summary>HGW-407 pass 5: the Objective Box button uses the guide's words for the next card.</summary>
        public static string PrologueCardCue(MainGameColony c, string card)
        {
            var t = ChoosePrologueWithPower(c);
            if (t.Kind == Kind.HandCard && t.CardKey == card && !string.IsNullOrEmpty(t.CustomCue))
            {
                string cue = t.CustomCue;
                int paren = cue.IndexOf(" (");
                return paren > 0 ? cue.Substring(0, paren) : cue;
            }
            return card == "Kilopower" ? "Deploy Kilopower Unit" : card == "Habitat" ? "Build Habitat Dome" : "Build " + card;
        }

        /// <summary>HGW-407 pass 4: more power comes before the next build or wait.</summary>
        static Target ChoosePrologueWithPower(MainGameColony c)
        {
            var t = ChoosePrologue(c);
            if (t.Kind != Kind.HandCard && t.Kind != Kind.TimeBar && t.Kind != Kind.WorldBuilding) return t;
            if (t.Kind == Kind.HandCard && (t.CardKey == "Kilopower" || t.CardKey == "Windmill")) return t;
            // A survey already under way or waiting on the Globe finishes first.
            if (MainGamePlanetMapUI.IsShowing && MainGamePrologueGlobe.Current(c) != MainGamePrologueGlobe.Survey.None) return t;
            var gen = c.PrologueGeneratorWanted();
            if (gen == MainGameBuildingId.Kilopower) return Card("Kilopower", "Deploy Kilopower Unit");
            if (gen == MainGameBuildingId.WindTurbine) return Card("Windmill", "Build Windmill");
            return t;
        }

        static Target TimeBar(string customCue) => new Target { Kind = Kind.TimeBar, CustomCue = customCue.Replace("Hold bar", "Hold Space or timeline") };
        static Target WorldBldg(MainGameBuildingId id, string customCue) => new Target { Kind = Kind.WorldBuilding, Building = id, CustomCue = customCue };

        static bool IsTimePaused()
        {
            var clock = MainGameTimeLapse.Instance;
            return clock != null && clock.IsPaused;
        }

        static bool HasReadyCrewQuarters(MainGameColony c)
        {
            for (int q = 0; q < MainGameColony.CrewQuartersCount; q++)
                if (c.CrewQuartersStateOf(q) == MainGameHydroRackState.ReadyToFit) return true;
            return false;
        }

        static Target ChoosePrologue(MainGameColony c)
        {
            // Inside the 3D Starship interior: spotlight the Fit Crew Quarters button on Step 3, otherwise stay clear.
            if (MainGameShipView3D.IsOpen || MainGameStarshipInteriorUI.IsOpen)
            {
                if (c.MainGameStep == 3 && MainGameShipView3D.GuideActionRect != null)
                    return new Target { Kind = Kind.ShipInteriorAction, CustomCue = "Fit Crew Quarters" };
                return default;
            }

            // A guided building card is armed: point at the recommended lit zoned pad.
            if (PlayerInput.PlacementGhostActive && !MainGamePlanetMapUI.IsShowing)
            {
                if (PlayerInput.TryGetActivePlacementCard(out var armed) && armed != null
                    && MainGameZonedPlacementPads.IsOverlayVisible
                    && MainGameZonedPlacementPads.IsZonedCard(armed, out _, out _)
                    && MainGameZonedPlacementPads.TryGetRecommendedPadWorld(out _))
                {
                    return new Target { Kind = Kind.ZonedPad, CardKey = armed.Name ?? armed.name ?? "" };
                }
                return default;
            }

            // Active Survey Team paint mode: point at the yellow ? marker or the world checkmark to launch.
            var scan = MainGameDroneScan.Instance;
            if (scan != null && (scan.ScanMode || scan.AwaitingMarkPick))
            {
                if (scan.ScanMode && scan.HasPaint && scan.PaintCount >= MainGameDroneScan.MinConfirmTiles)
                    return new Target { Kind = Kind.SurveyConfirm, CustomCue = "Click OK to launch survey" };
                return new Target { Kind = Kind.SurveyMark, CustomCue = "Click yellow ? to survey" };
            }

            // Survey Team is currently walking out: nudge to hold the time bar if paused.
            if (MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching
                && !(MainGamePrologueGlobe.Active && MainGamePrologueGlobe.Wanted(c) == MainGamePrologueGlobe.Survey.None))
                return Wait("Hold bar to run time");

            switch (c.MainGameStep)
            {
                case 0:
                    return Card("Survey Team", "Send Survey Team");

                case 1:
                    if (HasSite(c, MainGameBuildingId.Aquifer))
                        return Wait("Advance Time");
                    return Card("Water Ice Aquifer", "Build Ice Drill");

                case 2:
                    if (!BuiltOrQueued(c, MainGameBuildingId.Oxygen))
                        return Card("Atmosphere Processor", "Build Atmosphere Processor");
                    if (HasSite(c, MainGameBuildingId.Oxygen) && c.CountFinished(MainGameBuildingId.Oxygen) == 0)
                        return Wait("Hold bar to build Processor");
                    if (!c.AnyPoweredOxygen())
                    {
                        if (!string.IsNullOrEmpty(c.AtmosphereProcessorCabledBatteryEmptyHint()))
                        {
                            if (!BuiltOrQueued(c, MainGameBuildingId.Kilopower) && c.KilopowerInCargo)
                                return Card("Kilopower", "Deploy Kilopower Unit");
                            if (HasSite(c, MainGameBuildingId.Kilopower))
                                return Wait("Hold bar for Kilopower");
                            return WorldBldg(MainGameBuildingId.CommandPost, "Right-click Ship: Connect Power");
                        }
                        if (c.CableWorkPendingFor(MainGameBuildingId.Oxygen))
                            return Wait("Hold bar to cable Processor");
                        return WorldBldg(MainGameBuildingId.Oxygen, "Right-click: Connect Power");
                    }
                    if (!c.HasFinishedMaterialsMine())
                    {
                        if (c.MaterialsMineUnderConstruction)
                            return Wait("Fast-forward: click 1000x");
                        if (!c.HasSurveyedMineralsDeposit())
                            return Card("Survey Team", "Survey for Minerals");
                        return Card("Deep-Core Mining Laser", "Build Mining Laser");
                    }
                    return Wait("Hold bar to advance");

                case 3:
                    if (c.ShipJobActive || HasSite(c, MainGameBuildingId.Habitat))
                        return Wait("Hold bar to finish beds");
                    if (c.DarkDomeBeds() > 0 && c.TotalBeds() + c.DarkDomeBeds() >= MainGameData.BedsGoal)
                        return c.CableWorkPendingFor(MainGameBuildingId.Habitat)
                            ? Wait("Hold bar to cable Habitat Dome")
                            : WorldBldg(MainGameBuildingId.Habitat, "Right-click: Connect Power");
                    if (HasReadyCrewQuarters(c))
                        return WorldBldg(MainGameBuildingId.CommandPost, "Click Ship: Enter & fit beds");
                    return Card("Habitat", "Build Habitat Dome");

                case 4:
                    if (!c.SecondIceObjectiveFound)
                        return Card("Survey Team", "Survey for 2nd ice");
                    if (c.SecondAquiferConstructionOnNewIce())
                    {
                        if (c.PrologueWantsWasteRecycler())
                            return Card("Waste Recycler", "Build Waste Recycler");
                        return Wait("Fast-forward: click 1000x");
                    }
                    if (!c.SecondIceDrill())
                        return Card("Water Ice Aquifer", "Build 2nd Ice Aquifer");
                    if (!c.PowerBesideOxygen())
                        return PrologueStormPowerTarget(c);
                    return Wait("Fast-forward: click 1000x");

                case 5:
                    if (!c.PowerBesideOxygen())
                        return PrologueStormPowerTarget(c);
                    if (c.PrologueWantsWasteRecycler())
                        return Card("Waste Recycler", "Build Waste Recycler");
                    if (c.IsUnderConstruction(MainGameBuildingId.WasteRecycler))
                        return Wait("Fast-forward: click 1000x");
                    return Wait("Fast-forward: click 1000x");
            }
            return default;
        }

        static Target PrologueStormPowerTarget(MainGameColony c)
        {
            if (HasSite(c, MainGameBuildingId.WindTurbine) || HasSite(c, MainGameBuildingId.Kilopower))
                return Wait("Hold bar for storm power");
            if (c.CountFinished(MainGameBuildingId.WindTurbine) > 0 || c.CountFinished(MainGameBuildingId.Kilopower) > 0)
                return WorldBldg(MainGameBuildingId.Oxygen, "Right-click: Connect Power");
            if (c.KilopowerInCargo)
                return Card("Kilopower", "Deploy Kilopower Unit");
            return Card("Windmill", "Build Windmill (storm power)");
        }

        static bool TryGetBuildingWorld(MainGameColony c, MainGameBuildingId id, out Vector3 world)
        {
            world = default;
            var ctrl = MainGameController.Instance;
            if (ctrl == null || c == null) return false;
            if (id == MainGameBuildingId.CommandPost)
            {
                world = TryGetShipBounds(out Bounds hull) ? hull.center : ctrl.CampCameraWorld() + Vector3.up * 5f;
                return true;
            }
            foreach (var t in c.Board.Tiles)
            {
                if (t.Building != id || t.Broken) continue;
                if (ctrl.TryGetCell(t.Index, out var cell))
                {
                    world = ColonyTileGrid.CellToWorldOnGround(cell) + Vector3.up * 3.5f;
                    return true;
                }
            }
            // HGW-407: a pad still under construction also counts as the building's spot.
            foreach (var site in c.Board.Sites)
            {
                if (site.Id != id) continue;
                if (ctrl.TryGetCell(site.Tile, out var siteCell))
                {
                    world = ColonyTileGrid.CellToWorldOnGround(siteCell) + Vector3.up * 3.5f;
                    return true;
                }
            }
            return false;
        }

        // HGW-407 pass 2: aim at the Starship hull itself, not a point above its pivot.
        static GameObject hullOwner;
        static Bounds hullBounds;
        static float hullRefreshAt;
        static readonly System.Collections.Generic.List<Vector3> hullPoints = new();
        static bool TryGetShipBounds(out Bounds b)
        {
            b = default;
            var ship = MainGameController.Instance?.CommandPostObject;
            if (ship == null) return false;
            if (ship != hullOwner || Time.unscaledTime >= hullRefreshAt)
            {
                hullOwner = ship;
                hullRefreshAt = Time.unscaledTime + 2f;
                bool any = false;
                hullPoints.Clear();
                foreach (var r in ship.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!r.enabled || r.GetComponent<TMP_Text>() != null) continue;
                    Bounds rb = r.bounds;
                    if (rb.size.sqrMagnitude < 0.01f || rb.size.magnitude > 400f) continue;
                    if (rb.size.magnitude > 2f) hullPoints.Add(rb.center);
                    if (!any) { hullBounds = rb; any = true; }
                    else hullBounds.Encapsulate(rb);
                }
                if (!any) hullBounds = new Bounds(ship.transform.position + Vector3.up * 5f, Vector3.one * 10f);
            }
            b = hullBounds;
            return true;
        }

        /// <summary>The play area clear of the top HUD, the SUPPLY DROP chip and the hand.</summary>
        static Rect PlayArea()
        {
            float sw = Screen.width, sh = Screen.height, k = sh / 1080f;
            return Rect.MinMaxRect(80f * k, 360f * k, sw - 80f * k, sh - 200f * k);
        }

        bool offscreenWorld;
        bool ProjectWorldBuilding(Vector3 world, bool ship, out Vector2 screen)
        {
            screen = default;
            offscreenWorld = false;
            var cam = Camera.main;
            if (cam == null) return false;
            Rect area = PlayArea();
            Vector3 sp = cam.WorldToScreenPoint(world);
            Vector2 p = new Vector2(sp.x, sp.y);
            if (sp.z > 0f && area.Contains(p)) { screen = p; return true; }
            // The hull centre may be outside, but part of the hull can still be in view.
            if (ship && TryGetShipBounds(out Bounds hb))
            {
                float best = float.MaxValue;
                foreach (var q in hullPoints)
                {
                    Vector3 qs = cam.WorldToScreenPoint(q);
                    Vector2 qp = new Vector2(qs.x, qs.y);
                    if (qs.z <= 0f || !area.Contains(qp)) continue;
                    float d = (q - hb.center).sqrMagnitude;
                    if (d < best) { best = d; screen = qp; }
                }
                if (best < float.MaxValue) return true;
            }
            offscreenWorld = true;
            if (sp.z <= 0f) p = new Vector2(Screen.width - sp.x, area.yMin);
            screen = new Vector2(Mathf.Clamp(p.x, area.xMin, area.xMax), Mathf.Clamp(p.y, area.yMin, area.yMax));
            return true;
        }

        static bool ProjectWorldToSafeScreen(Vector3 world, out Vector2 screen)
        {
            screen = default;
            var cam = Camera.main;
            if (cam == null) return false;
            Vector3 sp = cam.WorldToScreenPoint(world);
            float sw = Screen.width, sh = Screen.height;
            if (sp.z <= 0f)
            {
                sp.x = sw - sp.x;
                sp.y = 150f;
            }
            screen = new Vector2(
                Mathf.Clamp(sp.x, 64f, sw - 64f),
                Mathf.Clamp(sp.y, 150f, sh - 90f));
            return true;
        }

        static Target Choose(MainGameColony c)
        {
            // 0. A guided building card is armed: point at the recommended lit zoned pad.
            var step = ProgressionChoice(c);
            if (PlayerInput.PlacementGhostActive && !MainGamePlanetMapUI.IsShowing
                && PlayerInput.TryGetActivePlacementCard(out var armed) && armed != null
                && MainGameZonedPlacementPads.IsOverlayVisible
                && MainGameZonedPlacementPads.IsZonedCard(armed, out _, out _))
            {
                string armedName = armed.Name ?? armed.name ?? "";
                bool guided = step.Kind == Kind.HandCard && !string.IsNullOrEmpty(step.CardKey)
                    && (armedName.IndexOf(step.CardKey, System.StringComparison.OrdinalIgnoreCase) >= 0
                        || (armed.name ?? "").IndexOf(step.CardKey, System.StringComparison.OrdinalIgnoreCase) >= 0);
                // Crisis cards (Outbreak / Waste Recycler) also count when they are the guided step.
                var crisis = CrisisChoice(c);
                if (!guided && crisis.Kind == Kind.HandCard
                    && armedName.IndexOf(crisis.CardKey, System.StringComparison.OrdinalIgnoreCase) >= 0) guided = true;
                if (guided && MainGameZonedPlacementPads.TryGetRecommendedPadWorld(out _))
                    return new Target { Kind = Kind.ZonedPad, CardKey = crisis.Kind == Kind.HandCard ? crisis.CardKey : step.CardKey };
            }
            if (PlayerInput.PlacementGhostActive) return default; // player is placing something else: stay quiet

            var cr = CrisisChoice(c);
            if (cr.Kind != Kind.None) return cr;
            if ((c.CurrentEra == MarsEra.FrontierLanding || c.CriticalMission != null) && c.ScramAwaitingRestart() >= 0 && !MainGameObjectiveBoxUI.ShowsTrouble
                && !(MainGamePlanetMapUI.IsShowing && MainGamePlanetMapUI.Instance.IsGeoscapeScanning) && MainGameObjectiveBoxUI.GuideActionRect != null)
                return Globe(GObjective, "Restart Reactor");
            // HGW-387: another site has an active Age problem: point the player to the Planet Map / that site.
            if (c.TryGetRemoteSiteAgeProblem(out int sapSite, out _))
                return new Target { Kind = Kind.RemoteSiteAgeProblem, Sector = sapSite };
            return step;
        }

        static Target CrisisChoice(MainGameColony c)
        {
            // 1. Crisis / recovery (highest priority). Sickness and waste rules are untouched; this only points.
            // HGW-407 pass 5: follow the same crisis the Objective Box shows.
            // HGW-407: follow the shortage the Objective Box shows.
            bool boxCrisis = MainGameObjectiveBoxUI.CrisisInBox(c) && c.TryGetAgeOneCrisis(out var bc) && bc.Actionable;
            if (!boxCrisis && !MainGameObjectiveBoxUI.ShowsTrouble && c.ScramAwaitingRestart() < 0 && c.TryGetGeoscapeShortage(out var sh))
            {
                if (MainGamePlanetMapUI.IsShowing && MainGamePlanetMapUI.Instance.IsGeoscapeScanning) return default;
                if (!string.IsNullOrEmpty(sh.CardKey)) return Card(sh.CardKey, sh.Button);
                // Fix Camp <-> Globe ping-pong: if the fix (new power, food, etc.) is already under construction, spotlight Advance Time on the Globe.
                bool fixUnderway = (sh.Kind == MainGameColony.GeoscapeShortageKind.Power && c.PowerFixAlreadyUnderway())
                    || (!string.IsNullOrEmpty(sh.Fix) && (sh.Fix.Contains("on the way") || sh.Fix.Contains("being built")));
                if (fixUnderway)
                    return MainGamePlanetMapUI.IsShowing ? Globe(GAction, "Advance Time") : default;
                return MainGamePlanetMapUI.IsShowing ? Globe(GClose, "Return to Camp (M)") : default;
            }
            if (MainGameObjectiveBoxUI.CrisisInBox(c) && !MainGameObjectiveBoxUI.ShowsTrouble && c.TryGetAgeOneCrisis(out var box))
            {
                if (!box.Actionable) return default;
                if (box.RemoteSector >= 0)
                    return box.Button == "Open Globe" && MainGamePlanetMapUI.IsShowing ? default : Globe(GObjective, box.Button);
                return Card(box.CardKey, box.Button);
            }
            int sick = c.CountState(ColonistState.Sick);
            if (sick > 0 && c.WantsOutbreakProtocolCard())
                return Card("Outbreak Protocol");

            int wasteNeed = c.Roster.Count * MainGameData.WastePerColonistPerDay;
            bool wasteTrouble = c.WasteBacklog >= MainGameData.WasteStorage / 2
                || (c.WasteCapacityPerDay < wasteNeed && c.WasteBacklog > 0)
                || (c.WasteRecyclerOfflineCount > 0 && c.WasteBacklog > 0);
            // HGW-407: shared already-built check. A finished Waste Recycler is never spotlighted as a new build;
            // while one is being built, point at it and say so.
            var wasteState = c.BuildPresence(MainGameBuildingId.WasteRecycler);
            if (wasteTrouble && wasteState == MainGameBuildPresence.Missing)
                return AffordOrMaterialsGuide(c, Card("Waste Recycler"), MainGameBuildingId.WasteRecycler, "Waste Recycler");
            // HGW-407 pass 2: once a recycler is under way, early Age I moves on to the Science Lab.
            if (wasteTrouble && wasteState == MainGameBuildPresence.UnderConstruction
                && string.IsNullOrEmpty(MainGameGuidance.AgeOneLead(c)))
                return WorldBldg(MainGameBuildingId.WasteRecycler, "Waste Recycler is being built");

            // Crisis at another founded camp: offer to switch there.
            if (sick == 0)
            {
                foreach (int i in c.SickSites())
                    if (i != c.ActiveCampIndex && string.IsNullOrEmpty(c.WhyCannotSwitchTo(i)))
                        return new Target { Kind = Kind.RemoteSickCamp, Sector = i };
            }
            return default;
        }

        /// <summary>HGW-409: the highlight follows the same critical mission step as the Objective Box.</summary>
        static Target MissionChoice(MainGameColony c)
        {
            var g = c.CriticalNextStep();
            bool map = MainGamePlanetMapUI.IsShowing;
            var pm = MainGamePlanetMapUI.Instance;
            bool running = map && pm != null && pm.IsGeoscapeScanning;
            // HGW-412 Beat 4: right after starting Graphene disk loft, highlight ADVANCE TIME directly on the Globe.
            if (c.WantsPrologueBeat4AdvanceTime && !MainGameResearchPickerUI.IsOpen)
            {
                if (!map) return Globe(GOpen, "Open Globe (M)");
                if (running) return default;
                if (pm != null && pm.EventBannerVisible) return Globe(GResume, "Keep Advancing");
                return Globe(GAction, "Advance Time");
            }
            if (MainGameResearchPickerUI.IsOpen && g.Act != MainGameMissionAct.Research) return default;
            switch (g.Act)
            {
                case MainGameMissionAct.Build:
                    return AffordOrMaterialsGuide(c, Card(g.CardKey, "Build " + g.CardKey), g.Building, g.CardKey);
                case MainGameMissionAct.Research:
                {
                    var r = c.Research;
                    if (r == null) return default;
                    var next = g.Research;
                    if ((r.Active == MainGameResearchId.None || r.Active == next) && !MainGameResearchPickerUI.IsOpen && c.ResearchStallLine().Length > 0)
                    {
                        var box = MainGameObjectiveBoxUI.Compute(c, map);
                        if (box.Act == MainGameObjectiveBoxUI.Action.CableLab) return Globe(GObjective, box.Button);
                        if (box.CardKey == "Windmill") return Card("Windmill", "Build more power");
                        if (box.Act == MainGameObjectiveBoxUI.Action.ReturnToCamp) return Globe(GClose, "Return to Camp (M)");
                        if (box.Act == MainGameObjectiveBoxUI.Action.GoToGlobe || box.Act == MainGameObjectiveBoxUI.Action.AdvanceTime)
                            return new Target { Kind = Kind.AdvanceGlobe, CustomCue = "Advance time on the Globe while the lab is cabled", CardKey = "Research" };
                        return default;
                    }
                    if (r.Active == MainGameResearchId.None)
                        return MainGameResearchPickerUI.IsOpen ? new Target { Kind = Kind.ResearchNode, Node = next } : new Target { Kind = Kind.ResearchCard, CardKey = "Research" };
                    if (r.Active == next && !running)
                        return new Target { Kind = Kind.AdvanceGlobe, CustomCue = map ? "Advance Time" : "Open Globe (M)", CardKey = "Research" };
                    return default;
                }
                case MainGameMissionAct.Wait:
                    if (running) return default;
                    if (g.Speed > 0)
                    {
                        string ff = map ? "Fast-Forward (" + MainGameLongStepData.FastSpeeds[g.Speed - 1].label + ")" : "Open Globe (M)";
                        if (map && MainGameObjectiveBoxUI.Compute(c, map).Button == "Fast-forward") return Globe(GObjective, ff);
                        return new Target { Kind = Kind.AdvanceGlobe, CardKey = g.StepId, CustomCue = ff };
                    }
                    return new Target { Kind = Kind.AdvanceGlobe, CardKey = g.StepId, CustomCue = map ? "Advance Time" : "Open Globe (M)" };
                case MainGameMissionAct.Materials:
                    return running ? default : MaterialsGuide(c, g.CardKey, g.Cost);
                case MainGameMissionAct.Rover:
                {
                    int iron = c.GetStock(MainGameResourceId.Iron);
                    if (iron < MainGameMobilityData.RoverIronCost)
                    {
                        int need = MainGameMobilityData.RoverIronCost - iron;
                        if (map) return new Target { Kind = Kind.GeoscapeAction, CustomCue = MainGameObjectiveBoxUI.IronGuideText(c), CardKey = "Pressurized Rover" };
                        if (MainGameObjectiveBoxUI.CanGuideIronExtractor(c))
                            return Card(MainGameObjectiveBoxUI.IronCardKey, $"Build Iron Ore Extractor — need {need} more Iron for Pressurized Rover");
                        return new Target { Kind = Kind.AdvanceGlobe, CustomCue = MainGameObjectiveBoxUI.IronGuideText(c), CardKey = "Pressurized Rover" };
                    }
                    if (c.GetStock(MainGameResourceId.Minerals) < MainGameMobilityData.RoverMaterialsCost)
                        return MaterialsGuide(c, "Pressurized Rover", MainGameMobilityData.RoverMaterialsCost);
                    if (!map) return new Target { Kind = Kind.PlanetMapButton };
                    return running ? default : new Target { Kind = Kind.MapBuildRover };
                }
                case MainGameMissionAct.Hopper:
                    if (!map) return new Target { Kind = Kind.PlanetMapButton };
                    if (running) return default;
                    if (pm != null && pm.GuideBuildHopperButton != null) return new Target { Kind = Kind.MapBuildRover, CustomCue = "Build Hopper" };
                    return new Target { Kind = Kind.MapSector, Sector = g.Sector, CustomCue = "Pick " + c.PlanetSectors[g.Sector].Def.Name + " to build the Hopper" };
                case MainGameMissionAct.Sector:
                {
                    if (!map) return new Target { Kind = Kind.PlanetMapButton };
                    if (running) return default;
                    string name = c.PlanetSectors[g.Sector].Def.Name;
                    if (pm != null && pm.GuideSelected == g.Sector && pm.GuideFoundButton != null)
                        return new Target { Kind = Kind.MapFound, Sector = g.Sector, CustomCue = "Found camp at " + name };
                    return new Target { Kind = Kind.MapSector, Sector = g.Sector, CustomCue = "Pick " + name };
                }
                case MainGameMissionAct.Project:
                {
                    if (!map) return new Target { Kind = Kind.PlanetMapButton, CustomCue = "Open Globe (M)" };
                    if (running) return default;
                    bool drawerOpen = pm != null && pm.IsProjectsDrawerOpen;
                    string projCue = !drawerOpen ? "Open Projects"
                        : g.Project == MainGamePlanetProject.BakeSoilCo2 ? "Start Bake CO2"
                        : "Start " + MainGameWorksData.Def(g.Project).Name;
                    return new Target { Kind = Kind.PrologueGlobe, Sector = GProject, CardKey = ((int)g.Project).ToString(), CustomCue = projCue };
                }
                case MainGameMissionAct.Visit:
                case MainGameMissionAct.Repair:
                case MainGameMissionAct.Cable:
                case MainGameMissionAct.HomeCamp:
                {
                    var box = MainGameObjectiveBoxUI.Compute(c, map);
                    return string.IsNullOrEmpty(box.Button) ? default : Globe(GObjective, box.Button);
                }
                default:
                    return g.Building != MainGameBuildingId.None && !map ? WorldBldg(g.Building, g.Text) : default;
            }
        }

        static Target ProgressionChoice(MainGameColony c)
        {
            if (c.CriticalMission != null) return MissionChoice(c);
            // 2. Age I progression & research chain.
            if (c.CurrentEra != MarsEra.FrontierLanding) return default;
            var r = c.Research;

            // HGW-407: same order as the Objective Box (Waste Recycler, then Science Lab).
            if (c.ActiveCampIndex == 0 && !BuiltOrQueued(c, MainGameBuildingId.WasteRecycler))
                return AffordOrMaterialsGuide(c, Card("Waste Recycler"), MainGameBuildingId.WasteRecycler, "Waste Recycler");
            if (!BuiltOrQueued(c, MainGameBuildingId.ScienceLab))
                return AffordOrMaterialsGuide(c, Card("Science Lab"), MainGameBuildingId.ScienceLab, "Science Lab");

            if (c.ScienceLabCount > 0 && r != null)
            {
                // HGW-407 pass 3: the Objective Box's research step comes first.
                MainGameResearchId next = MainGameGuidance.AgeOneResearchStep(c);
                bool boxBuildStep = next == MainGameResearchId.None && r.IsUnlocked(MainGameResearchId.RegolithProcessing)
                    && !BuiltOrQueued(c, MainGameBuildingId.RegolithProcessor);
                if (next == MainGameResearchId.None && !boxBuildStep)
                foreach (var id in new[] { MainGameResearchId.SabatierFuel, MainGameResearchId.RegolithProcessing,
                                           MainGameResearchId.PressurizedRover, MainGameResearchId.GreenhouseGasFactories })
                {
                    if (!r.IsUnlocked(id)) { next = id; break; }
                }
                if (next != MainGameResearchId.None && (r.Active == MainGameResearchId.None || r.Active == next) && !MainGameResearchPickerUI.IsOpen)
                {
                    string stall = c.ResearchStallLine();
                    if (stall.Length > 0)
                    {
                        var box = MainGameObjectiveBoxUI.Compute(c, MainGamePlanetMapUI.IsShowing);
                        if (box.Act == MainGameObjectiveBoxUI.Action.CableLab) return Globe(GObjective, box.Button);
                        if (box.CardKey == "Windmill") return Card("Windmill", "Build more power");
                        if (box.Act == MainGameObjectiveBoxUI.Action.ReturnToCamp) return Globe(GClose, "Return to Camp (M)");
                        if (box.Act == MainGameObjectiveBoxUI.Action.GoToGlobe || box.Act == MainGameObjectiveBoxUI.Action.AdvanceTime)
                            return new Target { Kind = Kind.AdvanceGlobe, CustomCue = "Advance time on the Globe while the lab is cabled", CardKey = "Research" };
                        return default;
                    }
                }
                if (next != MainGameResearchId.None && r.Active == MainGameResearchId.None)
                {
                    if (MainGameResearchPickerUI.IsOpen)
                        return new Target { Kind = Kind.ResearchNode, Node = next };
                    return new Target { Kind = Kind.ResearchCard, CardKey = "Research" };
                }

                if (next != MainGameResearchId.None && r.Active == next)
                {
                    if (MainGamePlanetMapUI.IsShowing && MainGamePlanetMapUI.Instance.IsGeoscapeScanning) return default;
                    return new Target { Kind = Kind.AdvanceGlobe, CustomCue = $"Advance time on the Globe while {MainGameResearch.DisplayName(next)} is researched", CardKey = "Research" };
                }

                if (r.IsUnlocked(MainGameResearchId.RegolithProcessing)
                    && c.GetStock(MainGameResourceId.Iron) < 10
                    && !BuiltOrQueued(c, MainGameBuildingId.RegolithProcessor))
                    return AffordOrMaterialsGuide(c, Card("Regolith Processor"), MainGameBuildingId.RegolithProcessor, "Regolith Processor");

                if (r.IsUnlocked(MainGameResearchId.PressurizedRover) && c.FoundedCampCount < 2)
                {
                    if (!c.HasRover)
                    {
                        if (c.GetStock(MainGameResourceId.Iron) < MainGameMobilityData.RoverIronCost)
                        {
                            int need = MainGameMobilityData.RoverIronCost - c.GetStock(MainGameResourceId.Iron);
                            if (MainGamePlanetMapUI.IsShowing)
                                return new Target { Kind = Kind.GeoscapeAction, CustomCue = MainGameObjectiveBoxUI.IronGuideText(c), CardKey = "Pressurized Rover" };
                            if (MainGameObjectiveBoxUI.CanGuideIronExtractor(c))
                                return Card(MainGameObjectiveBoxUI.IronCardKey, $"Build Iron Ore Extractor — need {need} more Iron for Pressurized Rover");
                            return new Target { Kind = Kind.AdvanceGlobe, CustomCue = MainGameObjectiveBoxUI.IronGuideText(c), CardKey = "Pressurized Rover" };
                        }
                        if (c.GetStock(MainGameResourceId.Minerals) < MainGameMobilityData.RoverMaterialsCost)
                            return MaterialsGuide(c, "Pressurized Rover", MainGameMobilityData.RoverMaterialsCost);
                    }
                    return PlanetMapTarget(c);
                }

                if (r.IsUnlocked(MainGameResearchId.GreenhouseGasFactories)
                    && c.ActiveGhgFactoryCount == 0 && c.GhgFactorySitesCount == 0 && c.GhgFactoryBuiltCount == 0)
                    return AffordOrMaterialsGuide(c, Card("GHG Factory"), MainGameBuildingId.GhgFactory, "GHG Factory");
            }

            long pop = System.Math.Max(c.PlanetaryPopulation, c.Colonists);
            if (pop < 50 && c.TotalBeds() <= c.Colonists + 1)
                return AffordOrMaterialsGuide(c, Card("Modular Habitat Dome"), MainGameBuildingId.Habitat, "Modular Habitat Dome");

            return default;
        }


        // HGW-400 (Brian 2026-12-28): Age I walkthrough must not spotlight a build the player cannot afford.
        // Guide them to Materials first, then switch back the instant Materials >= cost.
        static Target AffordOrMaterialsGuide(MainGameColony c, Target build, MainGameBuildingId id, string goalName)
        {
            int cost = c.PlacementCost(id);
            if (cost <= 0 || c.GetStock(MainGameResourceId.Minerals) >= cost) return build;
            return MaterialsGuide(c, goalName, cost);
        }

        static Target MaterialsGuide(MainGameColony c, string goalName, int cost)
        {
            int have = c.GetStock(MainGameResourceId.Minerals);
            int need = System.Math.Max(0, cost - have);
            bool map = MainGamePlanetMapUI.IsShowing;
            bool producer = c.HasFinishedMaterialsMine() || c.CountFinished(MainGameBuildingId.RegolithProcessor) > 0;

            // Globe is open: point at SCAN ANOMALY / ADVANCE TIME (never instruct a pause).
            if (map)
            {
                var pm = MainGamePlanetMapUI.Instance;
                bool scanning = pm != null && pm.IsGeoscapeScanning;
                bool noMine = !producer && !c.MaterialsMineUnderConstruction;
                string cue = noMine
                    ? $"Need {need} Materials (no Mine) — pick a ! Supply Pod / Salvage & Scan"
                    : (scanning
                        ? $"Need {need} more Materials — keep time running to produce Materials"
                        : $"Need {need} more Materials — Advance Time or Scan to produce Materials");
                return new Target { Kind = Kind.GeoscapeAction, CustomCue = cue, CardKey = goalName };
            }

            // No Materials producer yet: survey / build the Deep-Core Mining Laser if that is affordable.
            if (!producer && !c.MaterialsMineUnderConstruction)
            {
                if (!c.HasSurveyedMineralsDeposit())
                    return Card("Survey Team", "Survey for Minerals — needed to make Materials");
                if (have >= MainGameData.MineMineralCost)
                    return Card("Deep-Core Mining Laser", $"Build Mining Laser — it makes Materials for the {goalName}");
            }

            string colonyCue = (producer || c.MaterialsMineUnderConstruction)
                ? $"Need {need} more Materials — Open Mars Globe (M) to advance time & produce Materials"
                : $"Need {need} more Materials — Open Mars Globe (M) to scan or advance time";
            return new Target { Kind = Kind.AdvanceGlobe, CustomCue = colonyCue, CardKey = goalName };
        }

        static Target PlanetMapTarget(MainGameColony c)
        {
            if (!MainGamePlanetMapUI.IsShowing) return new Target { Kind = Kind.PlanetMapButton };
            if (!c.HasRover) return new Target { Kind = Kind.MapBuildRover };
            var map = MainGamePlanetMapUI.Instance;
            int sel = map != null ? map.GuideSelected : -1;
            if (sel > 0 && sel < c.PlanetSectors.Count && !c.PlanetSectors[sel].Founded && IsNeighborOfFounded(c, sel))
                return new Target { Kind = Kind.MapFound, Sector = sel };
            for (int i = 1; i < c.PlanetSectors.Count; i++)
                if (!c.PlanetSectors[i].Founded && IsNeighborOfFounded(c, i) && MainGameColony.VehicleFor(i) == MainGameVehicle.PressurizedRover)
                    return new Target { Kind = Kind.MapSector, Sector = i };
            for (int i = 1; i < c.PlanetSectors.Count; i++)
                if (!c.PlanetSectors[i].Founded && IsNeighborOfFounded(c, i))
                    return new Target { Kind = Kind.MapSector, Sector = i };
            return default;
        }

        static bool IsNeighborOfFounded(MainGameColony c, int index)
        {
            if (index < 0 || index >= MainGamePlanetData.Sectors.Length) return false;
            foreach (int n in MainGamePlanetData.Sectors[index].Neighbors)
                if (n >= 0 && n < c.PlanetSectors.Count && c.PlanetSectors[n].Founded) return true;
            return false;
        }

        void ResolveWorldOrRemote(MainGameColony c, Target t)
        {
            if (t.Kind == Kind.ZonedPad)
            {
                MainGameZonedPlacementPads.GuidePulseRecommended = true;
                if (!MainGameZonedPlacementPads.TryGetRecommendedPadWorld(out Vector3 w)) return;
                var cam = Camera.main;
                if (cam == null) return;
                Vector3 sp = cam.WorldToScreenPoint(w);
                if (sp.z <= 0f) return;
                worldTarget = true;
                worldTargetScreen = new Vector2(sp.x, sp.y);
                cue = "Click a lit pad";
                CurrentTargetLabel = "zoned pad for " + t.CardKey;
                return;
            }
            if (t.Kind == Kind.SurveyMark)
            {
                if (MainGameIceMarkers.Instance == null
                    || !MainGameIceMarkers.Instance.TryGetNearestSurveyBoardTile(out int markTile, out Vector3 w)) return;
                // HGW-407: frame the ? itself, not the ground under it.
                Vector3 at = MainGameIceMarkers.Instance.TryGetSurveyMarkGlyphWorld(markTile, out Vector3 glyph) ? glyph : w + Vector3.up * 4.5f;
                if (!ProjectWorldToSafeScreen(at, out var sp)) return;
                worldTarget = true;
                worldTargetScreen = sp;
                cue = string.IsNullOrEmpty(t.CustomCue) ? "Click yellow ? to survey" : t.CustomCue;
                CurrentTargetLabel = "survey mark";
                return;
            }
            if (t.Kind == Kind.SurveyConfirm)
            {
                var scan = MainGameDroneScan.Instance;
                var ctrl = MainGameController.Instance;
                if (scan == null || ctrl == null || scan.LastPaintedTileIndex < 0) return;
                if (!ctrl.TryGetCell(scan.LastPaintedTileIndex, out var cell)) return;
                Vector3 w = ColonyTileGrid.CellToWorldOnGround(cell) + Vector3.up * 4.85f;
                if (!ProjectWorldToSafeScreen(w, out var sp)) return;
                worldTarget = true;
                worldTargetScreen = sp;
                cue = string.IsNullOrEmpty(t.CustomCue) ? "Click OK to launch survey" : t.CustomCue;
                CurrentTargetLabel = "survey confirm";
                return;
            }
            if (t.Kind == Kind.WorldBuilding)
            {
                if (!TryGetBuildingWorld(c, t.Building, out Vector3 w)) return;
                bool isShip = t.Building == MainGameBuildingId.CommandPost;
                if (!ProjectWorldBuilding(w, isShip, out var sp)) return;
                worldTarget = true;
                worldTargetScreen = sp;
                cue = string.IsNullOrEmpty(t.CustomCue) ? "Click " + t.Building : t.CustomCue;
                if (offscreenWorld)
                    cue = isShip ? "Click to find the Starship" : "Click to find " + MainGameData.Get(t.Building).DisplayName;
                CurrentTargetLabel = "world building " + t.Building;
                return;
            }
            if (t.Kind == Kind.RemoteSiteAgeProblem)
            {
                // HGW-387: on the Planet Map pulse that site's "Go to [Site]" jump; otherwise pulse the Planet Map button.
                string sapName = t.Sector >= 0 && t.Sector < MainGamePlanetData.Sectors.Length ? MainGamePlanetData.Sectors[t.Sector].Name : "site";
                if (MainGameResearchPickerUI.IsOpen) return;
                if (MainGamePlanetMapUI.IsShowing)
                {
                    var jb = MainGameSiteAgeProblemUI.Instance?.GuideJumpButton(t.Sector);
                    if (jb == null) return;
                    current = jb;
                    cue = "Go to " + sapName;
                    CurrentTargetLabel = "site Age problem jump " + t.Sector;
                    return;
                }
                var pb = MainGamePlanetMapUI.Instance?.GuideOpenButton;
                if (pb == null) return;
                current = pb;
                cue = sapName + " needs you";
                CurrentTargetLabel = "remote site Age problem " + t.Sector;
                return;
            }
            // Remote sick camp: anchor beside the Planet Map button (switching camps goes through the map / camp switch).
            if (MainGameResearchPickerUI.IsOpen || MainGamePlanetMapUI.IsShowing) return;
            var rt = MainGamePlanetMapUI.Instance?.GuideOpenButton;
            if (rt == null) return;
            current = rt;
            string name = t.Sector >= 0 && t.Sector < MainGamePlanetData.Sectors.Length ? MainGamePlanetData.Sectors[t.Sector].Name : "";
            cue = string.IsNullOrEmpty(name) ? "Go to sick camp" : "Sick crew: go there";
            CurrentTargetLabel = "remote sick camp " + t.Sector;
        }

        static string CueFor(Target t, string label)
        {
            bool arrow = label != null && label.StartsWith("arrow");
            if (label != null && label.StartsWith("close map for "))
                return t.Kind == Kind.ResearchCard ? "Return to Camp (M) to open Research"
                    : t.CardKey == "Outbreak Protocol" || t.CardKey == "Survey Team" ? $"Return to Camp (M) to play {t.CardKey}"
                    : $"Return to Camp (M) to build {t.CardKey}";
            if (!arrow && !string.IsNullOrEmpty(t.CustomCue)) return t.CustomCue;
            switch (t.Kind)
            {
                case Kind.HandCard:
                    if (arrow) return "Scroll to " + t.CardKey;
                    if (t.CardKey == "Outbreak Protocol") return "Play to treat illness";
                    if (t.CardKey == "Waste Recycler") return "Build Waste Recycler";
                    if (t.CardKey == "Science Lab") return "Build Science Lab";
                    if (t.CardKey == "Regolith Processor") return "Build Regolith Processor";
                    if (t.CardKey == "GHG Factory") return "Build GHG Factory";
                    if (t.CardKey == "Modular Habitat Dome") return "Build Habitat Dome";
                    return "Play " + t.CardKey;
                case Kind.ResearchCard: return arrow ? "Scroll to Research" : "Open Research";
                case Kind.ResearchNode: return "Unlock " + MainGameResearch.DisplayName(t.Node);
                case Kind.PlanetMapButton: return "Open Globe";
                case Kind.MapBuildRover: return "Build Pressurized Rover";
                case Kind.MapSector: return "Pick neighbor sector";
                case Kind.MapFound: return "Found 2nd Camp";
            }
            return "";
        }

        RectTransform Resolve(MainGameColony c, Target t)
        {
            switch (t.Kind)
            {
                case Kind.HandCard:
                case Kind.ResearchCard:
                {
                    // While the 3D Mars Globe is open and the player can now build/research on-site, point at Close map.
                    if (MainGamePlanetMapUI.IsShowing)
                    {
                        var closeRt = MainGamePlanetMapUI.Instance?.GuideCloseButton;
                        if (closeRt == null) return null;
                        CurrentTargetLabel = "close map for " + t.CardKey;
                        return closeRt;
                    }
                    if (MainGameResearchPickerUI.IsOpen) return null;
                    if (t.Kind == Kind.ResearchCard)
                    {
                        var ob = MainGameObjectiveBoxUI.GuideResearchButton;
                        if (ob != null) { CurrentTargetLabel = "objective research"; return ob; }
                    }
                    var bar = BottomBarActionsUI.GuideInstance;
                    if (bar == null || !bar.GuideHandVisible) return null;
                    if (!bar.GuideFindHandCard(t.CardKey, out var rt, out int side)) return null;
                    if (side != 0)
                    {
                        var arrow = bar.GuideScrollArrow(side);
                        if (arrow == null) return null;
                        CurrentTargetLabel = "arrow" + (side < 0 ? "<<" : ">>") + " for " + t.CardKey;
                        return arrow;
                    }
                    CurrentTargetLabel = "card " + t.CardKey;
                    return rt;
                }
                case Kind.ResearchNode:
                {
                    var p = MainGameResearchPickerUI.Instance;
                    var rt = p != null && MainGameResearchPickerUI.IsOpen ? p.GuideRowFor(t.Node) : null;
                    CurrentTargetLabel = rt != null ? "research node " + t.Node : "";
                    return rt;
                }
                case Kind.PlanetMapButton:
                {
                    if (MainGameResearchPickerUI.IsOpen) return null;
                    var rt = MainGamePlanetMapUI.Instance?.GuideOpenButton;
                    CurrentTargetLabel = rt != null ? "Planet Map button" : "";
                    return rt;
                }
                case Kind.MapBuildRover:
                {
                    var rt = MainGamePlanetMapUI.Instance?.GuideBuildRoverButton;
                    if (rt == null && t.CustomCue == "Build Hopper") rt = MainGamePlanetMapUI.Instance?.GuideBuildHopperButton;
                    CurrentTargetLabel = rt != null ? "Build pressurized rover" : "";
                    return rt;
                }
                case Kind.MapFound:
                {
                    var rt = MainGamePlanetMapUI.Instance?.GuideFoundButton;
                    CurrentTargetLabel = rt != null ? "Found camp" : "";
                    return rt;
                }
                case Kind.MapSector:
                {
                    var rt = MainGamePlanetMapUI.Instance?.GuideSectorTarget(t.Sector);
                    CurrentTargetLabel = rt != null ? "sector " + t.Sector : "";
                    return rt;
                }
                case Kind.TimeBar:
                {
                    var rt = MainGameHUD.Instance?.GuideTimelineRect;
                    if (t.CustomCue != null && t.CustomCue.StartsWith("Fast-forward"))
                    {
                        var ff = MainGameHUD.Instance?.GuideFastForwardRect;
                        if (ff != null) rt = ff;
                    }
                    CurrentTargetLabel = rt != null ? "timeline bar" : "";
                    return rt;
                }
                case Kind.AdvanceGlobe:
                {
                    if (MainGameResearchPickerUI.IsOpen) return null;
                    if (MainGamePlanetMapUI.IsShowing)
                    {
                        var globe = MainGamePlanetMapUI.Instance?.GuideGeoscapeActionButton;
                        CurrentTargetLabel = globe != null ? "geoscape action" : "";
                        return globe;
                    }
                    var adv = MainGameHUD.Instance?.GuideAdvanceTimeOnGlobeRect;
                    if (adv != null)
                    {
                        CurrentTargetLabel = "advance time on globe";
                        return adv;
                    }
                    var open = MainGamePlanetMapUI.Instance?.GuideOpenButton;
                    CurrentTargetLabel = open != null ? "Planet Map button" : "";
                    return open;
                }
                case Kind.GeoscapeAction:
                {
                    if (!MainGamePlanetMapUI.IsShowing || MainGameResearchPickerUI.IsOpen) return null;
                    var rt = MainGamePlanetMapUI.Instance?.GuideGeoscapeActionButton;
                    string lbl = "geoscape action";
                    var gc = MainGameController.Instance?.Colony;
                    if (t.CardKey == "Pressurized Rover" && gc != null && MainGamePlanetMapUI.Instance != null)
                        rt = MainGamePlanetMapUI.Instance.GuideIronScanTarget(gc, out lbl);
                    CurrentTargetLabel = rt != null ? lbl : "";
                    return rt;
                }
                case Kind.PrologueGlobe:
                {
                    var ui = MainGamePlanetMapUI.Instance;
                    RectTransform rt = t.Sector switch
                    {
                        GOpen => ui?.GuideOpenButton,
                        GPin => ui?.GuideProloguePin ?? ui?.GuideGeoscapeActionButton,
                        GRegion => ui?.GuideRegionEntry,
                        GObjective => MainGameObjectiveBoxUI.GuideActionRect,
                        GProject => int.TryParse(t.CardKey, out int pi) ? ui?.GuideProjectTarget((MainGamePlanetProject)pi) : null,
                        GAction => ui?.GuideGeoscapeActionButton,
                        GClose => ui?.GuideCloseButton,
                        GEvent => ui?.GuideEventPrimary,
                        GResume => ui?.GuideEventResume,
                        GRun => MainGameHUD.Instance?.GuideAdvanceTimeOnGlobeRect?.parent?.Find("Colony 1x Button") as RectTransform,
                        _ => null
                    };
                    CurrentTargetLabel = rt != null ? "prologue globe " + t.Sector : "";
                    return rt;
                }
                case Kind.ShipInteriorAction:
                {
                    var rt = MainGameShipView3D.GuideActionRect;
                    CurrentTargetLabel = rt != null ? "ship interior action" : "";
                    return rt;
                }
            }
            return null;
        }

        // ── Clicking the callout: switch to the right screen / view (only on the player's click) ──
        void OnCalloutClicked()
        {
            var colony = MainGameController.IsActive ? MainGameController.Instance?.Colony : null;
            if (colony == null) return;
            var t = shown;
            switch (t.Kind)
            {
                case Kind.HandCard:
                case Kind.ResearchCard:
                    if (CurrentTargetLabel.StartsWith("arrow"))
                        BottomBarActionsUI.GuideInstance?.GuideScrollToHandCard(t.CardKey);
                    else if (t.Kind == Kind.ResearchCard)
                        MainGameResearchPickerUI.Instance?.Open();
                    break;
                case Kind.ResearchNode:
                    if (!MainGameResearchPickerUI.IsOpen) MainGameResearchPickerUI.Instance?.Open();
                    break;
                case Kind.PlanetMapButton:
                    if (!MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Open();
                    break;
                case Kind.MapBuildRover:
                    if (!MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Open();
                    else MainGamePlanetMapUI.Instance?.GuidePressBuildRover();
                    break;
                case Kind.MapSector:
                case Kind.MapFound:
                    if (!MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.OpenAt(t.Sector);
                    else MainGamePlanetMapUI.OpenAt(t.Sector);
                    break;
                case Kind.ZonedPad:
                    if (MainGameZonedPlacementPads.TryGetRecommendedPadWorld(out Vector3 w))
                        PlayerInput.FlyHandCardToPlaySite(w, 1.0f);
                    break;
                case Kind.RemoteSickCamp:
                    if (string.IsNullOrEmpty(colony.WhyCannotSwitchTo(t.Sector)))
                        MainGameController.Instance.SwitchToCamp(t.Sector, out _);
                    break;
                case Kind.RemoteSiteAgeProblem:
                    // HGW-387: closed map -> open it on that site; open map -> jump straight to the site.
                    if (!MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.OpenAt(t.Sector);
                    else MainGameSiteAgeProblemUI.JumpToSite(t.Sector);
                    break;
                case Kind.SurveyMark:
                    MainGameIceMarkers.Instance?.FlyCameraToNearestSurveyTarget(pulseMarker: true);
                    break;
                case Kind.SurveyConfirm:
                {
                    var scan = MainGameDroneScan.Instance;
                    var ctrl = MainGameController.Instance;
                    if (scan != null && ctrl != null && scan.LastPaintedTileIndex >= 0
                        && ctrl.TryGetCell(scan.LastPaintedTileIndex, out var cell))
                        PlayerInput.FocusCameraOnWorldPosition(ColonyTileGrid.CellToWorldOnGround(cell) + Vector3.up * 4.85f);
                    break;
                }
                case Kind.WorldBuilding:
                    if (offscreenWorld && TryGetBuildingWorld(colony, t.Building, out Vector3 ow))
                        PlayerInput.FocusCameraOnWorldPosition(ow);
                    else if (t.Building == MainGameBuildingId.CommandPost && colony.MainGameStep == 3)
                        MainGameStarshipInteriorUI.Open();
                    else if (TryGetBuildingWorld(colony, t.Building, out Vector3 bw))
                        PlayerInput.FocusCameraOnWorldPosition(bw);
                    break;
                case Kind.TimeBar:
                    MainGameHUD.Instance?.ShowNote(new System.Collections.Generic.List<string>
                    {
                        MainGameGuidance.RunTimeHint + " " + MainGameGuidance.FastForwardHint
                    });
                    break;
                case Kind.AdvanceGlobe:
                    if (!MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Open();
                    break;
                case Kind.PrologueGlobe:
                    if (t.Sector == GOpen && !MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Open();
                    else if (t.Sector == GClose && MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Instance.Close();
                    else if (t.Sector == GProject && MainGamePlanetMapUI.IsShowing && int.TryParse(t.CardKey, out int pj)) MainGamePlanetMapUI.Instance.GuideOpenProject((MainGamePlanetProject)pj);
                    break;
            }
        }

        /// <summary>Debug/verification: same as clicking the callout pill.</summary>
        public static void DebugClickCallout() => instance?.OnCalloutClicked();

        // ── Drawing: outline sits just OUTSIDE the target so it never covers its text ──
        readonly Vector3[] corners = new Vector3[4];
        Vector2 frameBl, frameTr;

        readonly System.Collections.Generic.List<RectTransform> handRects = new();

        Rect ScreenRectOf(RectTransform target)
        {
            target.GetWorldCorners(corners);
            var srcCanvas = target.GetComponentInParent<Canvas>();
            Camera cam = srcCanvas != null && srcCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? srcCanvas.worldCamera : null;
            Vector2 bl = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 tr = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            return Rect.MinMaxRect(Mathf.Min(bl.x, tr.x), Mathf.Min(bl.y, tr.y), Mathf.Max(bl.x, tr.x), Mathf.Max(bl.y, tr.y));
        }

        void DrawWorldMarker(Vector2 screen)
        {
            // Small pulsing bracket box hovering over the recommended pad.
            float s = 34f;
            frameBl = screen + new Vector2(-s, -s * 0.55f);
            frameTr = screen + new Vector2(s, s * 0.55f);
            DrawFrame(frameBl, frameTr);
        }

        void Draw(RectTransform target)
        {
            target.GetWorldCorners(corners);
            var srcCanvas = target.GetComponentInParent<Canvas>();
            Camera cam = srcCanvas != null && srcCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? srcCanvas.worldCamera : null;
            Vector2 bl = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 tr = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            if (tr.x - bl.x < 2f || tr.y - bl.y < 2f)
            {
                frame.gameObject.SetActive(false);
                return;
            }
            frameBl = bl; frameTr = tr;
            tightFrame = target != null && target == MainGameObjectiveBoxUI.GuideActionRect;
            DrawFrame(bl, tr);
            tightFrame = false;
        }

        bool tightFrame;

        void DrawFrame(Vector2 bl, Vector2 tr)
        {
            if (!frame.gameObject.activeSelf) frame.gameObject.SetActive(true);

            float time = Time.unscaledTime;
            float pulse = 0.5f + 0.5f * Mathf.Sin(time * 5.2f);
            // Gold inner edge + cyan outer glow (never blended, so it never turns green), both pulsing.
            if (tightFrame)
            {
                // HGW-409 stage 9: a snug frame on the Objective Box button, so it never covers the labels beside it.
                float k = Mathf.Max(0.5f, Screen.height / 1080f);
                Vector2 ts = (tr - bl) + Vector2.one * (2f * k);
                frame.anchoredPosition = (bl + tr) * 0.5f;
                frame.sizeDelta = ts;
                Color te = Gold; te.a = 0.8f + 0.2f * pulse;
                Color tg = Cyan; tg.a = 0.35f + 0.4f * pulse;
                PlaceRing(edges, ts, 2.5f * k, te);
                PlaceRing(glow, ts + Vector2.one * (5f * k), 2.5f * k, tg);
                Color th = Cyan; th.a = 0.1f + 0.1f * pulse;
                PlaceRing(halo, ts + Vector2.one * (10f * k), 2f * k, th);
                float tb = Mathf.Repeat(time * 1.1f, 1f);
                Color to = Gold; to.a = 0.8f * (1f - tb) * (1f - tb) + 0.05f;
                PlaceRing(outerPulse, ts + Vector2.one * ((6f + 8f * tb) * k), 1.5f * k, to);
                return;
            }
            float pad = 4f + 3f * pulse;
            float thick = 3.5f + 1.5f * pulse;
            float glowThick = thick + 7f + 6f * pulse;

            frame.anchoredPosition = (bl + tr) * 0.5f;
            Vector2 size = (tr - bl) + new Vector2(pad, pad) * 2f;
            frame.sizeDelta = size;

            Color edgeCol = Gold; edgeCol.a = 0.8f + 0.2f * pulse;
            Color glowCol = Cyan; glowCol.a = 0.35f + 0.5f * pulse;
            PlaceRing(edges, size, thick, edgeCol);
            Vector2 glowSize = size + new Vector2(thick, thick) * 2f;
            PlaceRing(glow, glowSize, glowThick * 0.5f, glowCol);

            // Subtle wide glow halo that breathes with the pulse.
            Color haloCol = Cyan; haloCol.a = 0.08f + 0.12f * pulse;
            Vector2 haloSize = glowSize + new Vector2(glowThick, glowThick);
            PlaceRing(halo, haloSize, 9f + 4f * pulse, haloCol);

            // Unmistakable rhythmic outer pulse: a gold ring expands outward and fades, ~1 beat per second.
            float beat = Mathf.Repeat(time * 1.1f, 1f);
            float expand = 6f + 26f * beat;
            Color outCol = Gold; outCol.a = 0.9f * (1f - beat) * (1f - beat) + 0.05f;
            Vector2 outSize = haloSize + new Vector2(expand, expand) * 2f;
            PlaceRing(outerPulse, outSize, 3.5f * (1f - 0.5f * beat) + 1f, outCol);
        }

        void DrawCallout()
        {
            if (string.IsNullOrEmpty(cue)) { SetCalloutVisible(false); return; }
            SetCalloutVisible(true);
            if (calloutText.text != cue) calloutText.text = cue;
            CurrentCalloutCue = cue;

            float beat = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f);
            Color b = Gold; b.a = 0.75f + 0.25f * beat;
            calloutBorder.color = b;

            Vector2 pref = calloutText.GetPreferredValues(cue);
            float w = Mathf.Ceil(pref.x) + 28f;
            // Research rows are thin (~21 px): keep the pill inside the row so it never spills onto neighbour rows.
            bool thinRow = shown.Kind == Kind.ResearchNode && !worldTarget;
            float h = thinRow ? 24f : 34f;
            calloutText.fontSize = thinRow ? 15f : 19f;
            if (thinRow) w = Mathf.Ceil(calloutText.GetPreferredValues(cue).x) + 22f;
            callout.sizeDelta = new Vector2(w, h);

            float sw = Screen.width, sh = Screen.height;
            Vector2 c = (frameBl + frameTr) * 0.5f;
            // Clear the outer pulse ring (expands ~32 px) so the pill never sits on the pulsing frame.
            float gap = 44f;
            int side = 0; // 0 above, 1 below, 2 right, 3 left
            Vector2 pos;
            bool objResearch = !worldTarget && CurrentTargetLabel == "objective research";
            bool handTarget = !worldTarget && !objResearch && (shown.Kind == Kind.HandCard || shown.Kind == Kind.ResearchCard)
                && !(MainGamePlanetMapUI.IsShowing && MainGamePlanetMapUI.CleanGlobe);
            if (!worldTarget && MainGamePlanetMapUI.IsShowing && MainGamePlanetMapUI.CleanGlobe)
            {
                // HGW-408: keep Globe callouts in the open band above the bottom controls.
                side = 0;
                float k = sh / 1080f;
                if (c.y < sh * 0.3f) pos = new Vector2(c.x, Mathf.Max(frameTr.y + gap, 190f * k) + h * 0.5f);
                else { side = 1; pos = new Vector2(c.x, frameBl.y - gap - h * 0.5f); }
            }
            else if (!worldTarget && shown.Kind == Kind.PrologueGlobe && shown.Sector == GOpen)
            {
                // Left of OPEN GLOBE, clear of the Plan / Details / Hide UI chips above it.
                side = 3;
                pos = new Vector2(frameBl.x - gap - w * 0.5f - 26f, frameTr.y + h * 0.5f + 10f);
            }
            else if (objResearch)
            {
                side = 1;
                pos = new Vector2(c.x + w * 0.5f - 20f, frameBl.y - gap - h * 0.5f);
            }
            else if (shown.Kind == Kind.ResearchNode && !worldTarget)
            {
                // Research rows are thin and stacked: sit inside the right end of the SAME row (row text is left-aligned).
                side = 4;
                pos = new Vector2(frameTr.x - w * 0.5f - 14f, c.y);
            }
            else if (shown.Kind == Kind.TimeBar && !worldTarget)
            {
                // HGW-407 pass 2: sit in the open space right of the hand, above the DO THIS bar.
                side = 0;
                float baseY = frameTr.y;
                var hintRt = MainGameHUD.Instance?.GuideHintRect;
                if (hintRt != null) baseY = Mathf.Max(baseY, ScreenRectOf(hintRt).yMax);
                float handRight = 0f, handTop = baseY;
                var bar = BottomBarActionsUI.GuideInstance;
                if (bar != null)
                {
                    bar.GuideCollectHandRects(handRects);
                    foreach (var hr in handRects)
                    {
                        Rect rr = ScreenRectOf(hr);
                        if (rr.xMin > sw || rr.xMax < 0f) continue;
                        handRight = Mathf.Max(handRight, rr.xMax);
                        handTop = Mathf.Max(handTop, rr.yMax);
                    }
                }
                float rightLimit = sw - 360f * sh / 1080f; // Plan (G) / Details / Hide UI cluster
                float tx = handRight + 24f + w * 0.5f;
                if (tx + w * 0.5f + 30f <= rightLimit)
                    pos = new Vector2(tx, baseY + 18f + h * 0.5f);
                else
                    pos = new Vector2(Mathf.Min(sw - w * 0.5f - 40f, rightLimit - w * 0.5f), handTop + 18f + h * 0.5f);
            }
            else if (handTarget)
            {
                // Always above the hand so the pill never covers cards or the DO THIS bar.
                side = 0;
                float top = frameTr.y;
                // HGW-407 pass 3: a scroll arrow is shorter than the cards, so clear the tallest card.
                var hbar = BottomBarActionsUI.GuideInstance;
                if (hbar != null)
                {
                    hbar.GuideCollectHandRects(handRects);
                    foreach (var hr in handRects)
                    {
                        Rect rr = ScreenRectOf(hr);
                        if (rr.xMin > sw || rr.xMax < 0f || rr.yMax > sh * 0.6f) continue;
                        top = Mathf.Max(top, rr.yMax);
                    }
                }
                pos = new Vector2(c.x, top + gap + h * 0.5f);
            }
            else if (frameTr.y + gap + h + 8f <= sh - 60f)
            {
                side = 0;
                pos = new Vector2(c.x, frameTr.y + gap + h * 0.5f);
            }
            else if (frameTr.x + gap + w + 30f <= sw)
            {
                side = 2;
                pos = new Vector2(frameTr.x + gap + w * 0.5f, c.y);
            }
            else
            {
                side = 1;
                pos = new Vector2(c.x, frameBl.y - gap - h * 0.5f);
            }

            // HGW-407 pass 5: keep the callout clear of an open Globe event card.
            var banner = !worldTarget && MainGamePlanetMapUI.IsShowing ? MainGamePlanetMapUI.Instance?.GuideEventBanner : null;
            if (banner != null)
            {
                Rect br = ScreenRectOf(banner);
                Rect pill = new Rect(pos.x - w * 0.5f, pos.y - h * 0.5f, w + 26f, h);
                if (pill.Overlaps(br) || br.Contains(c))
                {
                    if (br.Contains(c) || pos.y < br.center.y) { side = 1; pos.y = Mathf.Min(pos.y, br.yMin - 14f - h * 0.5f); }
                    else { side = 0; pos.y = Mathf.Max(pos.y, br.yMax + 14f + h * 0.5f); }
                }
            }

            // HGW-407 pass 6: keep the callout off the open Globe PROJECTS panel.
            var projects = !worldTarget && MainGamePlanetMapUI.IsShowing ? MainGamePlanetMapUI.Instance?.GuideProjectsPanel : null;
            if (projects != null)
            {
                Rect pr = ScreenRectOf(projects);
                float px = Mathf.Clamp(pos.x, w * 0.5f + 8f, sw - w * 0.5f - 34f);
                if (new Rect(px - w * 0.5f, pos.y - h * 0.5f, w + 26f, h).Overlaps(pr))
                {
                    if (pr.xMax + 14f + w + 34f <= sw) pos.x = pr.xMax + 14f + w * 0.5f;
                    else pos.y = pr.yMax + 14f + h * 0.5f;
                }
            }

            // HGW-419 (Brian 2026-12-30): keep the callout off the top-centre battery readout (e.g. OUTPOST BATTERY).
            var batt = MainGameHUD.Instance != null ? MainGameHUD.Instance.GuideBatteryRect : null;
            if (batt != null)
            {
                Rect br = ScreenRectOf(batt);
                br = new Rect(br.xMin - 8f, br.yMin - 8f, br.width + 16f, br.height + 16f);
                Rect pill = new Rect(pos.x - w * 0.5f - 14f, pos.y - h * 0.5f, w + 40f, h); // include pointer + mute button
                if (pill.Overlaps(br))
                {
                    float below = br.yMin - 10f - h * 0.5f;
                    if (below - h * 0.5f > sh * 0.35f) { pos.y = below; side = 0; }
                    else if (br.xMax + 12f + w * 0.5f + 40f < sw) { pos.x = br.xMax + 12f + w * 0.5f + 14f; side = 3; }
                    else { pos.x = br.xMin - 12f - w * 0.5f; side = 2; }
                }
            }

            float muteW = 26f;
            pos.x = Mathf.Clamp(pos.x, w * 0.5f + 8f, sw - w * 0.5f - muteW - 8f);
            pos.y = Mathf.Clamp(pos.y, h * 0.5f + 8f, sh - h * 0.5f - 8f);
            callout.anchoredPosition = pos;

            // Pointer: on the pill edge facing the target.
            Vector2 pp;
            switch (side)
            {
                case 0: pp = new Vector2(shown.Kind == Kind.TimeBar ? pos.x : Mathf.Clamp(c.x, pos.x - w * 0.5f + 12f, pos.x + w * 0.5f - 12f), pos.y - h * 0.5f); break;
                case 1: pp = new Vector2(Mathf.Clamp(c.x, pos.x - w * 0.5f + 12f, pos.x + w * 0.5f - 12f), pos.y + h * 0.5f); break;
                case 2: pp = new Vector2(pos.x - w * 0.5f, pos.y); break;
                case 4: pp = pos; break; // inside the research row: no pointer needed
                default: pp = new Vector2(pos.x + w * 0.5f, pos.y); break;
            }
            pointer.rectTransform.anchoredPosition = pp;
            pointer.rectTransform.SetAsFirstSibling();
            if (pointer.enabled != (side != 4)) { pointer.enabled = side != 4; pointerInner.enabled = side != 4; }
            mute.anchoredPosition = new Vector2(pos.x + w * 0.5f + 14f, pos.y);
        }

        void PlaceRing(Image[] ring, Vector2 size, float thick, Color col)
        {
            // HGW-407 pass 5: keep every ring inside the screen edges.
            Vector2 o = frame.anchoredPosition;
            const float edge = 2f;
            float x0 = Mathf.Max(-size.x * 0.5f - thick, edge - o.x);
            float x1 = Mathf.Min(size.x * 0.5f + thick, Screen.width - edge - o.x);
            float floor = edge;
            // HGW-407 pass 6: hand-card rings stay above the colony clock bar.
            if (!worldTarget && (shown.Kind == Kind.HandCard || shown.Kind == Kind.ResearchCard) && !MainGamePlanetMapUI.IsShowing)
            {
                var clock = MainGameHUD.Instance?.GuideAdvanceTimeOnGlobeRect?.parent as RectTransform;
                if (clock != null && clock.gameObject.activeInHierarchy)
                {
                    float top = ScreenRectOf(clock).yMax;
                    if (frameBl.y >= top - 1f) floor = top;
                }
            }
            float y0 = Mathf.Max(-size.y * 0.5f - thick, floor - o.y);
            float y1 = Mathf.Min(size.y * 0.5f + thick, Screen.height - edge - o.y);
            float cx = (x0 + x1) * 0.5f, cy = (y0 + y1) * 0.5f;
            float w = Mathf.Max(0f, x1 - x0), h = Mathf.Max(0f, y1 - y0);
            // 0 left, 1 right, 2 bottom, 3 top
            Set(ring[0], new Vector2(x0 + thick * 0.5f, cy), new Vector2(thick, h), col);
            Set(ring[1], new Vector2(x1 - thick * 0.5f, cy), new Vector2(thick, h), col);
            Set(ring[2], new Vector2(cx, y0 + thick * 0.5f), new Vector2(Mathf.Max(0f, w - thick * 2f), thick), col);
            Set(ring[3], new Vector2(cx, y1 - thick * 0.5f), new Vector2(Mathf.Max(0f, w - thick * 2f), thick), col);
        }

        static void Set(Image img, Vector2 pos, Vector2 size, Color col)
        {
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            img.color = col;
        }
    }
}
