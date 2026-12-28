using System.Collections.Generic;
using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Item 50 (Brian t749u, 2026-12-16): faint square grid overlay while a building ghost is out
    /// (<see cref="PlayerInput.PlacementGhostActive"/>). Thin translucent lines follow the aligned cell boundaries of
    /// <see cref="ColonyTileGrid"/> around the ghost, fading out with distance, and the cell under the ghost gets a soft fill
    /// and a brighter outline so neat rows and blocks line up at a glance. Hidden as soon as placement ends.
    /// One small unlit mesh, rebuilt only when the ghost moves to another cell.
    /// </summary>
    public static class MainGamePlacementGridOverlay
    {
        const int RadiusCells = 5;      // cells drawn each way around the ghost
        const float LineWidth = 0.05f;  // grid line width (m)
        const float EdgeWidth = 0.11f;  // highlighted cell outline width (m)
        const float Lift = 0.07f;       // above the drawn ground, so lines never sink into the dirt
        const float SampleStep = 0.6f;  // ground-following resolution along a line

        static readonly Color LineColor = new Color(0.66f, 0.86f, 1f, 0.30f);
        static readonly Color CellFill = new Color(0.42f, 0.80f, 1f, 0.16f);
        static readonly Color CellEdge = new Color(0.75f, 0.95f, 1f, 0.85f);

        static GameObject go;
        static Mesh mesh;
        static Vector2Int lastCell;
        static bool built;
        static readonly List<Vector3> verts = new();
        static readonly List<Color> colors = new();
        static readonly List<int> tris = new();

        public static void Tick()
        {
            if (!MainGameController.IsActive || MainGameZonedPlacementPads.IsOverlayVisible)
            {
                Hide();
                return;
            }
            if (!PlayerInput.TryGetPlacementGhostPosition(out Vector3 ghost))
            {
                Hide();
                return;
            }
            Vector2Int cell = ColonyTileGrid.WorldToCell(ghost);
            Ensure();
            if (!go.activeSelf) go.SetActive(true);
            if (built && cell == lastCell) return;
            Rebuild(cell);
            lastCell = cell;
            built = true;
        }

        public static void Hide()
        {
            if (go != null && go.activeSelf) go.SetActive(false);
            built = false;
        }

        static void Ensure()
        {
            if (go != null) return;
            go = new GameObject("Placement Grid Overlay");
            mesh = new Mesh { name = "PlacementGridOverlay" };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            // Sprites/Default: unlit, alpha-blended, vertex colours, double-sided.
            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("HDRP/Unlit");
            mr.sharedMaterial = new Material(shader) { name = "PlacementGridOverlay", renderQueue = 3100 };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        static void Rebuild(Vector2Int cell)
        {
            verts.Clear(); colors.Clear(); tris.Clear();
            Vector3 c = ColonyTileGrid.CellToWorld(cell, 0f);
            float cs = ColonyTileGrid.ColumnSpacing, rs = ColonyTileGrid.RowSpacing;
            Vector2 half = ColonyTileGrid.CellHalfExtents;
            float x0 = c.x - (RadiusCells + 0.5f) * cs, x1 = c.x + (RadiusCells + 0.5f) * cs;
            float z0 = c.z - (RadiusCells + 0.5f) * rs, z1 = c.z + (RadiusCells + 0.5f) * rs;
            float fadeRadius = RadiusCells * Mathf.Max(cs, rs);

            // Cell boundary lines: x = centre ± (k + 0.5) columns, z = centre ± (k + 0.5) rows.
            for (int k = -RadiusCells - 1; k <= RadiusCells; k++)
            {
                float x = c.x + (k + 0.5f) * cs;
                AddLine(new Vector3(x, 0f, z0), new Vector3(x, 0f, z1), LineWidth, LineColor, c, fadeRadius);
                float z = c.z + (k + 0.5f) * rs;
                AddLine(new Vector3(x0, 0f, z), new Vector3(x1, 0f, z), LineWidth, LineColor, c, fadeRadius);
            }

            // Highlighted cell under the ghost: soft fill + brighter square outline.
            AddFill(c, half);
            Vector3 a = new Vector3(c.x - half.x, 0f, c.z - half.y), b = new Vector3(c.x + half.x, 0f, c.z - half.y);
            Vector3 d = new Vector3(c.x + half.x, 0f, c.z + half.y), e = new Vector3(c.x - half.x, 0f, c.z + half.y);
            AddLine(a, b, EdgeWidth, CellEdge, c, 0f);
            AddLine(b, d, EdgeWidth, CellEdge, c, 0f);
            AddLine(d, e, EdgeWidth, CellEdge, c, 0f);
            AddLine(e, a, EdgeWidth, CellEdge, c, 0f);

            mesh.Clear();
            mesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }

        static Vector3 OnGround(float x, float z)
        {
            var p = new Vector3(x, 0f, z);
            float y = ColonyTileGrid.SampleGroundY(p);
            p.y = (float.IsNaN(y) || float.IsInfinity(y) ? 0f : y) + Lift;
            return p;
        }

        /// <summary>Flat ribbon from a to b that follows the drawn ground. fadeRadius 0 = no distance fade.</summary>
        static void AddLine(Vector3 a, Vector3 b, float width, Color color, Vector3 center, float fadeRadius)
        {
            Vector3 dir = b - a; dir.y = 0f;
            float len = dir.magnitude;
            if (len < 0.01f) return;
            dir /= len;
            Vector3 side = new Vector3(-dir.z, 0f, dir.x) * (width * 0.5f);
            int n = Mathf.Max(2, Mathf.CeilToInt(len / SampleStep) + 1);
            int start = verts.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)(n - 1));
                Vector3 g = OnGround(p.x, p.z);
                Color col = color;
                if (fadeRadius > 0f)
                {
                    float dist = Mathf.Sqrt(ColonyTileGrid.HorizontalDistSq(g, center));
                    col.a *= 1f - Mathf.SmoothStep(0f, 1f, dist / fadeRadius);
                }
                verts.Add(g - side); colors.Add(col);
                verts.Add(g + side); colors.Add(col);
                if (i == 0) continue;
                int v = start + i * 2;
                tris.Add(v - 2); tris.Add(v); tris.Add(v - 1);
                tris.Add(v - 1); tris.Add(v); tris.Add(v + 1);
            }
        }

        /// <summary>Soft translucent fill over one cell, as a small ground-following patch.</summary>
        static void AddFill(Vector3 c, Vector2 half)
        {
            const int Div = 5;
            int start = verts.Count;
            for (int iz = 0; iz <= Div; iz++)
                for (int ix = 0; ix <= Div; ix++)
                {
                    float x = c.x - half.x + 2f * half.x * ix / Div;
                    float z = c.z - half.y + 2f * half.y * iz / Div;
                    verts.Add(OnGround(x, z) - Vector3.up * 0.01f);
                    colors.Add(CellFill);
                }
            for (int iz = 0; iz < Div; iz++)
                for (int ix = 0; ix < Div; ix++)
                {
                    int i = start + iz * (Div + 1) + ix;
                    tris.Add(i); tris.Add(i + Div + 1); tris.Add(i + 1);
                    tris.Add(i + 1); tris.Add(i + Div + 1); tris.Add(i + Div + 2);
                }
        }
    }
}
