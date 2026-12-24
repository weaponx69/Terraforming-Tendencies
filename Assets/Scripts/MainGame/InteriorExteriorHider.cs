using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Brian 2026-12-19 (greenhouse playtest: "the ground is still showing inside the greenhouse"): while an enclosed building
    /// interior is open, the exterior Martian terrain, scattered rocks, slope berms, deposit pads and ground selection rings
    /// stay rendered and sloped ground cuts straight through the indoor floor. This hides every world renderer that is not
    /// part of the open room (or a colonist) while the room is shown enclosed, and puts back exactly the renderers it hid
    /// when the room closes, is destroyed, or play ends. Renderers other systems create or re-enable while indoors are
    /// caught by a periodic rescan. Visual only.
    /// </summary>
    public static class InteriorExteriorHider
    {
        static readonly Dictionary<Renderer, bool> hidden = new Dictionary<Renderer, bool>();
        static readonly List<Renderer> scratch = new List<Renderer>();
        static BuildingInterior3D owner;
        static float nextScan;
        const float RescanSeconds = 0.25f;

        public static bool Active => owner != null;

        /// <summary>Hide the exterior world for this open enclosed room.</summary>
        public static void Hide(BuildingInterior3D room)
        {
            if (room == null) return;
            if (owner != null && owner != room) Restore();
            owner = room;
            Scan(room);
            nextScan = Time.unscaledTime + RescanSeconds;
        }

        /// <summary>Keep the exterior hidden (call every frame while the room is shown enclosed).</summary>
        public static void Tick(BuildingInterior3D room)
        {
            if (room == null) return;
            if (owner != room) { Hide(room); return; }
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + RescanSeconds;
            Scan(room);
        }

        /// <summary>Room closing: restore only if this room hid the exterior.</summary>
        public static void Release(BuildingInterior3D room)
        {
            if (owner == null || (room != null && owner != room)) return;
            Restore();
        }

        /// <summary>Put every renderer this hider disabled back to enabled, and forget them.</summary>
        public static void Restore()
        {
            foreach (var kv in hidden)
                if (kv.Key != null && kv.Value) kv.Key.enabled = true;
            hidden.Clear();
            owner = null;
        }

        static void Scan(BuildingInterior3D room)
        {
            Transform roomRoot = room.transform;
            scratch.Clear();
            scratch.AddRange(Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude));
            foreach (var r in scratch)
            {
                if (r == null || !r.enabled) continue;
                if (r is ParticleSystemRenderer || r is TrailRenderer) continue;
                Transform t = r.transform;
                if (t.IsChildOf(roomRoot)) continue;                       // the room itself (geometry, closure)
                if (r.GetComponentInParent<Canvas>() != null) continue;    // world-space UI text stays governed by its own rules
                if (IsColonist(t)) continue;                               // crew drawn inside the room
                hidden[r] = true;
                r.enabled = false;
            }
            scratch.Clear();
        }

        static bool IsColonist(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                string n = t.name;
                if (n == "Dots" || n.StartsWith("ColonistDot_", System.StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }
}
