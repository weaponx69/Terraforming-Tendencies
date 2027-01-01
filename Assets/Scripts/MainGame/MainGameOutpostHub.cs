using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Utilities;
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

        /// <summary>Fix #4 (2026-12-19): the drawn outpost hub (landing pad / Command Center), its seated base height and its
        /// footprint radius, so ground power cords can anchor at the hub base instead of the hidden Starship hull / pad.</summary>
        public static bool TryGetHubFootprint(out Vector3 center, out float baseY, out float radius)
        {
            center = Vector3.zero; baseY = 0f; radius = 0f;
            if (!IsOutpost) return false;
            var cp = StarshipCommandPostMesh.FindCommandPost();
            var hub = cp != null ? cp.Find("OutpostHubVisual") : null;
            if (hub == null || !hub.gameObject.activeInHierarchy) return false;
            center = hub.position;
            baseY = hub.position.y;
            radius = CommandCenterBuilt ? 5.0f : 3.6f;
            return true;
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
        int shownEra = -1;
        bool shownRover;
        bool shownPressurized;
        float nextLook;
        // Previous hub visuals/colliders are destroyed and rebuilt on swap rather than hidden.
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

        void OnDisable() { DestroyHub(cp); if (prompt != null) { Destroy(prompt); prompt = null; } }

        void LateUpdate() => Tick();

        void Tick()
        {
            if (!MainGameController.IsActive) { DestroyHub(cp); cp = null; return; }
            if (cp == null)
            {
                if (Time.unscaledTime < nextLook) return;
                nextLook = Time.unscaledTime + 0.5f;
                cp = StarshipCommandPostMesh.FindCommandPost();
                if (cp == null) return;
                hub = null;
                shownState = -1;
            }
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (!MainGameOutpostHub.IsOutpost)
            {
                // Home Camp: destroy any outpost hub and ensure the Starship is built (unless retired to Era HQ).
                if (hub != null || cp.Find(HubChildName) != null)
                    DestroyHub(cp);
                RestoreHomeDressing(cp);
                UpdateCommandCenterPrompt(false);
                if (!MainGameStarshipRetirement.ShouldRetireStarship(colony) && !StarshipCommandPostMesh.HasSeatedShip(cp))
                {
                    DestroyNamedChild(cp, MainGameStarshipRetirement.HqName);
                    StarshipCommandPostMesh.RebuildStarship(cp);
                    MainGameStarshipInterior.ResetEnsureCooldown();
                    MainGameRegolithBurialVisuals.RequestRefresh();
                }
                return;
            }

            // Outpost Camp: destroy Starship (and any retired Home HQ) before placing the active outpost hub.
            if (UI.MainGameShipView3D.IsOpen) UI.MainGameShipView3D.Close();
            StarshipCommandPostMesh.DestroyStarship(cp);
            DestroyNamedChild(cp, MainGameStarshipRetirement.HqName);
            // The Starship's HESCO gabion ring and floodlight poles are its own pad dressing; remove them with the ship.
            DestroyNamedChild(cp, ColonyBuildingFmvVisuals.DressingName);

            int want = MainGameOutpostHub.CommandCenterBuilt ? 1 : 0;
            int wantEra = MainGameStarshipRetirement.ComputeVisualEra(colony);
            bool wantRover = CampHasFlatbed();
            bool wantPressurized = CampHasPressurizedRover();
            if (hub != null && (wantRover != shownRover || wantPressurized != shownPressurized || (want == 1 && wantEra != shownEra)))
            {
                hub.SetActive(false);
                Destroy(hub);
                hub = null;
                shownState = -1;
            }
            if (hub == null)
            {
                var existing = cp.Find(HubChildName);
                if (existing != null && existing.gameObject.activeSelf) hub = existing.gameObject;
            }
            if (hub == null || shownState != want)
            {
                if (hub != null) { hub.SetActive(false); Destroy(hub); }
                hub = want == 1 ? BuildCommandCenter(cp, wantEra) : BuildLandingPad(cp);
                shownState = want;
                shownEra = wantEra;
                shownRover = wantRover;
                shownPressurized = wantPressurized;
                seatedTop = float.NaN;
                seatedBottom = float.NaN;
            }
            if (hub != null && !hub.activeSelf) hub.SetActive(true);
            SeatHubOnTerrain(hub, want == 1);
            // HGW-419: a founded outpost with only its landing pad must tell the player how to get a Command Center.
            UpdateCommandCenterPrompt(hub != null && want == 0 && !MainGameOutpostHub.CommandCenterBuilt);
        }

        // HGW-419: pulsing amber beacon ring around the Outpost Landing Pad + world-space cue badge above it.
        const string PromptName = "OutpostCommandCenterPrompt";
        GameObject prompt;
        LineRenderer promptRing;
        Transform promptBadge;
        TMPro.TextMeshPro promptText;
        Material promptRingMat;

        void UpdateCommandCenterPrompt(bool show)
        {
            if (show && (UI.MainGamePlanetMapUI.IsShowing || UI.MainMenuUI.IsOpen || UI.PauseMenuUI.IsOpen)) show = false;
            if (!show)
            {
                if (prompt != null && prompt.activeSelf) prompt.SetActive(false);
                return;
            }
            if (hub == null) return;
            if (prompt == null)
            {
                prompt = new GameObject(PromptName);
                var ringGo = new GameObject("BeaconRing");
                ringGo.transform.SetParent(prompt.transform, false);
                promptRing = ringGo.AddComponent<LineRenderer>();
                const int seg = 72;
                promptRing.useWorldSpace = false;
                promptRing.loop = true;
                promptRing.positionCount = seg;
                for (int k = 0; k < seg; k++)
                {
                    float a = k / (float)seg * Mathf.PI * 2f;
                    promptRing.SetPosition(k, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
                }
                var sh = Shader.Find("HDRP/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
                promptRingMat = sh != null ? new Material(sh) : TTShader.CreateLit("OutpostPromptRing");
                promptRingMat.name = "OutpostPromptRing";
                promptRing.sharedMaterial = promptRingMat;
                promptRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                promptRing.receiveShadows = false;

                var badge = new GameObject("CueBadge");
                badge.transform.SetParent(prompt.transform, false);
                promptBadge = badge.transform;
                var bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
                bg.name = "BadgeBack";
                Destroy(bg.GetComponent<Collider>());
                bg.transform.SetParent(badge.transform, false);
                bg.transform.localScale = new Vector3(15.5f, 2.3f, 1f);
                var bgMat = sh != null ? new Material(sh) : TTShader.CreateLit("OutpostPromptBadge");
                var navy = new Color(0.04f, 0.08f, 0.18f, 0.92f);
                if (bgMat.HasProperty("_UnlitColor")) bgMat.SetColor("_UnlitColor", navy);
                if (bgMat.HasProperty("_BaseColor")) bgMat.SetColor("_BaseColor", navy);
                if (bgMat.HasProperty("_SurfaceType")) bgMat.SetFloat("_SurfaceType", 1f);
                bgMat.SetOverrideTag("RenderType", "Transparent");
                bgMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                bgMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                bgMat.SetInt("_ZWrite", 0);
                bgMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                bgMat.renderQueue = 3000;
                bg.GetComponent<Renderer>().sharedMaterial = bgMat;
                bg.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                var txt = new GameObject("BadgeText");
                txt.transform.SetParent(badge.transform, false);
                txt.transform.localPosition = new Vector3(0f, 0f, -0.05f);
                promptText = txt.AddComponent<TMPro.TextMeshPro>();
                promptText.text = "<b>Right-click the Landing Pad to build your Command Center</b>";
                promptText.fontSize = 9f;
                promptText.alignment = TMPro.TextAlignmentOptions.Center;
                promptText.color = new Color(1f, 0.84f, 0.42f, 1f);
                promptText.rectTransform.sizeDelta = new Vector2(15f, 2.2f);
                var bb = MainGameBillboardLabel.Ensure(badge);
                bb.AnchorToGround = false;
                bb.SetReadability(60f, 1.0f, 1.6f, 3f);
            }
            if (!prompt.activeSelf) prompt.SetActive(true);

            Transform h = hub.transform;
            Vector3 c = h.position;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f);
            float radius = 5.6f + 0.35f * pulse;
            promptRing.transform.position = new Vector3(c.x, c.y + 0.35f, c.z);
            promptRing.transform.localScale = new Vector3(radius, 1f, radius);
            promptRing.startWidth = promptRing.endWidth = 0.28f + 0.14f * pulse;
            Color amber = new Color(1f, 0.66f + 0.2f * pulse, 0.12f, 1f);
            if (promptRingMat.HasProperty("_UnlitColor")) promptRingMat.SetColor("_UnlitColor", amber);
            if (promptRingMat.HasProperty("_BaseColor")) promptRingMat.SetColor("_BaseColor", amber);
            promptBadge.position = new Vector3(c.x, c.y + 7.2f, c.z);
        }

        // Fix #2 (2026-12-19): after the Martian terrain upgrade the outpost hub (landing pad / Inflatable Command Center) kept
        // the Command Post root height, so ridges of the new relief rose through the pad, buried its edges and the parked rover,
        // and the raised PlanetCollision took right-clicks meant for the hub. Seat the hub on the HIGHEST bare terrain under its
        // footprint (+ clearance), fill the gap down to the lowest ground with a foundation skirt, and give the hub its own
        // click collider that stands above the surface.
        const string HubClickName = "OutpostHubClick";
        const string HubSkirtName = "OutpostHubFoundation";
        const float HubClearance = 0.06f;
        float nextSeat;
        float seatedTop = float.NaN, seatedBottom = float.NaN;

        void SeatHubOnTerrain(GameObject hubGo, bool commandCenter)
        {
            if (hubGo == null) return;
            Transform t = hubGo.transform;
            if (Time.unscaledTime >= nextSeat || float.IsNaN(seatedTop))
            {
                nextSeat = Time.unscaledTime + 0.5f;
                // Base height: the Command Post root (hub local y = 0 before seating).
                Vector3 basePos = t.parent != null ? t.parent.position : t.position;
                float radius = commandCenter ? 5.0f : 3.8f;
                float hi = ColonyTileGrid.SampleTerrainY(basePos), lo = hi;
                for (int ring = 1; ring <= 2; ring++)
                {
                    float rr = radius * ring / 2f;
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * Mathf.PI / 6f;
                        float g = ColonyTileGrid.SampleTerrainY(basePos + new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr));
                        hi = Mathf.Max(hi, g);
                        lo = Mathf.Min(lo, g);
                    }
                }
                seatedTop = hi + HubClearance;
                seatedBottom = lo;
            }
            Vector3 wp = t.position;
            if (Mathf.Abs(wp.y - seatedTop) > 0.005f)
            {
                wp.y = seatedTop;
                t.position = wp;
                MainGameHopperCampVisual.Refresh();
            }
            EnsureHubSkirt(t, seatedTop, seatedBottom, commandCenter);
            // HGW-253: parked flatbed beside the Command Center stands wholly outside the raised pad / foundation skirt,
            // on the bare terrain, tilted to the slope so all six wheels touch. On the unbuilt landing pad it stays on the deck.
            {
                // HGW-254: parked Blender pressurized rover (TT_MarsRover), restored beside the outpost hub.
                var pressurized = t.Find(MainGamePressurizedRoverMesh.ParkedName);
                var rover = t.Find("CargoRover");
                if (rover != null)
                {
                    if (commandCenter)
                        CargoRoverVehicleMesh.SeatOutpostCommandCenterRover(rover, t, CargoRoverVehicleMesh.OutpostCommandCenterSkirtRadius);
                    else
                        CargoRoverVehicleMesh.SeatOutpostLandingPadRover(rover, pressurized != null);
                }
                if (pressurized != null)
                {
                    if (commandCenter)
                        MainGamePressurizedRoverMesh.SeatOutpostCommandCenter(pressurized, t);
                    else
                        MainGamePressurizedRoverMesh.SeatOutpostLandingPad(pressurized);
                }
            }
            EnsureHubClickCollider(t, commandCenter);
        }

        void EnsureHubSkirt(Transform t, float top, float bottom, bool commandCenter)
        {
            float depth = Mathf.Max(0f, top - bottom) + 0.35f;
            var skirt = t.Find(HubSkirtName);
            if (skirt == null)
            {
                var g = Prim(PrimitiveType.Cylinder, t, HubSkirtName, Vector3.zero, Vector3.one, padMat);
                skirt = g.transform;
            }
            float r = (commandCenter ? 5.0f : 3.7f) * 2f;
            // Cylinder primitive is 2 units tall: centre it so its top sits just under the pad base (local y 0).
            skirt.localScale = new Vector3(r, depth * 0.5f, r);
            skirt.localPosition = new Vector3(0f, -depth * 0.5f - 0.01f, 0f);
        }

        void EnsureHubClickCollider(Transform t, bool commandCenter)
        {
            var c = t.Find(HubClickName);
            if (c == null)
            {
                var go = new GameObject(HubClickName);
                go.transform.SetParent(t, false);
                go.layer = cp != null ? cp.gameObject.layer : go.layer;
                c = go.transform;
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = false;
            }
            var bc = c.GetComponent<BoxCollider>();
            float w = commandCenter ? 9.0f : 7.4f;
            float h = commandCenter ? 4.6f : 3.2f;
            if (bc != null) { bc.center = new Vector3(0f, h * 0.5f + 0.05f, 0f); bc.size = new Vector3(w, h, w); }
        }

        void DestroyHub(Transform root)
        {
            if (hub != null)
            {
                hub.SetActive(false);
                Destroy(hub);
                hub = null;
            }
            DestroyNamedChild(root, HubChildName);
            shownState = -1;
            shownEra = -1;
            seatedTop = float.NaN;
            seatedBottom = float.NaN;
        }

        /// <summary>Home Camp: put back the Starship pad dressing (HESCO ring, floodlight poles) if an outpost visit removed it.</summary>
        static void RestoreHomeDressing(Transform cp)
        {
            if (cp == null) return;
            var d = cp.Find(ColonyBuildingFmvVisuals.DressingName);
            if (d != null && d.gameObject.activeSelf) return;
            ColonyBuildingFmvVisuals.ApplyToStarship(cp);
        }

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

        static Material Lit(string name, Color c, float smooth = 0.3f, float metallic = 0f, Color? emission = null)
        {
            var m = GameDevTV.RTS.Utilities.TTShader.CreateLit(name);
            if (m == null) return null;
            m.enableInstancing = false;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (emission.HasValue && emission.Value.maxColorComponent > 0.001f && m.HasProperty("_EmissiveColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissiveColor", emission.Value);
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


        // Procedural autonomous cargo flatbed rover (parked when the colony owns a flatbed).
        static readonly Vector3 RoverBesideCommandCenter = CargoRoverVehicleMesh.OutpostRoverBesideCommandCenter;
        static readonly Vector3 RoverOnLandingPad = CargoRoverVehicleMesh.OutpostRoverOnLandingPad;

        static bool CampHasFlatbed()
        {
            var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            return c != null && c.HasFlatbed;
        }

        // HGW-254: vehicles are colony-wide (MainGameColony.HasRover / HasFlatbed / HasHopper), so a rover bought at Home Camp
        // shows at every outpost, North Pole included.
        static bool CampHasPressurizedRover()
        {
            var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            return c != null && c.HasRover;
        }

        static bool AddParkedCargoRover(Transform parent, Vector3 pos, float yaw, bool snapToGround = false)
        {
            if (!CampHasFlatbed()) return false;
            CargoRoverVehicleMesh.Spawn(parent, pos, yaw, snapToGround);
            return true;
        }

        /// <summary>HGW-254: the Blender pressurized Mars rover parked at the outpost (item 72), removed by PR #7.</summary>
        static void AddParkedPressurizedRover(Transform parent, bool landingPad)
        {
            if (!CampHasPressurizedRover()) return;
            var go = MainGamePressurizedRoverMesh.Spawn(parent, MainGamePressurizedRoverMesh.ParkedName);
            if (go == null) return;
            if (landingPad)
            {
                go.transform.localPosition = MainGamePressurizedRoverMesh.LandingPadAlone;
                go.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            }
            else
            {
                go.transform.localPosition = MainGamePressurizedRoverMesh.BesideCommandCenter;
                go.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            }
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
            // The custom PBR launchpad hub is the whole outpost pad. It used to be spawned at 0.44 on top of a
            // primitive cylinder pad, which read as a miniature pad stacked inside a big concrete disc.
            var airlock = MarsCustomBuildingLibrary.SpawnModel(t, "shared_launchpad_airlock_hub", Vector3.zero, 25f, 1.0f, "LaunchpadAirlockHub");
            if (airlock == null)
            {
                Prim(PrimitiveType.Cylinder, t, "Pad", new Vector3(0f, 0.12f, 0f), new Vector3(7.2f, 0.12f, 7.2f), padMat);
                Prim(PrimitiveType.Cylinder, t, "PadRing", new Vector3(0f, 0.25f, 0f), new Vector3(5.6f, 0.02f, 5.6f), navyMat);
                Prim(PrimitiveType.Cylinder, t, "PadMark", new Vector3(0f, 0.28f, 0f), new Vector3(1.4f, 0.02f, 1.4f), amberMat);
                Prim(PrimitiveType.Cube, t, "SupplyModule", new Vector3(-1.6f, 1.05f, 0.9f), new Vector3(2.6f, 1.5f, 1.8f), hullMat);
            }
            AddParkedCargoRover(t, RoverOnLandingPad, 90f, snapToGround: false);
            AddParkedPressurizedRover(t, landingPad: true);
            return root;
        }

        /// <summary>Orbital-drop Inflatable Mars Command Center (Blender model matching Habitat/ScienceLab softgoods aesthetic).</summary>
        static GameObject BuildCommandCenter(Transform cp, int era)
        {
            var root = NewHubRoot(cp);
            var t = root.transform;

            // Era-appropriate custom HDRP PBR Command HQ (age1..age5_command_hq)
            var hq = MarsCustomBuildingLibrary.SpawnHq(era, t);
            if (hq != null)
            {
                hq.transform.localPosition = Vector3.zero;
                hq.transform.localRotation = Quaternion.identity;
                hq.transform.localScale = Vector3.one * 0.80f;
                AddParkedCargoRover(t, RoverBesideCommandCenter, 90f, snapToGround: true);
                AddParkedPressurizedRover(t, landingPad: false);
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

    /// <summary>
    /// HGW-254 (Brian 2026-12-19: "I bought it. I want it back at the N Pole camp."): the Blender pressurized Mars rover
    /// (Resources/InflatableBuildings/TT_MarsRover, item 72) parked at camps. PR #7 had replaced it with the cargo flatbed.
    /// Outposts: on the landing pad deck (before the Command Center) or on the bare terrain outside the Command Center, on the
    /// side opposite the parked flatbed, tilted to the slope. Home Camp: parked by MainGameCargoRoverParkedVisual.
    /// </summary>
    public static class MainGamePressurizedRoverMesh
    {
        public const string ParkedName = "MarsRover";
        public const string HomeParkedName = "HomeParkedPressurizedRover";
        /// <summary>Model size in game units: 1.98 wide (X) x 2.85 long (Z) x 2.16 tall, pivot at wheel contact.</summary>
        public const float HalfWidth = 0.99f;
        public const float HalfLength = 1.43f;

        // Landing pad (hub local): the original item 72 spot when it is the only rover; moved toward the beacon side when the
        // flatbed also parks on the pad at (0.6, 0.27, -1.9).
        public static readonly Vector3 LandingPadAlone = new Vector3(0.6f, 0.27f, -1.9f);
        /// <summary>Landing pad: where the cargo flatbed parks when the pressurized rover is on the pad too.</summary>
        public static readonly Vector3 FlatbedLandingPadWithRover = new Vector3(-2.1f, 0.27f, -0.7f);
        /// <summary>Command Center: hub-local direction of the parking spot (opposite the flatbed side at ~(4.6, 0.4)).</summary>
        public static readonly Vector3 BesideCommandCenter = new Vector3(-4.6f, 0f, -0.4f);
        /// <summary>Clear radius around the Command Center hub: the inflatable Command Center (scaled 1.25) reaches about
        /// 6.1-6.9 units on this side, past the 5.0 foundation skirt.</summary>
        public const float CommandCenterClearRadius = 7.1f;
        const float ParkGap = 0.3f;

        static Mesh mesh;
        static Material[] mats;
        static readonly string[] SlotPrefixes = { "Hull", "Steel", "Wheel", "Glass", "Trim", "Panel", "Lamp" };
        public static Mesh Mesh => LoadMesh();

        static Mesh LoadMesh()
        {
            if (mesh != null) return mesh;
            var src0 = Resources.Load<GameObject>("InflatableBuildings/TT_MarsRover");
            if (src0 == null) return null;
            var filter = src0.GetComponentInChildren<MeshFilter>(true);
            var rend = filter != null ? filter.GetComponent<MeshRenderer>() : null;
            if (filter == null || filter.sharedMesh == null || rend == null || !filter.sharedMesh.isReadable) return null;
            var src = filter.sharedMesh;
            Matrix4x4 m = src0.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var verts = src.vertices;
            var normals = src.normals;
            for (int v = 0; v < verts.Length; v++) verts[v] = m.MultiplyPoint3x4(verts[v]);
            bool hasN = normals != null && normals.Length == verts.Length;
            if (hasN) for (int v = 0; v < normals.Length; v++) normals[v] = m.MultiplyVector(normals[v]).normalized;
            var slots = new System.Collections.Generic.List<int>[SlotPrefixes.Length];
            for (int s = 0; s < slots.Length; s++) slots[s] = new System.Collections.Generic.List<int>();
            var srcMats = rend.sharedMaterials;
            for (int sub = 0; sub < src.subMeshCount; sub++)
            {
                string n = sub < srcMats.Length && srcMats[sub] != null ? srcMats[sub].name : string.Empty;
                int slot = 1;
                for (int k = 0; k < SlotPrefixes.Length; k++)
                    if (n.StartsWith(SlotPrefixes[k], System.StringComparison.OrdinalIgnoreCase)) { slot = k; break; }
                slots[slot].AddRange(src.GetTriangles(sub));
            }
            var built = new Mesh { name = "TT_MarsRover" };
            built.vertices = verts;
            if (hasN) built.normals = normals;
            var uv = src.uv;
            if (uv != null && uv.Length == verts.Length) built.uv = uv;
            built.subMeshCount = slots.Length;
            for (int k = 0; k < slots.Length; k++) built.SetTriangles(slots[k], k);
            if (!hasN) built.RecalculateNormals();
            built.RecalculateBounds();
            mesh = built;
            return mesh;
        }


        static Material Lit(string name, Color c, float smooth, float metallic, Color? emission = null)
        {
            var m = GameDevTV.RTS.Utilities.TTShader.CreateLit(name);
            if (m == null) return null;
            m.enableInstancing = false;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (emission.HasValue && emission.Value.maxColorComponent > 0.001f && m.HasProperty("_EmissiveColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissiveColor", emission.Value);
            }
            return m;
        }

        public static Material[] Materials
        {
            get
            {
                if (mats != null && mats[0] != null) return mats;
                mats = new[]
                {
                    Lit("RoverHull", new Color(0.84f, 0.85f, 0.86f), 0.42f, 0.10f),
                    Lit("RoverSteel", new Color(0.22f, 0.24f, 0.28f), 0.50f, 0.60f),
                    Lit("RoverWheel", new Color(0.08f, 0.08f, 0.09f), 0.25f, 0.00f),
                    Lit("RoverGlass", new Color(0.25f, 0.78f, 0.95f), 0.85f, 0.05f, new Color(0.05f, 0.35f, 0.48f)),
                    Lit("RoverTrim", new Color(0.90f, 0.46f, 0.14f), 0.42f, 0.25f, new Color(0.22f, 0.07f, 0.02f)),
                    Lit("RoverSolar", new Color(0.08f, 0.14f, 0.34f), 0.70f, 0.30f),
                    Lit("RoverLamp", new Color(0.95f, 0.97f, 1.00f), 0.80f, 0.00f, new Color(0.9f, 0.9f, 0.8f)),
                };
                return mats;
            }
        }

        /// <summary>Creates a parked pressurized rover (scale 1, pivot at wheel contact). Null if the model is missing.</summary>
        public static GameObject Spawn(Transform parent, string name)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            var m = Mesh;
            if (m == null) { UnityEngine.Object.Destroy(go); return null; }
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterials = Materials;
            return go;
        }

        static Vector3[] WheelContacts()
        {
            return new[]
            {
                new Vector3(-0.85f, 0f, 1.2f), new Vector3(0.85f, 0f, 1.2f),
                new Vector3(-0.85f, 0f, 0f), new Vector3(0.85f, 0f, 0f),
                new Vector3(-0.85f, 0f, -1.2f), new Vector3(0.85f, 0f, -1.2f),
            };
        }

        /// <summary>Unbuilt outpost landing pad: level on the pad deck, at the solo spot or beside the flatbed.</summary>
        public static void SeatOutpostLandingPad(Transform rover)
        {
            if (rover == null) return;
            Vector3 want = LandingPadAlone;
            if ((rover.localPosition - want).sqrMagnitude > 0.000004f) rover.localPosition = want;
            Quaternion q = Quaternion.Euler(0f, 90f, 0f);
            if (Quaternion.Angle(rover.localRotation, q) > 0.1f) rover.localRotation = q;
        }

        /// <summary>Command Center: wholly outside the Command Center body on the side opposite the flatbed, nose outward,
        /// pitched / rolled to the bare terrain so all six wheels touch.</summary>
        public static void SeatOutpostCommandCenter(Transform rover, Transform hub)
        {
            if (rover == null || hub == null) return;
            Quaternion hubYaw = Quaternion.Euler(0f, hub.eulerAngles.y, 0f);
            Vector3 dir = hubYaw * BesideCommandCenter.normalized; dir.y = 0f; dir.Normalize();
            Quaternion yawRot = Quaternion.LookRotation(dir, Vector3.up);
            Vector3 hc = hub.position;
            float clearRadius = CommandCenterClearRadius;
            float dist = clearRadius + ParkGap + HalfLength;
            Vector3[] contacts = WheelContacts();
            for (int it = 0; it < 6; it++)
            {
                Vector3 c = hc + dir * dist;
                float worst = 0f;
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 wp = c + yawRot * new Vector3(sx * HalfWidth, 0f, sz * HalfLength);
                        float rr = Mathf.Sqrt((wp.x - hc.x) * (wp.x - hc.x) + (wp.z - hc.z) * (wp.z - hc.z));
                        if (rr < clearRadius) worst = Mathf.Max(worst, clearRadius - rr);
                    }
                if (worst <= 0.001f) break;
                dist += worst + 0.02f;
            }
            Vector3 centre = hc + dir * dist;
            float front = 0f, rear = 0f, left = 0f, right = 0f;
            int nf = 0, nr = 0, nl = 0, nrt = 0;
            foreach (var lp in contacts)
            {
                Vector3 wp = centre + yawRot * lp;
                float h = ColonyTileGrid.SampleTerrainY(wp);
                if (lp.z > 0.1f) { front += h; nf++; } else if (lp.z < -0.1f) { rear += h; nr++; }
                if (lp.x < 0f) { left += h; nl++; } else { right += h; nrt++; }
            }
            front /= Mathf.Max(1, nf); rear /= Mathf.Max(1, nr); left /= Mathf.Max(1, nl); right /= Mathf.Max(1, nrt);
            float pitch = -Mathf.Atan2(front - rear, 2.4f) * Mathf.Rad2Deg;
            float roll = Mathf.Atan2(right - left, 1.7f) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(pitch, -20f, 20f);
            roll = Mathf.Clamp(roll, -20f, 20f);
            Quaternion rot = yawRot * Quaternion.Euler(pitch, 0f, roll);
            float y = float.NegativeInfinity;
            foreach (var lp in contacts)
            {
                Vector3 wp = centre + rot * lp;
                float g = ColonyTileGrid.SampleTerrainY(new Vector3(wp.x, 0f, wp.z));
                y = Mathf.Max(y, g - (wp.y - centre.y));
            }
            rover.SetPositionAndRotation(new Vector3(centre.x, y, centre.z), rot);
        }

        /// <summary>Home Camp: sit level on the ground / Starship pad under the wheels.</summary>
        public static void SeatHome(Transform rover, float yawDegrees)
        {
            if (rover == null) return;
            Vector3 p = rover.position;
            Quaternion yawRot = Quaternion.Euler(0f, yawDegrees, 0f);
            float y = ColonyTileGrid.SampleGroundY(p);
            foreach (var lp in WheelContacts())
            {
                Vector3 wp = p + yawRot * lp;
                y = Mathf.Max(y, ColonyTileGrid.SampleGroundY(new Vector3(wp.x, 0f, wp.z)));
            }
            rover.SetPositionAndRotation(new Vector3(p.x, y, p.z), yawRot);
        }
    }
}
