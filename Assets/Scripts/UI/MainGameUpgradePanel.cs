using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Paused upgrade screen after a story step or terraform goal (PK items 10 and 13).
    /// Reaching it awards Upgrade Points. HGW-178: colonists spend their own points by themselves and the crew's
    /// approval vote and satisfaction update are shown here; the pool pays for buildings (after the prologue beds goal)
    /// together with Materials. Unspent points bank. Done closes it.
    /// </summary>
    public class MainGameUpgradePanel : MonoBehaviour
    {
        Canvas canvas;
        GameObject root;
        RectTransform panelRt;
        TextMeshProUGUI titleText;
        TextMeshProUGUI hintText;
        TextMeshProUGUI pointsText;
        TextMeshProUGUI storyText; // Slice 3 story node: recap, story beat, Next
        Transform colonistList;
        Transform buildingList;
        GameObject buildingsBlock;
        RawImage milestoneArt; // HGW-309: painted picture of the milestone just passed
        Texture buildingPicture;
        // Which attribute each colonist row's Raise button improves (key = colonist id).
        // HGW-178: this screen's crew self-upgrades and approval vote (built once per Upgrade screen by the colony).
        MainGameRoundReport report;
        int buildingRowCount;
        bool open;

        public bool IsOpen => open && root != null && root.activeSelf;

        // The canvas is kept across scene loads, so it must go with this panel: a reload (Main Menu, Continue, Restart)
        // otherwise left an old Upgrade screen on top of the new run (PK item 16, phase 3).
        void OnDestroy()
        {
            if (canvas != null) Destroy(canvas.gameObject);
        }

        public void EnsureBuilt()
        {
            if (canvas != null) return;

            var canvasGo = new GameObject("Upgrade Juncture Canvas");
            canvasGo.transform.SetParent(null, false);
            Object.DontDestroyOnLoad(canvasGo);
            canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5400; // HGW-413: above HUD (500), hand cards, DecisionWindow (1370), ObjectiveBox (1400), ResearchPicker (5000); below Pause (6050)
            canvasGo.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            canvasGo.AddComponent<GraphicRaycaster>();

            root = new GameObject("Root", typeof(RectTransform), typeof(Image), typeof(Button));
            root.transform.SetParent(canvasGo.transform, false);
            var rootRt = root.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;
            var dim = root.GetComponent<Image>();
            dim.color = new Color(0.02f, 0.03f, 0.06f, 1f);
            // HGW-308 (Brian t1561u): Frostpunk 2 style, a soft dark wash that fades toward the screen edges so the scene shows through.
            dim.sprite = BackdropSprite();
            dim.type = Image.Type.Simple;
            dim.raycastTarget = true;
            var dimBtn = root.GetComponent<Button>();
            dimBtn.targetGraphic = dim;
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(Skip);

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root.transform, false);
            panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(1560f, 660f); // HGW-309: room for the milestone picture; still clear of the top HUD banner and the bottom card dock
            panelRt.anchoredPosition = new Vector2(0f, 74f);
            // HGW-308 (Brian t1561u): no outer rectangle at all. Text sits on a wide navy wash that fades out on every side.
            var panelImg = panel.GetComponent<Image>();
            panelImg.sprite = null;
            panelImg.color = new Color(0f, 0f, 0f, 0f);
            AddWash(panel.transform);
            AddEmblem(panel.transform);
            panel.GetComponent<Image>().raycastTarget = true;
            var vlg = panel.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(22, 22, 18, 16);
            vlg.spacing = 8f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            titleText = MakeLabel(panel.transform, "Title", "Upgrade", 28f, FontStyles.Bold);
            titleText.alignment = TextAlignmentOptions.Center;
            titleText.characterSpacing = 6f;
            AddRule(panel.transform, 520f);
            // HGW-309 (Brian t1570u/t1572u): pictures like the situation cards. A painted banner of the milestone just
            // passed sits beside the recap and story text, with soft faded edges so it stays open like the rest.
            var headRow = new GameObject("MilestoneRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            headRow.transform.SetParent(panel.transform, false);
            var hrH = headRow.GetComponent<HorizontalLayoutGroup>();
            hrH.spacing = 28f;
            hrH.childControlWidth = true;
            hrH.childControlHeight = true;
            hrH.childForceExpandWidth = false;
            hrH.childForceExpandHeight = false;
            hrH.childAlignment = TextAnchor.MiddleCenter;
            milestoneArt = MakeMilestoneArt(headRow.transform);
            var headText = new GameObject("MilestoneText", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            headText.transform.SetParent(headRow.transform, false);
            var htV = headText.GetComponent<VerticalLayoutGroup>();
            htV.spacing = 4f;
            htV.childControlWidth = true;
            htV.childControlHeight = true;
            htV.childForceExpandWidth = true;
            htV.childForceExpandHeight = false;
            htV.childAlignment = TextAnchor.MiddleLeft;
            headText.GetComponent<LayoutElement>().flexibleWidth = 1f;

            pointsText = MakeLabel(headText.transform, "Points", "", 20f, FontStyles.Bold);
            pointsText.color = new Color(1f, 0.86f, 0.42f, 1f);
            pointsText.alignment = TextAlignmentOptions.MidlineLeft; // HGW-309: beside the milestone picture
            // Slice 3 (guided story nodes): recap + story beat + Next step, right under the title.
            storyText = MakeLabel(headText.transform, "StoryNode", "", 15f, FontStyles.Normal);
            storyText.color = new Color(0.93f, 0.95f, 1f, 1f);
            storyText.fontSize = 16f;
            var storyLe = storyText.GetComponent<LayoutElement>();
            // HGW-308: follow the text (the Next line can wrap), so it never spills onto the hint.
            storyLe.minHeight = 64f;
            storyLe.preferredHeight = -1f;
            var storyFit = storyText.gameObject.AddComponent<ContentSizeFitter>();
            storyFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            // The line wraps to two lines on a wide roster; give it room so it does not run into the hint (GB-46).
            var pointsLe = pointsText.GetComponent<LayoutElement>();
            pointsLe.minHeight = 54f;
            pointsLe.preferredHeight = -1f; // HGW-308: follow the text so a wrapped line never spills onto the recap
            var pointsFit = pointsText.gameObject.AddComponent<ContentSizeFitter>();
            pointsFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            hintText = MakeLabel(headText.transform, "Hint", "", 16f, FontStyles.Italic);
            hintText.color = new Color(0.78f, 0.84f, 0.92f, 1f);
            // Room for a two-line hint so it never runs into the Colonists header.
            var hintLe = hintText.GetComponent<LayoutElement>();
            hintLe.minHeight = 40f; // HGW-308: follow the hint text (about two lines on the wider panel)
            hintLe.preferredHeight = -1f;
            var hintFit = hintText.gameObject.AddComponent<ContentSizeFitter>();
            hintFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // HGW-308: colonists and buildings side by side, so the crew upgrades are visible without scrolling past the vote.
            var listsRow = new GameObject("ListsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            listsRow.transform.SetParent(panel.transform, false);
            var lrH = listsRow.GetComponent<HorizontalLayoutGroup>();
            lrH.spacing = 36f;
            lrH.childControlWidth = true;
            lrH.childControlHeight = true;
            lrH.childForceExpandWidth = true;
            lrH.childForceExpandHeight = true;
            var lrLe = listsRow.GetComponent<LayoutElement>();
            lrLe.flexibleHeight = 1f;
            lrLe.minHeight = 120f;
            colonistList = MakeScroll("Colonists", listsRow.transform, 250f);
            var colHoldLe = colonistList.parent.parent.parent.GetComponent<LayoutElement>();
            colHoldLe.flexibleWidth = 1.1f;
            colHoldLe.minWidth = 560f; // HGW-308: colonist column a bit wider so its lines wrap less // HGW-308: show the crew upgrades without scrolling
            buildingsBlock = new GameObject("BuildingsBlock", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            buildingsBlock.transform.SetParent(listsRow.transform, false);
            var bbV = buildingsBlock.GetComponent<VerticalLayoutGroup>();
            bbV.spacing = 6f;
            bbV.childForceExpandHeight = false;
            bbV.childForceExpandWidth = true;
            bbV.childControlHeight = true;
            bbV.childControlWidth = true;
            var bbLe = buildingsBlock.GetComponent<LayoutElement>();
            bbLe.minHeight = 90f;
            bbLe.preferredHeight = 150f;
            bbLe.flexibleHeight = 1f;
            bbLe.flexibleWidth = 0.9f;
            var bHead = MakeLabel(buildingsBlock.transform, "BHead", "BUILDINGS (UPGRADE POINTS + MATERIALS)", 16f, FontStyles.Bold);
            bHead.alignment = TextAlignmentOptions.Center;
            bHead.characterSpacing = 3f;
            bHead.color = new Color(0.82f, 0.88f, 0.97f, 1f);
            bHead.GetComponent<LayoutElement>().minHeight = 26f;
            buildingList = MakeScroll("Buildings", buildingsBlock.transform, 210f);
            // The block already has its own header (BHead); hide the scroll's duplicate title.
            var dupHead = buildingsBlock.transform.Find("BuildingsHold/BuildingsH");
            if (dupHead != null) dupHead.gameObject.SetActive(false);

            // HGW-413: unmistakable studio gold filled DONE button.
            var skip = MakeButton(panel.transform, "DONE", new Color32(0xFF, 0xB7, 0x03, 255), 54f, Skip, 260f);
            var skipImg = skip.GetComponent<Image>();
            if (skipImg != null) { skipImg.sprite = null; skipImg.color = new Color32(0xFF, 0xB7, 0x03, 255); }
            var skipOl = skip.gameObject.AddComponent<Outline>();
            skipOl.effectColor = new Color32(0xFF, 0xE5, 0x99, 255);
            skipOl.effectDistance = new Vector2(2f, -2f);
            var skipLbl = skip.GetComponentInChildren<TextMeshProUGUI>();
            if (skipLbl != null) { skipLbl.fontSize = 20f; skipLbl.fontStyle = FontStyles.Bold; skipLbl.color = new Color32(0x0B, 0x1E, 0x3F, 255); }

            root.SetActive(false);
        }

        public void Present(MainGameColony colony)
        {
            EnsureBuilt();
            if (colony == null || !colony.HasPendingUpgradeJuncture) return;
            titleText.text = MainGameUiText.SanitizeForTmp(colony.JunctureHeading(colony.PeekPendingUpgradeJuncture()));
            report = colony.CloseRoundFor(colony.PeekPendingUpgradeJuncture());
            if (storyText != null) storyText.text = MainGameUiText.SanitizeForTmp(colony.StoryNodeBlock(colony.PeekPendingUpgradeJuncture()));
            SetMilestoneArt(colony.PeekPendingUpgradeJuncture());
            Rebuild(colony);
            root.SetActive(true);
            open = true;
            Canvas.ForceUpdateCanvases();
            if (buildingList != null)
            {
                var bsr = buildingList.GetComponentInParent<ScrollRect>();
                if (bsr != null) bsr.verticalNormalizedPosition = 1f;
            }
            if (colonistList != null)
            {
                var csr = colonistList.GetComponentInParent<ScrollRect>();
                if (csr != null) csr.verticalNormalizedPosition = 1f;
            }
            canvas.transform.SetAsLastSibling();
            MainGameTimeLapse.Instance?.HoldForBriefing(true);
        }

        public void Hide()
        {
            if (root != null) root.SetActive(false);
            open = false;
        }

        public bool PointerBlocksWorldClicks() => IsOpen;

        void Rebuild(MainGameColony colony)
        {
            ClearKids(colonistList);
            ClearKids(buildingList);
            if (colony == null) return;

            bool buildingsOn = colony.BuildingUpgradesUnlocked;
            buildingRowCount = 0;
            // The Buildings section only shows once there is a building row to upgrade.
            if (buildingsBlock != null) buildingsBlock.SetActive(false);

            int pts = colony.UpgradePoints;
            int earned = colony.UpgradePointsAwardedFor(colony.PeekPendingUpgradeJuncture());
            bool otherCamps = false;
            foreach (var s in colony.PlanetSectors)
                if (s.Founded && s.Index != colony.ActiveCampIndex) { otherCamps = true; break; }
            pointsText.text = MainGameUiText.SanitizeForTmp(
                (earned > 0 ? $"Every colonist earned +{earned} points for this goal.   " : "")
                + $"Colony building pool: {pts}" + (earned > 0 ? $" (+{earned})" : "")
                + (otherCamps ? "   Colonists at other camps keep theirs until you visit." : ""));

            const string spend = "The round is over. Each colonist spent their own points on training and attributes, and the crew voted on how the colony is run. The colony pool pays for building upgrades.";
            hintText.text = MainGameUiText.SanitizeForTmp(
                buildingsOn
                    ? spend + " Press Done when you are finished."
                    : spend + " Building upgrades unlock after " + MainGameData.BedsGoal + " beds are ready. Press Done when you are finished.");

            AddRoundReport(colony);

            if (!buildingsOn) return;

            foreach (var t in colony.Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                if (!MainGameData.IsUpgradableBuilding(t.Building)) continue;
                bool busy = false;
                foreach (var s in colony.Board.Sites)
                    if (s.Tile == t.Index) { busy = true; break; }
                if (busy) continue;
                string lifeInfo = colony.BuildingLifespanLine(t);
                string effectLine = string.IsNullOrEmpty(lifeInfo)
                    ? colony.BuildingEffectLine(t)
                    : $"{colony.BuildingEffectLine(t)} · {lifeInfo}";
                AddBuildingRow(colony, MainGameData.Get(t.Building).DisplayName,
                    effectLine, t.UpgradeTier, () =>
                    {
                        if (colony.TryUpgradeBuilding(t.Index, out string note))
                            MainGameHUD.Instance?.PrependNote(note);
                    }, BuildingPicture(t.Building));
            }

            // HGW-357: regolith burial of the Starship and colonist-occupied buildings (cosmic-ray shielding).
            foreach (var t in colony.Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || !MainGameColony.IsColonistOccupiedBuilding(t.Building)) continue;
                int tileIdx = t.Index;
                string bName = colony.BurialBuildingName(tileIdx);
                string state = t.RegolithBuried ? "Buried under regolith"
                    : t.BurialOrdered ? $"Burial crew working · {Mathf.RoundToInt(colony.RegolithBurialProgress(tileIdx) * 100f)}%"
                    : colony.CosmicRadiationHazardous ? "Unburied · exposed to cosmic rays" : "Unburied";
                int cost = MainGameColony.BurialMaterialsCost(t.Building);
                bool can = colony.CanOrderRegolithBurial(tileIdx, out _);
                string btnText = t.RegolithBuried ? "Buried" : t.BurialOrdered ? "In progress" : $"Bury under Regolith ({cost} Mat)";
                MakeRow(buildingList, $"{bName} · {state}", !t.RegolithBuried && colony.CosmicRadiationHazardous, BuildingPicture(t.Building),
                    new RowButton(btnText, can, 250f, () =>
                    {
                        if (colony.TryOrderRegolithBurial(tileIdx, out string note))
                            MainGameHUD.Instance?.PrependNote(note);
                        Rebuild(colony);
                    }));
            }

            // HGW-341: Era refurbishment & lifespan replacement for aging, worn-out, or older-era structures.
            foreach (var t in colony.Board.Tiles)
            {
                if (!colony.CanRefurbishOrUpgradeEra(t)) continue;
                int tileIdx = t.Index;
                int cost = MainGameEraData.RefurbishMaterialsCost(t.Building);
                int haveMats = colony.GetStock(MainGameResourceId.Minerals);
                string bName = MainGameData.Get(t.Building).DisplayName;
                string label = $"{bName} · {colony.BuildingLifespanLine(t)} -> {MainGameEraData.EraRoman(colony.CurrentEra)}";
                string btnText = haveMats >= cost
                    ? $"Refurbish ({cost} Mat)"
                    : $"Needs {cost} Mat (have {haveMats})";
                buildingRowCount++;
                MakeRow(buildingList, label, false, BuildingPicture(t.Building),
                    new RowButton(btnText, haveMats >= cost, 250f, () =>
                    {
                        if (colony.TryRefurbishBuilding(tileIdx, out string note))
                        {
                            MainGameHUD.Instance?.PrependNote(note);
                            MainGameController.Instance?.RefreshBuildingEraVisuals();
                        }
                    }));
            }

            if (colony.HasFinishedMaterialsMine())
            {
                AddBuildingRow(colony, "Deep-Core Mining Laser",
                    $"{MainGameColony.PerDay(colony.MineHarvestFor())} Materials a day", colony.DeepCoreUpgradeTier, () =>
                    {
                        if (colony.TryUpgradeDeepCore(out string note))
                            MainGameHUD.Instance?.PrependNote(note);
                    }, IconPicture("Cards/DeepCoreMiningLaserIcon"));
            }

            if (buildingRowCount > 0)
            {
                if (buildingsBlock != null) buildingsBlock.SetActive(true);
                hintText.text = MainGameUiText.SanitizeForTmp(
                    spend + $" Buildings also use Materials (on hand: {colony.GetStock(MainGameResourceId.Minerals)}). Press Done when you are finished.");
            }
        }

        void AddRoundReport(MainGameColony colony)
        {
            var r = report;
            if (r == null) return;
            string prev = r.HasPrevious ? $"   <size=12>(last round {r.PreviousApproval}%)</size>" : "";
            MakeRow(colonistList,
                $"<b>Colony Approval Vote</b>   {r.Approve} Approve | {r.Mixed} Mixed | {r.Disapprove} Disapprove   <b>{r.ApprovalPercent}% Approval</b>{prev}",
                true, ColonistArt(0));
            string delta = r.HasPrevious
                ? $"{(r.SatisfactionDelta >= 0 ? "+" : "")}{r.SatisfactionDelta}% vs last round"
                : "first round on record";
            MakeRow(colonistList, $"<b>Satisfaction Update</b>   {r.Satisfaction}% average morale ({delta})", false, ColonistArt(1));
            foreach (string line in r.Feedback)
                MakeRow(colonistList, "<i>" + MainGameUiText.SanitizeForTmp(line) + "</i>", false, ColonistArtForLine(colony, line, 2));
            MakeRow(colonistList, "<b>Crew self-upgrades</b>   <size=12>each colonist spent their own points</size>", true, CrewIconPicture());
            foreach (string line in r.CrewUpgrades)
                MakeRow(colonistList, MainGameUiText.SanitizeForTmp(line), false, ColonistArtForLine(colony, line, 3));
        }

        void AddBuildingRow(MainGameColony colony, string name, string effect, int tier, System.Action apply, Texture picture = null)
        {
            buildingPicture = picture;
            buildingRowCount++;
            int mats = MainGameData.BuildingUpgradeMaterialsCost(tier);
            int pts = MainGameData.BuildingUpgradePointCost(tier);
            string label = tier >= MainGameData.BuildingUpgradeTierCap
                ? $"{name} · tier II · {effect}"
                : $"{name} · tier {Roman(tier)} · {effect}";
            if (mats <= 0 || pts <= 0)
            {
                MakeRow(buildingList, label, false, buildingPicture, new RowButton("Max", false, 250f, null));
                return;
            }
            int havePts = colony.UpgradePoints;
            int haveMats = colony.GetStock(MainGameResourceId.Minerals);
            RowButton btn;
            if (havePts < pts)
                btn = new RowButton($"Needs {pts} pool pts (have {havePts})", false, 250f, null);
            else if (haveMats < mats)
                btn = new RowButton($"Needs {mats} Materials (have {haveMats})", false, 250f, null);
            else
                btn = new RowButton($"Upgrade · {pts} pts + {mats} Materials", true, 250f, () =>
                {
                    apply();
                    Rebuild(MainGameController.Instance?.Colony ?? colony);
                });
            MakeRow(buildingList, label, false, buildingPicture, btn);
        }

        void Skip()
        {
            var colony = MainGameController.Instance?.Colony;
            if (colony != null && colony.HasPendingUpgradeJuncture)
                colony.AcknowledgeUpgradeJuncture();
            Hide();
            if (colony != null && colony.HasPendingUpgradeJuncture)
            {
                Present(colony);
                return;
            }
            // Stay paused unless the shift report's Next shift armed a run (Brian t672u / t691u).
            MainGameTimeLapse.Instance?.ReleaseBriefingHoldHonoringChoice();
            MainGameController.Instance?.TryCelebrateMainGameVictory();
        }

        static string Roman(int tier) => tier <= 0 ? "0" : tier == 1 ? "I" : "II";

        Transform MakeScroll(string title, Transform parent, float height)
        {
            var hold = new GameObject(title + "Hold", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            hold.transform.SetParent(parent, false);
            var hv = hold.GetComponent<VerticalLayoutGroup>();
            hv.spacing = 4f;
            hv.childForceExpandHeight = false;
            hv.childForceExpandWidth = true;
            hv.childControlHeight = true;
            hv.childControlWidth = true;
            hold.GetComponent<LayoutElement>().preferredHeight = height;
            hold.GetComponent<LayoutElement>().minHeight = 70f; // HGW-308: lists scroll and give way before the story text gets squeezed
            var secHead = MakeLabel(hold.transform, title + "H", "-  " + title.ToUpperInvariant() + "  -", 16f, FontStyles.Bold);
            secHead.alignment = TextAlignmentOptions.Center;
            secHead.characterSpacing = 4f;
            secHead.color = new Color(0.82f, 0.88f, 0.97f, 1f);

            var scrollGo = new GameObject(title + "Scroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            scrollGo.transform.SetParent(hold.transform, false);
            scrollGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // HGW-308: open list, no scroll box plate
            var sle = scrollGo.GetComponent<LayoutElement>();
            sle.flexibleHeight = 1f;
            sle.minHeight = 40f; // HGW-308: the scroll shrinks with its list instead of spilling over the next section
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scrollGo.transform, false);
            var vpRt = viewport.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(4f, 4f);
            vpRt.offsetMax = new Vector2(-4f - MainGameUiScrollbar.Width - 2f, -4f);
            viewport.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.02f);
            viewport.GetComponent<Mask>().showMaskGraphic = false;
            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            var cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.anchoredPosition = Vector2.zero;
            cRt.sizeDelta = new Vector2(0f, 0f);
            var cv = content.GetComponent<VerticalLayoutGroup>();
            cv.padding = new RectOffset(0, 0, 8, 8); // HGW-413: prevent top row clipping in scroll viewport
            cv.spacing = 4f;
            cv.childForceExpandHeight = false;
            cv.childForceExpandWidth = true;
            cv.childControlHeight = true;
            cv.childControlWidth = true;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = scrollGo.GetComponent<ScrollRect>();
            sr.viewport = vpRt;
            sr.content = cRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            // The default (1) moved the list one pixel per wheel notch (Brian t672u). 45 is about three lines.
            sr.scrollSensitivity = 45f;
            // Visible scrollbar so a big roster scrolls with the wheel or the bar (GB-46).
            MainGameUiScrollbar.Add(scrollGo.transform, sr, 4f, 4f, 4f);
            return content.transform;
        }

        sealed class RowButton
        {
            public readonly string Text;
            public readonly bool Enabled;
            public readonly float Width;
            public readonly UnityEngine.Events.UnityAction Click;

            public RowButton(string text, bool enabled, float width, UnityEngine.Events.UnityAction click)
            {
                Text = text;
                Enabled = enabled;
                Width = width;
                Click = click;
            }
        }

        void MakeRow(Transform parent, string label, bool highlight, params RowButton[] buttons)
            => MakeRow(parent, label, highlight, (Texture)null, buttons);

        void MakeRow(Transform parent, string label, bool highlight, Texture picture, params RowButton[] buttons)
        {
            bool hasPic = picture != null;
            var row = new GameObject("Row", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            // HGW-308: open line, no bar. The row image stays as an invisible hit/scroll area.
            row.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            if (!hasPic) AddRowEmblem(row.transform, highlight);
            else AddRowPicture(row.transform, picture);
            AddRowRule(row.transform);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(hasPic ? 64 : 40, 22, 2, 4); // room for the small emblem or picture on the left
            h.spacing = 8f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childForceExpandWidth = false;
            h.childControlWidth = true;
            h.childControlHeight = true;
            row.GetComponent<LayoutElement>().minHeight = hasPic ? 40f : 40f; // HGW-308: grows when the text wraps; HGW-309: room for the picture
            var text = MakeLabel(row.transform, "L", label, 14f, FontStyles.Normal);
            text.richText = true;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.fontSize = 16f;
            if (highlight) text.color = new Color(1f, 0.9f, 0.62f, 1f);
            text.GetComponent<LayoutElement>().flexibleWidth = 1f;
            foreach (var b in buttons)
            {
                if (b == null) continue;
                var btn = MakeButton(row.transform, b.Text,
                    b.Enabled ? new Color(0.15f, 0.45f, 0.28f, 1f) : new Color(0.14f, 0.16f, 0.2f, 1f),
                    36f, b.Click ?? (() => { }), b.Width);
                btn.interactable = b.Enabled;
                var lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null)
                {
                    lbl.fontSize = 15f;
                    lbl.color = b.Enabled ? new Color(1f, 0.84f, 0.46f, 1f) : new Color(0.6f, 0.65f, 0.74f, 1f);
                }
            }
        }

        // ---- Frostpunk 2 style shapes (Brian t1561u): generated soft sprites, no asset files ----
        static readonly Sprite[] softSprites = new Sprite[4];

        /// <summary>Painted plate: rounded, slightly uneven outline with a feathered alpha edge. variant changes the wobble.</summary>
        static Sprite SoftSprite(int variant)
        {
            variant = Mathf.Clamp(variant, 0, 3);
            if (softSprites[variant] != null) return softSprites[variant];
            const int S = 128;
            const float border = 40f;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            float radius = variant == 3 ? 30f : 24f;
            float feather = variant == 3 ? 7f : 11f;
            float phase = variant * 1.7f;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                float qx = Mathf.Abs(fx - S * 0.5f) - (S * 0.5f - 2f - radius);
                float qy = Mathf.Abs(fy - S * 0.5f) - (S * 0.5f - 2f - radius);
                float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
                float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                float wob = 2.6f * Mathf.Sin(fx * 0.085f + phase) * Mathf.Cos(fy * 0.071f + phase * 0.6f)
                          + 1.4f * Mathf.Sin((fx + fy) * 0.19f + phase);
                float a = Mathf.Clamp01(0.5f - (d - wob) / feather);
                a = a * a * (3f - 2f * a);
                float grain = 0.94f + 0.06f * Mathf.PerlinNoise(fx * 0.12f + phase, fy * 0.12f);
                px[y * S + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a * grain));
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            softSprites[variant] = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            return softSprites[variant];
        }

        static void ApplySoft(Image img, int variant)
        {
            if (img == null) return;
            img.sprite = SoftSprite(variant);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = variant == 3 ? 2.2f : 1.4f;
        }

        /// <summary>Small diamond emblem centred on the top edge, like Frostpunk 2 panel crests.</summary>
        void AddEmblem(Transform panel)
        {
            const int S = 64;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = Mathf.Abs(x + 0.5f - S * 0.5f) / (S * 0.5f);
                float dy = Mathf.Abs(y + 0.5f - S * 0.5f) / (S * 0.5f);
                float d = dx + dy;
                float outer = Mathf.Clamp01((0.96f - d) / 0.08f);
                float inner = Mathf.Clamp01((d - 0.62f) / 0.08f);
                float core = Mathf.Clamp01((0.34f - d) / 0.08f);
                float a = Mathf.Max(outer * inner, core);
                px[y * S + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a));
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            var go = new GameObject("Emblem", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(panel, false);
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, 2f);
            rt.sizeDelta = new Vector2(46f, 46f);
            var img = go.GetComponent<Image>();
            img.sprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
            img.color = new Color(1f, 0.72f, 0.25f, 0.95f);
            img.raycastTarget = false;
        }


        // ---- HGW-308 Frostpunk 2 style (Brian t1561u): open, faded shapes instead of strict boxes ----
        static readonly Dictionary<GameObject, bool> ornamentEnabled = new Dictionary<GameObject, bool>();
        static readonly Dictionary<GameObject, bool> ornamentDone = new Dictionary<GameObject, bool>();
        static Sprite backdropSprite, washSprite, ruleSprite, emblemSmall;

        /// <summary>Full-screen navy wash: darker behind the centre, lighter toward the edges so the colony shows through.</summary>
        /// <summary>GLSL-style smoothstep: 0 below e0, 1 above e1.</summary>
        static float Edge(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        static Sprite BackdropSprite()
        {
            if (backdropSprite != null) return backdropSprite;
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float nx = (x + 0.5f) / S * 2f - 1f, ny = (y + 0.5f) / S * 2f - 1f;
                float d = Mathf.Clamp01(Mathf.Sqrt(nx * nx * 0.8f + ny * ny) / 1.35f);
                float a = Mathf.Lerp(0.97f, 0.84f, d * d * (3f - 2f * d));
                px[y * S + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a));
            }
            tex.SetPixels32(px); tex.Apply(false, false);
            backdropSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
            return backdropSprite;
        }

        /// <summary>Soft elliptical wash with no edge: solid-ish in the middle, fading to nothing well before its bounds.</summary>
        static Sprite WashSprite()
        {
            if (washSprite != null) return washSprite;
            const int S = 256;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float nx = (x + 0.5f) / S * 2f - 1f, ny = (y + 0.5f) / S * 2f - 1f;
                float d = Mathf.Sqrt(nx * nx + ny * ny * 0.9f);
                float wob = 0.03f * Mathf.Sin(nx * 6f + 1.3f) * Mathf.Cos(ny * 5f);
                float a = 1f - Edge(0.6f, 1.0f, d + wob);
                a = Mathf.Pow(a, 1.1f);
                px[y * S + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a));
            }
            tex.SetPixels32(px); tex.Apply(false, false);
            washSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
            return washSprite;
        }

        /// <summary>Thin horizontal line that fades out at both ends.</summary>
        static Sprite RuleSprite()
        {
            if (ruleSprite != null) return ruleSprite;
            const int W = 256, H = 4;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float t = Mathf.Abs((x + 0.5f) / W * 2f - 1f);
                float a = 1f - Edge(0.05f, 1f, t);
                float vy = (y == 1 || y == 2) ? 1f : 0.45f;
                px[y * W + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a * vy));
            }
            tex.SetPixels32(px); tex.Apply(false, false);
            ruleSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f));
            return ruleSprite;
        }

        static Sprite SmallEmblemSprite()
        {
            if (emblemSmall != null) return emblemSmall;
            const int S = 48;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = Mathf.Abs(x + 0.5f - S * 0.5f) / (S * 0.5f);
                float dy = Mathf.Abs(y + 0.5f - S * 0.5f) / (S * 0.5f);
                float d = dx + dy;
                float ring = Mathf.Clamp01((0.92f - d) / 0.12f) * Mathf.Clamp01((d - 0.6f) / 0.12f);
                float core = Mathf.Clamp01((0.36f - d) / 0.12f);
                px[y * S + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Max(ring, core)));
            }
            tex.SetPixels32(px); tex.Apply(false, false);
            emblemSmall = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
            return emblemSmall;
        }

        static Image FreeImage(Transform parent, string name, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        void AddWash(Transform panel)
        {
            var img = FreeImage(panel, "Wash", WashSprite(), new Color(0.015f, 0.025f, 0.06f, 0.985f));
            img.transform.SetAsFirstSibling();
            var rt = img.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-300f, -170f);
            rt.offsetMax = new Vector2(300f, 170f);
        }

        static void AddRule(Transform parent, float width)
        {
            var go = new GameObject("Rule", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = 6f; le.preferredHeight = 6f;
            var img = go.GetComponent<Image>();
            img.sprite = RuleSprite();
            img.color = new Color(1f, 0.78f, 0.38f, 0.8f);
            img.raycastTarget = false;
            // Keep the rule narrow and centred even though the layout stretches children.
            img.type = Image.Type.Simple;
            le.preferredWidth = width;
        }

        static void AddRowEmblem(Transform row, bool highlight)
        {
            var img = FreeImage(row, "Emblem", SmallEmblemSprite(),
                highlight ? new Color(1f, 0.74f, 0.3f, 0.95f) : new Color(0.62f, 0.74f, 0.9f, 0.75f));
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(22f, 1f);
            rt.sizeDelta = new Vector2(highlight ? 18f : 14f, highlight ? 18f : 14f);
        }

        static void AddRowRule(Transform row)
        {
            var img = FreeImage(row, "Rule", RuleSprite(), new Color(0.7f, 0.8f, 0.95f, 0.22f));
            var rt = img.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(36f, 0f);
            rt.offsetMax = new Vector2(-24f, 2f);
        }

        static Button MakeButton(Transform parent, string label, Color color, float height, UnityEngine.Events.UnityAction onClick, float width = 0f)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            if (width > 0f)
            {
                le.minWidth = width;
                le.preferredWidth = width;
            }
            var img = go.GetComponent<Image>();
            // HGW-308: open choice, "-  LABEL  -", no boxed button. Enabled = warm amber text, disabled = dim grey.
            img.sprite = null;
            bool isDone = label == "Done";
            bool enabledLook = isDone || color.g > color.r + 0.1f;
            img.color = new Color(1f, 1f, 1f, 0.001f);
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1f, 0.86f, 0.5f, 1f);
            cb.pressedColor = new Color(1f, 0.72f, 0.25f, 1f);
            cb.selectedColor = Color.white;
            cb.disabledColor = Color.white;
            btn.colors = cb;
            ornamentEnabled[go] = enabledLook;
            ornamentDone[go] = isDone;
            btn.onClick.AddListener(onClick);
            var t = MakeLabel(go.transform, "Label", "-   " + label.ToUpperInvariant() + "   -", label == "Done" ? 20f : 15f, FontStyles.Bold);
            t.characterSpacing = 3f;
            t.color = ornamentEnabled.TryGetValue(go, out var en) && en ? new Color(1f, 0.84f, 0.46f, 1f) : new Color(0.6f, 0.65f, 0.74f, 1f);
            t.alignment = TextAlignmentOptions.Center;
            var trt = t.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            return btn;
        }

        static TextMeshProUGUI MakeLabel(Transform parent, string name, string text, float size, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = MainGameUiText.SanitizeForTmp(text);
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = Color.white;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = size + 8f;
            le.preferredHeight = size + 10f;
            return tmp;
        }


        // ---- HGW-309 (Brian t1570u/t1572u): pictures like the situation cards that pop up. Display only. ----

        static readonly Dictionary<string, Texture> pictureCache = new Dictionary<string, Texture>();

        /// <summary>HGW-310 (Brian t1573u/t1574u): each milestone gets its own painted picture of the completed situation.</summary>
        static string MilestoneArtName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "prologue2";
            switch (id)
            {
                case "prologue:2": return "prologue2";
                case "prologue:3": return "prologue3";
                case "prologue:4": return "prologue4";
                case "prologue:5": return "prologue5";
                case "prologue:6": return "prologue6";
                case "terraform:air": return "air_legacy";
                case "terraform:warmth": return "warmth_legacy";
                case "terraform:water": return "water_legacy";
                case "terraform:microbes20": return "soil";
                case "terraform:diatoms10": return "water10";
                case "terraform:dome": return "pop24";
                case "terraform:water3": return "water_legacy";
                case "terraform:water5": return "water20";
                case "terraform:temp-5": return "temp10";
                case "terraform:oxygen0.1": case "terraform:oxygen2": return "oxygen1";
                case "terraform:oxygen6": return "plants70";
                case "terraform:lichen10": return "soil";
                case "terraform:oxygen3": return "oxygen1";
                case "terraform:oxygen8": return "oxygen5";
            }
            if (id.StartsWith("terraform:", System.StringComparison.Ordinal)) return id.Substring("terraform:".Length);
            return "prologue2";
        }

        RawImage MakeMilestoneArt(Transform parent)
        {
            var go = new GameObject("MilestoneArt", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = 380f;
            le.minHeight = le.preferredHeight = 180f;
            le.flexibleWidth = 0f;
            var img = go.GetComponent<RawImage>();
            img.raycastTarget = false;
            return img;
        }

        void SetMilestoneArt(string id)
        {
            if (milestoneArt == null) return;
            var tex = BannerPicture(MilestoneArtName(id));
            milestoneArt.texture = tex;
            milestoneArt.gameObject.SetActive(tex != null);
        }

        /// <summary>Painted banner with soft faded edges on every side (no hard frame).</summary>
        static Texture BannerPicture(string art)
        {
            string key = "banner:" + art;
            if (pictureCache.TryGetValue(key, out var hit) && hit != null) return hit;
            var src = Resources.Load<Texture2D>("UI/UpgradeMilestones/ms_" + art);
            // Unknown milestone: fall back to the situation-card art rather than showing nothing.
            if (src == null) src = Resources.Load<Texture2D>("UI/DecisionWindows/event_art_colonists");
            if (src == null) return null;
            var px = ReadTexture(src, 440, 208, out int w, out int h);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                float ex = Mathf.Min(u, 1f - u), ey = Mathf.Min(v, 1f - v);
                float a = Edge(0f, 0.16f, ex) * Edge(0f, 0.2f, ey);
                int i = y * w + x;
                px[i].r = Lift(px[i].r); px[i].g = Lift(px[i].g); px[i].b = Lift(px[i].b);
                px[i].a = (byte)Mathf.RoundToInt(px[i].a * a);
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            pictureCache[key] = tex;
            return tex;
        }

        /// <summary>Copy any texture (readable or not) into pixels through a temporary RenderTexture.</summary>
        static Color32[] ReadTexture(Texture src, int w, int h, out int ow, out int oh)
        {
            ow = w; oh = h;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var tmp = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tmp.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tmp.Apply(false, false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = tmp.GetPixels32();
            Object.Destroy(tmp);
            return px;
        }

        /// <summary>Building card icon with its pale background removed and a soft round fade, so it reads as an open emblem.</summary>
        static Texture IconPicture(string path)
        {
            string key = "icon:" + path;
            if (pictureCache.TryGetValue(key, out var hit) && hit != null) return hit;
            if (pictureCache.ContainsKey(key)) return null;
            Texture src = Resources.Load<Sprite>(path)?.texture;
            if (src == null) src = Resources.Load<Texture2D>(path);
            if (src == null) { pictureCache[key] = null; return null; }
            const int S = 128;
            var px = ReadTexture(src, S, S, out int w, out int h);
            float br = 0f, bg = 0f, bb = 0f; int n = 0;
            for (int i = 0; i < S; i++)
            {
                foreach (int j in new[] { i, (S - 1) * S + i, i * S, i * S + S - 1 })
                {
                    br += px[j].r; bg += px[j].g; bb += px[j].b; n++;
                }
            }
            br /= n; bg /= n; bb /= n;
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int i = y * S + x;
                float d = Mathf.Sqrt((px[i].r - br) * (px[i].r - br) + (px[i].g - bg) * (px[i].g - bg) + (px[i].b - bb) * (px[i].b - bb));
                float a = Mathf.Clamp01((d - 28f) / 40f);
                float nx = (x + 0.5f - S * 0.5f) / (S * 0.5f), ny = (y + 0.5f - S * 0.5f) / (S * 0.5f);
                float rr = Mathf.Sqrt(nx * nx + ny * ny);
                a *= Mathf.Clamp01((1f - rr) / 0.25f);
                px[i].a = (byte)Mathf.RoundToInt(px[i].a * a);
            }
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            pictureCache[key] = tex;
            return tex;
        }

        static Texture BuildingPicture(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Oxygen => IconPicture("BuildingHandIcons/oxygenprocessor"),
            MainGameBuildingId.Solar => IconPicture("Cards/SolarArrayIcon"),
            MainGameBuildingId.Habitat => IconPicture("Cards/HabitatDomeIcon"),
            MainGameBuildingId.WindTurbine => IconPicture("Cards/WindTurbineIcon"),
            MainGameBuildingId.Greenhouse => IconPicture("Cards/SolarGreenhouseIcon"),
            MainGameBuildingId.Commons => IconPicture("Cards/UrbanGreenCommonsIcon"),
            _ => null,
        };

        // Painted colonist portraits cropped from the situation-card art: (art, centre u, centre v, half height as fraction of image height).
        static readonly (string art, float u, float v, float half)[] colonistCrops =
        {
            ("sickness", 0.40f, 0.60f, 0.36f),
            ("hunger", 0.22f, 0.62f, 0.36f),
            ("hunger", 0.76f, 0.62f, 0.36f),
            ("hunger", 0.50f, 0.64f, 0.36f),
            ("discovery", 0.27f, 0.58f, 0.34f),
            ("discovery", 0.74f, 0.60f, 0.34f),
        };

        /// <summary>Painted crew pictures as soft ovals: colonists watching the landing, or three colonists at the table.</summary>
        static Texture ColonistArt(int which)
        {
            if (which == 1) return PortraitPicture("hunger", 0.50f, 0.55f, 0.48f, 1.6f);
            return PortraitPicture("hunger", 0.50f, 0.55f, 0.48f, 1.6f);
        }

        static Texture CrewIconPicture() => IconPicture("Cards/SurveyTeamIcon");

        static Texture ColonistPortrait(int index)
        {
            var c = colonistCrops[((index % colonistCrops.Length) + colonistCrops.Length) % colonistCrops.Length];
            return PortraitPicture(c.art, c.u, c.v, c.half, 1f);
        }

        /// <summary>Portrait for the colonist named at the start of a report line, else a fallback portrait.</summary>
        Texture ColonistArtForLine(MainGameColony colony, string line, int fallback)
        {
            if (colony != null && !string.IsNullOrEmpty(line))
            {
                string plain = line.TrimStart();
                foreach (var c in colony.Roster)
                {
                    if (c == null || string.IsNullOrEmpty(c.Name)) continue;
                    if (plain.StartsWith(c.Name, System.StringComparison.Ordinal)) return ColonistPortrait(c.Id);
                }
            }
            return ColonistPortrait(fallback);
        }

        /// <summary>Soft oval portrait crop from painted situation-card art. aspect = width / height.</summary>
        static Texture PortraitPicture(string art, float cu, float cv, float half, float aspect)
        {
            string key = $"portrait:{art}:{cu}:{cv}:{half}:{aspect}";
            if (pictureCache.TryGetValue(key, out var hit) && hit != null) return hit;
            var src = Resources.Load<Texture2D>("UI/DecisionWindows/event_art_" + art);
            if (src == null) return null;
            int H = 128, W = Mathf.RoundToInt(128 * aspect);
            float srcAspect = (float)src.width / src.height;
            int fullH = Mathf.Max(H, Mathf.RoundToInt(H / (2f * half)));
            int fullW = Mathf.Max(W, Mathf.RoundToInt(fullH * srcAspect));
            var full = ReadTexture(src, fullW, fullH, out _, out _);
            var px = new Color32[W * H];
            int cx = Mathf.RoundToInt(cu * fullW), cy = Mathf.RoundToInt(cv * fullH);
            int x0 = Mathf.Clamp(cx - W / 2, 0, Mathf.Max(0, fullW - W));
            int y0 = Mathf.Clamp(cy - H / 2, 0, Mathf.Max(0, fullH - H));
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var c = full[(y0 + y) * fullW + x0 + x];
                // Painted situation art is dark; lift it so faces read on the navy wash.
                c.r = Lift(c.r); c.g = Lift(c.g); c.b = Lift(c.b);
                float nx = (x + 0.5f - W * 0.5f) / (W * 0.5f), ny = (y + 0.5f - H * 0.5f) / (H * 0.5f);
                float rr = Mathf.Sqrt(nx * nx + ny * ny);
                float a = 1f - Edge(0.62f, 1f, rr);
                c.a = (byte)Mathf.RoundToInt(c.a * a);
                px[y * W + x] = c;
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            pictureCache[key] = tex;
            return tex;
        }

        static byte Lift(byte v) => (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(Mathf.Pow(v / 255f, 0.62f) * 1.12f));

        void AddRowPicture(Transform row, Texture picture)
        {
            var go = new GameObject("Picture", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
            go.transform.SetParent(row, false);
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            float aspect = picture.height > 0 ? (float)picture.width / picture.height : 1f;
            float hgt = 40f;
            float wid = hgt * aspect;
            if (wid > 70f) { wid = 70f; hgt = wid / aspect; }
            rt.anchoredPosition = new Vector2(34f, 1f);
            rt.sizeDelta = new Vector2(wid, hgt);
            var img = go.GetComponent<RawImage>();
            img.texture = picture;
            img.raycastTarget = false;
        }

        static void ClearKids(Transform t)
        {
            if (t == null) return;
            for (int i = t.childCount - 1; i >= 0; i--)
                Object.Destroy(t.GetChild(i).gameObject);
        }
    }
}
