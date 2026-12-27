using System;
using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Utilities;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>Fix #9 (Brian 2026-12-19): which transport brought a supply convoy or crew transfer in.</summary>
    public enum MainGameArrivalTransport { Hopper, PressurizedRover, AutonomousFlatbed, MarsRail }

    /// <summary>Fix #9: one arrival at a camp (supply convoy or requested crew), raised by MainGameColony.</summary>
    public struct MainGameCampArrival
    {
        public int DestinationCampIndex;
        public MainGameArrivalTransport Transport;
        public bool IsCrew;
        public string Label;
    }

    public sealed partial class MainGameColony
    {
        /// <summary>Fix #9: raised whenever a supply convoy or crew transfer is delivered (any camp). Visual only.</summary>
        public static event Action<MainGameCampArrival> CampArrival;

        static MainGameArrivalTransport ArrivalTransportOf(MainGameVehicle vehicle, bool byRail)
        {
            if (byRail) return MainGameArrivalTransport.MarsRail;
            return vehicle switch
            {
                MainGameVehicle.Hopper => MainGameArrivalTransport.Hopper,
                MainGameVehicle.PressurizedRover => MainGameArrivalTransport.PressurizedRover,
                _ => MainGameArrivalTransport.AutonomousFlatbed
            };
        }

        void RaiseSupplyArrival(MainGameSupplyConvoy cv)
        {
            if (cv == null || !Application.isPlaying) return;
            try
            {
                CampArrival?.Invoke(new MainGameCampArrival
                {
                    DestinationCampIndex = cv.ToCamp,
                    Transport = ArrivalTransportOf(cv.Vehicle, cv.ByRail),
                    IsCrew = false,
                    Label = $"+{cv.CargoSummary} via {cv.TransportName}"
                });
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        void RaiseCrewArrival(MainGameCrewTransfer t)
        {
            if (t == null || !Application.isPlaying) return;
            try
            {
                CampArrival?.Invoke(new MainGameCampArrival
                {
                    DestinationCampIndex = t.ToCamp,
                    Transport = ArrivalTransportOf(t.Vehicle, t.ByRail),
                    IsCrew = true,
                    Label = $"{t.Who} by {t.TransportName}"
                });
            }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    /// <summary>
    /// Fix #9 (Brian 2026-12-19): 3D arrival animation when a supply convoy or requested crew reaches the camp the player
    /// is looking at. Hopper: descends from ~50 m with a methalox exhaust glow, kicks up dust on touchdown, unloads for
    /// ~3.5 s, lifts off and cleans up. Pressurized Rover / Cargo Flatbed: drives in from ~40 m out hugging the terrain,
    /// unloads, drives back out. Mars Rail: cyan arrival pulse at the hub edge. Cosmetic only; nothing is saved.
    /// </summary>
    public sealed class MainGameConvoyArrivalVisual : MonoBehaviour
    {
        const float U = 0.4f;                 // game units per metre
        const float HopperStartHeight = 52f * U;
        const float RoverApproach = 40f * U;
        const float UnloadSeconds = 3.5f;
        const float MaxStep = 1f / 30f;       // never jump more than one 30 fps step, whatever the time scale
        const int MaxQueued = 3;

        static MainGameConvoyArrivalVisual instance;
        readonly Queue<MainGameCampArrival> queue = new();
        Arrival active;
        int activeCamp = int.MinValue;
        int serial;

        static Material exhaustMat, dustMat, pulseMat;
        static Mesh roverMesh;
        static Material[] roverMats;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("MainGameConvoyArrivalVisual");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameConvoyArrivalVisual>();
        }

        void OnEnable()
        {
            MainGameColony.CampArrival += OnArrival;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDisable()
        {
            MainGameColony.CampArrival -= OnArrival;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        void OnSceneLoaded(Scene s, LoadSceneMode mode) => ClearAll();

        void OnArrival(MainGameCampArrival a)
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (!MainGameController.IsActive || col == null) return;
            if (a.DestinationCampIndex != col.ActiveCampIndex) return; // only animate the camp on screen
            if (queue.Count >= MaxQueued) return;
            queue.Enqueue(a);
        }

        void ClearAll()
        {
            queue.Clear();
            if (active != null) { active.Destroy(); active = null; }
        }

        void Update()
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (!MainGameController.IsActive || col == null)
            {
                ClearAll();
                activeCamp = int.MinValue;
                return;
            }
            if (col.ActiveCampIndex != activeCamp)
            {
                bool first = activeCamp == int.MinValue;
                activeCamp = col.ActiveCampIndex;
                if (!first) ClearAll(); // camp switch: drop anything from the camp we left
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, MaxStep);
            if (active != null)
            {
                bool done;
                try { done = active.Tick(dt); }
                catch (Exception e) { Debug.LogException(e); done = true; }
                if (done) { active.Destroy(); active = null; }
                return;
            }
            if (queue.Count == 0) return;
            var cp = StarshipCommandPostMesh.FindCommandPost();
            if (cp == null) return;
            var next = queue.Dequeue();
            try { active = Arrival.Create(next, cp, ++serial); }
            catch (Exception e) { Debug.LogException(e); active = null; }
        }

        // ------------------------------------------------------------------ ground helpers

        static bool Outpost => MainGameOutpostHub.IsOutpost;

        /// <summary>Footing height at a world point: bare terrain at outposts (the Starship pad there is hidden), ground at Home Base;
        /// never below the seated outpost hub base when standing inside its foundation skirt.</summary>
        static float FootingY(Vector3 world, Vector3 hubCenter, float hubBaseY, float hubRadius, bool haveHub)
        {
            float y = Outpost ? ColonyTileGrid.SampleTerrainY(world) : ColonyTileGrid.SampleGroundY(world);
            if (haveHub)
            {
                float dx = world.x - hubCenter.x, dz = world.z - hubCenter.z;
                if (dx * dx + dz * dz < (hubRadius + 1.2f) * (hubRadius + 1.2f)) y = Mathf.Max(y, hubBaseY);
            }
            return y;
        }

        // ------------------------------------------------------------------ one arrival

        sealed class Arrival
        {
            enum Phase { In, Unload, Out, Done }
            MainGameCampArrival info;
            GameObject root;
            Transform body;
            Phase phase;
            float t;
            Vector3 hubCenter, stop;
            float hubBaseY, hubRadius;
            bool haveHub;
            Vector3 outDir;
            // hopper
            Transform exhaust;
            float groundY, footOffset;
            bool dustDone;
            // rover
            float roverMinY, roverHalfL, roverHalfW, driveDist;
            bool pressurized;
            // rail
            Transform pulse;
            ParticleSystem dust;

            public static Arrival Create(MainGameCampArrival info, Transform cp, int serial)
            {
                var a = new Arrival { info = info };
                a.root = new GameObject($"ConvoyArrival_{serial}_{info.Transport}");
                a.ResolveHub(cp);
                switch (info.Transport)
                {
                    case MainGameArrivalTransport.Hopper: a.BuildHopper(); break;
                    case MainGameArrivalTransport.MarsRail: a.BuildRail(); break;
                    default: a.BuildRover(info.Transport == MainGameArrivalTransport.PressurizedRover); break;
                }
                return a;
            }

            void ResolveHub(Transform cp)
            {
                if (MainGameOutpostHub.TryGetHubFootprint(out hubCenter, out hubBaseY, out hubRadius))
                {
                    haveHub = true;
                    return;
                }
                hubCenter = cp.position;
                hubBaseY = ColonyTileGrid.SampleGroundY(cp.position);
                hubRadius = Outpost ? 4.0f : 9.0f * U * 2.2f;
                haveHub = false;
                if (Outpost)
                {
                    var hub = cp.Find("OutpostHubVisual");
                    if (hub != null) { hubCenter = hub.position; hubBaseY = hub.position.y; haveHub = true; }
                }
            }

            float Foot(Vector3 p) => FootingY(p, hubCenter, hubBaseY, hubRadius, haveHub);

            /// <summary>Pick a clear stop spot: the candidate around the hub whose footing is flattest and not far above the hub base.</summary>
            Vector3 PickStop(float[] anglesDeg, float dist, float clearance)
            {
                Vector3 best = Vector3.zero; float bestScore = float.MaxValue; bool found = false;
                foreach (float ang in anglesDeg)
                {
                    float r = ang * Mathf.Deg2Rad;
                    Vector3 p = hubCenter + new Vector3(Mathf.Cos(r), 0f, Mathf.Sin(r)) * dist;
                    float c = Foot(p), hi = c, lo = c;
                    for (int i = 0; i < 6; i++)
                    {
                        float b = i * Mathf.PI / 3f;
                        float g = Foot(p + new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)) * clearance);
                        hi = Mathf.Max(hi, g); lo = Mathf.Min(lo, g);
                    }
                    float score = (hi - lo) + Mathf.Max(0f, hi - hubBaseY - 1.5f) * 0.5f;
                    if (score < bestScore) { bestScore = score; best = p; found = true; }
                }
                if (!found) best = hubCenter + Vector3.forward * dist;
                best.y = Foot(best);
                return best;
            }

            // ---------------- Hopper ----------------

            void BuildHopper()
            {
                bool cc = Outpost && MainGameOutpostHub.CommandCenterBuilt;
                // Candidate pads clear of the parked hopper / rover spots (hub-local angles).
                float[] angles = Outpost
                    ? (cc ? new[] { 120f, 200f, 250f, 60f } : new[] { 60f, 140f, 230f, 320f })
                    : new[] { 215f, 160f, 300f, 30f };
                float dist = hubRadius + (Outpost ? 3.2f : 4.0f);
                stop = PickStop(angles, dist, HopperVehicleMesh.FootprintRadiusM * U);
                body = new GameObject("ArrivalHopper").transform;
                body.SetParent(root.transform, false);
                var hop = HopperVehicleMesh.CreateInstance(body, Vector3.zero, stop.x > hubCenter.x ? -30f : 30f, false);
                footOffset = HopperVehicleMesh.FootPadContactY * hop.transform.lossyScale.y;
                groundY = Foot(stop);
                body.position = new Vector3(stop.x, groundY + HopperStartHeight, stop.z);
                outDir = Vector3.up;
                BuildExhaust(hop.transform);
                dust = MakeDust(root.transform);
            }

            void BuildExhaust(Transform hop)
            {
                var cone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cone.name = "MethaloxExhaust";
                var c = cone.GetComponent<Collider>(); if (c != null) UnityEngine.Object.Destroy(c);
                cone.transform.SetParent(hop, false);
                // Under the central engine bell, pointing down (cylinder is 2 units tall).
                cone.transform.localPosition = new Vector3(0f, -1.6f, 0f);
                cone.transform.localScale = new Vector3(0.9f, 1.6f, 0.9f);
                var r = cone.GetComponent<MeshRenderer>();
                if (r != null) { r.sharedMaterial = ExhaustMaterial(); r.shadowCastingMode = ShadowCastingMode.Off; }
                exhaust = cone.transform;
                var light = new GameObject("ExhaustLight").AddComponent<Light>();
                light.transform.SetParent(hop, false);
                light.transform.localPosition = new Vector3(0f, -2.2f, 0f);
                light.type = LightType.Point;
                light.color = new Color(0.55f, 0.75f, 1f);
                light.range = 9f;
                light.intensity = 3.2f;
            }

            void SetExhaust(float strength)
            {
                if (exhaust == null) return;
                strength = Mathf.Clamp01(strength);
                exhaust.gameObject.SetActive(strength > 0.02f);
                float flick = 1f + 0.08f * Mathf.Sin(Time.unscaledTime * 47f);
                exhaust.localScale = new Vector3(0.9f * (0.6f + 0.4f * strength), 1.6f * strength * flick, 0.9f * (0.6f + 0.4f * strength));
                exhaust.localPosition = new Vector3(0f, -1.6f * strength * flick, 0f);
            }

            bool TickHopper(float dt)
            {
                t += dt;
                Vector3 p = body.position;
                switch (phase)
                {
                    case Phase.In:
                    {
                        const float dur = 7.5f;
                        float k = Mathf.Clamp01(t / dur);
                        // Fast high up, gentle flare near the ground (deceleration).
                        float ease = 1f - Mathf.Pow(1f - k, 2.4f);
                        float y = Mathf.Lerp(groundY + HopperStartHeight, groundY - footOffset, ease);
                        float sway = (1f - k) * 0.25f;
                        body.position = new Vector3(stop.x + Mathf.Sin(t * 1.7f) * sway, y, stop.z + Mathf.Cos(t * 1.3f) * sway);
                        SetExhaust(Mathf.Lerp(1f, 0.55f, k));
                        if (k > 0.8f && dust != null && !dust.isEmitting) dust.Play();
                        if (k >= 1f)
                        {
                            body.position = new Vector3(stop.x, groundY - footOffset, stop.z);
                            if (!dustDone) { dustDone = true; BurstDust(new Vector3(stop.x, groundY + 0.05f, stop.z), 26); }
                            phase = Phase.Unload; t = 0f;
                        }
                        break;
                    }
                    case Phase.Unload:
                        body.position = new Vector3(stop.x, groundY - footOffset, stop.z);
                        SetExhaust(Mathf.Lerp(0.5f, 0f, t / 0.8f));
                        if (t >= UnloadSeconds) { phase = Phase.Out; t = 0f; if (dust != null) dust.Play(); }
                        break;
                    case Phase.Out:
                    {
                        const float dur = 6.5f;
                        float k = Mathf.Clamp01(t / dur);
                        float ease = k * k * (3f - 2f * k) * 0.35f + k * k * 0.65f; // slow lift, then accelerate away
                        body.position = new Vector3(stop.x, groundY - footOffset + ease * (HopperStartHeight + 14f * U), stop.z);
                        SetExhaust(Mathf.Lerp(0.7f, 1f, Mathf.Clamp01(k * 3f)) * (1f - Mathf.Clamp01((k - 0.75f) * 4f)));
                        if (k > 0.35f && dust != null && dust.isEmitting) dust.Stop();
                        if (k >= 1f) return true;
                        break;
                    }
                }
                if (dust != null) { var dp = dust.transform.position; dust.transform.position = new Vector3(body.position.x, groundY + 0.08f, body.position.z); }
                return false;
            }

            // ---------------- Rover / Flatbed ----------------

            void BuildRover(bool isPressurized)
            {
                pressurized = isPressurized;
                float[] angles = Outpost ? new[] { 20f, 330f, 160f, 230f } : new[] { 20f, 340f, 120f, 250f };
                float dist = hubRadius + (Outpost ? 3.0f : 3.6f);
                stop = PickStop(angles, dist, 1.2f);
                outDir = stop - hubCenter; outDir.y = 0f;
                if (outDir.sqrMagnitude < 0.01f) outDir = Vector3.forward;
                outDir.Normalize();
                driveDist = RoverApproach;

                body = new GameObject(pressurized ? "ArrivalPressurizedRover" : "ArrivalCargoFlatbed").transform;
                body.SetParent(root.transform, false);
                Mesh mesh = null;
                if (pressurized)
                {
                    var customRover = MarsCustomVehicleLibrary.SpawnVehicle(body, "veh_age1_cargo_rover_b", Vector3.zero, 0f, 1.75f, "RoverBody");
                    if (customRover != null)
                    {
                        roverMinY = 0f;
                        roverHalfL = 1.4f;
                        roverHalfW = 0.75f;
                    }
                    else
                    {
                        mesh = LoadPressurizedRoverMesh();
                        if (mesh != null)
                        {
                            body.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                            body.gameObject.AddComponent<MeshRenderer>().sharedMaterials = roverMats;
                        }
                    }
                }
                if (pressurized && body.childCount > 0)
                {
                    // Custom veh_age1_cargo_rover_b already attached
                }
                else
                {
                    var spawned = CargoRoverVehicleMesh.Spawn(body, Vector3.zero, 0f, snapToGround: false);
                    spawned.transform.localPosition = Vector3.zero;
                    mesh = CargoRoverVehicleMesh.SharedMesh;
                    body.localScale = Vector3.one; // Spawn already scaled itself to 0.4
                    mesh = null;
                    var b = CargoRoverVehicleMesh.SharedMesh.bounds;
                    float s = CargoRoverVehicleMesh.GameUnitsPerMetre;
                    roverMinY = b.min.y * s;
                    roverHalfL = Mathf.Max(0.3f, b.extents.z * s * 0.8f);
                    roverHalfW = Mathf.Max(0.2f, b.extents.x * s * 0.75f);
                }
                if (mesh != null)
                {
                    var b = mesh.bounds;
                    roverMinY = b.min.y;
                    roverHalfL = Mathf.Max(0.3f, b.extents.z * 0.8f);
                    roverHalfW = Mathf.Max(0.2f, b.extents.x * 0.75f);
                }
                dust = MakeDust(root.transform);
                PlaceRover(driveDist, towardHub: true);
            }

            /// <summary>Distance from the stop, along the outward approach line.</summary>
            void PlaceRover(float d, bool towardHub)
            {
                Vector3 p = stop + outDir * d;
                Vector3 fwd = towardHub ? -outDir : outDir;
                Quaternion yaw = Quaternion.LookRotation(fwd, Vector3.up);
                // Sample the terrain under the wheels for height and gentle pitch / roll.
                float fc = Foot(p + fwd * roverHalfL), bc = Foot(p - fwd * roverHalfL);
                Vector3 right = Vector3.Cross(Vector3.up, fwd);
                float rc = Foot(p + right * roverHalfW), lc = Foot(p - right * roverHalfW);
                float centre = Foot(p);
                float y = Mathf.Max(centre, Mathf.Max(Mathf.Max(fc, bc), Mathf.Max(rc, lc))) - roverMinY + 0.01f;
                float pitch = -Mathf.Atan2(fc - bc, roverHalfL * 2f) * Mathf.Rad2Deg;
                float roll = Mathf.Atan2(rc - lc, roverHalfW * 2f) * Mathf.Rad2Deg;
                pitch = Mathf.Clamp(pitch, -22f, 22f);
                roll = Mathf.Clamp(roll, -22f, 22f);
                body.SetPositionAndRotation(new Vector3(p.x, y, p.z), yaw * Quaternion.Euler(pitch, 0f, roll));
                if (dust != null) dust.transform.position = new Vector3(p.x, centre + 0.06f, p.z) - fwd * roverHalfL;
            }

            bool TickRover(float dt)
            {
                t += dt;
                const float speed = 3.2f * U * 2.2f; // ~7 m/s in game units, watchable
                switch (phase)
                {
                    case Phase.In:
                    {
                        float d = Mathf.Max(0f, driveDist - speed * t * Mathf.Lerp(1f, 0.35f, Mathf.Clamp01((speed * t - (driveDist - 3f)) / 3f)));
                        PlaceRover(d, towardHub: true);
                        if (dust != null && !dust.isEmitting) dust.Play();
                        if (d <= 0f)
                        {
                            if (dust != null) dust.Stop();
                            BurstDust(body.position + Vector3.up * 0.05f, 8);
                            phase = Phase.Unload; t = 0f;
                        }
                        break;
                    }
                    case Phase.Unload:
                        PlaceRover(0f, towardHub: true);
                        if (t >= UnloadSeconds) { phase = Phase.Out; t = 0f; }
                        break;
                    case Phase.Out:
                    {
                        // Turn around over 1.2 s, then drive back out the way it came.
                        if (t < 1.2f) { PlaceRover(0f, towardHub: t < 0.6f); return false; }
                        float drive = t - 1.2f;
                        float d = Mathf.Min(driveDist + 2f, speed * drive * Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(drive / 2f)));
                        PlaceRover(d, towardHub: false);
                        if (dust != null && !dust.isEmitting) dust.Play();
                        if (d >= driveDist + 2f) return true;
                        break;
                    }
                }
                return false;
            }

            // ---------------- Mars Rail ----------------

            void BuildRail()
            {
                Vector3 edge = hubCenter + new Vector3(0f, 0f, -(hubRadius + 0.6f));
                edge.y = Mathf.Max(Foot(edge), hubBaseY) + 0.08f;
                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "MarsRailArrivalPulse";
                var c = ring.GetComponent<Collider>(); if (c != null) UnityEngine.Object.Destroy(c);
                ring.transform.SetParent(root.transform, false);
                ring.transform.position = edge;
                var r = ring.GetComponent<MeshRenderer>();
                if (r != null) { r.sharedMaterial = PulseMaterial(); r.shadowCastingMode = ShadowCastingMode.Off; }
                pulse = ring.transform;
                var light = new GameObject("RailPulseLight").AddComponent<Light>();
                light.transform.SetParent(pulse, false);
                light.transform.localPosition = new Vector3(0f, 1.5f, 0f);
                light.type = LightType.Point;
                light.color = new Color(0.3f, 0.9f, 1f);
                light.range = 8f;
                light.intensity = 2.5f;
                MarsCustomVehicleLibrary.SpawnVehicle(root.transform, "veh_mars_maglev", edge + new Vector3(0f, 0.08f, 0f), 90f, 2.6f, "MarsMaglevTrain");
            }

            bool TickRail(float dt)
            {
                t += dt;
                const float dur = 4.5f;
                float k = Mathf.Clamp01(t / dur);
                float wave = Mathf.Repeat(t * 0.8f, 1f);
                float radius = Mathf.Lerp(0.6f, hubRadius * 0.9f + 1.5f, wave);
                pulse.localScale = new Vector3(radius * 2f, 0.03f, radius * 2f);
                var r = pulse.GetComponent<MeshRenderer>();
                if (r != null && r.sharedMaterial != null)
                {
                    float a = (1f - wave) * (1f - Mathf.Clamp01((k - 0.7f) / 0.3f));
                    var m = r.sharedMaterial;
                    var col = new Color(0.25f, 0.9f, 1f) * (1.5f + a);
                    col.a = a * 0.8f;
                    if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", col);
                    else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", col);
                }
                return k >= 1f;
            }

            public bool Tick(float dt)
            {
                if (root == null || body == null && pulse == null) return true;
                return info.Transport switch
                {
                    MainGameArrivalTransport.Hopper => TickHopper(dt),
                    MainGameArrivalTransport.MarsRail => TickRail(dt),
                    _ => TickRover(dt)
                };
            }

            void BurstDust(Vector3 at, int count)
            {
                if (dust == null) return;
                dust.transform.position = at;
                dust.Emit(count);
            }

            public void Destroy()
            {
                if (root != null) UnityEngine.Object.Destroy(root);
                root = null;
            }
        }

        // ------------------------------------------------------------------ assets

        static Mesh LoadPressurizedRoverMesh()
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
            string[] prefixes = { "Hull", "Steel", "Wheel", "Glass", "Trim", "Panel", "Lamp" };
            var slots = new List<int>[prefixes.Length];
            for (int i = 0; i < slots.Length; i++) slots[i] = new List<int>();
            var mats = rend.sharedMaterials;
            for (int sub = 0; sub < src.subMeshCount; sub++)
            {
                string n = sub < mats.Length && mats[sub] != null ? mats[sub].name : string.Empty;
                int slot = 1;
                for (int k = 0; k < prefixes.Length; k++)
                    if (n.StartsWith(prefixes[k], StringComparison.OrdinalIgnoreCase)) { slot = k; break; }
                slots[slot].AddRange(src.GetTriangles(sub));
            }
            var mesh = new Mesh { name = "TT_MarsRover_Arrival" };
            mesh.vertices = verts;
            if (hasN) mesh.normals = normals;
            var uv = src.uv;
            if (uv != null && uv.Length == verts.Length) mesh.uv = uv;
            mesh.subMeshCount = slots.Length;
            for (int k = 0; k < slots.Length; k++) mesh.SetTriangles(slots[k], k);
            if (!hasN) mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            roverMesh = mesh;
            roverMats = new[]
            {
                LitMat("RoverHull", new Color(0.84f, 0.85f, 0.86f), 0.42f, 0.10f),
                LitMat("RoverSteel", new Color(0.22f, 0.24f, 0.28f), 0.50f, 0.60f),
                LitMat("RoverWheel", new Color(0.08f, 0.08f, 0.09f), 0.25f, 0.00f),
                LitMat("RoverGlass", new Color(0.25f, 0.78f, 0.95f), 0.85f, 0.05f, new Color(0.05f, 0.35f, 0.48f)),
                LitMat("RoverTrim", new Color(0.90f, 0.46f, 0.14f), 0.42f, 0.25f, new Color(0.22f, 0.07f, 0.02f)),
                LitMat("RoverSolar", new Color(0.08f, 0.14f, 0.34f), 0.70f, 0.30f),
                LitMat("RoverLamp", new Color(0.95f, 0.97f, 1.00f), 0.80f, 0.00f, new Color(0.9f, 0.9f, 0.8f)),
            };
            return roverMesh;
        }

        static Material LitMat(string name, Color c, float smooth, float metallic, Color? emission = null)
        {
            var m = TTShader.CreateLit(name);
            if (m == null) return null;
            m.enableInstancing = false;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (emission.HasValue && m.HasProperty("_EmissiveColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissiveColor", emission.Value);
            }
            return m;
        }

        static Material TransparentUnlit(string name, Color c, bool additive)
        {
            Shader sh = Shader.Find("HDRP/Unlit") ?? TTShader.Unlit();
            var m = sh != null ? new Material(sh) : TTShader.CreateLit(name);
            m.name = name;
            m.hideFlags = HideFlags.HideAndDontSave;
            if (m.HasProperty("_SurfaceType")) m.SetFloat("_SurfaceType", 1f);
            if (m.HasProperty("_BlendMode")) m.SetFloat("_BlendMode", additive ? 2f : 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }

        static Material ExhaustMaterial() => exhaustMat != null ? exhaustMat
            : exhaustMat = TransparentUnlit("HopperMethaloxExhaust", new Color(0.55f, 0.8f, 1f, 0.55f), additive: true);

        static Material PulseMaterial() => pulseMat != null ? pulseMat
            : pulseMat = TransparentUnlit("MarsRailArrivalPulse", new Color(0.25f, 0.9f, 1f, 0.7f), additive: true);

        static ParticleSystem MakeDust(Transform parent)
        {
            var go = new GameObject("ArrivalDust");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 1.1f);
            main.startColor = new Color(0.72f, 0.45f, 0.30f, 0.42f);
            main.maxParticles = 160;
            main.useUnscaledTime = true;
            main.gravityModifier = -0.01f;
            var em = ps.emission;
            em.rateOverTime = 14f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.9f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.8f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (dustMat == null)
            {
                dustMat = TransparentUnlit("ArrivalDust", Color.white, additive: false);
                var tex = SoftTex();
                if (dustMat.HasProperty("_UnlitColorMap")) dustMat.SetTexture("_UnlitColorMap", tex);
                else if (dustMat.HasProperty("_BaseColorMap")) dustMat.SetTexture("_BaseColorMap", tex);
                dustMat.mainTexture = tex;
            }
            r.sharedMaterial = dustMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        static Texture2D SoftTex()
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "ArrivalDustSoft", hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            tex.Apply();
            return tex;
        }
    }
}
