using GameDevTV.RTS.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Standing water sheet over the active camp while <see cref="MainGameColony.CampFlooded"/> is true.
    /// Uses a subdivided terrain-conforming mesh whose outer perimeter tucks beneath local terrain so
    /// flood water never floats in midair over sloped camp edges.
    /// </summary>
    public sealed class MainGameFloodWater : MonoBehaviour
    {
        public const float DepthMeters = 0.28f;
        public const float WidthMeters = 70f;
        const int GridRes = 24;

        GameObject sheet;
        Mesh sheetMesh;
        Vector3 lastCenter;
        bool hasBuiltMesh;
        float nextCheck;

        static bool activeFlood;
        static Vector3 activeCenter;
        static float activeWaterY;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            activeFlood = false;
            activeCenter = Vector3.zero;
            activeWaterY = float.NegativeInfinity;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("Main Game Flood Water");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameFloodWater>();
        }

        /// <summary>True when flood water currently covers this world XZ position; returns the water surface Y.</summary>
        public static bool TryGetActiveWaterLevel(Vector3 world, out float waterY)
        {
            if (activeFlood)
            {
                float half = WidthMeters * 0.5f;
                if (Mathf.Abs(world.x - activeCenter.x) <= half && Mathf.Abs(world.z - activeCenter.z) <= half)
                {
                    waterY = activeWaterY;
                    return true;
                }
            }
            waterY = float.NegativeInfinity;
            return false;
        }

        void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.5f;
            var c = MainGameController.IsActive ? MainGameController.Instance : null;
            bool flooded = c != null && c.Colony != null && c.Colony.CampFlooded;
            if (!flooded)
            {
                activeFlood = false;
                if (sheet != null) sheet.SetActive(false);
                return;
            }
            if (sheet == null) sheet = MakeSheet();
            Vector3 cp = c.CampCameraWorld() - Vector3.up * 2.5f;
            float centerY = ColonyTileGrid.SampleGroundY(cp);
            float waterY = centerY + DepthMeters;

            activeFlood = true;
            activeCenter = new Vector3(cp.x, centerY, cp.z);
            activeWaterY = waterY;

            if (!hasBuiltMesh || Vector2.Distance(new Vector2(cp.x, cp.z), new Vector2(lastCenter.x, lastCenter.z)) > 1.5f)
            {
                lastCenter = cp;
                hasBuiltMesh = true;
                RebuildConformingMesh(cp, waterY);
            }
            sheet.transform.position = Vector3.zero;
            sheet.SetActive(true);
        }

        void RebuildConformingMesh(Vector3 center, float waterY)
        {
            int n = GridRes + 1;
            var verts = new Vector3[n * n];
            var uvs = new Vector2[n * n];
            var tris = new int[GridRes * GridRes * 6];
            float half = WidthMeters * 0.5f;

            for (int iz = 0; iz < n; iz++)
            {
                float vz = iz / (float)GridRes;
                float wz = center.z + Mathf.Lerp(-half, half, vz);
                for (int ix = 0; ix < n; ix++)
                {
                    float vx = ix / (float)GridRes;
                    float wx = center.x + Mathf.Lerp(-half, half, vx);
                    float gy = ColonyTileGrid.SampleGroundY(new Vector3(wx, center.y, wz));

                    // Radial edge feather: smoothly tuck the outer 15% of the flood mesh beneath the ground
                    // so the sheet never floats off downhill slopes.
                    float ex = Mathf.Abs(vx * 2f - 1f);
                    float ez = Mathf.Abs(vz * 2f - 1f);
                    float edge = Mathf.Max(ex, ez);
                    float y = waterY;
                    if (edge > 0.85f)
                    {
                        float t = Mathf.InverseLerp(0.85f, 1.0f, edge);
                        y = Mathf.Lerp(waterY, Mathf.Min(waterY, gy - 0.12f), t);
                    }
                    verts[iz * n + ix] = new Vector3(wx, y, wz);
                    uvs[iz * n + ix] = new Vector2(vx, vz);
                }
            }

            int ti = 0;
            for (int iz = 0; iz < GridRes; iz++)
                for (int ix = 0; ix < GridRes; ix++)
                {
                    int i0 = iz * n + ix;
                    int i1 = i0 + 1;
                    int i2 = i0 + n;
                    int i3 = i2 + 1;
                    tris[ti++] = i0; tris[ti++] = i2; tris[ti++] = i1;
                    tris[ti++] = i1; tris[ti++] = i2; tris[ti++] = i3;
                }

            if (sheetMesh == null)
            {
                sheetMesh = new Mesh { name = "FloodWaterConformingMesh" };
                sheet.GetComponent<MeshFilter>().sharedMesh = sheetMesh;
            }
            sheetMesh.Clear();
            sheetMesh.vertices = verts;
            sheetMesh.uv = uvs;
            sheetMesh.triangles = tris;
            sheetMesh.RecalculateNormals();
            sheetMesh.RecalculateBounds();
        }

        static GameObject MakeSheet()
        {
            var go = new GameObject("Flood Water Sheet");
            go.layer = 2; // Ignore Raycast
            go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            var shader = Shader.Find("HDRP/Lit") ?? Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color");
            var mat = new Material(shader) { name = "FloodWaterMat", hideFlags = HideFlags.HideAndDontSave };
            var water = new Color(0.11f, 0.28f, 0.42f, 0.84f);
            if (mat.HasProperty("_SurfaceType")) mat.SetFloat("_SurfaceType", 1f);
            if (mat.HasProperty("_BlendMode")) mat.SetFloat("_BlendMode", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", water);
            else if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", water);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", water);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.92f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.04f);
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
            return go;
        }
    }
}
