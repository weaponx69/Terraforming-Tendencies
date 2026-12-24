using TMPro;
using UnityEngine;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-34 (t99u): a persistent ICE SIGNAL ring on the tile Orbital Scan pinged, until Survey reveals it.
    /// Lives outside MainGameIceMarkers / MainGameDroneScan (those files stay locked).
    /// </summary>
    public class MainGameOrbitalSignal : MonoBehaviour
    {
        public static MainGameOrbitalSignal Instance { get; private set; }

        const float HoldSeconds = 2f;
        const float RingRadius = 1.35f;
        int tile = -1;
        GameObject marker;
        string kind = "ice";

        public static MainGameOrbitalSignal Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("MainGameOrbitalSignal");
            Instance = go.AddComponent<MainGameOrbitalSignal>();
            return Instance;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void LateUpdate()
        {
            if (tile < 0) return;
            var colony = MainGameController.Instance?.Colony;
            if (colony == null || tile >= colony.Board.Tiles.Count)
            {
                Clear();
                return;
            }
            if (colony.Board.At(tile).Revealed)
                Clear();
        }

        /// <summary>
        /// After Orbital Scan spends energy and flies the camera. Returns the player-facing note,
        /// or null if there was no board target (caller keeps the older ping line).
        /// </summary>
        public static string ActivateFromScan()
        {
            Ensure();
            PlayerInput.NextCameraFlyHoldSeconds = HoldSeconds;
            var ice = MainGameIceMarkers.Instance;
            if (ice == null || !ice.TryGetNearestSurveyBoardTile(out int tileIndex, out Vector3 world))
                return null;

            var colony = MainGameController.Instance?.Colony;
            var ctrl = MainGameController.Instance;
            string labelKind = "ice";
            if (colony != null && tileIndex >= 0 && tileIndex < colony.Board.Tiles.Count)
            {
                var t = colony.Board.At(tileIndex);
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier && t.DepositLeft > 0)
                    labelKind = "minerals";
            }

            Instance.Show(tileIndex, world, labelKind);

            int dist = 0;
            string dir = "away";
            if (colony != null && ctrl != null)
            {
                int home = -1;
                for (int i = 0; i < colony.Board.Tiles.Count; i++)
                    if (colony.Board.At(i).Building == MainGameBuildingId.CommandPost) { home = i; break; }
                if (home >= 0)
                {
                    dist = colony.Dist(home, tileIndex);
                    if (ctrl.TryGetCell(tileIndex, out Vector2Int cell) && ctrl.TryGetCell(home, out Vector2Int homeCell))
                    {
                        Vector3 icePos = ColonyTileGrid.CellToWorldOnGround(cell);
                        Vector3 camp = ColonyTileGrid.CellToWorldOnGround(homeCell);
                        Vector3 delta = icePos - camp;
                        delta.y = 0f;
                        dir = Compass(delta);
                    }
                }
            }

            string note = $"Orbital Scan: {labelKind} signal about {dist} tiles {dir} of the ship. Survey there.";
            MainGameRadioChatter.OnOrbitalScan(colony, labelKind, dist, dir);
            return note;
        }

        void Show(int tileIndex, Vector3 world, string labelKind)
        {
            Clear();
            tile = tileIndex;
            kind = labelKind;
            if (world == default && MainGameController.Instance != null
                && MainGameController.Instance.TryGetCell(tileIndex, out Vector2Int cell))
                world = ColonyTileGrid.CellToWorldOnHighestGround(cell);

            marker = new GameObject("OrbitalIceSignal");
            marker.transform.SetParent(transform, false);
            marker.transform.position = world;

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Ring";
            ring.transform.SetParent(marker.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            ring.transform.localScale = new Vector3(RingRadius * 2f, 0.04f, RingRadius * 2f);
            Object.Destroy(ring.GetComponent<Collider>());
            Tint(ring, new Color(1f, 0.92f, 0.15f, 0.95f));

            var inner = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            inner.name = "RingInner";
            inner.transform.SetParent(marker.transform, false);
            inner.transform.localPosition = new Vector3(0f, 0.09f, 0f);
            inner.transform.localScale = new Vector3(RingRadius * 1.55f, 0.03f, RingRadius * 1.55f);
            Object.Destroy(inner.GetComponent<Collider>());
            Tint(inner, new Color(0.15f, 0.12f, 0.05f, 0.85f));

            var beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beacon.name = "Beacon";
            beacon.transform.SetParent(marker.transform, false);
            beacon.transform.localPosition = new Vector3(0f, 2.4f, 0f);
            beacon.transform.localScale = new Vector3(0.12f, 2.4f, 0.12f);
            Object.Destroy(beacon.GetComponent<Collider>());
            Tint(beacon, new Color(1f, 0.95f, 0.35f, 0.9f));

            string text = labelKind == "minerals" ? "MINERALS SIGNAL" : "ICE SIGNAL";
            MainGameWorldQuestionLabel.CreateLabel(
                marker.transform,
                text,
                18f,
                new Color(1f, 0.95f, 0.25f, 1f),
                "SignalLabel");
        }

        public void Clear()
        {
            tile = -1;
            if (marker != null)
            {
                Destroy(marker);
                marker = null;
            }
        }

        static void Tint(GameObject go, Color c)
        {
            var rend = go.GetComponent<MeshRenderer>();
            if (rend == null) return;
            var shader = Shader.Find("HDRP/Unlit")
                         ?? Shader.Find("Unlit/Color")
                         ?? Shader.Find("Standard");
            var mat = new Material(shader);
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", c);
            else if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            mat.color = c;
            rend.sharedMaterial = mat;
        }

        static string Compass(Vector3 flat)
        {
            if (flat.sqrMagnitude < 0.01f) return "from";
            float ang = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            if (ang < 0f) ang += 360f;
            string[] dirs = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int i = Mathf.RoundToInt(ang / 45f) % 8;
            return dirs[i];
        }
    }
}
