using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>HGW-409 stage 4: connects the realistic planet model to the colony. Inactive while MainGameRealisticPlanetData.Enabled is off.</summary>
    public sealed partial class MainGameColony
    {
        MainGameRealisticPlanet realisticPlanet = new();
        public MainGameRealisticPlanet RealisticPlanet => realisticPlanet;

        sealed class RealisticPlanetLongStep : IMainGameLongStepPlanet
        {
            readonly MainGameColony c;
            readonly CurrentPlanetLongStep colonySide;
            public RealisticPlanetLongStep(MainGameColony colony) { c = colony; colonySide = new CurrentPlanetLongStep(colony); }

            public void Advance(double years, List<string> log) => c.AdvanceRealisticPlanet(years, log, null, !c.RealtimeClock);

            public void CollectThresholds(List<MainGameLongStepThreshold> into)
            {
                colonySide.CollectThresholds(into);
                var p = c.realisticPlanet;
                var s = p.S;
                void Next(string key, double v, double[] ladder)
                {
                    foreach (double t in ladder)
                        if (v < t) { into.Add(new MainGameLongStepThreshold { Key = key, Value = v, Target = t }); return; }
                }
                Next("rT", s.temperature, TempLadder);
                Next("rP", p.Pressure, PressureLadder);
                Next("rO", s.o2, O2Ladder);
                Next("rW", p.WaterCover, WaterLadder);
                Next("rC", s.plants, PlantLadder);
                Next("rS", s.soil, SoilLadder);
                Next("rM", s.microbes, MicrobeLadder);
                // CO2 falls, so it is tracked negated.
                if (s.co2 >= MainGameRealisticPlanetData.WinCo2Max)
                    into.Add(new MainGameLongStepThreshold { Key = "rCO2", Value = -s.co2, Target = -MainGameRealisticPlanetData.WinCo2Max });
            }

            static readonly double[] TempLadder = { -59, -55, -50, -25, 0, 5, 10, 15 };
            static readonly double[] PressureLadder = { MainGameRealisticPlanetData.AgeTwoPressure, MainGameRealisticPlanetData.ArmstrongPa, MainGameRealisticPlanetData.RadiationSafePa };
            static readonly double[] O2Ladder = { 100, 1000, 2000, 5000, 10000, 13000 };
            static readonly double[] WaterLadder = { 0.001, 1, 2, 3, 5, 8 };
            static readonly double[] PlantLadder = { 0.01, 15, 30, 50, 70 };
            static readonly double[] SoilLadder = { 0.01, 70 };
            static readonly double[] MicrobeLadder = { 20 };
        }

        MainGameRealisticPlanetInputs RealisticPlanetInputs()
        {
            int mirrors = Built(MainGamePlanetProject.OrbitalMirror);
            return new MainGameRealisticPlanetInputs
            {
                GhgFactories = RealisticGhgOnline + SupportedRemoteRigCount,
                NanorodLofts = Built(MainGamePlanetProject.NanorodLoft),
                Mirrors = mirrors,
                MirrorsOnIce = realisticPlanet.S.polarLeft <= 0 ? mirrors : 0,
                PolarStations = Built(MainGamePlanetProject.PolarRelease),
                BakeKilns = Built(MainGamePlanetProject.BakeSoilCo2),
                CometPrograms = Built(MainGamePlanetProject.CometImport),
                OxygenWorks = Built(MainGamePlanetProject.OxygenWorks),
                MeltGw = Built(MainGamePlanetProject.PermafrostDistribution),
                SoilWorks = Built(MainGamePlanetProject.SoilTreatment),
                MicrobesSeeded = MicrobesSeeded,
                LichenSeeded = LichenSeeded,
                PlantsSeeded = PlantsSeeded,
                Shield = MagneticShieldOnline,
            };
        }

        void AdvanceRealisticPlanet(double years, List<string> log, List<string> parts, bool isTimeSkip)
        {
            if (years <= 0) return;
            AdvanceRealisticConstruction(years, log);
            realisticPlanet.S.oxygenWorks = Built(MainGamePlanetProject.OxygenWorks);
            realisticPlanet.Advance(years, RealisticPlanetInputs());
            MirrorRealisticPlanet();
            if (TerraformChapterActive && isTimeSkip)
            {
                int miningCamps = FoundedMiningCamps(true);
                if (miningCamps > 0)
                {
                    float mined = (float)(MainGameWorksData.MiningMaterialsPerCampPerYear * miningCamps * years);
                    PlanetMaterialsMined += mined;
                    int whole = (int)Math.Floor(mined);
                    if (whole > 0) AddStock(MainGameResourceId.Minerals, whole);
                }
            }
            CheckAtmosphereSuitMilestones(log, parts);
            CheckFlood(log, parts);
        }

        /// <summary>Copies the model onto the older float meters the views read. Oxygen is shown in kPa.</summary>
        void MirrorRealisticPlanet()
        {
            var p = realisticPlanet;
            PlanetAtmosphere = (float)p.PressureAtm;
            PlanetTemperature = (float)p.S.temperature;
            PlanetWater = (float)p.WaterCover;
            PlanetOxygen = (float)(p.S.o2 / 1000.0);
            PlantCover = (float)p.S.plants;
            SoilCleaned = (float)p.S.soil;
            PolarCo2Left = (float)(p.S.polarLeft / MainGameRealisticPlanetData.PolarCo2 * MainGameWorksData.PolarCo2Reservoir);
            FrozenWaterReserve = 0f;
        }

        void ResetRealisticPlanet()
        {
            realisticPlanet = new MainGameRealisticPlanet();
            longStepPlanet = null;
        }

        void CaptureRealisticPlanet(MainGameColonySnapshot snap)
        {
            // While the model is off, leave it unsaved so a later switch-on migrates from the live meters.
            snap.realisticPlanet = MainGameRealisticPlanetData.Enabled ? realisticPlanet.Capture() : new MainGameRealisticPlanetSave();
        }

        void RestoreRealisticPlanet(MainGameColonySnapshot snap)
        {
            if (snap == null) { ResetRealisticPlanet(); return; }
            var saved = snap.realisticPlanet;
            if (saved != null && saved.version >= MainGameRealisticPlanetData.SaveVersion)
                realisticPlanet = new MainGameRealisticPlanet(saved);
            else
            {
                realisticPlanet = MigrateRealisticPlanet(snap);
                if (MainGameRealisticPlanetData.Enabled)
                {
                    // An older save starts the new ladder and Age clock from where it stands.
                    MirrorRealisticPlanet();
                    if (TerraformChapterActive && !LivingPlanetWon)
                    {
                        int k = 0;
                        while (k < MainGameWorksData.Goals.Length - 1 && GoalMet(k)) k++;
                        TerraformMilestone = k;
                    }
                    StartRealisticAgeClock();
                    for (int i = 1; i < planetSectors.Count; i++)
                        if (planetSectors[i].RemoteRig == 1) planetSectors[i].RemoteRigHoursLeft = RemoteRigBuildHours;
                }
            }
            if (MainGameRealisticPlanetData.Enabled) MirrorRealisticPlanet();
        }

        public static MainGameRealisticPlanet MigrateRealisticPlanet(MainGameColonySnapshot snap)
        {
            if (snap.planetAtmosphere <= 0f) return new MainGameRealisticPlanet();
            int B(MainGamePlanetProject p) => snap.worksSaved && snap.projectsBuilt != null && (int)p < snap.projectsBuilt.Count ? snap.projectsBuilt[(int)p] : 0;
            return MainGameRealisticPlanet.Migrate(snap.planetAtmosphere, snap.planetTemperature, snap.planetWater,
                snap.planetSaved ? snap.planetOxygen : MainGamePlanetData.OxygenStartPercent,
                snap.worksSaved ? snap.plantCover : 0, snap.worksSaved ? snap.soilCleaned : 0,
                B(MainGamePlanetProject.NanorodLoft), B(MainGamePlanetProject.OrbitalMirror),
                B(MainGamePlanetProject.SeedMicrobes) > 0, B(MainGamePlanetProject.SeedLichen) > 0);
        }
    }
}
