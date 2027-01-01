using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// HGW-431: shows the finished Blender Age I inflatable Hydroponics (hgw427_hydro) in place of the
    /// procedural placeholder. Visual only: no colliders, no gameplay state.
    /// Imported and materialised like the QRF rescue rover (HGW-429) and the Mars buildings library:
    /// FBX under Resources/Models/MarsBuildings/Hydroponics, materials not imported, one HDRP/Lit material
    /// with the 4K albedo, mask map, normal and emissive maps. True scale (uniform 1), pad centre at the origin.
    /// </summary>
    public sealed class HydroponicsModelVisual : MonoBehaviour
    {
        public const string VisualName = "hgw427_hydro";
        const string PrefabPath = "Models/MarsBuildings/Hydroponics/hgw427_hydro_prefab";

        static GameObject prefab;

        public static void Ensure(GameObject buildingRoot)
        {
            if (buildingRoot == null || !Application.isPlaying) return;
            if (buildingRoot.GetComponent<HydroponicsModelVisual>() == null)
                buildingRoot.AddComponent<HydroponicsModelVisual>();
        }

        void LateUpdate() => Attach();

        void Attach()
        {
            Transform meshT = null;
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf != null && mf.gameObject.name == "Building Mesh") { meshT = mf.transform; break; }
            }
            if (meshT == null) return;
            var mr = meshT.GetComponent<MeshRenderer>();
            bool placeholderShown = meshT.gameObject.activeInHierarchy && (mr == null || mr.enabled);

            var existing = transform.Find(VisualName);
            if (existing == null)
            {
                if (prefab == null) prefab = Resources.Load<GameObject>(PrefabPath);
                if (prefab == null) return;
                var go = Instantiate(prefab, transform, false);
                go.name = VisualName;
                go.transform.localPosition = Vector3.zero;
                // Keep the imported FBX root rotation (axis conversion); yaw follows the building root.
                go.transform.localRotation = prefab.transform.localRotation;
                go.transform.localScale = Vector3.one; // true scale
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
                existing = go.transform;
            }

            // The placeholder mesh stays assigned (selection, bounds and construction code keep working) but is not drawn.
            if (mr != null && mr.enabled) mr.enabled = false;
            foreach (var tr in GetComponentsInChildren<Transform>(true))
            {
                if (tr == null || tr.name != MarsCustomBuildingLibrary.CustomVisualName) continue;
                foreach (var rr in tr.GetComponentsInChildren<Renderer>(true))
                    if (rr != null && rr.enabled) rr.enabled = false;
            }

            // Construction hides the placeholder renderers until the building is finished; follow that.
            bool show = placeholderShown || !IsUnderConstruction();
            if (!meshT.gameObject.activeInHierarchy) show = false;
            if (existing.gameObject.activeSelf != show) existing.gameObject.SetActive(show);
        }

        bool IsUnderConstruction()
        {
            var c = GetComponent<GameDevTV.RTS.MainGame.MainGameConstruction>();
            if (c == null) c = GetComponentInParent<GameDevTV.RTS.MainGame.MainGameConstruction>();
            return c != null && c.enabled && !c.IsFinished;
        }
    }
}
