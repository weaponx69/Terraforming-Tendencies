using System.Collections.Generic;
using GameDevTV.RTS.UI;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Editor/demo horizontal slice: six saved beats across the full game (survival contract → planet terraform → living planet).
    /// Not a separate mode — normal MainGame play with chapter narration. F10 advances while the tour is active.
    /// </summary>
    public static class MainGameHorizontalSlice
    {
        public const string EnvVar = "TT_HORIZONTAL_SLICE";

#if UNITY_EDITOR
        public const string EditorPrefChapter = "TT_HORIZONTAL_SLICE";
        public const string EditorPrefSkipMenu = "TT_HORIZONTAL_SLICE_SKIP_MENU";
#endif

        public enum Chapter
        {
            Opening = 0,
            MidPrologue = 1,
            ContractWon = 2,
            TerraformStart = 3,
            TerraformMid = 4,
            LivingPlanet = 5,
        }

        public static bool TourActive { get; private set; }
        public static Chapter CurrentChapter { get; private set; } = Chapter.Opening;

        static Chapter? _pending;

        public static bool ShouldApply => _pending.HasValue;

        public static void Request(Chapter chapter)
        {
            _pending = chapter;
            CurrentChapter = chapter;
            TourActive = true;
        }

        public static void RequestFromEnvironment()
        {
            string raw = System.Environment.GetEnvironmentVariable(EnvVar);
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(raw))
                raw = UnityEditor.EditorPrefs.GetString(EditorPrefChapter, "");
            if (UnityEditor.EditorPrefs.GetBool(EditorPrefSkipMenu, false))
                MainGameSaveSlots.SkipMenuOnBoot = true;
#endif
            if (string.IsNullOrEmpty(raw)) return;
            if (System.Enum.TryParse(raw, true, out Chapter ch))
                Request(ch);
        }

        public static void PersistChapterForNextPlay(Chapter chapter)
        {
            System.Environment.SetEnvironmentVariable(EnvVar, chapter.ToString());
#if UNITY_EDITOR
            UnityEditor.EditorPrefs.SetString(EditorPrefChapter, chapter.ToString());
            UnityEditor.EditorPrefs.SetBool(EditorPrefSkipMenu, true);
#endif
            Request(chapter);
        }

        public static void ClearPlayPersistence()
        {
            System.Environment.SetEnvironmentVariable(EnvVar, null);
#if UNITY_EDITOR
            UnityEditor.EditorPrefs.DeleteKey(EditorPrefChapter);
            UnityEditor.EditorPrefs.DeleteKey(EditorPrefSkipMenu);
#endif
        }

        /// <summary>Full automated / playtest runs must start at prologue — not a persisted F10 tour chapter.</summary>
        public static void CancelTourForFullRun()
        {
            TourActive = false;
            _pending = null;
            CurrentChapter = Chapter.Opening;
            ClearPlayPersistence();
        }

        public static void Apply(MainGameController ctrl)
        {
            if (ctrl?.Colony == null) return;
            var chapter = _pending ?? CurrentChapter;
            _pending = null;
            CurrentChapter = chapter;
            TourActive = true;
            if (chapter != Chapter.Opening)
                ctrl.SuppressOpeningBriefingForTour();
            switch (chapter)
            {
                case Chapter.Opening:
                    ApplyOpening(ctrl);
                    break;
                case Chapter.MidPrologue:
                    ApplyMidPrologue(ctrl);
                    break;
                case Chapter.ContractWon:
                    ApplyContractWon(ctrl);
                    break;
                case Chapter.TerraformStart:
                    ApplyTerraformStart(ctrl);
                    break;
                case Chapter.TerraformMid:
                    ApplyTerraformMid(ctrl);
                    break;
                case Chapter.LivingPlanet:
                    ApplyLivingPlanet(ctrl);
                    break;
            }
            if (chapter != Chapter.Opening)
            {
                MainGamePerfScenario.SpawnBoardBuildingsFromState(ctrl);
                MainGameSearchedTiles.Instance?.RefreshAll();
                MainGameIceMarkers.Instance?.RebuildAll();
            }

            GameDevTV.RTS.Environment.ClimateVisualStages.Instance?.RecalculateTarget();
            MainGameHUD.Instance?.Refresh(ctrl.Colony, force: true);
            ctrl.FrameCameraOnCommandPost();
            Debug.Log($"[MainGameHorizontalSlice] Applied chapter {chapter} (step {ctrl.Colony.MainGameStep}, terraform {ctrl.Colony.TerraformChapterActive}).");
        }

        public static void AdvanceChapter(MainGameController ctrl)
        {
            if (ctrl == null) return;
            int next = (int)CurrentChapter + 1;
            if (next > (int)Chapter.LivingPlanet)
            {
                ShowTourNote("Horizontal slice tour complete. Play a full run from the main menu, or pick a chapter under Tools > Terraforming > Horizontal slice tour.");
                return;
            }
            PersistChapterForNextPlay((Chapter)next);
            ctrl.BeginNewMainGameRunForPlaytest();
        }

        static void ApplyOpening(MainGameController ctrl)
        {
            ShowTourNote(
                "HORIZONTAL SLICE — 1/6 · SURVIVAL CONTRACT (OPENING)\n\n" +
                "Full game: corporate pressure, Survey-as-puzzle, typed resources, build weeks, End Week. " +
                "Find ice → aquifer → atmosphere → Deep-Core → habitats → second ice → storm → contract held.\n\n" +
                "Play this beat for real, or press F10 for the next chapter snapshot.");
        }

        static void ApplyMidPrologue(MainGameController ctrl)
        {
            var c = ctrl.Colony;
            RevealNearbyIce(c);
            PlacePrologueCore(ctrl, habitats: 1, includeMine: true);
            c.DebugSetProgress(3, 14);
            c.DebugSetShuttleLandWeek(c.Week + 2);
            c.AddStock(MainGameResourceId.Minerals, 60);
            c.DebugSetCrew(72, 75);
            c.DebugSetOxygen(120);
            ctrl.RefreshHandUnlocks();
            ShowTourNote(
                "HORIZONTAL SLICE — 2/6 · MID-CONTRACT\n\n" +
                "You have air and a materials mine; the corporation wants habitat beds before the shuttle crew and the second ice field. " +
                "Faith, satisfaction, and Materials still matter.\n\n" +
                "Full game: same loop at more sectors, plus Earth Dependence and (later) independence pressure.");
        }

        static void ApplyContractWon(MainGameController ctrl)
        {
            var c = ctrl.Colony;
            PlacePrologueCore(ctrl, habitats: 3, includeMine: true);
            c.DebugSetProgress(MainGameData.MainGameSteps, 22);
            c.DebugLandShuttle();
            c.DebugSetCrew(85, 82);
            c.DebugSetOxygen(200);
            c.DebugForceStorm(false);
            c.DebugScheduleStorm(c.Week - 5);
            ctrl.RefreshHandUnlocks();
            ctrl.TryCelebrateMainGameVictory();
            ShowTourNote(
                "HORIZONTAL SLICE — 3/6 · PROLOGUE COMPLETE\n\n" +
                "Contract held: ice, air, beds, second drill, storm survived. " +
                "Choose Keep Playing to enter the planet-scale chapter (or press F10 to jump there).");
        }

        static void ApplyTerraformStart(MainGameController ctrl)
        {
            var c = ctrl.Colony;
            PlacePrologueCore(ctrl, habitats: 2, includeMine: true);
            c.DebugSetProgress(MainGameData.MainGameSteps, 18);
            c.DebugLandShuttle();
            c.DebugBeginTerraformChapter();
            c.AddStock(MainGameResourceId.Minerals, 80);
            GameDevTV.RTS.UI.MainGamePlanetMapUI.Open();
            ShowTourNote(
                "HORIZONTAL SLICE — 4/6 · PLANET TERRAFORM (START)\n\n" +
                "Planet map: found camps on poles, highlands, equator. " +
                "Projects (GHG factories, mirrors, biology) move shared meters; each goal skips 12 years.\n\n" +
                "Full game: ~25 goals and ~100+ shifts without cheats — this is the long arc after the contract.");
        }

        static void ApplyTerraformMid(MainGameController ctrl)
        {
            var c = ctrl.Colony;
            PlacePrologueCore(ctrl, habitats: 2, includeMine: true);
            c.DebugSetProgress(MainGameData.MainGameSteps, 40);
            c.DebugLandShuttle();
            c.DebugBeginTerraformChapter();
            c.DebugSetClimate(0.35f, 4f, 18f);
            c.DebugSetPlanetLife(35f, 4f);
            c.DebugSetTerraformMilestone(MainGameWorksData.GoalIndex("plants15"));
            c.DebugMarkOutdoorPlants();
            for (int i = 0; i < c.PlanetSectors.Count; i++)
            {
                var s = c.PlanetSectors[i];
                if (s.IsHome) continue;
                if (MainGamePlanetData.Sectors[i].Specialty == MainGameSectorSpecialty.PolarIce)
                    s.Founded = true;
            }
            c.AddStock(MainGameResourceId.Minerals, 120);
            ShowTourNote(
                "HORIZONTAL SLICE — 5/6 · PLANET TERRAFORM (MID)\n\n" +
                "Thawed air, standing water, early biosphere. Sky and camps shift; low basins can flood. " +
                "Trade routes move ice, materials, and food between sectors.\n\n" +
                "Press F10 for the end-state tease (living planet win).");
        }

        static void ApplyLivingPlanet(MainGameController ctrl)
        {
            var c = ctrl.Colony;
            PlacePrologueCore(ctrl, habitats: 4, includeMine: true);
            c.DebugSetProgress(MainGameData.MainGameSteps, 55);
            c.DebugLandShuttle();
            c.DebugForceLivingPlanetWinState();
            ctrl.RefreshHandUnlocks();
            ctrl.TryCelebrateLivingPlanet();
            ShowTourNote(
                "HORIZONTAL SLICE — 6/6 · LIVING PLANET\n\n" +
                "Win line: ~1 atm, breathable O₂, shirtsleeve heat, seas, global plant cover, population goal. " +
                "A full unassisted run is a long session; independence, thaw migration, and megastructures are still ahead on the roadmap.");
        }

        static void RevealNearbyIce(MainGameColony c)
        {
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                var t = c.Board.At(i);
                if (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier)
                {
                    t.Revealed = true;
                    t.Lit = true;
                    if (t.DepositLeft <= 0) t.DepositLeft = 80;
                    if (c.Board.FirstIceTiles.Count == 0)
                        c.Board.FirstIceTiles.Add(i);
                }
            }
        }

        static void PlacePrologueCore(MainGameController ctrl, int habitats, bool includeMine)
        {
            var c = ctrl.Colony;
            int home = HomeTile(c);
            var used = new HashSet<int> { home };
            int ice = NearestIce(c, home);
            int aquifer = TakeEmpty(c, home, used, NearestTo(c, ice, home), MainGameBuildingId.Aquifer, requireIceInRange: true);
            int oxygen = TakeEmpty(c, home, used, home, MainGameBuildingId.Oxygen, requireIceInRange: false);
            int power = TakeEmpty(c, home, used, oxygen, MainGameBuildingId.Solar, requireIceInRange: false);

            c.DebugPlaceComplete(aquifer, MainGameBuildingId.Aquifer);
            c.DebugPlaceComplete(oxygen, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(power, MainGameBuildingId.Solar);
            for (int i = 0; i < habitats; i++)
            {
                int tile = TakeEmpty(c, home, used, home, MainGameBuildingId.Habitat, requireIceInRange: false);
                if (tile >= 0) c.DebugPlaceComplete(tile, MainGameBuildingId.Habitat);
            }
            if (includeMine)
            {
                int mine = TakeEmpty(c, home, used, home, MainGameBuildingId.RegolithProcessor, requireIceInRange: false);
                if (mine >= 0) c.DebugPlaceComplete(mine, MainGameBuildingId.RegolithProcessor);
            }

            foreach (var id in new[]
                     {
                         MainGameBuildingId.Aquifer, MainGameBuildingId.Oxygen, MainGameBuildingId.Solar,
                         MainGameBuildingId.Habitat, MainGameBuildingId.RegolithProcessor,
                         MainGameBuildingId.WindTurbine, MainGameBuildingId.Greenhouse
                     })
                c.Unlocked.Add(id);

            MainGameBuildingRegistry.Invalidate();
            MainGameRevealGhosts.BootstrapFromColonyIfNeeded();
        }

        static int HomeTile(MainGameColony c)
        {
            for (int i = 0; i < c.Board.Tiles.Count; i++)
                if (c.Board.At(i).Building == MainGameBuildingId.CommandPost)
                    return i;
            return 0;
        }

        static int NearestIce(MainGameColony c, int from)
        {
            int best = -1, bestD = int.MaxValue;
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                var t = c.Board.At(i);
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                int d = c.Dist(from, i);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best >= 0 ? best : from;
        }

        static int NearestTo(MainGameColony c, int target, int from)
        {
            if (target < 0) return from;
            int best = -1, bestD = int.MaxValue;
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                if (c.Board.At(i).Building != MainGameBuildingId.None) continue;
                int d = c.Dist(i, target);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best >= 0 ? best : from;
        }

        static int TakeEmpty(MainGameColony c, int home, HashSet<int> used, int preferred, MainGameBuildingId id, bool requireIceInRange)
        {
            if (preferred >= 0 && preferred < c.Board.Tiles.Count && !used.Contains(preferred)
                && c.Board.At(preferred).Building == MainGameBuildingId.None
                && TileOkFor(c, preferred, id, requireIceInRange))
            {
                used.Add(preferred);
                return preferred;
            }
            int best = -1, bestD = int.MaxValue;
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                if (used.Contains(i) || c.Board.At(i).Building != MainGameBuildingId.None) continue;
                if (!TileOkFor(c, i, id, requireIceInRange)) continue;
                int d = c.Dist(home, i);
                if (d < bestD) { bestD = d; best = i; }
            }
            if (best >= 0) used.Add(best);
            return best;
        }

        static bool TileOkFor(MainGameColony c, int tile, MainGameBuildingId id, bool requireIceInRange)
        {
            if (id != MainGameBuildingId.Aquifer || !requireIceInRange) return true;
            for (int j = 0; j < c.Board.Tiles.Count; j++)
            {
                var t = c.Board.At(j);
                if (t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (c.Dist(tile, j) <= MainGameData.HarvestRange) return true;
            }
            return false;
        }

        static void ShowTourNote(string body)
        {
            var hud = MainGameHUD.Instance;
            if (hud == null) return;
            hud.ShowNote(new List<string> { body });
        }

        public static string TourHelpLine() =>
            TourActive ? "Horizontal slice tour: F10 = next chapter snapshot (Editor)." : "";
    }
}