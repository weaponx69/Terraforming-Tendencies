using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using GameDevTV.RTS.MainGame;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Main menu (Brian t656u). The scene's old plain-text canvas children are hidden and a bold navy / orange arcade menu is
    /// built at runtime: starfield, planet, title, New Game / Continue / Quit, and a save-slot picker.
    /// </summary>
    public class MainMenuUI : MonoBehaviour
    {
        [Header("Legacy scene buttons (hidden, kept so the scene still references them)")]
        public Button startButton;
        public Button loadButton;
        public Button quitButton;

        [Header("Scene Settings")]
        public string gameplaySceneName = "MainGame";

        [Header("Look")]
        public TMP_FontAsset titleFont;

        const float RefW = 1920f, RefH = 1080f;

        Canvas canvas;
        RectTransform root;
        RectTransform planet;
        GameObject slotModal, confirmModal;
        Button newGameButton, continueButton, menuQuitButton;
        Sprite slantFill, slantOutline;
        TextMeshProUGUI slotTitle, slotHint, confirmText;
        readonly List<MenuButtonFx> slotCards = new();
        /// <summary>HGW-205: the slot index each card stands for (Continue can list slots past SlotCount, e.g. slot 5).</summary>
        readonly List<int> slotCardSlots = new();
        RectTransform slotListContent;
        ScrollRect slotScroll;
        Button backButton;
        bool continueMode;
        int pendingOverwrite = -1;
        // Colony Ledger "Next landing" screen (PK item 12 B-R4, built in the item 18 gaps pass).
        GameObject ledgerModal;
        TextMeshProUGUI ledgerText;
        readonly List<(Button b, TextMeshProUGUI t, MainGameLedgerPerk p)> ledgerPerkButtons = new();
        Button ledgerCapButton;
        TextMeshProUGUI ledgerCapText;
        MainGameLedgerPerk ledgerPick;
        bool ledgerCap;
        int ledgerSlot = -1;
        float planetPhase;
        Texture2D planetTex;
        Color[] planetPixels;
        MainMenuArt.PlanetSpinner planetSpinner;
        float planetPaintedPhase = -1f;
        const float PlanetSpinRate = 4f;    // degrees of longitude per second
        const float PlanetSpinStep = 1f / 30f;  // repaint at most 30 times a second

        /// <summary>True while the menu covers the game. The clock and the pause menu ignore Space / Esc meanwhile.</summary>
        public static bool IsOpen { get; private set; }

        static bool overlayMode;
        static bool reloadPending;
        const string ShowOnPlayPref = "TT_ShowMainMenuOnPlay";

        /// <summary>Overlay (inside the game scene) or standalone (the old Main-Menu scene).</summary>
        static bool InPlayScene => MainGameController.IsMainGamePlayScene();

        static bool ShowOnPlay
        {
            get
            {
#if UNITY_EDITOR
                // Automated helpers (horizontal slice tour) skip the menu for one Play run via a session-only flag (Fix #10).
                if (UnityEditor.SessionState.GetBool("TT_ShowMainMenuOnPlay_AutoSuppress", false)) return false;
                return UnityEditor.EditorPrefs.GetBool(ShowOnPlayPref, true);
#else
                return true;
#endif
            }
        }

        /// <summary>
        /// The game starts at the main menu (Brian t656u). The menu is drawn over the game scene instead of living in its own
        /// scene: the game's helpers (HUD, controller, minimap) create themselves once at startup, so a separate menu scene
        /// would leave the game scene without them. In the editor, Tools > Terraforming > Show Main Menu On Play turns this off.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoSpawn()
        {
            IsOpen = false;
            if (!InPlayScene || !ShowOnPlay || MainGameSaveSlots.SkipMenuOnBoot) return;
            Spawn();
        }

        public static void Spawn()
        {
            if (Object.FindAnyObjectByType<MainMenuUI>() != null) return;
            overlayMode = InPlayScene;
            var go = new GameObject("MainMenuOverlay");
            go.AddComponent<MainMenuUI>();
        }

        /// <summary>Back to the menu from inside a run: reload the game scene and put the menu over it.</summary>
        public static void ReloadToMenu()
        {
            // Autosave on going back to the main menu (PK item 16).
            MainGameSaveSlots.SaveNow("main menu");
            // The menu picks Continue or New Game next; until then nothing owns the slot.
            MainGameSaveSlots.RunOwnsSlot = false;
            PrepareSceneReload();
            if (!reloadPending)
            {
                reloadPending = true;
                SceneManager.sceneLoaded += OnReloaded;
            }
            GameDevTV.RTS.Utilities.TTFastBoot.ReloadActiveScene();
        }

        static void OnReloaded(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnReloaded;
            reloadPending = false;
            MainGameSaveSlots.SceneReloadPending = false;
            ReplayStartupHelpers();
            Spawn();
        }

        /// <summary>
        /// The game's helpers (controller, minimap, climate stages...) create themselves once, when the app starts. A reload
        /// destroys the scene-bound ones, so run the same startup methods again; each one only creates what is missing.
        /// </summary>
        static void ReplayStartupHelpers()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            foreach (var type in typeof(MainMenuUI).Assembly.GetTypes())
            {
                if (type == typeof(MainMenuUI)) continue;
                foreach (var method in type.GetMethods(flags))
                {
                    var attr = (RuntimeInitializeOnLoadMethodAttribute)System.Attribute.GetCustomAttribute(method, typeof(RuntimeInitializeOnLoadMethodAttribute));
                    if (attr == null || attr.loadType != RuntimeInitializeLoadType.AfterSceneLoad || method.GetParameters().Length != 0) continue;
                    try { method.Invoke(null, null); }
                    catch (System.Exception e) { Debug.LogWarning($"[MainMenuUI] Startup helper {type.Name}.{method.Name} failed on replay: {e.InnerException?.Message ?? e.Message}"); }
                }
            }
        }

        void Awake()
        {
            if (!InPlayScene) Time.timeScale = 1f;
            IsOpen = true;
            if (titleFont == null) titleFont = LoadTitleFont();
        }

        void OnDestroy() => IsOpen = false;

        static TMP_FontAsset LoadTitleFont()
        {
            // Builds can't use AssetDatabase. The font lives in Assets/Resources/Fonts & Materials so both load the same way.
            return Resources.Load<TMP_FontAsset>("Fonts & Materials/Dogfish SDF");
        }

        void Start()
        {
            // The old Main-Menu scene's Text-only UI lives under this object. Hide it, keep the object alive.
            for (int i = 0; i < transform.childCount; i++) transform.GetChild(i).gameObject.SetActive(false);
            var canvasOnSelf = GetComponent<Canvas>();
            if (canvasOnSelf != null) canvasOnSelf.enabled = false;

            var cam = Camera.main;
            if (!InPlayScene && cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = MainMenuArt.DeepNavy; }
            UiPlaythroughUtil.EnsureEventSystem();
            Build();
            RefreshContinue();
            // ?play=1 skips the menu so a WebGL check can land straight in a new run.
            if (Application.platform == RuntimePlatform.WebGLPlayer
                && (Application.absoluteURL ?? "").IndexOf("play=1", System.StringComparison.Ordinal) >= 0)
                LaunchNewNow(0);
            // Do not StartPreload here: pulling the ~150 MB resource bundle on menu open fights the first
            // paint and makes "fast boot" feel slow. EnterGameplay still preloads before MainGame.
            EventSystem.current?.SetSelectedGameObject(newGameButton != null ? newGameButton.gameObject : null);
        }

        void Update()
        {
            if (planet != null)
            {
                planetPhase += Time.unscaledDeltaTime;
                planet.anchoredPosition = new Vector2(560f, -300f + Mathf.Sin(planetPhase * 0.35f) * 10f);
                // Spin around the vertical (polar) axis by repainting the surface, instead of rolling the flat image around Z.
                if (planetSpinner != null && planetPhase - planetPaintedPhase >= PlanetSpinStep)
                {
                    planetPaintedPhase = planetPhase;
                    planetSpinner.Paint(planetTex, planetPixels, planetPhase * PlanetSpinRate);
                }
            }
            if (UnityEngine.InputSystem.Keyboard.current != null
                && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (ledgerModal != null && ledgerModal.activeSelf) ledgerModal.SetActive(false);
                else if (confirmModal != null && confirmModal.activeSelf) CloseConfirm();
                else if (slotModal != null && slotModal.activeSelf) CloseSlots();
            }
        }

        // ---- scene hooks kept for older callers -----------------------------------------------------------------

        public void StartGame() => ShowSlots(false);
        public void LoadGame() => ShowSlots(true);

        /// <summary>Browsers cannot close their own tab, so Application.Quit does nothing in a WebGL build: Quit buttons are hidden there.</summary>
        public static bool IsWebPlatform => Application.platform == RuntimePlatform.WebGLPlayer;

        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void LaunchNew(int slot)
        {
            // With Ledger Points to spend, the Next landing screen comes first.
            MainGameLedger.PendingPerk = MainGameLedgerPerk.None;
            MainGameLedger.PendingCrewCap = false;
            if (ledgerModal != null && MainGameLedger.Points >= Mathf.Min(MainGameLedger.ExtraMaterialsCost, MainGameLedger.LongerFoodCost))
            {
                ShowLedger(slot);
                return;
            }
            LaunchNewNow(slot);
        }

        void LaunchNewNow(int slot)
        {
            MainGameSaveSlots.StartNew(slot);
            EnterGame();
        }

        void BuildLedgerModal()
        {
            ledgerModal = MakeModalRoot("Next Landing Modal", 0.82f);
            var panel = MakePanel(ledgerModal.transform, new Vector2(1100f, 800f));
            var t = MakeText(panel, "Title", "NEXT LANDING", 66f, MainMenuArt.White, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.Center, true);
            Place(t.rectTransform, new Vector2(0f, 320f), new Vector2(1000f, 84f));
            ledgerText = MakeText(panel, "Body", "", 28f, MainMenuArt.Cyan, FontStyles.Bold, TextAlignmentOptions.Center, false);
            ledgerText.enableWordWrapping = true;
            Place(ledgerText.rectTransform, new Vector2(0f, 230f), new Vector2(1000f, 90f));
            var perks = new[] { MainGameLedgerPerk.ExtraMaterials, MainGameLedgerPerk.LongerFood, MainGameLedgerPerk.VeteranCrew };
            for (int i = 0; i < perks.Length; i++)
            {
                var p = perks[i];
                var b = MakeSimpleButton(panel, "Perk " + p, "", new Vector2(0f, 120f - i * 96f), new Vector2(980f, 80f), MainMenuArt.Card, MainMenuArt.White,
                    () => { ledgerPick = ledgerPick == p ? MainGameLedgerPerk.None : p; RefreshLedger(); });
                var label = b.GetComponentInChildren<TextMeshProUGUI>(true);
                label.fontSize = 30f;
                ledgerPerkButtons.Add((b, label, p));
            }
            ledgerCapButton = MakeSimpleButton(panel, "Crew Cap", "", new Vector2(0f, -176f), new Vector2(980f, 80f), MainMenuArt.Card, MainMenuArt.White,
                () => { ledgerCap = !ledgerCap; RefreshLedger(); });
            ledgerCapText = ledgerCapButton.GetComponentInChildren<TextMeshProUGUI>(true);
            ledgerCapText.fontSize = 30f;
            MakeSimpleButton(panel, "Land", "LAND", new Vector2(-215f, -310f), new Vector2(380f, 80f), MainMenuArt.Orange, MainMenuArt.DeepNavy, () =>
            {
                if (!MainGameLedger.TryChoose(ledgerPick, ledgerCap, out string why)) { ledgerText.text = why; return; }
                int s = ledgerSlot;
                ledgerModal.SetActive(false);
                if (s >= 0) LaunchNewNow(s);
            });
            MakeSimpleButton(panel, "Ledger Back", "BACK", new Vector2(215f, -310f), new Vector2(380f, 80f), MainMenuArt.Navy, MainMenuArt.White,
                () => ledgerModal.SetActive(false));
            ledgerModal.SetActive(false);
        }

        void ShowLedger(int slot)
        {
            ledgerSlot = slot;
            ledgerPick = MainGameLedgerPerk.None;
            ledgerCap = false;
            RefreshLedger();
            ledgerModal.SetActive(true);
            ledgerModal.transform.SetAsLastSibling();
        }

        void RefreshLedger()
        {
            int have = MainGameLedger.Points;
            int cost = MainGameLedger.PerkCost(ledgerPick) + (ledgerCap ? MainGameLedger.CrewCapCost : 0);
            ledgerText.text = $"Colony Ledger: {have} point{(have == 1 ? "" : "s")} from earlier colonies. Pick one starting perk and, if you like, a bigger Request crew cap. Spending {cost}.";
            foreach (var (b, t, p) in ledgerPerkButtons)
            {
                int c = MainGameLedger.PerkCost(p);
                bool on = ledgerPick == p;
                t.text = $"{(on ? "[X]" : "[  ]")}  {MainGameLedger.PerkTitle(p).ToUpperInvariant()}  ·  {c} PTS";
                b.interactable = on || c + (ledgerCap ? MainGameLedger.CrewCapCost : 0) <= have;
            }
            ledgerCapText.text = $"{(ledgerCap ? "[X]" : "[  ]")}  REQUEST CREW CAP +{MainGameLedger.CrewCapBonus}  ·  {MainGameLedger.CrewCapCost} PTS";
            ledgerCapButton.interactable = ledgerCap || MainGameLedger.PerkCost(ledgerPick) + MainGameLedger.CrewCapCost <= have;
        }

        void LaunchContinue(int slot)
        {
            if (!MainGameSaveSlots.BeginContinue(slot)) return;
            // Deposits and "?" marks were placed on this boot's seed. A save from another boot reloads the scene on its
            // own seed so pads, marks and mines line up again (PK item 16, phase 2).
            var pending = MainGameSaveSlots.PendingLoad;
            if (InPlayScene && pending != null && pending.depositSeed != 0
                && pending.depositSeed != GameDevTV.RTS.MainGame.MainGameDepositSeed.Current)
            {
                GameDevTV.RTS.MainGame.MainGameDepositSeed.PendingSeed = pending.depositSeed;
                ReloadForContinue();
                return;
            }
            // From the Boot scene the game scene is not loaded yet: place deposits on the save's seed when it loads.
            if (!InPlayScene && pending != null && pending.depositSeed != 0)
                GameDevTV.RTS.MainGame.MainGameDepositSeed.PendingSeed = pending.depositSeed;
            EnterGame();
        }

        /// <summary>Switch camps on the planet map (PK item 18): same reload as Continue, on the other camp's seed.</summary>
        public static void ReloadForCampSwitch() => ReloadForContinue();

        /// <summary>Reload the game scene for a Continue: no autosave and no menu; the controller applies the save once the board is ready.</summary>
        static void ReloadForContinue()
        {
            IsOpen = false;
            if (MainGameSaveSlots.PendingLoad != null) MainGameSaveSlots.RunOwnsSlot = false;
            PrepareSceneReload();
            SceneManager.sceneLoaded += OnReloadedForContinue;
            GameDevTV.RTS.Utilities.TTFastBoot.ReloadActiveScene();
        }

        /// <summary>
        /// Defeat screen Restart (PK item 16, phase 3): a fresh prologue in the same slot. A plain scene load would leave the
        /// game without its controller and helpers (they create themselves once at startup), so this follows the same cleanup
        /// and startup replay as Main Menu and Continue, with no menu and no autosave of the lost colony.
        /// </summary>
        public static void ReloadForRestart()
        {
            IsOpen = false;
            if (MainGameSaveSlots.IsValidSlot(MainGameSaveSlots.ActiveSlot))
                MainGameSaveSlots.StartNew(MainGameSaveSlots.ActiveSlot);
            else
                MainGameSaveSlots.PendingLoad = null;
            GameDevTV.RTS.MainGame.MainGameDepositSeed.PendingSeed = 0;
            PrepareSceneReload();
            SceneManager.sceneLoaded += OnReloadedForContinue;
            GameDevTV.RTS.Utilities.TTFastBoot.ReloadActiveScene();
        }

        /// <summary>Everything that outlives a scene load and would carry the old run into the new one.</summary>
        static void PrepareSceneReload()
        {
            // The old scene runs one more frame: it must not apply the pending Continue or autosave (Brian t259u).
            MainGameSaveSlots.SceneReloadPending = true;
            // The survey mission outlives the scene; a team still out would walk tile numbers from the old board.
            GameDevTV.RTS.MainGame.MainGameSurveyMission.Instance?.AbortForPlaytest();
            DropPersistentPlanet();
            // The game over manager and its overlay are kept across loads too; a stale "already triggered" would swallow the next defeat.
            GameDevTV.RTS.UI.GameOverUI.HideAllForNewRun();
            MainGameHUD.Instance?.HideUpgradeForReload();
            GameDevTV.RTS.Player.GameOverManager.Instance?.ResetForNewRun();
            Time.timeScale = 1f;
        }

        /// <summary>
        /// CampaignManager sits on the scene's PlanetManager and keeps it across loads, so every reload left the old planet
        /// (its pads and "?" marks) under the new one. Drop it; the reloaded scene brings its own PlanetManager and
        /// CampaignManager. The main game keeps no campaign state there.
        /// </summary>
        static void DropPersistentPlanet()
        {
            var campaign = GameDevTV.RTS.Player.CampaignManager.Instance;
            if (campaign == null) return;
            if (campaign.GetComponent<GameDevTV.RTS.Environment.PlanetGenerator>() == null) return;
            Destroy(campaign.gameObject);
        }

        /// <summary>First game-scene load from the Boot scene: same startup replay as a Continue reload.</summary>
        static void AfterBootLoad()
        {
            MainGameSaveSlots.SceneReloadPending = false;
            ReplayStartupHelpers();
        }

        static void OnReloadedForContinue(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnReloadedForContinue;
            MainGameSaveSlots.SceneReloadPending = false;
            ReplayStartupHelpers();
        }

        /// <summary>In the game scene the menu just steps aside. From the old standalone scene it loads the game scene.</summary>
        void EnterGame()
        {
            if (InPlayScene)
            {
                IsOpen = false;
                Destroy(gameObject);
                if (canvas != null) Destroy(canvas.gameObject);
            }
            else
            {
                // Web fast boot: the Boot scene menu loads the (Addressable) game scene behind a progress bar.
                IsOpen = false;
                if (canvas != null) canvas.gameObject.SetActive(false);
                GameDevTV.RTS.Utilities.TTFastBoot.EnterGameplay(gameplaySceneName, AfterBootLoad);
            }
        }

        void RefreshContinue()
        {
            if (continueButton == null) return;
            continueButton.interactable = MainGameSaveSlots.AnyUsed();
        }

        // ---- build -----------------------------------------------------------------------------------------------

        void Build()
        {
            var cgo = new GameObject("Arcade Main Menu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (overlayMode) cgo.transform.SetParent(transform, false);
            canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RefW, RefH);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            root = cgo.GetComponent<RectTransform>();

            slantFill = MainMenuArt.Slanted(512, 96, 36, 0);
            slantOutline = MainMenuArt.Slanted(512, 96, 36, 5);

            // Background
            var bg = MakeRaw(root, "Starfield", MainMenuArt.Starfield());
            Stretch(bg.rectTransform);
            bg.raycastTarget = true; // blocks clicks to the game behind the menu

            var planetImg = MakeImage(root, "Planet", MainMenuArt.Planet(), Color.white);
            planet = planetImg.rectTransform;
            planet.anchorMin = planet.anchorMax = new Vector2(0.5f, 0.5f);
            planet.sizeDelta = new Vector2(1500f, 1500f);
            planet.anchoredPosition = new Vector2(560f, -300f);
            planetImg.raycastTarget = false;
            planetTex = planetImg.sprite.texture;
            planetPixels = new Color[planetTex.width * planetTex.height];
            planetSpinner = new MainMenuArt.PlanetSpinner(planetTex.width);
            planetPaintedPhase = -1f;

            var scrim = MakeImage(root, "Scrim", MainMenuArt.SideScrim(new Color(MainMenuArt.DeepNavy.r, MainMenuArt.DeepNavy.g, MainMenuArt.DeepNavy.b, 0.94f)), Color.white);
            scrim.rectTransform.anchorMin = new Vector2(0f, 0f);
            scrim.rectTransform.anchorMax = new Vector2(0f, 1f);
            scrim.rectTransform.pivot = new Vector2(0f, 0.5f);
            scrim.rectTransform.sizeDelta = new Vector2(1350f, 0f);
            scrim.rectTransform.anchoredPosition = Vector2.zero;
            scrim.raycastTarget = false;

            // Accent bar and title
            var bar = MakeImage(root, "Accent Bar", null, MainMenuArt.Orange);
            SetLeftCenter(bar.rectTransform, new Vector2(96f, 250f), new Vector2(14f, 330f));
            bar.raycastTarget = false;

            MakeTitleLine("TERRAFORMING", 296f, MainMenuArt.White, 150f);
            MakeTitleLine("TENDENCIES", 150f, MainMenuArt.Orange, 150f);
            var tag = MakeText(root, "Tagline", "SURVIVE THE LANDING.  CHANGE THE WORLD.", 34f, MainMenuArt.Cyan, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, true);
            SetLeftCenter(tag.rectTransform, new Vector2(140f, 40f), new Vector2(1100f, 50f));
            tag.characterSpacing = 6f;

            // Buttons
            newGameButton = MakeMenuButton("New Game", "NEW GAME", new Vector2(140f, -70f), MainMenuArt.Orange, MainMenuArt.DeepNavy, () => ShowSlots(false), 0f);
            continueButton = MakeMenuButton("Continue", "CONTINUE", new Vector2(140f, -180f), MainMenuArt.Navy, MainMenuArt.White, () => ShowSlots(true), 0.08f);
            menuQuitButton = MakeMenuButton("Quit", "QUIT", new Vector2(140f, -290f), MainMenuArt.Navy, MainMenuArt.White, QuitGame, 0.16f);
            if (IsWebPlatform && menuQuitButton != null) menuQuitButton.gameObject.SetActive(false);

            var credit = MakeText(root, "Studio Credit", "HEAVENLY GAMES WORKSHOP  ·  CRAFTING HEAVENLY FUN", 22f, new Color(1f, 1f, 1f, 0.55f), FontStyles.Bold, TextAlignmentOptions.BottomLeft, true);
            credit.characterSpacing = 4f;
            var crt = credit.rectTransform;
            crt.anchorMin = crt.anchorMax = new Vector2(0f, 0f);
            crt.pivot = new Vector2(0f, 0f);
            crt.anchoredPosition = new Vector2(96f, 44f);
            crt.sizeDelta = new Vector2(1200f, 36f);

            BuildSlotModal();
            BuildConfirmModal();
            BuildLedgerModal();
        }

        void MakeTitleLine(string text, float y, Color color, float size)
        {
            var shadow = MakeText(root, text + " Shadow", text, size, MainMenuArt.DeepNavy, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.MidlineLeft, true);
            SetLeftCenter(shadow.rectTransform, new Vector2(140f + 8f, y - 8f), new Vector2(1500f, 170f));
            var glow = MakeText(root, text + " Edge", text, size, new Color(color.r, color.g, color.b, 0.35f), FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.MidlineLeft, true);
            SetLeftCenter(glow.rectTransform, new Vector2(140f + 3f, y - 3f), new Vector2(1500f, 170f));
            var main = MakeText(root, text, text, size, color, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.MidlineLeft, true);
            SetLeftCenter(main.rectTransform, new Vector2(140f, y), new Vector2(1500f, 170f));
        }

        Button MakeMenuButton(string name, string label, Vector2 pos, Color fill, Color textColor, UnityEngine.Events.UnityAction onClick, float slideDelay)
        {
            var go = new GameObject(name + " Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(MenuButtonFx));
            go.transform.SetParent(root, false);
            var rt = (RectTransform)go.transform;
            SetLeftCenter(rt, pos, new Vector2(620f, 92f));
            var img = go.GetComponent<Image>();
            img.sprite = slantFill;
            img.color = fill;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(onClick);

            var outline = MakeImage(rt, "Outline", slantOutline, MainMenuArt.Yellow);
            Stretch(outline.rectTransform);
            outline.raycastTarget = false;
            var text = MakeText(rt, "Label", label, 52f, textColor, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.MidlineLeft, true);
            Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(70f, 0f);
            text.characterSpacing = 5f;
            text.raycastTarget = false;

            var fx = go.GetComponent<MenuButtonFx>();
            fx.Init(btn, img, outline, text, fill, textColor, slideDelay, pos.x);
            return btn;
        }

        // ---- slot picker -----------------------------------------------------------------------------------------

        void BuildSlotModal()
        {
            slotModal = MakeModalRoot("Slot Modal", 0.78f);
            var panel = MakePanel(slotModal.transform, new Vector2(1060f, 760f));
            slotTitle = MakeText(panel, "Title", "CHOOSE A SAVE SLOT", 68f, MainMenuArt.White, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.Center, true);
            Place(slotTitle.rectTransform, new Vector2(0f, 300f), new Vector2(980f, 90f));
            slotHint = MakeText(panel, "Hint", "", 28f, MainMenuArt.Cyan, FontStyles.Bold, TextAlignmentOptions.Center, false);
            Place(slotHint.rectTransform, new Vector2(0f, 232f), new Vector2(980f, 40f));
            // HGW-205: cards live in a scroll list so Continue can show every saved slot (slot_4, slot_5, ...)
            // without clipping off the panel. The list is rebuilt each time the picker opens.
            var viewportGo = new GameObject("Slot List", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewportGo.transform.SetParent(panel, false);
            var viewport = (RectTransform)viewportGo.transform;
            Place(viewport, new Vector2(0f, -28f), new Vector2(1000f, 470f));
            var vpImg = viewportGo.GetComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0f);
            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewport, false);
            slotListContent = (RectTransform)contentGo.transform;
            slotListContent.anchorMin = new Vector2(0f, 1f);
            slotListContent.anchorMax = new Vector2(1f, 1f);
            slotListContent.pivot = new Vector2(0.5f, 1f);
            slotListContent.anchoredPosition = Vector2.zero;
            slotListContent.sizeDelta = new Vector2(0f, 470f);
            slotScroll = viewportGo.GetComponent<ScrollRect>();
            slotScroll.viewport = viewport;
            slotScroll.content = slotListContent;
            slotScroll.horizontal = false;
            slotScroll.vertical = true;
            slotScroll.movementType = ScrollRect.MovementType.Clamped;
            slotScroll.scrollSensitivity = 40f;
            backButton = MakeSimpleButton(panel, "Back", "BACK", new Vector2(0f, -312f), new Vector2(300f, 70f), MainMenuArt.Navy, MainMenuArt.White, CloseSlots);
            slotModal.SetActive(false);
        }

        MenuButtonFx MakeSlotCard(RectTransform parent, int slot, Vector2 pos)
        {
            var go = new GameObject("Slot " + (slot + 1), typeof(RectTransform), typeof(Image), typeof(Button), typeof(MenuButtonFx));
            go.transform.SetParent(slotListContent != null ? slotListContent : parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(960f, 126f);
            var img = go.GetComponent<Image>();
            img.sprite = slantFill;
            img.color = MainMenuArt.Card;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => OnSlotClicked(slot));
            var outline = MakeImage(rt, "Outline", slantOutline, MainMenuArt.Orange);
            Stretch(outline.rectTransform);
            outline.raycastTarget = false;

            var num = MakeText(rt, "Number", (slot + 1).ToString(), 84f, MainMenuArt.Orange, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.MidlineLeft, true);
            Place(num.rectTransform, new Vector2(-380f, 0f), new Vector2(120f, 110f));
            num.raycastTarget = false;
            var main = MakeText(rt, "Main", "", 40f, MainMenuArt.White, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, false);
            Place(main.rectTransform, new Vector2(70f, 22f), new Vector2(700f, 54f));
            main.raycastTarget = false;
            var sub = MakeText(rt, "Sub", "", 27f, new Color(1f, 1f, 1f, 0.7f), FontStyles.Normal, TextAlignmentOptions.MidlineLeft, false);
            Place(sub.rectTransform, new Vector2(70f, -26f), new Vector2(700f, 40f));
            sub.raycastTarget = false;

            var fx = go.GetComponent<MenuButtonFx>();
            fx.Init(btn, img, outline, null, MainMenuArt.Card, MainMenuArt.White, -1f, 0f);
            fx.hoverFill = new Color(0.13f, 0.27f, 0.52f, 1f);
            fx.restOutlineAlpha = 0.35f;
            return fx;
        }

        void ShowSlots(bool forContinue)
        {
            continueMode = forContinue;
            slotTitle.text = forContinue ? "CONTINUE" : "NEW GAME";
            slotHint.text = forContinue
                ? "Pick a colony to continue. It loads with the clock paused."
                : "Pick a slot to save this colony in.";
            RebuildSlotCards(forContinue);
            for (int i = 0; i < slotCards.Count; i++)
            {
                int cardSlot = slotCardSlots[i];
                var info = MainGameSaveSlots.Read(cardSlot);
                bool used = info != null;
                var texts = slotCards[i].GetComponentsInChildren<TextMeshProUGUI>(true);
                foreach (var t in texts)
                {
                    if (t.name == "Main") t.text = used
                        ? $"SLOT {cardSlot + 1}  ·  {info.colonyName.ToUpperInvariant()}"
                        : $"SLOT {cardSlot + 1}  ·  EMPTY SLOT";
                    if (t.name == "Sub") t.text = used
                        ? $"Day {info.shift * 7}  ·  {info.status}  ·  saved {MainGameSaveSlots.SavedWhen(info)}"
                        : (forContinue ? "Nothing saved here" : "Start a new colony here");
                }
                slotCards[i].button.interactable = forContinue ? used : true;
            }
            if (slotScroll != null) slotScroll.verticalNormalizedPosition = 1f;
            slotModal.SetActive(true);
            slotModal.transform.SetAsLastSibling();
            // focus the first usable card
            foreach (var c in slotCards)
                if (c.button.interactable) { EventSystem.current?.SetSelectedGameObject(c.gameObject); break; }
        }

        /// <summary>
        /// HGW-205: Continue lists every slot that has a save on disk (runs started without a menu slot land in
        /// slot_4, slot_5, ... and used to be hidden). New Game keeps slots 1..SlotCount plus any later used slot.
        /// Each card carries its own slot index, so clicking it loads or starts exactly that slot.
        /// </summary>
        void RebuildSlotCards(bool forContinue)
        {
            foreach (var c in slotCards)
                if (c != null) DestroyImmediate(c.gameObject);
            slotCards.Clear();
            slotCardSlots.Clear();

            var slots = new List<int>();
            if (forContinue)
            {
                slots.AddRange(MainGameSaveSlots.ListUsedSlots());
            }
            else
            {
                for (int i = 0; i < MainGameSaveSlots.SlotCount; i++) slots.Add(i);
                foreach (int u in MainGameSaveSlots.ListUsedSlots())
                    if (!slots.Contains(u)) slots.Add(u);
            }

            const float rowH = 142f, cardH = 126f, viewH = 470f;
            float total = Mathf.Max(viewH, slots.Count * rowH - (rowH - cardH));
            if (slotListContent != null) slotListContent.sizeDelta = new Vector2(0f, total);
            for (int i = 0; i < slots.Count; i++)
            {
                int slot = slots[i];
                var card = MakeSlotCard(null, slot, new Vector2(0f, -i * rowH));
                slotCards.Add(card);
                slotCardSlots.Add(slot);
            }
        }

        void CloseSlots()
        {
            slotModal.SetActive(false);
            RefreshContinue();
            EventSystem.current?.SetSelectedGameObject(newGameButton.gameObject);
        }

        void OnSlotClicked(int slot)
        {
            if (continueMode) { LaunchContinue(slot); return; }
            if (MainGameSaveSlots.IsUsed(slot))
            {
                pendingOverwrite = slot;
                var info = MainGameSaveSlots.Read(slot);
                confirmText.text = $"Slot {slot + 1} already holds {(info != null ? info.colonyName : "a colony")}"
                    + (info != null ? $" (day {info.shift * 7}, {info.status})" : "")
                    + ".\nStarting a new game here replaces it.";
                confirmModal.SetActive(true);
                confirmModal.transform.SetAsLastSibling();
                return;
            }
            LaunchNew(slot);
        }

        void BuildConfirmModal()
        {
            confirmModal = MakeModalRoot("Overwrite Modal", 0.6f);
            var panel = MakePanel(confirmModal.transform, new Vector2(900f, 440f));
            var t = MakeText(panel, "Title", "OVERWRITE THIS SLOT?", 60f, MainMenuArt.Yellow, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.Center, true);
            Place(t.rectTransform, new Vector2(0f, 150f), new Vector2(820f, 80f));
            confirmText = MakeText(panel, "Body", "", 32f, MainMenuArt.White, FontStyles.Normal, TextAlignmentOptions.Center, false);
            Place(confirmText.rectTransform, new Vector2(0f, 30f), new Vector2(780f, 140f));
            MakeSimpleButton(panel, "Overwrite", "OVERWRITE", new Vector2(-215f, -140f), new Vector2(380f, 80f), MainMenuArt.Red, MainMenuArt.White,
                () => { int s = pendingOverwrite; CloseConfirm(); if (s >= 0) LaunchNew(s); });
            MakeSimpleButton(panel, "Cancel", "CANCEL", new Vector2(215f, -140f), new Vector2(380f, 80f), MainMenuArt.Navy, MainMenuArt.White, CloseConfirm);
            confirmModal.SetActive(false);
        }

        void CloseConfirm()
        {
            pendingOverwrite = -1;
            confirmModal.SetActive(false);
        }

        // ---- small UI helpers ------------------------------------------------------------------------------------

        GameObject MakeModalRoot(string name, float dim)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(root, false);
            Stretch((RectTransform)go.transform);
            var img = go.GetComponent<Image>();
            img.color = new Color(MainMenuArt.DeepNavy.r, MainMenuArt.DeepNavy.g, MainMenuArt.DeepNavy.b, dim);
            return go;
        }

        RectTransform MakePanel(Transform parent, Vector2 size)
        {
            var go = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            Place(rt, Vector2.zero, size);
            go.GetComponent<Image>().color = MainMenuArt.Navy;
            var top = MakeImage(rt, "Top Bar", null, MainMenuArt.Orange);
            top.rectTransform.anchorMin = new Vector2(0f, 1f);
            top.rectTransform.anchorMax = new Vector2(1f, 1f);
            top.rectTransform.pivot = new Vector2(0.5f, 1f);
            top.rectTransform.sizeDelta = new Vector2(0f, 12f);
            top.rectTransform.anchoredPosition = Vector2.zero;
            var edge = MakeImage(rt, "Edge", slantOutline, new Color(MainMenuArt.Cyan.r, MainMenuArt.Cyan.g, MainMenuArt.Cyan.b, 0f));
            edge.raycastTarget = false;
            return rt;
        }

        Button MakeSimpleButton(RectTransform parent, string name, string label, Vector2 pos, Vector2 size, Color fill, Color textColor, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name + " Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(MenuButtonFx));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            Place(rt, pos, size);
            var img = go.GetComponent<Image>();
            img.sprite = slantFill;
            img.color = fill;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(onClick);
            var outline = MakeImage(rt, "Outline", slantOutline, MainMenuArt.Yellow);
            Stretch(outline.rectTransform);
            outline.raycastTarget = false;
            var text = MakeText(rt, "Label", label, 38f, textColor, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.Center, true);
            Stretch(text.rectTransform);
            text.raycastTarget = false;
            var simpleFx = go.GetComponent<MenuButtonFx>();
            simpleFx.Init(btn, img, outline, text, fill, textColor, -1f, 0f);
            simpleFx.restOutlineAlpha = 0.3f;
            return btn;
        }

        TextMeshProUGUI MakeText(Transform parent, string name, string text, float size, Color color, FontStyles style, TextAlignmentOptions align, bool display)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (display && titleFont != null) tmp.font = titleFont;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.color = color;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            return tmp;
        }

        static Image MakeImage(Transform parent, string name, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            return img;
        }

        static RawImage MakeRaw(Transform parent, string name, Texture tex)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);
            var raw = go.GetComponent<RawImage>();
            raw.texture = tex;
            raw.raycastTarget = false;
            return raw;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static void SetLeftCenter(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static void Place(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }
    }

    /// <summary>Hover / focus / disabled look for the menu's slanted buttons, plus an optional slide-in.</summary>
    public class MenuButtonFx : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        public Button button;
        public Color hoverFill = new Color(1f, 0.55f, 0.2f, 1f);
        public float restOutlineAlpha;
        Image fill, outline;
        TextMeshProUGUI label;
        Color baseFill, baseText;
        bool hot;
        float slideDelay = -1f, slideT, restX;
        RectTransform rt;

        public void Init(Button b, Image fillImg, Image outlineImg, TextMeshProUGUI text, Color fillColor, Color textColor, float slideInDelay, float x)
        {
            button = b; fill = fillImg; outline = outlineImg; label = text; baseFill = fillColor; baseText = textColor;
            rt = (RectTransform)transform;
            hoverFill = Color.Lerp(fillColor, Color.white, 0.18f);
            if (fillColor == MainMenuArt.Navy || fillColor == MainMenuArt.Card) hoverFill = new Color(0.13f, 0.27f, 0.52f, 1f);
            if (fillColor == MainMenuArt.Red) hoverFill = new Color32(0xFF, 0x55, 0x60, 255);
            slideDelay = slideInDelay;
            restX = x;
            if (slideDelay >= 0f) { var p = rt.anchoredPosition; p.x = restX - 700f; rt.anchoredPosition = p; }
            var c = outline.color; c.a = restOutlineAlpha; outline.color = c;
        }

        public void OnPointerEnter(PointerEventData e) { hot = true; if (button.interactable) EventSystem.current?.SetSelectedGameObject(gameObject); }
        public void OnPointerExit(PointerEventData e) { hot = false; }
        public void OnSelect(BaseEventData e) { hot = true; }
        public void OnDeselect(BaseEventData e) { hot = false; }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (slideDelay >= 0f)
            {
                slideT += dt;
                float k = Mathf.Clamp01((slideT - slideDelay) / 0.35f);
                k = 1f - Mathf.Pow(1f - k, 3f);
                var p = rt.anchoredPosition; p.x = Mathf.Lerp(restX - 700f, restX, k); rt.anchoredPosition = p;
                if (k >= 1f) { slideDelay = -1f; }
            }
            bool on = button.interactable;
            bool active = hot && on;
            Color targetFill = !on ? Color.Lerp(baseFill, MainMenuArt.DeepNavy, 0.55f) : (active ? hoverFill : baseFill);
            fill.color = Color.Lerp(fill.color, targetFill, dt * 14f);
            float targetScale = active ? 1.05f : 1f;
            transform.localScale = Vector3.Lerp(transform.localScale, new Vector3(targetScale, targetScale, 1f), dt * 14f);
            var oc = outline.color;
            oc.a = Mathf.Lerp(oc.a, active ? 1f : (on ? restOutlineAlpha : 0f), dt * 14f);
            outline.color = oc;
            if (label != null)
            {
                Color tc = on ? (active && (baseFill == MainMenuArt.Navy || baseFill == MainMenuArt.Card) ? MainMenuArt.Yellow : baseText) : new Color(baseText.r, baseText.g, baseText.b, 0.35f);
                label.color = Color.Lerp(label.color, tc, dt * 14f);
            }
        }
    }
}
