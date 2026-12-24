using GameDevTV.RTS.MainGame;
using TMPro;
using GameDevTV.RTS.Units;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>
    /// Repair sign-off (Brian 2026-12-18): a broken building or scrammed reactor waits until the player presses
    /// Approve Repair / Restart Reactor here (or on its alert row) before crew repair or restart it.
    /// </summary>
    public partial class BuildingContextMenuUI
    {
        Button repairSignoffButton;
        TextMeshProUGUI repairSignoffLabel;
        TextMeshProUGUI repairSignoffInfo;
        int repairSignoffTile = -1;

        void BuildRepairSignoffRows(Transform parent, TMP_FontAsset font)
        {
            repairSignoffInfo = CreateLabel(parent, "Repair Signoff Info", font, 15f, FontStyles.Normal);
            repairSignoffInfo.alignment = TextAlignmentOptions.Center;
            repairSignoffInfo.color = new Color(1f, 0.55f, 0.45f, 1f);
            repairSignoffInfo.gameObject.SetActive(false);
            repairSignoffButton = CreateMenuButton(parent, "Approve Repair Button", out repairSignoffLabel, font);
            repairSignoffButton.onClick.AddListener(OnRepairSignoffClicked);
            repairSignoffLabel.fontStyle = FontStyles.Bold;
            repairSignoffLabel.color = new Color(0.06f, 0.06f, 0.08f, 1f);
            var sigImg = repairSignoffButton.GetComponent<Image>();
            if (sigImg != null) sigImg.color = new Color(0.95f, 0.65f, 0.12f, 1f);
            repairSignoffButton.gameObject.SetActive(false);
            // Put the sign-off rows right under the title, above Repair / Demolish.
            repairSignoffInfo.transform.SetSiblingIndex(1);
            repairSignoffButton.transform.SetSiblingIndex(2);
        }

        void RefreshRepairSignoff()
        {
            if (repairSignoffButton == null || repairSignoffInfo == null) return;
            var col = ConnectColony;
            repairSignoffTile = -1;
            bool offline = false;
            if (col != null && target != null && !pickingCrew && !previewingConnect)
            {
                int tile = ResolveOfflineTile(col, target);
                if (tile >= 0)
                {
                    repairSignoffTile = tile;
                    offline = true;
                }
            }
            repairSignoffInfo.gameObject.SetActive(offline);
            bool needs = offline && col.NeedsRepairSignoff(repairSignoffTile);
            repairSignoffButton.gameObject.SetActive(needs);
            if (!offline) return;
            var t = col.Board.At(repairSignoffTile);
            bool scram = col.IsScrammed(repairSignoffTile) && !t.Broken;
            bool jury = col.IsBypassed(repairSignoffTile);
            repairSignoffInfo.text = col.OfflineMarkerHeadline(repairSignoffTile) + "\n<size=85%>" + col.OfflineStatusLine(repairSignoffTile) + "</size>";
            FitLabelHeight(repairSignoffInfo, repairSignoffInfo.GetComponent<LayoutElement>(), 0f, 26f, 6f);
            if (needs) repairSignoffLabel.text = scram ? "Restart Reactor" : jury ? "Approve Full Repair" : "Approve Repair";
        }

        /// <summary>
        /// HGW-316: the offline tile for this menu's building. Uses the usual building-tile lookup, and if that lands on
        /// a tile that isn't offline (tall reactor meshes can resolve to a neighbour), falls back to the offline building
        /// whose world object is this menu's target, so a scrammed reactor always gets its Restart Reactor button.
        /// </summary>
        static int ResolveOfflineTile(MainGameColony col, BaseBuilding target)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl.TryResolveBuildingTile(target, out int tile) && col.IsOfflineBuilding(tile)) return tile;
            foreach (int offline in col.OfflineBuildingTiles())
            {
                if (ctrl.TryGetCell(offline, out Vector2Int cell)
                    && MainGameOfflineMarker.BuildingOnCell(cell) == target)
                    return offline;
            }
            return -1;
        }

        void OnRepairSignoffClicked()
        {
            var col = ConnectColony;
            if (col == null || repairSignoffTile < 0) return;
            col.ApproveRepair(repairSignoffTile, out string message);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(message);
            RefreshRepairSignoff();
            if (panelRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
        }

        void PulseRepairSignoffButton()
        {
            if (repairSignoffButton == null || !repairSignoffButton.gameObject.activeInHierarchy) return;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f);
            var img = repairSignoffButton.GetComponent<Image>();
            if (img != null) img.color = Color.Lerp(new Color(0.86f, 0.42f, 0.05f, 1f), new Color(1f, 0.82f, 0.18f, 1f), pulse);
            repairSignoffButton.transform.localScale = Vector3.one * Mathf.Lerp(0.99f, 1.05f, pulse);
        }
    }
}
