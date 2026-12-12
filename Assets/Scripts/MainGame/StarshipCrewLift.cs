using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 42A (Brian t495u-t507u, 2026-12-12): the Starship crew lift. Pure state machine (no scene objects, so it
    /// runs in EditMode tests): the cage height (0 = docked at the ground, 1 = docked at the upper airlock bridge) and a
    /// FIFO of colonists leaving (hatch → bridge → cage → ride down → step off) or boarding (step on at the ground →
    /// ride up → bridge → hatch). One ride at a time, up to <see cref="Capacity"/> riders per ride. Ride timing is shared with
    /// the simulation through ExitDownSeconds (Brian t517u). Times are colony-clock seconds (scaled frame time).
    /// </summary>
    public sealed class StarshipCrewLift
    {
        public enum Way { Exit, Enter }
        /// <summary>Waiting (exit: inside the hatch; enter: at the tower base), walking onto the cage, riding, stepping off, done.</summary>
        public enum Leg { Waiting, ToCage, OnCage, OffCage, Done }
        enum CageState { Idle, Fetching, Loading, Carrying, Unloading }

        public const int Capacity = 2;
        /// <summary>Hatch to the cage floor across the bridge (~1.6 m at 1 m/s plus stepping over the sill).</summary>
        public float HatchWalkSeconds = 2.4f;
        /// <summary>Cage floor to the ground just outside the cage (or back).</summary>
        public float GroundStepSeconds = 1.6f;
        /// <summary>One full trip between the ground and the bridge (4.2 m at ~0.8 m/s).</summary>
        public float TravelSeconds = 5.2f;
        /// <summary>Gate close / open pause before the cage moves.</summary>
        public float DwellSeconds = 0.6f;
        /// <summary>A rider due within this many seconds joins the ride being loaded (the second surveyor right behind).</summary>
        public float JoinWindowSeconds = 3f;
        /// <summary>A single frame longer than this (a time jump, 100x+) completes every ride at once.</summary>
        public float SnapStepSeconds = 20f;

        /// <summary>The timing the game's own crew lift runs with (MainGameColonistDots), so the simulation can read the ride length.</summary>
        public static readonly StarshipCrewLift Defaults = new StarshipCrewLift();

        /// <summary>
        /// PK 42A follow-up (Brian t517u, 2026-12-12): colony seconds from a colonist being called out of the upper airlock to
        /// stepping off onto the Martian ground. The empty cage parks at the ground, so it first rises to the bridge
        /// (TravelSeconds), then hatch to bridge to cage (HatchWalkSeconds), gate dwell, ride down,
        /// dwell, step off (GroundStepSeconds). With more riders the last one to reach the cage sets the pace and
        /// riders step off half a second apart.
        /// </summary>
        public float ExitDownSeconds(int riders = 1, float lastRiderDelay = 0f)
        {
            // The parked cage needs TravelSeconds to rise to the bridge; a rider delayed behind the first gets ready meanwhile.
            float onCage = HatchWalkSeconds + Mathf.Max(0f, lastRiderDelay - TravelSeconds);
            float stepOff = DwellSeconds + 0.5f * Mathf.Max(0, riders - 1);
            return TravelSeconds + onCage + DwellSeconds + TravelSeconds + stepOff + GroundStepSeconds;
        }

        sealed class Rider
        {
            public int Id;
            public Way Way;
            public Leg Leg;
            public float T;
            public float Delay;
            public int Slot;
            public bool InBatch;
        }

        readonly List<Rider> riders = new();
        readonly List<Rider> batch = new();
        CageState state;
        float dwell;
        int batchLevel; // 1 = top, 0 = bottom (where the batch boards)

        /// <summary>Cage height 0..1 (0 docked at the ground, 1 docked at the bridge). Parks at the ground like the old baked cage.</summary>
        public float Pos { get; private set; }
        public bool Busy => state != CageState.Idle;
        public int Count => riders.Count;
        public int Rides { get; private set; }

        public bool Has(int id) => Find(id) != null;

        /// <summary>Queue a colonist. <paramref name="delay"/> holds them back (e.g. the second surveyor 2.2 s behind).</summary>
        public void Request(int id, Way way, float delay = 0f)
        {
            var r = Find(id);
            if (r != null)
            {
                if (r.Way == way && r.Leg != Leg.Done) return;
                Remove(id);
            }
            riders.Add(new Rider { Id = id, Way = way, Leg = Leg.Waiting, Delay = Mathf.Max(0f, delay) });
        }

        public void Remove(int id)
        {
            for (int i = riders.Count - 1; i >= 0; i--)
                if (riders[i].Id == id)
                {
                    batch.Remove(riders[i]);
                    riders.RemoveAt(i);
                }
            if (batch.Count == 0 && (state == CageState.Loading || state == CageState.Unloading || state == CageState.Fetching))
                state = CageState.Idle;
        }

        public void Clear()
        {
            riders.Clear();
            batch.Clear();
            state = CageState.Idle;
        }

        public bool IsDone(int id)
        {
            var r = Find(id);
            return r != null && r.Leg == Leg.Done;
        }

        /// <summary>Where rider <paramref name="id"/> is: the leg, progress 0..1 along it, and their spot on the cage floor (0/1).</summary>
        public bool TryGet(int id, out Way way, out Leg leg, out float u, out int slot)
        {
            var r = Find(id);
            way = r != null ? r.Way : Way.Exit;
            leg = r != null ? r.Leg : Leg.Done;
            u = r != null ? Mathf.Clamp01(r.T) : 1f;
            slot = r != null ? r.Slot : 0;
            return r != null;
        }

        /// <summary>Time jump: everyone already where they were going, the cage parked at the ground.</summary>
        public void Snap()
        {
            foreach (var r in riders) { r.Leg = Leg.Done; r.T = 1f; r.InBatch = false; }
            batch.Clear();
            state = CageState.Idle;
            Pos = 0f;
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            if (dt > SnapStepSeconds) { Snap(); return; }
            foreach (var r in riders)
                if (r.Leg == Leg.Waiting && r.Delay > 0f) r.Delay = Mathf.Max(0f, r.Delay - dt);

            switch (state)
            {
                case CageState.Idle:
                    FormBatch();
                    if (state == CageState.Idle && Pos > 0f && !AnyWaiting())
                        Pos = Mathf.Max(0f, Pos - dt / TravelSeconds); // empty cage drifts back down to park
                    break;
                case CageState.Fetching:
                    if (MoveToward(batchLevel, dt)) { state = CageState.Loading; dwell = 0f; }
                    break;
                case CageState.Loading:
                    StepLoading(dt);
                    break;
                case CageState.Carrying:
                    if (MoveToward(1 - batchLevel, dt)) state = CageState.Unloading;
                    break;
                case CageState.Unloading:
                    StepUnloading(dt);
                    break;
            }
        }

        bool AnyWaiting()
        {
            foreach (var r in riders) if (r.Leg == Leg.Waiting) return true;
            return false;
        }

        void FormBatch()
        {
            Rider first = null;
            foreach (var r in riders)
                if (r.Leg == Leg.Waiting && r.Delay <= 0f) { first = r; break; }
            if (first == null) return;
            batch.Clear();
            batchLevel = first.Way == Way.Exit ? 1 : 0;
            Join(first);
            foreach (var r in riders)
            {
                if (batch.Count >= Capacity) break;
                if (r != first && r.Leg == Leg.Waiting && r.Way == first.Way && r.Delay <= JoinWindowSeconds) Join(r);
            }
            state = CageState.Fetching;
        }

        void Join(Rider r)
        {
            r.InBatch = true;
            r.Slot = batch.Count;
            batch.Add(r);
        }

        bool MoveToward(int level, float dt)
        {
            float step = dt / Mathf.Max(0.01f, TravelSeconds);
            Pos = Mathf.MoveTowards(Pos, level, step);
            return Mathf.Approximately(Pos, level);
        }

        void StepLoading(float dt)
        {
            // A rider due right behind can still join while the gate is open.
            if (batch.Count < Capacity)
                foreach (var r in riders)
                {
                    if (batch.Count >= Capacity) break;
                    if (!r.InBatch && r.Leg == Leg.Waiting && r.Way == batch[0].Way && r.Delay <= JoinWindowSeconds) Join(r);
                }
            bool allOn = true;
            float walk = batchLevel == 1 ? HatchWalkSeconds : GroundStepSeconds;
            foreach (var r in batch)
            {
                if (r.Leg == Leg.Waiting)
                {
                    if (r.Delay > 0f) { allOn = false; continue; }
                    r.Leg = Leg.ToCage;
                    r.T = 0f;
                }
                if (r.Leg == Leg.ToCage)
                {
                    r.T += dt / Mathf.Max(0.01f, walk);
                    if (r.T >= 1f) { r.Leg = Leg.OnCage; r.T = 0f; }
                    else allOn = false;
                }
            }
            if (!allOn) { dwell = 0f; return; }
            dwell += dt;
            if (dwell < DwellSeconds) return;
            state = CageState.Carrying;
            Rides++;
        }

        void StepUnloading(float dt)
        {
            float walk = batchLevel == 1 ? GroundStepSeconds : HatchWalkSeconds;
            bool allOff = true;
            for (int i = 0; i < batch.Count; i++)
            {
                var r = batch[i];
                if (r.Leg == Leg.OnCage)
                {
                    // Step off one behind the other, the front rider first.
                    r.T += dt;
                    if (r.T >= DwellSeconds + i * 0.5f) { r.Leg = Leg.OffCage; r.T = 0f; }
                    allOff = false;
                    continue;
                }
                if (r.Leg == Leg.OffCage)
                {
                    r.T += dt / Mathf.Max(0.01f, walk);
                    if (r.T >= 1f) { r.T = 1f; r.Leg = Leg.Done; r.InBatch = false; }
                    else allOff = false;
                }
            }
            if (!allOff) return;
            batch.Clear();
            state = CageState.Idle;
        }

        Rider Find(int id)
        {
            foreach (var r in riders) if (r.Id == id) return r;
            return null;
        }
    }
}
