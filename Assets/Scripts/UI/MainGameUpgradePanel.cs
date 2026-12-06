using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Paused upgrade screen after a story step or terraform goal (PK items 10 and 13).
    /// Reaching it awards Upgrade Points; spend them on any colonist's training or attributes,
    /// or (after the prologue beds goal) on buildings together with Materials. Unspent points bank. Done closes it.
    /// </summary>
    public class MainGameUpgradePanel : MonoBehaviour
    {
        Canvas canvas;
        GameObject root;
        RectTransform panelRt;
        TextMeshProUGUI titleText;
        TextMeshProUGUI hintText;
        TextMeshProUGUI pointsText;
        Transform colonistList;
        Transform buildingList;
        GameObject buildingsBlock;
        // Which attribute each colonist row's Raise button improves (key = colonist id).
        readonly Dictionary<int, ColonistAttribute> attributePick = new Dictionary<int, ColonistAttribute>();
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
            canvas.sortingOrder = 1300;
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
            dim.color = new Color(0.02f, 0.03f, 0.05f, 0.72f);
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
            panelRt.sizeDelta = new Vector2(1120f, 820f);
            panelRt.anchoredPosition = Vector2.zero;
            panel.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.11f, 0.97f);
            panel.GetComponent<Image>().raycastTarget = true;
            var vlg = panel.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(22, 22, 18, 16);
            vlg.spacing = 8f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            titleText = MakeLabel(panel.transform, "Title", "Upgrade", 24f, FontStyles.Bold);
            pointsText = MakeLabel(panel.transform, "Points", "", 20f, FontStyles.Bold);
            pointsText.color = new Color(1f, 0.86f, 0.42f, 1f);
            // The line wraps to two lines on a wide roster; give it room so it does not run into the hint (GB-46).
            var pointsLe = pointsText.GetComponent<LayoutElement>();
            pointsLe.minHeight = 56f;
            pointsLe.preferredHeight = 58f;
            hintText = MakeLabel(panel.transform, "Hint", "", 16f, FontStyles.Italic);
            hintText.color = new Color(0.78f, 0.84f, 0.92f, 1f);
            // Room for a two-line hint so it never runs into the Colonists header.
            var hintLe = hintText.GetComponent<LayoutElement>();
            hintLe.minHeight = 66f;
            hintLe.preferredHeight = 70f;

            colonistList = MakeScroll("Colonists", panel.transform, 330f);
            buildingsBlock = new GameObject("BuildingsBlock", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            buildingsBlock.transform.SetParent(panel.transform, false);
            var bbV = buildingsBlock.GetComponent<VerticalLayoutGroup>();
            bbV.spacing = 6f;
            bbV.childForceExpandHeight = false;
            bbV.childForceExpandWidth = true;
            bbV.childControlHeight = true;
            bbV.childControlWidth = true;
            var bbLe = buildingsBlock.GetComponent<LayoutElement>();
            bbLe.minHeight = 180f;
            bbLe.preferredHeight = 220f;
            var bHead = MakeLabel(buildingsBlock.transform, "BHead", "Buildings (Upgrade Points + Materials)", 16f, FontStyles.Bold);
            buildingList = MakeScroll("Buildings", buildingsBlock.transform, 180f);
            // The block already has its own header (BHead); hide the scroll's duplicate title.
            var dupHead = buildingsBlock.transform.Find("BuildingsHold/BuildingsH");
            if (dupHead != null) dupHead.gameObject.SetActive(false);

            var skip = MakeButton(panel.transform, "Done", new Color(0.16f, 0.38f, 0.55f, 1f), 48f, Skip);

            root.SetActive(false);
        }

        public void Present(MainGameColony colony)
        {
            EnsureBuilt();
            if (colony == null || !colony.HasPendingUpgradeJuncture) return;
            titleText.text = MainGameUiText.SanitizeForTmp(colony.JunctureHeading(colony.PeekPendingUpgradeJuncture()));
            Rebuild(colony);
            root.SetActive(true);
            open = true;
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

            const string spend = "Each row is one person with their own points, which only they can spend. Train raises that person's skill. The attribute button chooses which trait Raise improves for that person. On-the-job XP can make training 1 point cheaper. Unspent points stay with that person. The colony pool pays for building upgrades.";
            hintText.text = MainGameUiText.SanitizeForTmp(
                buildingsOn
                    ? spend + " Press Done when you are finished."
                    : spend + " Building upgrades unlock after " + MainGameData.BedsGoal + " beds are ready. Press Done when you are finished.");

            MakeColumnHeaders(colonistList);
            foreach (var c in colony.Roster)
                AddColonistRow(colony, c, c.UpgradePoints);

            if (!buildingsOn) return;

            foreach (var t in colony.Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                if (!MainGameData.IsUpgradableBuilding(t.Building)) continue;
                bool busy = false;
                foreach (var s in colony.Board.Sites)
                    if (s.Tile == t.Index) { busy = true; break; }
                if (busy) continue;
                AddBuildingRow(colony, MainGameData.Get(t.Building).DisplayName,
                    colony.BuildingEffectLine(t), t.UpgradeTier, () =>
                    {
                        if (colony.TryUpgradeBuilding(t.Index, out string note))
                            MainGameHUD.Instance?.PrependNote(note);
                    });
            }

            if (colony.HasFinishedMaterialsMine())
            {
                AddBuildingRow(colony, "Deep-Core Mining Laser",
                    $"{colony.MineHarvestFor()} Materials a shift", colony.DeepCoreUpgradeTier, () =>
                    {
                        if (colony.TryUpgradeDeepCore(out string note))
                            MainGameHUD.Instance?.PrependNote(note);
                    });
            }

            if (buildingRowCount > 0)
            {
                if (buildingsBlock != null) buildingsBlock.SetActive(true);
                hintText.text = MainGameUiText.SanitizeForTmp(
                    spend + $" Buildings also use Materials (on hand: {colony.GetStock(MainGameResourceId.Minerals)}). Press Done when you are finished.");
            }
        }

        void AddColonistRow(MainGameColony colony, MainGameColonist c, int pts)
        {
            var captured = c;
            int skillPrice = MainGameColony.SkillTrainPrice(c, out bool discount);
            bool maxed = MainGameData.SkillTrainPointCost(c.Skill) <= 0;
            string next = maxed ? "" : MainGameColony.SkillTitle(c.Skill + 1);

            var attrs = new System.Text.StringBuilder();
            foreach (var a in MainGameColony.RolledAttributes)
            {
                if (attrs.Length > 0) attrs.Append("  ");
                attrs.Append(MainGameColony.AttributeShort(a)).Append(' ')
                    .Append(MainGameColony.ClampedAttribute(c.GetAttribute(a)));
            }
            string nextBit = maxed ? "" : $" · next: {next}" + (discount ? " (XP saves 1 pt)" : "");
            string line = $"{c.FirstName} · {MainGameColony.SkillTitle(c.Skill)} {RoleOf(c)} · {c.Experience} XP{nextBit}\n<size=12>{attrs}   ·   <b>{pts} point{(pts == 1 ? "" : "s")}</b></size>";

            RowButton train;
            if (maxed)
                train = new RowButton("Skill maxed", false, 230f, null);
            else if (pts >= skillPrice)
                train = new RowButton($"Train to {next} · {skillPrice} pt{(skillPrice == 1 ? "" : "s")}", true, 230f, () =>
                {
                    if (colony.TryUpgradeSkill(captured, out string note))
                        MainGameHUD.Instance?.PrependNote(note);
                    Rebuild(MainGameController.Instance?.Colony ?? colony);
                });
            else
                train = new RowButton($"Train to {next} needs {skillPrice} (has {pts})", false, 230f, null);

            if (!attributePick.TryGetValue(c.Id, out var pick)) pick = ColonistAttribute.Endurance;
            int pickVal = MainGameColony.ClampedAttribute(c.GetAttribute(pick));
            // Full name plus "next" so this is clearly a per-row cycle, not a cryptic "End 3 >".
            var cycle = new RowButton($"{pick} {pickVal} · next", true, 190f, () =>
            {
                var list = MainGameColony.RolledAttributes;
                int i = System.Array.IndexOf(list, pick);
                attributePick[captured.Id] = list[(i + 1) % list.Length];
                Rebuild(MainGameController.Instance?.Colony ?? colony);
            });

            int aPrice = MainGameColony.AttributeRaisePrice(c, pick);
            RowButton raise;
            if (aPrice <= 0)
                raise = new RowButton($"{pick} maxed", false, 200f, null);
            else if (pts >= aPrice)
                raise = new RowButton($"Raise {pick} · {aPrice} pt{(aPrice == 1 ? "" : "s")}", true, 200f, () =>
                {
                    if (colony.TryRaiseAttribute(captured, pick, out string note))
                        MainGameHUD.Instance?.PrependNote(note);
                    Rebuild(MainGameController.Instance?.Colony ?? colony);
                });
            else
                raise = new RowButton($"Raise {pick} needs {aPrice} (has {pts})", false, 200f, null);

            // Do not tint every affordable row: that made every Train/Raise look selected at once.
            MakeRow(colonistList, line, false, train, cycle, raise);
        }

        void AddBuildingRow(MainGameColony colony, string name, string effect, int tier, System.Action apply)
        {
            buildingRowCount++;
            int mats = MainGameData.BuildingUpgradeMaterialsCost(tier);
            int pts = MainGameData.BuildingUpgradePointCost(tier);
            string label = tier >= MainGameData.BuildingUpgradeTierCap
                ? $"{name} · tier II · {effect}"
                : $"{name} · tier {Roman(tier)} · {effect}";
            if (mats <= 0 || pts <= 0)
            {
                MakeRow(buildingList, label, false, new RowButton("Max", false, 230f, null));
                return;
            }
            int havePts = colony.UpgradePoints;
            int haveMats = colony.GetStock(MainGameResourceId.Minerals);
            RowButton btn;
            if (havePts < pts)
                btn = new RowButton($"Needs {pts} pool pts (have {havePts})", false, 230f, null);
            else if (haveMats < mats)
                btn = new RowButton($"Needs {mats} Materials (have {haveMats})", false, 230f, null);
            else
                btn = new RowButton($"Upgrade · {pts} pts + {mats} Materials", true, 230f, () =>
                {
                    apply();
                    Rebuild(MainGameController.Instance?.Colony ?? colony);
                });
            MakeRow(buildingList, label, false, btn);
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

        static string RoleOf(MainGameColonist c)
        {
            foreach (ColonistTrait t in new[]
            {
                ColonistTrait.Grower, ColonistTrait.Engineer, ColonistTrait.Builder,
                ColonistTrait.Scientist, ColonistTrait.Surveyor, ColonistTrait.Hauler, ColonistTrait.Generalist
            })
                if (c.Has(t)) return t.ToString();
            return "Colonist";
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
            hold.GetComponent<LayoutElement>().minHeight = height - 20f;
            MakeLabel(hold.transform, title + "H", title, 16f, FontStyles.Bold);

            var scrollGo = new GameObject(title + "Scroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            scrollGo.transform.SetParent(hold.transform, false);
            scrollGo.GetComponent<Image>().color = new Color(0.03f, 0.04f, 0.07f, 0.9f);
            var sle = scrollGo.GetComponent<LayoutElement>();
            sle.flexibleHeight = 1f;
            sle.minHeight = height - 36f;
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

        void MakeColumnHeaders(Transform parent)
        {
            var row = new GameObject("ColumnHeaders", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(8, 8, 2, 2);
            h.spacing = 8f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childForceExpandWidth = false;
            h.childControlWidth = true;
            h.childControlHeight = true;
            row.GetComponent<LayoutElement>().minHeight = 22f;
            row.GetComponent<LayoutElement>().preferredHeight = 24f;
            void Head(string title, float width, bool flex)
            {
                var t = MakeLabel(row.transform, title, title, 13f, FontStyles.Bold);
                t.color = new Color(0.78f, 0.84f, 0.92f, 1f);
                t.alignment = flex ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
                var le = t.GetComponent<LayoutElement>();
                if (flex)
                    le.flexibleWidth = 1f;
                else
                {
                    le.minWidth = width;
                    le.preferredWidth = width;
                    le.flexibleWidth = 0f;
                }
            }
            Head("Colonist", 0f, true);
            Head("Train skill", 230f, false);
            Head("Attribute to raise", 190f, false);
            Head("Raise that attribute", 200f, false);
        }

        void MakeRow(Transform parent, string label, bool highlight, params RowButton[] buttons)
        {
            var row = new GameObject("Row", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.GetComponent<Image>().color = highlight
                ? new Color(0.12f, 0.24f, 0.2f, 1f)
                : new Color(0.08f, 0.11f, 0.16f, 1f);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(8, 8, 4, 4);
            h.spacing = 8f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childForceExpandWidth = false;
            h.childControlWidth = true;
            h.childControlHeight = true;
            row.GetComponent<LayoutElement>().minHeight = 52f;
            row.GetComponent<LayoutElement>().preferredHeight = 56f;
            var text = MakeLabel(row.transform, "L", label, 14f, FontStyles.Normal);
            text.richText = true;
            text.alignment = TextAlignmentOptions.MidlineLeft;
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
                    lbl.fontSize = 14f;
                    lbl.color = b.Enabled ? Color.white : new Color(0.62f, 0.67f, 0.74f, 1f);
                }
            }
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
            img.color = color;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);
            var t = MakeLabel(go.transform, "Label", label, 16f, FontStyles.Bold);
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

        static void ClearKids(Transform t)
        {
            if (t == null) return;
            for (int i = t.childCount - 1; i >= 0; i--)
                Object.Destroy(t.GetChild(i).gameObject);
        }
    }
}
