using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Paused upgrade screen after a story step. Spend personal XP on skills, or Materials
    /// plus one colonist's XP on a finished building.
    /// </summary>
    public class MainGameUpgradePanel : MonoBehaviour
    {
        Canvas canvas;
        GameObject root;
        RectTransform panelRt;
        TextMeshProUGUI titleText;
        TextMeshProUGUI hintText;
        Transform colonistList;
        Transform buildingList;
        GameObject buildingsBlock;
        MainGameColonist selected;
        bool open;

        public bool IsOpen => open && root != null && root.activeSelf;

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
            panelRt.sizeDelta = new Vector2(820f, 720f);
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
            hintText = MakeLabel(panel.transform, "Hint", "", 16f, FontStyles.Italic);
            hintText.color = new Color(0.78f, 0.84f, 0.92f, 1f);

            colonistList = MakeScroll("Colonists", panel.transform, 260f);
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
            var bHead = MakeLabel(buildingsBlock.transform, "BHead", "Buildings (Materials + one colonist's XP)", 16f, FontStyles.Bold);
            buildingList = MakeScroll("Buildings", buildingsBlock.transform, 180f);

            var skip = MakeButton(panel.transform, "Skip", new Color(0.16f, 0.38f, 0.55f, 1f), 48f, Skip);

            root.SetActive(false);
        }

        public void Present(MainGameColony colony)
        {
            EnsureBuilt();
            if (colony == null || !colony.HasPendingUpgradeJuncture) return;
            selected = null;
            titleText.text = MainGameUiText.SanitizeForTmp(MainGameColony.JunctureTitle(colony.PeekPendingUpgradeJuncture()));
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
            if (buildingsBlock != null) buildingsBlock.SetActive(buildingsOn);

            int mats = colony.GetStock(MainGameResourceId.Minerals);
            hintText.text = MainGameUiText.SanitizeForTmp(
                buildingsOn
                    ? $"Each colonist spends their own experience. Pick someone, then train them or spend their XP with Materials on a building. Materials on hand: {mats}. Skip if you want to wait."
                    : "Each colonist spends their own experience. Building upgrades unlock after 20 beds are ready. Skip if you want to wait.");

            foreach (var c in colony.Roster)
            {
                bool can = MainGameData.SkillUpgradeXpCost(c.Skill) > 0
                    && c.Experience >= MainGameData.SkillUpgradeXpCost(c.Skill);
                int cost = MainGameData.SkillUpgradeXpCost(c.Skill);
                string line = $"{c.FirstName} · {MainGameColony.SkillTitle(c.Skill)} {RoleOf(c)} · {c.Experience} XP"
                    + (cost > 0 ? $"  (train: {cost} XP)" : "  (Expert)");
                bool isSel = selected == c;
                var captured = c;
                MakeRow(colonistList, line, isSel ? "Selected" : "Select", () =>
                {
                    selected = captured;
                    Rebuild(MainGameController.Instance?.Colony ?? colony);
                }, isSel, can ? "Train" : null, () =>
                {
                    selected = captured;
                    if (colony.TryUpgradeSkill(captured, out string note))
                        MainGameHUD.Instance?.PrependNote(note);
                    Rebuild(MainGameController.Instance?.Colony ?? colony);
                });
            }

            if (!buildingsOn) return;

            foreach (var t in colony.Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                if (!MainGameData.IsUpgradableBuilding(t.Building)) continue;
                bool busy = false;
                foreach (var s in colony.Board.Sites)
                    if (s.Tile == t.Index) { busy = true; break; }
                if (busy) continue;
                AddBuildingRow(colony, t.Index, MainGameData.Get(t.Building).DisplayName,
                    colony.BuildingEffectLine(t), t.UpgradeTier, investor =>
                    {
                        if (colony.TryUpgradeBuilding(t.Index, investor, out string note))
                            MainGameHUD.Instance?.PrependNote(note);
                    });
            }

            if (colony.HasFinishedMaterialsMine())
            {
                AddBuildingRow(colony, -1, "Deep-Core Mining Laser",
                    $"{colony.MineHarvestFor()} Materials a shift", colony.DeepCoreUpgradeTier, investor =>
                    {
                        if (colony.TryUpgradeDeepCore(investor, out string note))
                            MainGameHUD.Instance?.PrependNote(note);
                    });
            }
        }

        void AddBuildingRow(MainGameColony colony, int tile, string name, string effect, int tier,
            System.Action<MainGameColonist> apply)
        {
            int mats = MainGameData.BuildingUpgradeMaterialsCost(tier);
            int xp = MainGameData.BuildingUpgradeXpCost(tier);
            string label = tier >= MainGameData.BuildingUpgradeTierCap
                ? $"{name} · tier II · {effect}"
                : $"{name} · tier {Roman(tier)} · {effect}  (next: {mats} Materials + {xp} XP)";
            bool canPay = mats > 0 && xp > 0;
            MakeRow(buildingList, label, canPay ? "Upgrade" : "Max", () =>
            {
                if (!canPay) return;
                var investor = selected ?? colony.DefaultUpgradeInvestor(tile, xp);
                if (investor == null)
                {
                    MainGameHUD.Instance?.PrependNote("Pick a colonist with enough experience, or skip.");
                    return;
                }
                selected = investor;
                apply(investor);
                Rebuild(colony);
            }, false);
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
            MainGameTimeLapse.Instance?.ReleaseBriefingHold();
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
            vpRt.offsetMax = new Vector2(-4f, -4f);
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
            return content.transform;
        }

        void MakeRow(Transform parent, string label, string action, UnityEngine.Events.UnityAction onClick, bool selectedRow,
            string extraAction = null, UnityEngine.Events.UnityAction extraClick = null)
        {
            var row = new GameObject("Row", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.GetComponent<Image>().color = selectedRow
                ? new Color(0.16f, 0.32f, 0.42f, 1f)
                : new Color(0.08f, 0.11f, 0.16f, 1f);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(8, 8, 4, 4);
            h.spacing = 8f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childForceExpandWidth = false;
            h.childControlWidth = true;
            h.childControlHeight = true;
            row.GetComponent<LayoutElement>().minHeight = 36f;
            row.GetComponent<LayoutElement>().preferredHeight = 40f;
            var text = MakeLabel(row.transform, "L", label, 15f, FontStyles.Normal);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            var textLe = text.gameObject.AddComponent<LayoutElement>();
            textLe.flexibleWidth = 1f;
            if (!string.IsNullOrEmpty(extraAction) && extraClick != null)
                MakeButton(row.transform, extraAction, new Color(0.15f, 0.45f, 0.28f, 1f), 36f, extraClick, 110f);
            MakeButton(row.transform, action, new Color(0.18f, 0.36f, 0.52f, 1f), 36f, onClick, 110f);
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
