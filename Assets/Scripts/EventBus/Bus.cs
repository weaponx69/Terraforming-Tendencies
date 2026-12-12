using System;
using System.Collections.Generic;
using System.Reflection;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.EventBus
{
    public enum EventPriority
    {
        High,
        Low
    }

    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Class, Inherited = false)]
    public sealed class EventPriorityAttribute : Attribute
    {
        public EventPriority Priority { get; }

        public EventPriorityAttribute(EventPriority priority)
        {
            Priority = priority;
        }
    }

    public static class Bus<T> where T : IEvent
    {
        public delegate void Event(T args);
        public static Dictionary<Owner, Event> OnEvent = new()
        {
            { Owner.Player1, null },
            { Owner.AI1, null },
            { Owner.AI2, null },
            { Owner.AI3, null },
            { Owner.AI4, null },
            { Owner.AI5, null },
            { Owner.AI6, null },
            { Owner.AI7, null },
            { Owner.Invalid, null },
            { Owner.Unowned, null }
        };

        static readonly EventPriority Priority =
            typeof(T).GetCustomAttribute<EventPriorityAttribute>()?.Priority
            ?? EventPriority.High;

        public static void Raise(Owner owner, T evt)
        {
            if (Priority == EventPriority.Low)
            {
                Owner capturedOwner = owner;
                T captured = evt;
                BusLowPriority.Enqueue(() => OnEvent[capturedOwner]?.Invoke(captured));
                return;
            }

            OnEvent[owner]?.Invoke(evt);
        }

        public static void RegisterForAll(Event handler)
        {
            foreach(Owner owner in Enum.GetValues(typeof(Owner)))
            {
                OnEvent[owner] += handler;
            }
        }

        public static void UnregisterForAll(Event handler)
        {
            foreach(Owner owner in Enum.GetValues(typeof(Owner)))
            {
                OnEvent[owner] -= handler;
            }
        }
    }

    static class BusLowPriority
    {
        struct Pending
        {
            public Action Invoke;
            public int Frame;
        }

        static readonly Queue<Pending> queued = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            queued.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (UnityEngine.Object.FindAnyObjectByType<BusLowPriorityRunner>() != null) return;
            var go = new GameObject(nameof(BusLowPriorityRunner));
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<BusLowPriorityRunner>();
        }

        public static void Enqueue(Action invoke)
        {
            queued.Enqueue(new Pending { Invoke = invoke, Frame = Time.frameCount });
            Ensure();
        }

        public static void Flush()
        {
            int now = Time.frameCount;
            int n = queued.Count;
            for (int i = 0; i < n; i++)
            {
                Pending p = queued.Dequeue();
                if (p.Frame >= now)
                {
                    queued.Enqueue(p);
                    continue;
                }

                p.Invoke?.Invoke();
            }
        }

        public static void Clear() => queued.Clear();
    }

    sealed class BusLowPriorityRunner : MonoBehaviour
    {
        void Update() => BusLowPriority.Flush();

        void OnDestroy() => BusLowPriority.Clear();
    }
}
