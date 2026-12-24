namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HUD Slice 1 — Progressive panel disclosure (approved guided story-node plan, 2026-12-22).
    /// Read-only: derives which technical panels are shown from existing saved progression
    /// (MainGameStep, TerraformChapterActive, finished Science Lab, founded camps), so mid/late-game
    /// saves open everything they have reached. Never changes unlocks, research locks or saves.
    /// </summary>
    public sealed partial class MainGameColony
    {
        bool PastPrologue => TerraformChapterActive || MainGameStep >= MainGameData.MainGameSteps;

        /// <summary>Power Panel (P): from prologue step 4 (Solar / Windmill cards open there), once a power building runs, or on a power problem.</summary>
        public bool HudPowerPanelShown
        {
            get
            {
                if (MainGameStep >= 4 || PastPrologue) return true;
                if (EnergyGeneration() > MainGameData.CampEnergyGeneration) return true;
                var f = BuildPowerForecast();
                return f.Show;
            }
        }

        /// <summary>Research tree: once a Science Lab is finished (the Research card seats then), a project is running, or any research is done.</summary>
        public bool HudResearchShown
        {
            get
            {
                if (ScienceLabCount > 0 || PastPrologue) return true;
                if (Research == null) return false;
                if (Research.Active != MainGameResearchId.None) return true;
                foreach (var n in MainGameTechTree.Nodes)
                    if (Research.IsUnlocked(n.Id)) return true;
                return false;
            }
        }

        /// <summary>ColonyStats Details drawer: after the first Upgrade juncture (prologue step 2, first Ice Aquifer online).</summary>
        public bool HudStatsDetailShown => MainGameStep >= 2 || PastPrologue;

        /// <summary>Planet Map PLANETARY PROJECTS list: after the prologue contract (terraform chapter).</summary>
        public bool HudPlanetProjectsShown => PastPrologue;

        /// <summary>Plan (G) camp tab / Remote Rig strip: Landing Basin always; an outpost once it is founded or holds a rig.</summary>
        public bool HudPlanCampReached(int sector)
        {
            if (sector <= 0 || sector == ActiveCampIndex) return true;
            if (sector >= planetSectors.Count) return false;
            var s = planetSectors[sector];
            return s.Founded || s.RemoteRig != 0;
        }

        /// <summary>Camp AUTO toggle: once at least 2 camps are founded.</summary>
        public bool HudCampAutoShown => FoundedCampCount >= 2;
    }
}
