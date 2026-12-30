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
                Next("rD", s.diatoms, DiatomLadder);
                Next("rL", s.lichen, LichenLadder);
                int domes = c.Built(MainGamePlanetProject.OxygenDome);
                if (domes > p.DomesFilled) into.Add(new MainGameLongStepThreshold { Key = "rDome", Value = s.domeFill, Target = p.DomesFilled + 1 });
                // CO2 falls, so it is tracked negated.
                if (s.co2 >= MainGameRealisticPlanetData.WinCo2Max)
                    into.Add(new MainGameLongStepThreshold { Key = "rCO2", Value = -s.co2, Target = -MainGameRealisticPlanetData.WinCo2Max });
            }

            static readonly double[] TempLadder = { -33, -31, -25, -20, -15, -10, -5 };
            static readonly double[] PressureLadder = { MainGameRealisticPlanetData.AgeTwoPressure, MainGameRealisticPlanetData.ArmstrongPa, MainGameRealisticPlanetData.RadiationSafePa };
            static readonly double[] O2Ladder = { 800, 1000, 2000, 3000, 5000, 6000, 8000, 10000 };
            static readonly double[] WaterLadder = { 0.001, 0.1, 1, 2, 3, 5 };
            static readonly double[] PlantLadder = { 0.01, 5, 15, 30, 50, 70 };
            static readonly double[] SoilLadder = { 0.01, 70 };
            static readonly double[] MicrobeLadder = { 5, 10, 20 };
            static readonly double[] DiatomLadder = { 10 };
            static readonly double[] LichenLadder = { 10 };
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
                AerosolExpansions = Built(MainGamePlanetProject.AerosolExpansion),
                DiatomsSeeded = DiatomsSeeded,
                Domes = Built(MainGamePlanetProject.OxygenDome),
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
            if (saved != null && saved.version >= 1)
            {
                bool upgrade = saved.version < MainGameRealisticPlanetData.SaveVersion;
                bool replan = saved.agePlan < MainGameRealisticPlanetData.AgePlan;
                realisticPlanet = new MainGameRealisticPlanet(saved);
                if ((upgrade || replan) && MainGameRealisticPlanetData.Enabled)
                {
                    // A save from an earlier model or Age plan: keep its planet, restart the Age clock on the new deadlines.
                    realisticPlanet.S.agePlan = MainGameRealisticPlanetData.AgePlan;
                    if (upgrade) CreditMigratedDiatoms();
                    MigrateToAerosolPath();
                    if (cardFlow != null) cardFlow.ageEventEra = 0;
                    MirrorRealisticPlanet();
                    RemapRealisticLadder(snap.terraformGoalKey);
                    StartRealisticAgeClock();
                }
            }
            else
            {
                realisticPlanet = MigrateRealisticPlanet(snap);
                if (MainGameRealisticPlanetData.Enabled)
                {
                    CreditMigratedDiatoms();
                    MigrateToAerosolPath();
                    // An older save starts the new ladder and Age clock from where it stands.
                    MirrorRealisticPlanet();
                    if (TerraformChapterActive && !LivingPlanetWon)
                    {
                        int k = 0;
                        while (k < MainGameWorksData.Goals.Length - 1 && GoalMet(k)) k++;
                        TerraformMilestone = k;
                    }
                    StartRealisticAgeClock();
                    if (cardFlow != null) cardFlow.ageEventEra = 0;
                    for (int i = 1; i < planetSectors.Count; i++)
                        if (planetSectors[i].RemoteRig == 1) planetSectors[i].RemoteRigHoursLeft = RemoteRigBuildHours;
                }
            }
            if (MainGameRealisticPlanetData.Enabled) MirrorRealisticPlanet();
        }

        void CreditMigratedDiatoms()
        {
            if (!PlantsSeeded) return;
            projectsBuilt[(int)MainGamePlanetProject.SeedDiatoms] = Math.Max(1, projectsBuilt[(int)MainGamePlanetProject.SeedDiatoms]);
            realisticPlanet.S.diatoms = Math.Max(realisticPlanet.S.diatoms, MainGameRealisticPlanetData.PlantMinDiatoms);
            if (MicrobesSeeded) realisticPlanet.S.microbes = Math.Max(realisticPlanet.S.microbes, MainGameRealisticPlanetData.DiatomMinMicrobes);
        }

        /// <summary>HGW-409 stage 11: the Solar-sail fleet and a second Nanorod loft become aerosol expansions.</summary>
        void MigrateToAerosolPath()
        {
            int sail = (int)MainGamePlanetProject.SolarSailFleet, nano = (int)MainGamePlanetProject.NanorodLoft, aer = (int)MainGamePlanetProject.AerosolExpansion;
            int extra = projectsBuilt[sail] > 0 ? 2 : 0;
            projectsBuilt[sail] = 0;
            if (projectsBuilt[nano] > 1) { extra += projectsBuilt[nano] - 1; projectsBuilt[nano] = 1; }
            for (int j = worksJobs.Count - 1; j >= 0; j--)
            {
                var job = worksJobs[j];
                if (job.Project == MainGamePlanetProject.SolarSailFleet) { extra += 2; worksJobs.RemoveAt(j); }
                else if (job.Project == MainGamePlanetProject.NanorodLoft && projectsBuilt[nano] > 0) { extra++; worksJobs.RemoveAt(j); }
            }
            if (extra > 0)
            {
                projectsBuilt[nano] = Math.Max(1, projectsBuilt[nano]);
                worksJobs.RemoveAll(j => j.Project == MainGamePlanetProject.NanorodLoft);
                projectsBuilt[aer] = Math.Min(MainGameRealisticPlanetData.AerosolExpansionMax, projectsBuilt[aer] + extra);
            }
            var s = realisticPlanet.S;
            s.sailK = 0;
            s.nanorodLoad = Math.Max(s.nanorodLoad, Math.Min(MainGameRealisticPlanet.AerosolCapacity(RealisticPlanetInputs()),
                MainGameRealisticPlanetData.NanorodLoadFor(realisticPlanet.Ceiling - MainGameRealisticPlanetData.BaseTemperature)));
            s.temperature = Math.Min(s.temperature, realisticPlanet.Ceiling);
            if (PlantsSeeded)
            {
                projectsBuilt[(int)MainGamePlanetProject.SeedLichen] = Math.Max(1, projectsBuilt[(int)MainGamePlanetProject.SeedLichen]);
                s.lichen = Math.Max(s.lichen, MainGameRealisticPlanetData.PlantMinLichen);
            }
        }

        void RemapRealisticLadder(string oldKey)
        {
            if (!TerraformChapterActive || LivingPlanetWon) return;
            int k = 0;
            int mining = MainGameWorksData.GoalIndex("mining");
            int polar = MainGameWorksData.GoalIndex("polar");
            bool pastMining = !string.IsNullOrEmpty(oldKey) && oldKey != "thaw" && oldKey != "warming" && oldKey != "polar" && oldKey != "mining";
            bool pastPolar = !string.IsNullOrEmpty(oldKey) && oldKey != "thaw" && oldKey != "warming" && oldKey != "polar" && oldKey != "mining";
            while (k < MainGameWorksData.Goals.Length - 1 && (GoalMet(k) || (k == mining && pastMining) || (k == polar && pastPolar))) k++;
            TerraformMilestone = k;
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
