using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Outpost Command Center (Brian 2026-12-18: "It shouldn't be the whole new starship... Maybe they can just build a
    /// command center for the second camp."). An outpost camp (ActiveCampIndex != 0) keeps the Command Post tile as its
    /// logical hub (power node, reserve battery, bunks, crew spawn, camera focus), but never draws the Starship hull:
    /// it shows a compact expedition landing pad, and the player can build a Command Center on it from the hub's
    /// right-click menu. The Home Camp (Landing Basin, index 0) is untouched.
    /// </summary>
    public static class MainGameOutpostHub
    {
        public const int CommandCenterCost = 12;

        /// <summary>The loaded camp is an outpost, not the Home Camp / Landing Basin.</summary>
        public static bool IsOutpost
        {
            get
            {
                var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
                return MainGameController.IsActive && c != null && c.ActiveCampIndex != 0;
            }
        }

        public static bool CommandCenterBuilt
        {
            get
            {
                var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
                return c != null && c.OutpostCommandCenterBuilt;
            }
        }

        /// <summary>What the hub tile is called in the UI of the loaded camp.</summary>
        public static string HubName => !IsOutpost ? "Starship" : CommandCenterBuilt ? "Command Center" : "Outpost Landing Pad";

        /// <summary>Replace "Starship" wording in a player-facing line while an outpost camp is loaded.</summary>
        public static string Relabel(string text)
        {
            if (string.IsNullOrEmpty(text) || !IsOutpost) return text;
            string hub = HubName;
            string battery = CommandCenterBuilt ? "Command Center reserve battery" : "outpost reserve battery";
            string capsBattery = CommandCenterBuilt ? "COMMAND CENTER BATTERY" : "OUTPOST BATTERY";
            string capsHub = CommandCenterBuilt ? "COMMAND CENTER" : "OUTPOST";
            string gridName = CommandCenterBuilt ? "Command Center Grid" : "Outpost Grid";
            return text.Replace("SHIP BATTERY", capsBattery)
                       .Replace("SHIP OFFLINE", capsHub + " OFFLINE")
                       .Replace("the Starship battery", "the " + battery)
                       .Replace("The Starship battery", "The " + battery)
                       .Replace("Starship battery", battery)
                       .Replace("Ship battery", CommandCenterBuilt ? "Command Center battery" : "Outpost reserve battery")
                       .Replace("ship battery", battery)
                       .Replace("Ship Battery", "Reserve Battery")
                       .Replace("ship rooms", CommandCenterBuilt ? "command center rooms" : "outpost rooms")
                       .Replace("Hooked up to the ship", "Hooked up to the " + hub)
                       .Replace("hooked up to the ship", "hooked up to the " + hub)
                       .Replace("run the ship off it", "run the " + hub + " off it")
                       .Replace("Ship Grid", gridName)
                       .Replace("the Starship", "the " + hub)
                       .Replace("The Starship", "The " + hub)
                       .Replace("Starship", hub);
        }

        public static string WhyCannotBuildCommandCenter()
        {
            var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (c == null) return "The camp isn't ready yet.";
            if (c.ActiveCampIndex == 0) return "The Home Camp already has the Starship.";
            if (c.OutpostCommandCenterBuilt) return "The Command Center is already built.";
            int have = c.GetStock(MainGameResourceId.Minerals);
            if (have < CommandCenterCost) return $"Needs {CommandCenterCost} Materials (you have {have}).";
            return "";
        }

        public static bool TryBuildCommandCenter(out string message)
        {
            string why = WhyCannotBuildCommandCenter();
            if (why.Length > 0) { message = why; return false; }
            var c = MainGameController.Instance.Colony;
            if (!c.TrySpendStock(MainGameResourceId.Minerals, CommandCenterCost)) { message = "Not enough Materials."; return false; }
            c.OutpostCommandCenterBuilt = true;
            message = $"Command Center built at {c.ActiveCamp.Def.Name} ({CommandCenterCost} Materials). It is this outpost's command, comms and power hub.";
            MainGameOutpostHubVisual.Refresh();
            MainGameHopperCampVisual.Refresh();
            return true;
        }
    }

    /// <summary>Draws the outpost hub (landing pad, then Command Center) in place of the Starship hull.</summary>
    public sealed class MainGameOutpostHubVisual : MonoBehaviour
    {
        const string HubChildName = "OutpostHubVisual";
        static MainGameOutpostHubVisual instance;
        Transform cp;
        GameObject hub;
        int shownState = -1; // 0 pad, 1 command center
        float nextLook;
        static Material padMat, navyMat, amberMat, steelMat, glassMat, hullMat;
        static Material infHullMat, infSteelMat, infPitMat, infGlassMat, infTrimMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("MainGameOutpostHubVisual");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameOutpostHubVisual>();
        }

        public static void Refresh()
        {
            if (instance != null) { instance.nextLook = 0f; instance.Tick(); }
        }

        void LateUpdate() => Tick();

        void Tick()
        {
            if (!MainGameController.IsActive) { cp = null; hub = null; shownState = -1; return; }
            if (cp == null)
            {
                if (Time.unscaledTime < nextLook) return;
                nextLook = Time.unscaledTime + 0.5f;
                cp = StarshipCommandPostMesh.FindCommandPost();
                if (cp == null) return;
                hub = null;
                shownState = -1;
            }
            if (!MainGameOutpostHub.IsOutpost) return; // Home Camp: Starship untouched.

            HideStarshipParts(cp);
            int want = MainGameOutpostHub.CommandCenterBuilt ? 1 : 0;
            if (hub == null)
            {
                var existing = cp.Find(HubChildName);
                if (existing != null) hub = existing.gameObject;
            }
            if (hub == null || shownState != want)
            {
                if (hub != null) Destroy(hub);
                hub = want == 1 ? BuildCommandCenter(cp) : BuildLandingPad(cp);
                shownState = want;
            }
            if (hub != null && !hub.activeSelf) hub.SetActive(true);
        }

        /// <summary>Hide the Starship hull, landing pad berm, crew lift cage and all interior geometry on outposts; keep only OutpostHubVisual and Selection Indicator.</summary>
        static void HideStarshipParts(Transform root)
        {
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || !mr.enabled) continue;
                if (IsHubChild(mr.transform)) continue;
                if (mr.gameObject.name.IndexOf("Selection", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                mr.enabled = false;
            }
        }

        static bool IsHubChild(Transform t)
        {
            while (t != null)
            {
                if (t.name == HubChildName) return true;
                if (t.name == MainGameHopperCampVisual.VisualChild) return true;
                t = t.parent;
            }
            return false;
        }

        static Material Lit(string name, Color c, float smooth = 0.3f, float metallic = 0f, Color? emission = null)
        {
            var m = GameDevTV.RTS.Utilities.TTShader.CreateLit(name);
            if (m == null) return null;
            m.enableInstancing = false;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (emission.HasValue && emission.Value.maxColorComponent > 0.001f && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
            }
            return m;
        }

        static void EnsureMaterials()
        {
            if (padMat != null) return;
            padMat = Lit("OutpostPad", new Color(0.36f, 0.38f, 0.42f), 0.2f);
            navyMat = Lit("OutpostNavy", new Color(0.08f, 0.15f, 0.30f), 0.45f);
            amberMat = Lit("OutpostAmber", new Color(1f, 0.66f, 0.18f), 0.4f);
            steelMat = Lit("OutpostSteel", new Color(0.62f, 0.66f, 0.72f), 0.55f);
            glassMat = Lit("OutpostGlass", new Color(0.35f, 0.75f, 0.95f), 0.8f);
            hullMat = Lit("OutpostHull", new Color(0.86f, 0.87f, 0.88f), 0.4f);
            // Match ColonyBuildingMeshBaker inflatable material slots (0 Hull, 1 Steel, 2 Pit, 3 Glass, 4 Trim)
            infHullMat = Lit("OutpostInfHull", new Color(0.82f, 0.84f, 0.86f), 0.45f, 0.15f);
            infSteelMat = Lit("OutpostInfSteel", new Color(0.45f, 0.48f, 0.52f), 0.50f, 0.65f);
            infPitMat = Lit("OutpostInfPit", new Color(0.36f, 0.22f, 0.14f), 0.22f, 0.08f);
            infGlassMat = Lit("OutpostInfGlass", new Color(0.25f, 0.78f, 0.95f), 0.85f, 0.05f, new Color(0.05f, 0.35f, 0.48f));
            infTrimMat = Lit("OutpostInfTrim", new Color(0.90f, 0.46f, 0.14f), 0.42f, 0.25f, new Color(0.22f, 0.07f, 0.02f));
        }

        static GameObject NewHubRoot(Transform cp)
        {
            EnsureMaterials();
            var go = new GameObject(HubChildName);
            go.transform.SetParent(cp, false);
            go.transform.localPosition = Vector3.zero;
            // The Command Post root is scaled 1.42 and the ship frame is turned/tilted; build in world-upright metres.
            go.transform.rotation = Quaternion.Euler(0f, cp.eulerAngles.y, 0f);
            Vector3 ls = cp.lossyScale;
            go.transform.localScale = new Vector3(
                1f / Mathf.Max(0.05f, Mathf.Abs(ls.x)),
                1f / Mathf.Max(0.05f, Mathf.Abs(ls.y)),
                1f / Mathf.Max(0.05f, Mathf.Abs(ls.z)));
            return go;
        }


        // ---- Blender Mars rover (item 72) ----
        static readonly Vector3 RoverBesideCommandCenter = new Vector3(4.6f, 0f, 0.4f);
        static Mesh roverMesh;
        static Material[] roverMats;
        static readonly string[] RoverSlotPrefixes = { "Hull", "Steel", "Wheel", "Glass", "Trim", "Panel", "Lamp" };

        static Mesh LoadRoverMesh()
        {
            if (roverMesh != null) return roverMesh;
            var src0 = Resources.Load<GameObject>("InflatableBuildings/TT_MarsRover");
            if (src0 == null) return null;
            var filter = src0.GetComponentInChildren<MeshFilter>(true);
            var rend = filter != null ? filter.GetComponent<MeshRenderer>() : null;
            if (filter == null || filter.sharedMesh == null || rend == null || !filter.sharedMesh.isReadable) return null;
            var src = filter.sharedMesh;
            Matrix4x4 m = src0.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var verts = src.vertices;
            var normals = src.normals;
            for (int i = 0; i < verts.Length; i++) verts[i] = m.MultiplyPoint3x4(verts[i]);
            bool hasN = normals != null && normals.Length == verts.Length;
            if (hasN) for (int i = 0; i < normals.Length; i++) normals[i] = m.MultiplyVector(normals[i]).normalized;
            var slots = new System.Collections.Generic.List<int>[RoverSlotPrefixes.Length];
            for (int i = 0; i < slots.Length; i++) slots[i] = new System.Collections.Generic.List<int>();
            var mats = rend.sharedMaterials;
            for (int sub = 0; sub < src.subMeshCount; sub++)
            {
                string n = sub < mats.Length && mats[sub] != null ? mats[sub].name : string.Empty;
                int slot = 1;
                for (int k = 0; k < RoverSlotPrefixes.Length; k++)
                    if (n.StartsWith(RoverSlotPrefixes[k], System.StringComparison.OrdinalIgnoreCase)) { slot = k; break; }
                slots[slot].AddRange(src.GetTriangles(sub));
            }
            var mesh = new Mesh { name = "TT_MarsRover" };
            mesh.vertices = verts;
            if (hasN) mesh.normals = normals;
            var uv = src.uv;
            if (uv != null && uv.Length == verts.Length) mesh.uv = uv;
            mesh.subMeshCount = slots.Length;
            for (int k = 0; k < slots.Length; k++) mesh.SetTriangles(slots[k], k);
            if (!hasN) mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            roverMesh = mesh;
            return mesh;
        }

        /// <summary>Adds the Blender pressurized Mars rover (front = model +Z, yaw turns it). Returns false if the model is missing.</summary>
        static bool AddMarsRover(Transform parent, Vector3 pos, float yaw, bool snapToGround = false)
        {
            var mesh = LoadRoverMesh();
            if (mesh == null) return false;
            if (roverMats == null)
            {
                roverMats = new[]
                {
                    Lit("RoverHull", new Color(0.84f, 0.85f, 0.86f), 0.42f, 0.10f),
                    Lit("RoverSteel", new Color(0.22f, 0.24f, 0.28f), 0.50f, 0.60f),
                    Lit("RoverWheel", new Color(0.08f, 0.08f, 0.09f), 0.25f, 0.00f),
                    Lit("RoverGlass", new Color(0.25f, 0.78f, 0.95f), 0.85f, 0.05f, new Color(0.05f, 0.35f, 0.48f)),
                    Lit("RoverTrim", new Color(0.90f, 0.46f, 0.14f), 0.42f, 0.25f, new Color(0.22f, 0.07f, 0.02f)),
                    Lit("RoverSolar", new Color(0.08f, 0.14f, 0.34f), 0.70f, 0.30f),
                    Lit("RoverLamp", new Color(0.95f, 0.97f, 1.00f), 0.80f, 0.00f, new Color(0.9f, 0.9f, 0.8f)),
                };
            }
            var go = new GameObject("MarsRover");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = roverMats;
            if (snapToGround)
            {
                Vector3 worldPos = go.transform.position;
                float groundY = ColonyTileGrid.SampleGroundY(worldPos);
                Bounds b = mesh.bounds;
                float rx = Mathf.Max(0.4f, b.extents.x * 0.75f);
                float rz = Mathf.Max(0.4f, b.extents.z * 0.75f);
                Quaternion rot = go.transform.rotation;
                Vector3[] corners =
                {
                    rot * new Vector3(-rx, 0f, -rz),
                    rot * new Vector3( rx, 0f, -rz),
                    rot * new Vector3(-rx, 0f,  rz),
                    rot * new Vector3( rx, 0f,  rz),
                };
                for (int i = 0; i < corners.Length; i++)
                    groundY = Mathf.Max(groundY, ColonyTileGrid.SampleGroundY(worldPos + corners[i]));
                worldPos.y = groundY - b.min.y;
                go.transform.position = worldPos;
            }
            return true;
        }

        static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = name;
            var col = g.GetComponent<Collider>();
            if (col != null) Destroy(col);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = rot ?? Quaternion.identity;
            g.transform.localScale = scale;
            var r = g.GetComponent<MeshRenderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return g;
        }

        /// <summary>Compact expedition landing pad: round pad, supply crates, rover, beacon mast.</summary>
        static GameObject BuildLandingPad(Transform cp)
        {
            var root = NewHubRoot(cp);
            var t = root.transform;
            Prim(PrimitiveType.Cylinder, t, "Pad", new Vector3(0f, 0.12f, 0f), new Vector3(7.2f, 0.12f, 7.2f), padMat);
            Prim(PrimitiveType.Cylinder, t, "PadRing", new Vector3(0f, 0.25f, 0f), new Vector3(5.6f, 0.02f, 5.6f), navyMat);
            Prim(PrimitiveType.Cylinder, t, "PadMark", new Vector3(0f, 0.28f, 0f), new Vector3(1.4f, 0.02f, 1.4f), amberMat);
            // Pressurized expedition shelter / supply module
            Prim(PrimitiveType.Cube, t, "SupplyModule", new Vector3(-1.6f, 1.05f, 0.9f), new Vector3(2.6f, 1.5f, 1.8f), hullMat);
            Prim(PrimitiveType.Cube, t, "SupplyStripe", new Vector3(-1.6f, 1.35f, 0.9f), new Vector3(2.66f, 0.22f, 1.86f), navyMat);
            Prim(PrimitiveType.Cube, t, "CrateA", new Vector3(1.9f, 0.65f, 1.4f), new Vector3(1.0f, 0.8f, 1.0f), amberMat);
            Prim(PrimitiveType.Cube, t, "CrateB", new Vector3(2.3f, 0.55f, 0.2f), new Vector3(0.8f, 0.6f, 0.8f), steelMat);
            // Rover: Blender Mars rover (item 72); the old blocky primitives remain only as a fallback.
            if (!AddMarsRover(t, new Vector3(0.6f, 0.27f, -1.9f), 90f))
            {
                Prim(PrimitiveType.Cube, t, "RoverBody", new Vector3(0.6f, 0.85f, -1.9f), new Vector3(2.4f, 0.8f, 1.3f), hullMat);
                Prim(PrimitiveType.Cube, t, "RoverCab", new Vector3(1.2f, 1.45f, -1.9f), new Vector3(1.0f, 0.5f, 1.2f), glassMat);
                for (int i = 0; i < 4; i++)
                {
                    float x = 0.6f + ((i & 1) == 0 ? -0.85f : 0.85f);
                    float z = -1.9f + ((i & 2) == 0 ? -0.75f : 0.75f);
                    Prim(PrimitiveType.Cylinder, t, "RoverWheel", new Vector3(x, 0.45f, z), new Vector3(0.7f, 0.12f, 0.7f), navyMat, Quaternion.Euler(90f, 0f, 0f));
                }
            }
            // Beacon mast
            Prim(PrimitiveType.Cylinder, t, "BeaconMast", new Vector3(-2.6f, 2.2f, -1.8f), new Vector3(0.14f, 2.0f, 0.14f), steelMat);
            Prim(PrimitiveType.Sphere, t, "BeaconLamp", new Vector3(-2.6f, 4.3f, -1.8f), Vector3.one * 0.45f, amberMat);
            return root;
        }

        /// <summary>Orbital-drop Inflatable Mars Command Center (Blender model matching Habitat/ScienceLab softgoods aesthetic).</summary>
        static GameObject BuildCommandCenter(Transform cp)
        {
            var root = NewHubRoot(cp);
            var t = root.transform;

            Mesh mesh = InflatableBuildingMeshes.TryBuild("Command Center");
            if (mesh != null)
            {
                var modelGo = new GameObject("InflatableCommandCenter");
                modelGo.transform.SetParent(t, false);
                modelGo.transform.localPosition = Vector3.zero;
                modelGo.transform.localRotation = Quaternion.identity;
                // Slightly larger than a Habitat Dome (~5.8m wide x 3.8m tall in game units) so it reads as the outpost hub.
                modelGo.transform.localScale = Vector3.one * 1.25f;
                var mf = modelGo.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                var mr = modelGo.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { infHullMat, infSteelMat, infPitMat, infGlassMat, infTrimMat };
                // Parked expedition rover beside the Command Center so deployed outposts keep their rover (item 72).
                AddMarsRover(t, RoverBesideCommandCenter, 90f, snapToGround: true);
                return root;
            }
            return BuildCommandCenterFallback(root, t);
        }

        static GameObject BuildCommandCenterFallback(GameObject root, Transform t)
        {

            // Reinforced foundation pad with navy perimeter ring and amber landing/docking beacons
            Prim(PrimitiveType.Cylinder, t, "PadBase", new Vector3(0f, 0.12f, 0f), new Vector3(9.4f, 0.12f, 9.4f), padMat);
            Prim(PrimitiveType.Cylinder, t, "PadTrim", new Vector3(0f, 0.25f, 0f), new Vector3(8.6f, 0.03f, 8.6f), navyMat);
            Prim(PrimitiveType.Cylinder, t, "PadDeck", new Vector3(0f, 0.29f, 0f), new Vector3(7.9f, 0.03f, 7.9f), steelMat);

            // Main pressurized Command Hall (center)
            Prim(PrimitiveType.Cube, t, "CommandHallLower", new Vector3(0f, 1.25f, 0.1f), new Vector3(4.8f, 1.9f, 3.8f), hullMat);
            Prim(PrimitiveType.Cube, t, "CommandHallNavyBand", new Vector3(0f, 0.72f, 0.1f), new Vector3(4.92f, 0.38f, 3.92f), navyMat);
            Prim(PrimitiveType.Cube, t, "CommandHallUpper", new Vector3(0f, 2.55f, 0.1f), new Vector3(4.2f, 0.85f, 3.2f), hullMat);
            Prim(PrimitiveType.Cube, t, "CommandRoofCap", new Vector3(0f, 3.06f, 0.1f), new Vector3(3.8f, 0.22f, 2.8f), navyMat);

            // Wrap-around lit observation visor windows (front and sides)
            Prim(PrimitiveType.Cube, t, "ObsVisorFront", new Vector3(0f, 1.78f, -1.82f), new Vector3(3.7f, 0.52f, 0.12f), glassMat);
            Prim(PrimitiveType.Cube, t, "ObsFrameFront", new Vector3(0f, 1.78f, -1.78f), new Vector3(3.9f, 0.66f, 0.10f), navyMat);
            Prim(PrimitiveType.Cube, t, "ObsVisorBack", new Vector3(0f, 2.48f, 1.72f), new Vector3(2.8f, 0.42f, 0.10f), glassMat);

            // Front-right Airlock Vestibule + blast door + amber entry light + steps
            Prim(PrimitiveType.Cube, t, "AirlockBody", new Vector3(1.55f, 1.02f, -2.35f), new Vector3(1.75f, 1.45f, 1.25f), hullMat);
            Prim(PrimitiveType.Cube, t, "AirlockRoof", new Vector3(1.55f, 1.80f, -2.35f), new Vector3(1.85f, 0.16f, 1.35f), navyMat);
            Prim(PrimitiveType.Cube, t, "AirlockDoor", new Vector3(1.55f, 0.92f, -2.99f), new Vector3(0.85f, 1.18f, 0.08f), steelMat);
            Prim(PrimitiveType.Cube, t, "AirlockLamp", new Vector3(1.55f, 1.62f, -3.02f), new Vector3(0.55f, 0.14f, 0.10f), amberMat);
            Prim(PrimitiveType.Cube, t, "AirlockStep", new Vector3(1.55f, 0.36f, -3.28f), new Vector3(1.25f, 0.16f, 0.55f), padMat);

            // Left Utility / Hydroponics Annex module with lit viewport and external tanks
            Prim(PrimitiveType.Cube, t, "HydroAnnex", new Vector3(-3.05f, 1.08f, 0.35f), new Vector3(1.75f, 1.55f, 2.65f), hullMat);
            Prim(PrimitiveType.Cube, t, "HydroAnnexBand", new Vector3(-3.05f, 0.65f, 0.35f), new Vector3(1.84f, 0.28f, 2.74f), navyMat);
            Prim(PrimitiveType.Cube, t, "HydroViewport", new Vector3(-3.95f, 1.32f, 0.35f), new Vector3(0.08f, 0.48f, 1.85f), glassMat);
            Prim(PrimitiveType.Cylinder, t, "CoolantTankA", new Vector3(-3.15f, 1.05f, -1.35f), new Vector3(0.58f, 0.72f, 0.58f), steelMat);
            Prim(PrimitiveType.Cylinder, t, "CoolantTankB", new Vector3(-2.35f, 1.05f, -1.35f), new Vector3(0.58f, 0.72f, 0.58f), amberMat);

            // Rear-left angled Solar Array Wing
            Prim(PrimitiveType.Cylinder, t, "SolarPost", new Vector3(-2.3f, 1.05f, 2.75f), new Vector3(0.18f, 0.80f, 0.18f), steelMat);
            Prim(PrimitiveType.Cube, t, "SolarWing", new Vector3(-2.3f, 1.88f, 2.75f), new Vector3(2.8f, 0.09f, 1.45f), navyMat, Quaternion.Euler(24f, 0f, 0f));
            Prim(PrimitiveType.Cube, t, "SolarTrim", new Vector3(-2.3f, 1.85f, 2.75f), new Vector3(2.92f, 0.06f, 1.56f), steelMat, Quaternion.Euler(24f, 0f, 0f));

            // Rooftop HVAC & power distributor
            Prim(PrimitiveType.Cube, t, "HvacUnit", new Vector3(-0.9f, 3.34f, 0.35f), new Vector3(1.1f, 0.36f, 0.95f), steelMat);
            Prim(PrimitiveType.Cube, t, "BatteryBank", new Vector3(0.85f, 3.32f, 0.45f), new Vector3(1.05f, 0.32f, 0.85f), amberMat);

            // Right-rear Comms Tower, angled dish & glowing beacon
            Prim(PrimitiveType.Cube, t, "CommsPlinth", new Vector3(2.95f, 0.75f, 1.55f), new Vector3(1.15f, 0.95f, 1.15f), steelMat);
            Prim(PrimitiveType.Cylinder, t, "CommsMast", new Vector3(2.95f, 3.45f, 1.55f), new Vector3(0.16f, 2.45f, 0.16f), steelMat);
            Prim(PrimitiveType.Cylinder, t, "CommsDish", new Vector3(2.95f, 5.15f, 1.55f), new Vector3(1.35f, 0.16f, 1.35f), navyMat, Quaternion.Euler(28f, -30f, 0f));
            Prim(PrimitiveType.Sphere, t, "CommsFeed", new Vector3(2.95f, 5.38f, 1.55f), Vector3.one * 0.28f, hullMat);
            Prim(PrimitiveType.Sphere, t, "BeaconLamp", new Vector3(2.95f, 6.02f, 1.55f), Vector3.one * 0.34f, amberMat);

            // Four perimeter pad amber beacons
            for (int i = 0; i < 4; i++)
            {
                float ang = (45f + i * 90f) * Mathf.Deg2Rad;
                Prim(PrimitiveType.Sphere, t, "PadBeacon" + i,
                    new Vector3(Mathf.Cos(ang) * 4.15f, 0.42f, Mathf.Sin(ang) * 4.15f),
                    Vector3.one * 0.22f, amberMat);
            }
            return root;
        }
    }
}

