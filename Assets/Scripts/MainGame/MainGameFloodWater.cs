using UnityEngine;
using GameDevTV.RTS.Player;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK t606u: flood water in the camp view while the camp in view is flooded (Hellas, no levee). A flat water sheet a little
    /// above the ground at the Command Post: low ground goes under, high ground pokes through. No collider, so clicks pass.
    /// </summary>
    public sealed class MainGameFloodWater : MonoBehaviour
    {
        /// <summary>STARTING VALUES (2026-12-15): water depth above the Command Post ground and the sheet's width in metres.</summary>
        public const float DepthMeters = 0.8f;
        public const float WidthMeters = 220f;

        GameObject sheet;
        float nextCheck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("Main Game Flood Water");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameFloodWater>();
        }

        void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.5f;
            var c = MainGameController.IsActive ? MainGameController.Instance : null;
            bool flooded = c != null && c.Colony != null && c.Colony.CampFlooded;
            if (!flooded)
            {
                if (sheet != null) sheet.SetActive(false);
                return;
            }
            if (sheet == null) sheet = MakeSheet();
            Vector3 cp = c.CampCameraWorld() - Vector3.up * 2.5f;
            float y = ColonyTileGrid.SampleGroundY(cp) + DepthMeters;
            sheet.transform.position = new Vector3(cp.x, y, cp.z);
            sheet.SetActive(true);
        }

        static GameObject MakeSheet()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Plane);
            go.name = "Flood Water Sheet";
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.layer = 2; // Ignore Raycast
            go.transform.localScale = new Vector3(WidthMeters / 10f, 1f, WidthMeters / 10f);
            var shader = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color");
            var mat = new Material(shader);
            var water = new Color(0.16f, 0.36f, 0.52f, 1f);
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", water);
            else if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", water);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", water);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }
}
