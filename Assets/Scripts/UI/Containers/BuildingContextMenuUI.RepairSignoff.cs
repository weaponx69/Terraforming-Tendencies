using GameDevTV.RTS.MainGame;
using TMPro;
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
            repairSignoffLabel.color = new Color(1f, 0.82f, 0.35f, 1f);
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
            if (col != null && target != null && !pickingCrew && !previewingConnect
                && MainGameController.Instance.TryResolveBuildingTile(target, out int tile)
                && col.IsOfflineBuilding(tile))
            {
                repairSignoffTile = tile;
                offline = true;
            }
            repairSignoffInfo.gameObject.SetActive(offline);
            bool needs = offline && col.NeedsRepairSignoff(repairSignoffTile);
            repairSignoffButton.gameObject.SetActive(needs);
            if (!offline) return;
            var t = col.Board.At(repairSignoffTile);
            bool scram = col.IsScrammed(repairSignoffTile) && !t.Broken;
            bool jury = col.IsBypassed(repairSignoffTile);
            repairSignoffInfo.text = (scram ? "SCRAMMED" : jury ? "JURY-RIGGED (BYPASS)" : "OFFLINE / BROKEN") + "\n<size=85%>" + col.OfflineStatusLine(repairSignoffTile) + "</size>";
            FitLabelHeight(repairSignoffInfo, repairSignoffInfo.GetComponent<LayoutElement>(), 0f, 26f, 6f);
            if (needs) repairSignoffLabel.text = scram ? "Restart Reactor" : jury ? "Approve Full Repair" : "Approve Repair";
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
    }
}
