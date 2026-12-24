using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
        /// <summary>
        /// Brian 2026-12-16 (t732u): Connect Power / Link to another grid offered the yellow route and Confirm even when the
        /// colony could not pay for the cable (or had no free cable crew); Confirm then failed and the only word of it was an
        /// 8-second corner note. These helpers say up front what the cable costs, what is on hand and why it can't start,
        /// and keep the last refusal or stall as a lasting GUIDE line. Cable costs are unchanged.
        /// </summary>
        public sealed partial class MainGameColony
        {
            string cableNotice = "";
            int cableNoticeTarget = -1;
            bool cableNoticeLink;
            int cableNoticeCost;

            public int CableMaterialsOnHand => GetStock(MainGameResourceId.Minerals);

            /// <summary>"Cable: 6 tiles · 12 Materials (you have 8)".</summary>
            public string CableCostLine(MainGameCablePlan plan)
            {
                if (plan == null) return "";
                string src = CableCostText(plan.Route.Count);
                return plan.Cost > 0
                    ? $"Cable: {plan.Route.Count} tiles · {src} (you have {CableMaterialsOnHand} Materials)"
                    : $"Cable: {plan.Route.Count} tiles · {src}";
            }

            // HGW-306: count everyone who can actually lay cable. Since 2026-12-20 any idle colonist can lay cable
            // (PickCableCrew falls back to PickSubstitute), but this check only counted builders, so Confirm stayed
            // greyed ("needs 2 free builders, 1 free") while idle non-builders were standing by.
            int FreeCableBuilders()
            {
                int free = 0;
                foreach (var c in Roster)
                    if (CanTakeNewJob(c)) free++;
                return free;
            }

            /// <summary>Why confirming <paramref name="plan"/> would not start right now ("" when it can start).</summary>
            public string CablePlanBlocker(MainGameCablePlan plan, bool link)
            {
                if (plan == null) return "";
                string what = link ? "Link to another grid" : "Connect Power";
                int have = CableMaterialsOnHand;
                if (have < plan.Cost)
                {
                    int missing = plan.Cost - have;
                    return $"Not enough Materials: this cable needs {plan.Cost} and you have {have} ({missing} more needed). "
                        + MaterialsHowToLine();
                }
                if (!ColonistsWorking)
                    return $"The crew is stopped until Satisfaction reaches {MainGameData.WorkThreshold}.";
                int free = FreeCableBuilders();
                int needCrew = EffectiveCableCrewSize;
                if (free < needCrew)
                    return $"No cable crew free: {what} needs {needCrew} free {(needCrew == 1 ? "colonist" : "colonists")} (builders first, any idle colonist can help), {free} free"
                        + RefusersFor(BuilderSlot, null) + ". Wait for a builder to finish, then confirm.";
                return "";
            }

            public void NoteCableStartFailure(int target, bool link, string message)
            {
                cableNoticeTarget = target;
                cableNoticeLink = link;
                cableNotice = message ?? "";
                cableNoticeCost = -1;
                if (link ? PlanPowerLink(target, -1, out var plan, out _) : PlanConnectPower(target, -1, out plan, out _))
                    cableNoticeCost = plan.Cost;
            }

            public void ClearCableNotice() { cableNotice = ""; cableNoticeTarget = -1; cableNoticeCost = -1; }

            string CableTargetName(int tile)
            {
                if (tile < 0 || tile >= Board.Tiles.Count) return "building";
                var id = Board.At(tile).Building;
                return id == MainGameBuildingId.CommandPost ? MainGameOutpostHub.HubName : MainGameData.Get(id).DisplayName;
            }

            /// <summary>Lasting GUIDE line: the last refused cable start, or why a confirmed cable job is not moving.</summary>
            public string CableNoticeGuideLine()
            {
                if (cableJob != null)
                {
                    string stall = "";
                    if (HazardPauseShifts > 0) stall = "the cable crew is sheltering from the storm, laying resumes after it";
                    else if (!ColonistsWorking) stall = $"the cable crew is stopped until Satisfaction reaches {MainGameData.WorkThreshold}";
                    else if (CableCrewCount() < EffectiveCableCrewSize)
                        stall = $"waiting for free crew, any idle colonist can help at 25% speed ({CableCrewCount()}/{EffectiveCableCrewSize} on the cable crew)";
                    if (stall.Length == 0) return "";
                    return $"CABLE: The cable to the {CableJobTargetName()} is not being laid: {stall}.";
                }
                if (string.IsNullOrEmpty(cableNotice) || cableNoticeTarget < 0) return "";
                // Forget the refusal once that building is gone or has its power line.
                if (cableNoticeTarget >= Board.Tiles.Count || Board.At(cableNoticeTarget).Building == MainGameBuildingId.None) return "";
                if (!cableNoticeLink && !NeedsPowerConnection(cableNoticeTarget)) return "";
                string name = CableTargetName(cableNoticeTarget);
                string action = cableNoticeLink ? "Link to another grid" : "Connect Power";
                int have = CableMaterialsOnHand;
                if (cableNoticeCost >= 0 && (cableNotice.StartsWith("Need ", StringComparison.Ordinal)
                        || cableNotice.StartsWith("Not enough Materials", StringComparison.Ordinal)))
                {
                    if (have >= cableNoticeCost)
                        return $"CABLE: You now have {have} Materials, enough for the {cableNoticeCost}-Material cable to the {name}. Right-click the {name} and choose {action}.";
                    return $"CABLE: The cable to the {name} was not laid: it needs {cableNoticeCost} Materials and you have {have} "
                        + $"({cableNoticeCost - have} more needed). " + MaterialsHowToLine()
                        + $" Then right-click the {name} and choose {action}.";
                }
                return $"CABLE: The cable to the {name} did not start: {cableNotice}";
            }
        }
}
