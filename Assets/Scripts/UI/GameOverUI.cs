using System.Collections;
using GameDevTV.RTS.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Listens for GameOverManager.OnGameOver and reveals a full-screen overlay.
    /// Keep this component on an always-active object (e.g. Game Over Canvas root).
    /// Hiding the overlay must not disable this behaviour or event subscriptions are lost.
    /// </summary>
    public class GameOverUI : MonoBehaviour
    {
        [Header("Overlay Panel")]
        [SerializeField] private GameObject overlayPanel;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private float fadeDuration = 1.2f;

        public bool IsVisible =>
            (canvasGroup != null && canvasGroup.blocksRaycasts)
            || (canvasGroup == null && overlayPanel != null && overlayPanel.activeInHierarchy);

        [Header("Text")]
        [SerializeField] private TextMeshProUGUI headlineText;
        [SerializeField] private TextMeshProUGUI reasonText;

        [Header("Buttons")]
        [SerializeField] private Button restartButton;
        [SerializeField] private Button quitButton;
        Button continueButton;
        Button mainMenuButton;
        static GameOverUI shown;

        /// <summary>True while a victory or game-over overlay is on screen (world labels stay off it, GB-46).</summary>
        public static bool AnyVisible => shown != null && shown.IsVisible;

        /// <summary>True while the "A LIVING PLANET" victory screen is on screen (End Credits theme).</summary>
        public static bool LivingPlanetVictoryVisible =>
            AnyVisible && shown.headlineText != null && shown.headlineText.text != null
            && shown.headlineText.text.IndexOf("LIVING PLANET", System.StringComparison.OrdinalIgnoreCase) >= 0;

        public static void EnsureAllSubscribed()
        {
            var uis = Resources.FindObjectsOfTypeAll<GameOverUI>();
            foreach (var ui in uis)
            {
                if (ui == null || ui.gameObject.scene.name == null) continue;
                ui.ActivateHierarchy();
                ui.ResolveReferences();
                ui.EnsureSubscribed();
            }
        }

        private void Awake()
        {
            ResolveReferences();
            EnsureSubscribed();
        }

        private void OnEnable()
        {
            EnsureSubscribed();
        }

        private void OnDisable()
        {
            GameOverManager.OnGameOver -= HandleGameOver;
            GameOverManager.OnVictory -= HandleVictory;
        }

        private void Start()
        {
            SetPanelHidden();

            if (restartButton != null)
                restartButton.onClick.AddListener(RestartScene);

            if (quitButton != null)
            {
                quitButton.onClick.AddListener(QuitGame);
                if (MainMenuUI.IsWebPlatform) quitButton.gameObject.SetActive(false); // no Quit in the browser
            }
        }

        public void ActivateHierarchy()
        {
            Transform current = transform;
            while (current != null)
            {
                if (!current.gameObject.activeSelf)
                    current.gameObject.SetActive(true);
                current = current.parent;
            }

            gameObject.SetActive(true);
        }

        public void EnsureSubscribed()
        {
            GameOverManager.OnGameOver -= HandleGameOver;
            GameOverManager.OnGameOver += HandleGameOver;
            GameOverManager.OnVictory -= HandleVictory;
            GameOverManager.OnVictory += HandleVictory;
        }

        private void ResolveReferences()
        {
            if (overlayPanel == null)
            {
                var t = transform.Find("Game Over Panel");
                if (t == null) t = transform.Find("Panel");
                if (t == null) t = transform.Find("Overlay Panel");
                if (t != null) overlayPanel = t.gameObject;
            }

            if (canvasGroup == null)
            {
                if (overlayPanel != null)
                    canvasGroup = overlayPanel.GetComponent<CanvasGroup>();
                if (canvasGroup == null)
                    canvasGroup = GetComponent<CanvasGroup>();
            }

            if (headlineText == null || reasonText == null || restartButton == null)
            {
                var texts = GetComponentsInChildren<TextMeshProUGUI>(true);
                foreach (var text in texts)
                {
                    if (headlineText == null && text.name.Contains("Headline", System.StringComparison.OrdinalIgnoreCase))
                        headlineText = text;
                    if (reasonText == null && text.name.Contains("Reason", System.StringComparison.OrdinalIgnoreCase))
                        reasonText = text;
                }
            }

            if (restartButton == null || quitButton == null)
            {
                var buttons = GetComponentsInChildren<Button>(true);
                foreach (var button in buttons)
                {
                    if (restartButton == null && button.name.Contains("Restart", System.StringComparison.OrdinalIgnoreCase))
                        restartButton = button;
                    if (quitButton == null && button.name.Contains("Quit", System.StringComparison.OrdinalIgnoreCase))
                        quitButton = button;
                }
            }
        }

        /// <summary>One-shot headline for the next victory (the living-planet win, PK item 18).</summary>
        public static string NextVictoryHeadline;

        private void HandleVictory()
        {
            bool main = GameDevTV.RTS.MainGame.MainGameController.IsActive;
            string headline = !string.IsNullOrEmpty(NextVictoryHeadline) ? NextVictoryHeadline : (main ? "PROLOGUE COMPLETE" : "YOU WIN");
            NextVictoryHeadline = null;
            if (headlineText != null)
                headlineText.SetText(headline);

            if (reasonText != null)
            {
                string detail = !string.IsNullOrEmpty(GameOverManager.LastOutcomeDetail)
                    ? GameOverManager.LastOutcomeDetail
                    : "All Colony Acts cleared — score and climate goals met before weeks ran out.";
                if (main)
                    detail += "\nKeep playing, or go back to the main menu.";
                reasonText.SetText(detail);
            }

            ShowContinueIfMainGameVictory();
            ShowGameOverUI();
        }

        private void HandleGameOver(GameOverManager.GameOverReason reason)
        {
            Debug.Log($"[GameOverUI] HandleGameOver called with reason: {reason}");
            RestoreGameOverButtons();
            if (headlineText != null)
            {
                headlineText.SetText(
                    reason == GameOverManager.GameOverReason.MainGameContractCancelled
                        ? "GAME OVER"
                        : "YOU LOSE");
            }

            if (reasonText != null)
            {
                if (reason == GameOverManager.GameOverReason.MainGameContractCancelled)
                {
                    reasonText.SetText(
                        !string.IsNullOrEmpty(GameOverManager.LastOutcomeDetail)
                            ? GameOverManager.LastOutcomeDetail
                            : "The corporation cancelled the contract. The mission is over.");
                }
                else if (!string.IsNullOrEmpty(GameOverManager.LastOutcomeDetail)
                    && reason == GameOverManager.GameOverReason.ColonyActFailed)
                {
                    reasonText.SetText(GameOverManager.LastOutcomeDetail);
                }
                else
                {
                    switch (reason)
                    {
                        case GameOverManager.GameOverReason.ColonyActFailed:
                            reasonText.SetText("Weeks ran out before this Act’s score and climate goals were met.\nPlace tiles for Colony Score and Temp/Atmos/Water.");
                            break;
                        case GameOverManager.GameOverReason.LifeSupport:
                            reasonText.SetText("Life support has collapsed.\nThe colony can no longer sustain itself.");
                            break;
                        case GameOverManager.GameOverReason.MachineryFailure:
                            reasonText.SetText("Critical machinery has failed.\nExpansion and terraforming are no longer possible.");
                            break;
                        case GameOverManager.GameOverReason.HousingShortage:
                            reasonText.SetText("Housing capacity exceeded!\nNew colonists arrived with nowhere to stay. The colony has rebelled.");
                            break;
                        case GameOverManager.GameOverReason.Resources:
                        default:
                            reasonText.SetText("The planet's resources are gone.\nTerraforming has ceased.");
                            break;
                    }
                }
            }

            ShowGameOverUI();
        }

        private void ShowGameOverUI()
        {
            Debug.Log("[GameOverUI] Showing Game Over UI. Panel: " + (overlayPanel != null ? overlayPanel.name : "NULL"));
            ActivateHierarchy();

            if (overlayPanel != null && overlayPanel != gameObject)
                overlayPanel.SetActive(true);
            EnsureContrastBackdrop();
            shown = this;

            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = true;
                canvasGroup.interactable = true;
            }

            Time.timeScale = 0f;

            if (canvasGroup != null)
                StartCoroutine(FadeIn());
            else
                Debug.LogWarning("[GameOverUI] CanvasGroup is null, no fade will occur.");
        }

        /// <summary>Hide every Game Over / victory overlay for a fresh run in the same Play session.</summary>
        public static void HideAllForNewRun()
        {
            var uis = Resources.FindObjectsOfTypeAll<GameOverUI>();
            foreach (var ui in uis)
            {
                if (ui == null || ui.gameObject.scene.name == null) continue;
                ui.StopAllCoroutines();
                ui.ResolveReferences();
                ui.SetPanelHidden();
            }
        }

        /// <summary>Dark layer behind the headline and text so they read over the scenery (GB-46).</summary>
        void EnsureContrastBackdrop()
        {
            Transform parent = (overlayPanel != null && overlayPanel != gameObject) ? overlayPanel.transform : transform;
            if (parent.Find("ContrastBackdrop") != null) return;
            var go = new GameObject("ContrastBackdrop", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.transform.SetAsFirstSibling();
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = new Color(0.02f, 0.03f, 0.06f, 0.78f);
            img.raycastTarget = false;
        }

        private void SetPanelHidden()
        {
            // The Keep Playing and Main Menu buttons are only for the victory screen: do not leave them active but invisible.
            if (shown == this) shown = null;
            if (continueButton != null) continueButton.gameObject.SetActive(false);
            if (mainMenuButton != null) mainMenuButton.gameObject.SetActive(false);
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.blocksRaycasts = false;
                canvasGroup.interactable = false;
                return;
            }

            if (overlayPanel != null && overlayPanel != gameObject)
                overlayPanel.SetActive(false);
        }

        private IEnumerator FadeIn()
        {
            canvasGroup.alpha = 0f;
            float elapsed = 0f;

            while (elapsed < fadeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                canvasGroup.alpha = Mathf.Clamp01(elapsed / fadeDuration);
                yield return null;
            }

            canvasGroup.alpha = 1f;
        }

        /// <summary>
        /// Prologue complete (Brian t654u): not an end-of-game screen. Two choices, Keep Playing and Main Menu.
        /// Any other victory or game over keeps the original Restart / Quit buttons.
        /// </summary>
        void ShowContinueIfMainGameVictory()
        {
            bool main = GameDevTV.RTS.MainGame.MainGameController.IsActive;
            if (restartButton != null) restartButton.gameObject.SetActive(!main);
            if (quitButton != null) quitButton.gameObject.SetActive(!main && !MainMenuUI.IsWebPlatform);
            if (!main)
            {
                if (continueButton != null) continueButton.gameObject.SetActive(false);
                if (mainMenuButton != null) mainMenuButton.gameObject.SetActive(false);
                return;
            }
            if (continueButton == null)
                continueButton = MakeOverlayButton("Keep Playing", "Keep Playing",
                    new Color(0.15f, 0.45f, 0.28f, 1f), 1, ContinueTerraform);
            if (mainMenuButton == null)
                mainMenuButton = MakeOverlayButton("Main Menu", "Main Menu",
                    new Color(0.2f, 0.3f, 0.5f, 1f), 0, GoToMainMenu);
            if (continueButton != null) continueButton.gameObject.SetActive(true);
            if (mainMenuButton != null) mainMenuButton.gameObject.SetActive(true);
        }

        /// <summary>Put Restart and Quit back and hide the prologue-complete buttons (a game over after a victory).</summary>
        void RestoreGameOverButtons()
        {
            if (restartButton != null) restartButton.gameObject.SetActive(true);
            if (quitButton != null) quitButton.gameObject.SetActive(!MainMenuUI.IsWebPlatform);
            if (continueButton != null) continueButton.gameObject.SetActive(false);
            if (mainMenuButton != null) mainMenuButton.gameObject.SetActive(false);
        }

        Button MakeOverlayButton(string objectName, string label, Color color, int row, UnityEngine.Events.UnityAction onClick)
        {
            Transform parent = restartButton != null ? restartButton.transform.parent
                : (overlayPanel != null ? overlayPanel.transform : transform);
            var go = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            img.raycastTarget = true;
            // The victory stack uses a VerticalLayoutGroup with childControlHeight. Without a LayoutElement
            // these buttons collapse to height 0, so the labels stay visible but clicks hit nothing.
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = 48f;
            le.preferredHeight = 48f;
            le.minWidth = 260f;
            le.preferredWidth = 260f;
            var rt = go.GetComponent<RectTransform>();
            if (restartButton != null)
            {
                var src = restartButton.GetComponent<RectTransform>();
                rt.anchorMin = src.anchorMin;
                rt.anchorMax = src.anchorMax;
                rt.pivot = src.pivot;
                rt.sizeDelta = new Vector2(Mathf.Max(src.sizeDelta.x, 260f), src.sizeDelta.y);
                rt.anchoredPosition = src.anchoredPosition + new Vector2(0f, row * (src.sizeDelta.y + 12f));
            }
            else
            {
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.2f);
                rt.sizeDelta = new Vector2(260f, 44f);
                rt.anchoredPosition = new Vector2(0f, row * 56f);
            }
            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            var tmp = labelGo.AddComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = 24f;
            tmp.color = Color.white;
            var lrt = tmp.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            btn.onClick.AddListener(onClick);
            return btn;
        }

        void GoToMainMenu()
        {
            // Back to the main menu: reload the game scene with the menu over it (the old Main-Menu scene cannot start the game).
            MainMenuUI.ReloadToMenu();
        }

        void ContinueTerraform()
        {
            GameDevTV.RTS.MainGame.MainGameController.Instance?.ContinueTerraformChapter();
        }

        private void RestartScene()
        {
            // Same cleanup and startup replay as Main Menu, so the reloaded game still has its controller (PK item 16, phase 3).
            MainMenuUI.ReloadForRestart();
        }

        private void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
