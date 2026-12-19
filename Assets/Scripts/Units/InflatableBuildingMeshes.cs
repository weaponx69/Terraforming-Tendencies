using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// Pressurized inflatable building bodies (PROJECT_KNOWLEDGE item 45). Real-size Blender models,
    /// exported at game scale (0.4 units per metre, a 1.8 m colonist is 0.72 units) into
    /// Resources/InflatableBuildings. Sources live in ~/UnityProjects/tt-inflatables-staging/.
    /// The FBX submesh order follows Blender's material order, so this remaps every submesh by its
    /// material name prefix onto the library slots: 0 hull (softgoods), 1 steel, 2 pit, 3 glass, 4 trim.
    /// ColonyBuildingMeshLibrary.Build returns these first, so the baker and the reveal ghosts get them too.
    /// </summary>
    public static class InflatableBuildingMeshes
    {
        public const string ResourceFolder = "InflatableBuildings/";

        static readonly Dictionary<string, string> Files = new Dictionary<string, string>
        {
            { "Habitat", "TT_Inflatable_Habitat" },
            { "Urban Green Commons", "TT_Inflatable_Commons" },
            { "Science Lab", "TT_Inflatable_ScienceLab" },
            { "Solar Greenhouse", "TT_Inflatable_Greenhouse" },
            { "Inflatable Bio-Dome", "TT_Inflatable_BioDome" },
            { "Greenery Dome", "TT_Inflatable_GreeneryDome" },
            { "Command Center", "TT_Inflatable_CommandCenter" },
        };

        static readonly string[] SlotPrefixes = { "Hull", "Steel", "Pit", "Glass", "Trim" };

        public static bool IsInflatable(string buildingName) =>
            !string.IsNullOrEmpty(buildingName) && Files.ContainsKey(buildingName);

        /// <summary>A fresh 5-submesh copy for this building, or null when it is not an inflatable (or the model is missing).</summary>
        public static Mesh TryBuild(string buildingName)
        {
            if (!IsInflatable(buildingName)) return null;
            var root = Resources.Load<GameObject>(ResourceFolder + Files[buildingName]);
            if (root == null) return null;
            var filter = root.GetComponentInChildren<MeshFilter>(true);
            var renderer = filter != null ? filter.GetComponent<MeshRenderer>() : null;
            if (filter == null || filter.sharedMesh == null || renderer == null) return null;
            var src = filter.sharedMesh;
            if (!src.isReadable) return null;

            // Bake the node transform (identity today) so the pivot stays at the base centre.
            Matrix4x4 m = root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var verts = src.vertices;
            var normals = src.normals;
            for (int i = 0; i < verts.Length; i++) verts[i] = m.MultiplyPoint3x4(verts[i]);
            if (normals != null && normals.Length == verts.Length)
                for (int i = 0; i < normals.Length; i++) normals[i] = m.MultiplyVector(normals[i]).normalized;

            var slots = new List<int>[SlotPrefixes.Length];
            for (int s = 0; s < slots.Length; s++) slots[s] = new List<int>();
            var mats = renderer.sharedMaterials;
            for (int sub = 0; sub < src.subMeshCount; sub++)
            {
                string matName = sub < mats.Length && mats[sub] != null ? mats[sub].name : string.Empty;
                int slot = 0;
                for (int s = 0; s < SlotPrefixes.Length; s++)
                    if (matName.StartsWith(SlotPrefixes[s], System.StringComparison.OrdinalIgnoreCase)) { slot = s; break; }
                slots[slot].AddRange(src.GetTriangles(sub));
            }

            var mesh = new Mesh { name = Files[buildingName] };
            if (verts.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            if (normals != null && normals.Length == verts.Length) mesh.normals = normals;
            var uv = src.uv;
            if (uv != null && uv.Length == verts.Length) mesh.uv = uv;
            mesh.subMeshCount = SlotPrefixes.Length;
            for (int s = 0; s < SlotPrefixes.Length; s++) mesh.SetTriangles(slots[s], s);
            if (normals == null || normals.Length != verts.Length) mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
