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

        // Retired Starship visuals/colliders are destroyed and rebuilt on swap rather than hidden.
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
                if (UI.MainGameShipView3D.IsOpen) UI.MainGameShipView3D.Close();
                StarshipCommandPostMesh.DestroyStarship(cp.transform);
                DestroyNamedChild(cp.transform, MainGameOutpostHubName);
                EnsureHq(cp.transform, era);
                retiredNow = true;
            }
            else if (retiredNow || hq != null || (cp != null && cp.transform.Find(HqName) != null))
            {
                RemoveHq(cp != null ? cp.transform : null);
                retiredNow = false;
                if (home && cp != null)
                {
                    StarshipCommandPostMesh.RebuildStarship(cp.transform);
                    MainGameStarshipInterior.ResetEnsureCooldown();
                    MainGameRegolithBurialVisuals.RequestRefresh();
                }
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
                if (n == GameDevTV.RTS.Units.FoundryModelVisual.VisualName) return true;
                if (n == GameDevTV.RTS.Units.QrfStationModelVisual.VisualName) return true;
                if (n == GameDevTV.RTS.Units.HydroponicsModelVisual.VisualName) return true;
                if (n == GameDevTV.RTS.Units.QrfRescueRoverVisual.VisualName) return true;
                t = t.parent;
            }
            return false;
        }

        const string MainGameOutpostHubName = "OutpostHubVisual";
        const string HqClickName = "HqClickCollider";

        static void DestroyNamedChild(Transform root, string childName)
        {
            if (root == null) return;
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                var c = root.GetChild(i);
                if (c != null && c.name == childName)
                {
                    c.gameObject.SetActive(false);
                    Destroy(c.gameObject);
                }
            }
        }

        void EnsureHq(Transform cp, int era)
        {
            if (hq != null && hq.activeInHierarchy && hqEra == era && hqParent == cp) return;
            RemoveHq(cp);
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
            if (hq.GetComponentInChildren<Collider>(true) == null)
            {
                var clickGo = new GameObject(HqClickName);
                clickGo.layer = cp.gameObject.layer;
                clickGo.transform.SetParent(hq.transform, false);
                var bc = clickGo.AddComponent<BoxCollider>();
                bc.center = new Vector3(0f, 2.75f, 0f);
                bc.size = new Vector3(9.0f, 5.5f, 9.0f);
            }
        }

        void RemoveHq(Transform cp)
        {
            if (hq != null)
            {
                hq.SetActive(false);
                Destroy(hq);
            }
            DestroyNamedChild(cp, HqName);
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
                // HGW-431: the true-scale Foundry model is the finished building. Age II modernization
                // must not hide it or replace it with the fallback era shell (age2_habitat_printed).
                if (nm.IndexOf("Foundry", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                // HGW-427: the true-scale Age I inflatable QRF Station and Hydroponics are the finished buildings.
                // Era modernization must not hide them or replace them with an era shell.
                if (nm.IndexOf("QRF Station", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (nm.IndexOf("Hydroponics", StringComparison.OrdinalIgnoreCase) >= 0) continue;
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
            RemoveHq(hqParent);
            RemoveShells();
            retiredNow = false;
            StarshipRetired = false;
            CampModernized = false;
        }

        // ── Procedural era architecture (HGW-370: realistic SpaceX Mars city progression) ──

        /// <summary>Permanent Colony Command Center that replaces the retired Starship. Evolves across Ages I-V using custom PBR .fbx landmarks (HGW-373).</summary>
        static GameObject BuildHq(int era)
        {
            return MarsCustomBuildingLibrary.SpawnHq(era);
        }

        static GameObject BuildShell(string buildingName, int era, Transform parent)
        {
            return MarsCustomBuildingLibrary.SpawnEraShell(buildingName, era, parent);
        }
    }
}
