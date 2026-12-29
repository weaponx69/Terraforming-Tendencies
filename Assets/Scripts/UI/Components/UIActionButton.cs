using System.Collections.Generic;
using System.Linq;
using GameDevTV.RTS.Commands;
using GameDevTV.RTS.TechTree;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI;
using GameDevTV.RTS.Utilities;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI.Components
{
    [RequireComponent(typeof(Button))]
    public class UIActionButton : MonoBehaviour, IUIElement<BaseCommand, IEnumerable<AbstractCommandable>, UnityAction>, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private Image icon;
        [SerializeField] private TextMeshProUGUI label;
        [SerializeField] private Tooltip tooltip;

        private bool isActive;
        public bool IsActive => isActive;
        private RectTransform rectTransform;
        private Button button;
        private Image buttonImage;
        private Outline goalOutline;
        private TextMeshProUGUI goalBadge;
        private TextMeshProUGUI costLabel;
        private TextMeshProUGUI effectLabel;
        private Color defaultButtonColor = Color.white;
        private string goalKey = string.Empty;
        private bool picked;
        private int slotHandIndex = -1;
        private bool slotIsSurvey;

        /// <summary>Hand index bound to this slot (UI playthrough).</summary>
        public int HandIndexForPlaythrough => slotHandIndex;

        private static readonly string MATERIALS_FORMAT = "{0} Materials";
        private static readonly string DEPENDENCY_FORMAT_NO_COMMA = "<color=#AC0000>{0}</color>.";
        private static readonly string DEPENDENCY_FORMAT_COMMA = "<color=#AC0000>{0}</color>, ";

        private void Awake()
        {
            button = GetComponent<Button>();
            rectTransform = GetComponent<RectTransform>();
            buttonImage = GetComponent<Image>();
            if (icon == null)
            {
                var iconT = transform.Find("Icon");
                if (iconT != null)
                    icon = iconT.GetComponent<Image>();
            }
            if (buttonImage != null)
            {
                defaultButtonColor = buttonImage.color;
            }
            if (button == null)
            {
                Debug.LogWarning($"[UIActionButton] Missing Button component on {name}. The [RequireComponent] attribute should auto-add one.", this);
            }
            Disable();
        }

        public void EnableFor(BaseCommand command, IEnumerable<AbstractCommandable> selectedUnits, UnityAction onClick)
        {
            EnableFor(command, selectedUnits, onClick, null, -1);
        }

        public void EnableFor(
            BaseCommand command,
            IEnumerable<AbstractCommandable> selectedUnits,
            UnityAction onClick,
            string cardGoal)
        {
            EnableFor(command, selectedUnits, onClick, cardGoal, -1);
        }

        public void EnableFor(
            BaseCommand command,
            IEnumerable<AbstractCommandable> selectedUnits,
            UnityAction onClick,
            string cardGoal,
            int materialsCostOverride)
        {
            if (button == null) return;

            int reboundHand = -1;
            if (command is BuildBuildingCommand bbcRebind && bbcRebind.HandIndex >= 0)
                reboundHand = bbcRebind.HandIndex;
            else if (command is PlayCardCommand pcRebind && pcRebind.HandIndex >= 0)
                reboundHand = pcRebind.HandIndex;

            button.onClick.RemoveAllListeners();
            SetIcon(command.Icon);
            EnsureCardTextLayout();
            SetLabel(command.Name);
            SetEffectTag(command);
            int cost = materialsCostOverride >= 0 ? materialsCostOverride : ResolveMaterialsCost(command);
            SetCost(command, cost);
            button.interactable = selectedUnits == null || selectedUnits.Any((unit) => !command.IsLocked(new CommandContext(unit, new RaycastHit())));
            button.onClick.AddListener(() =>
            {
                ClickPulse();
                onClick?.Invoke();
            });
            isActive = true;
            if (buttonImage != null)
            {
                // Readable card plate — translucent so icon/text stay clear.
                Color c = defaultButtonColor;
                c.a = Mathf.Clamp(c.a, 0.55f, 0.92f);
                if (c.a < 0.4f) c.a = 0.7f;
                buttonImage.color = c;
                buttonImage.raycastTarget = true;
            }
            ApplyGoalAccent(cardGoal);

            if (reboundHand >= 0 && reboundHand == PlayerInput.PickedHandIndex)
                SetPicked(true);

            if (command is BuildBuildingCommand buildCmd && buildCmd.Building != null)
            {
                ColonyActManager.GetTileValues(buildCmd.Building, out int score, out _, out string tag);
                EnsureGoalBadge();
                if (goalBadge != null)
                {
                    goalBadge.gameObject.SetActive(true);
                    // Heat/Atmos: spell out the partner so pink Atmos cards are not read as Water.
                    if (tag == "Heat")
                    {
                        goalBadge.SetText($"+{score}\nPlay w/ Atmos\n→ Water card");
                        goalBadge.fontSize = 12f;
                        StretchGoalBadgeForCombo();
                    }
                    else if (tag == "Air")
                    {
                        goalBadge.SetText($"+{score}\nPlay w/ Heat\n→ Water card");
                        goalBadge.fontSize = 12f;
                        StretchGoalBadgeForCombo();
                    }
                    else if (!string.IsNullOrEmpty(goalKey))
                    {
                        goalBadge.SetText($"+{score}\n{TerraformingGoalColors.ShortLabel(goalKey)}");
                        goalBadge.fontSize = 14f;
                        ResetGoalBadgeLayout();
                    }
                    else
                    {
                        goalBadge.SetText($"+{score}");
                        goalBadge.fontSize = 14f;
                        ResetGoalBadgeLayout();
                    }
                }
            }

            // PK 25 (a): the Regolith Processor card says what it makes, not a Combolands score.
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive && goalBadge != null
                && command is BuildBuildingCommand rpCmd && rpCmd.Building != null
                && GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(rpCmd.Building, out var rpId)
                && rpId == GameDevTV.RTS.MainGame.MainGameBuildingId.RegolithProcessor)
            {
                goalBadge.gameObject.SetActive(true);
                goalBadge.SetText(GameDevTV.RTS.MainGame.MainGameColony.RegolithProcessorBadgeText());
                goalBadge.fontSize = 12f;
            }

            // PK 25 (b): the CO2 Collector card says what it gathers.
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive && goalBadge != null
                && command is BuildBuildingCommand coCmd && coCmd.Building != null
                && GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(coCmd.Building, out var coId)
                && coId == GameDevTV.RTS.MainGame.MainGameBuildingId.Co2Collector)
            {
                goalBadge.gameObject.SetActive(true);
                goalBadge.SetText(GameDevTV.RTS.MainGame.MainGameColony.Co2CollectorBadgeText());
                goalBadge.fontSize = 12f;
            }

            // PK item 67: the Waste Recycler card says how much waste it processes.
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive && goalBadge != null
                && command is BuildBuildingCommand wrCmd && wrCmd.Building != null
                && GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(wrCmd.Building, out var wrId)
                && wrId == GameDevTV.RTS.MainGame.MainGameBuildingId.WasteRecycler)
            {
                goalBadge.gameObject.SetActive(true);
                goalBadge.SetText(GameDevTV.RTS.MainGame.MainGameColony.WasteRecyclerBadgeText());
                goalBadge.fontSize = 12f;
            }

            // PK 26: research-tree building cards say what they make.
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive && goalBadge != null
                && command is BuildBuildingCommand tCmd && tCmd.Building != null
                && GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(tCmd.Building, out var tId))
            {
                string tb = tId switch
                {
                    GameDevTV.RTS.MainGame.MainGameBuildingId.ScienceLab => GameDevTV.RTS.MainGame.MainGameColony.ScienceLabBadgeText(),
                    GameDevTV.RTS.MainGame.MainGameBuildingId.SabatierPlant => GameDevTV.RTS.MainGame.MainGameColony.SabatierBadgeText(),
                    GameDevTV.RTS.MainGame.MainGameBuildingId.SmallReactor => GameDevTV.RTS.MainGame.MainGameColony.SmallReactorBadgeText(),
                    GameDevTV.RTS.MainGame.MainGameBuildingId.Kilopower => GameDevTV.RTS.MainGame.MainGameColony.KilopowerBadgeText(),
                    GameDevTV.RTS.MainGame.MainGameBuildingId.ColonyReactor => GameDevTV.RTS.MainGame.MainGameColony.ColonyReactorBadgeText(),
                    GameDevTV.RTS.MainGame.MainGameBuildingId.PowerCable => GameDevTV.RTS.MainGame.MainGameColony.PowerCableBadgeText(),
                    GameDevTV.RTS.MainGame.MainGameBuildingId.GhgFactory => GameDevTV.RTS.MainGame.MainGameColony.GhgFactoryBadgeText(),
                    GameDevTV.RTS.MainGame.MainGameBuildingId.ModerateHeater => GameDevTV.RTS.MainGame.MainGameColony.ModerateHeaterBadgeText(),
                    GameDevTV.RTS.MainGame.MainGameBuildingId.WaterPump => GameDevTV.RTS.MainGame.MainGameColony.WaterPumpBadgeText(),
                    GameDevTV.RTS.MainGame.MainGameBuildingId.OutdoorFarm => GameDevTV.RTS.MainGame.MainGameColony.OutdoorFarmBadgeText(),
                    GameDevTV.RTS.MainGame.MainGameBuildingId.Habitat => $"+{GameDevTV.RTS.MainGame.MainGameData.Get(GameDevTV.RTS.MainGame.MainGameBuildingId.Habitat).Beds}\nBEDS",
                    _ => null
                };
                if (tb != null)
                {
                    goalBadge.gameObject.SetActive(true);
                    goalBadge.SetText(tb);
                    goalBadge.fontSize = 12f;
                }
            }

            if (tooltip != null)
            {
                try
                {
                    tooltip.SetText(GetTooltipText(command, cardGoal) + MainGameRiskTooltip(command));
                }
                catch (System.Exception)
                {
                    // Tooltip text component may not be properly set up — ignore
                }
            }

            RefreshCardTextContrast();
        }

        public void Disable()
        {
            SetIcon(null);
            SetLabel(null);
            SetEffectTag(null);
            SetCost(null, -1);
            ClearGoalAccent();
            if (button != null)
            {
                button.interactable = false;
                button.onClick.RemoveAllListeners();
            }
            isActive = false;
            SetPicked(false);
            slotHandIndex = -1;
            slotIsSurvey = false;
            CancelInvoke();

            // Empty slots should not leave opaque chrome boxes on screen.
            if (buttonImage != null)
            {
                Color c = buttonImage.color;
                c.a = 0f;
                buttonImage.color = c;
                buttonImage.raycastTarget = false;
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (isActive && tooltip != null)
            {
                Invoke(nameof(ShowTooltip), tooltip.HoverDelay);
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (tooltip != null)
            {
                tooltip.Hide();
            }
            CancelInvoke();
        }

        private void ShowTooltip()
        {
            if (tooltip == null) return;
            tooltip.Show();
            var tipRt = tooltip.RectTransform;
            if (tipRt == null || rectTransform == null) return;

            // HGW-364: Position tooltip cleanly above the hovered card and strictly above the bottom timeline/Skip buttons.
            Canvas canvas = tipRt.GetComponentInParent<Canvas>();
            float scale = canvas != null && canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;
            float cardW = rectTransform.rect.width * scale;
            float cardH = rectTransform.rect.height * scale;
            float tipW = tipRt.rect.width * scale;
            float tipH = tipRt.rect.height * scale;

            float x = rectTransform.position.x;
            float y = rectTransform.position.y + cardH * 0.5f + tipH * 0.5f + 14f * scale;

            float timelineClear = (Mathf.Max(MainGameTimelineUI.CurrentVisualHeight, MainGameUiLayout.TimelineStripHeight) + 20f) * scale;
            float minY = timelineClear + tipH * tipRt.pivot.y;
            float maxY = Screen.height - 16f * scale - tipH * (1f - tipRt.pivot.y);
            float minX = 16f * scale + tipW * tipRt.pivot.x;
            float maxX = Screen.width - 16f * scale - tipW * (1f - tipRt.pivot.x);

            if (maxX >= minX) x = Mathf.Clamp(x, minX, maxX);
            if (maxY >= minY) y = Mathf.Clamp(y, minY, maxY);
            else y = Mathf.Max(y, minY);

            tipRt.position = new Vector2(x, y);
        }

        /// <summary>
        /// Keep title + cost inside the card face (previous layout hung text below the button).
        /// </summary>
        private void EnsureCardTextLayout()
        {
            if (label == null)
            {
                GameObject labelGO = new GameObject("Label", typeof(TextMeshProUGUI));
                labelGO.transform.SetParent(transform, false);
                label = labelGO.GetComponent<TextMeshProUGUI>();
            }

            label.fontSize = 22f;
            label.fontSizeMin = 16f;
            label.fontSizeMax = 22f;
            label.enableAutoSizing = true;
            label.alignment = TextAlignmentOptions.Bottom;
            label.color = Color.black;
            label.fontStyle = FontStyles.Bold;
            label.richText = true;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            label.margin = new Vector4(8f, 4f, 8f, 6f);

            RectTransform labelRt = label.rectTransform;
            labelRt.anchorMin = new Vector2(0.04f, 0.02f);
            labelRt.anchorMax = new Vector2(0.96f, 0.32f);
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;
            labelRt.pivot = new Vector2(0.5f, 0f);
            RefreshCardTextContrast();

            // Cosmetic fix (PK 26 brief): hand cards are cloned from a template, and this private field is not
            // serialized, so a clone used to add a second "Cost" child on top of the copied one (two cost texts
            // overlapping "1 colony shift"). Reuse the first "Cost" child and remove any extras.
            if (costLabel == null || costLabel.transform.parent != transform)
            {
                costLabel = null;
                for (int ci = transform.childCount - 1; ci >= 0; ci--)
                {
                    var child = transform.GetChild(ci);
                    if (child.name != "Cost") continue;
                    var tmp = child.GetComponent<TextMeshProUGUI>();
                    if (costLabel == null && tmp != null) { costLabel = tmp; continue; }
                    child.gameObject.SetActive(false);
                    Destroy(child.gameObject);
                }
            }
            if (costLabel == null)
            {
                GameObject costGO = new GameObject("Cost", typeof(TextMeshProUGUI));
                costGO.transform.SetParent(transform, false);
                costLabel = costGO.GetComponent<TextMeshProUGUI>();
            }

            // Top-left cost chip — always above the icon, hard to miss.
            costLabel.fontSize = 20f;
            costLabel.fontStyle = FontStyles.Bold;
            costLabel.alignment = TextAlignmentOptions.TopLeft;
            costLabel.color = Color.black;
            costLabel.richText = true;
            costLabel.raycastTarget = false;
            costLabel.margin = new Vector4(10f, 8f, 4f, 2f);
            // "16 materials" used to break mid-word ("material / s") in the narrow chip.
            costLabel.textWrappingMode = TextWrappingModes.Normal;
            costLabel.enableAutoSizing = true;
            costLabel.fontSizeMin = 12f;
            costLabel.fontSizeMax = 20f;
            costLabel.overflowMode = TextOverflowModes.Overflow;
            if (label != null && label.font != null) costLabel.font = label.font;
            RectTransform costRt = costLabel.rectTransform;
            // Left half only: the top-right goal / "+N POWER" badge owns the right half, so they never collide.
            costRt.anchorMin = new Vector2(0.04f, 0.70f);
            costRt.anchorMax = new Vector2(0.50f, 0.98f);
            costRt.offsetMin = Vector2.zero;
            costRt.offsetMax = Vector2.zero;
            costRt.pivot = new Vector2(0f, 1f);
            label.transform.SetAsLastSibling();
            costLabel.transform.SetAsLastSibling();
        }

        public void BindSlot(int handIndex, bool surveyCard)
        {
            slotHandIndex = handIndex;
            slotIsSurvey = surveyCard;
        }

        public void RefreshPicked(int pickedHand, bool surveyLive)
        {
            bool on = isActive && slotHandIndex >= 0
                && (slotHandIndex == pickedHand || (slotIsSurvey && surveyLive));
            SetPicked(on);
        }

        void ClickPulse()
        {
            if (!isActive) return;
            transform.localScale = new Vector3(1.12f, 1.14f, 1f);
        }

        public void SetPicked(bool value)
        {
            if (picked == value) return;
            picked = value;
            EnsureGoalOutline();
            if (goalOutline != null)
            {
                goalOutline.enabled = value;
                goalOutline.effectColor = new Color(1f, 0.82f, 0.15f, 1f);
                goalOutline.effectDistance = new Vector2(4f, -4f);
            }
            if (!value)
                transform.localScale = Vector3.one;
        }

        private void Update()
        {
            if (!picked)
                return;
            float bob = Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6.5f));
            float scale = 1.04f + bob * 0.08f;
            transform.localScale = new Vector3(scale, scale + bob * 0.04f, 1f);
        }

        void RefreshCardTextContrast()
        {
            Color plate = buttonImage != null ? buttonImage.color : defaultButtonColor;
            if (label != null) ApplyReadableCardText(label, plate);
            if (costLabel != null) ApplyReadableCardText(costLabel, plate);
            if (goalBadge != null) ApplyReadableCardText(goalBadge, plate);
        }

        /// <summary>Light text on dark card plates; dark text on pale plates.</summary>
        static void ApplyReadableCardText(TextMeshProUGUI tmp, Color plateColor)
        {
            if (tmp == null) return;
            float lum = 0.2126f * plateColor.r + 0.7152f * plateColor.g + 0.0722f * plateColor.b;
            bool darkPlate = lum < 0.48f;
            tmp.color = darkPlate ? new Color(0.97f, 0.98f, 1f, 1f) : new Color(0.08f, 0.08f, 0.1f, 1f);
            var outline = tmp.GetComponent<UnityEngine.UI.Outline>();
            if (outline == null) outline = tmp.gameObject.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = darkPlate
                ? new Color(0f, 0f, 0f, 0.88f)
                : new Color(1f, 1f, 1f, 0.78f);
            outline.effectDistance = new Vector2(1.2f, -1.2f);
            outline.enabled = true;
        }

        /// <summary>Clarity pass (t690u): a plain effect label (+heat, +air +water ...) above the name on planetary project cards.</summary>
        private void SetEffectTag(BaseCommand command)
        {
            string tag = null;
            if (command is PlayCardCommand pcc && CardDeckController.Instance != null
                && pcc.HandIndex >= 0 && pcc.HandIndex < CardDeckController.Instance.Hand.Count
                && CardDeckController.Instance.Hand[pcc.HandIndex] is PlanetProjectCardSO projectCard)
                tag = MainGameWorksData.Def(projectCard.project).Tag;
            if (effectLabel == null)
            {
                for (int ci = transform.childCount - 1; ci >= 0; ci--)
                {
                    var child = transform.GetChild(ci);
                    if (child.name != "Effect Tag") continue;
                    var tmp = child.GetComponentInChildren<TextMeshProUGUI>(true);
                    if (effectLabel == null && tmp != null) { effectLabel = tmp; continue; }
                    child.gameObject.SetActive(false);
                    Destroy(child.gameObject);
                }
            }
            if (string.IsNullOrEmpty(tag))
            {
                if (effectLabel != null) effectLabel.transform.parent.gameObject.SetActive(false);
                return;
            }
            if (effectLabel == null)
            {
                var go = new GameObject("Effect Tag", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(transform, false);
                var plate = go.GetComponent<Image>();
                plate.color = new Color(0.05f, 0.28f, 0.12f, 0.92f);
                plate.raycastTarget = false;
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.06f, 0.33f); rt.anchorMax = new Vector2(0.94f, 0.47f);
                rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
                var tgo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
                tgo.transform.SetParent(go.transform, false);
                effectLabel = tgo.GetComponent<TextMeshProUGUI>();
                var trt = effectLabel.rectTransform;
                trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(3f, 0f); trt.offsetMax = new Vector2(-3f, 0f);
                effectLabel.alignment = TextAlignmentOptions.Center;
                effectLabel.fontStyle = FontStyles.Bold;
                effectLabel.enableAutoSizing = true;
                effectLabel.fontSizeMin = 8f; effectLabel.fontSizeMax = 15f;
                effectLabel.textWrappingMode = TextWrappingModes.Normal;
                effectLabel.overflowMode = TextOverflowModes.Overflow;
                effectLabel.raycastTarget = false;
                effectLabel.color = new Color(0.85f, 1f, 0.85f, 1f);
                if (label != null && label.font != null) effectLabel.font = label.font;
            }
            effectLabel.text = tag;
            effectLabel.transform.parent.gameObject.SetActive(true);
            effectLabel.gameObject.SetActive(true);
        }

        private void SetLabel(string text)
        {
            EnsureCardTextLayout();
            if (label != null)
            {
                label.text = text ?? "";
                label.gameObject.SetActive(!string.IsNullOrEmpty(text));
            }
        }

        private void SetCost(BaseCommand command, int materialsCost)
        {
            EnsureCardTextLayout();
            if (costLabel == null) return;

            if (materialsCost < 0)
            {
                costLabel.gameObject.SetActive(false);
                costLabel.text = "";
                return;
            }

            costLabel.gameObject.SetActive(true);
            // PK item 37: only builds and projects carry a duration (Survey Team / Orbital Scan read "7 workdays" otherwise).
            int weeks = GameDevTV.RTS.MainGame.MainGameController.IsActive ? 0 : 1;
            if (command is BuildBuildingCommand bbc && bbc.Building != null)
                weeks = CardDeckController.GetWeekCost(bbc.Building);
            else if (command is PlayCardCommand pcc && CardDeckController.Instance != null
                && pcc.HandIndex >= 0 && pcc.HandIndex < CardDeckController.Instance.Hand.Count
                && CardDeckController.Instance.Hand[pcc.HandIndex] is PlanetProjectCardSO projectCard)
                weeks = projectCard.Shifts;

            string weekPart = weeks > 0 || !GameDevTV.RTS.MainGame.MainGameController.IsActive ? FormatWeekCost(weeks) : "Now";
            // Part C (2026-12-11): MainGame build cards show crew-hours and workdays with the normal crew.
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive && command is BuildBuildingCommand bbc2 && bbc2.Building != null
                && GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(bbc2.Building, out var mgId)
                && GameDevTV.RTS.MainGame.MainGameData.CrewHoursFor(mgId) > 0f)
            {
                float ch = GameDevTV.RTS.MainGame.MainGameController.Instance?.Colony?.CrewHoursForJob(mgId) ?? GameDevTV.RTS.MainGame.MainGameData.CrewHoursFor(mgId);
                weekPart = $"{System.Math.Round(ch)} crew-h";
            }
            if (materialsCost > 0)
                costLabel.text = $"{weekPart}\n{materialsCost} Mat";
            else
                costLabel.text = weekPart;
            RefreshCardTextContrast();
        }

        private static string FormatWeekCost(int weeks)
        {
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive)
                return GameDevTV.RTS.MainGame.MainGameColonyTime.FormatBuildWeeks(weeks);
            if (weeks <= 0) return "0 Weeks";
            if (weeks == 1) return "1 Week";
            return $"{weeks} Weeks";
        }

        private static int ResolveMaterialsCost(BaseCommand command)
        {
            if (command is BuildBuildingCommand buildingCommand && buildingCommand.Building != null)
            {
                return ReservedSiteBuildUtility.GetMaterialsCost(buildingCommand.Building);
            }

            if (command is BuildUnitCommand unitCommand && unitCommand.Unit?.Cost != null)
            {
                return Mathf.FloorToInt(
                    unitCommand.Unit.Cost.Minerals * Supplies.MineralsToMaterialsRateStatic
                    + unitCommand.Unit.Cost.Gas * Supplies.GasToMaterialsRateStatic);
            }

            if (command is PlayCardCommand playCard)
            {
                return Mathf.Max(0, playCard.MaterialsCost);
            }

            return 0;
        }

        private void SetIcon(Sprite icon)
        {
            if (this.icon == null) return;

            if (icon == null)
            {
                this.icon.enabled = false;
            }
            else
            {
                this.icon.sprite = icon;
                this.icon.enabled = true;
                this.icon.color = Color.white;
                this.icon.preserveAspect = true;
                this.icon.type = Image.Type.Simple;
            }
        }

        /// <summary>
        /// MainGame hand: show the mineral price. Grey the card when short but keep clicks —
        /// PlayBuildingCard shows the same failure message.
        /// </summary>
        /// <summary><paramref name="cargoText"/> (t737u): ship-cargo / corporation-drop line shown instead of the plain cost.</summary>
        public void ApplyMainGameMinerals(int cost, int have, string cargoText = null)
        {
            if (!string.IsNullOrEmpty(cargoText) && isActive && costLabel != null && cost <= 0)
            {
                costLabel.gameObject.SetActive(true);
                // HGW-195 / HGW-386: keep Ship cargo label to 2 compact lines so it never collides with the card artwork.
                string compact = cargoText.Replace(" · 0 Materials", "").Replace(" · 0 materials", "");
                costLabel.text = compact.Replace(" · ", "\n").Replace("Ship cargo (", "Ship cargo\n(");
                costLabel.color = new Color(0.62f, 0.9f, 1f, 1f);
                return;
            }
            if (cost <= 0 || !isActive) return;
            if (!string.IsNullOrEmpty(cargoText) && cargoText.StartsWith("Corp drop", System.StringComparison.Ordinal) && have >= cost && costLabel != null)
            {
                ApplyMainGameMinerals(cost, have);
                if (costLabel.gameObject.activeSelf) costLabel.text = costLabel.text.Replace("materials", "materials\ncorp drop");
                return;
            }
            bool shortStock = have < cost;
            if (costLabel != null)
            {
                costLabel.gameObject.SetActive(true);
                costLabel.text = shortStock ? $"Need {cost}\nhave {have}" : $"{cost}\nmaterials";
                costLabel.color = shortStock ? new Color(1f, 0.62f, 0.55f, 1f) : costLabel.color;
            }
            if (!shortStock)
            {
                if (button != null)
                    button.interactable = true;
                if (buttonImage != null)
                {
                    Color c = defaultButtonColor;
                    c.a = Mathf.Clamp(c.a, 0.55f, 0.92f);
                    if (c.a < 0.4f) c.a = 0.7f;
                    buttonImage.color = c;
                }
                if (icon != null)
                    icon.color = Color.white;
                RefreshCardTextContrast();
                return;
            }

            if (button != null)
                button.interactable = true;
            if (buttonImage != null)
                buttonImage.color = new Color(0.38f, 0.38f, 0.42f, 0.92f);
            if (icon != null)
                icon.color = new Color(0.45f, 0.45f, 0.48f, 0.9f);
            if (goalOutline != null)
                goalOutline.effectColor = new Color(0.3f, 0.3f, 0.32f, 0.5f);
            RefreshCardTextContrast();
            if (tooltip != null)
                tooltip.SetText($"Need {cost} materials to build this. You have {have}. Hold Space or the timeline to run time while a mineral mine works, or place a cheaper Solar Array first.");
        }

        /// <summary>Card hazards (PK Card disasters): the card's risk on its face, under the cost (or the badge).</summary>
        public void ApplyMainGameRisk(string shortRisk)
        {
            if (string.IsNullOrEmpty(shortRisk) || !isActive) return;
            // Keep card face clean (no overlap over Ship cargo / Materials cost); full risk stays in hover tooltip.
            if (costLabel != null && costLabel.gameObject.activeSelf && !costLabel.text.Contains("risk "))
            {
                int lines = 1;
                for (int i = 0; i < costLabel.text.Length; i++) if (costLabel.text[i] == '\n') lines++;
                if (lines <= 2)
                {
                    var rm = System.Text.RegularExpressions.Regex.Match(shortRisk, @"risk\s+\d+(?:\.\d+)?%");
                    string compact = rm.Success ? rm.Value : shortRisk;
                    string line = shortRisk.Contains("↑")
                        ? $"\n<size=68%><color=#FF6A4A><b>{compact} ↑</b></color></size>"
                        : $"\n<size=68%><color=#FFB07A>{compact}</color></size>";
                    costLabel.text += line;
                }
            }
        }

        /// <summary>MainGame: minerals OK but placement rules block the card (e.g. second ice pad).</summary>
        public void SetMainGameHandHint(string message)
        {
            if (string.IsNullOrEmpty(message) || !isActive) return;
            if (tooltip != null)
                tooltip.SetText(message);
            if (button != null)
                button.interactable = true;
            if (buttonImage != null)
                buttonImage.color = new Color(0.52f, 0.44f, 0.32f, 0.92f);
            if (icon != null)
                icon.color = new Color(0.95f, 0.9f, 0.78f, 0.95f);
        }

        private void ApplyGoalAccent(string goal)
        {
            goalKey = TerraformingGoalColors.IsSectorCompletionGoal(goal) ? goal : string.Empty;
            if (string.IsNullOrEmpty(goalKey))
            {
                ClearGoalAccent();
                return;
            }

            Color accent = TerraformingGoalColors.ForGoal(goalKey);

            if (label != null)
                label.richText = true;

            if (buttonImage != null)
            {
                Color plate = Color.Lerp(defaultButtonColor, accent, 0.28f);
                plate.a = Mathf.Clamp(buttonImage.color.a, 0.55f, 0.92f);
                buttonImage.color = plate;
            }

            EnsureGoalOutline();
            if (goalOutline != null)
            {
                goalOutline.enabled = !string.IsNullOrEmpty(goalKey);
                goalOutline.effectColor = accent;
            }

            EnsureGoalBadge();
            if (goalBadge != null)
            {
                bool show = !string.IsNullOrEmpty(goalKey);
                goalBadge.gameObject.SetActive(show);
                if (show)
                    goalBadge.SetText(TerraformingGoalColors.ShortLabel(goalKey));
            }

            RefreshCardTextContrast();
        }

        private void ClearGoalAccent()
        {
            goalKey = string.Empty;
            if (buttonImage != null) buttonImage.color = defaultButtonColor;
            if (goalOutline != null) goalOutline.enabled = false;
            if (goalBadge != null) goalBadge.gameObject.SetActive(false);
            RefreshCardTextContrast();
        }

        private void EnsureGoalOutline()
        {
            if (goalOutline != null) return;
            goalOutline = GetComponent<Outline>();
            if (goalOutline == null)
            {
                goalOutline = gameObject.AddComponent<Outline>();
            }
            goalOutline.effectDistance = new Vector2(2f, -2f);
            goalOutline.useGraphicAlpha = true;
        }

        private void EnsureGoalBadge()
        {
            if (goalBadge != null) return;

            // HGW-407: a cloned card slot carries the old badge; reuse it so a stale label never sits under the new one.
            for (int ci = transform.childCount - 1; ci >= 0; ci--)
            {
                var child = transform.GetChild(ci);
                if (child.name != "Goal Badge") continue;
                var tmp = child.GetComponent<TextMeshProUGUI>();
                if (goalBadge == null && tmp != null) { goalBadge = tmp; continue; }
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            if (goalBadge != null)
            {
                goalBadge.gameObject.SetActive(false);
                return;
            }

            GameObject badgeGO = new GameObject("Goal Badge", typeof(TextMeshProUGUI));
            badgeGO.transform.SetParent(transform, false);
            goalBadge = badgeGO.GetComponent<TextMeshProUGUI>();
            goalBadge.fontSize = 14f;
            goalBadge.fontStyle = FontStyles.Bold;
            goalBadge.alignment = TextAlignmentOptions.TopRight;
            goalBadge.richText = true;
            goalBadge.raycastTarget = false;
            goalBadge.enableAutoSizing = true;
            goalBadge.fontSizeMin = 8f;
            goalBadge.fontSizeMax = 14f;

            RectTransform rt = goalBadge.rectTransform;
            rt.anchorMin = new Vector2(0.50f, 0.70f);
            rt.anchorMax = new Vector2(0.96f, 0.98f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            if (label != null && label.font != null)
            {
                goalBadge.font = label.font;
            }

            badgeGO.SetActive(false);
        }

        /// <summary>Give Heat/Air combo hints enough vertical room on the card face.</summary>
        private void StretchGoalBadgeForCombo()
        {
            if (goalBadge == null) return;
            RectTransform rt = goalBadge.rectTransform;
            rt.anchorMin = new Vector2(0.50f, 0.62f);
            rt.anchorMax = new Vector2(0.96f, 0.98f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            goalBadge.alignment = TextAlignmentOptions.TopRight;
            goalBadge.textWrappingMode = TextWrappingModes.Normal;
            goalBadge.overflowMode = TextOverflowModes.Overflow;
        }

        private void ResetGoalBadgeLayout()
        {
            if (goalBadge == null) return;
            RectTransform rt = goalBadge.rectTransform;
            rt.anchorMin = new Vector2(0.50f, 0.70f);
            rt.anchorMax = new Vector2(0.96f, 0.98f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        /// <summary>Card hazards (PK Card disasters): the card's risk, shown on hover after the prologue.</summary>
        private static string MainGameRiskTooltip(BaseCommand command)
        {
            if (!GameDevTV.RTS.MainGame.MainGameController.IsActive) return "";
            var colony = GameDevTV.RTS.MainGame.MainGameController.Instance.Colony;
            if (colony == null) return "";
            string risk = "";
            if (command is BuildBuildingCommand rb && rb.Building != null)
                risk = PlayerInput.MainGameRiskCaption(rb);
            else if (command is PlayCardCommand rp && CardDeckController.Instance != null
                     && rp.HandIndex >= 0 && rp.HandIndex < CardDeckController.Instance.Hand.Count
                     && CardDeckController.Instance.Hand[rp.HandIndex] is PlanetProjectCardSO rpc)
                risk = colony.ProjectRiskText(rpc.project);
            return string.IsNullOrEmpty(risk) ? "" : "\n<color=#FF9A5A>" + risk + "</color>";
        }

        public static string MainGameRiskTooltipForTest(BaseCommand command) => MainGameRiskTooltip(command);

        private string GetTooltipText(BaseCommand command, string cardGoal)
        {
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive
                && command is BuildBuildingCommand rpTip && rpTip.Building != null
                && GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(rpTip.Building, out var rpTipId)
                && rpTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.RegolithProcessor)
                return GameDevTV.RTS.MainGame.MainGameColony.RegolithProcessorCardText();
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive
                && command is BuildBuildingCommand coTip && coTip.Building != null
                && GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(coTip.Building, out var coTipId)
                && coTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.Co2Collector)
                return GameDevTV.RTS.MainGame.MainGameColony.Co2CollectorCardText();
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive
                && command is BuildBuildingCommand wrTip && wrTip.Building != null
                && GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(wrTip.Building, out var wrTipId)
                && wrTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.WasteRecycler)
                return GameDevTV.RTS.MainGame.MainGameColony.WasteRecyclerCardText();
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive
                && command is BuildBuildingCommand tTip && tTip.Building != null
                && GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(tTip.Building, out var tTipId))
            {
                if (tTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.ScienceLab) return GameDevTV.RTS.MainGame.MainGameColony.ScienceLabCardText();
                if (tTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.SabatierPlant) return GameDevTV.RTS.MainGame.MainGameColony.SabatierPlantCardText();
                if (tTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.SmallReactor) return GameDevTV.RTS.MainGame.MainGameColony.SmallReactorCardText();
                if (tTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.Kilopower) return GameDevTV.RTS.MainGame.MainGameColony.KilopowerCardText();
                if (tTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.ColonyReactor) return GameDevTV.RTS.MainGame.MainGameColony.ColonyReactorCardText();
                if (tTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.PowerCable) return GameDevTV.RTS.MainGame.MainGameColony.PowerCableCardText();
                if (tTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.GhgFactory) return GameDevTV.RTS.MainGame.MainGameColony.GhgFactoryCardText();
                if (tTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.ModerateHeater) return GameDevTV.RTS.MainGame.MainGameColony.ModerateHeaterCardText();
                if (tTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.WaterPump) return GameDevTV.RTS.MainGame.MainGameColony.WaterPumpCardText();
                if (tTipId == GameDevTV.RTS.MainGame.MainGameBuildingId.OutdoorFarm) return GameDevTV.RTS.MainGame.MainGameColony.OutdoorFarmCardText(GameDevTV.RTS.MainGame.MainGameController.Instance?.Colony);
            }

            string tooltipText = command.Name + "\n";

            BuildingSO building = null;
            if (command is BuildBuildingCommand bbc) building = bbc.Building;

            if (building != null)
            {
                ColonyActManager.GetTileValues(building, out int score, out float hab, out string tag);
                tooltipText = $"<b>+{score} Score</b>  [{tag}]\n{command.Name}\n";
                int weeks = CardDeckController.GetWeekCost(building);
                if (weeks <= 0)
                    tooltipText += "Costs <b>0 Weeks</b> when played.\n";
                else if (weeks == 1)
                    tooltipText += "Costs <b>1 Week</b> when played.\n";
                else
                    tooltipText += $"Costs <b>{weeks} Weeks</b> when played.\n";
                int matCost = ReservedSiteBuildUtility.GetMaterialsCost(building);
                if (matCost > 0)
                    tooltipText += $"Costs <b>{matCost} Materials</b> to place.\n";
                float upkeep = PowerGridManager.GetBuildingPowerUpkeep(building);
                if (upkeep > 0f)
                    tooltipText += $"Needs <b>{upkeep:0.#} Power</b> upkeep to place.\n";
                else
                    tooltipText += "No power upkeep (places freely).\n";
                tooltipText += "Stack near other tiles — <b>combos</b> drive score and faster climate.\n";
                tooltipText += "Right-click building → <b>Demolish</b> (Materials refund). Delete key also works.\n";
                if (hab > 0f) tooltipText += $"Habitability +{hab:F0}\n";

                if (tag == "Heat" || tag == "Air" || tag == "Water")
                    tooltipText += "<b>Climate combo:</b> Edge-join Heat/Air/Water for rate boosts + missing channel cards.\n";
                else if (tag == "Power")
                    tooltipText += "<b>Combo:</b> Next to Industry → Life card; next to Anchor → Mine or Heat card.\n";
                else if (tag == "Industry")
                    tooltipText += "<b>Combo:</b> Next to Power → Life (Oxygen) card.\n";
                else if (tag == "Life")
                    tooltipText += "<b>Combo:</b> Next to Water → housing card.\n";
                else if (BuildingSiteRegistry.IsMineBuilding(building))
                    tooltipText += "Builds automatically on a matching discovered deposit.\n";
            }
            else if (command is PlayCardCommand projCmd && CardDeckController.Instance != null
                && projCmd.HandIndex >= 0 && projCmd.HandIndex < CardDeckController.Instance.Hand.Count
                && CardDeckController.Instance.Hand[projCmd.HandIndex] is PlanetProjectCardSO projTip)
            {
                var pd = MainGameWorksData.Def(projTip.project);
                tooltipText = $"<b>{pd.Name}</b>  [{pd.Tag}]\n{pd.Effect}.\n{pd.Cost} Materials, {MainGameWorksData.FormatYears(pd.DurationYears)}.\n";
            }
            else if (!string.IsNullOrEmpty(cardGoal) && TerraformingGoalColors.IsSectorCompletionGoal(cardGoal))
            {
                tooltipText =
                    $"{TerraformingGoalColors.Colorize(TerraformingGoalColors.ShortLabel(cardGoal), cardGoal)}\n" +
                    $"{command.Name}\n";
            }

            int cost = ResolveMaterialsCost(command);
            if (cost > 0)
            {
                tooltipText += string.Format(MATERIALS_FORMAT, cost) + ". ";
            }

            if (command.IsLocked(new CommandContext(Owner.Player1, null, new RaycastHit()))
                && command is IUnlockableCommand unlockableCommand)
            {
                UnlockableSO[] dependencies = unlockableCommand.GetUnmetDependencies(Owner.Player1);

                if (dependencies.Length > 0)
                {
                    tooltipText += "\nRequires: ";
                }

                for (int i = 0; i < dependencies.Length; i++)
                {
                    tooltipText += i == dependencies.Length - 1
                        ? string.Format(DEPENDENCY_FORMAT_NO_COMMA, dependencies[i].Name)
                        : string.Format(DEPENDENCY_FORMAT_COMMA, dependencies[i].Name);
                }
            }

            if (command is PlayCardCommand)
            {
                return string.IsNullOrEmpty(cardGoal) || !TerraformingGoalColors.IsSectorCompletionGoal(cardGoal)
                    ? command.Name
                    : $"{TerraformingGoalColors.Colorize(TerraformingGoalColors.ShortLabel(cardGoal), cardGoal)}\n{command.Name}";
            }

            return tooltipText;
        }
    }
}
