using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// A person reports the week: what the crew moved, what they need next,
    /// and a full-screen cutscene when the contract is in real trouble.
    /// </summary>
    public class MainGameBriefingPanel : MonoBehaviour
    {
        static float WeekBriefingBottomInset => MainGameUiLayout.AboveCardDockY + 10f;

        GameObject card;
        GameObject cutscene;
        Image portraitSuit;
        Image portraitHead;
        Image portraitVisor;
        Image cutsceneSuit;
        Image cutsceneHead;
        Image cutsceneVisor;
        TextMeshProUGUI nameText;
        TextMeshProUGUI bodyText;
        TextMeshProUGUI cutsceneName;
        TextMeshProUGUI cutsceneBody;
        TextMeshProUGUI cardContinueLabel;
        TextMeshProUGUI cutsceneContinueLabel;
        TextMeshProUGUI cardPauseLabel;
        TextMeshProUGUI cutscenePauseLabel;
        RectTransform cardContinueButton;
        RectTransform cutsceneContinueButton;
        RectTransform cardPauseButton;
        RectTransform cutscenePauseButton;
        RectTransform[] cardSpeedButtons = new RectTransform[3];
        RectTransform[] cutsceneSpeedButtons = new RectTransform[3];
        Button cardPanelTap;
        Button cutscenePanelTap;
        Button cardPortraitTap;
        Button cutscenePortraitTap;
        Button cardViewportTap;
        Button cutsceneViewportTap;
        /// <summary>Pause-choice (t691u): the end-of-shift report shows Pause and Next shift.</summary>
        bool shiftChoiceMode;
        RectTransform weekBriefingPanelRt;
        RectTransform crisisBriefingRootRt;
        MainGameWeekMemory memory;
        bool memoryReady;
        bool gameOver;
        ScrollRect cardBodyScroll;
        ScrollRect crisisBodyScroll;
        static Sprite circle;
        bool exploreDilemmaMode;
        RectTransform dilemmaButtonA;
        RectTransform dilemmaButtonB;
        TextMeshProUGUI dilemmaLabelA;
        TextMeshProUGUI dilemmaLabelB;

        public void Build(Transform parent)
        {
            card = MakeCard(parent, false, OnBackgroundTap, out portraitSuit, out portraitHead, out portraitVisor, out nameText, out bodyText, out cardContinueLabel, out cardContinueButton, out cardPauseLabel, out cardPauseButton, out cardPanelTap, out cardPortraitTap, out cardViewportTap);
            cutscene = MakeCard(parent, true, OnBackgroundTap, out cutsceneSuit, out cutsceneHead, out cutsceneVisor, out cutsceneName, out cutsceneBody, out cutsceneContinueLabel, out cutsceneContinueButton, out cutscenePauseLabel, out cutscenePauseButton, out cutscenePanelTap, out cutscenePortraitTap, out cutsceneViewportTap);
            WireContinue(cardContinueButton, OnContinue);
            WireContinue(cutsceneContinueButton, OnContinue);
            WireContinue(cardPauseButton, OnPause);
            WireContinue(cutscenePauseButton, OnPause);
            AddSpeedButtons(cardContinueButton != null ? cardContinueButton.parent : null, cardSpeedButtons);
            AddSpeedButtons(cutsceneContinueButton != null ? cutsceneContinueButton.parent : null, cutsceneSpeedButtons);
            WireSpeed(cardSpeedButtons);
            WireSpeed(cutsceneSpeedButtons);
            card.SetActive(false);
            cutscene.SetActive(false);
        }

        public void PresentOpening(MainGameColony colony)
        {
            if (colony == null || card == null) return;
            Show(colony, MainGameWeekBriefing.Opening(colony), shiftChoices: false);
        }

        public void Present(MainGameColony colony, List<string> log)
        {
            if (colony == null || card == null) return;
            Show(colony, ComposeForAudio(colony, log), shiftChoices: true);
        }

        /// <summary>M77: survey anomaly — week briefing card with two grounded choices (not crisis full-screen).</summary>
        public void PresentExploreDilemma(MainGameExploreDilemma dilemma)
        {
            if (dilemma == null || card == null) return;
            exploreDilemmaMode = true;
            shiftChoiceMode = false;
            gameOver = false;
            card.SetActive(true);
            if (cutscene != null) cutscene.SetActive(false);
            ApplyPortrait(portraitSuit, portraitHead, portraitVisor, MainGameBriefingTone.Concern);
            nameText.text = MainGameUiText.SanitizeForTmp($"{dilemma.Speaker}\n{dilemma.Role}");
            bodyText.text = MainGameUiText.SanitizeForTmp(dilemma.Speech);
            ResizeSpeechContent(bodyText, cardBodyScroll);
            FitPanelToSpeech(cardBodyScroll, false);
            EnsureDilemmaButtons();
            dilemmaLabelA.text = MainGameUiText.SanitizeForTmp(dilemma.OptionA);
            dilemmaLabelB.text = MainGameUiText.SanitizeForTmp(dilemma.OptionB);
            ApplyChoiceButtons();
            transform.SetAsLastSibling();
            MainGameTimeLapse.Instance?.HoldForBriefing(true);
        }

        /// <summary>Build the Mara week line and advance week-memory without opening the card.</summary>
        public MainGameWeekBriefing ComposeForAudio(MainGameColony colony, List<string> log)
        {
            var before = memoryReady
                ? memory
                : new MainGameWeekMemory
                {
                    Satisfaction = colony != null ? colony.Satisfaction : 0,
                    Faith = colony != null ? colony.Faith : 0,
                    Oxygen = colony != null ? colony.Oxygen : 0,
                    Step = colony != null ? colony.MainGameStep : 0,
                    Storm = colony != null && colony.DustStormActive
                };
            var briefing = MainGameWeekBriefing.Compose(colony, log, before);
            if (colony != null)
            {
                memory = new MainGameWeekMemory
                {
                    Satisfaction = colony.Satisfaction,
                    Faith = colony.Faith,
                    Oxygen = colony.Oxygen,
                    Step = colony.MainGameStep,
                    Storm = colony.DustStormActive
                };
                memoryReady = true;
            }
            return briefing;
        }

        void Show(MainGameColony colony, MainGameWeekBriefing briefing, bool shiftChoices)
        {
            exploreDilemmaMode = false;
            memory = new MainGameWeekMemory
            {
                Satisfaction = colony.Satisfaction,
                Faith = colony.Faith,
                Oxygen = colony.Oxygen,
                Step = colony.MainGameStep,
                Storm = colony.DustStormActive
            };
            memoryReady = true;

            bool crisis = briefing.Tone == MainGameBriefingTone.Crisis;
            card.SetActive(!crisis);
            cutscene.SetActive(crisis);
            ApplyPortrait(crisis ? cutsceneSuit : portraitSuit, crisis ? cutsceneHead : portraitHead, crisis ? cutsceneVisor : portraitVisor, briefing.Tone);
            TextMeshProUGUI name = crisis ? cutsceneName : nameText;
            TextMeshProUGUI body = crisis ? cutsceneBody : bodyText;
            name.text = MainGameUiText.SanitizeForTmp($"{briefing.Speaker}\n{briefing.Role}");
            body.text = MainGameUiText.SanitizeForTmp(briefing.Speech);
            ResizeSpeechContent(body, crisis ? crisisBodyScroll : cardBodyScroll);
            FitPanelToSpeech(crisis ? crisisBodyScroll : cardBodyScroll, crisis);
            gameOver = colony.ContractCancelled;
            shiftChoiceMode = shiftChoices && !gameOver;
            transform.SetAsLastSibling();
            ApplyChoiceButtons();
            if (gameOver)
                MainGameTimeLapse.Instance?.EndRun();
            else
                MainGameTimeLapse.Instance?.HoldForBriefing(true);
        }

        void ApplyChoiceButtons()
        {
            bool two = shiftChoiceMode;
            bool dilemma = exploreDilemmaMode;
            if (cardContinueButton != null) cardContinueButton.gameObject.SetActive(!dilemma);
            if (cardPauseButton != null) cardPauseButton.gameObject.SetActive(!dilemma && two);
            SetSpeedRowVisible(cardSpeedButtons, !dilemma && two);
            if (dilemmaButtonA != null) dilemmaButtonA.gameObject.SetActive(dilemma);
            if (dilemmaButtonB != null) dilemmaButtonB.gameObject.SetActive(dilemma);
            if (dilemma) return;
            string primary = gameOver ? "New game" : two ? "Next 7 days" : "Continue";
            SetPrimaryButton(cardContinueButton, cardContinueLabel, primary, two ? 168f : 140f);
            SetPrimaryButton(cutsceneContinueButton, cutsceneContinueLabel, primary, two ? 168f : 140f);
            SetPauseVisible(cardPauseButton, two);
            SetPauseVisible(cutscenePauseButton, two);
            SetSpeedRowVisible(cardSpeedButtons, two);
            SetSpeedRowVisible(cutsceneSpeedButtons, two);
            bool taps = !two;
            if (cardPanelTap != null) cardPanelTap.enabled = taps;
            if (cutscenePanelTap != null) cutscenePanelTap.enabled = taps;
            if (cardPortraitTap != null) cardPortraitTap.enabled = taps;
            if (cutscenePortraitTap != null) cutscenePortraitTap.enabled = taps;
            if (cardViewportTap != null) cardViewportTap.enabled = taps;
            if (cutsceneViewportTap != null) cutsceneViewportTap.enabled = taps;
        }

        static void SetPrimaryButton(RectTransform rt, TextMeshProUGUI label, string text, float width)
        {
            if (label != null) label.text = text;
            if (rt == null) return;
            rt.sizeDelta = new Vector2(width, 36f);
            rt.gameObject.SetActive(true);
        }

        static void SetPauseVisible(RectTransform rt, bool on)
        {
            if (rt != null) rt.gameObject.SetActive(on);
        }

        /// <summary>
        /// True when a screen-space label box (origin bottom-left) would sit under an open report card.
        /// OnGUI deposit names draw above every canvas, so they use this to stay off the card (GB-46).
        /// </summary>
        public bool OverlapsLabelBox(Vector2 center, float halfWidth, float halfHeight)
        {
            if (cutscene != null && cutscene.activeSelf) return true;
            if (card == null || !card.activeSelf || weekBriefingPanelRt == null) return false;
            var corners = new Vector3[4];
            weekBriefingPanelRt.GetWorldCorners(corners);
            return center.x + halfWidth > corners[0].x && center.x - halfWidth < corners[2].x
                && center.y + halfHeight > corners[0].y && center.y - halfHeight < corners[2].y;
        }

        public bool IsBlocking => (card != null && card.activeSelf) || (cutscene != null && cutscene.activeSelf);

        /// <summary>Only the briefing card blocks the map — not the whole screen while a hand card is armed.</summary>
        public bool PointerBlocksWorldClicks()
        {
            if (!IsBlocking) return false;
            var cam = null as Camera;
            Vector2 pos = UnityEngine.InputSystem.Mouse.current != null
                ? UnityEngine.InputSystem.Mouse.current.position.ReadValue()
                : (Vector2)Input.mousePosition;

            if (cutscene != null && cutscene.activeSelf && crisisBriefingRootRt != null)
                return RectTransformUtility.RectangleContainsScreenPoint(crisisBriefingRootRt, pos, cam);
            if (card != null && card.activeSelf && weekBriefingPanelRt != null)
                return RectTransformUtility.RectangleContainsScreenPoint(weekBriefingPanelRt, pos, cam);
            return false;
        }

        public bool TryGetContinueScreenPoint(out Vector2 screenBottomLeft)
        {
            screenBottomLeft = default;
            RectTransform rt = cutscene != null && cutscene.activeSelf
                ? cutsceneContinueButton
                : card != null && card.activeSelf ? cardContinueButton : null;
            if (rt == null) return false;
            return UiPlaythroughUtil.TryScreenCenter(rt, out screenBottomLeft);
        }

        /// <summary>Hide the card and give the clock back at the speed it had (1x on a new run): used by load and by the opening briefing.</summary>
        public void Dismiss() => CloseReport(runNext: false, pause: false);

        /// <summary>Pause-choice (t691u): close the report and leave the clock paused.</summary>
        public void DismissPaused() => CloseReport(runNext: false, pause: true);

        /// <summary>Pause-choice (t691u): close the report and run the clock into the next shift.</summary>
        public void DismissAndRunNextShift() => CloseReport(runNext: true, pause: false);

        void CloseReport(bool runNext, bool pause)
        {
            if (gameOver) return;
            if (card != null) card.SetActive(false);
            if (cutscene != null) cutscene.SetActive(false);
            shiftChoiceMode = false;
            exploreDilemmaMode = false;
            var clock = MainGameTimeLapse.Instance;
            if (runNext) clock?.ArmRunWhenHoldReleases();
            else if (pause) clock?.MarkPauseChoice(); // the report's Pause button: stays paused through a waiting Upgrade screen
            // An Upgrade screen that is waiting takes over the hold, so the clock never ticks between the two.
            MainGameHUD.Instance?.PresentUpgradeIfPending();
            if (MainGameHUD.Instance == null || !MainGameHUD.Instance.BriefingBlocksClicks)
            {
                if (runNext) clock?.ReleaseBriefingHoldAndRun();
                else if (pause) clock?.ReleaseBriefingHoldPaused();
                else clock?.ReleaseBriefingHold(); // opening briefing / load: the clock runs at 1x (Brian t481u)
            }
        }

        public void ForceHideForGameOver()
        {
            if (card != null) card.SetActive(false);
            if (cutscene != null) cutscene.SetActive(false);
        }

        void OnBackgroundTap()
        {
            if (shiftChoiceMode || exploreDilemmaMode) return;
            OnContinue();
        }

        void EnsureDilemmaButtons()
        {
            if (dilemmaButtonA != null) return;
            Transform panel = cardContinueButton != null ? cardContinueButton.parent : null;
            if (panel == null) return;
            dilemmaButtonA = MakeDilemmaButton(panel, "Explore Choice A", new Vector2(-200f, 12f), OnExploreChoiceA, out dilemmaLabelA);
            dilemmaButtonB = MakeDilemmaButton(panel, "Explore Choice B", new Vector2(-16f, 12f), OnExploreChoiceB, out dilemmaLabelB);
            dilemmaButtonA.gameObject.SetActive(false);
            dilemmaButtonB.gameObject.SetActive(false);
        }

        static RectTransform MakeDilemmaButton(Transform parent, string name, Vector2 pos, UnityAction action, out TextMeshProUGUI label)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.16f, 0.38f, 0.55f, 1f);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(action);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(168f, 36f);
            label = MakeText(go.transform, "Label", 16f, FontStyles.Bold, Vector2.zero, new Vector2(168f, 36f));
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 10f;
            label.fontSizeMax = 16f;
            var lrt = label.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(4f, 2f);
            lrt.offsetMax = new Vector2(-4f, -2f);
            return rt;
        }

        void OnExploreChoiceA() => CloseExploreDilemma(0);
        void OnExploreChoiceB() => CloseExploreDilemma(1);

        void CloseExploreDilemma(int option)
        {
            if (!exploreDilemmaMode) return;
            exploreDilemmaMode = false;
            if (card != null) card.SetActive(false);
            var colony = MainGameController.Instance?.Colony;
            colony?.ResolveExploreDilemma(option);
            MainGameHUD.Instance?.PresentUpgradeIfPending();
            if (MainGameHUD.Instance == null || !MainGameHUD.Instance.BriefingBlocksClicks)
                MainGameTimeLapse.Instance?.ReleaseBriefingHold();
        }

        void OnPause()
        {
            if (gameOver) return;
            DismissPaused();
        }

        void OnRunAt(MainGameTimeLapse.Speed speed)
        {
            if (gameOver) return;
            var clock = MainGameTimeLapse.Instance;
            if (card != null) card.SetActive(false);
            if (cutscene != null) cutscene.SetActive(false);
            shiftChoiceMode = false;
            clock?.SetSpeed(speed);
            MainGameHUD.Instance?.PresentUpgradeIfPending();
            if (MainGameHUD.Instance == null || !MainGameHUD.Instance.BriefingBlocksClicks)
                clock?.ReleaseBriefingHoldAndRun();
        }

        void WireSpeed(RectTransform[] buttons)
        {
            var speeds = new[] { MainGameTimeLapse.Speed.Normal, MainGameTimeLapse.Speed.Fast, MainGameTimeLapse.Speed.Faster };
            for (int i = 0; i < buttons.Length && i < speeds.Length; i++)
            {
                var s = speeds[i];
                WireContinue(buttons[i], () => OnRunAt(s));
            }
        }

        static void AddSpeedButtons(Transform panel, RectTransform[] into)
        {
            if (panel == null || into == null) return;
            string[] labels = { "1x", "10x", "100x" };
            // Left of Pause (-194): 1x / 2x / 4x, 56px wide.
            float[] x = { -470f, -406f, -342f };
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject(labels[i]);
                go.transform.SetParent(panel, false);
                var img = go.AddComponent<Image>();
                img.color = new Color(0.16f, 0.38f, 0.55f, 1f);
                go.AddComponent<Button>().targetGraphic = img;
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(1f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(1f, 0f);
                rt.anchoredPosition = new Vector2(x[i], 12f);
                rt.sizeDelta = new Vector2(56f, 36f);
                var lbl = MakeText(go.transform, "Label", 20f, FontStyles.Bold, Vector2.zero, new Vector2(56f, 36f));
                lbl.alignment = TextAlignmentOptions.Center;
                lbl.text = labels[i];
                var lrt = lbl.rectTransform;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = Vector2.zero;
                lrt.offsetMax = Vector2.zero;
                go.SetActive(false);
                into[i] = rt;
            }
        }

        static void SetSpeedRowVisible(RectTransform[] buttons, bool on)
        {
            if (buttons == null) return;
            for (int i = 0; i < buttons.Length; i++)
                if (buttons[i] != null) buttons[i].gameObject.SetActive(on);
        }

        void OnContinue()
        {
            if (!gameOver)
            {
                if (shiftChoiceMode) DismissAndRunNextShift();
                else Dismiss(); // opening briefing: Continue starts the clock at 1x
                return;
            }

            Time.timeScale = 1f;
            GameDevTV.RTS.Utilities.TTFastBoot.ReloadActiveScene();
        }

        GameObject MakeCard(
            Transform parent,
            bool fullScreen,
            UnityAction onDismiss,
            out Image suit,
            out Image head,
            out Image visor,
            out TextMeshProUGUI name,
            out TextMeshProUGUI body,
            out TextMeshProUGUI continueLabel,
            out RectTransform continueButton,
            out TextMeshProUGUI pauseLabel,
            out RectTransform pauseButton,
            out Button panelTapBtn,
            out Button portraitTapBtn,
            out Button viewportTapBtn)
        {
            continueButton = null;
            pauseLabel = null;
            pauseButton = null;
            panelTapBtn = null;
            portraitTapBtn = null;
            viewportTapBtn = null;
            var root = new GameObject(fullScreen ? "CrisisCutscene" : "WeekBriefing");
            root.transform.SetParent(parent, false);
            var rootRt = root.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            if (fullScreen)
            {
                var dim = new GameObject("Dim");
                dim.transform.SetParent(root.transform, false);
                var dimImg = dim.AddComponent<Image>();
                dimImg.color = new Color(0.02f, 0.03f, 0.05f, 0.82f);
                var dimRt = dim.GetComponent<RectTransform>();
                dimRt.anchorMin = Vector2.zero;
                dimRt.anchorMax = Vector2.one;
                dimRt.offsetMin = Vector2.zero;
                dimRt.offsetMax = Vector2.zero;
            }

            var panel = new GameObject("Card");
            panel.transform.SetParent(root.transform, false);
            var panelImg = panel.AddComponent<Image>();
            panelImg.color = fullScreen
                ? new Color(0.08f, 0.09f, 0.12f, 0.98f)
                : new Color(0.05f, 0.07f, 0.1f, 0.96f);
            panelImg.raycastTarget = true;
            var panelTap = panel.AddComponent<Button>();
            panelTap.transition = Selectable.Transition.None;
            panelTap.targetGraphic = panelImg;
            panelTap.onClick.AddListener(onDismiss);
            panelTapBtn = panelTap;
            var panelRt = panel.GetComponent<RectTransform>();
            if (fullScreen)
            {
                panelRt.anchorMin = new Vector2(0.5f, 0.5f);
                panelRt.anchorMax = new Vector2(0.5f, 0.5f);
                panelRt.pivot = new Vector2(0.5f, 0.5f);
                panelRt.anchoredPosition = Vector2.zero;
                panelRt.sizeDelta = new Vector2(820f, 360f);
                crisisBriefingRootRt = rootRt;
            }
            else
            {
                panelRt.anchorMin = new Vector2(0.5f, 0f);
                panelRt.anchorMax = new Vector2(0.5f, 0f);
                panelRt.pivot = new Vector2(0.5f, 0f);
                panelRt.anchoredPosition = new Vector2(0f, WeekBriefingBottomInset);
                panelRt.sizeDelta = new Vector2(820f, 252f);
                weekBriefingPanelRt = panelRt;
            }

            var portrait = new GameObject("Portrait");
            portrait.transform.SetParent(panel.transform, false);
            suit = portrait.AddComponent<Image>();
            suit.raycastTarget = true;
            var portraitTap = portrait.AddComponent<Button>();
            portraitTap.transition = Selectable.Transition.None;
            portraitTap.targetGraphic = suit;
            portraitTap.onClick.AddListener(onDismiss);
            portraitTapBtn = portraitTap;
            var portraitRt = portrait.GetComponent<RectTransform>();
            if (fullScreen)
            {
                portraitRt.anchorMin = new Vector2(0f, 0.5f);
                portraitRt.anchorMax = new Vector2(0f, 0.5f);
                portraitRt.pivot = new Vector2(0f, 0.5f);
                portraitRt.anchoredPosition = new Vector2(16f, 0f);
            }
            else
            {
                portraitRt.anchorMin = new Vector2(0f, 1f);
                portraitRt.anchorMax = new Vector2(0f, 1f);
                portraitRt.pivot = new Vector2(0f, 1f);
                portraitRt.anchoredPosition = new Vector2(16f, -10f);
            }
            portraitRt.sizeDelta = fullScreen ? new Vector2(150f, 210f) : new Vector2(92f, 128f);

            var headGo = new GameObject("Head");
            headGo.transform.SetParent(portrait.transform, false);
            head = headGo.AddComponent<Image>();
            head.sprite = CircleSprite();
            var headRt = head.rectTransform;
            headRt.anchorMin = new Vector2(0.5f, 1f);
            headRt.anchorMax = new Vector2(0.5f, 1f);
            headRt.pivot = new Vector2(0.5f, 1f);
            headRt.anchoredPosition = new Vector2(0f, -8f);
            headRt.sizeDelta = fullScreen ? new Vector2(86f, 86f) : new Vector2(52f, 52f);

            var visorGo = new GameObject("Visor");
            visorGo.transform.SetParent(headGo.transform, false);
            visor = visorGo.AddComponent<Image>();
            var visorRt = visor.rectTransform;
            visorRt.anchorMin = new Vector2(0.5f, 0.5f);
            visorRt.anchorMax = new Vector2(0.5f, 0.5f);
            visorRt.sizeDelta = fullScreen ? new Vector2(64f, 16f) : new Vector2(38f, 10f);

            name = MakeAnchoredText(panel.transform, "Name", fullScreen ? 26f : 21f, FontStyles.Bold,
                fullScreen
                    ? (new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(190f, -80f), new Vector2(-24f, -10f))
                    : (new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(112f, -62f), new Vector2(-16f, -8f)));
            body = MakeSpeechScrollBody(panel.transform, fullScreen, onDismiss, out ScrollRect bodyScroll, out viewportTapBtn);
            if (fullScreen)
                crisisBodyScroll = bodyScroll;
            else
                cardBodyScroll = bodyScroll;
            if (bodyScroll != null)
                bodyScroll.verticalNormalizedPosition = 1f;

            var buttonGo = new GameObject("Continue");
            buttonGo.transform.SetParent(panel.transform, false);
            var buttonImg = buttonGo.AddComponent<Image>();
            buttonImg.color = new Color(0.16f, 0.38f, 0.55f, 1f);
            var button = buttonGo.AddComponent<Button>();
            button.targetGraphic = buttonImg;
            var buttonRt = buttonGo.GetComponent<RectTransform>();
            buttonRt.anchorMin = new Vector2(1f, 0f);
            buttonRt.anchorMax = new Vector2(1f, 0f);
            buttonRt.pivot = new Vector2(1f, 0f);
            buttonRt.anchoredPosition = new Vector2(-16f, 12f);
            buttonRt.sizeDelta = new Vector2(140f, 36f);
            continueButton = buttonRt;
            var buttonLabel = MakeText(buttonGo.transform, "Label", 20f, FontStyles.Bold, Vector2.zero, new Vector2(140f, 36f));
            buttonLabel.alignment = TextAlignmentOptions.Center;
            buttonLabel.text = "Continue";
            continueLabel = buttonLabel;
            var labelRt = buttonLabel.rectTransform;
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;

            var pauseGo = new GameObject("Pause");
            pauseGo.transform.SetParent(panel.transform, false);
            var pauseImg = pauseGo.AddComponent<Image>();
            pauseImg.color = new Color(0.32f, 0.28f, 0.2f, 1f);
            pauseGo.AddComponent<Button>().targetGraphic = pauseImg;
            var pauseRt = pauseGo.GetComponent<RectTransform>();
            pauseRt.anchorMin = new Vector2(1f, 0f);
            pauseRt.anchorMax = new Vector2(1f, 0f);
            pauseRt.pivot = new Vector2(1f, 0f);
            pauseRt.anchoredPosition = new Vector2(-194f, 12f);
            pauseRt.sizeDelta = new Vector2(140f, 36f);
            pauseButton = pauseRt;
            var pauseLbl = MakeText(pauseGo.transform, "Label", 20f, FontStyles.Bold, Vector2.zero, new Vector2(140f, 36f));
            pauseLbl.alignment = TextAlignmentOptions.Center;
            pauseLbl.text = "Pause";
            pauseLabel = pauseLbl;
            var pauseLblRt = pauseLbl.rectTransform;
            pauseLblRt.anchorMin = Vector2.zero;
            pauseLblRt.anchorMax = Vector2.one;
            pauseLblRt.offsetMin = Vector2.zero;
            pauseLblRt.offsetMax = Vector2.zero;
            pauseGo.SetActive(false);

            return root;
        }

        static void WireContinue(RectTransform rt, UnityAction action)
        {
            if (rt == null) return;
            var btn = rt.GetComponent<Button>();
            if (btn != null) btn.onClick.AddListener(action);
        }

        static void ApplyPortrait(Image suit, Image head, Image visor, MainGameBriefingTone tone)
        {
            Color suitColor;
            Color skin;
            Color glass;
            if (tone == MainGameBriefingTone.Crisis)
            {
                suitColor = new Color(0.16f, 0.18f, 0.24f, 1f);
                skin = new Color(0.78f, 0.74f, 0.7f, 1f);
                glass = new Color(0.9f, 0.22f, 0.22f, 1f);
            }
            else if (tone == MainGameBriefingTone.Concern)
            {
                suitColor = new Color(0.48f, 0.28f, 0.16f, 1f);
                skin = new Color(0.86f, 0.64f, 0.48f, 1f);
                glass = new Color(0.95f, 0.55f, 0.25f, 1f);
            }
            else
            {
                suitColor = new Color(0.2f, 0.4f, 0.38f, 1f);
                skin = new Color(0.93f, 0.78f, 0.62f, 1f);
                glass = new Color(0.45f, 0.86f, 0.95f, 1f);
            }
            if (suit != null) suit.color = suitColor;
            if (head != null) head.color = skin;
            if (visor != null) visor.color = glass;
        }

        static TextMeshProUGUI MakeSpeechScrollBody(Transform panel, bool fullScreen, UnityAction onDismiss, out ScrollRect scroll, out Button viewportTapBtn)
        {
            scroll = null;
            var scrollGo = new GameObject("SpeechScroll");
            scrollGo.transform.SetParent(panel, false);
            scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 20f;
            var scrollRt = scrollGo.GetComponent<RectTransform>();
            if (fullScreen)
            {
                scrollRt.anchorMin = new Vector2(0f, 0f);
                scrollRt.anchorMax = new Vector2(1f, 1f);
                scrollRt.offsetMin = new Vector2(190f, 52f);
                scrollRt.offsetMax = new Vector2(-24f - MainGameUiScrollbar.Width - 4f, -86f);
            }
            else
            {
                scrollRt.anchorMin = new Vector2(0f, 0f);
                scrollRt.anchorMax = new Vector2(1f, 1f);
                scrollRt.offsetMin = new Vector2(112f, 52f);
                scrollRt.offsetMax = new Vector2(-16f - MainGameUiScrollbar.Width - 4f, -66f);
            }

            var viewportGo = new GameObject("Viewport");
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewportRt = viewportGo.AddComponent<RectTransform>();
            viewportRt.anchorMin = Vector2.zero;
            viewportRt.anchorMax = Vector2.one;
            viewportRt.offsetMin = viewportRt.offsetMax = Vector2.zero;
            viewportGo.AddComponent<RectMask2D>();
            var viewportImg = viewportGo.AddComponent<Image>();
            viewportImg.color = Color.clear;
            viewportImg.raycastTarget = true;
            var viewportTap = viewportGo.AddComponent<Button>();
            viewportTap.transition = Selectable.Transition.None;
            viewportTap.targetGraphic = viewportImg;
            viewportTap.onClick.AddListener(onDismiss);
            viewportTapBtn = viewportTap;
            scroll.viewport = viewportRt;

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(viewportGo.transform, false);
            var contentRt = contentGo.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, 120f);
            scroll.content = contentRt;

            var body = MakeText(contentGo.transform, "Speech", fullScreen ? 22f : 19f, FontStyles.Normal,
                Vector2.zero, new Vector2(0f, 120f));
            body.rectTransform.anchorMin = new Vector2(0f, 1f);
            body.rectTransform.anchorMax = new Vector2(1f, 1f);
            body.rectTransform.pivot = new Vector2(0.5f, 1f);
            body.rectTransform.offsetMin = Vector2.zero;
            body.rectTransform.offsetMax = Vector2.zero;
            body.textWrappingMode = TextWrappingModes.Normal;
            body.overflowMode = TextOverflowModes.Overflow;
            // Visible scrollbar for long reports (GB-46); it sits beside the text on the panel and hides when everything fits.
            MainGameUiScrollbar.Add(panel, scroll, fullScreen ? 24f : 16f, fullScreen ? 86f : 66f, 52f);
            return body;
        }

        /// <summary>
        /// Long Mara Voss briefings were cut off at the bottom. Grow the panel (upward —
        /// it is bottom-pivoted for week cards, centered for crisis) to fit the speech,
        /// capped below the top banner; anything beyond the cap scrolls. Always start at the top.
        /// </summary>
        static void FitPanelToSpeech(ScrollRect scroll, bool crisis)
        {
            if (scroll?.content == null) return;
            var panelRt = scroll.transform.parent as RectTransform;
            if (panelRt == null) return;
            float chrome = crisis ? 52f + 86f : 52f + 66f;
            float minH = crisis ? 360f : 252f;
            float maxH = crisis
                ? 1080f - 2f * (MainGameUiLayout.BannerHeight + 12f)
                : 1080f - WeekBriefingBottomInset - MainGameUiLayout.BannerHeight - 16f;
            float want = scroll.content.sizeDelta.y + chrome + 6f;
            float h = Mathf.Clamp(want, minH, Mathf.Max(minH, maxH));
            panelRt.sizeDelta = new Vector2(panelRt.sizeDelta.x, h);
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 1f;
            scroll.content.anchoredPosition = Vector2.zero;
        }

        static void ResizeSpeechContent(TextMeshProUGUI body, ScrollRect scroll)
        {
            if (body == null || scroll?.content == null) return;
            body.ForceMeshUpdate();
            float h = Mathf.Max(80f, body.preferredHeight + 8f);
            scroll.content.sizeDelta = new Vector2(0f, h);
            var rt = body.rectTransform;
            rt.sizeDelta = new Vector2(0f, h);
        }

        static TextMeshProUGUI MakeAnchoredText(
            Transform parent,
            string name,
            float size,
            FontStyles style,
            (Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax) layout)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.color = Color.white;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            var rt = tmp.rectTransform;
            // Pivot first: changing it after the offsets moved the box (the speaker name drew over the portrait, GB-46).
            rt.pivot = new Vector2(0f, 1f);
            rt.anchorMin = layout.anchorMin;
            rt.anchorMax = layout.anchorMax;
            rt.offsetMin = layout.offsetMin;
            rt.offsetMax = layout.offsetMax;
            return tmp;
        }

        static TextMeshProUGUI MakeText(Transform parent, string name, float size, FontStyles style, Vector2 pos, Vector2 box)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.color = Color.white;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            var rt = tmp.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = box;
            return tmp;
        }

        static Sprite CircleSprite()
        {
            if (circle != null) return circle;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            float radius = size * 0.5f - 1f;
            var center = new Vector2(radius, radius);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), center);
                    pixels[y * size + x] = d <= radius ? Color.white : Color.clear;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            circle = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            return circle;
        }
    }
}
