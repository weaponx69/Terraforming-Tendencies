
using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Slice 2 of the approved Camp Specialization, Remote Warming Rigs &amp; Realistic Warming Deadline plan
    /// (2026-12-21, Brian t1494u; Brian t1531u "it still feels busy, can we make it more simple?").
    ///
    /// 1. Strict one-mission specialization: each camp's build bar only shows the buildings its mission uses, plus the
    ///    shared survival / power / crew buildings. Greenhouse-Gas Factories are Landing Basin's warming job only.
    ///    Cards that are not researched yet stay hidden exactly as before (Unlocked is never changed here).
    ///    Buildings already standing at an outpost keep working and keep saving/loading as before.
    /// 2. Remote Warming Rigs: Landing Basin deploys one rig at each founded outpost from that camp's tab in Plan (G).
    ///    The rig costs Landing Basin Materials, builds over continuous game hours, and once online adds warming only
    ///    while the host camp supports it (founded, crewed, not stalled or flooded, has power).
    ///    Saved per sector (remoteRig / remoteRigHoursLeft); older saves load with 0 = no rig.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public const int RemoteRigCost = MainGameData.GhgFactoryMineralCost;
        public const float RemoteRigHeatEach = MainGameWorksData.GreenhouseFactoryHeat;
        /// <summary>Construction length in continuous game hours (2 days).</summary>
        public static float RemoteRigBuildHours => MainGameRealisticPlanetData.Enabled ? (float)(MainGameRealisticPlanetData.BuildRemoteRig * MainGameWorksData.HoursPerYear) : 48f;
        public const string GhgOutpostReason =
            "Greenhouse-Gas Factories are Landing Basin's job. Landing Basin deploys Remote Warming Rigs to outposts from Plan (G).";

        /// <summary>Sector indices: 0 Landing Basin, 1 North Polar Cap, 2 Tharsis Highlands, 3 Equatorial Belt, 4 Hellas Lowland, 5 South Polar Cap.</summary>
        public static bool CampMissionUsesBuilding(int camp, MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.GhgFactory => camp == 0,
            MainGameBuildingId.RegolithProcessor => camp == 0 || camp == 4 || camp == 2, // regolith for Materials / nanorod feed
            MainGameBuildingId.Co2Collector => camp == 0 || camp == 1 || camp == 5,     // CO2 logistics
            MainGameBuildingId.SabatierPlant => camp == 0 || camp == 1 || camp == 5,   // CO2 + ice fuel
            MainGameBuildingId.Greenhouse => true,                                     // HGW-423: buildable at every camp (including polar)
            _ => true // survival, power, crew, science, storage: every camp
        };

        /// <summary>Hand filter for the camp in view. Never unlocks anything; only hides off-mission cards.</summary>
        public bool CampShowsBuildingCard(MainGameBuildingId id) => CampMissionUsesBuilding(ActiveCampIndex, id);

        public static string CampMissionShort(int camp) => camp switch
        {
            0 => "Command, Independence & Warming",
            1 => "Ice Logistics & Ocean Melt",
            2 => "L1 Magnetic Shield & Thick Air",
            3 => "Food Hub, Soil Cleanup & Breathable O2",
            4 => "Regolith Machine & First Sea",
            _ => "Polar CO2 Release & Orbital Mirrors"
        };

        // ── Remote Warming Rigs ──────────────────────────────────────────────

        MainGamePlanetSector SectorOrNull(int i) => i >= 0 && i < planetSectors.Count ? planetSectors[i] : null;

        public int RemoteRigState(int camp)
        {
            var s = SectorOrNull(camp);
            return s == null || camp == 0 ? 0 : s.RemoteRig;
        }

        public float RemoteRigHoursLeft(int camp)
        {
            var s = SectorOrNull(camp);
            return s == null ? 0f : s.RemoteRigHoursLeft;
        }

        /// <summary>Power at a camp: the live grid for the camp in view, otherwise a finished power source in its stored map.</summary>
        bool CampHasPower(int camp)
        {
            var s = SectorOrNull(camp);
            if (s == null || !s.Founded) return false;
            if (camp == ActiveCampIndex) return EnergyGeneration() > 0;
            var snap = ParseCamp(s);
            if (snap?.colony?.tiles == null) return false;
            foreach (var t in snap.colony.tiles)
            {
                if (t == null || t.broken || t.building == 0) continue;
                var id = (MainGameBuildingId)t.building;
                if (id == MainGameBuildingId.Solar || id == MainGameBuildingId.WindTurbine || IsNuclearId(t.building)) return true;
            }
            return false;
        }

        int RemoteRigHostCrew(int camp)
        {
            var s = SectorOrNull(camp);
            if (s == null) return 0;
            return camp == ActiveCampIndex ? Colonists : (s.Crew != null ? s.Crew.Count : 0);
        }

        /// <summary>An online rig warms only while its host camp supports it.</summary>
        public bool RemoteRigSupported(int camp)
        {
            var s = SectorOrNull(camp);
            if (s == null || camp == 0 || s.RemoteRig != 2 || !s.Founded) return false;
            if (s.Stalled || s.FloodShifts > 0 || RemoteRigHostCrew(camp) <= 0) return false;
            return CampHasPower(camp);
        }

        public int SupportedRemoteRigCount
        {
            get
            {
                int n = 0;
                for (int i = 1; i < planetSectors.Count; i++) if (RemoteRigSupported(i)) n++;
                return n;
            }
        }

        public int SupportedRemoteRigCampCount => SupportedRemoteRigCount;

        public int OnlineRemoteRigCount
        {
            get
            {
                int n = 0;
                for (int i = 1; i < planetSectors.Count; i++) if (planetSectors[i].RemoteRig == 2) n++;
                return n;
            }
        }

        public float RemoteRigHeat => RemoteRigHeatEach * SupportedRemoteRigCount;

        /// <summary>Landing Basin Materials: live stock when Landing Basin is in view, otherwise its stored map's stock.</summary>
        public int LandingBasinMaterials
        {
            get
            {
                if (ActiveCampIndex == 0) return GetStock(MainGameResourceId.Minerals);
                var snap = ParseCamp(SectorOrNull(0));
                var pair = snap?.colony?.stocks?.Find(x => x.key == (int)MainGameResourceId.Minerals);
                return pair != null ? pair.value : 0;
            }
        }

        bool SpendLandingBasinMaterials(int amount)
        {
            if (LandingBasinMaterials < amount) return false;
            if (ActiveCampIndex == 0) return TrySpendStock(MainGameResourceId.Minerals, amount);
            var home = SectorOrNull(0);
            var snap = ParseCamp(home);
            if (snap?.colony == null) return false;
            snap.colony.stocks ??= new List<MainGameIntPair>();
            var pair = snap.colony.stocks.Find(x => x.key == (int)MainGameResourceId.Minerals);
            if (pair == null) return false;
            pair.value -= amount;
            home.SnapshotJson = JsonUtility.ToJson(snap);
            return true;
        }

        /// <summary>Empty when Landing Basin can deploy a rig at this outpost now.</summary>
        public string WhyCannotDeployRemoteRig(int camp)
        {
            var s = SectorOrNull(camp);
            if (s == null || camp == 0) return "Remote Warming Rigs go to outpost camps.";
            if (!TerraformChapterActive) return "Finish the prologue contract first.";
            string locked = ProjectResearchLockReason(MainGamePlanetProject.GreenhouseFactory);
            if (locked.Length > 0) return locked;
            if (!s.Founded) return "Found " + s.Def.Name + " first.";
            if (s.RemoteRig == 1) return "Rig building.";
            if (s.RemoteRig == 2) return "Rig online.";
            int have = LandingBasinMaterials;
            if (have < RemoteRigCost) return "Needs " + RemoteRigCost + " Materials at Landing Basin (has " + have + ").";
            return "";
        }

        public bool TryDeployRemoteRig(int camp, out string note)
        {
            string why = WhyCannotDeployRemoteRig(camp);
            if (why.Length > 0) { note = why; return false; }
            if (!SpendLandingBasinMaterials(RemoteRigCost)) { note = "Not enough Materials at Landing Basin."; return false; }
            var s = planetSectors[camp];
            s.RemoteRig = 1;
            s.RemoteRigHoursLeft = RemoteRigBuildHours;
            note = "Landing Basin is deploying a Remote Warming Rig at " + s.Def.Name + " (" + RemoteRigCost + " Materials).";
            return true;
        }

        /// <summary>Called once per continuous game hour.</summary>
        public void TickRemoteWarmingRigs()
        {
            if (MainGameRealisticPlanetData.Enabled) return; // advanced with the realistic planet
            for (int i = 1; i < planetSectors.Count; i++)
            {
                var s = planetSectors[i];
                if (s.RemoteRig != 1) continue;
                s.RemoteRigHoursLeft = Math.Max(0f, s.RemoteRigHoursLeft - 1f);
                if (s.RemoteRigHoursLeft <= 0f)
                {
                    s.RemoteRig = 2;
                    LastPlanetNote = "Remote Warming Rig online at " + s.Def.Name + ".";
                }
            }
        }

        /// <summary>One short status line for the Plan (G) panel.</summary>
        public string RemoteRigStatusText(int camp)
        {
            var s = SectorOrNull(camp);
            if (MainGameRealisticPlanetData.Enabled)
            {
                if (s == null || camp == 0)
                    return "Remote Warming Rigs at outposts: " + OnlineRemoteRigCount + " online, " + SupportedRemoteRigCount + " supported (" + SupportedRemoteRigCount + " Mt C3F8/yr). Deploy from each outpost's tab.";
                if (s.RemoteRig == 1) return "Remote Warming Rig: building, " + MainGameWorksData.FormatYears(s.RemoteRigHoursLeft / MainGameWorksData.HoursPerYear) + " left.";
                if (s.RemoteRig == 2) return RemoteRigSupported(camp)
                    ? "Remote Warming Rig: online, supported (1 Mt C3F8/yr)."
                    : "Remote Warming Rig: online, paused — " + s.Def.Name + " must be crewed, running and powered.";
                string block = WhyCannotDeployRemoteRig(camp);
                return block.Length == 0 ? "Remote Warming Rig from Landing Basin: " + RemoteRigCost + " Materials, 5 yrs, 1 Mt C3F8/yr when supported."
                    : "Remote Warming Rig from Landing Basin: " + block;
            }
            if (s == null || camp == 0)
            {
                int online = OnlineRemoteRigCount, sup = SupportedRemoteRigCount;
                return "Remote Warming Rigs at outposts: " + online + " online, " + sup + " supported (+"
                    + (sup * RemoteRigHeatEach).ToString("0") + "°C). Deploy from each outpost's tab.";
            }
            if (s.RemoteRig == 1)
                return "Remote Warming Rig: building, " + Math.Ceiling(s.RemoteRigHoursLeft) + " h left.";
            if (s.RemoteRig == 2)
                return RemoteRigSupported(camp)
                    ? "Remote Warming Rig: online, supported (+" + RemoteRigHeatEach.ToString("0") + "°C)."
                    : "Remote Warming Rig: online, paused — " + s.Def.Name + " must be crewed, running and powered.";
            string why = WhyCannotDeployRemoteRig(camp);
            return why.Length == 0
                ? "Remote Warming Rig from Landing Basin: " + RemoteRigCost + " Materials, 2 days, +" + RemoteRigHeatEach.ToString("0") + "°C when supported."
                : "Remote Warming Rig from Landing Basin: " + why;
        }
    }
}

