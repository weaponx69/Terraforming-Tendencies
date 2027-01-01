using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>PK item 49: what the player asks Earth to pack into the next orbital supply drop.</summary>
    public enum SupplyManifestFocus { Balanced = 0, ExtraMaterials = 1, ExtraPowerCords = 2, SparePrefab = 3, EmergencyFoodParts = 4 }

    /// <summary>PK item 49: what one crate in a landed cargo pod holds.</summary>
    public enum SupplyCrateKind { EarthCargo = 0, Materials = 1, PowerCords = 2, Prefab = 3, Rations = 4 }

    /// <summary>One crate (or bundle) still packed in the landed cargo pod. Saved in the colony snapshot.</summary>
    [Serializable]
    public class MainGameSupplyCrate
    {
        public int kind;
        /// <summary>EarthCargo: the <see cref="EarthSupplyNeed"/>; Prefab: the <see cref="MainGameBuildingId"/>; else unused.</summary>
        public int item;
        public int amount;
    }

    /// <summary>
    /// PK item 49 (Brian t746u-t747u, approved 2026-12-16; built t756u): STARTING VALUES for the interactive cargo pod.
    /// Tune them here; nothing else hard-codes them.
    /// </summary>
    public static class MainGameSupplyPodData
    {
        /// <summary>Units of one cargo packed per crate (a need's 6 units ship as a 4 and a 2).</summary>
        public const int CrateUnits = 4;
        /// <summary>Most idle colonists unloading at once.</summary>
        public const int MaxUnloadCrew = 3;
        /// <summary>Colony seconds to unstrap and unpack one crate at the pod.</summary>
        public const float UnpackSeconds = 20f;
        /// <summary>Colony seconds for one colonist to dismantle the empty shell.</summary>
        public const float SalvageSeconds = 90f;
        /// <summary>Walk one way between the Starship and the pod until the pod's real spot is known.</summary>
        public const float DefaultWalkSeconds = 15f;
        public const int SalvageIron = 4, SalvageMaterials = 6;
        public const int ExtraMaterials = 12;
        public const int ExtraCords = 12;
        public const int EmergencyRations = 60;
        public const int EmergencyParts = 4;
        public const MainGameBuildingId SparePrefabId = MainGameBuildingId.Habitat;

        public static readonly SupplyManifestFocus[] AllFocus =
        {
            SupplyManifestFocus.Balanced, SupplyManifestFocus.ExtraMaterials, SupplyManifestFocus.ExtraPowerCords,
            SupplyManifestFocus.SparePrefab, SupplyManifestFocus.EmergencyFoodParts
        };

        public static string FocusName(SupplyManifestFocus f) => f switch
        {
            SupplyManifestFocus.ExtraMaterials => "Extra Materials",
            SupplyManifestFocus.ExtraPowerCords => "Extra Power Cords",
            SupplyManifestFocus.SparePrefab => "Spare Prefab",
            SupplyManifestFocus.EmergencyFoodParts => "Emergency Food / Parts",
            _ => "Balanced"
        };

        public static string FocusBlurb(SupplyManifestFocus f) => f switch
        {
            SupplyManifestFocus.ExtraMaterials => $"Standard cargo + {ExtraMaterials} Materials",
            SupplyManifestFocus.ExtraPowerCords => $"Standard cargo + {ExtraCords} tiles of power cord",
            SupplyManifestFocus.SparePrefab => "Standard cargo + 1 spare Habitat Dome prefab",
            SupplyManifestFocus.EmergencyFoodParts => $"Standard cargo + {EmergencyRations} rations, {EmergencyParts} spare parts",
            _ => "Standard cargo for every need still marked EARTH"
        };

        public static string CrateLabel(MainGameSupplyCrate c)
        {
            if (c == null) return "";
            switch ((SupplyCrateKind)c.kind)
            {
                case SupplyCrateKind.EarthCargo:
                    return c.item >= 0 && c.item < MainGameEarthDependence.NeedCount
                        ? MainGameSupplyDropData.CargoName((EarthSupplyNeed)c.item) : "cargo";
                case SupplyCrateKind.Materials: return "Materials";
                case SupplyCrateKind.PowerCords: return "power cord tiles";
                case SupplyCrateKind.Prefab: return MainGameData.Get((MainGameBuildingId)c.item).DisplayName + " prefab";
                case SupplyCrateKind.Rations: return "emergency rations";
            }
            return "cargo";
        }
    }

    /// <summary>
    /// PK item 49 Interactive Orbital Supply Drop &amp; Crew Unload. A landed drop no longer credits on touchdown: the cargo
    /// pod stays beside the Starship packed with crates. Idle colonists (up to 3) suit up, walk out, unpack a crate and haul
    /// it back; each crate enters stock when it reaches the Starship. Dust storms, radiation storms, breaks and a stopped crew
    /// pause the unloading (the crew shelters aboard and comes back after). An empty pod waits for Salvage Pod: one colonist
    /// dismantles it for Iron + Materials and it is removed. The player picks the next drop's manifest focus any time.
    /// Haulers stay Idle in the sim, so any real job can take them at once (they drop the crate back in the pod).
    /// </summary>
    public sealed partial class MainGameColony
    {
        enum PodLeg { Out = 0, Unpack = 1, Back = 2 }

        sealed class PodHauler
        {
            public int Id;
            public PodLeg Leg;
            public float Left;
            public MainGameSupplyCrate Crate;
            public bool Salvage;
            /// <summary>Live play: the drawn colonist reached the end of this walk (door or pod).</summary>
            public bool Arrived;
        }

        /// <summary>
        /// Live play: a walk leg ends when the drawn colonist actually gets there (routing round the Starship can take longer
        /// than the straight-line estimate), with this much colony-time overrun as a fallback so nothing can stall.
        /// </summary>
        const float PodWalkOverrunSeconds = 240f;

        /// <summary>Visual: the hauler's dot reached the door (leg 2) or the pod (leg 0).</summary>
        public void NotePodCrewArrived(int id, int leg)
        {
            foreach (var h in podCrew)
                if (h.Id == id && (int)h.Leg == leg) { h.Arrived = true; return; }
        }

        readonly List<MainGameSupplyCrate> podCrates = new();
        readonly List<PodHauler> podCrew = new();
        readonly Dictionary<MainGameBuildingId, int> spareShipCargo = new();
        bool podHasSpot;
        Vector3 podSpot;
        float podWalkSeconds = MainGameSupplyPodData.DefaultWalkSeconds;

        public bool SupplyPodActive { get; private set; }
        public int SupplyPodCratesTotal { get; private set; }
        public bool SupplyPodSalvageOrdered { get; private set; }
        /// <summary>The manifest focus the landed pod was packed with.</summary>
        public SupplyManifestFocus SupplyPodFocus { get; private set; }
        /// <summary>The manifest focus Earth packs into the next drop (kept until the player changes it).</summary>
        public SupplyManifestFocus NextManifestFocus { get; private set; }
        /// <summary>Bumps when a new pod lands or the pod is removed, so the visual rebuilds.</summary>
        public int SupplyPodVersion { get; private set; }

        /// <summary>Crates not yet delivered to the Starship (still in the pod plus any being carried).</summary>
        public int SupplyPodCratesLeft
        {
            get
            {
                int n = podCrates.Count;
                foreach (var h in podCrew) if (h.Crate != null) n++;
                return n;
            }
        }

        /// <summary>Crates still sitting in the pod (not picked up yet).</summary>
        public int SupplyPodCratesInPod => podCrates.Count;
        public int SupplyPodCratesDelivered => Math.Max(0, SupplyPodCratesTotal - SupplyPodCratesLeft);
        public bool SupplyPodEmpty => SupplyPodActive && SupplyPodCratesLeft == 0;

        public int SupplyPodCrewCount
        {
            get
            {
                int n = 0;
                foreach (var h in podCrew) if (!h.Salvage) n++;
                return n;
            }
        }

        public bool IsPodCrew(MainGameColonist c) => c != null && c.State == ColonistState.Idle && IsPodCrewId(c.Id);

        public bool IsPodCrewId(int id)
        {
            if (!SupplyPodActive) return false;
            foreach (var h in podCrew) if (h.Id == id) return true;
            return false;
        }

        /// <summary>Visual: 0 walking out, 1 unpacking / dismantling at the pod, 2 hauling back.</summary>
        public bool TryGetPodCrewLeg(int id, out int leg, out bool salvage)
        {
            leg = 0;
            salvage = false;
            if (!SupplyPodActive) return false;
            foreach (var h in podCrew)
            {
                if (h.Id != id) continue;
                leg = (int)h.Leg;
                salvage = h.Salvage;
                return true;
            }
            return false;
        }

        public bool TryGetSupplyPodSpot(out Vector3 spot)
        {
            spot = podSpot;
            return SupplyPodActive && podHasSpot;
        }

        /// <summary>The visual picked the landing spot: remember it and how long the walk from the Starship door is.</summary>
        public void SetSupplyPodSpot(Vector3 spot, float walkUnits)
        {
            podSpot = spot;
            podHasSpot = true;
            podWalkSeconds = Mathf.Clamp(walkUnits / MainGameWalk.WalkUnitsPerSecond, 4f, 120f);
        }

        /// <summary>Spare prefab units Earth dropped (counted on top of the Starship's starting stock).</summary>
        public int SpareShipCargo(MainGameBuildingId id) => spareShipCargo.TryGetValue(id, out int n) ? n : 0;

        public bool IsManifestFocusBlockedByPrinter(SupplyManifestFocus focus) =>
            LocalPrintingMandatory && (focus == SupplyManifestFocus.ExtraMaterials || focus == SupplyManifestFocus.SparePrefab);

        public void SetNextManifestFocus(SupplyManifestFocus focus)
        {
            if (IsManifestFocusBlockedByPrinter(focus)) focus = SupplyManifestFocus.Balanced;
            NextManifestFocus = focus;
        }

        /// <summary>Why unloading is on hold right now, or null.</summary>
        public string SupplyPodPauseReason()
        {
            if (!SupplyPodActive) return null;
            if (ContractCancelled) return "Paused — contract over";
            if (DustStormActive) return "Paused — Dust Storm";
            if (HazardPauseShifts > 0) return "Paused — radiation storm, crew sheltering";
            if (!ColonistsWorking) return $"Paused — crew stopped until Satisfaction reaches {MainGameData.WorkThreshold}";
            if (MainGameWorkday.OffDuty) return "Paused — crew off duty, resumes next work block";
            return null;
        }

        /// <summary>One status line for the pod label, popup and HUD.</summary>
        public string SupplyPodStatus()
        {
            if (!SupplyPodActive) return "";
            string pause = SupplyPodPauseReason();
            if (SupplyPodEmpty)
            {
                if (!SupplyPodSalvageOrdered) return "Empty — Ready to Salvage";
                if (pause != null) return "Salvage " + pause;
                foreach (var h in podCrew)
                    if (h.Salvage)
                        return h.Leg == PodLeg.Out ? "Salvage crew walking out" : "Salvage crew dismantling the shell";
                return "Salvage ordered — waiting for an idle EVA crew member";
            }
            if (pause != null) return pause;
            int crew = SupplyPodCrewCount;
            if (crew > 0) return $"Unloading — {crew} EVA crew hauling crates";
            return "Waiting for idle EVA crew";
        }

        /// <summary>Short HUD "Coming up" part for the pod, or "".</summary>
        public string SupplyPodChip()
        {
            if (!SupplyPodActive) return "";
            if (SupplyPodEmpty) return SupplyPodSalvageOrdered ? "Cargo pod: salvaging" : "Cargo pod empty: salvage it";
            string pause = SupplyPodPauseReason();
            if (DustStormActive) return $"Cargo pod {SupplyPodCratesLeft} crates · paused (dust storm)";
            if (pause != null) return $"Cargo pod {SupplyPodCratesLeft} crates · paused";
            return $"Cargo pod unloading {SupplyPodCratesDelivered}/{SupplyPodCratesTotal}";
        }

        /// <summary>"2 x oxygen canisters (6)" lines for the crates not yet delivered, grouped.</summary>
        public List<string> SupplyPodManifestLines()
        {
            var order = new List<string>();
            var crates = new Dictionary<string, int>();
            var units = new Dictionary<string, int>();
            void Add(MainGameSupplyCrate c)
            {
                if (c == null) return;
                string k = MainGameSupplyPodData.CrateLabel(c);
                if (!crates.ContainsKey(k)) { order.Add(k); crates[k] = 0; units[k] = 0; }
                crates[k]++;
                units[k] += c.amount;
            }
            foreach (var c in podCrates) Add(c);
            foreach (var h in podCrew) Add(h.Crate);
            var lines = new List<string>(order.Count);
            foreach (var k in order)
                lines.Add($"{crates[k]} crate{(crates[k] == 1 ? "" : "s")} · {units[k]} {k}");
            return lines;
        }

        /// <summary>"Ana: hauling a crate back" lines for the EVA crew at the pod.</summary>
        public List<string> SupplyPodCrewLines()
        {
            var lines = new List<string>();
            foreach (var h in podCrew)
            {
                string name = "Crew";
                foreach (var c in Roster) if (c.Id == h.Id) { name = c.Name; break; }
                string what = h.Salvage
                    ? (h.Leg == PodLeg.Out ? "walking out to salvage" : "dismantling the shell")
                    : h.Leg switch
                    {
                        PodLeg.Out => "walking out",
                        PodLeg.Unpack => "unpacking a crate",
                        _ => "hauling a crate to the Starship"
                    };
                lines.Add($"{name}: {what}");
            }
            return lines;
        }

        /// <summary>Salvage Pod button: only once the pod is empty.</summary>
        public bool OrderSupplyPodSalvage(out string message)
        {
            if (!SupplyPodActive) { message = "No cargo pod on the ground."; return false; }
            if (!SupplyPodEmpty) { message = $"Unload the {SupplyPodCratesLeft} crates left first."; return false; }
            if (SupplyPodSalvageOrdered) { message = "Salvage already ordered."; return false; }
            SupplyPodSalvageOrdered = true;
            message = $"Salvage ordered: an EVA crew member will dismantle the pod for +{MainGameSupplyPodData.SalvageIron} Iron, +{MainGameSupplyPodData.SalvageMaterials} Materials.";
            return true;
        }

        void ResetSupplyPod()
        {
            podCrates.Clear();
            podCrew.Clear();
            spareShipCargo.Clear();
            SupplyPodActive = false;
            SupplyPodCratesTotal = 0;
            SupplyPodSalvageOrdered = false;
            SupplyPodFocus = SupplyManifestFocus.Balanced;
            NextManifestFocus = SupplyManifestFocus.Balanced;
            podHasSpot = false;
            podWalkSeconds = MainGameSupplyPodData.DefaultWalkSeconds;
            SupplyPodVersion++;
        }

        static void PackCrates(List<MainGameSupplyCrate> into, SupplyCrateKind kind, int item, int units, int perCrate)
        {
            perCrate = Math.Max(1, perCrate);
            while (units > 0)
            {
                int n = Math.Min(perCrate, units);
                into.Add(new MainGameSupplyCrate { kind = (int)kind, item = item, amount = n });
                units -= n;
            }
        }

        /// <summary>Focus extras packed on top of the standard cargo.</summary>
        void PackFocusExtras(List<MainGameSupplyCrate> into, SupplyManifestFocus focus)
        {
            switch (focus)
            {
                case SupplyManifestFocus.ExtraMaterials:
                    PackCrates(into, SupplyCrateKind.Materials, 0, MainGameSupplyPodData.ExtraMaterials, MainGameSupplyPodData.CrateUnits);
                    break;
                case SupplyManifestFocus.ExtraPowerCords:
                    PackCrates(into, SupplyCrateKind.PowerCords, 0, MainGameSupplyPodData.ExtraCords, 6);
                    break;
                case SupplyManifestFocus.SparePrefab:
                    PackCrates(into, SupplyCrateKind.Prefab, (int)MainGameSupplyPodData.SparePrefabId, 1, 1);
                    break;
                case SupplyManifestFocus.EmergencyFoodParts:
                    PackCrates(into, SupplyCrateKind.Rations, 0, MainGameSupplyPodData.EmergencyRations, 30);
                    PackCrates(into, SupplyCrateKind.EarthCargo, (int)EarthSupplyNeed.SpareParts, MainGameSupplyPodData.EmergencyParts, MainGameSupplyPodData.CrateUnits);
                    break;
            }
        }

        /// <summary>A new drop touched down: pack its crates into a fresh pod (an old pod's undelivered crates are repacked into it).</summary>
        void LandSupplyPod(List<MainGameSupplyCrate> standard, List<string> log)
        {
            var crates = new List<MainGameSupplyCrate>();
            if (SupplyPodActive)
            {
                ReleasePodCrew();
                if (podCrates.Count > 0)
                {
                    crates.AddRange(podCrates);
                    log?.Add($"The last cargo pod still held {podCrates.Count} crates; they were moved into the new pod.");
                }
                else
                {
                    AddStock(MainGameResourceId.Iron, MainGameSupplyPodData.SalvageIron);
                    AddStock(MainGameResourceId.Minerals, MainGameSupplyPodData.SalvageMaterials);
                    log?.Add($"The empty old cargo pod was stripped for parts: +{MainGameSupplyPodData.SalvageIron} Iron, +{MainGameSupplyPodData.SalvageMaterials} Materials.");
                }
            }
            crates.AddRange(standard);
            PackFocusExtras(crates, NextManifestFocus);
            podCrates.Clear();
            podCrates.AddRange(crates);
            podCrew.Clear();
            SupplyPodActive = true;
            SupplyPodCratesTotal = podCrates.Count;
            SupplyPodSalvageOrdered = false;
            SupplyPodFocus = NextManifestFocus;
            podHasSpot = false;
            podWalkSeconds = MainGameSupplyPodData.DefaultWalkSeconds;
            SupplyPodVersion++;
        }

        void DeliverCrate(MainGameSupplyCrate c)
        {
            if (c == null || c.amount <= 0) return;
            switch ((SupplyCrateKind)c.kind)
            {
                case SupplyCrateKind.EarthCargo:
                    if (c.item >= 0 && c.item < earthCargo.Length) earthCargo[c.item] += c.amount;
                    break;
                case SupplyCrateKind.Materials:
                    AddStock(MainGameResourceId.Minerals, c.amount);
                    break;
                case SupplyCrateKind.PowerCords:
                    AddShipCords(c.amount);
                    break;
                case SupplyCrateKind.Prefab:
                {
                    var id = (MainGameBuildingId)c.item;
                    if (FabricationResearched) AddStock(MainGameResourceId.Minerals, MainGameData.MineralCost(id) * c.amount);
                    else spareShipCargo[id] = SpareShipCargo(id) + c.amount;
                    break;
                }
                case SupplyCrateKind.Rations:
                    Rations += c.amount;
                    break;
            }
        }

        void ReturnCrate(PodHauler h)
        {
            if (h?.Crate == null) return;
            podCrates.Insert(0, h.Crate);
            h.Crate = null;
        }

        void ReleasePodCrew()
        {
            foreach (var h in podCrew) ReturnCrate(h);
            podCrew.Clear();
        }

        /// <summary>Drop haulers a real job took (or who left the colony); their crate goes back in the pod.</summary>
        void PrunePodCrew()
        {
            for (int i = podCrew.Count - 1; i >= 0; i--)
            {
                var h = podCrew[i];
                MainGameColonist who = null;
                foreach (var c in Roster) if (c.Id == h.Id) { who = c; break; }
                if (who != null && who.State == ColonistState.Idle) continue;
                ReturnCrate(h);
                podCrew.RemoveAt(i);
            }
        }

        bool InPodCrew(int id)
        {
            foreach (var h in podCrew) if (h.Id == id) return true;
            return false;
        }

        MainGameColonist PickIdleForPod()
        {
            MainGameColonist best = null;
            foreach (var c in Roster)
            {
                if (c.State != ColonistState.Idle || InPodCrew(c.Id) || c.Id == MainGameColonistDots.ControlledId) continue;
                if (best == null || c.Id < best.Id) best = c;
            }
            return best;
        }

        void DraftPodCrew()
        {
            if (SupplyPodEmpty)
            {
                if (!SupplyPodSalvageOrdered) return;
                foreach (var h in podCrew) if (h.Salvage) return;
                var s = PickIdleForPod();
                if (s == null) return;
                podCrew.Add(new PodHauler { Id = s.Id, Leg = PodLeg.Out, Left = podWalkSeconds + BuilderLiftExitSeconds, Salvage = true });
                return;
            }
            while (podCrates.Count > 0 && SupplyPodCrewCount < MainGameSupplyPodData.MaxUnloadCrew)
            {
                var c = PickIdleForPod();
                if (c == null) return;
                var crate = podCrates[0];
                podCrates.RemoveAt(0);
                podCrew.Add(new PodHauler { Id = c.Id, Leg = PodLeg.Out, Left = podWalkSeconds + BuilderLiftExitSeconds, Crate = crate });
            }
        }

        void FinishSalvage()
        {
            AddStock(MainGameResourceId.Iron, MainGameSupplyPodData.SalvageIron);
            AddStock(MainGameResourceId.Minerals, MainGameSupplyPodData.SalvageMaterials);
            podCrew.Clear();
            podCrates.Clear();
            SupplyPodActive = false;
            SupplyPodSalvageOrdered = false;
            SupplyPodCratesTotal = 0;
            podHasSpot = false;
            SupplyPodVersion++;
        }

        /// <summary>
        /// Advance the unloading by <paramref name="seconds"/> of colony time (real time at 1x, also called through time jumps).
        /// <paramref name="requireSpot"/>: the live visual waits for touchdown; time jumps unload without it.
        /// True when something was delivered or salvaged (the caller may refresh the HUD).
        /// </summary>
        public bool AdvanceSupplyPod(float seconds, bool requireSpot = false)
        {
            if (!SupplyPodActive) { if (podCrew.Count > 0) podCrew.Clear(); return false; }
            // Live play: nobody walks out until the pod has touched down where the player can see it.
            if (requireSpot && !podHasSpot) return false;
            PrunePodCrew();
            if (SupplyPodPauseReason() != null) { if (podCrew.Count > 0) ReleasePodCrew(); return false; }
            DraftPodCrew();
            if (seconds <= 0f) return false;
            bool changed = false;
            for (int i = podCrew.Count - 1; i >= 0 && i < podCrew.Count; i--)
            {
                var h = podCrew[i];
                float t = seconds;
                while (t > 0f)
                {
                    bool walk = h.Leg != PodLeg.Unpack;
                    if (walk && requireSpot && !h.Arrived && h.Left > -PodWalkOverrunSeconds)
                    {
                        // Live: keep walking until the colonist is really there (or the overrun runs out).
                        h.Left -= t;
                        break;
                    }
                    if (h.Left > t) { h.Left -= t; break; }
                    t -= Math.Max(0f, h.Left);
                    h.Left = 0f;
                    h.Arrived = false;
                    if (h.Leg == PodLeg.Out)
                    {
                        h.Leg = PodLeg.Unpack;
                        h.Left = h.Salvage ? MainGameSupplyPodData.SalvageSeconds : MainGameSupplyPodData.UnpackSeconds;
                    }
                    else if (h.Leg == PodLeg.Unpack)
                    {
                        if (h.Salvage)
                        {
                            FinishSalvage();
                            return true;
                        }
                        h.Leg = PodLeg.Back;
                        h.Left = podWalkSeconds;
                    }
                    else
                    {
                        DeliverCrate(h.Crate);
                        h.Crate = null;
                        changed = true;
                        if (podCrates.Count > 0)
                        {
                            h.Crate = podCrates[0];
                            podCrates.RemoveAt(0);
                            h.Leg = PodLeg.Out;
                            h.Left = podWalkSeconds;
                        }
                        else
                        {
                            podCrew.RemoveAt(i);
                            break;
                        }
                    }
                }
            }
            return changed;
        }

        // ── Save ────────────────────────────────────────────────────────────

        void CaptureSupplyPod(MainGameColonySnapshot s)
        {
            s.supplyPodSaved = true;
            s.supplyPodActive = SupplyPodActive;
            s.supplyPodHasSpot = podHasSpot;
            s.supplyPodX = podSpot.x;
            s.supplyPodY = podSpot.y;
            s.supplyPodZ = podSpot.z;
            s.supplyPodWalkSeconds = podWalkSeconds;
            s.supplyPodCratesTotal = SupplyPodCratesTotal;
            s.supplyPodSalvageOrdered = SupplyPodSalvageOrdered;
            s.supplyPodFocus = (int)SupplyPodFocus;
            s.supplyManifestFocus = (int)NextManifestFocus;
            s.supplyPodCrates = new List<MainGameSupplyCrate>();
            // Crates in a hauler's hands go back in the pod: the crew is re-drafted on load.
            foreach (var h in podCrew)
                if (h.Crate != null) s.supplyPodCrates.Add(new MainGameSupplyCrate { kind = h.Crate.kind, item = h.Crate.item, amount = h.Crate.amount });
            foreach (var c in podCrates)
                s.supplyPodCrates.Add(new MainGameSupplyCrate { kind = c.kind, item = c.item, amount = c.amount });
            s.spareShipCargo = new List<MainGameIntPair>();
            foreach (var kv in spareShipCargo)
                if (kv.Value > 0) s.spareShipCargo.Add(new MainGameIntPair { key = (int)kv.Key, value = kv.Value });
        }

        /// <summary>Older saves (no pod fields) load with no pod and a Balanced next manifest.</summary>
        void ApplySupplyPod(MainGameColonySnapshot s)
        {
            ResetSupplyPod();
            if (s == null || !s.supplyPodSaved) return;
            NextManifestFocus = Enum.IsDefined(typeof(SupplyManifestFocus), s.supplyManifestFocus) ? (SupplyManifestFocus)s.supplyManifestFocus : SupplyManifestFocus.Balanced;
            SupplyPodFocus = Enum.IsDefined(typeof(SupplyManifestFocus), s.supplyPodFocus) ? (SupplyManifestFocus)s.supplyPodFocus : SupplyManifestFocus.Balanced;
            if (s.spareShipCargo != null)
                foreach (var p in s.spareShipCargo)
                    if (p != null && p.value > 0) spareShipCargo[(MainGameBuildingId)p.key] = p.value;
            if (!s.supplyPodActive) return;
            SupplyPodActive = true;
            if (s.supplyPodCrates != null)
                foreach (var c in s.supplyPodCrates)
                    if (c != null && c.amount > 0) podCrates.Add(new MainGameSupplyCrate { kind = c.kind, item = c.item, amount = c.amount });
            SupplyPodCratesTotal = Math.Max(s.supplyPodCratesTotal, podCrates.Count);
            SupplyPodSalvageOrdered = s.supplyPodSalvageOrdered && podCrates.Count == 0;
            podHasSpot = s.supplyPodHasSpot;
            podSpot = new Vector3(s.supplyPodX, s.supplyPodY, s.supplyPodZ);
            podWalkSeconds = s.supplyPodWalkSeconds > 0f ? s.supplyPodWalkSeconds : MainGameSupplyPodData.DefaultWalkSeconds;
            SupplyPodVersion++;
        }

        /// <summary>Playtest/screenshot only: land the next drop right now (same path as the end-of-week landing).</summary>
        public void DebugLandSupplyDropNow()
        {
            NextSupplyDropWeek = Week;
            LastSupplyDropWeek = -1;
            var log = new List<string>();
            LandSupplyDrop(log);
            LastSupplyDropWeek = Week;
        }
    }
}
