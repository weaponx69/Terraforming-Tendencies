using GameDevTV.RTS.Units;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>
    /// HGW-357 (Brian approved 2026-12-26): right-click the Starship or a colonist-occupied building to
    /// "Bury under Regolith" (cosmic-ray shielding). Shows burial progress while the crew piles regolith.
    /// </summary>
    public partial class BuildingContextMenuUI
    {
        Button burialButton;
        TextMeshProUGUI burialLabel;
        TextMeshProUGUI burialInfo;
        int burialTile = -1;
        bool burialCancelMode;
        float burialNextRefresh;

        void BuildRegolithBurialRows(Transform parent, TMP_FontAsset font)
        {
            burialInfo = CreateLabel(parent, "Regolith Burial Info", font, 13f, FontStyles.Normal);
            burialInfo.alignment = TextAlignmentOptions.Center;
            burialInfo.textWrappingMode = TextWrappingModes.Normal;
            burialInfo.color = new Color(1f, 0.78f, 0.55f, 1f);
            burialInfo.gameObject.SetActive(false);
            burialButton = CreateMenuButton(parent, "Bury Under Regolith Button", out burialLabel, font);
            burialButton.onClick.AddListener(OnRegolithBurialClicked);
            burialLabel.fontStyle = FontStyles.Bold;
            burialLabel.textWrappingMode = TextWrappingModes.Normal;
            burialButton.gameObject.SetActive(false);
        }

        int ResolveBurialTile(MainGameColony col)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null || target == null) return -1;
            if (ctrl.TryResolveBuildingTile(target, out int tile) && tile >= 0 && tile < col.Board.Tiles.Count
                && MainGameColony.IsColonistOccupiedBuilding(col.Board.At(tile).Building))
                return tile;
            return -1;
        }

        void RefreshRegolithBurial()
        {
            if (burialButton == null || burialInfo == null) return;
            var col = ConnectColony;
            burialTile = -1;
            bool show = false;
            if (col != null && target != null && !pickingCrew && !previewingConnect
                && target.Progress.State == BuildingProgress.BuildingState.Completed)
            {
                burialTile = ResolveBurialTile(col);
                show = burialTile >= 0;
            }
            burialInfo.gameObject.SetActive(show);
            burialButton.gameObject.SetActive(show);
            if (!show) return;
            var t = col.Board.At(burialTile);
            burialInfo.text = col.RegolithBurialStatusLine(burialTile);
            burialInfo.color = !t.RegolithBuried && !t.BurialOrdered && col.CosmicRadiationHazardous
                ? new Color(1f, 0.55f, 0.42f, 1f) : new Color(0.95f, 0.82f, 0.6f, 1f);
            FitLabelHeight(burialInfo, burialInfo.GetComponent<LayoutElement>(), 0f, 26f, 6f);
            var img = burialButton.GetComponent<Image>();
            burialCancelMode = false;
            if (t.RegolithBuried)
            {
                burialLabel.text = "Buried under Regolith";
                burialButton.interactable = false;
                if (img != null) img.color = new Color(0.45f, 0.32f, 0.22f, 1f);
            }
            else if (t.BurialOrdered)
            {
                burialCancelMode = true;
                burialLabel.text = $"Cancel Burial (+{MainGameColony.BurialMaterialsCost(t.Building)} Mat)";
                burialButton.interactable = true;
                if (img != null) img.color = new Color(0.55f, 0.36f, 0.22f, 1f);
            }
            else
            {
                bool ok = col.CanOrderRegolithBurial(burialTile, out string why);
                int cost = MainGameColony.BurialMaterialsCost(t.Building);
                burialLabel.text = ok ? $"Bury under Regolith ({cost} Mat)" : $"Bury under Regolith — {why}";
                burialButton.interactable = ok;
                if (img != null) img.color = ok ? new Color(0.78f, 0.45f, 0.18f, 1f) : new Color(0.3f, 0.26f, 0.24f, 1f);
            }
            burialLabel.color = burialButton.interactable ? new Color(0.08f, 0.05f, 0.03f, 1f) : new Color(0.8f, 0.78f, 0.74f, 1f);
            FitLabelHeight(burialLabel, burialButton.GetComponent<LayoutElement>(), 20f, 34f, 12f);
        }

        void OnRegolithBurialClicked()
        {
            var col = ConnectColony;
            if (col == null || burialTile < 0) return;
            string message;
            if (burialCancelMode) col.TryCancelRegolithBurial(burialTile, out message);
            else col.TryOrderRegolithBurial(burialTile, out message);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(message);
            RefreshRegolithBurial();
            if (panelRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
        }

        void TickRegolithBurialMenu()
        {
            if (burialButton == null || panelRt == null || !panelRt.gameObject.activeSelf) return;
            if (Time.unscaledTime < burialNextRefresh) return;
            burialNextRefresh = Time.unscaledTime + 0.5f;
            bool wasShown = burialButton.gameObject.activeSelf;
            RefreshRegolithBurial();
            if (wasShown != burialButton.gameObject.activeSelf && panelRt != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
        }
    }
}
