using System;
using System.IO;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>One slot's record: progress metadata (t656u) plus, from version 2, the game snapshot (PK item 16).</summary>
    [Serializable]
    public class MainGameSlotInfo
    {
        public int version = 2;
        public string colonyName = "";
        public int step;
        public int shift;
        public string status = "";
        public string createdAt = "";
        public string savedAt = "";
        /// <summary>False for version-1 slots (metadata only) and for a New Game that has not saved yet.</summary>
        public bool hasSnapshot;
        public MainGameGameSnapshot snapshot;
    }

    /// <summary>
    /// Save slots for the main menu. Three JSON files under <c>persistentDataPath/MainGameSlots</c>.
    /// Each records the colony name, the prologue step, the shift, a status and the date, and is refreshed whenever a
    /// shift ends. The colony itself (buildings, crew, stock, fog) is NOT written yet, so a slot cannot restore a game.
    /// </summary>
    public static class MainGameSaveSlots
    {
        public const int SlotCount = 3;

        /// <summary>Tests point this at a temp folder.</summary>
        public static string RootOverride;

        /// <summary>The slot the running game writes progress into, or -1 (scene started directly, no slot).</summary>
        public static int ActiveSlot = -1;

        /// <summary>One-shot text for the first HUD note of a run (for example, "progress isn't restored yet").</summary>
        public static string PendingNotice;

        /// <summary>Continue: the snapshot the controller applies once the board is ready (PK item 16).</summary>
        public static MainGameGameSnapshot PendingLoad;

        /// <summary>Automation (playtest bot, tests) sets this to skip the menu overlay when the scene boots.</summary>
        public static bool SkipMenuOnBoot;

        static string Root => !string.IsNullOrEmpty(RootOverride)
            ? RootOverride
            : Path.Combine(Application.persistentDataPath, "MainGameSlots");

        static string PathFor(int slot) => Path.Combine(Root, $"slot_{slot + 1}.json");

        /// <summary>Colony Ledger file (meta points between runs), beside the slots.</summary>
        public static string LedgerPath => Path.Combine(Root, "ledger.json");

        public static bool IsValidSlot(int slot) => slot >= 0 && slot < SlotCount;

        public static bool IsUsed(int slot) => IsValidSlot(slot) && File.Exists(PathFor(slot));

        public static bool AnyUsed()
        {
            for (int i = 0; i < SlotCount; i++)
                if (IsUsed(i)) return true;
            return false;
        }

        public static MainGameSlotInfo Read(int slot)
        {
            if (!IsUsed(slot)) return null;
            try { return JsonUtility.FromJson<MainGameSlotInfo>(File.ReadAllText(PathFor(slot))); }
            catch (Exception e)
            {
                Debug.LogWarning($"[MainGameSaveSlots] Slot {slot + 1} unreadable: {e.Message}");
                return null;
            }
        }

        static bool Write(int slot, MainGameSlotInfo info)
        {
            try
            {
                Directory.CreateDirectory(Root);
                // Write a temp file first so a crash mid-save can't leave a half-written slot.
                string path = PathFor(slot);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(info, false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MainGameSaveSlots] Could not write slot {slot + 1}: {e.Message}");
                return false;
            }
        }

        public static void Delete(int slot)
        {
            if (!IsUsed(slot)) return;
            try { File.Delete(PathFor(slot)); } catch (Exception) { /* ignore */ }
        }

        /// <summary>New Game into this slot (replacing whatever was there). Makes it the active slot.</summary>
        public static MainGameSlotInfo StartNew(int slot)
        {
            if (!IsValidSlot(slot)) return null;
            string now = DateTime.Now.ToString("o");
            var info = new MainGameSlotInfo
            {
                colonyName = "Colony " + (slot + 1),
                step = 0,
                shift = 1,
                status = "Prologue",
                createdAt = now,
                savedAt = now
            };
            Write(slot, info);
            ActiveSlot = slot;
            MainGameCampFlavor.Current = MainGameSectorSpecialty.HomeCamp;
            PendingNotice = null;
            PendingLoad = null;
            return info;
        }

        /// <summary>
        /// Continue from a used slot. A slot with a snapshot is restored once the board is ready (clock paused). An old
        /// metadata-only slot starts the prologue fresh in that slot and says so.
        /// </summary>
        public static bool BeginContinue(int slot)
        {
            var info = Read(slot);
            if (info == null) return false;
            ActiveSlot = slot;
            if (info.hasSnapshot && info.snapshot != null && info.snapshot.colony != null)
            {
                PendingLoad = info.snapshot;
                // A slot saved at an outpost reloads that outpost's map flavor (PK item 18).
                MainGameCampFlavor.Current = MainGameCampFlavor.FromSnapshot(info.snapshot);
                PendingNotice = $"Welcome back to {info.colonyName}, shift {info.shift}. The clock is paused; press Space or 1x when you're ready.";
            }
            else
            {
                PendingLoad = null;
                PendingNotice = $"Slot {slot + 1} ({info.colonyName}, shift {info.shift}) has no saved colony yet, so this run starts the prologue fresh in that slot.";
            }
            return true;
        }

        /// <summary>
        /// Save the whole game into the active slot (PK item 16). Called at shift end, on opening the pause menu, on
        /// going back to the main menu, and by the pause menu's Save button. False when there is nothing to save yet.
        /// </summary>
        public static bool SaveNow(string reason)
        {
            if (!IsValidSlot(ActiveSlot) || PendingLoad != null) return false;
            var ctrl = MainGameController.Instance;
            if (ctrl == null || !ctrl.TryCaptureSnapshot(out var snapshot)) return false;
            var colony = ctrl.Colony;
            var info = Read(ActiveSlot) ?? new MainGameSlotInfo
            {
                colonyName = "Colony " + (ActiveSlot + 1),
                createdAt = DateTime.Now.ToString("o")
            };
            info.version = 2;
            info.step = colony.MainGameStep;
            info.shift = colony.Week;
            info.status = StatusFor(colony.MainGameStep, colony.TerraformChapterActive, colony.ContractCancelled);
            info.savedAt = DateTime.Now.ToString("o");
            info.hasSnapshot = true;
            info.snapshot = snapshot;
            bool ok = Write(ActiveSlot, info);
            if (ok) Debug.Log($"[MainGameSaveSlots] Saved slot {ActiveSlot + 1} ({reason}): shift {info.shift}, step {info.step}.");
            return ok;
        }

        static string StatusFor(int step, bool terraforming, bool contractLost) =>
            contractLost ? "Contract lost"
            : terraforming ? "Terraforming"
            : step >= MainGameData.MainGameSteps ? "Prologue complete"
            : "Prologue";

        /// <summary>Refresh the active slot's metadata. No slot (started in-editor from the scene) means nothing is written.</summary>
        public static void RecordProgress(int step, int shift, bool terraforming, bool contractLost)
        {
            if (!IsValidSlot(ActiveSlot)) return;
            var info = Read(ActiveSlot) ?? new MainGameSlotInfo
            {
                colonyName = "Colony " + (ActiveSlot + 1),
                createdAt = DateTime.Now.ToString("o")
            };
            info.step = step;
            info.shift = shift;
            info.status = contractLost ? "Contract lost"
                : terraforming ? "Terraforming"
                : step >= MainGameData.MainGameSteps ? "Prologue complete"
                : "Prologue";
            info.savedAt = DateTime.Now.ToString("o");
            Write(ActiveSlot, info);
        }

        public static string Describe(MainGameSlotInfo info)
        {
            if (info == null) return "Empty";
            return $"{info.colonyName}  ·  Shift {info.shift}  ·  {info.status}";
        }

        public static string SavedWhen(MainGameSlotInfo info)
        {
            if (info == null || string.IsNullOrEmpty(info.savedAt)) return "";
            return DateTime.TryParse(info.savedAt, out var t) ? t.ToString("MMM d, h:mm tt") : "";
        }
    }
}
