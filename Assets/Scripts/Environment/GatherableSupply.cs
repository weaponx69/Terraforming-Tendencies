using System;
using GameDevTV.RTS.EventBus;
using GameDevTV.RTS.Events;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;
using GameDevTV.RTS.VisualScriptingStubs;

namespace GameDevTV.RTS.Environment
{
    /// <summary>
    /// A gatherable resource node on the planet surface.
    /// <para>
    /// Heavy logic (gather math, renderer loops, culled-visuals mesh construction,
    /// WorldToScreenPoint labels) is intentionally kept in C#.
    /// The VS-visible surface — <see cref="DepletionRatio"/>, <see cref="IsExhausted"/>,
    /// and the four <c>[Inspectable]</c> interaction methods — lets companion Flow Graphs
    /// react to proximity and depletion events without duplicating any formulas.
    /// </para>
    /// </summary>
    [IncludeInSettings(true)]
    [SelectionBase]
    public class GatherableSupply : MonoBehaviour, IGatherable, IHideable
    {
        // ── Inspector / VS-visible data properties ────────────────────────────

        /// <summary>The ScriptableObject defining this resource's type and parameters.</summary>
        [Inspectable]
        [field: SerializeField] public SupplySO Supply { get; set; }

        /// <summary>Current amount of resource remaining on this node.</summary>
        [Inspectable]
        [field: SerializeField] public int Amount { get; set; }

        /// <summary>True while a drone has an active gather lock on this node.</summary>
        [Inspectable]
        [field: SerializeField] public bool IsBusy { get; private set; }

        /// <summary>True when this node is within a unit's vision radius.</summary>
        [Inspectable]
        [field: SerializeField] public bool IsVisible { get; private set; }

        public Transform Transform => this == null ? null : transform;

        // ── VS-visible computed state ─────────────────────────────────────────

        /// <summary>
        /// Normalised depletion ratio [0, 1]. 1 = full, 0 = exhausted.
        /// Flow Graph nodes read this to branch on threshold crossings without
        /// repeating the Amount / MaxAmount division.
        /// </summary>
        [Inspectable]
        public float DepletionRatio =>
            (Supply != null && Supply.MaxAmount > 0)
                ? Mathf.Clamp01((float)Amount / Supply.MaxAmount)
                : 1f;

        /// <summary>
        /// True the frame the resource reaches zero (before <c>Destroy</c> is called).
        /// Exposed so a companion Flow Graph can fire a one-shot exhaustion event
        /// without polling <see cref="Amount"/> directly.
        /// </summary>
        [Inspectable]
        public bool IsExhausted => Amount <= 0;

        // ── Static registry ───────────────────────────────────────────────────
        public static readonly System.Collections.Generic.List<GatherableSupply> ActiveSupplies = new();

        private void OnEnable()
        {
            if (!ActiveSupplies.Contains(this))
            {
                ActiveSupplies.Add(this);
            }
            GatherableSupplyLabelOverlay.Ensure();
        }

        private void OnDisable()
        {
            ActiveSupplies.Remove(this);
        }

        private Placeholder culledVisuals;
        private Renderer[] renderers = Array.Empty<Renderer>();
        private ParticleSystem[] particleSystems = Array.Empty<ParticleSystem>();
        private Collider[] colliders = Array.Empty<Collider>();

        public event IHideable.VisibilityChangeEvent OnVisibilityChanged;

        private void Awake()
        {
            renderers = GetComponentsInChildren<Renderer>();
            particleSystems = GetComponentsInChildren<ParticleSystem>();
            colliders = GetComponentsInChildren<Collider>();
        }

        /// <summary>
        /// Enables or disables all colliders on this node.
        /// Callable from a Flow Graph when revealing/hiding the node.
        /// </summary>
        [Inspectable]
        public void ToggleColliders(bool enabled)
        {
            foreach (Collider c in colliders)
            {
                if (c != null) c.enabled = enabled;
            }
        }

        private Vector3 initialScale;

        private void Start()
        {
            initialScale = transform.localScale;
            Amount = Supply != null ? Supply.MaxAmount : 100;
            Bus<SupplySpawnEvent>.Raise(Owner.Unowned, new SupplySpawnEvent(this));

            if (TryGetComponent<HiddenResource>(out var hr) && !hr.IsDiscovered)
            {
                OnLoseVisibility();
            }
        }

        private void OnDestroy()
        {
            Bus<SupplyDepletedEvent>.Raise(Owner.Unowned, new SupplyDepletedEvent(this));

            // --- FIX: Destroy the culledVisuals GameObject if it exists ---
            if (culledVisuals != null)
            {
                Destroy(culledVisuals.gameObject);
            }
        }

        /// <summary>
        /// Attempts to acquire a gather lock on this node.
        /// Returns <c>true</c> if the lock was granted; <c>false</c> if already busy.
        /// Callable from a Flow Graph to initiate a gather sequence.
        /// </summary>
        [Inspectable]
        public bool BeginGather()
        {
            if (IsBusy)
            {
                return false;
            }

            IsBusy = true;
            return true;
        }

        /// <summary>
        /// Releases the gather lock, deducts resources, and returns the amount gathered.
        /// Heavy math (Mathf.Min, parent ghost sync, scale ratio) stays in C#.
        /// Callable from a Flow Graph as the terminal node of a gather sequence.
        /// </summary>
        [Inspectable]
        public int EndGather()
        {
            IsBusy = false;
            int gatherRate = Supply != null ? Supply.AmountPerGather : 10;
            int amountGathered = Mathf.Min(gatherRate, Amount);
            Amount -= amountGathered;

            // --- FIX: Deplete parent if this is a ghost ---
            if (transform.parent != null && transform.parent.GetComponent<GatherableSupply>() is GatherableSupply original)
            {
                original.Amount -= amountGathered;
                if (original.Supply != null && original.Supply.MaxAmount > 0)
                {
                    float originalRatio = (float)original.Amount / original.Supply.MaxAmount;
                    original.transform.localScale = original.initialScale * Mathf.Clamp(originalRatio, 0.3f, 1f);
                }
                if (original.Amount <= 0) Destroy(original.gameObject);
            }

            if (Amount <= 0)
            {
                Destroy(gameObject);
            }
            else if (Supply != null && Supply.MaxAmount > 0)
            {
                float ratio = (float)Amount / Supply.MaxAmount;
                transform.localScale = initialScale * Mathf.Clamp(ratio, 0.3f, 1f);
            }

            return amountGathered;
        }

        /// <summary>
        /// Cancels an in-progress gather without deducting resources.
        /// Callable from a Flow Graph on unit death or command override.
        /// </summary>
        [Inspectable]
        public void AbortGather()
        {
            IsBusy = false;
        }

        /// <summary>
        /// Sets fog-of-war visibility on this node.
        /// Renderer toggling and culled-visuals mesh construction remain in C#;
        /// only the boolean intent is exposed to VS.
        /// </summary>
        [Inspectable]
        public void SetVisible(bool isVisible)
        {
            if (TryGetComponent<HiddenResource>(out var hr) && !hr.IsDiscovered)
            {
                isVisible = false;
            }

            if (isVisible == IsVisible) return;

            IsVisible = isVisible;
            OnVisibilityChanged?.Invoke(this, isVisible);

            if (IsVisible)
            {
                OnGainVisibility();
            }
            else
            {
                OnLoseVisibility();
            }
        }

        private void OnGainVisibility()
        {
            ToggleColliders(true);
            foreach (Renderer renderer in renderers)
            {
                renderer.enabled = true;
            }

            foreach (ParticleSystem particleSystem in particleSystems)
            {
                particleSystem.gameObject.SetActive(true);
            }

            if (culledVisuals != null)
            {
                culledVisuals.gameObject.SetActive(false);
            }
        }

        private void OnLoseVisibility()
        {
            foreach (Renderer renderer in renderers)
            {
                renderer.enabled = false;
            }

            foreach (ParticleSystem particleSystem in particleSystems)
            {
                particleSystem.gameObject.SetActive(false);
            }

            if (TryGetComponent<HiddenResource>(out var hr) && !hr.IsDiscovered)
            {
                ToggleColliders(false);
                if (culledVisuals != null)
                {
                    culledVisuals.gameObject.SetActive(false);
                }
                return;
            }

            if (culledVisuals == null)
            {
                MeshRenderer mainRenderer = GetComponentInChildren<MeshRenderer>();
                if (mainRenderer == null) return; // Cannot create culled visuals without a MeshRenderer
                
                Transform originalRendererTransform = mainRenderer.transform;
                GameObject culledGO = new ($"Culled {name} Visuals")
                {
                    layer = LayerMask.NameToLayer("TransparentFX"),
                };
                culledGO.transform.SetParent(transform);
                culledGO.transform.position = originalRendererTransform.position;
                culledGO.transform.rotation = originalRendererTransform.rotation;
                culledGO.transform.localScale = originalRendererTransform.localScale;

                culledVisuals = culledGO.AddComponent<Placeholder>();
                culledVisuals.ParentObject = gameObject;
                culledVisuals.Owner = Owner.Unowned;
                MeshFilter meshFilter = culledGO.AddComponent<MeshFilter>();
                meshFilter.mesh = mainRenderer.GetComponent<MeshFilter>().mesh;
                MeshRenderer renderer = culledGO.AddComponent<MeshRenderer>();
                renderer.materials = mainRenderer.materials;
            }
            else
            {
                culledVisuals.gameObject.SetActive(true);
            }
        }
        static bool OverlapsMainGameHud(Vector3 screenPos)
        {
            // HUD canvases use 1920x1080 reference, match 0.5 (log blend of width/height).
            float sw = Screen.width, sh = Screen.height;
            if (sw <= 0f || sh <= 0f) return false;
            float scale = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(sw / 1920f, 2f), Mathf.Log(sh / 1080f, 2f), 0.5f));
            float pad = 22f * scale;
            float bottomReserve = (GameDevTV.RTS.UI.MainGameUiLayout.AboveCardDockY + 76f) * scale + pad;
            float rightReserve = (GameDevTV.RTS.UI.MainGameUiLayout.StatsPanelWidth + 24f) * scale + 50f * scale;
            float topReserve = (GameDevTV.RTS.UI.MainGameUiLayout.BannerHeight + 12f) * scale + pad;
            // Also exclude the centered Ship Battery readout box directly below the top banner.
            float batteryBottom = sh - (GameDevTV.RTS.UI.MainGameUiLayout.BannerHeight + 16f + 68f) * scale - pad;
            float batteryHalfW = 470f * scale + pad;
            bool overBattery = screenPos.y > batteryBottom && Mathf.Abs(screenPos.x - sw * 0.5f) < batteryHalfW;
            return screenPos.y < bottomReserve
                || screenPos.x > sw - rightReserve
                || screenPos.y > sh - topReserve
                || overBattery;
        }

        static readonly System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult> uiHits = new();
        static UnityEngine.EventSystems.PointerEventData uiProbe;

        /// <summary>
        /// True when a uGUI element (raycast target) sits under any of five points of a screen-space label box
        /// (center + half size, pixels, origin bottom-left). OnGUI text can not be sorted under canvases, so
        /// the label is skipped instead (research tree / drill menu overlap, 2026-12-15).
        /// </summary>
        static bool IsUnderUi(Vector2 center, float halfWidth, float halfHeight)
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) return false;
            uiProbe ??= new UnityEngine.EventSystems.PointerEventData(es);
            for (int i = 0; i < 5; i++)
            {
                var p = center;
                if (i == 1) p += new Vector2(-halfWidth, -halfHeight);
                else if (i == 2) p += new Vector2(halfWidth, -halfHeight);
                else if (i == 3) p += new Vector2(-halfWidth, halfHeight);
                else if (i == 4) p += new Vector2(halfWidth, halfHeight);
                uiProbe.position = p;
                uiHits.Clear();
                es.RaycastAll(uiProbe, uiHits);
                for (int h = 0; h < uiHits.Count; h++)
                    if (uiHits[h].module is UnityEngine.UI.GraphicRaycaster) return true;
            }
            return false;
        }

        internal void DrawLabelOnRepaint(Camera cam, Vector3 camPos, bool mainGameActive, GUIStyle style)
        {
            if (Supply == null || !IsVisible) return;

            // Only show name if we're close to the camera
            float sqrDist = (transform.position - camPos).sqrMagnitude;
            if (sqrDist > 45f * 45f) return;

            Vector3 screenPos = cam.WorldToScreenPoint(transform.position + Vector3.up * 2f);

            // If behind the camera, ignore
            if (screenPos.z < 0) return;

            // OnGUI draws above every UGUI canvas, so in MainGame keep these names off
            // the card dock / hint bar, the right stats panel and the top banner.
            if (mainGameActive && OverlapsMainGameHud(screenPos))
                return;
            // Nor over the colonist speech bubble or the white notes (label box is 100 x 40).
            if (mainGameActive
                && GameDevTV.RTS.UI.MainGameHUD.OverlapsNotesOrComplaint(screenPos, 56f, 24f))
                return;
            // Shared cause of labels poking through panels: OnGUI is drawn after every canvas, so any open
            // panel (research tree, drill menu, report, ...) would sit under these names. If any UI element
            // is under the label, skip it; with no panel open nothing is hit and the name shows as before.
            if (IsUnderUi(screenPos, 56f, 24f))
                return;

            // Draw a tiny black drop shadow for readability
            style.normal.textColor = Color.black;
            GUI.Label(new Rect(screenPos.x - 50 + 1, Screen.height - screenPos.y - 20 + 1, 100, 40), Supply.name, style);

            style.normal.textColor = Color.cyan;
            GUI.Label(new Rect(screenPos.x - 50, Screen.height - screenPos.y - 20, 100, 40), Supply.name, style);
        }

    }

    /// <summary>
    /// Single OnGUI host for all GatherableSupply labels (replaces ~130 per-instance OnGUI calls that
    /// triggered hundreds of GUIUtility.BeginGUI allocations every frame).
    /// </summary>
    internal sealed class GatherableSupplyLabelOverlay : MonoBehaviour
    {
        private static GatherableSupplyLabelOverlay instance;
        private static GUIStyle cachedStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            cachedStyle = null;
        }

        public static void Ensure()
        {
            if (instance != null || !Application.isPlaying) return;
            var go = new GameObject("[GatherableSupplyLabelOverlay]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<GatherableSupplyLabelOverlay>();
        }

        private void OnGUI()
        {
            var evt = Event.current;
            if (evt == null || evt.type != EventType.Repaint) return;
            var supplies = GatherableSupply.ActiveSupplies;
            if (supplies.Count == 0) return;

            bool mainGameActive = GameDevTV.RTS.MainGame.MainGameController.IsActive;
            // HGW-193: outdoor deposit names (Regolith, Minerals, ...) must not bleed through enclosed
            // 1st-person interiors (Starship or building room), same rule as the HGW-189 outdoor labels.
            if (mainGameActive && GameDevTV.RTS.MainGame.MainGameSpectate.IsInsideEnclosedInterior)
                return;

            var cam = Camera.main;
            if (cam == null) return;

            if (cachedStyle == null)
            {
                cachedStyle = new GUIStyle
                {
                    fontSize = 16,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
            }

            Vector3 camPos = cam.transform.position;
            for (int i = 0; i < supplies.Count; i++)
            {
                var s = supplies[i];
                if (s != null)
                    s.DrawLabelOnRepaint(cam, camPos, mainGameActive, cachedStyle);
            }
        }
    }
}