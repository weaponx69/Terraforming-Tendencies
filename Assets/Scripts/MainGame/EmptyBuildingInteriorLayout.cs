using System.Collections.Generic;
using GameDevTV.RTS.Units;
using UnityEngine;
using M = GameDevTV.RTS.MainGame.InteriorMats;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-185 (Brian t815u "Can you just make the other building not done yet just empty?"): a clean, empty enclosed room that
    /// stands in for every colony building that has no interior of its own yet (Solar Greenhouse, Science Lab, Ice Aquifer, plants,
    /// reactors, mines, ...), so Tab-to-colonist drops into first person inside that building with the crew who work there instead
    /// of framing the outside. One instance per building, named after it. 8 x 6 m floor, 3.1 m ceiling, pale panel walls with navy
    /// skirting and rail, an interior airlock door on the far wall, overhead light strips. No furniture. The near (-z) wall and the
    /// roof are the cutaway side: left out of <see cref="Build"/> and added by <see cref="BuildClosure"/> for first person.
    /// Visual only. Interior metres, +z = far side (away from the camera).
    /// </summary>
    public sealed class EmptyBuildingInteriorLayout : IBuildingInteriorLayout, IEnclosedInteriorLayout
    {
        readonly string name;
        readonly MainGameBuildingId id;

        EmptyBuildingInteriorLayout(string name, MainGameBuildingId id) { this.name = name; this.id = id; }

        static readonly Dictionary<string, EmptyBuildingInteriorLayout> cache = new Dictionary<string, EmptyBuildingInteriorLayout>(System.StringComparer.OrdinalIgnoreCase);

        /// <summary>The empty room for this scene building (one shared instance per building name), or null if it is not a room.</summary>
        public static EmptyBuildingInteriorLayout For(BaseBuilding b)
        {
            if (b == null) return null;
            string n = b.ResolvedBuildingSO != null ? b.ResolvedBuildingSO.Name : b.name;
            if (string.IsNullOrEmpty(n)) return null;
            if (n.IndexOf("Command Post", System.StringComparison.OrdinalIgnoreCase) >= 0) return null;   // the Starship keeps its own interior
            if (GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost() == b.transform) return null;
            if (MainGamePowerCableVisuals.IsPowerCableBuilding(b)) return null;                             // a cable is not a room
            if (BuildingInteriorLayouts.IsOutdoorOnly(n)) return null;                                      // open-air hardware has no room
            if (cache.TryGetValue(n, out var l)) return l;
            MainGameBuildingId id = MainGameBuildingId.None;
            if (b.ResolvedBuildingSO != null) MainGameCardMap.TryGetMainGameId(b.ResolvedBuildingSO, out id);
            l = new EmptyBuildingInteriorLayout(n, id);
            cache[n] = l;
            return l;
        }

        /// <summary>Board id of this building (None for mines and other site buildings).</summary>
        public MainGameBuildingId Id => id;

        public string BuildingName => name;
        public string DisplayName => name;
        public string MenuName => name;
        public InteriorCrew Crew => InteriorCrew.Residents; // colonists whose dot is on this building's tile
        public string Hint => "Empty room for now. Crew working here show in their indoor jumpsuits.";
        public float FloorY => FY;
        public float ViewRadius => 5.2f;

        public Vector3 ClampWalk(Vector3 localPos)
        {
            float mx = IX - 0.35f, mz = IZ - 0.35f;
            localPos.x = Mathf.Clamp(localPos.x, -mx, mx);
            localPos.z = Mathf.Clamp(localPos.z, -mz, mz);
            localPos.y = FY;
            return localPos;
        }

        public const float HX = 4f, HZ = 3f, Thick = 0.12f, FY = 0.06f, Ceil = 3.1f;
        const float IX = HX - Thick, IZ = HZ - Thick;

        static readonly Vector3[] StandPos =
        {
            new Vector3(-2.3f, 0f, 1.4f), new Vector3(0f, 0f, 1.6f), new Vector3(2.3f, 0f, 1.4f),
            new Vector3(-2.6f, 0f, -0.3f), new Vector3(2.6f, 0f, -0.3f),
            new Vector3(-1.6f, 0f, -1.7f), new Vector3(0.2f, 0f, -1.8f), new Vector3(1.8f, 0f, -1.6f),
        };

        public int SpotCount => StandPos.Length;

        public InteriorSpot Spot(int i)
        {
            Vector3 s = StandPos[Mathf.Clamp(i, 0, StandPos.Length - 1)];
            // Near the walls they face the wall they work at; in the middle they face the room centre.
            Vector3 face;
            if (s.z > 1f) face = Vector3.forward;
            else if (Mathf.Abs(s.x) > 2.4f) face = new Vector3(Mathf.Sign(s.x), 0f, 0f);
            else face = new Vector3(-s.x, 0f, -s.z).normalized;
            if (face.sqrMagnitude < 0.01f) face = Vector3.forward;
            return new InteriorSpot(SeatPose.None, "Floor", new Vector3(s.x, FY, s.z), 0f, face);
        }

        public IEnumerable<int> SpotOrder(bool wantsBed, bool clockRunning)
        {
            for (int i = 0; i < StandPos.Length; i++) yield return i;
        }

        public void AddLights(Transform root)
        {
            Light(root, "Light_Room_A", new Vector3(-1.8f, FY + 2.6f, 0f), 7f, 1.8f, new Color(1f, 0.9f, 0.78f));
            Light(root, "Light_Room_B", new Vector3(1.8f, FY + 2.6f, 0f), 7f, 1.8f, new Color(1f, 0.9f, 0.78f));
        }

        static void Light(Transform root, string lname, Vector3 pos, float rangeM, float intensity, Color c)
        {
            var go = new GameObject(lname);
            go.transform.SetParent(root, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.range = rangeM * StarshipCommandPostMesh.WorldPerMeter;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
        }

        // ── geometry ──

        public void Build(InteriorMeshBuilder b)
        {
            // Plinth and floor slab with a navy border and a few panel seams.
            b.Box(M.Steel, new Vector3(0f, FY * 0.5f - 0.01f, 0f), new Vector3(HX * 2f + 0.1f, FY + 0.02f, HZ * 2f + 0.1f));
            b.Box(M.Floor, new Vector3(0f, FY - 0.01f, 0f), new Vector3(IX * 2f, 0.02f, IZ * 2f));
            b.Box(M.Navy, new Vector3(0f, FY + 0.002f, IZ - 0.15f), new Vector3(IX * 2f, 0.004f, 0.3f));
            b.Box(M.Navy, new Vector3(0f, FY + 0.002f, -IZ + 0.15f), new Vector3(IX * 2f, 0.004f, 0.3f));
            b.Box(M.Navy, new Vector3(IX - 0.15f, FY + 0.002f, 0f), new Vector3(0.3f, 0.004f, IZ * 2f));
            b.Box(M.Navy, new Vector3(-IX + 0.15f, FY + 0.002f, 0f), new Vector3(0.3f, 0.004f, IZ * 2f));
            for (int k = -1; k <= 1; k++)
                b.Box(M.Rib, new Vector3(k * 2f, FY + 0.003f, 0f), new Vector3(0.03f, 0.006f, IZ * 2f - 0.6f));
            b.Box(M.Rib, new Vector3(0f, FY + 0.003f, 0f), new Vector3(IX * 2f - 0.6f, 0.006f, 0.03f));

            // Far wall (+z) and both side walls; the near wall (-z) is the cut side.
            Wall(b, new Vector3(0f, 0f, HZ - Thick * 0.5f), new Vector3(HX * 2f, 1f, Thick), true, HX * 2f);
            Wall(b, new Vector3(HX - Thick * 0.5f, 0f, 0f), new Vector3(Thick, 1f, HZ * 2f - Thick * 2f), false, HZ * 2f - Thick * 2f);
            Wall(b, new Vector3(-HX + Thick * 0.5f, 0f, 0f), new Vector3(Thick, 1f, HZ * 2f - Thick * 2f), false, HZ * 2f - Thick * 2f);

            BuildAirlock(b);
        }

        /// <summary>One wall: outer shell, pale inner panel, navy skirting and rail, warm cove strip near the top.</summary>
        static void Wall(InteriorMeshBuilder b, Vector3 c, Vector3 size, bool alongX, float len)
        {
            float top = FY + Ceil;
            b.Box(M.Shell, new Vector3(c.x, (FY * 0f + top) * 0.5f, c.z), new Vector3(size.x, top, size.z));
            Vector3 inward = alongX ? new Vector3(0f, 0f, -Mathf.Sign(c.z) * (Thick * 0.5f + 0.006f)) : new Vector3(-Mathf.Sign(c.x) * (Thick * 0.5f + 0.006f), 0f, 0f);
            Vector3 trim = alongX ? new Vector3(len, 1f, 0.012f) : new Vector3(0.012f, 1f, len);
            b.Box(M.Panel, c + inward + Vector3.up * (FY + top) * 0.5f, new Vector3(trim.x, top - FY, trim.z));
            Vector3 t2 = inward * 1.6f;
            b.Box(M.Navy, c + t2 + Vector3.up * (FY + 0.07f), new Vector3(trim.x, 0.14f, trim.z));
            b.Box(M.Navy, c + t2 + Vector3.up * (FY + 2.25f), new Vector3(trim.x, 0.08f, trim.z));
            b.Box(M.Strip, c + t2 + Vector3.up * (top - 0.18f), new Vector3(trim.x, 0.07f, trim.z));
            // Panel joints every 1 m.
            for (float s = -len * 0.5f + 1f; s < len * 0.5f - 0.5f; s += 1f)
            {
                Vector3 p = c + t2 + (alongX ? new Vector3(s, 0f, 0f) : new Vector3(0f, 0f, s));
                b.Box(M.Rib, p + Vector3.up * (FY + top) * 0.5f, alongX ? new Vector3(0.025f, top - FY, 0.01f) : new Vector3(0.01f, top - FY, 0.025f));
            }
        }

        static void BuildAirlock(InteriorMeshBuilder b)
        {
            float z = IZ - 0.03f;
            const float hw = 0.55f;
            b.Box(M.Navy, new Vector3(-hw, FY + 1.1f, z), new Vector3(0.1f, 2.2f, 0.06f));
            b.Box(M.Navy, new Vector3(hw, FY + 1.1f, z), new Vector3(0.1f, 2.2f, 0.06f));
            b.Box(M.Navy, new Vector3(0f, FY + 2.24f, z), new Vector3(1.2f, 0.12f, 0.06f));
            b.Box(M.Steel, new Vector3(0f, FY + 1.07f, z + 0.01f), new Vector3(1.0f, 2.12f, 0.04f));
            b.Box(M.Glass, new Vector3(0f, FY + 1.6f, z - 0.015f), new Vector3(0.3f, 0.34f, 0.02f));
            b.Box(M.Hazard, new Vector3(0f, FY + 0.12f, z - 0.015f), new Vector3(0.98f, 0.14f, 0.02f));
            b.Box(M.Green, new Vector3(0f, FY + 2.42f, z - 0.02f), new Vector3(0.26f, 0.1f, 0.05f));
            b.Box(M.Screen, new Vector3(0.85f, FY + 1.3f, z - 0.01f), new Vector3(0.16f, 0.22f, 0.03f));
            for (int k = 0; k < 6; k++)
                b.Box(k % 2 == 0 ? M.Hazard : M.Navy, new Vector3(-0.5f + 0.1f + 0.2f * k, FY + 0.006f, IZ - 0.75f), new Vector3(0.2f, 0.008f, 0.5f));
        }

        /// <summary>HGW-185: the near wall and the roof, so first-person ride-along stands in a closed room.</summary>
        public void BuildClosure(InteriorMeshBuilder b)
        {
            Wall(b, new Vector3(0f, 0f, -HZ + Thick * 0.5f), new Vector3(HX * 2f, 1f, Thick), true, HX * 2f);
            float top = FY + Ceil;
            b.Box(M.Shell, new Vector3(0f, top + 0.06f, 0f), new Vector3(HX * 2f, 0.12f, HZ * 2f));
            b.Box(M.Panel, new Vector3(0f, top - 0.006f, 0f), new Vector3(IX * 2f, 0.012f, IZ * 2f));
            // Two overhead light strips and cross beams.
            foreach (float x in new[] { -1.8f, 1.8f })
            {
                b.Box(M.Steel, new Vector3(x, top - 0.05f, 0f), new Vector3(0.3f, 0.08f, IZ * 2f - 0.6f));
                b.Box(M.Strip, new Vector3(x, top - 0.095f, 0f), new Vector3(0.2f, 0.012f, IZ * 2f - 0.7f));
            }
            foreach (float z in new[] { -1.5f, 1.5f })
                b.Box(M.Rib, new Vector3(0f, top - 0.04f, z), new Vector3(IX * 2f, 0.07f, 0.1f));
        }
    }
}
