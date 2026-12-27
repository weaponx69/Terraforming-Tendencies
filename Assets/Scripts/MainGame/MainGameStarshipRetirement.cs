using System;
using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Utilities;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-360 (Brian 2026-12-26: "At the end of the game, we should be in new buildings. Starship should be gone in 50 years.
    /// The player should not be able to play the whole game from the whole camp.").
    /// 50 years after landing the original Starship hull is decommissioned and recycled: its hull, crew lift, landing pad,
    /// hull collider and regolith burial mound are hidden and a permanent Colony Command Center (styled for the current Age)
    /// takes over the Command Post role on the same pad. Starter-era camp buildings are modernized to the current Age's
    /// architecture (Age II industrial hulls, Age III pressurized domes, Age IV/V glass arcologies) so the late game is
    /// played from new buildings. Visual only: building roles, output, research locks and timelines are unchanged.
    /// Derived from the saved Year and Age, so existing saves already past 50 years load retired/modernized.
    /// </summary>
    public sealed class MainGameStarshipRetirement : MonoBehaviour
    {
        public const float RetireAfterYears = 50f;
        public const string HqName = "Colony Command Center";
        public const string ShellName = "Era Modernized Building";
        const float CheckSeconds = 0.5f;

        static MainGameStarshipRetirement instance;
        float nextCheck;
        bool announced;

        readonly Dictionary<Renderer, bool> hiddenRenderers = new();
        readonly Dictionary<Collider, bool> hiddenColliders = new();
        readonly Dictionary<int, GameObject> shells = new();
        readonly Dictionary<int, int> shellEra = new();
        GameObject hq;
        int hqEra = -1;
        Transform hqParent;
        bool retiredNow;

        public static bool StarshipRetired { get; private set; }
        public static bool CampModernized { get; private set; }
        public static int VisualEra { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (TTFastBoot.InBootScene) return;
            if (FindAnyObjectByType<MainGameStarshipRetirement>() != null) return;
            var go = new GameObject("MainGameStarshipRetirement");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameStarshipRetirement>();
        }

        /// <summary>Years since the landing year (2184), from the saved calendar.</summary>
        public static double YearsSinceLanding(MainGameColony colony)
        {
            if (colony == null) return 0.0;
            return Math.Max(0.0, (colony.Year - MainGameWorksData.LandingYear) + colony.YearFraction);
        }

        public static bool ShouldRetireStarship(MainGameColony colony)
            => colony != null && YearsSinceLanding(colony) >= RetireAfterYears;

        /// <summary>Starter camp modernizes at the 50-year mark or once the colony reaches Age II, whichever comes first.</summary>
        public static bool ShouldModernizeCamp(MainGameColony colony)
            => colony != null && (ShouldRetireStarship(colony) || colony.CurrentEra >= MarsEra.IndustrialOutposts);

        /// <summary>Architecture era shown: the current Age, at least Age II once the 50-year modernization applies.</summary>
        public static int ComputeVisualEra(MainGameColony colony)
        {
            int era = colony == null ? 0 : (int)colony.CurrentEra;
            if (ShouldModernizeCamp(colony)) era = Math.Max(era, (int)MarsEra.IndustrialOutposts);
            return Math.Clamp(era, 0, (int)MarsEra.LivingWorld);
        }

        void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckSeconds;
            Refresh();
        }

        void Refresh()
        {
            var ctrl = MainGameController.Instance;
            if (!MainGameController.IsActive || ctrl == null || ctrl.Colony == null)
            {
                if (retiredNow || shells.Count > 0) RestoreAll();
                return;
            }
            var colony = ctrl.Colony;
            bool home = colony.ActiveCampIndex == 0;
            bool retire = home && ShouldRetireStarship(colony);
            bool modern = ShouldModernizeCamp(colony);
            int era = ComputeVisualEra(colony);
            StarshipRetired = retire;
            CampModernized = modern;
            VisualEra = era;

            var cp = ctrl.CommandPostObject;
            if (retire && cp != null)
            {
                HideStarship(cp.transform);
                EnsureHq(cp.transform, era);
                retiredNow = true;
            }
            else if (retiredNow)
            {
                RemoveHq();
                RestoreHidden();
                retiredNow = false;
            }

            if (modern) ModernizeBuildings(ctrl, colony, era, cp);
            else if (shells.Count > 0) RemoveShells();

            if (retire && !announced)
            {
                announced = true;
                Announce(colony);
            }
        }

        void Announce(MainGameColony colony)
        {
            int year = MainGameWorksData.LandingYear + (int)RetireAfterYears;
            string title = "Original Starship decommissioned";
            string body = $"Fifty years after landing, the original Starship hull was decommissioned and recycled for materials. The permanent Colony Command Center now runs the colony from its pad.";
            try { colony.RecordChronicle("Colony", title, body); } catch (Exception) { }
            try
            {
                MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Info, "starship_retired", "Colony Command", "Command Center",
                    $"Year {Math.Max(year, colony.Year)}: the original Starship has been decommissioned and recycled. The Colony Command Center is our headquarters now.");
            }
            catch (Exception) { }
            Debug.Log("[HGW-360] " + title + ": " + body);
        }

        // ── Starship ─────────────────────────────────────────────────────

        static bool IsKeptChild(Transform t, Transform root)
        {
            while (t != null && t != root)
            {
                string n = t.name;
                if (n == HqName || n == ShellName) return true;
                if (n.StartsWith("BuildingInterior3D", StringComparison.Ordinal)) return true;
                if (n.IndexOf("Selection", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (n == MainGameOutpostHubName) return true;
                t = t.parent;
            }
            return false;
        }

        const string MainGameOutpostHubName = "OutpostHubVisual";

        void HideStarship(Transform cp)
        {
            foreach (var r in cp.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                if (IsKeptChild(r.transform, cp)) continue;
                if (r.enabled)
                {
                    if (!hiddenRenderers.ContainsKey(r)) hiddenRenderers[r] = true;
                    r.enabled = false;
                }
            }
            foreach (var c in cp.GetComponentsInChildren<Collider>(true))
            {
                if (c == null) continue;
                if (IsKeptChild(c.transform, cp)) continue;
                // Only the fitted hull capsule and pad colliders stick out where the hull was; keep the root building box.
                if (c.transform == cp) continue;
                string n = c.gameObject.name;
                bool shipPart = n == "Starship Hull Collider" || n == StarshipCommandPostMesh.LandingPadName
                    || n == StarshipCommandPostMesh.CrewLiftCageName || n == MainGameRegolithBurialVisuals.MoundName
                    || n == MainGameRegolithBurialVisuals.TunnelMouthName || c is CapsuleCollider;
                if (!shipPart) continue;
                if (c.enabled)
                {
                    if (!hiddenColliders.ContainsKey(c)) hiddenColliders[c] = true;
                    c.enabled = false;
                }
            }
            // Burial mound / tunnel objects may be re-created by the burial visuals; deactivate ship-shaped ones outright.
            foreach (var t in cp.GetComponentsInChildren<Transform>(true))
            {
                if (t == null || t == cp) continue;
                if (t.name == MainGameRegolithBurialVisuals.MoundName || t.name == MainGameRegolithBurialVisuals.TunnelMouthName)
                {
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true)) if (r != null && r.enabled) r.enabled = false;
                }
            }
        }

        void RestoreHidden()
        {
            foreach (var kv in hiddenRenderers) if (kv.Key != null) kv.Key.enabled = kv.Value;
            hiddenRenderers.Clear();
            foreach (var kv in hiddenColliders) if (kv.Key != null) kv.Key.enabled = kv.Value;
            hiddenColliders.Clear();
        }

        void EnsureHq(Transform cp, int era)
        {
            if (hq != null && hqEra == era && hqParent == cp) return;
            RemoveHq();
            hq = BuildHq(era);
            hqParent = cp;
            hqEra = era;
            hq.transform.SetParent(cp, true);
            Vector3 p = cp.position;
            p.y = ColonyTileGrid.SampleGroundY(p);
            hq.transform.SetPositionAndRotation(p, Quaternion.identity);
            // Cancel the Command Post's 1.42 root scale so the HQ is built in world units.
            Vector3 ls = cp.lossyScale;
            hq.transform.localScale = new Vector3(1f / Mathf.Max(0.01f, ls.x), 1f / Mathf.Max(0.01f, ls.y), 1f / Mathf.Max(0.01f, ls.z));
        }

        void RemoveHq()
        {
            if (hq != null) Destroy(hq);
            hq = null;
            hqParent = null;
            hqEra = -1;
        }

        // ── Starter camp modernization ───────────────────────────────────

        void ModernizeBuildings(MainGameController ctrl, MainGameColony colony, int era, GameObject cp)
        {
            var live = new HashSet<int>();
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null || b.Owner != Owner.Player1) continue;
                if (cp != null && b.gameObject == cp) continue;
                var def = b.ResolvedBuildingSO;
                string nm = def != null ? def.Name ?? "" : b.name;
                if (nm.IndexOf("Command", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (nm.IndexOf("Cable", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var job = b.GetComponent<MainGameConstruction>();
                if (job != null && !job.IsFinished) continue;
                int id = b.GetInstanceID();
                live.Add(id);
                HideOriginal(b.transform);
                if (!shells.TryGetValue(id, out var shell) || shell == null || shellEra[id] != era || shell.transform.parent != b.transform)
                {
                    if (shell != null) Destroy(shell);
                    shell = BuildShell(nm, era, b.transform);
                    shells[id] = shell;
                    shellEra[id] = era;
                }
            }
            var stale = new List<int>();
            foreach (var kv in shells) if (!live.Contains(kv.Key) || kv.Value == null) stale.Add(kv.Key);
            foreach (int k in stale)
            {
                if (shells[k] != null) Destroy(shells[k]);
                shells.Remove(k);
                shellEra.Remove(k);
            }
        }

        readonly HashSet<Renderer> shellHidden = new();

        void HideOriginal(Transform root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                if (IsKeptChild(r.transform, root)) continue;
                if (UnderNamed(r.transform, root, MainGameRegolithBurialVisuals.MoundName)) continue;
                if (UnderNamed(r.transform, root, MainGameRegolithBurialVisuals.TunnelMouthName)) continue;
                if (UnderNamed(r.transform, root, "Slope Leveling Berm")) continue;
                if (r.enabled)
                {
                    shellHidden.Add(r);
                    r.enabled = false;
                }
            }
        }

        static bool UnderNamed(Transform t, Transform root, string name)
        {
            while (t != null && t != root)
            {
                if (t.name == name) return true;
                t = t.parent;
            }
            return false;
        }

        void RemoveShells()
        {
            foreach (var kv in shells) if (kv.Value != null) Destroy(kv.Value);
            shells.Clear();
            shellEra.Clear();
            foreach (var r in shellHidden) if (r != null) r.enabled = true;
            shellHidden.Clear();
        }

        void RestoreAll()
        {
            RemoveHq();
            RestoreHidden();
            RemoveShells();
            retiredNow = false;
            StarshipRetired = false;
            CampModernized = false;
        }

        // ── Procedural era architecture (HGW-370: realistic SpaceX Mars city progression) ──

        /// <summary>Permanent Colony Command Center that replaces the retired Starship. Evolves across Ages II-V.</summary>
        static GameObject BuildHq(int era)
        {
            MarsArchitectureMeshKit.EnsureReady();
            var root = new GameObject(HqName);
            var t = root.transform;

            if (era <= (int)MarsEra.IndustrialOutposts)
            {
                // Age II Industrial Command Complex: HESCO-bordered landing plaza + floodlights + central 3D-printed command rotunda + twin Quonset ops wings
                MarsArchitectureMeshKit.Part(t, "HQPlaza", MarsArchitectureMeshKit.UnitCyl, MarsArchitectureMeshKit.MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(13.5f, 0.22f, 13.5f));
                MarsArchitectureMeshKit.AddHescoPadAndFloodlights(t, 6.2f);
                MarsArchitectureMeshKit.AddPrintedEggPod(t, new Vector3(0f, 0.18f, 0f), 0f, 1.85f, false);
                MarsArchitectureMeshKit.AddQuonsetHut(t, new Vector3(-3.8f, 0.18f, 0.4f), 90f, 1.05f);
                MarsArchitectureMeshKit.AddQuonsetHut(t, new Vector3(3.8f, 0.18f, 0.4f), -90f, 1.05f);
                // Comms mast
                MarsArchitectureMeshKit.Part(t, "CommsMast", MarsArchitectureMeshKit.UnitCyl, MarsArchitectureMeshKit.MatDarkSteel, new Vector3(2.8f, 0.2f, -3.2f), Quaternion.identity, new Vector3(0.20f, 6.2f, 0.20f));
                MarsArchitectureMeshKit.Part(t, "CommsBeacon", MarsArchitectureMeshKit.UnitCyl, MarsArchitectureMeshKit.MatWarmWindow, new Vector3(2.8f, 6.35f, -3.2f), Quaternion.identity, new Vector3(0.32f, 0.28f, 0.32f));
            }
            else if (era == (int)MarsEra.AtmosphericDawn)
            {
                // Age III Domed Settlement Command Center: Grand Geodesic Command Dome + interconnected stark-white pressurized domes via segmented tunnels
                MarsArchitectureMeshKit.Part(t, "HQPlaza", MarsArchitectureMeshKit.UnitCyl, MarsArchitectureMeshKit.MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(14.5f, 0.22f, 14.5f));
                MarsArchitectureMeshKit.AddGeodesicHabitatDome(t, new Vector3(0f, 0.16f, 0f), 15f, 3.65f);
                MarsArchitectureMeshKit.AddInterconnectedWhiteDomes(t, new Vector3(-4.2f, 0.16f, -1.8f), 25f, 0.85f);
                MarsArchitectureMeshKit.AddInterconnectedWhiteDomes(t, new Vector3(4.2f, 0.16f, -1.4f), -35f, 0.82f);
                MarsArchitectureMeshKit.Part(t, "CivicSpire", MarsArchitectureMeshKit.UnitCyl, MarsArchitectureMeshKit.MatDarkSteel, new Vector3(0f, 3.85f, 0f), Quaternion.identity, new Vector3(0.24f, 3.2f, 0.24f));
                MarsArchitectureMeshKit.Part(t, "SpireLamp", MarsArchitectureMeshKit.UnitCyl, MarsArchitectureMeshKit.MatCoolWindow, new Vector3(0f, 7.0f, 0f), Quaternion.identity, new Vector3(0.38f, 0.30f, 0.38f));
            }
            else
            {
                // Age IV-V Martian Metropolis Civic Citadel: central bronze pointed seed pod flanked by dark stepped glass skyscrapers & elevated white tubular walkways
                bool age5 = era >= (int)MarsEra.LivingWorld;
                MarsArchitectureMeshKit.Part(t, "CivicPlaza", MarsArchitectureMeshKit.UnitCyl, MarsArchitectureMeshKit.MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(15.5f, 0.24f, 15.5f));
                MarsArchitectureMeshKit.Part(t, "TransitRing", MarsArchitectureMeshKit.UnitCyl, MarsArchitectureMeshKit.MatWalkwayWhite, new Vector3(0f, 0.25f, 0f), Quaternion.identity, new Vector3(13.2f, 0.06f, 13.2f));
                MarsArchitectureMeshKit.AddBronzeCivicPod(t, new Vector3(0f, 0.24f, 0.4f), 0f, age5 ? 1.55f : 1.35f, true);
                MarsArchitectureMeshKit.AddMetropolisSkyscraper(t, new Vector3(-4.6f, 0.24f, -1.4f), 18f, 2.4f, age5 ? 9.8f : 7.6f, false);
                MarsArchitectureMeshKit.AddMetropolisSkyscraper(t, new Vector3(4.6f, 0.24f, -1.4f), -18f, 2.3f, age5 ? 9.2f : 7.2f, true);
                // Elevated white tubular walkways connecting citadel to flanking towers
                MarsArchitectureMeshKit.Part(t, "SkyWalkL", MarsArchitectureMeshKit.UnitCyl, MarsArchitectureMeshKit.MatWalkwayWhite, new Vector3(-4.2f, 2.15f, -0.5f), Quaternion.Euler(0f, 16f, -90f), new Vector3(0.62f, 4.2f, 0.62f));
                MarsArchitectureMeshKit.Part(t, "SkyWalkR", MarsArchitectureMeshKit.UnitCyl, MarsArchitectureMeshKit.MatWalkwayWhite, new Vector3(0.4f, 2.15f, -0.5f), Quaternion.Euler(0f, -16f, -90f), new Vector3(0.62f, 4.2f, 0.62f));
                // Radial park trees
                for (int i = 0; i < 6; i++)
                {
                    float a = i * (Mathf.PI * 2f / 6f) + 0.35f;
                    MarsArchitectureMeshKit.AddTree(t, new Vector3(Mathf.Cos(a) * 5.8f, 0.22f, Mathf.Sin(a) * 5.8f), age5 ? 1.35f : 1.05f);
                }
            }
            return root;
        }

        static GameObject BuildShell(string buildingName, int era, Transform parent)
        {
            MarsArchitectureMeshKit.EnsureReady();
            var root = new GameObject(ShellName);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            Vector3 ps = parent.lossyScale;
            root.transform.localScale = new Vector3(1f / Mathf.Max(0.01f, ps.x), 1f / Mathf.Max(0.01f, ps.y), 1f / Mathf.Max(0.01f, ps.z));
            var t = root.transform;

            string n = buildingName ?? "";
            bool solar = n.IndexOf("Solar", StringComparison.OrdinalIgnoreCase) >= 0 && n.IndexOf("Greenhouse", StringComparison.OrdinalIgnoreCase) < 0;
            bool wind = n.IndexOf("Wind", StringComparison.OrdinalIgnoreCase) >= 0;
            bool greenhouse = n.IndexOf("Greenhouse", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Farm", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Algae", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Nursery", StringComparison.OrdinalIgnoreCase) >= 0;
            bool dome = n.IndexOf("Dome", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Biosphere", StringComparison.OrdinalIgnoreCase) >= 0;
            bool habitat = n.IndexOf("Habitat", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Quarter", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Housing", StringComparison.OrdinalIgnoreCase) >= 0;
            bool nuclear = n.IndexOf("Reactor", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Kilopower", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Nuclear", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Magnetic Shield", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isru = n.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Aquifer", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Oxygen", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Atmosphere", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Gas", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Extractor", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Mine", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Processor", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("GHG", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Heater", StringComparison.OrdinalIgnoreCase) >= 0;
            bool civic = n.IndexOf("Lab", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Science", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Research", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("School", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Hospital", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Med", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Culture", StringComparison.OrdinalIgnoreCase) >= 0;

            int seed = Mathf.Abs((parent.name.GetHashCode() * 31) ^ Mathf.RoundToInt(parent.position.x * 13f + parent.position.z * 29f));
            float yaw = (seed % 8) * 45f;

            // Role-specific power structures (preserved across Ages II-V with realistic upgrades)
            if (wind)
            {
                float h = era >= (int)MarsEra.GreenFrontier ? 7.8f : (era >= (int)MarsEra.AtmosphericDawn ? 6.8f : 5.8f);
                MarsArchitectureMeshKit.AddWindTurbine(t, Vector3.zero, h, 1.0f);
                return root;
            }
            if (solar)
            {
                MarsArchitectureMeshKit.AddSolarArrayWithUmbrella(t, Vector3.zero, yaw, era >= (int)MarsEra.GreenFrontier ? 1.15f : 1.0f);
                return root;
            }
            if (nuclear)
            {
                bool twin = era >= (int)MarsEra.AtmosphericDawn || n.IndexOf("Colony Reactor", StringComparison.OrdinalIgnoreCase) >= 0;
                MarsArchitectureMeshKit.AddKilopowerTower(t, Vector3.zero, yaw, twin ? 1.12f : 1.0f, twin);
                return root;
            }

            // Age-progressed colony buildings
            if (era <= (int)MarsEra.IndustrialOutposts)
            {
                // Age II — Industrial Expansion
                if (habitat || dome)
                {
                    MarsArchitectureMeshKit.AddPrintedEggPod(t, new Vector3(-0.75f, 0f, 0f), yaw, 1.02f, true);
                    MarsArchitectureMeshKit.AddPrintedEggPod(t, new Vector3(1.15f, 0f, 0.25f), yaw + 90f, 0.84f, false);
                }
                else if (greenhouse)
                {
                    MarsArchitectureMeshKit.AddHydroponicGreenhouse(t, Vector3.zero, yaw, 0.96f);
                }
                else if (isru)
                {
                    MarsArchitectureMeshKit.AddPropellantAndO2Plant(t, Vector3.zero, yaw, 0.95f);
                }
                else
                {
                    MarsArchitectureMeshKit.AddQuonsetHut(t, Vector3.zero, yaw, 1.12f);
                }
            }
            else if (era == (int)MarsEra.AtmosphericDawn)
            {
                // Age III — Domed Settlements & Agriculture
                if (habitat || dome)
                {
                    MarsArchitectureMeshKit.AddGeodesicHabitatDome(t, Vector3.zero, yaw, 2.25f);
                }
                else if (greenhouse)
                {
                    MarsArchitectureMeshKit.AddHydroponicGreenhouse(t, Vector3.zero, yaw, 1.08f);
                }
                else if (isru)
                {
                    MarsArchitectureMeshKit.AddPropellantAndO2Plant(t, Vector3.zero, yaw, 1.02f);
                }
                else
                {
                    MarsArchitectureMeshKit.AddInterconnectedWhiteDomes(t, Vector3.zero, yaw, 0.96f);
                }
            }
            else
            {
                // Age IV-V — Martian Metropolis & Living World
                bool age5 = era >= (int)MarsEra.LivingWorld;
                if (habitat)
                {
                    bool cyl = (seed & 1) == 0;
                    float h = age5 ? (cyl ? 7.8f : 7.2f) : (cyl ? 5.8f : 5.4f);
                    MarsArchitectureMeshKit.AddMetropolisSkyscraper(t, Vector3.zero, yaw, 2.35f, h, cyl);
                }
                else if (dome)
                {
                    MarsArchitectureMeshKit.AddGeodesicHabitatDome(t, Vector3.zero, yaw, age5 ? 2.55f : 2.35f);
                }
                else if (greenhouse)
                {
                    MarsArchitectureMeshKit.AddHydroponicGreenhouse(t, Vector3.zero, yaw, 1.12f);
                }
                else if (isru)
                {
                    MarsArchitectureMeshKit.AddPropellantAndO2Plant(t, Vector3.zero, yaw, 1.05f);
                }
                else if (civic)
                {
                    MarsArchitectureMeshKit.AddBronzeCivicPod(t, Vector3.zero, yaw, age5 ? 1.12f : 1.0f, true);
                }
                else
                {
                    // Mix of bronze civic seed pods and dark metropolis towers for other modernized buildings
                    if ((seed % 3) == 0)
                        MarsArchitectureMeshKit.AddBronzeCivicPod(t, Vector3.zero, yaw, 0.98f, true);
                    else
                        MarsArchitectureMeshKit.AddMetropolisSkyscraper(t, Vector3.zero, yaw, 2.15f, age5 ? 6.6f : 5.0f, (seed & 1) == 0);
                }
            }
            return root;
        }
    }
}
