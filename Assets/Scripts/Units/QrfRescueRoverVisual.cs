using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// HGW-429: shows the accepted v31c QRF rescue rover (veh_qrf_rescue_rover) parked at the QRF Station bay,
    /// in place of the old procedural block rover. Visual only: no colliders, no gameplay state.
    /// HGW-427: the true-scale Age I inflatable QRF Station now exists, so the rover is back at true 1:1 scale
    /// (authored 5.514 m long) and parked on the pad outside the sealed vehicle bay door.
    /// </summary>
    public sealed class QrfRescueRoverVisual : MonoBehaviour
    {
        public const string VisualName = "veh_qrf_rescue_rover";
        const string PrefabPath = "Models/MarsBuildings/QrfRover/veh_qrf_rescue_rover_prefab";

        // hgw427_qrf, building-local, imported at scale 1: Vehicle_Bay_Doors span x -2.08..2.08, z 3.70..4.12,
        // y 0.25..4.03. The door faces +Z. Foundation pad top is y = 0.25.
        const float BayDoorOuterZ = 4.12f;
        const float BayDoorCenterX = 0f;
        const float PadTopY = 0.25f;
        // Rover prefab bounds at scale 1: x -2.765..2.749 (length 5.514, front +X), y min -0.012, z -1.656..1.656.
        const float ModelHalfLength = 2.757f;
        const float ModelBottomY = -0.012f;

        static GameObject prefab;

        public static void Ensure(GameObject stationRoot)
        {
            if (stationRoot == null || !Application.isPlaying) return;
            if (stationRoot.GetComponent<QrfRescueRoverVisual>() == null)
                stationRoot.AddComponent<QrfRescueRoverVisual>();
        }

        void LateUpdate() => Attach();

        void Attach()
        {
            var existing = transform.Find(VisualName);
            var station = transform.Find(QrfStationModelVisual.VisualName);
            bool stationVisible = station != null && station.gameObject.activeInHierarchy;
            if (existing != null)
            {
                if (existing.gameObject.activeSelf != stationVisible) existing.gameObject.SetActive(stationVisible);
                return;
            }
            if (station == null) return;
            if (prefab == null) prefab = Resources.Load<GameObject>(PrefabPath);
            if (prefab == null) return;
            var go = Instantiate(prefab, transform, false);
            go.name = VisualName;
            go.transform.localScale = Vector3.one; // true 1:1 scale
            // Model front is +X. Yaw +90 turns the nose toward the bay door (-Z), so the rover sits outside the door.
            go.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            go.transform.localPosition = new Vector3(
                BayDoorCenterX,
                PadTopY - ModelBottomY,
                BayDoorOuterZ + ModelHalfLength);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            go.SetActive(stationVisible);
        }
    }
}
