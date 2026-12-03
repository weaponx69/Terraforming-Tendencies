using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    public enum MainGameLedgerPerk
    {
        None = 0,
        ExtraMaterials = 1,
        LongerFood = 2,
        VeteranCrew = 3,
    }

    [Serializable]
    public class MainGameLedgerRun
    {
        public string id = "";
        public List<string> keys = new();
    }

    [Serializable]
    public class MainGameLedgerData
    {
        public int version = 1;
        public int points;
        public int earnedTotal;
        public int spentTotal;
        public int runsFinished;
        public List<MainGameLedgerRun> runs = new();
    }

    /// <summary>
    /// Colony Ledger (PK item 12 B-R4, approved t628u; built in the item 18 gaps pass, t682u). Meta points that outlive a
    /// run: 1 per finished terraform goal, 2 for the contract, 5 more for the living-planet win. Spent on the Next landing
    /// screen before a new run. Each award is recorded under the run's id, so reloading a save cannot earn it twice.
    /// Stored as ledger.json beside the save slots; nothing is written when no slot is in use and no test folder is set.
    /// </summary>
    public static class MainGameLedger
    {
        public const int GoalPoints = 1;
        public const int ContractPoints = 2;
        public const int WinPoints = 5;
        public const int KeepRuns = 30;

        // Next landing shop (B-R4 costs: starting perk 2–4, crew cap +2 costs 4).
        public const int ExtraMaterialsCost = 2, ExtraMaterialsAmount = 40;
        public const int LongerFoodCost = 2, LongerFoodRations = 252;
        public const int VeteranCrewCost = 3;
        public const int CrewCapCost = 4, CrewCapBonus = 2;

        /// <summary>Chosen on the Next landing screen; applied once when the new run starts.</summary>
        public static MainGameLedgerPerk PendingPerk;
        public static bool PendingCrewCap;

        static MainGameLedgerData cache;
        static string cachePath;

        /// <summary>Only a real run in a save slot (or a test folder) writes the Ledger; EditMode tests never touch the player's file.</summary>
        public static bool CanWrite =>
            !string.IsNullOrEmpty(MainGameSaveSlots.RootOverride)
            || (Application.isPlaying && MainGameSaveSlots.IsValidSlot(MainGameSaveSlots.ActiveSlot));

        public static MainGameLedgerData Data
        {
            get
            {
                string path = MainGameSaveSlots.LedgerPath;
                if (cache != null && cachePath == path) return cache;
                cachePath = path;
                cache = null;
                try
                {
                    if (File.Exists(path)) cache = JsonUtility.FromJson<MainGameLedgerData>(File.ReadAllText(path));
                }
                catch (Exception e) { Debug.LogWarning($"[MainGameLedger] Could not read the Ledger: {e.Message}"); }
                cache ??= new MainGameLedgerData();
                return cache;
            }
        }

        public static int Points => Data.points;

        static void Save()
        {
            if (!CanWrite) return;
            try
            {
                string path = MainGameSaveSlots.LedgerPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(Data, true));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception e) { Debug.LogWarning($"[MainGameLedger] Could not save the Ledger: {e.Message}"); }
        }

        /// <summary>Award once per run and key. Returns the points added (0 when already awarded or not writable).</summary>
        public static int Award(string runId, string key, int points)
        {
            if (string.IsNullOrEmpty(runId) || string.IsNullOrEmpty(key) || points <= 0 || !CanWrite) return 0;
            var d = Data;
            var run = d.runs.Find(r => r.id == runId);
            if (run == null)
            {
                run = new MainGameLedgerRun { id = runId };
                d.runs.Add(run);
                while (d.runs.Count > KeepRuns) d.runs.RemoveAt(0);
            }
            if (run.keys.Contains(key)) return 0;
            run.keys.Add(key);
            d.points += points;
            d.earnedTotal += points;
            if (key == "win") d.runsFinished++;
            Save();
            return points;
        }

        public static int PerkCost(MainGameLedgerPerk p) => p switch
        {
            MainGameLedgerPerk.ExtraMaterials => ExtraMaterialsCost,
            MainGameLedgerPerk.LongerFood => LongerFoodCost,
            MainGameLedgerPerk.VeteranCrew => VeteranCrewCost,
            _ => 0
        };

        public static string PerkTitle(MainGameLedgerPerk p) => p switch
        {
            MainGameLedgerPerk.ExtraMaterials => $"+{ExtraMaterialsAmount} Materials at landing",
            MainGameLedgerPerk.LongerFood => $"+{LongerFoodRations} rations (longer opening food)",
            MainGameLedgerPerk.VeteranCrew => "A Veteran in the landing crew",
            _ => "No perk"
        };

        public static int PendingCost => PerkCost(PendingPerk) + (PendingCrewCap ? CrewCapCost : 0);

        /// <summary>Next landing screen: pick one starting perk (or none) and optionally the crew cap. False if unaffordable.</summary>
        public static bool TryChoose(MainGameLedgerPerk perk, bool crewCap, out string why)
        {
            int cost = PerkCost(perk) + (crewCap ? CrewCapCost : 0);
            if (cost > Points) { why = $"That costs {cost} Ledger Points (you have {Points})."; return false; }
            PendingPerk = perk;
            PendingCrewCap = crewCap;
            why = "";
            return true;
        }

        /// <summary>Pays for the pending choice when the new run actually starts. Returns false (and clears it) if unaffordable.</summary>
        public static bool TryPayPending()
        {
            int cost = PendingCost;
            if (cost <= 0) return true;
            if (cost > Points || !CanWrite) { PendingPerk = MainGameLedgerPerk.None; PendingCrewCap = false; return false; }
            Data.points -= cost;
            Data.spentTotal += cost;
            Save();
            return true;
        }

        /// <summary>Tests: forget the cached file (after changing RootOverride).</summary>
        public static void ResetCache()
        {
            cache = null;
            cachePath = null;
        }
    }

    public sealed partial class MainGameColony
    {
        /// <summary>Id of this run for the Ledger (new at each landing; saved with the run).</summary>
        public string LedgerRunId { get; private set; }
        public int LedgerCrewCapBonus { get; private set; }
        public string LastLedgerNote { get; private set; } = "";

        public int CrewRequestCap => MainGameData.CrewRequestMaxTotal + LedgerCrewCapBonus;

        void NewLedgerRun()
        {
            LedgerRunId = Guid.NewGuid().ToString("N");
            LedgerCrewCapBonus = 0;
            LastLedgerNote = "";
        }

        void AwardLedger(string key, int points)
        {
            if (string.IsNullOrEmpty(LedgerRunId)) LedgerRunId = Guid.NewGuid().ToString("N");
            int got = MainGameLedger.Award(LedgerRunId, key, points);
            if (got > 0)
                LastLedgerNote = $"+{got} Colony Ledger point{(got == 1 ? "" : "s")} ({MainGameLedger.Points} banked for the next landing).";
        }

        /// <summary>Apply what was bought on the Next landing screen to a fresh landing (once).</summary>
        public string ApplyPendingLedgerPerks()
        {
            var perk = MainGameLedger.PendingPerk;
            bool cap = MainGameLedger.PendingCrewCap;
            MainGameLedger.PendingPerk = MainGameLedgerPerk.None;
            MainGameLedger.PendingCrewCap = false;
            if (perk == MainGameLedgerPerk.None && !cap) return "";
            MainGameLedger.PendingPerk = perk;
            MainGameLedger.PendingCrewCap = cap;
            bool paid = MainGameLedger.TryPayPending();
            MainGameLedger.PendingPerk = MainGameLedgerPerk.None;
            MainGameLedger.PendingCrewCap = false;
            if (!paid) return "";
            var bits = new List<string>();
            switch (perk)
            {
                case MainGameLedgerPerk.ExtraMaterials:
                    AddStock(MainGameResourceId.Minerals, MainGameLedger.ExtraMaterialsAmount);
                    bits.Add($"+{MainGameLedger.ExtraMaterialsAmount} Materials");
                    break;
                case MainGameLedgerPerk.LongerFood:
                    Rations += MainGameLedger.LongerFoodRations;
                    bits.Add($"+{MainGameLedger.LongerFoodRations} rations");
                    break;
                case MainGameLedgerPerk.VeteranCrew:
                    if (Roster.Count > 0)
                    {
                        Roster[0].Skill = MainGameData.ColonistSkillVeteran;
                        bits.Add($"{Roster[0].Name} lands as a Veteran");
                    }
                    break;
            }
            if (cap)
            {
                LedgerCrewCapBonus += MainGameLedger.CrewCapBonus;
                bits.Add($"Request crew cap +{MainGameLedger.CrewCapBonus}");
            }
            LastLedgerNote = "Colony Ledger: " + string.Join(", ", bits) + ".";
            return LastLedgerNote;
        }
    }
}
