using System.Collections.Generic;
using GameDevTV.RTS.Utilities;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK 42D v2 (Brian t548u: "They wouldn't wear spacesuits inside."): the indoor crew look. Aboard the
    /// pressurized Starship a colonist's EVA suit (helmet, visor, life-support pack, all one skinned mesh) is not
    /// drawn; instead a fitted jumpsuit, bare head with hair and hands made of a few small parts ride on the same
    /// bones, so walking, slouching, glancing and chat gestures animate exactly as before. Outside (bridge, lift,
    /// Mars) the EVA suit is back. Visual only.
    /// </summary>
    public static class ColonistJumpsuit
    {
        public const string RootName = "Jumpsuit";

        /// <summary>Jumpsuit only while aboard the pressurized habitat; EVA suit everywhere else.</summary>
        public static bool WearsJumpsuit(bool inShip) => inShip;

        static Mesh capsule, sphere, cube;
        static Material[] suit, accent, skin, hair;
        static Material boot;

        static readonly Color[] SuitColors = { new Color(0.12f, 0.18f, 0.36f), new Color(0.30f, 0.35f, 0.43f), new Color(0.16f, 0.21f, 0.30f), new Color(0.20f, 0.27f, 0.45f) };
        static readonly Color[] AccentColors = { new Color(0.85f, 0.38f, 0.12f), new Color(0.95f, 0.55f, 0.16f), new Color(0.62f, 0.26f, 0.12f) };
        static readonly Color[] SkinColors = { new Color(0.96f, 0.80f, 0.66f), new Color(0.86f, 0.64f, 0.47f), new Color(0.66f, 0.45f, 0.30f), new Color(0.43f, 0.29f, 0.19f) };
        static readonly Color[] HairColors = { new Color(0.08f, 0.07f, 0.06f), new Color(0.32f, 0.19f, 0.10f), new Color(0.58f, 0.24f, 0.10f), new Color(0.86f, 0.71f, 0.42f), new Color(0.62f, 0.62f, 0.64f) };

        static Mesh Prim(PrimitiveType t)
        {
            var go = GameObject.CreatePrimitive(t);
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(go);
            return m;
        }

        static Material[] Set(Material baseMat, Color[] cs, string name, float smooth)
        {
            var r = new Material[cs.Length];
            for (int i = 0; i < cs.Length; i++) r[i] = Mat(baseMat, cs[i], name + i, smooth);
            return r;
        }

        static Material Mat(Material baseMat, Color c, string name, float smooth)
        {
            var m = baseMat != null ? new Material(baseMat) : TTShader.CreateLit("Jumpsuit_" + name);
            if (m == null) return null;
            m.name = "Jumpsuit_" + name;
            m.enableInstancing = true;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            m.DisableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
            return m;
        }

        static void EnsureAssets(Material baseMat)
        {
            if (capsule != null && suit != null && suit[0] != null) return;
            capsule = Prim(PrimitiveType.Capsule);
            sphere = Prim(PrimitiveType.Sphere);
            cube = Prim(PrimitiveType.Cube);
            suit = Set(baseMat, SuitColors, "Suit", 0.35f);
            accent = Set(baseMat, AccentColors, "Accent", 0.3f);
            skin = Set(baseMat, SkinColors, "Skin", 0.25f);
            hair = Set(baseMat, HairColors, "Hair", 0.2f);
            boot = Mat(baseMat, new Color(0.10f, 0.10f, 0.11f), "Boot", 0.4f);
        }

        static int Pick(int id, int salt, int n) => (int)((uint)(id * 2654435761u + (uint)salt * 40503u) % (uint)n);

        /// <summary>Build the parts on the model's bones (once per colonist); returns their renderers, all off.</summary>
        public static List<Renderer> Build(Transform body, int id, Material baseMat)
        {
            var parts = new List<Renderer>(18);
            if (body == null) return parts;
            EnsureAssets(baseMat);
            var s = suit[Pick(id, 1, suit.Length)];
            var a = accent[Pick(id, 2, accent.Length)];
            var k = skin[Pick(id, 3, skin.Length)];
            var h = hair[Pick(id, 4, hair.Length)];
            int style = Pick(id, 5, 4);
            var bones = new Dictionary<string, Transform>();
            foreach (var t in body.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            void P(string bone, Mesh mesh, Material m, Vector3 pos, Vector3 size)
            {
                if (!bones.TryGetValue(bone, out var b)) return;
                var go = new GameObject(RootName + "_" + bone);
                go.layer = b.gameObject.layer;
                go.transform.SetParent(b, false);
                go.transform.localPosition = pos;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = size;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.enabled = false;
                parts.Add(r);
            }
            P("hips", capsule, s, new Vector3(0f, 0.02f, 0f), new Vector3(0.30f, 0.13f, 0.20f));
            P("hips", cube, a, new Vector3(0f, 0.09f, 0f), new Vector3(0.31f, 0.05f, 0.21f));                 // belt
            P("spine", capsule, s, new Vector3(0f, 0.2f, 0f), new Vector3(0.34f, 0.24f, 0.21f));               // fitted torso
            P("spine", cube, a, new Vector3(0f, 0.36f, 0f), new Vector3(0.38f, 0.05f, 0.2f));                  // shoulder yoke
            P("head", capsule, k, new Vector3(0f, 0.02f, 0f), new Vector3(0.085f, 0.05f, 0.085f));             // neck
            P("head", sphere, k, new Vector3(0f, 0.15f, 0f), new Vector3(0.20f, 0.235f, 0.215f));              // head
            P("head", sphere, h, new Vector3(0f, 0.215f, 0f), new Vector3(0.215f, style == 0 ? 0.17f : 0.13f, 0.23f)); // hair cap
            if (style == 1) P("head", sphere, h, new Vector3(0f, 0.29f, 0f), new Vector3(0.11f, 0.09f, 0.11f));      // top knot
            if (style == 2) P("head", sphere, h, new Vector3(0f, 0.17f, 0f), new Vector3(0.222f, 0.17f, 0.222f));    // longer hair
            foreach (var side in new[] { "L", "R" })
            {
                P("upperarm." + side, capsule, s, new Vector3(0f, 0.14f, 0f), new Vector3(0.095f, 0.16f, 0.095f));
                P("forearm." + side, capsule, s, new Vector3(0f, 0.13f, 0f), new Vector3(0.085f, 0.15f, 0.085f));
                P("forearm." + side, sphere, k, new Vector3(0f, 0.30f, 0f), new Vector3(0.075f, 0.09f, 0.075f));
                P("thigh." + side, capsule, s, new Vector3(0f, 0.21f, 0f), new Vector3(0.125f, 0.22f, 0.125f));
                P("shin." + side, capsule, s, new Vector3(0f, 0.22f, 0f), new Vector3(0.105f, 0.22f, 0.105f));
                P("shin." + side, cube, boot, new Vector3(0f, 0.46f, 0f), new Vector3(0.11f, 0.08f, 0.2f));
            }
            return parts;
        }

        /// <summary>
        /// Show the right look. <paramref name="suitRenderer"/> keeps its enabled flag (the colonist's shown/hidden
        /// state); only whether it draws changes. Jumpsuit parts draw only while shown and indoors.
        /// </summary>
        public static void Apply(Renderer suitRenderer, List<Renderer> parts, bool shown, bool indoor)
        {
            if (suitRenderer != null) suitRenderer.forceRenderingOff = indoor;
            if (parts == null) return;
            bool on = shown && indoor;
            for (int i = 0; i < parts.Count; i++)
                if (parts[i] != null && parts[i].enabled != on) parts[i].enabled = on;
        }
    }
}
