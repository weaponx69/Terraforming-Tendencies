using System;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// M84 Renewable Deep-Core / Secondary Vein (warming & regolith plan Slice 1, APPROVED 2026-12-21, Brian t1494u).
    /// When a mine works its primary deposit down to 0, the pad taps a Secondary Deep Vein: an endless deep seam that
    /// yields a reduced share of the mine's normal output, so mining camps never hit a permanent Materials deadlock.
    /// The share is 55% of the primary yield, rising to 80% at Deep-Core upgrade tier I and 100% at tier II.
    /// No save field: a pad with 0 left is on its deep vein, so older saves with depleted pads load straight onto it.
    /// </summary>
    public static class MainGameDeepVein
    {
        public const float BaseShare = 0.55f;
        public const float Tier1Share = 0.80f;
        public const float Tier2Share = 1.00f;

        static readonly HashSet<int> announced = new();

        public static float Share(MainGameColony colony)
        {
            int tier = colony != null ? colony.DeepCoreUpgradeTier : 0;
            return tier >= 2 ? Tier2Share : tier == 1 ? Tier1Share : BaseShare;
        }

        public static int SharePercent(MainGameColony colony) => Mathf.RoundToInt(Share(colony) * 100f);

        /// <summary>True when this pad is worked out and now draws on its Secondary Deep Vein.</summary>
        public static bool IsDeepVein(GatherableSupply deposit) => deposit != null && deposit.Amount <= 0;

        /// <summary>Deep-vein output for one mine call, carrying the fraction so hourly slices still add up.</summary>
        public static int Take(GatherableSupply deposit, int want, ref double carry)
        {
            if (deposit == null || want <= 0) return 0;
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            carry += want * (double)Share(colony);
            int whole = (int)(carry + 1e-9);
            carry -= whole;
            return whole;
        }

        /// <summary>One-line notice the first time a pad taps its deep vein this session.</summary>
        public static void Announce(GatherableSupply deposit, MainGameResourceId type)
        {
            if (deposit == null) return;
            if (!announced.Add(deposit.GetInstanceID())) return;
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            string res = MainGameResourceIdUtil.ToTypeName(type);
            GameDevTV.RTS.UI.PlacementErrorUI.Show(
                $"Secondary Deep Vein tapped: this {res} pad is worked out, so its mine now draws the deep seam at {SharePercent(colony)}% output (rises with Deep-Core upgrades).", null);
            Debug.Log($"[MainGame] M84 Secondary Deep Vein tapped on a {res} pad.");
        }

        /// <summary>Finished mine pads in view that are on their Secondary Deep Vein.</summary>
        public static int DeepVeinPadsInView()
        {
            int n = 0;
            foreach (var m in UnityEngine.Object.FindObjectsByType<MainGameMineExtractor>(FindObjectsInactive.Exclude))
                if (m != null && IsDeepVein(m.Deposit)) n++;
            return n;
        }
    }
}
