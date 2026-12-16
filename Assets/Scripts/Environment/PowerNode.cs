using System.Collections.Generic;
using GameDevTV.RTS.Units;
using UnityEngine;
using System.Linq;
using GameDevTV.RTS.VisualScriptingStubs;

namespace GameDevTV.RTS.Environment
{
    /// <summary>
    /// Represents a power-grid connection point on a building.
    /// <para>
    /// Heavy logic (LineRenderer cord generation with Mathf.Sin jitter,
    /// OnDestroy foreach cleanup, BatteryNode charge checks) stays in C#.
    /// VS-visible surface exposes grid state, connection count, and the
    /// <see cref="ConnectTo"/> method for graph-driven power wiring.
    /// </para>
    /// </summary>
    [IncludeInSettings(true)]
    [RequireComponent(typeof(BaseBuilding))]
    public class PowerNode : MonoBehaviour
    {
        /// <summary>All power nodes directly connected to this one.</summary>
        [Inspectable]
        public List<PowerNode> ConnectedNodes = new List<PowerNode>();

        /// <summary>Visual cord GameObjects mapped by connected neighbor node.</summary>
        public Dictionary<PowerNode, GameObject> visualCords = new Dictionary<PowerNode, GameObject>();

        /// <summary>The building this power node is attached to.</summary>
        [Inspectable]
        public BaseBuilding Building { get; private set; }

        /// <summary>Number of directly connected power nodes. VS-friendly alternative to List.Count.</summary>
        [Inspectable]
        public int ConnectedNodeCount => ConnectedNodes.Count;

        /// <summary>True if this node has a BatteryNode with stored charge as backup.</summary>
        [Inspectable]
        public bool HasBatteryBackup =>
            TryGetComponent(out BatteryNode battery) && battery.HasCharge;

        /// <summary>True while StartTemporaryPower() backup cells are still active.</summary>
        [Inspectable]
        public bool HasTemporaryPower =>
            hasTemporaryPower && Time.time < temporaryPowerEndTime;

        /// <summary>
        /// True when this node does not need to draw from shared generation
        /// (starting CP backup cells or battery). Used by grid allocation.
        /// </summary>
        public bool IsSelfPowered => HasTemporaryPower || HasBatteryBackup;

        [SerializeField] private bool isGridPowered = false;

        /// <summary>
        /// Whether this node is receiving power from the grid.
        /// Setting this triggers <see cref="OnPowerStateChanged"/> if the
        /// effective <see cref="IsPowered"/> state changes.
        /// </summary>
        [Inspectable]
        public bool IsGridPowered
        {
            get => isGridPowered;
            set
            {
                bool wasPowered = IsPowered;
                isGridPowered = value;
                if (IsPowered != wasPowered)
                {
                    OnPowerStateChanged?.Invoke(IsPowered);
                }
            }
        }

        [Header("Temporary Startup Power")]
        [SerializeField] private float temporaryPowerDuration = 90f; // 90 seconds
        private float temporaryPowerEndTime;
        private bool hasTemporaryPower = false;

        public void StartTemporaryPower()
        {
            hasTemporaryPower = true;
            temporaryPowerEndTime = Time.time + temporaryPowerDuration;
        }

        /// <summary>
        /// Effective power state: true if grid-powered OR has battery backup.
        /// Read by Flow Graphs to branch on power-loss events.
        /// </summary>
        [Inspectable]
        public bool IsPowered
        {
            get
            {
                if (hasTemporaryPower)
                {
                    if (Time.time < temporaryPowerEndTime)
                    {
                        return true;
                    }
                    else
                    {
                        hasTemporaryPower = false;
                    }
                }

                if (isGridPowered) return true;
                if (TryGetComponent(out BatteryNode battery) && battery.HasCharge) return true;
                return false;
            }
        }

        /// <summary>Fires when <see cref="IsPowered"/> changes. Subscribe in C# or via a VS Custom Event listener.</summary>
        public event System.Action<bool> OnPowerStateChanged;

        private void Awake()
        {
            Building = GetComponent<BaseBuilding>();
        }

        private void Start()
        {
            PowerGridManager.RegisterNode(this);
            
            // Command Post starting backup power cells
            if (Building != null && Building.BuildingSO != null && 
                Building.BuildingSO.Name.Contains("Command", System.StringComparison.OrdinalIgnoreCase))
            {
                StartTemporaryPower();
            }
        }

        private void OnDestroy()
        {
            PowerGridManager.UnregisterNode(this);
            foreach (var kvp in visualCords.ToList())
            {
                if (kvp.Value != null)
                {
                    Destroy(kvp.Value);
                }
                if (kvp.Key != null)
                {
                    kvp.Key.visualCords.Remove(this);
                }
            }
            visualCords.Clear();

            foreach(var node in ConnectedNodes.ToList())
            {
                if (node != null)
                {
                    node.ConnectedNodes.Remove(this);
                }
            }
            PowerGridManager.RecalculateGrids();
        }

        /// <summary>
        /// Severs the connection to another node, cleaning up visual tubes.
        /// </summary>
        public void DisconnectFrom(PowerNode other)
        {
            if (other == null) return;
            if (ConnectedNodes.Contains(other)) ConnectedNodes.Remove(other);
            if (other.ConnectedNodes.Contains(this)) other.ConnectedNodes.Remove(this);

            if (visualCords.TryGetValue(other, out GameObject cord))
            {
                if (cord != null) Destroy(cord);
                visualCords.Remove(other);
            }
            if (other.visualCords.TryGetValue(this, out GameObject otherCord))
            {
                if (otherCord != null) Destroy(otherCord);
                other.visualCords.Remove(this);
            }

            PowerGridManager.RecalculateGrids();
        }

        /// <summary>
        /// Connects this power node to another, creating a pressurized tube connection
        /// and recalculating the power grid.
        /// </summary>
        [Inspectable]
        public void ConnectTo(PowerNode other)
        {
            if (other == null || other == this) return;
            if (!ConnectedNodes.Contains(other)) ConnectedNodes.Add(other);
            if (!other.ConnectedNodes.Contains(this)) other.ConnectedNodes.Add(this);
            
            PowerGridManager.RecalculateGrids();

            // Brian t685u: power links create no tube at all ("Why cant you completely get rid of the tube?").
            // No PowerCord_ object, LineRenderer, PressurizedTube or collider. The link (ConnectedNodes) and the grid
            // recalculation above are unchanged; the thin yellow ground cable (MainGamePowerCableVisuals) is the only
            // visible power line. visualCords stays empty, so colonists no longer tube-transit on power links and walk.
            // The clear E.T.-style walkthrough tube as an optional build is future work needing Brian's approval.
        }
    }
}
