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
    /// HGW-167 (Brian t778u, 2026-12-17): the indoor look is now one skinned mesh, the same slimmed Fab crew model as the EVA
    /// suit (Resources "MainGameModels/Colonist Indoor", 12-bone ColonistRig), bare head, navy/slate jumpsuit, accent belt
    /// and chest patch. It is bound to the colonist's own bones, so the code-posed walk, sit and gestures drive it 1:1.
    /// Per-colonist suit, accent, skin and hair tints keep the old palettes. The primitive parts below stay as a fallback
    /// only if that prefab is missing.
    /// HGW-169 (Brian t780u, "they all look the same"): six head variants on that same body and rig (buzz, side part,
    /// bun, curls, beard + crew cut, swept hair + glasses), "Colonist Indoor" plus "Colonist Indoor 1".."5", picked by
    /// colonist id so neighbours in a crew differ. Tints still vary per colonist on top.
    /// HGW-170 (Brian t782u/t783u): the six are now distinct MakeHuman (MPFB2, CC0) people of mixed ages (20s to 50s) on the
    /// same 12-bone rig, each with its own skin and hair textures; only the suit and accent band are tinted per colonist.
    /// </summary>
    public static class ColonistJumpsuit
    {
        public const string RootName = "Jumpsuit";
        public const string IndoorModelPath = "MainGameModels/Colonist Indoor";

        public const int IndoorVariantCount = 6;
        static readonly GameObject[] indoorModels = new GameObject[IndoorVariantCount];
        static bool indoorLooked;
        static readonly Dictionary<int, Material[]> indoorSets = new Dictionary<int, Material[]>();

        /// <summary>Jumpsuit only while inside a pressurized interior (the Starship deck, or HGW-168 an open building cutaway); EVA suit everywhere else.</summary>
        public static bool WearsJumpsuit(bool inShip, bool inBuilding = false) => inShip || inBuilding;

        /// <summary>HGW-340: Colonists wear fitted workwear indoors OR outdoors once Mars reaches Stage 1 (Breather Mask) or Stage 2 (Shirtsleeve).</summary>
        public static bool WearsJumpsuitForAtmosphere(bool inShip, bool inBuilding, AtmosphereSuitStage outdoorStage) =>
            inShip || inBuilding || outdoorStage != AtmosphereSuitStage.FullEvaSpacesuit;

        /// <summary>HGW-340: Stage 1 outdoor breather mask + slim rebreather pack (never worn indoors).</summary>
        public static bool WearsBreatherMask(bool inShip, bool inBuilding, AtmosphereSuitStage outdoorStage) =>
            !inShip && !inBuilding && outdoorStage == AtmosphereSuitStage.BreatherMaskGear;

        static Material breatherBodyMat, breatherFilterMat, breatherIndicatorMat;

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
            if (m.HasProperty("_UnlitColorMap")) m.SetTexture("_UnlitColorMap", null);
            else if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", null);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            m.DisableKeyword("_EMISSION");
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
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
            var skinned = BuildSkinned(body, id);
            if (skinned != null)
            {
                parts.Add(skinned);
                return parts;
            }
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

        /// <summary>HGW-167: the skinned indoor jumpsuit bound to this colonist's bones (off), or null to use the primitive parts.</summary>
        static Renderer BuildSkinned(Transform body, int id)
        {
            if (!indoorLooked)
            {
                indoorLooked = true;
                for (int v = 0; v < IndoorVariantCount; v++)
                    indoorModels[v] = Resources.Load<GameObject>(v == 0 ? IndoorModelPath : IndoorModelPath + " " + v);
            }
            int variant = IndoorVariant(id);
            var indoorModel = indoorModels[variant] != null ? indoorModels[variant] : indoorModels[0];
            if (indoorModel != null && indoorModel != indoorModels[variant]) variant = 0;
            if (indoorModel == null) return null;
            var src = indoorModel.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (src == null || src.sharedMesh == null || src.sharedMaterials.Length < 4) return null;
            var map = new Dictionary<string, Transform>();
            foreach (var t in body.GetComponentsInChildren<Transform>(true))
                if (!map.ContainsKey(t.name)) map[t.name] = t;
            var srcBones = src.bones;
            var bones = new Transform[srcBones.Length];
            for (int i = 0; i < srcBones.Length; i++)
                if (srcBones[i] == null || !map.TryGetValue(srcBones[i].name, out bones[i])) return null;
            Transform root = bones.Length > 0 ? bones[0] : body;
            if (src.rootBone != null && map.TryGetValue(src.rootBone.name, out var rb)) root = rb;
            var go = new GameObject(RootName);
            go.layer = body.gameObject.layer;
            go.transform.SetParent(body, false);
            var r = go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = src.sharedMesh;
            r.bones = bones;
            r.rootBone = root;
            r.localBounds = src.localBounds;
            r.sharedMaterials = IndoorMaterials(src.sharedMaterials, id, variant);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.enabled = false;
            return r;
        }

        /// <summary>Suit, accent, skin and hair tints picked from the colonist id (same palettes as the old parts), shared per combination.</summary>
        /// <summary>HGW-169: which head variant a colonist gets; sequential ids walk through all six.</summary>
        public static int IndoorVariant(int id) => ((id % IndoorVariantCount) + IndoorVariantCount) % IndoorVariantCount;

        static Material[] IndoorMaterials(Material[] src, int id, int variant)
        {
            int si = Pick(id, 1, SuitColors.Length), ai = Pick(id, 2, AccentColors.Length);
            int ki = Pick(id, 3, SkinColors.Length), hi = Pick(id, 4, HairColors.Length);
            int key = si | (ai << 4) | (ki << 8) | (hi << 12) | (variant << 16);
            if (indoorSets.TryGetValue(key, out var set) && set[0] != null) return set;
            // Submesh order follows the FBX, so each slot is tinted by its material's name.
            set = new Material[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                string n = src[i] != null ? src[i].name : "";
                // HGW-170: skin, hair and boots are authored per person; only the suit and the role accent are tinted.
                if (n.Contains("Accent")) set[i] = Tint(src[i], AccentColors[ai], "Accent" + ai);
                else if (n.Contains("Suit")) set[i] = Tint(src[i], SuitColors[si], "Suit" + si);
                else set[i] = src[i];
            }
            indoorSets[key] = set;
            return set;
        }

        static Material Tint(Material src, Color c, string name)
        {
            var m = new Material(src) { name = "JumpsuitIndoor_" + name, enableInstancing = true };
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }

        /// <summary>
        /// HGW-340: Build compact Stage 1 breather mask / respirator (on "head" bone) and slim back rebreather pack
        /// (on "spine" bone) so colonists visibly transition out of bulky EVA suits before shirtsleeve air is reached.
        /// </summary>
        public static List<Renderer> BuildBreatherGear(Transform body, Material baseMat)
        {
            var parts = new List<Renderer>(6);
            if (body == null) return parts;
            EnsureAssets(baseMat);
            breatherBodyMat ??= Mat(baseMat, new Color(0.14f, 0.16f, 0.20f), "BreatherBody", 0.45f);
            breatherFilterMat ??= Mat(baseMat, new Color(0.32f, 0.36f, 0.42f), "BreatherFilter", 0.50f);
            breatherIndicatorMat ??= Mat(baseMat, new Color(0.22f, 0.72f, 0.86f), "BreatherStatus", 0.65f);

            Transform head = null, spine = null;
            foreach (var t in body.GetComponentsInChildren<Transform>(true))
            {
                if (head == null && t.name == "head") head = t;
                else if (spine == null && t.name == "spine") spine = t;
            }

            void AddPart(Transform bone, string partName, Mesh mesh, Material mat, Vector3 pos, Vector3 scale)
            {
                if (bone == null || mesh == null || mat == null) return;
                var go = new GameObject("Breather_" + partName);
                go.layer = bone.gameObject.layer;
                go.transform.SetParent(bone, false);
                go.transform.localPosition = pos;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = scale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.enabled = false;
                parts.Add(r);
            }

            // Compact lower-face respirator cup, dual side filter pods, and head strap on the head bone.
            AddPart(head, "MaskCup", capsule, breatherBodyMat, new Vector3(0f, 0.115f, 0.095f), new Vector3(0.105f, 0.075f, 0.072f));
            AddPart(head, "FilterL", sphere, breatherFilterMat, new Vector3(-0.066f, 0.105f, 0.076f), new Vector3(0.046f, 0.052f, 0.052f));
            AddPart(head, "FilterR", sphere, breatherFilterMat, new Vector3( 0.066f, 0.105f, 0.076f), new Vector3(0.046f, 0.052f, 0.052f));
            AddPart(head, "MaskStrap", cube, breatherBodyMat, new Vector3(0f, 0.132f, 0.005f), new Vector3(0.212f, 0.020f, 0.212f));

            // Slim upper-back thermal/O2 micro-rebreather pack (noticeably sleeker than full EVA backpack).
            AddPart(spine, "RebreatherPack", cube, breatherBodyMat, new Vector3(0f, 0.23f, -0.130f), new Vector3(0.175f, 0.215f, 0.088f));
            AddPart(spine, "RebreatherStrip", cube, breatherIndicatorMat, new Vector3(0f, 0.28f, -0.176f), new Vector3(0.085f, 0.026f, 0.018f));
            return parts;
        }

        public static void ApplyBreatherGear(List<Renderer> breatherParts, bool shown, bool wearMask)
        {
            if (breatherParts == null) return;
            bool on = shown && wearMask;
            for (int i = 0; i < breatherParts.Count; i++)
                if (breatherParts[i] != null && breatherParts[i].enabled != on) breatherParts[i].enabled = on;
        }

        /// <summary>
        /// Show the right look. <paramref name="suitRenderer"/> keeps its enabled flag (the colonist's shown/hidden
        /// state); only whether it draws changes. Jumpsuit parts draw when shown and wearing jumpsuits/workwear.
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
