using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Audio;
using GameDevTV.RTS.MainGame;

namespace GameDevTV.RTS.UI
{
    public class PauseMenuUI : MonoBehaviour
    {
        public GameObject menuPanel;
        public GameObject slotPanel; // New: Panel to select slots
        public Button resumeButton;
        public Button saveButton;
        public Button loadButton;
        public Button quitButton;

        public bool IsPauseMenuVisible =>
            (menuPanel != null && menuPanel.activeInHierarchy) ||
            (slotPanel != null && slotPanel.activeInHierarchy);

        // Slot buttons
        public Button slot1Button;
        public Button slot2Button;
        public Button slot3Button;
        public Button backButton;

        private bool isPaused = false;

        /// <summary>True while the pause menu is open. Space must not resume the clock behind it.</summary>
        public static bool IsOpen { get; private set; }

        /// <summary>True when the open menu froze a running clock (plays made from it are still free).</summary>
        public static bool OpenedWhileRunning { get; private set; }

        void OnDisable() { IsOpen = false; OpenedWhileRunning = false; }
        private bool isSaving = false; // Track if we are saving or loading
        private Slider musicSlider;
        private Slider sfxSlider;

        /// <summary>When MainGame runs, Esc only freezes via <see cref="MainGameTimeLapse"/> — not raw timeScale.</summary>
        bool mainGamePausedForThisMenu;

        /// <summary>True when Research card opened pause for a project pick.</summary>
        bool researchPickPending;
        Transform researchLadderRoot;
        readonly List<TextMeshProUGUI> researchRowLabels = new();
        readonly List<Button> researchRowButtons = new();
        readonly List<MainGameResearchId> researchRowIds = new();
        TextMeshProUGUI researchHeaderLabel;
        TextMeshProUGUI researchHintLabel;

        private void Awake()
        {
            // The Menu button is saved inactive so it does not sit on screen before Play.
            foreach (var candidate in Object.FindObjectsByType<Button>(FindObjectsInactive.Include))
            {
                if (candidate == null || candidate.gameObject.name != "Menu Button") continue;
                candidate.gameObject.SetActive(true);
                candidate.onClick.RemoveListener(TogglePause);
                candidate.onClick.AddListener(TogglePause);
                break;
            }
        }

        private void Start()
        {
            if (menuPanel != null) menuPanel.SetActive(false);
            if (slotPanel != null) slotPanel.SetActive(false);

            if (resumeButton != null)
            {
                resumeButton.onClick.RemoveListener(TogglePause);
                resumeButton.onClick.AddListener(TogglePause);
            }
            if (saveButton != null)
            {
                saveButton.onClick.RemoveListener(OnSaveClicked);
                saveButton.onClick.AddListener(OnSaveClicked);
            }
            if (loadButton != null)
            {
                loadButton.onClick.RemoveListener(OnLoadClicked);
                loadButton.onClick.AddListener(OnLoadClicked);
            }
            if (quitButton != null)
            {
                quitButton.onClick.RemoveListener(QuitGame);
                quitButton.onClick.AddListener(QuitGame);
                if (MainMenuUI.IsWebPlatform) quitButton.gameObject.SetActive(false); // no Quit in the browser
            }

            // Slot button setup
            if (slot1Button != null) slot1Button.onClick.AddListener(() => SelectSlot(1));
            if (slot2Button != null) slot2Button.onClick.AddListener(() => SelectSlot(2));
            if (slot3Button != null) slot3Button.onClick.AddListener(() => SelectSlot(3));
            if (backButton != null) backButton.onClick.AddListener(CloseSlotPanel);

            EnsureVolumeControls();
        }

        private void Update()
        {
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (PlayerInput.PlacementGhostActive || MainMenuUI.IsOpen) return;
                // PK item 30 (a): Esc closes the Starship cutaway first; the next Esc behaves as usual.
                if (BuildingInteriorView.ConsumeEscape()) return; // HGW-168: Esc leaves a building cutaway first
                if (MainGameStarshipInteriorUI.ConsumeEscape()) return;
                // PK item 28: Esc while riding along returns to the map instead of opening the menu.
                if (MainGameSpectate.ConsumeEscape()) return;
                TogglePause();
            }
        }

        public void TogglePause()
        {
            var clock = MainGameTimeLapse.Instance;
            bool mainGame = MainGameController.IsActive && clock != null && !clock.RunEnded;

            isPaused = !isPaused;
            IsOpen = isPaused;

            // Build sliders when opening — catches late UI / domain reload cases.
            if (isPaused)
            {
                // The optional extras must never stop the menu from opening: an exception here used to leave
                // isPaused flipped with the panel hidden, so the next Esc/Menu click just "closed" a menu that never showed.
                try
                {
                    EnsureVolumeControls();
                    // Brian t259u: no research list on the pause menu. The Research card opens the HUD research picker.
                    SetResearchLadderVisible(false);
                }
                catch (System.Exception e)
                {
                    Debug.LogException(e);
                }
            }
            else
            {
                researchPickPending = false;
                SetResearchLadderVisible(false);
            }

            if (menuPanel != null)
                menuPanel.SetActive(isPaused);

            if (!isPaused && slotPanel != null)
                slotPanel.SetActive(false);

            if (mainGame)
            {
                if (isPaused)
                {
                    // Autosave on opening the pause menu (PK item 16). A failed save must not block the menu or the pause.
                    try { MainGameSaveSlots.SaveNow("pause menu"); }
                    catch (System.Exception e) { Debug.LogException(e); }
                    mainGamePausedForThisMenu = !clock.IsPaused;
                    OpenedWhileRunning = mainGamePausedForThisMenu;
                    if (mainGamePausedForThisMenu)
                        clock.PauseForOverlay();
                }
                else if (mainGamePausedForThisMenu)
                {
                    clock.ResumeAfterOverlay();
                    mainGamePausedForThisMenu = false;
                }
            }
            else
                Time.timeScale = isPaused ? 0f : 1f;

            if (isPaused)
                SyncVolumeSlidersFromAudio();
        }

        /// <summary>
        /// Research card: open pause with the MainGame research ladder focused for a pick.
        /// Card stays in hand until a locked project is begun (or Esc without picking).
        /// </summary>
        public void OpenResearchPick()
        {
            // The pause menu no longer lists research (Brian t259u); hand the pick to the HUD research picker.
            MainGameHUD.Instance?.EnsureResearchPicker();
            MainGameResearchPickerUI.Instance?.Open();
        }

        void EnsureResearchLadder()
        {
            if (!MainGameController.IsActive)
            {
                SetResearchLadderVisible(false);
                return;
            }

            if (menuPanel == null) return;

            // Prefer outer Content so the list is not clipped by the 300×400 Menu Panel box.
            Transform host = menuPanel.transform;
            Transform menuBox = menuPanel.transform.Find("Menu Panel");

            if (researchLadderRoot == null)
            {
                var existing = host.Find("Research Ladder");
                if (existing == null && menuBox != null)
                    existing = menuBox.Find("Research Ladder");
                if (existing != null)
                {
                    // Stale shell from a prior build without row caches — recreate.
                    if (researchRowLabels.Count == 0)
                    {
                        DestroyImmediate(existing.gameObject);
                        existing = null;
                    }
                    else
                        researchLadderRoot = existing;
                }
            }

            if (researchLadderRoot == null)
                BuildResearchLadder(host, menuBox);

            SetResearchLadderVisible(true);
        }

        void BuildResearchLadder(Transform host, Transform menuBox)
        {
            TMP_FontAsset font = null;
            var fontHost = menuBox != null ? menuBox : host;
            var existingTmp = fontHost.GetComponentInChildren<TextMeshProUGUI>(true);
            if (existingTmp != null) font = existingTmp.font;

            var root = new GameObject("Research Ladder", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(host, false);
            root.transform.SetAsLastSibling();
            researchLadderRoot = root.transform;

            var rootImg = root.GetComponent<Image>();
            rootImg.color = new Color(0.05f, 0.07f, 0.1f, 0.94f);
            rootImg.raycastTarget = true;

            var rootRt = root.GetComponent<RectTransform>();
            // Sit just right of the Menu Panel (center stack) when Content is the host.
            rootRt.anchorMin = rootRt.anchorMax = new Vector2(0.5f, 0.5f);
            rootRt.pivot = new Vector2(0f, 0.5f);
            rootRt.sizeDelta = new Vector2(600f, 440f);
            rootRt.anchoredPosition = new Vector2(170f, 0f);
            rootRt.localScale = Vector3.one;

            var vlg = root.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.padding = new RectOffset(10, 10, 10, 10);
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlHeight = true;
            vlg.childControlWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childForceExpandWidth = true;

            researchHeaderLabel = MakeResearchLabel(root.transform, "Header", font, 17f, FontStyles.Bold);
            researchHeaderLabel.text = "Research";

            researchHintLabel = MakeResearchLabel(root.transform, "Hint", font, 13f, FontStyles.Italic);
            researchHintLabel.color = new Color(0.75f, 0.82f, 0.9f, 1f);

            // Tier-1 baseline (always unlocked in MainGame).
            AddResearchStatusRow(root.transform, font, MainGameResearchId.None, isTier1: true);

            // PK 26: every node in the tree, in tier order.
            foreach (var node in MainGameTechTree.Nodes)
                AddResearchStatusRow(root.transform, font, node.Id, isTier1: false);
        }

        void AddResearchStatusRow(Transform parent, TMP_FontAsset font, MainGameResearchId id, bool isTier1)
        {
            var row = new GameObject(isTier1 ? "Tier1" : id.ToString(), typeof(RectTransform));
            row.transform.SetParent(parent, false);
            var le = row.AddComponent<LayoutElement>();
            le.minHeight = 36f;
            le.preferredHeight = 40f;

            var img = row.AddComponent<Image>();
            img.color = new Color(0.1f, 0.12f, 0.16f, 0.95f);

            var btn = row.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.highlightedColor = new Color(0.18f, 0.28f, 0.4f, 1f);
            colors.pressedColor = new Color(0.14f, 0.22f, 0.32f, 1f);
            colors.disabledColor = new Color(0.1f, 0.12f, 0.16f, 0.95f);
            btn.colors = colors;

            var label = MakeResearchLabel(row.transform, "Label", font, 14f, FontStyles.Normal);
            var labelRt = label.rectTransform;
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = new Vector2(8f, 2f);
            labelRt.offsetMax = new Vector2(-8f, -2f);

            researchRowLabels.Add(label);
            researchRowButtons.Add(btn);
            researchRowIds.Add(id);

            int capture = researchRowIds.Count - 1;
            btn.onClick.AddListener(() => OnResearchRowClicked(capture));
        }

        static TextMeshProUGUI MakeResearchLabel(
            Transform parent, string name, TMP_FontAsset font, float size, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = size + 6f;
            le.preferredHeight = size + 10f;
            return tmp;
        }

        void SetResearchLadderVisible(bool visible)
        {
            if (researchLadderRoot != null)
                researchLadderRoot.gameObject.SetActive(visible);
        }

        void RefreshResearchLadder()
        {
            if (!MainGameController.IsActive || researchLadderRoot == null)
            {
                SetResearchLadderVisible(false);
                return;
            }

            SetResearchLadderVisible(true);
            var research = MainGameController.Instance?.Colony?.Research;
            if (research == null) return;

            bool canStart = research.Active == MainGameResearchId.None;
            if (researchHintLabel != null)
            {
                if (researchPickPending && canStart)
                    researchHintLabel.text = "Pick a locked project to begin.";
                else if (!canStart)
                    researchHintLabel.text =
                        $"In progress: {MainGameResearch.DisplayName(research.Active)} — {research.WeeksRemaining} pts left";
                else
                    researchHintLabel.text = "Tap a locked project to begin (no Active).";
            }

            for (int i = 0; i < researchRowIds.Count; i++)
            {
                var id = researchRowIds[i];
                var label = researchRowLabels[i];
                var btn = researchRowButtons[i];
                if (label == null || btn == null) continue;

                if (id == MainGameResearchId.None)
                {
                    // Tier-1 connected power — always lit.
                    label.text = "Connected Power (Tier 1) — unlocked";
                    label.color = new Color(0.55f, 0.95f, 0.65f, 1f);
                    btn.interactable = false;
                    continue;
                }

                label.text = research.NodeLine(id, out int state);
                label.color = state switch
                {
                    0 => new Color(0.55f, 0.95f, 0.65f, 1f),
                    1 => new Color(0.95f, 0.85f, 0.4f, 1f),
                    2 => new Color(0.92f, 0.95f, 1f, 1f),
                    _ => new Color(0.6f, 0.64f, 0.72f, 1f)
                };
                btn.interactable = state == 2;
            }
        }

        void OnResearchRowClicked(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= researchRowIds.Count) return;
            var id = researchRowIds[rowIndex];
            if (id == MainGameResearchId.None) return;

            var colony = MainGameController.Instance?.Colony;
            if (colony?.Research == null) return;

            if (!colony.Research.TryBegin(id, out var reason))
            {
                MainGameHUD.Instance?.ShowNote(new List<string> { reason ?? "Cannot research" });
                RefreshResearchLadder();
                return;
            }

            colony.AssignJobs(null);
            researchPickPending = false;
            CardDeckController.Instance?.ConsumeResearchCardFromHand();
            MainGameHUD.Instance?.ShowNote(new List<string>
            {
                $"Research started: {MainGameResearch.DisplayName(id)} ({MainGameResearch.PointsFor(id)} research points)."
            });
            RefreshResearchLadder();
        }

        private void OnSaveClicked()
        {
            isSaving = true;
            ShowSlotPanel();
        }

        private void OnLoadClicked()
        {
            isSaving = false;
            ShowSlotPanel();
        }

        private void ShowSlotPanel()
        {
            if (menuPanel != null) menuPanel.SetActive(false);
            if (slotPanel != null) slotPanel.SetActive(true);
        }

        private void CloseSlotPanel()
        {
            if (slotPanel != null) slotPanel.SetActive(false);
            if (menuPanel != null) menuPanel.SetActive(true);
        }

        private void SelectSlot(int slot)
        {
            if (isSaving)
            {
                SaveSystem.SaveGame(slot);
            }
            else
            {
                SaveSystem.LoadGame(slot);
            }
            TogglePause();
        }

        private void QuitGame()
        {
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void EnsureVolumeControls()
        {
            if (menuPanel == null) return;

            // Scene wires menuPanel to "Content"; the visible box is child "Menu Panel".
            Transform host = menuPanel.transform.Find("Menu Panel");
            if (host == null) host = menuPanel.transform;

            Transform existing = host.Find("Volume Controls");
            if (existing == null && menuPanel.transform != host)
                existing = menuPanel.transform.Find("Volume Controls");

            // Empty shell from a failed earlier build blocks rebuild — destroy and recreate.
            if (existing != null)
            {
                bool complete = existing.Find("Music Row/Slider") != null
                    && existing.Find("SFX Row/Slider") != null;
                if (!complete)
                {
                    // Immediate: same-frame recreate must not Find() the doomed empty shell.
                    DestroyImmediate(existing.gameObject);
                    existing = null;
                    musicSlider = null;
                    sfxSlider = null;
                }
            }

            if (existing != null)
            {
                // Reparent if an older build put them on Content.
                if (existing.parent != host)
                    existing.SetParent(host, false);
                existing.SetAsLastSibling();
                PositionVolumeRoot(existing as RectTransform);
                musicSlider ??= existing.Find("Music Row/Slider")?.GetComponent<Slider>();
                sfxSlider ??= existing.Find("SFX Row/Slider")?.GetComponent<Slider>();
                EnsureRadioToggle(existing, existing.GetComponentInChildren<TextMeshProUGUI>(true)?.font);
                LayoutMenuButtonsAroundVolume(host);
                return;
            }

            TMP_FontAsset font = null;
            var existingTmp = host.GetComponentInChildren<TextMeshProUGUI>(true);
            if (existingTmp != null) font = existingTmp.font;

            var audio = AudioManager.Instance;
            float musicVol = audio != null ? audio.MusicVolume : 0.5f;
            float sfxVol = audio != null ? audio.SfxVolume : 0.85f;

            GameObject root = new GameObject("Volume Controls", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(host, false);
            root.transform.SetAsLastSibling();
            var rootImg = root.GetComponent<Image>();
            rootImg.color = new Color(0.05f, 0.07f, 0.1f, 0.92f);
            rootImg.raycastTarget = true;

            RectTransform rootRt = root.GetComponent<RectTransform>();
            PositionVolumeRoot(rootRt);

            var vlg = root.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.padding = new RectOffset(10, 10, 8, 8);
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlHeight = true;
            vlg.childControlWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childForceExpandWidth = true;

            musicSlider = CreateVolumeRow(root.transform, "Music", font, musicVol, v =>
            {
                AudioManager.Instance?.SetMusicVolume(v);
            });
            sfxSlider = CreateVolumeRow(root.transform, "SFX", font, sfxVol, v =>
            {
                AudioManager.Instance?.SetSfxVolume(v);
            });
            EnsureRadioToggle(root.transform, font);

            LayoutMenuButtonsAroundVolume(host);
        }

        /// <summary>
        /// Scene buttons all sit at center (0,0) and stack on top of each other / the volume plate.
        /// Nudge them into a vertical stack under the volume block.
        /// </summary>
        /// <summary>Pause menu button order, top to bottom. Missing or hidden ones are skipped.</summary>
        public static readonly string[] MenuButtonOrder =
            { "Resume Button", "Save Button", "Save Slot Button", "Load Button", "Main Menu Button", "Quit Button" };

        /// <summary>Gap between pause menu buttons, and the top of the first one (centre-anchored, 300x400 panel).</summary>
        public const float MenuButtonGap = 14f;
        public const float MenuButtonsTopY = 6f;

        private static void LayoutMenuButtonsAroundVolume(Transform host)
        {
            if (host == null) return;
            // Every button present and shown, top to bottom, with the same gap between each (Brian t259u).
            float y = MenuButtonsTopY;
            foreach (var name in MenuButtonOrder)
            {
                var t = host.Find(name) as RectTransform;
                if (t == null || !t.gameObject.activeSelf) continue;
                t.anchorMin = t.anchorMax = new Vector2(0.5f, 0.5f);
                t.pivot = new Vector2(0.5f, 0.5f);
                float h = t.sizeDelta.y > 0f ? t.sizeDelta.y : 34f;
                t.anchoredPosition = new Vector2(0f, y - h * 0.5f);
                y -= h + MenuButtonGap;
            }

            // Keep title as a header strip, not a full-panel stretch that fights siblings.
            var title = host.Find("Title") as RectTransform;
            if (title != null)
            {
                title.anchorMin = new Vector2(0f, 1f);
                title.anchorMax = new Vector2(1f, 1f);
                title.pivot = new Vector2(0.5f, 1f);
                title.sizeDelta = new Vector2(0f, 48f);
                title.anchoredPosition = new Vector2(0f, 0f);
            }
        }

        static Toggle radioToggle;

        static void EnsureRadioToggle(Transform host, TMP_FontAsset font)
        {
            if (host == null) return;
            var existing = host.Find("Radio Row");
            if (existing != null)
            {
                radioToggle = existing.GetComponentInChildren<Toggle>(true);
                if (radioToggle != null)
                    radioToggle.SetIsOnWithoutNotify(MainGameRadioChatter.Enabled);
                PositionVolumeRoot(host as RectTransform ?? host.GetComponent<RectTransform>());
                return;
            }

            var row = new GameObject("Radio Row", typeof(RectTransform));
            row.transform.SetParent(host, false);
            var rowLe = row.AddComponent<LayoutElement>();
            rowLe.minHeight = 28f;
            rowLe.preferredHeight = 30f;
            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(row.transform, false);
            var labelLe = labelGo.AddComponent<LayoutElement>();
            labelLe.minWidth = 120f;
            labelLe.preferredWidth = 140f;
            var labelTmp = labelGo.AddComponent<TextMeshProUGUI>();
            if (font != null) labelTmp.font = font;
            labelTmp.text = "Radio chatter";
            labelTmp.fontSize = 16f;
            labelTmp.alignment = TextAlignmentOptions.MidlineLeft;
            labelTmp.color = Color.white;
            labelTmp.raycastTarget = false;

            var toggleGo = new GameObject("Toggle", typeof(RectTransform));
            toggleGo.transform.SetParent(row.transform, false);
            var toggleLe = toggleGo.AddComponent<LayoutElement>();
            toggleLe.minWidth = 28f;
            toggleLe.preferredWidth = 28f;
            toggleLe.minHeight = 28f;
            var bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(toggleGo.transform, false);
            var bgRt = bg.GetComponent<RectTransform>();
            bgRt.anchorMin = bgRt.anchorMax = new Vector2(0.5f, 0.5f);
            bgRt.sizeDelta = new Vector2(22f, 22f);
            var bgImg = bg.GetComponent<Image>();
            bgImg.color = new Color(0.12f, 0.14f, 0.18f, 0.95f);
            var check = new GameObject("Checkmark", typeof(RectTransform), typeof(Image));
            check.transform.SetParent(bg.transform, false);
            var checkRt = check.GetComponent<RectTransform>();
            checkRt.anchorMin = Vector2.zero;
            checkRt.anchorMax = Vector2.one;
            checkRt.offsetMin = new Vector2(4f, 4f);
            checkRt.offsetMax = new Vector2(-4f, -4f);
            var checkImg = check.GetComponent<Image>();
            checkImg.color = new Color(0.35f, 0.8f, 0.55f, 1f);
            var toggle = toggleGo.AddComponent<Toggle>();
            toggle.targetGraphic = bgImg;
            toggle.graphic = checkImg;
            toggle.isOn = MainGameRadioChatter.Enabled;
            toggle.onValueChanged.AddListener(v => { MainGameRadioChatter.Enabled = v; });
            radioToggle = toggle;
            PositionVolumeRoot(host as RectTransform ?? host.GetComponent<RectTransform>());
        }

        private static void PositionVolumeRoot(RectTransform rootRt)
        {
            if (rootRt == null) return;
            // Below the title strip at the top of the 300x400 Menu Panel.
            rootRt.anchorMin = new Vector2(0.5f, 1f);
            rootRt.anchorMax = new Vector2(0.5f, 1f);
            rootRt.pivot = new Vector2(0.5f, 1f);
            rootRt.sizeDelta = new Vector2(260f, 128f);
            rootRt.anchoredPosition = new Vector2(0f, -52f);
            rootRt.localScale = Vector3.one;
        }

        private static Slider CreateVolumeRow(
            Transform parent, string label, TMP_FontAsset font, float initial, System.Action<float> onChanged)
        {
            GameObject row = new GameObject(label + " Row", typeof(RectTransform));
            row.transform.SetParent(parent, false);
            var rowLe = row.AddComponent<LayoutElement>();
            rowLe.minHeight = 36f;
            rowLe.preferredHeight = 40f;

            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            hlg.padding = new RectOffset(0, 0, 0, 0);

            GameObject labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(row.transform, false);
            var labelLe = labelGo.AddComponent<LayoutElement>();
            labelLe.minWidth = 64f;
            labelLe.preferredWidth = 72f;
            var labelTmp = labelGo.AddComponent<TextMeshProUGUI>();
            if (font != null) labelTmp.font = font;
            labelTmp.text = label;
            labelTmp.fontSize = 18f;
            labelTmp.alignment = TextAlignmentOptions.MidlineLeft;
            labelTmp.color = Color.white;
            labelTmp.raycastTarget = false;

            GameObject sliderGo = new GameObject("Slider", typeof(RectTransform));
            sliderGo.transform.SetParent(row.transform, false);
            var sliderLe = sliderGo.AddComponent<LayoutElement>();
            sliderLe.flexibleWidth = 1f;
            sliderLe.minWidth = 140f;

            // Background track
            var bg = new GameObject("Background", typeof(RectTransform));
            bg.transform.SetParent(sliderGo.transform, false);
            var bgRt = bg.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.35f);
            bgRt.anchorMax = new Vector2(1f, 0.65f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            var bgImg = bg.AddComponent<Image>();
            bgImg.color = new Color(0.12f, 0.14f, 0.18f, 0.95f);

            // Fill area + fill
            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(sliderGo.transform, false);
            var fillAreaRt = fillArea.GetComponent<RectTransform>();
            fillAreaRt.anchorMin = new Vector2(0f, 0.35f);
            fillAreaRt.anchorMax = new Vector2(1f, 0.65f);
            fillAreaRt.offsetMin = new Vector2(6f, 0f);
            fillAreaRt.offsetMax = new Vector2(-6f, 0f);

            var fill = new GameObject("Fill", typeof(RectTransform));
            fill.transform.SetParent(fillArea.transform, false);
            var fillRt = fill.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            var fillImg = fill.AddComponent<Image>();
            fillImg.color = new Color(0.25f, 0.65f, 0.95f, 1f);

            // Handle
            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(sliderGo.transform, false);
            var handleAreaRt = handleArea.GetComponent<RectTransform>();
            handleAreaRt.anchorMin = new Vector2(0f, 0f);
            handleAreaRt.anchorMax = new Vector2(1f, 1f);
            handleAreaRt.offsetMin = new Vector2(8f, 0f);
            handleAreaRt.offsetMax = new Vector2(-8f, 0f);

            var handle = new GameObject("Handle", typeof(RectTransform));
            handle.transform.SetParent(handleArea.transform, false);
            var handleRt = handle.GetComponent<RectTransform>();
            handleRt.sizeDelta = new Vector2(18f, 18f);
            var handleImg = handle.AddComponent<Image>();
            handleImg.color = new Color(0.85f, 0.92f, 1f, 1f);

            var slider = sliderGo.AddComponent<Slider>();
            slider.fillRect = fillRt;
            slider.handleRect = handleRt;
            slider.targetGraphic = handleImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.value = Mathf.Clamp01(initial);
            slider.onValueChanged.AddListener(v => onChanged?.Invoke(v));

            return slider;
        }

        private void SyncVolumeSlidersFromAudio()
        {
            var audio = AudioManager.Instance;
            if (audio == null) return;
            if (musicSlider != null) musicSlider.SetValueWithoutNotify(audio.MusicVolume);
            if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(audio.SfxVolume);
        }
    }
}
