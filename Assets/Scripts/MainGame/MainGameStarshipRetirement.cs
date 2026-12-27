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
            bool modern = home && ShouldModernizeCamp(colony);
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

        // ── Procedural era architecture ──────────────────────────────────

        static Material hullMat, steelMat, navyMat, glassMat, windowMat, stoneMat, padMat, greenMat, copperMat;

        static Material Lit(string name, Color c, float smooth, float metal, Color? emissive = null)
        {
            var m = TTShader.CreateLit(name);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (emissive.HasValue && m.HasProperty("_EmissiveColor"))
            {
                m.SetColor("_EmissiveColor", emissive.Value);
                m.EnableKeyword("_EMISSIVE_COLOR_MAP");
            }
            return m;
        }

        static void EnsureMaterials()
        {
            if (hullMat != null) return;
            hullMat = Lit("EraArch_Hull", new Color(0.80f, 0.82f, 0.84f), 0.48f, 0.30f);
            steelMat = Lit("EraArch_Steel", new Color(0.26f, 0.28f, 0.32f), 0.62f, 0.80f);
            navyMat = Lit("EraArch_Navy", new Color(0.08f, 0.13f, 0.26f), 0.50f, 0.35f);
            glassMat = Lit("EraArch_Glass", new Color(0.30f, 0.56f, 0.68f), 0.92f, 0.15f);
            windowMat = Lit("EraArch_Window", new Color(1.00f, 0.80f, 0.44f), 0.42f, 0.05f, new Color(2.2f, 1.5f, 0.55f));
            stoneMat = Lit("EraArch_Stone", new Color(0.84f, 0.80f, 0.73f), 0.32f, 0.05f);
            padMat = Lit("EraArch_Pad", new Color(0.36f, 0.33f, 0.31f), 0.18f, 0.05f);
            greenMat = Lit("EraArch_Green", new Color(0.20f, 0.46f, 0.24f), 0.14f, 0f);
            copperMat = Lit("EraArch_Copper", new Color(0.72f, 0.42f, 0.19f), 0.50f, 0.55f);
        }

        static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go;
        }

        /// <summary>Permanent Colony Command Center that replaces the retired Starship. Grows more civic with each Age.</summary>
        static GameObject BuildHq(int era)
        {
            EnsureMaterials();
            var root = new GameObject(HqName);
            var t = root.transform;
            bool late = era >= (int)MarsEra.GreenFrontier;
            Material body = late ? stoneMat : hullMat;
            Material band = late ? glassMat : navyMat;

            Prim(PrimitiveType.Cylinder, t, "HQ Plaza", new Vector3(0f, 0.10f, 0f), new Vector3(late ? 15f : 13f, 0.10f, late ? 15f : 13f), late ? stoneMat : padMat);
            Prim(PrimitiveType.Cylinder, t, "HQ Plaza Ring", new Vector3(0f, 0.21f, 0f), new Vector3(11.6f, 0.03f, 11.6f), navyMat);
            Prim(PrimitiveType.Cylinder, t, "HQ Plaza Deck", new Vector3(0f, 0.25f, 0f), new Vector3(11.0f, 0.03f, 11.0f), late ? stoneMat : steelMat);

            // Central command hall
            Prim(PrimitiveType.Cube, t, "HQ Hall", new Vector3(0f, 1.75f, 0f), new Vector3(6.4f, 3.0f, 5.0f), body);
            Prim(PrimitiveType.Cube, t, "HQ Hall Band", new Vector3(0f, 2.55f, 0f), new Vector3(6.55f, 0.75f, 5.15f), band);
            Prim(PrimitiveType.Cube, t, "HQ Upper", new Vector3(0f, 3.75f, 0f), new Vector3(5.2f, 1.1f, 4.0f), body);
            Prim(PrimitiveType.Cube, t, "HQ Roof", new Vector3(0f, 4.38f, 0f), new Vector3(5.5f, 0.18f, 4.3f), navyMat);
            Prim(PrimitiveType.Cube, t, "HQ Visor Front", new Vector3(0f, 2.55f, -2.60f), new Vector3(5.2f, 0.55f, 0.08f), windowMat);

            // Side wings
            Prim(PrimitiveType.Cube, t, "HQ Wing L", new Vector3(-4.6f, 1.35f, 0.4f), new Vector3(2.8f, 2.2f, 3.6f), body);
            Prim(PrimitiveType.Cube, t, "HQ Wing L Band", new Vector3(-4.6f, 1.95f, 0.4f), new Vector3(2.9f, 0.5f, 3.7f), band);
            Prim(PrimitiveType.Cube, t, "HQ Wing R", new Vector3(4.6f, 1.35f, 0.4f), new Vector3(2.8f, 2.2f, 3.6f), body);
            Prim(PrimitiveType.Cube, t, "HQ Wing R Band", new Vector3(4.6f, 1.95f, 0.4f), new Vector3(2.9f, 0.5f, 3.7f), band);

            // Front airlock
            Prim(PrimitiveType.Cube, t, "HQ Airlock", new Vector3(0f, 1.15f, -3.1f), new Vector3(2.0f, 1.8f, 1.4f), steelMat);
            Prim(PrimitiveType.Cube, t, "HQ Airlock Door", new Vector3(0f, 1.0f, -3.82f), new Vector3(1.1f, 1.4f, 0.06f), copperMat);

            if (era <= (int)MarsEra.AtmosphericDawn)
            {
                // Comms mast and dish
                Prim(PrimitiveType.Cylinder, t, "HQ Mast", new Vector3(2.0f, 6.2f, 1.2f), new Vector3(0.18f, 1.8f, 0.18f), steelMat);
                Prim(PrimitiveType.Cylinder, t, "HQ Dish", new Vector3(2.0f, 8.0f, 1.2f), new Vector3(1.5f, 0.12f, 1.5f), hullMat, Quaternion.Euler(30f, -25f, 0f));
            }
            else
            {
                // Age IV/V: civic tower with glass crown rising from the command hall
                float h = era >= (int)MarsEra.LivingWorld ? 9.5f : 7.5f;
                Prim(PrimitiveType.Cube, t, "HQ Tower", new Vector3(0f, 4.45f + h * 0.5f, 0.3f), new Vector3(3.2f, h, 3.0f), stoneMat);
                for (int i = 0; i < 4; i++)
                    Prim(PrimitiveType.Cube, t, "HQ Tower Glass " + i, new Vector3(0f, 5.3f + i * (h / 4.2f), 0.3f), new Vector3(3.3f, 0.55f, 3.1f), glassMat);
                Prim(PrimitiveType.Cylinder, t, "HQ Crown", new Vector3(0f, 4.45f + h + 0.5f, 0.3f), new Vector3(2.0f, 0.5f, 2.0f), glassMat);
                Prim(PrimitiveType.Sphere, t, "HQ Beacon", new Vector3(0f, 4.45f + h + 1.3f, 0.3f), Vector3.one * 0.4f, windowMat);
                // Park lawn ring
                Prim(PrimitiveType.Cylinder, t, "HQ Lawn", new Vector3(0f, 0.22f, 0f), new Vector3(14.6f, 0.02f, 14.6f), greenMat);
                Prim(PrimitiveType.Cylinder, t, "HQ Plaza Deck 2", new Vector3(0f, 0.26f, 0f), new Vector3(11.0f, 0.03f, 11.0f), stoneMat);
            }

            // Click volume so the HQ selects the Command Post like the old hull did.
            var click = new GameObject("Colony Command Center Click");
            click.transform.SetParent(t, false);
            click.layer = root.layer;
            var box = click.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 2.6f, 0f);
            box.size = new Vector3(12f, 5.2f, 8f);
            return root;
        }

        /// <summary>Era-appropriate replacement shell for a starter-era camp building.</summary>
        static GameObject BuildShell(string buildingName, int era, Transform building)
        {
            EnsureMaterials();
            var root = new GameObject(ShellName);
            root.transform.SetParent(building, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            Vector3 ls = building.lossyScale;
            root.transform.localScale = new Vector3(1f / Mathf.Max(0.01f, ls.x), 1f / Mathf.Max(0.01f, ls.y), 1f / Mathf.Max(0.01f, ls.z));
            // Sit on the ground under the building pivot.
            Vector3 wp = building.position;
            float gy = ColonyTileGrid.SampleGroundY(wp);
            root.transform.position = new Vector3(wp.x, Mathf.Min(wp.y, gy + 0.02f), wp.z);
            var t = root.transform;

            string n = buildingName ?? "";
            bool wind = n.IndexOf("Wind", StringComparison.OrdinalIgnoreCase) >= 0;
            bool habitat = n.IndexOf("Habitat", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Greenhouse", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Commons", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Farm", StringComparison.OrdinalIgnoreCase) >= 0;
            bool power = n.IndexOf("Reactor", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Kilopower", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Solar", StringComparison.OrdinalIgnoreCase) >= 0 && !habitat || n.IndexOf("Geothermal", StringComparison.OrdinalIgnoreCase) >= 0;
            bool late = era >= (int)MarsEra.GreenFrontier;
            Material body = late ? stoneMat : hullMat;
            Material band = era == (int)MarsEra.IndustrialOutposts ? copperMat : (late ? glassMat : navyMat);

            if (wind)
            {
                // Modern turbine: tapered mast, nacelle, three blades.
                float h = late ? 7.2f : 6.4f;
                Prim(PrimitiveType.Cylinder, t, "Turbine Base", new Vector3(0f, 0.15f, 0f), new Vector3(1.6f, 0.15f, 1.6f), padMat);
                Prim(PrimitiveType.Cylinder, t, "Turbine Mast", new Vector3(0f, h * 0.5f, 0f), new Vector3(0.42f, h * 0.5f, 0.42f), late ? stoneMat : hullMat);
                Prim(PrimitiveType.Cube, t, "Nacelle", new Vector3(0f, h, -0.35f), new Vector3(0.5f, 0.5f, 1.2f), hullMat);
                // HGW-371: the era shell hides the original spinning rotor, so the modern blades sat frozen.
                // Put them on their own hub pivot with the same rotor spinner (spins about local Z).
                var hub = new GameObject("Wind Rotor");
                hub.transform.SetParent(t, false);
                hub.transform.localPosition = new Vector3(0f, h, -1.2f);
                hub.transform.localRotation = Quaternion.identity;
                hub.AddComponent<WindTurbineRotor>();
                for (int i = 0; i < 3; i++)
                {
                    float a = 90f + i * 120f;
                    var blade = Prim(PrimitiveType.Cube, hub.transform, "Blade " + i, Vector3.zero, new Vector3(0.2f, 2.6f, 0.06f), hullMat);
                    blade.transform.localRotation = Quaternion.Euler(0f, 0f, a);
                    blade.transform.localPosition = blade.transform.localRotation * new Vector3(0f, 1.9f, 0f);
                }
                return root;
            }

            Prim(PrimitiveType.Cylinder, t, "Pad", new Vector3(0f, 0.08f, 0f), new Vector3(5.2f, 0.08f, 5.2f), late ? stoneMat : padMat);

            if (era == (int)MarsEra.IndustrialOutposts)
            {
                // Reinforced industrial pressure hull: horizontal barrel modules with steel ribs.
                Prim(PrimitiveType.Cube, t, "Industrial Hall", new Vector3(0f, 1.25f, 0f), new Vector3(4.2f, 2.2f, 3.0f), hullMat);
                Prim(PrimitiveType.Cylinder, t, "Industrial Barrel", new Vector3(0f, 2.35f, 0f), new Vector3(1.5f, 2.0f, 1.5f), hullMat, Quaternion.Euler(0f, 0f, 90f));
                for (int i = -1; i <= 1; i++)
                    Prim(PrimitiveType.Cube, t, "Rib " + i, new Vector3(i * 1.3f, 1.3f, 0f), new Vector3(0.18f, 2.35f, 3.12f), steelMat);
                Prim(PrimitiveType.Cube, t, "Band", new Vector3(0f, 1.1f, -1.53f), new Vector3(3.6f, 0.4f, 0.06f), band);
                Prim(PrimitiveType.Cylinder, t, "Stack", new Vector3(1.6f, 3.2f, 1.0f), new Vector3(0.45f, 1.0f, 0.45f), steelMat);
            }
            else if (era == (int)MarsEra.AtmosphericDawn || habitat && !late)
            {
                // Composite pressurized dome on a terraced drum.
                Prim(PrimitiveType.Cylinder, t, "Drum", new Vector3(0f, 0.75f, 0f), new Vector3(4.2f, 0.6f, 4.2f), hullMat);
                Prim(PrimitiveType.Cylinder, t, "Drum Band", new Vector3(0f, 1.2f, 0f), new Vector3(4.3f, 0.12f, 4.3f), band);
                Prim(PrimitiveType.Sphere, t, "Dome", new Vector3(0f, 1.3f, 0f), new Vector3(3.8f, 2.6f, 3.8f), habitat ? glassMat : hullMat);
                Prim(PrimitiveType.Cube, t, "Airlock", new Vector3(0f, 0.7f, -2.3f), new Vector3(1.2f, 1.1f, 0.9f), steelMat);
            }
            else if (!late)
            {
                Prim(PrimitiveType.Cylinder, t, "Drum", new Vector3(0f, 0.75f, 0f), new Vector3(4.2f, 0.6f, 4.2f), hullMat);
                Prim(PrimitiveType.Sphere, t, "Dome", new Vector3(0f, 1.3f, 0f), new Vector3(3.8f, 2.6f, 3.8f), hullMat);
            }
            else
            {
                // Age IV/V: glass & bio-composite arcology block / civic tower.
                float h = era >= (int)MarsEra.LivingWorld ? (habitat ? 6.4f : 5.2f) : 4.4f;
                Prim(PrimitiveType.Cube, t, "Arcology Base", new Vector3(0f, 0.6f, 0f), new Vector3(4.4f, 1.0f, 3.8f), stoneMat);
                Prim(PrimitiveType.Cube, t, "Arcology Tower", new Vector3(0f, 1.1f + h * 0.5f, 0f), new Vector3(3.4f, h, 3.0f), habitat ? glassMat : stoneMat);
                int floors = Mathf.Max(2, Mathf.RoundToInt(h / 1.3f));
                for (int i = 0; i < floors; i++)
                {
                    float y = 1.5f + i * (h / floors);
                    Prim(PrimitiveType.Cube, t, "Floor Glass " + i, new Vector3(0f, y, 0f), new Vector3(3.5f, 0.42f, 3.1f), i % 2 == 0 ? glassMat : windowMat);
                    Prim(PrimitiveType.Cube, t, "Terrace " + i, new Vector3(0f, y + 0.28f, 0f), new Vector3(3.9f - i * 0.15f, 0.10f, 3.5f - i * 0.15f), greenMat);
                }
                Prim(PrimitiveType.Cube, t, "Roof Garden", new Vector3(0f, 1.15f + h, 0f), new Vector3(3.2f, 0.16f, 2.8f), greenMat);
                if (power)
                    Prim(PrimitiveType.Cylinder, t, "Power Crown", new Vector3(0f, 1.6f + h, 0f), new Vector3(1.6f, 0.35f, 1.6f), steelMat);
            }
            return root;
        }
    }
}
