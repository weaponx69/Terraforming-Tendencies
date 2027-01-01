using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using PlayerInput = GameDevTV.RTS.Player.PlayerInput;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// PK 42D v4 UX (Brian t558u: "the screen is getting cluttered again"): while inside the Starship, outdoor-only HUD
    /// (card hand, DO THIS hint bar, camera teaching tip, colony stats/guide panel, Hide UI chip, FPS, sector Q/E) fades
    /// out and stops taking clicks; Exit / Esc restores each one exactly as it was. Banner (resources) and timeline stay.
    /// </summary>
    public static class ShipHudDeclutter
    {
        public static readonly string[] HiddenNames = { "HintBar", "CameraTeach", "ColonyStats", "ChromeChip", "FpsHud", "SectorTravelCanvas", "MainGameHandDock", "HandMoreRight", "HandMoreLeft", "WeekReportBackdrop", "WeekReport", "ColonistComplaint", "Districts Panel", "District Crowding Banner" };

        struct Saved { public CanvasGroup Group; public float Alpha; public bool Blocks, Interactable, Added; }
        static readonly List<Saved> saved = new List<Saved>();
        public static bool Active { get; private set; }

        public static int HiddenCount => saved.Count;

        static IEnumerable<GameObject> Targets()
        {
            var names = new HashSet<string>(HiddenNames);
            foreach (var rt in Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (names.Contains(rt.gameObject.name)) yield return rt.gameObject;
            foreach (var go in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (go.name == "SectorTravelCanvas") yield return go.gameObject;
            foreach (var h in Object.FindObjectsByType<GameDevTV.RTS.UI.Containers.AbilityHandUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                yield return h.gameObject;
            // HGW-416: hide the Colony build hand cards (BottomBarActionsUI and its dock container) inside the Starship cutaway.
            foreach (var b in Object.FindObjectsByType<GameDevTV.RTS.UI.Containers.BottomBarActionsUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                Transform p = b.transform.parent;
                if (p != null && p.GetComponent<RectTransform>() != null && p.GetComponent<Canvas>() == null)
                {
                    yield return p.gameObject;
                    if (p.parent != null && p.parent.GetComponent<RectTransform>() != null && p.parent.GetComponent<Canvas>() == null && p.parent.GetComponent<Image>() != null)
                        yield return p.parent.gameObject;
                }
                yield return b.gameObject;
            }
        }

        public static void Hide()
        {
            Active = true;
            foreach (var go in Targets())
            {
                bool known = false;
                foreach (var s in saved) if (s.Group != null && s.Group.gameObject == go) { known = true; break; }
                if (known) continue;
                var g = go.GetComponent<CanvasGroup>();
                bool added = g == null;
                if (added) g = go.AddComponent<CanvasGroup>();
                saved.Add(new Saved { Group = g, Alpha = g.alpha, Blocks = g.blocksRaycasts, Interactable = g.interactable, Added = added });
            }
            Enforce();
        }

        /// <summary>Re-apply each frame in case HUD code touches its own groups.</summary>
        static float nextRescan;

        public static void Enforce()
        {
            if (!Active) return;
            // HGW-419: the hand dock can be (re)built after Hide(), so pick up newly created HUD pieces and hide them too.
            if (Time.unscaledTime >= nextRescan) { nextRescan = Time.unscaledTime + 0.5f; Hide(); }
            foreach (var s in saved)
            {
                if (s.Group == null) continue;
                s.Group.alpha = 0f; s.Group.blocksRaycasts = false; s.Group.interactable = false;
                // HGW-419: the hand dock background image can stay visible even when its CanvasGroup is reset, so disable that graphic too.
                if (s.Group.gameObject.name == "MainGameHandDock")
                {
                    var img = s.Group.GetComponent<UnityEngine.UI.Image>();
                    if (img != null) img.enabled = false;
                }
            }
        }

        public static void Restore()
        {
            Active = false;
            foreach (var s in saved)
            {
                if (s.Group == null) continue;
                if (s.Group.gameObject.name == "MainGameHandDock")
                {
                    var img = s.Group.GetComponent<UnityEngine.UI.Image>();
                    if (img != null) img.enabled = true;
                }
                if (s.Added) { if (Application.isPlaying) Object.Destroy(s.Group); else Object.DestroyImmediate(s.Group); continue; }
                s.Group.alpha = s.Alpha; s.Group.blocksRaycasts = s.Blocks; s.Group.interactable = s.Interactable;
            }
            saved.Clear();
        }
    }

    /// <summary>
    /// PK 42D v4 (Brian t550u / t555u, UX pass t558u): clicking the Starship opens the 3D cutaway. A compact navy bar above
    /// the timeline carries one "what to build now and why" prompt (click it to jump to the bay) and ALL DECKS /
    /// LOWER DECK & HOLD / EXIT. Bays that can be built now glow on the floor (emerald = affordable, amber = short) and
    /// carry a small clickable badge; clicking the bay or its badge opens the build card with one primary button. The
    /// card shows only while a bay is selected. Build calls are the old map's colony calls (same costs and save state).
    /// </summary>
    public sealed class MainGameShipView3D : MonoBehaviour
    {
        public enum DeckView { AllDecks = 0, LowerAndHold = 1 }

        public static MainGameShipView3D Instance { get; private set; }
        public static bool IsOpen { get; private set; }
        public static DeckView View { get; private set; }
        public static int SelectedBay { get; private set; } = -1;
        public static int HoverBay { get; private set; } = -1;
        /// <summary>HGW-329: Enter Ship owns the camera inside the enclosed Starship (PlayerInput leaves it alone).</summary>
        public static bool DirectInteriorCameraActive => IsOpen && !TestBypass && !MainGameSpectate.IsActive && MainGameStarshipInterior.Enclosed;

        /// <summary>Test seam: lets EditMode tests open the view without a running main game / scene Starship.</summary>
        public static bool TestBypass;
        /// <summary>Test seam: colony used when no main game is running.</summary>
        public static MainGameColony TestColony;

        static readonly Color Navy = new Color32(0x0B, 0x1E, 0x3F, 235);
        static readonly Color CardNavy = new Color32(0x12, 0x2A, 0x57, 255);
        static readonly Color Orange = new Color32(0xFF, 0x6B, 0x1A, 255);
        static readonly Color Cyan = new Color32(0x00, 0xC2, 0xFF, 255);
        static readonly Color White = new Color32(0xF5, 0xF5, 0xF5, 255);
        static readonly Color Emerald = new Color32(0x14, 0xB8, 0x6A, 255);
        static readonly Color Amber = new Color32(0xD9, 0x8A, 0x1F, 255);

        GameObject canvasGo;
        RectTransform canvasRt, cardRt, badgeLayer;
        TMP_FontAsset font;
        TextMeshProUGUI title, sub, body, status, actionLabel, promptText;
        Image allBg, lowerBg, actionBg;
        Button actionBtn;
        readonly Dictionary<int, (RectTransform rt, Image bg, TextMeshProUGUI text)> badges = new();
        string lastSig = "", statusOverride;
        int lastVersion = -1, builtSelected = -2, builtHover = -2, promptBay = -1;
        float lastFar;
        /// <summary>t559u: colony camera before entering; Exit / Esc puts it back instead of staying zoomed on the hull.</summary>
        static PlayerInput.MainGameCameraPose savedColonyCamera;
        public static bool HasSavedColonyCamera => savedColonyCamera.Valid;
        public static RectTransform GuideActionRect => Instance != null && IsOpen && Instance.actionBtn != null && Instance.actionBtn.gameObject.activeInHierarchy && Instance.actionBtn.interactable ? (RectTransform)Instance.actionBtn.transform : null;

        static MainGameColony Colony => MainGameController.Instance != null ? MainGameController.Instance.Colony : TestColony;

        /// <summary>Open the 3D ship interior. False when no 3D Starship is available (caller may fall back).</summary>
        public static bool TryOpen()
        {
            if (!TestBypass)
            {
                if (!MainGameController.IsActive || !StarshipCommandPostMesh.UseStarship) return false;
                if (MainGameOutpostHub.IsOutpost || MainGameStarshipRetirement.StarshipRetired) return false;
                if (BuildingInteriorView.IsOpen) BuildingInteriorView.Close(restoreCamera: true); // HGW-168: one interior at a time
                if (MainGameSpectate.IsActive) MainGameSpectate.Exit(restoreCamera: true);
                if (!MainGameStarshipInterior.OpenCutaway(false)) return false;
                PlayerInput.CancelActivePlacement();
            }
            if (Instance == null) Instance = new GameObject(nameof(MainGameShipView3D)).AddComponent<MainGameShipView3D>(); // Awake doesn't run in edit mode
            bool wasOpen = IsOpen;
            IsOpen = true;
            if (!wasOpen)
            {
                SelectedBay = -1;
                // Open straight onto the deck the prompt points at, so the bay to build is in sight.
                StarshipBayActions.Prompt(Colony, out int target);
                View = target >= 0 && StarshipBayMap3D.TryGet(target, out var tz) && tz.Level != 1 ? DeckView.LowerAndHold : DeckView.AllDecks;
                if (!TestBypass && !MainGameSpectate.IsActive) MainGameStarshipInterior.ShowUpperDeck(View == DeckView.AllDecks);
            }
            ShipHudDeclutter.Hide();
            Instance.Show();
            if (!wasOpen && !TestBypass)
            {
                if (PlayerInput.Instance != null) savedColonyCamera = PlayerInput.Instance.CaptureMainGameCameraPose();
                Instance.FrameCamera();
            }
            return true;
        }

        /// <summary>Exit: closes the cutaway (unless ride-along is using it), restores the outdoor HUD.</summary>
        public static void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            SelectedBay = -1;
            HoverBay = -1;
            ShipHudDeclutter.Restore();
            RestoreOutsideLabels();
            if (Instance != null)
            {
                if (Instance.canvasGo != null) Instance.canvasGo.SetActive(false);
                Instance.ClearModules();
            }
            if (Instance != null) Instance.RestoreShipNearClip();
            if (!TestBypass && !MainGameSpectate.IsActive)
            {
                MainGameStarshipInterior.ShowUpperDeck(true);
                MainGameStarshipInterior.CloseCutaway();
                if (savedColonyCamera.Valid && PlayerInput.Instance != null)
                    PlayerInput.Instance.RestoreMainGameCameraPose(savedColonyCamera);
            }
            savedColonyCamera = default;
            View = DeckView.AllDecks;
        }

        public static bool ConsumeEscape()
        {
            if (!IsOpen || PauseMenuUI.IsOpen) return false;
            if (MainGameSpectate.IsActive) return false; // Esc first leaves ride-along, as before
            if (SelectedBay >= 0) { Select(-1); return true; } // first Esc closes the build card, the next leaves the ship
            Close();
            return true;
        }

        public static void SetView(DeckView v) => SetView(v, frameCamera: true);

        /// <summary>frameCamera false (t739u): a bay click / upgrade only switches which deck is shown and leaves the
        /// player's camera angle, position and zoom exactly where they are.</summary>
        static void SetView(DeckView v, bool frameCamera)
        {
            View = v;
            if (!TestBypass && !MainGameSpectate.IsActive) MainGameStarshipInterior.ShowUpperDeck(v == DeckView.AllDecks);
            if (Instance != null) Instance.RefreshBar();
            if (frameCamera && IsOpen && Instance != null && !TestBypass && !MainGameSpectate.IsActive) Instance.FrameCamera(); // t651u: each deck view frames what it is about (the hold sits low, side-on)
        }

        // ── shared build actions (identical colony calls to the old flat map) ──

        public static string ActivateBay(MainGameColony colony, int index)
        {
            if (index < 0 || index >= StarshipInteriorLayout.BayCount || colony == null) return "";
            var bay = StarshipInteriorLayout.Effective(index, colony);
            if (bay.Packed) return "<color=#FF6B1A><b>PACKED</b></color>  Clearing cargo isn't available yet";
            int q = MainGameColony.CrewQuartersForBay(index);
            if (bay.QuartersKit && q >= 0 && colony.CrewQuartersStateOf(q) == MainGameHydroRackState.ReadyToFit)
            {
                if (!colony.TryStartCrewQuartersFit(q, out string why)) return $"<color=#E63946><b>CAN'T FIT</b></color>  {why}";
                return $"<color=#FFD23F><b>FITTING</b></color>  {MainGameData.CrewQuartersMineralCost} Materials spent · {colony.CrewQuartersWeeksTotalOf(q)} crew-hours, with a Builder inside the ship";
            }
            int rack = MainGameColony.HydroRackForBay(index);
            if (bay.HydroKit && rack >= 0 && colony.HydroRackStateOf(rack) == MainGameHydroRackState.ReadyToFit)
            {
                if (!colony.TryStartHydroRackFit(rack, out string reason)) return $"<color=#E63946><b>CAN'T FIT</b></color>  {reason}";
                return $"<color=#FFD23F><b>FITTING</b></color>  {MainGameColony.HydroFitCost(rack)} Materials spent · {colony.HydroRackWeeksTotalOf(rack)} crew-hours, with a Builder inside the ship";
            }
            return MainGameStarshipInteriorUI.StatusLine(bay, colony);
        }

        public static string UpgradeBay(MainGameColony colony, int index)
        {
            int rack = MainGameColony.HydroRackForBay(index);
            if (colony == null || rack < 0) return "";
            if (!colony.TryStartHydroRackUpgrade(rack, out string reason)) return $"<color=#E63946><b>CAN'T UPGRADE</b></color>  {reason}";
            return $"<color=#FFD23F><b>UPGRADING</b></color>  {colony.HydroRackWeeksTotalOf(rack)} crew-hours, with a Builder inside the ship. The rack keeps growing meanwhile.";
        }

        /// <summary>The build card's primary button text, or null when the bay has nothing to build right now.</summary>
        public static string ActionLabel(MainGameColony colony, int index) => StarshipBayActions.ButtonText(colony, index);

        /// <summary>Select a bay (from the 3D click, its badge or the prompt). Lower-deck / hold bays switch the view so they're in sight.</summary>
        public static void Select(int index)
        {
            SelectedBay = index;
            if (index >= 0 && StarshipBayMap3D.TryGet(index, out var z))
            {
                // t739u (Brian: "when I click to upgrade on the ship, it snaps back to initial position"): picking a bay
                // (3D click, its UPGRADE badge or the prompt) no longer re-frames the camera. Only the deck toggle buttons do.
                if (z.Level != 1 && View == DeckView.AllDecks) SetView(DeckView.LowerAndHold, frameCamera: false);
                else if (z.Level == 1 && View == DeckView.LowerAndHold) SetView(DeckView.AllDecks, frameCamera: false);
            }
            if (Instance != null) { Instance.statusOverride = null; Instance.SetInfo(); }
        }

        /// <summary>The prompt line was clicked: jump to the bay it points at.</summary>
        public static void ClickPrompt()
        {
            StarshipBayActions.Prompt(Colony, out int bay);
            if (bay >= 0) Select(bay);
        }

        public static string RunAction() => RunAction(Colony, SelectedBay);

        public static string RunAction(MainGameColony colony, int index)
        {
            string s = StarshipBayActions.ActionOf(colony, index) == StarshipBayAction.Upgrade ? UpgradeBay(colony, index) : ActivateBay(colony, index);
            if (Instance != null) { Instance.lastSig = ""; Instance.statusOverride = s; Instance.SetInfo(); }
            return s;
        }

        // ── lifecycle ──

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            if (IsOpen) ShipHudDeclutter.Restore();
            IsOpen = false;
            SelectedBay = -1;
            if (canvasGo != null) { if (Application.isPlaying) Destroy(canvasGo); else DestroyImmediate(canvasGo); }
        }

        void Show()
        {
            if (canvasGo == null) BuildUi();
            canvasGo.SetActive(true);
            lastSig = "";
            RefreshBar();
            SetInfo();
            RefreshModules(true);
        }

        // HGW-329: inside-the-hull camera for the enclosed Enter Ship view.
        Vector3 shipEye;          // interior-local metres
        float shipYawDeg, shipPitchDeg;
        bool shipLookDrag;
        DeckView shipEyeView = (DeckView)(-1);
        float savedShipNear = -1f;

        void PlaceInsideEye()
        {
            var me = MainGameStarshipInterior.Current;
            if (me == null) return;
            if (View == DeckView.LowerAndHold)
            {
                // In the hold aisle looking forward along the ship, bunk rooms and stores either side.
                shipEye = new Vector3(-8.5f, StarshipBayMap3D.HoldFloorY + 1.45f, 0.4f * me.Far);
                shipPitchDeg = 4f;
            }
            else
            {
                // Aft end of the upper deck corridor looking forward toward the Flight Deck.
                shipEye = new Vector3(-17.5f, StarshipInteriorDeck.UpperY + 1.6f, 0f);
                shipPitchDeg = 6f;
            }
            shipYawDeg = 90f; // interior-local +X (forward along the hull)
            shipEyeView = View;
            var cam = PlayerInput.Instance != null ? PlayerInput.Instance.GameplayCamera : Camera.main;
            if (cam != null && savedShipNear < 0f) { savedShipNear = cam.nearClipPlane; cam.nearClipPlane = Mathf.Min(cam.nearClipPlane, MainGameSpectate.FpNearClip); }
        }

        void RestoreShipNearClip()
        {
            if (savedShipNear < 0f) return;
            var cam = PlayerInput.Instance != null ? PlayerInput.Instance.GameplayCamera : Camera.main;
            if (cam != null) cam.nearClipPlane = savedShipNear;
            savedShipNear = -1f;
        }

        void ApplyInsideCamera()
        {
            var me = MainGameStarshipInterior.Current;
            var cam = PlayerInput.Instance != null ? PlayerInput.Instance.GameplayCamera : Camera.main;
            if (me == null || cam == null) return;
            if (shipEyeView != View) PlaceInsideEye();
            Quaternion rot = me.Root.rotation * Quaternion.Euler(shipPitchDeg, shipYawDeg, 0f);
            cam.transform.SetPositionAndRotation(me.ClampCameraInsideWorld(me.ToWorld(shipEye)), rot);
        }

        void TickInsideCamera()
        {
            if (!DirectInteriorCameraActive) return;
            var me = MainGameStarshipInterior.Current;
            if (me == null || PauseMenuUI.IsOpen || MainMenuUI.IsOpen) return;
            if (shipEyeView != View) PlaceInsideEye();
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject())) shipLookDrag = true;
                else if (!mouse.rightButton.isPressed) shipLookDrag = false;
                if (shipLookDrag)
                {
                    Vector2 d = mouse.delta.ReadValue();
                    shipYawDeg = Mathf.Repeat(shipYawDeg + d.x * 0.22f, 360f);
                    shipPitchDeg = Mathf.Clamp(shipPitchDeg - d.y * 0.22f, -55f, 65f);
                }
            }
            if (kb != null)
            {
                float yawIn = (kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f);
                if (Mathf.Abs(yawIn) > 0.01f) shipYawDeg = Mathf.Repeat(shipYawDeg + yawIn * 85f * dt, 360f);
                float fwd = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
                float str = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
                if (Mathf.Abs(fwd) > 0.01f || Mathf.Abs(str) > 0.01f)
                {
                    float rad = shipYawDeg * Mathf.Deg2Rad;
                    Vector3 f = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                    Vector3 r = new Vector3(Mathf.Cos(rad), 0f, -Mathf.Sin(rad));
                    Vector3 mv = (f * fwd + r * str).normalized * (3f * dt);
                    Vector3 next = shipEye + mv;
                    next.x = Mathf.Clamp(next.x, -19.5f, 8.5f);
                    next.z = Mathf.Clamp(next.z, -1.6f, 1.6f);
                    shipEye = next;
                }
            }
            ApplyInsideCamera();
        }

        void FrameCamera()
        {
            var me = MainGameStarshipInterior.Current;
            var pi = PlayerInput.Instance;
            if (me == null || pi == null) return;
            if (MainGameStarshipInterior.Enclosed)
            {
                // HGW-329: the hull is closed, so frame from inside the cabin instead of outside the steel skin.
                shipEyeView = (DeckView)(-1);
                PlaceInsideEye();
                ApplyInsideCamera();
                return;
            }
            if (View == DeckView.LowerAndHold)
            {
                // Brian t651u: the hold sits under the lower deck slab, so look at it side-on and low, in the clear area above the bottom bar.
                // Close on the bunk rooms when one is selected / is what the prompt points at; otherwise wide enough to keep Hydroponics in shot.
                // HGW-407: the bunk close-up cropped the hull and left empty ground, so the lower deck always uses the wide view.
                float fx = HoldFrameX, zoom = HoldFrameZoom, mid = -3.75f;
                // The crew lift cage stands on one side of the hull and would hide the middle bunk room, so look from the other side.
                Vector3 across = me.transform.TransformDirection(Vector3.forward);
                var cage = GameObject.Find(StarshipCommandPostMesh.CrewLiftCageName);
                if (cage != null)
                {
                    if (Vector3.Dot(cage.transform.position - me.transform.position, across) < 0f) across = -across; // camera sits at -heading, so the heading points toward the cage side
                }
                else
                {
                    Vector3 now = pi.GameplayCamera != null ? pi.GameplayCamera.transform.forward : across;
                    if (Vector3.Dot(now, across) < 0f) across = -across;
                }
                // Keep the bunk rooms clear of the build card on the right whichever way the ship faces (screen-right is +x or -x).
                bool rightIsPlusX = Vector3.Dot(Vector3.Cross(Vector3.up, across), me.transform.TransformDirection(Vector3.right)) > 0f;
                if (!rightIsPlusX) fx = 2f * mid - fx;
                pi.FrameMainGameShipView(me.ToWorld(new Vector3(fx, HoldFrameY, 0.5f * me.Far)), zoom, HoldFrameElevationDeg, across, true);
                return;
            }
            // Tactical heading over the ship's middle, then a close cutaway zoom: whole hull, both decks and the hold readable.
            // PK 55: FrameMainGameStartOnCamp early-returns once the player has moved the camera, so clicking the
            // Starship only zoomed in place. Centre on the hull directly, like the deck views do.
            // HGW-407: pull back and aim a little above the hull so the top of the ship is not cropped under the top HUD.
            Vector3 allFocus = me.ToWorld(new Vector3(-4f, StarshipInteriorDeck.LowerY, 0f));
            var allCam = pi.GameplayCamera != null ? pi.GameplayCamera : Camera.main;
            if (allCam != null)
            {
                Vector3 up = allCam.transform.up;
                up.y = 0f; // screen-up projected on the ground: moving the focus that way slides the ship down the screen
                if (up.sqrMagnitude > 0.01f) allFocus += up.normalized * 7f;
            }
            pi.SpectateSetFocus(allFocus + Vector3.up * 3f);
            pi.PlaytestSetZoomDistance(118f);
            pi.ClearMainGameLookPitch();
        }

        // HGW-407 (Brian 2026-12-29): the old 5 degree side-on hold view looked into the dark hull side / past the HESCO
        // barriers, so the lower deck read as a dark wall with floating buttons. Look down into the open cutaway instead.
        const float HoldFrameX = -5.5f, HoldFrameY = 0.3f, HoldFrameZoom = 96f, HoldFrameElevationDeg = 38f;

        void LateUpdate() => TickInsideCamera();

        // HGW-407: outdoor map labels (deposit names such as "Minerals", survey ? marks) must not bleed into the ship view.
        static readonly List<GameObject> hiddenOutsideLabels = new List<GameObject>();
        static float nextOutsideLabelScan;

        static void HideOutsideLabels()
        {
            if (Time.unscaledTime < nextOutsideLabelScan) return;
            nextOutsideLabelScan = Time.unscaledTime + 0.5f;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (t == null || !t.gameObject.activeSelf) continue;
                string n = t.gameObject.name;
                if (n != "DepositLabel" && !n.StartsWith("QuestionMark_", System.StringComparison.Ordinal)) continue;
                t.gameObject.SetActive(false);
                hiddenOutsideLabels.Add(t.gameObject);
            }
        }

        static void RestoreOutsideLabels()
        {
            foreach (var go in hiddenOutsideLabels)
                if (go != null) go.SetActive(true);
            hiddenOutsideLabels.Clear();
            nextOutsideLabelScan = 0f;
        }

        void Update()
        {
            if (!IsOpen || TestBypass) return;
            if (!MainGameController.IsActive || MainMenuUI.IsOpen) { Close(); return; }
            if (MainGameOutpostHub.IsOutpost || MainGameStarshipRetirement.StarshipRetired) { Close(); return; } // Outpost or retired HQ: no Starship
            if (!MainGameStarshipInterior.IsOpen) MainGameStarshipInterior.OpenCutaway(false);
            if (!MainGameSpectate.IsActive) MainGameStarshipInterior.ShowUpperDeck(View == DeckView.AllDecks);
            ShipHudDeclutter.Enforce();
            HideOutsideLabels();
            HandlePointer();
            RefreshModules(false);
            RefreshBadges();
        }

        void HandlePointer()
        {
            var mouse = Mouse.current;
            HoverBay = -1;
            if (mouse == null || MainGameSpectate.IsActive) return;
            if (UiPlaythroughUtil.PointerBlocksWorldInteraction()) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            var me = MainGameStarshipInterior.Current;
            var pi = PlayerInput.Instance;
            var cam = pi != null ? pi.GameplayCamera : Camera.main;
            if (me == null || cam == null) return;
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            Vector3 o = me.ToShip(ray.origin), d = me.Root.InverseTransformDirection(ray.direction);
            int hit = StarshipBayMap3D.Pick(o, d.normalized, MainGameStarshipInterior.UpperDeckShown && View == DeckView.AllDecks);
            HoverBay = hit;
            if (hit >= 0 && mouse.leftButton.wasPressedThisFrame) Select(hit);
        }

        void RefreshModules(bool force)
        {
            var colony = Colony;
            string sig = StarshipBayModules3D.Signature(colony);
            bool stateChanged = sig != lastSig;
            if (stateChanged) { lastSig = sig; SetInfo(); }
            var me = MainGameStarshipInterior.Current;
            if (me == null) return;
            if (!force && !stateChanged && me.Version == lastVersion && Mathf.Approximately(me.Far, lastFar) && builtSelected == SelectedBay && builtHover == HoverBay) return;
            lastVersion = me.Version; lastFar = me.Far; builtSelected = SelectedBay; builtHover = HoverBay;
            StarshipBayModules3D.Build(me.LowerRoot, me.UpperRoot, colony, me.Far, SelectedBay, HoverBay);
        }

        void ClearModules()
        {
            var me = MainGameStarshipInterior.Current;
            if (me == null) return;
            builtSelected = -2;
            lastSig = null;
            if (MainGameStarshipInterior.IsOpen)
            {
                me.RefreshBayModules(true);
                return;
            }
            StarshipBayModules3D.Clear(me.LowerRoot);
            StarshipBayModules3D.Clear(me.UpperRoot);
        }

        // ── badges ──

        /// <summary>Bays that get a floating badge now (actionable only, so locked / packed bays stay clean).</summary>
        public static List<int> BadgeBays(MainGameColony colony)
        {
            var list = new List<int>();
            for (int i = 0; i < StarshipInteriorLayout.BayCount; i++)
                if (StarshipBayActions.ActionOf(colony, i) != StarshipBayAction.None) list.Add(i);
            return list;
        }

        void RefreshBadges()
        {
            var colony = Colony;
            var me = MainGameStarshipInterior.Current;
            var pi = PlayerInput.Instance;
            var cam = pi != null ? pi.GameplayCamera : Camera.main;
            var want = BadgeBays(colony);
            foreach (var kv in badges) kv.Value.rt.gameObject.SetActive(false);
            shownBadges.Clear();
            if (me == null || cam == null || MainGameSpectate.IsActive) return;
            foreach (int bay in want)
            {
                StarshipBayMap3D.TryGet(bay, out var z);
                if ((z.Level == 1) != (View == DeckView.AllDecks)) continue; // badges only for the deck in view: no pile-ups
                Vector3 top = new Vector3(z.CenterX, StarshipBayMap3D.FloorY(z.Level) + StarshipBayMap3D.Height(z.Level) * 0.6f, 0.3f * me.Far);
                Vector3 sp = cam.WorldToScreenPoint(me.ToWorld(top));
                if (sp.z <= 0f) continue;
                var b = Badge(bay);
                b.rt.gameObject.SetActive(true);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, sp, null, out Vector2 local);
                if (local.y < -canvasRt.rect.height * 0.5f + 215f) { b.rt.gameObject.SetActive(false); continue; } // never over the ship bar
                b.rt.anchoredPosition = local;
                bool ok = StarshipBayActions.Affordable(colony, bay);
                b.bg.color = bay == SelectedBay ? Orange : ok ? Emerald : Amber;
                b.text.text = StarshipBayActions.BadgeText(colony, bay);
                shownBadges.Add(b.rt);
            }
            SeparateBadges();
        }

        readonly List<RectTransform> shownBadges = new List<RectTransform>();

        /// <summary>HGW-195: neighbouring bays (e.g. the two Hydroponics bays on the right of the lower deck) can project
        /// close together; nudge overlapping badges apart sideways, then stack any that still overlap.</summary>
        void SeparateBadges()
        {
            const float gap = 12f;
            shownBadges.Sort((a, b) => a.anchoredPosition.x.CompareTo(b.anchoredPosition.x));
            float halfW = canvasRt.rect.width * 0.5f;
            // HGW-407: a tight row of bays staggers every other badge one row up so labels never run together.
            int row = 0;
            for (int i = 1; i < shownBadges.Count; i++)
            {
                var prev = shownBadges[i - 1]; var cur = shownBadges[i];
                float need = (prev.rect.width + cur.rect.width) * 0.5f + gap;
                Vector2 pp = prev.anchoredPosition, cp = cur.anchoredPosition;
                float prevBase = row == 1 ? pp.y - (cur.rect.height + 6f) : pp.y;
                if (cp.x - pp.x < need && Mathf.Abs(cp.y - prevBase) < cur.rect.height + 6f)
                {
                    row = 1 - row;
                    cur.anchoredPosition = new Vector2(cp.x, prevBase + (row == 1 ? cur.rect.height + 6f : 0f));
                }
                else row = 0;
            }
            for (int pass = 0; pass < 6; pass++)
            for (int i = 0; i < shownBadges.Count; i++)
                for (int j = i + 1; j < shownBadges.Count; j++)
                {
                    var a = shownBadges[i]; var c = shownBadges[j];
                    Vector2 pa = a.anchoredPosition, pc = c.anchoredPosition;
                    float needX = (a.rect.width + c.rect.width) * 0.5f + gap;
                    float needY = (a.rect.height + c.rect.height) * 0.5f + 4f;
                    float dx = pc.x - pa.x, dy = Mathf.Abs(pc.y - pa.y);
                    if (dx >= needX || dy >= needY) continue;
                    float push = needX - dx;
                    float leftRoom = pa.x - a.rect.width * 0.5f + halfW;
                    float rightRoom = halfW - (pc.x + c.rect.width * 0.5f);
                    if (leftRoom + rightRoom >= push)
                    {
                        float pl = Mathf.Min(push * 0.5f + Mathf.Max(0f, push * 0.5f - rightRoom), leftRoom);
                        float pr = push - pl;
                        a.anchoredPosition = new Vector2(pa.x - pl, pa.y);
                        c.anchoredPosition = new Vector2(pc.x + pr, pc.y);
                    }
                    else
                    {
                        c.anchoredPosition = new Vector2(pc.x, pa.y + needY);
                    }
                }
        }

        (RectTransform rt, Image bg, TextMeshProUGUI text) Badge(int bay)
        {
            if (badges.TryGetValue(bay, out var b)) return b;
            var rt = Panel("Badge_" + bay, badgeLayer, Emerald, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-92, -15), new Vector2(92, 15));
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = rt.GetComponent<Image>();
            int captured = bay;
            btn.onClick.AddListener(() => Select(captured));
            var t = Text("Label", rt, "", 15, White, Vector2.zero, Vector2.one, TextAlignmentOptions.Center);
            t.fontStyle = FontStyles.Bold;
            b = (rt, rt.GetComponent<Image>(), t);
            badges[bay] = b;
            return b;
        }

        // ── UI ──

        void RefreshBar()
        {
            if (allBg == null) return;
            allBg.color = View == DeckView.AllDecks ? Orange : CardNavy;
            lowerBg.color = View == DeckView.LowerAndHold ? Orange : CardNavy;
            RefreshPrompt();
        }

        void RefreshPrompt()
        {
            if (promptText == null) return;
            string prompt = StarshipBayActions.Prompt(Colony, out promptBay);
            if (promptBay >= 0 && View == DeckView.AllDecks && StarshipBayMap3D.TryGet(promptBay, out var pz) && pz.Level != 1)
                prompt = prompt.Replace("click the glowing bay", "open LOWER DECK & HOLD").Replace("click the rack", "open LOWER DECK & HOLD");
            promptText.text = promptBay >= 0 ? "<color=#3DF08C>></color> " + prompt : prompt;
        }

        /// <summary>Current prompt line (tests / diagnostics).</summary>
        public static string PromptLine => Instance != null && Instance.promptText != null ? Instance.promptText.text : "";
        public static bool CardVisible => Instance != null && Instance.cardRt != null && Instance.cardRt.gameObject.activeSelf;

        void SetInfo()
        {
            if (title == null) return;
            var colony = Colony;
            RefreshPrompt();
            int index = SelectedBay;
            cardRt.gameObject.SetActive(index >= 0);
            if (index < 0) return;
            var bay = StarshipInteriorLayout.Effective(index, colony);
            StarshipBayMap3D.TryGet(index, out var z);
            title.text = bay.Name.ToUpperInvariant();
            sub.text = $"{z.Where} · {bay.Sub}";
            body.text = bay.Description;
            // The start-of-fit message stays only while this Crew Quarters bay is still being fitted;
            // once the fitting finishes, the panel shows the bay's own finished status.
            int doneQ = MainGameColony.CrewQuartersForBay(index);
            if (statusOverride != null && doneQ >= 0 && colony != null
                && colony.CrewQuartersStateOf(doneQ) == MainGameHydroRackState.Complete)
                statusOverride = null;
            status.text = statusOverride ?? MainGameStarshipInteriorUI.StatusLine(bay, colony);
            string label = ActionLabel(colony, index);
            actionBtn.gameObject.SetActive(label != null);
            if (label != null)
            {
                actionLabel.text = label;
                actionBg.color = StarshipBayActions.Affordable(colony, index) ? Emerald : Amber;
            }
        }

        void BuildUi()
        {
            font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            canvasGo = new GameObject("ShipView3DCanvas");
            if (Application.isPlaying) DontDestroyOnLoad(canvasGo);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            canvasRt = (RectTransform)canvasGo.transform;

            var layer = new GameObject("Badges", typeof(RectTransform));
            badgeLayer = (RectTransform)layer.transform;
            badgeLayer.SetParent(canvasGo.transform, false);
            badgeLayer.anchorMin = Vector2.zero; badgeLayer.anchorMax = Vector2.one; badgeLayer.offsetMin = badgeLayer.offsetMax = Vector2.zero;

            // One compact ship bar above the timeline: prompt row + deck toggle / Exit row.
            var bar = Panel("ShipBar", canvasGo.transform, Navy, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-520, 96), new Vector2(520, 196));
            var promptRt = Panel("Prompt", bar, new Color(0, 0, 0, 0), new Vector2(0, 0.52f), new Vector2(1, 1), new Vector2(10, 0), new Vector2(-10, -4));
            var pb = promptRt.gameObject.AddComponent<Button>();
            pb.targetGraphic = promptRt.GetComponent<Image>();
            pb.onClick.AddListener(ClickPrompt);
            promptText = Text("PromptText", promptRt, "", 21, White, Vector2.zero, Vector2.one, TextAlignmentOptions.Center);
            promptText.fontStyle = FontStyles.Bold;
            var row = Panel("Row", bar, new Color(0, 0, 0, 0), new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(8, 6), new Vector2(-8, 0));
            row.GetComponent<Image>().raycastTarget = false;
            Text("BarTitle", row, "INSIDE THE STARSHIP", 18, Cyan, new Vector2(0, 0), new Vector2(0.27f, 1), TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
            allBg = BarButton(row, "ALL DECKS", 0.28f, 0.5f, () => SetView(DeckView.AllDecks));
            lowerBg = BarButton(row, "LOWER DECK & HOLD", 0.51f, 0.79f, () => SetView(DeckView.LowerAndHold));
            BarButton(row, "EXIT (Esc)", 0.8f, 1f, Close).color = new Color32(0xE6, 0x39, 0x46, 255);

            // Build card, right side, only while a bay is selected.
            cardRt = Panel("BayCard", canvasGo.transform, Navy, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-450, -190), new Vector2(-24, 230));
            var accent = Panel("Accent", cardRt, Cyan, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -6), new Vector2(0, 0));
            accent.GetComponent<Image>().raycastTarget = false;
            title = Text("Title", cardRt, "", 26, White, new Vector2(0, 1), new Vector2(1, 1), TextAlignmentOptions.TopLeft, new Vector2(16, -50), new Vector2(-44, -12));
            var x = Panel("Close", cardRt, CardNavy, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-40, -44), new Vector2(-8, -12));
            var xb = x.gameObject.AddComponent<Button>(); xb.targetGraphic = x.GetComponent<Image>(); xb.onClick.AddListener(() => Select(-1));
            Text("X", x, "X", 18, White, Vector2.zero, Vector2.one, TextAlignmentOptions.Center);
            sub = Text("Sub", cardRt, "", 16, new Color32(0x6F, 0xB8, 0xFF, 255), new Vector2(0, 1), new Vector2(1, 1), TextAlignmentOptions.TopLeft, new Vector2(16, -96), new Vector2(-16, -52));
            body = Text("Body", cardRt, "", 15, White, new Vector2(0, 0), new Vector2(1, 1), TextAlignmentOptions.TopLeft, new Vector2(16, 150), new Vector2(-16, -100));
            status = Text("Status", cardRt, "", 15, White, new Vector2(0, 0), new Vector2(1, 0), TextAlignmentOptions.TopLeft, new Vector2(16, 98), new Vector2(-16, 148));
            var btnRt = Panel("ActionButton", cardRt, Emerald, new Vector2(0, 0), new Vector2(1, 0), new Vector2(16, 14), new Vector2(-16, 90));
            actionBg = btnRt.GetComponent<Image>();
            actionBtn = btnRt.gameObject.AddComponent<Button>();
            actionBtn.targetGraphic = actionBg;
            actionBtn.onClick.AddListener(() => RunAction());
            actionLabel = Text("Label", btnRt, "", 19, White, Vector2.zero, Vector2.one, TextAlignmentOptions.Center);
            actionLabel.fontStyle = FontStyles.Bold;
            cardRt.gameObject.SetActive(false);
            if (FindFirstObjectByType<EventSystem>() == null && Application.isPlaying)
                new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
        }

        Image BarButton(RectTransform bar, string label, float a0, float a1, UnityEngine.Events.UnityAction onClick)
        {
            var rt = Panel("Btn_" + label, bar, CardNavy, new Vector2(a0, 0.08f), new Vector2(a1, 0.95f), Vector2.zero, Vector2.zero);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = rt.GetComponent<Image>();
            b.onClick.AddListener(onClick);
            Text("Label", rt, label, 17, White, Vector2.zero, Vector2.one, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
            return rt.GetComponent<Image>();
        }

        static RectTransform Panel(string name, Transform parent, Color c, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.offsetMin = offMin; rt.offsetMax = offMax;
            go.GetComponent<Image>().color = c;
            return rt;
        }

        TextMeshProUGUI Text(string name, Transform parent, string s, float size, Color c, Vector2 aMin, Vector2 aMax, TextAlignmentOptions align,
            Vector2 offMin = default, Vector2 offMax = default)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.offsetMin = offMin; rt.offsetMax = offMax;
            var t = go.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = s; t.fontSize = size; t.color = c; t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            return t;
        }
    }
}
