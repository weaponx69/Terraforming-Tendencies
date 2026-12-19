using UnityEngine;

namespace GameDevTV.RTS.Environment
{
    /// <summary>
    /// Sharpens visible planet mesh relief and normals for craggier Martian ridges (visual only).
    /// </summary>
    public static class PlanetSurfaceMeshEnhancement
    {
        const float CreaseCos = 0.42f; // ~65° — cliff faces read harder against the butterscotch sky

        /// <summary>Re-sample vertex Y from the authoritative height field (DEM + Mars enhance + landing flatten).</summary>
        public static void ResyncMeshHeights(Mesh mesh, int gridWidth, int gridHeight, float cellSize,
            Vector3 landingLocal, PlanetConfig config)
        {
            if (mesh == null || config == null || gridWidth < 1 || gridHeight < 1) return;
            var p = PlanetTerrainBuilder.MakeParams(config, cellSize, landingLocal);
            Vector3[] verts = mesh.vertices;
            int expect = (gridWidth + 1) * (gridHeight + 1);
            if (verts == null || verts.Length != expect) return;

            for (int i = 0; i < verts.Length; i++)
            {
                float wx = verts[i].x;
                float wz = verts[i].z;
                verts[i].y = PlanetTerrainBuilder.SampleWorldY(wx, wz, in p);
            }

            mesh.vertices = verts;
            mesh.RecalculateBounds();
            ApplyCraggyNormals(mesh, gridWidth, gridHeight);
        }

        /// <summary>Split normals on steep triangles so ridge crests and cliff faces catch stronger light contrast.</summary>
        public static void ApplyCraggyNormals(Mesh mesh, int gridWidth, int gridHeight)
        {
            if (mesh == null) return;
            mesh.RecalculateNormals();
            int[] tris = mesh.triangles;
            Vector3[] verts = mesh.vertices;
            Vector3[] normals = mesh.normals;
            if (tris == null || verts == null || normals == null || tris.Length < 3) return;

            var accum = new Vector3[verts.Length];
            var weight = new float[verts.Length];
            var sharp = new bool[tris.Length / 3];

            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t];
                int i1 = tris[t + 1];
                int i2 = tris[t + 2];
                Vector3 e1 = verts[i1] - verts[i0];
                Vector3 e2 = verts[i2] - verts[i0];
                Vector3 face = Vector3.Cross(e1, e2);
                float area = face.magnitude;
                if (area < 1e-6f) continue;
                face /= area;

                int ti = t / 3;
                float nd0 = Vector3.Dot(face, normals[i0]);
                float nd1 = Vector3.Dot(face, normals[i1]);
                float nd2 = Vector3.Dot(face, normals[i2]);
                sharp[ti] = nd0 < CreaseCos || nd1 < CreaseCos || nd2 < CreaseCos;

                for (int k = 0; k < 3; k++)
                {
                    int vi = tris[t + k];
                    accum[vi] += face * area;
                    weight[vi] += area;
                }
            }

            for (int t = 0; t < tris.Length; t += 3)
            {
                if (!sharp[t / 3]) continue;
                int i0 = tris[t];
                int i1 = tris[t + 1];
                int i2 = tris[t + 2];
                Vector3 e1 = verts[i1] - verts[i0];
                Vector3 e2 = verts[i2] - verts[i0];
                Vector3 face = Vector3.Cross(e1, e2);
                float area = face.magnitude;
                if (area < 1e-6f) continue;
                face /= area;
                // Bias vertex normals toward the face normal on steep triangles (harder cliff read).
                float w = area * 2.5f;
                accum[i0] += face * w;
                accum[i1] += face * w;
                accum[i2] += face * w;
                weight[i0] += w;
                weight[i1] += w;
                weight[i2] += w;
            }

            var outNormals = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                if (weight[i] > 1e-5f)
                    outNormals[i] = (accum[i] / weight[i]).normalized;
                else
                    outNormals[i] = normals[i];
            }

            mesh.normals = outNormals;
            mesh.RecalculateTangents();
        }

        /// <summary>Blend seam normals on torus wrap edges (after craggy pass).</summary>
        public static void WeldTorusSeamNormals(Mesh mesh, int gridWidth, int gridHeight)
        {
            if (mesh == null || gridWidth < 1 || gridHeight < 1) return;
            Vector3[] normals = mesh.normals;
            if (normals == null || normals.Length != (gridWidth + 1) * (gridHeight + 1)) return;

            int stride = gridWidth + 1;
            for (int y = 0; y <= gridHeight; y++)
            {
                int left = y * stride;
                int right = left + gridWidth;
                Vector3 avg = (normals[left] + normals[right]).normalized;
                normals[left] = avg;
                normals[right] = avg;
            }

            for (int x = 0; x <= gridWidth; x++)
            {
                int bottom = x;
                int top = gridHeight * stride + x;
                Vector3 avg = (normals[bottom] + normals[top]).normalized;
                normals[bottom] = avg;
                normals[top] = avg;
            }

            mesh.normals = normals;
        }
    }
}