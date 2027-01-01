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
        /// <summary>HGW-423: dedicated rotating autosave slot (slot_100.json) — never overwrites manual slots 1..15.</summary>
        public const int AutosaveSlot = 99;

        static string rootOverride;
        static string sessionIsolatedRoot;
        static bool loggedIsolationBlock;

        /// <summary>Tests point this at a temp folder. Once set in a running Play/player session, writes to the real folder stay blocked even if cleared before quit.</summary>
        public static string RootOverride
        {
            get => rootOverride;
            set
            {
                rootOverride = string.IsNullOrEmpty(value) ? null : value;
                if (!string.IsNullOrEmpty(rootOverride) && Application.isPlaying)
                {
                    sessionIsolatedRoot = rootOverride;
                    loggedIsolationBlock = false;
                }
            }
        }

        /// <summary>Hard kill-switch for test/benchmark harnesses: disables all slot/autosave writes immediately.</summary>
        public static bool SuppressAllSaves;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSessionIsolation()
        {
            SuppressAllSaves = false;
            loggedIsolationBlock = false;
            sessionIsolatedRoot = !string.IsNullOrEmpty(rootOverride) ? rootOverride : null;
        }

        static bool IsWriteBlocked()
        {
            if (SuppressAllSaves) return true;
            if (Application.isPlaying && !string.IsNullOrEmpty(sessionIsolatedRoot) && string.IsNullOrEmpty(rootOverride))
            {
                if (!loggedIsolationBlock)
                {
                    loggedIsolationBlock = true;
                    Debug.LogWarning("[MainGameSaveSlots] Blocked save/delete to real MainGameSlots folder because this session was isolated.");
                }
                return true;
            }
            return false;
        }

        /// <summary>The slot the running game writes progress into, or -1 (scene started directly, no slot).</summary>
        public static int ActiveSlot = -1;

        /// <summary>One-shot text for the first HUD note of a run (for example, "progress isn't restored yet").</summary>
        public static string PendingNotice;

        /// <summary>Continue: the snapshot the controller applies once the board is ready (PK item 16).</summary>
        public static MainGameGameSnapshot PendingLoad;

        /// <summary>HGW-205: true while the controller is restoring a Continue / camp-switch snapshot.</summary>
        public static bool ApplyingSnapshot;

        /// <summary>
        /// HGW-372: true from a menu Continue until that save is restored. Camp switches reload through the same path but
        /// are not a fresh load-in, so they leave this false (night play and running situations carry on unchanged).
        /// </summary>
        public static bool ContinueLoadIn;

        /// <summary>
        /// True from the moment a reload of the game scene is asked for until the new scene has loaded. The old scene still
        /// runs one more frame: it must not apply a pending Continue (the reloaded scene would then start fresh) or save.
        /// </summary>
        public static bool SceneReloadPending;

        /// <summary>
        /// True once this run owns the active slot: it started it (New Game, Restart), loaded its snapshot, or continued a
        /// slot that had no snapshot. A run that was meant to load a slot but didn't must never autosave over it (Brian t259u).
        /// </summary>
        public static bool RunOwnsSlot;

        /// <summary>A pending Continue may be applied in this scene (not while the scene is about to reload).</summary>
        public static bool LoadMayApplyNow => PendingLoad != null && !SceneReloadPending;

        /// <summary>The controller calls this once a Continue snapshot has been applied.</summary>
        public static void MarkLoadApplied() => RunOwnsSlot = true;

        /// <summary>Whether SaveNow may write the active slot now, and if not, why.</summary>
        public static bool CanSaveNow(out string why)
        {
            why = null;
            if (!IsValidSlot(ActiveSlot)) why = "no active slot";
            else if (SceneReloadPending) why = "the scene is reloading";
            else if (PendingLoad != null) why = "the slot's save has not been loaded yet";
            else if (!RunOwnsSlot) why = "this run did not load or start the slot, so its save is kept";
            return why == null;
        }

        /// <summary>Automation (playtest bot, tests) sets this to skip the menu overlay when the scene boots.</summary>
        public static bool SkipMenuOnBoot;

        static string Root => !string.IsNullOrEmpty(rootOverride)
            ? rootOverride
            : (Application.isPlaying && !string.IsNullOrEmpty(sessionIsolatedRoot)
                ? sessionIsolatedRoot
                : Path.Combine(Application.persistentDataPath, "MainGameSlots"));

        static string PathFor(int slot) => Path.Combine(Root, $"slot_{slot + 1}.json");

        /// <summary>Colony Ledger file (meta points between runs), beside the slots.</summary>
        public static string LedgerPath => Path.Combine(Root, "ledger.json");

        /// <summary>Slots 1..SlotCount are on the main menu; a run with no slot may also be given a later slot (slot_4, ...).</summary>
        public static bool IsValidSlot(int slot) => slot >= 0;

        /// <summary>
        /// A run with no slot (Editor Play with the main menu off, a playtest build) gets the lowest slot that has no file,
        /// so Pause &gt; Save always works. Existing saves are never picked, so none is overwritten (HGW-181).
        /// </summary>
        public static bool EnsureActiveSlot()
        {
            if (IsValidSlot(ActiveSlot)) return true;
            if (SceneReloadPending || PendingLoad != null) return false;
            for (int i = 0; i < 999; i++)
            {
                if (i == AutosaveSlot || File.Exists(PathFor(i))) continue;
                ActiveSlot = i;
                RunOwnsSlot = true;
                Debug.Log($"[MainGameSaveSlots] This run had no save slot; using free slot {i + 1}.");
                return true;
            }
            return false;
        }

        /// <summary>Every slot index that has a slot_N.json file on disk, lowest first (read-only).</summary>
        public static System.Collections.Generic.List<int> ListUsedSlots()
        {
            var list = new System.Collections.Generic.List<int>();
            try
            {
                if (!Directory.Exists(Root)) return list;
                foreach (var f in Directory.GetFiles(Root, "slot_*.json"))
                {
                    string n = Path.GetFileNameWithoutExtension(f).Substring("slot_".Length);
                    if (int.TryParse(n, out int num) && num >= 1 && !list.Contains(num - 1)) list.Add(num - 1);
                }
            }
            catch (Exception) { /* unreadable folder: show nothing extra */ }
            list.Sort();
            return list;
        }

        public static bool IsUsed(int slot) => IsValidSlot(slot) && File.Exists(PathFor(slot));

        public static bool HasAutosave() => IsUsed(AutosaveSlot);

        /// <summary>HGW-423: save to the dedicated rotating autosave slot without touching manual slots 1..15. Respects RootOverride.</summary>
        public static bool SaveAutosave(string reason, bool showToast = true)
        {
            if (IsWriteBlocked()) return false;
            if (SceneReloadPending || PendingLoad != null || ApplyingSnapshot) return false;
            var ctrl = MainGameController.Instance;
            if (ctrl == null || ctrl.Colony == null || !MainGameController.IsActive) return false;
            if (!ctrl.TryCaptureSnapshot(out var snap) || snap == null || snap.colony == null) return false;
            string now = DateTime.Now.ToString("o");
            var existing = Read(AutosaveSlot);
            var info = new MainGameSlotInfo
            {
                version = 2,
                colonyName = "AUTOSAVE · " + (ctrl.Colony.ActiveCamp != null ? ctrl.Colony.ActiveCamp.Def.Name : "Colony"),
                step = ctrl.Colony.MainGameStep,
                shift = ctrl.Colony.Week,
                status = $"Year {ctrl.Colony.Year} · Week {ctrl.Colony.Week} ({reason})",
                createdAt = existing != null && !string.IsNullOrEmpty(existing.createdAt) ? existing.createdAt : now,
                savedAt = now,
                hasSnapshot = true,
                snapshot = snap
            };
            bool ok = Write(AutosaveSlot, info);
            if (ok && showToast)
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote("Autosaved");
            return ok;
        }

        public static bool AnyUsed()
        {
            try { return Directory.Exists(Root) && Directory.GetFiles(Root, "slot_*.json").Length > 0; }
            catch (Exception) { return false; }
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
            if (IsWriteBlocked()) return false;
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
            if (IsWriteBlocked()) return;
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
            RunOwnsSlot = true;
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
            ContinueLoadIn = false;
            if (info.hasSnapshot && info.snapshot != null && info.snapshot.colony != null)
            {
                PendingLoad = info.snapshot;
                ContinueLoadIn = true; // HGW-372: daylight load-in + situation pacing apply to this restore only
                RunOwnsSlot = false;
                // A slot saved at an outpost reloads that outpost's map flavor (PK item 18).
                MainGameCampFlavor.Current = MainGameCampFlavor.FromSnapshot(info.snapshot);
                PendingNotice = $"Welcome back to {info.colonyName}, day {info.shift * 7}. The clock is running at 1x; press Space to pause.";
            }
            else
            {
                PendingLoad = null;
                RunOwnsSlot = true;
                PendingNotice = $"Slot {slot + 1} ({info.colonyName}, day {info.shift * 7}) has no saved colony yet, so this run starts the prologue fresh in that slot.";
            }
            return true;
        }

        /// <summary>
        /// Save the whole game into the active slot (PK item 16). Called at shift end, on opening the pause menu, on
        /// going back to the main menu, and by the pause menu's Save button. False when there is nothing to save yet.
        /// </summary>
        public static bool SaveNow(string reason)
        {
            if (!IsValidSlot(ActiveSlot)) EnsureActiveSlot();
            if (!CanSaveNow(out string why))
            {
                if (IsValidSlot(ActiveSlot)) Debug.Log($"[MainGameSaveSlots] Not saving slot {ActiveSlot + 1} ({reason}): {why}.");
                return false;
            }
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
            if (ok) Debug.Log($"[MainGameSaveSlots] Saved slot {ActiveSlot + 1} ({reason}): week {info.shift}, step {info.step}.");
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
            return $"{info.colonyName}  ·  Day {info.shift * 7}  ·  {info.status}";
        }

        public static string SavedWhen(MainGameSlotInfo info)
        {
            if (info == null || string.IsNullOrEmpty(info.savedAt)) return "";
            return DateTime.TryParse(info.savedAt, out var t) ? t.ToString("MMM d, h:mm tt") : "";
        }
    }
}
