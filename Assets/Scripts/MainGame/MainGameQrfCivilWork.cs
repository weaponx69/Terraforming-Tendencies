using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>Civil engineering work performed by the QRF Martian Corps of Engineers (approved 2026-12-31).</summary>
    public enum QrfCivilJobKind
    {
        RegolithBurial = 0,
        ProtectiveBerm = 1,
        HellasLevee = 2,
        UndergroundTunnel = 3,
        PiledFoundation = 4,
        SinteredRoadPad = 5,
        HeavyPrintInstall = 6
    }

    /// <summary>One civil engineering assignment (saved across reloads and emergency diversions).</summary>
    [Serializable]
    public class MainGameQrfCivilJobSave
    {
        public string jobId = "";
        public int kind;
        public int sectorIndex;
        public int tileIndex = -1;
        public int secondTileIndex = -1;
        public string label = "";
        public string assignedTeamId = "";
        public bool regularCrewFallback;
        public bool pausedForEmergency;
        public float workTotal = 100f;   // m^3 for burials/berms/levees, metres for tunnels, m^2 for roads, hours for piles
        public float workDone;
        public bool inBasalt;
        public int requiresPowerKw;
        public int materialsPaid;
        public int ironPaid;
        public string printOrderId = "";
        public bool xpAwarded;
        public bool completed;

        public QrfCivilJobKind Kind => (QrfCivilJobKind)kind;
        public float Progress => workTotal <= 0.01f ? 1f : Mathf.Clamp01(workDone / workTotal);
    }

    /// <summary>
    /// QRF Martian Corps of Engineers (APPROVED by Brian Perry 2026-12-31).
    /// - Built on existing Builders (ColonistTrait.Builder) and Engineers (ColonistTrait.Engineer), no new colonist type.
    /// - Newly formed QRF teams need at least 1 Builder and 1 Engineer; existing saved teams stay valid for emergencies.
    /// - Realistic uncompressed NASA RASSOR 2.0 excavation rates: 1.8 m^3/day per robot; regular detail (2 robots) = 3.6 m^3/day;
    ///   QRF team (4 robots) = 7.2 m^3/day; Tier 2 Foundry Heavy Excavator upgrade (+30 m^3/day -> 37.2 m^3/day).
    /// - Burials (+20% compaction), berms & levees, Age II underground tunnels (1 m/day regolith, 0.5 m/day basalt, 10 kW, exclusive to QRF),
    ///   sintered roads/pads (20 m^2/day), piled foundations (2 days QRF / 4 days regular, 6 Materials).
    /// - A team on CivilWork loses its standby readiness bonus, can divert to an emergency (+2 h surface / +4 h tunnel site-securing),
    ///   preserves 100% progress, and automatically resumes civil work afterward unless recalled to standby.
    /// </summary>
    public sealed partial class MainGameColony
    {
        // NASA RASSOR 2.0 basis: 2.7 t/day at 1,500 kg/m^3 = 1.8 m^3/day per robot.
        public const float RegularExcavationM3PerDay = 3.6f;     // 2 robots
        public const float QrfExcavationM3PerDay = 7.2f;         // 4 robots
        public const float QrfHeavyExcavatorBonusM3PerDay = 30f; // Tier 2 Foundry excavator -> 37.2 m^3/day
        public const float CompactionFactor = 1.20f;             // +20% shaping & compaction

        // Tunnel rates (3 m diameter cutting head, 10 kW, Age II+ with Foundry).
        public const float TunnelRegolithMPerDay = 1.0f;
        public const float TunnelBasaltMPerDay = 0.5f;
        public const int TunnelPowerKw = 10;

        // Sintered roads & pads (requires SinteredRoads research).
        public const float SinteredRoadM2PerDay = 20f;

        // Piled foundations: 2 days (48 h) QRF, 4 days (96 h) regular crew, same 6 Materials.
        public const float PiledFoundationQrfHours = 48f;
        public const float PiledFoundationRegularHours = 96f;

        // Site-securing delay when diverting a CivilWork QRF team to an emergency.
        public const float SurfaceDivertSecureHours = 2f;
        public const float TunnelDivertSecureHours = 4f;

        // Tier 2 Heavy Excavator upgrade cost at Foundry.
        public const int HeavyExcavatorMaterialsCost = 10;
        public const int HeavyExcavatorIronCost = 6;

        // Civil job XP (awarded once per job).
        public const int CivilXpStandard = 2; // burial, berm, piled foundation
        public const int CivilXpMajor = 4;    // tunnel, levee, sintered road/pad

        readonly List<MainGameQrfCivilJobSave> qrfCivilJobs = new();
        int qrfCivilJobSeq;

        public IReadOnlyList<MainGameQrfCivilJobSave> QrfCivilJobs => qrfCivilJobs;

        /// <summary>True when this QRF team has at least 1 Builder AND 1 Engineer by actual ColonistTrait.</summary>
        public bool IsQrfCivilCapable(MainGameQrfTeamSave team)
        {
            if (team == null || team.crewIds == null || team.crewIds.Count < 2) return false;
            bool hasBuilder = false, hasEngineer = false;
            foreach (int id in team.crewIds)
            {
                var c = FindColonistById(id);
                if (c == null) continue;
                if (c.Has(ColonistTrait.Builder)) hasBuilder = true;
                if (c.Has(ColonistTrait.Engineer)) hasEngineer = true;
            }
            return hasBuilder && hasEngineer;
        }

        /// <summary>Realistic burial mound volume including +20% shaping & compaction (m^3).</summary>
        public static float BurialVolumeM3(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.CommandPost => 380f * CompactionFactor, // 456 m^3 (~63.3 d QRF, ~126.7 d regular)
            MainGameBuildingId.Habitat => 190f * CompactionFactor,     // 228 m^3 (~31.7 d QRF, ~63.3 d regular)
            MainGameBuildingId.Commons => 165f * CompactionFactor,     // 198 m^3 (~27.5 d QRF, ~55.0 d regular)
            _ => 140f * CompactionFactor                               // 168 m^3 (~23.3 d QRF, ~46.7 d regular)
        };

        public float QrfExcavationRateFor(MainGameQrfTeamSave team)
        {
            if (team == null) return RegularExcavationM3PerDay;
            return QrfExcavationM3PerDay + (team.heavyExcavatorUpgraded ? QrfHeavyExcavatorBonusM3PerDay : 0f);
        }

        public MainGameQrfCivilJobSave FindCivilJob(string jobId)
        {
            if (string.IsNullOrEmpty(jobId)) return null;
            foreach (var j in qrfCivilJobs)
                if (j.jobId == jobId) return j;
            return null;
        }

        public MainGameQrfCivilJobSave FindActiveCivilJobForTile(int tile, QrfCivilJobKind kind)
        {
            foreach (var j in qrfCivilJobs)
                if (!j.completed && j.sectorIndex == ActiveCampIndex && j.tileIndex == tile && j.Kind == kind) return j;
            return null;
        }

        public MainGameQrfCivilJobSave FindActiveCivilJobForTeam(MainGameQrfTeamSave team)
        {
            if (team == null || string.IsNullOrEmpty(team.activeCivilJobId)) return null;
            var j = FindCivilJob(team.activeCivilJobId);
            return j != null && !j.completed ? j : null;
        }

        /// <summary>Find the nearest Ready civil-capable QRF team at this camp (optionally refusing to take the last standby team).</summary>
        public MainGameQrfTeamSave FindReadyCivilQrf(bool allowLastStandby)
        {
            int readyCount = CountReadyQrfTeams();
            if (!allowLastStandby && readyCount <= 1) return null;
            foreach (var t in qrfTeams)
            {
                if (t.homeSector != ActiveCampIndex) continue;
                if (GetQrfStatus(t) != QrfTeamStatus.Ready) continue;
                if (!IsQrfCivilCapable(t)) continue;
                return t;
            }
            return null;
        }

        /// <summary>True when no QRF team remains on Ready emergency standby.</summary>
        public bool NoQrfStandbyRemaining => qrfTeams.Count > 0 && CountReadyQrfTeams() == 0;

        // ── Ordering Civil Jobs ──

        /// <summary>Create a QRF (or regular fallback) civil job for a new regolith burial order.</summary>
        public MainGameQrfCivilJobSave CreateBurialCivilJob(int tile, MainGameBuildingId id, int materialsPaid)
        {
            var existing = FindActiveCivilJobForTile(tile, QrfCivilJobKind.RegolithBurial);
            if (existing != null) return existing;

            var team = FindReadyCivilQrf(allowLastStandby: true);
            string jobId = $"civ_{Year}_{Week}_{++qrfCivilJobSeq}";
            string printId = "";
            if (LocalPrintingMandatory && materialsPaid > 0)
            {
                var order = EnqueueCivilPartsPrintOrder(PrintOrderKind.BurialParts, jobId, tile,
                    $"{BurialBuildingName(tile)} Airlock & Retaining Blocks", materialsPaid, 0, BurialPartsPrintHours, false);
                printId = order.orderId;
            }

            var job = new MainGameQrfCivilJobSave
            {
                jobId = jobId,
                kind = (int)QrfCivilJobKind.RegolithBurial,
                sectorIndex = ActiveCampIndex,
                tileIndex = tile,
                label = $"Bury {BurialBuildingName(tile)}",
                assignedTeamId = team != null ? team.teamId : "",
                regularCrewFallback = team == null,
                workTotal = BurialVolumeM3(id),
                workDone = 0f,
                materialsPaid = materialsPaid,
                printOrderId = printId
            };
            qrfCivilJobs.Add(job);
            if (team != null)
            {
                team.activeCivilJobId = job.jobId;
                string standbyWarn = NoQrfStandbyRemaining ? " (WARNING: no QRF team remains on emergency standby!)" : "";
                Note($"{team.name} assigned to {job.label} (~{Mathf.CeilToInt(job.workTotal / QrfExcavationRateFor(team))} days).{standbyWarn}");
            }
            return job;
        }

        /// <summary>Order a protective regolith berm (default 20 m long, 2 m high, 4 m base = 80 m^3 + 20% compaction = 96 m^3).</summary>
        public bool TryOrderProtectiveBerm(int tile, float lengthMetres, out string reason)
        {
            reason = "";
            if (tile < 0 || tile >= Board.Tiles.Count) { reason = "Invalid tile."; return false; }
            var t = Board.At(tile);
            if (t.Building == MainGameBuildingId.None) { reason = "Select a finished building."; return false; }
            if (t.BermBuilt) { reason = "Protective berm already built here."; return false; }
            if (FindActiveCivilJobForTile(tile, QrfCivilJobKind.ProtectiveBerm) != null) { reason = "Protective berm already underway."; return false; }

            float len = Mathf.Max(10f, lengthMetres);
            int matCost = Math.Max(1, Mathf.CeilToInt(len / 20f)); // 1 Material per 20 m for retaining blocks
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < matCost || !TrySpendStock(MainGameResourceId.Minerals, matCost))
            {
                reason = $"Need {matCost} Materials for retaining blocks (have {have}).";
                return false;
            }

            float volumeM3 = len * 4f * CompactionFactor; // 2m high * 4m base / 2 = 4 m^2 cross-section -> 20m = 80 m^3 * 1.2 = 96 m^3
            var team = FindReadyCivilQrf(allowLastStandby: true);
            string jobId = $"civ_{Year}_{Week}_{++qrfCivilJobSeq}";
            string printId = "";
            if (LocalPrintingMandatory)
            {
                var o = EnqueueCivilPartsPrintOrder(PrintOrderKind.BermBlocks, jobId, tile,
                    $"{MainGameData.Get(t.Building).DisplayName} Berm Retaining Blocks", matCost, 0, BermBlocksPrintHours, true);
                printId = o.orderId;
            }
            var job = new MainGameQrfCivilJobSave
            {
                jobId = jobId,
                kind = (int)QrfCivilJobKind.ProtectiveBerm,
                sectorIndex = ActiveCampIndex,
                tileIndex = tile,
                label = $"Berm ({Mathf.RoundToInt(len)} m) at {MainGameData.Get(t.Building).DisplayName}",
                assignedTeamId = team != null ? team.teamId : "",
                regularCrewFallback = team == null,
                workTotal = volumeM3,
                workDone = 0f,
                materialsPaid = matCost,
                printOrderId = printId
            };
            qrfCivilJobs.Add(job);
            if (team != null) team.activeCivilJobId = job.jobId;
            Note($"{(team != null ? team.name : "Regular crew")} started {job.label} (~{Mathf.CeilToInt(volumeM3 / QrfExcavationRateFor(team))} days).");
            return true;
        }

        /// <summary>Order a QRF piled foundation (6 Materials; 2 days QRF or 4 days regular crew instead of instant).</summary>
        public bool TryOrderPiledFoundationCivil(int tile, out string reason)
        {
            reason = "";
            if (tile < 0 || tile >= Board.Tiles.Count) { reason = "Invalid tile."; return false; }
            var t = Board.At(tile);
            if (t.Piled) { reason = "Already has a piled foundation."; return false; }
            if (FindActiveCivilJobForTile(tile, QrfCivilJobKind.PiledFoundation) != null) { reason = "Piled foundation already underway."; return false; }

            int cost = MainGameThawData.PileMaterials;
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < cost || !TrySpendStock(MainGameResourceId.Minerals, cost))
            {
                reason = $"Need {cost} Materials (have {have}).";
                return false;
            }

            var team = FindReadyCivilQrf(allowLastStandby: true);
            string jobId = $"civ_{Year}_{Week}_{++qrfCivilJobSeq}";
            string printId = "";
            if (LocalPrintingMandatory)
            {
                var o = EnqueueCivilPartsPrintOrder(PrintOrderKind.PileFoundation, jobId, tile,
                    $"{MainGameData.Get(t.Building).DisplayName} Printed Piles", cost, 0, PilePartsPrintHours, true);
                printId = o.orderId;
            }
            var job = new MainGameQrfCivilJobSave
            {
                jobId = jobId,
                kind = (int)QrfCivilJobKind.PiledFoundation,
                sectorIndex = ActiveCampIndex,
                tileIndex = tile,
                label = $"Piled Foundation at {MainGameData.Get(t.Building).DisplayName}",
                assignedTeamId = team != null ? team.teamId : "",
                regularCrewFallback = team == null,
                workTotal = team != null ? PiledFoundationQrfHours : PiledFoundationRegularHours,
                workDone = 0f,
                materialsPaid = cost,
                printOrderId = printId
            };
            qrfCivilJobs.Add(job);
            t.PileOrdered = true;
            if (team != null) team.activeCivilJobId = job.jobId;
            Note($"{(team != null ? team.name : "Regular crew")} started {job.label} ({Mathf.RoundToInt(job.workTotal / 24f)} days).");
            return true;
        }

        /// <summary>Order an underground tunnel between two entrances (Age II+, Foundry, exclusive to civil-capable QRF).</summary>
        public bool TryOrderUndergroundTunnel(int fromTile, int toTile, float lengthMetres, bool inBasalt, out string reason)
        {
            reason = "";
            if (CurrentEra < MarsEra.IndustrialOutposts) { reason = "Underground tunnels unlock in Age II · Industrial Outposts."; return false; }
            if (CountFinishedFoundriesHere() <= 0 || !IsFoundryCommissioned()) { reason = "Needs a commissioned Foundry to print iron tunnel supports."; return false; }
            var team = FindReadyCivilQrf(allowLastStandby: true);
            if (team == null) { reason = "Underground tunnels require a Ready QRF team with at least 1 Builder and 1 Engineer."; return false; }

            float len = Mathf.Max(10f, lengthMetres);
            int matCost = Math.Max(1, Mathf.CeilToInt(len / 3f)); // 1 Material per 3 m lining rings
            bool tier4 = HighestFabricationTierHere() == FabricationTier.Tier4CarbonComposite;
            int ironCost = Math.Max(1, Mathf.CeilToInt(len / (tier4 ? 20f : 10f))); // 1 Iron per 10 m (halved with Tier 4 carbon)

            int haveMats = GetStock(MainGameResourceId.Minerals);
            int haveIron = GetStock(MainGameResourceId.Iron);
            if (haveMats < matCost || haveIron < ironCost)
            {
                reason = $"Need {matCost} Materials + {ironCost} Iron for {Mathf.RoundToInt(len)} m tunnel (have {haveMats} + {haveIron}).";
                return false;
            }
            TrySpendStock(MainGameResourceId.Minerals, matCost);
            TrySpendStock(MainGameResourceId.Iron, ironCost);

            string jobId = $"civ_{Year}_{Week}_{++qrfCivilJobSeq}";
            var o = EnqueueCivilPartsPrintOrder(PrintOrderKind.TunnelLinings, jobId, fromTile,
                $"{Mathf.RoundToInt(len)} m Tunnel Lining Rings", matCost, ironCost, TunnelLiningsPrintHours, false);

            var job = new MainGameQrfCivilJobSave
            {
                jobId = jobId,
                kind = (int)QrfCivilJobKind.UndergroundTunnel,
                sectorIndex = ActiveCampIndex,
                tileIndex = fromTile,
                secondTileIndex = toTile,
                label = $"Underground Tunnel ({Mathf.RoundToInt(len)} m{(inBasalt ? ", basalt" : "")})",
                assignedTeamId = team.teamId,
                regularCrewFallback = false,
                workTotal = len,
                workDone = 0f,
                inBasalt = inBasalt,
                requiresPowerKw = TunnelPowerKw,
                materialsPaid = matCost,
                ironPaid = ironCost,
                printOrderId = o.orderId
            };
            qrfCivilJobs.Add(job);
            team.activeCivilJobId = job.jobId;
            float days = len / (inBasalt ? TunnelBasaltMPerDay : TunnelRegolithMPerDay);
            Note($"{team.name} began {job.label} (~{Mathf.CeilToInt(days)} days, {TunnelPowerKw} kW).");
            return true;
        }

        /// <summary>Order a sintered road or landing pad (requires SinteredRoads research, 20 m^2/day for QRF).</summary>
        public bool TryOrderSinteredRoadPad(int tile, float areaM2, out string reason)
        {
            reason = "";
            if (Research == null || !Research.IsUnlocked(MainGameResearchId.SinteredRoads))
            {
                reason = "Research Sintered Roads and Pads first.";
                return false;
            }
            var team = FindReadyCivilQrf(allowLastStandby: true);
            string jobId = $"civ_{Year}_{Week}_{++qrfCivilJobSeq}";
            float area = Mathf.Max(20f, areaM2);
            var job = new MainGameQrfCivilJobSave
            {
                jobId = jobId,
                kind = (int)QrfCivilJobKind.SinteredRoadPad,
                sectorIndex = ActiveCampIndex,
                tileIndex = tile,
                label = $"Sintered Road/Pad ({Mathf.RoundToInt(area)} m²)",
                assignedTeamId = team != null ? team.teamId : "",
                regularCrewFallback = team == null,
                workTotal = area,
                workDone = 0f
            };
            qrfCivilJobs.Add(job);
            if (team != null) team.activeCivilJobId = job.jobId;
            Note($"{(team != null ? team.name : "Regular crew")} started {job.label}.");
            return true;
        }

        /// <summary>Tier 2 Foundry upgrade: print heavy excavator (30 m^3/day) for a QRF team (10 Materials + 6 Iron).</summary>
        public bool TryOrderQrfHeavyExcavator(string teamId, out string reason)
        {
            reason = "";
            var team = FindQrfTeam(teamId);
            if (team == null) { reason = "QRF team not found."; return false; }
            if (team.heavyExcavatorUpgraded) { reason = $"{team.name} already has a heavy excavator."; return false; }
            if (CountFinishedFoundriesHere() <= 0 || !IsFoundryCommissioned()) { reason = "Needs a commissioned Foundry (Tier 2)."; return false; }
            int mats = GetStock(MainGameResourceId.Minerals);
            int iron = GetStock(MainGameResourceId.Iron);
            if (mats < HeavyExcavatorMaterialsCost || iron < HeavyExcavatorIronCost)
            {
                reason = $"Need {HeavyExcavatorMaterialsCost} Materials + {HeavyExcavatorIronCost} Iron (have {mats} + {iron}).";
                return false;
            }
            TrySpendStock(MainGameResourceId.Minerals, HeavyExcavatorMaterialsCost);
            TrySpendStock(MainGameResourceId.Iron, HeavyExcavatorIronCost);
            EnqueueCivilPartsPrintOrder(PrintOrderKind.HeavyExcavator, team.teamId, -1,
                $"{team.name} Heavy Excavator (30 m³/day)", HeavyExcavatorMaterialsCost, HeavyExcavatorIronCost, HeavyExcavatorPrintHours, false);
            Note($"Foundry printing Heavy Excavator for {team.name}.");
            return true;
        }

        public void CompleteQrfHeavyExcavatorUpgrade(string teamId)
        {
            var team = FindQrfTeam(teamId);
            if (team == null) return;
            team.heavyExcavatorUpgraded = true;
            Note($"{team.name} equipped with Foundry Heavy Excavator (37.2 m³/day excavation rate).");
        }

        // ── Recall / Hand-off / Divert / Resume ──

        /// <summary>Recall a QRF team from civil work back to Ready emergency standby (clears auto-resume).</summary>
        public bool RecallQrfToStandby(string teamId, out string reason)
        {
            reason = "";
            var team = FindQrfTeam(teamId);
            if (team == null) { reason = "QRF team not found."; return false; }
            if (string.IsNullOrEmpty(team.activeCivilJobId) && string.IsNullOrEmpty(team.divertedCivilJobId))
            {
                reason = $"{team.name} is not assigned to civil work.";
                return false;
            }
            var job = FindCivilJob(!string.IsNullOrEmpty(team.activeCivilJobId) ? team.activeCivilJobId : team.divertedCivilJobId);
            if (job != null && !job.completed)
            {
                job.assignedTeamId = "";
                job.pausedForEmergency = false;
                if (job.Kind != QrfCivilJobKind.UndergroundTunnel)
                    job.regularCrewFallback = true;
            }
            team.activeCivilJobId = "";
            team.divertedCivilJobId = "";
            Note($"{team.name} recalled to Ready emergency standby.");
            return true;
        }

        /// <summary>Hand a queued/paused non-tunnel civil job over to regular crews (keeps all paid Materials and progress).</summary>
        public bool HandOffCivilJobToRegularCrew(string jobId, out string reason)
        {
            reason = "";
            var job = FindCivilJob(jobId);
            if (job == null || job.completed) { reason = "Civil job not found."; return false; }
            if (job.Kind == QrfCivilJobKind.UndergroundTunnel) { reason = "Underground tunnels are exclusive to QRF engineers."; return false; }
            if (!string.IsNullOrEmpty(job.assignedTeamId))
            {
                var team = FindQrfTeam(job.assignedTeamId);
                if (team != null && team.activeCivilJobId == job.jobId) team.activeCivilJobId = "";
            }
            job.assignedTeamId = "";
            job.regularCrewFallback = true;
            job.pausedForEmergency = false;
            Note($"Handed {job.label} over to regular camp crews (progress kept).");
            return true;
        }

        /// <summary>Site-securing hours required before a CivilWork team can depart for an emergency (2 h surface, 4 h tunnel).</summary>
        public float DivertSecureHoursFor(MainGameQrfTeamSave team)
        {
            var job = FindActiveCivilJobForTeam(team);
            if (job == null) return 0f;
            return job.Kind == QrfCivilJobKind.UndergroundTunnel ? TunnelDivertSecureHours : SurfaceDivertSecureHours;
        }

        /// <summary>Called when DispatchQrf diverts a team from CivilWork to an emergency.</summary>
        void DivertQrfFromCivilWork(MainGameQrfTeamSave team)
        {
            if (team == null || string.IsNullOrEmpty(team.activeCivilJobId)) return;
            var job = FindCivilJob(team.activeCivilJobId);
            if (job != null && !job.completed)
                job.pausedForEmergency = true;
            team.divertedCivilJobId = team.activeCivilJobId;
            team.activeCivilJobId = "";
        }

        /// <summary>Called when a QRF team finishes an emergency and returns to station: auto-resume diverted civil job if not recalled.</summary>
        void TryAutoResumeDivertedCivilWork(MainGameQrfTeamSave team)
        {
            if (team == null || string.IsNullOrEmpty(team.divertedCivilJobId)) return;
            if (!string.IsNullOrEmpty(team.activeCivilJobId)) return;
            var job = FindCivilJob(team.divertedCivilJobId);
            team.divertedCivilJobId = "";
            if (job == null || job.completed) return;
            job.assignedTeamId = team.teamId;
            job.pausedForEmergency = false;
            job.regularCrewFallback = false;
            team.activeCivilJobId = job.jobId;
            Note($"{team.name} returned from emergency and resumed {job.label} ({Mathf.RoundToInt(job.Progress * 100f)}%).");
        }

        // ── Continuous-time Civil Work Tick (realtime AND time skips) ──

        public void AdvanceQrfCivilWork(float days)
        {
            if (days <= 0f || ContractCancelled) return;

            // Auto-resume any QRF team that finished an emergency and is back to Ready.
            foreach (var t in qrfTeams)
                if (!string.IsNullOrEmpty(t.divertedCivilJobId) && GetQrfStatus(t) == QrfTeamStatus.Ready)
                    TryAutoResumeDivertedCivilWork(t);

            if (OutdoorWorkPaused || !ColonistsWorking) return;
            float stormMult = OutdoorStormBuildMult; // dust storms halve outdoor rates

            for (int i = qrfCivilJobs.Count - 1; i >= 0; i--)
            {
                var job = qrfCivilJobs[i];
                if (job.completed || job.pausedForEmergency) continue;
                if (job.sectorIndex != ActiveCampIndex) continue;

                MainGameQrfTeamSave team = !string.IsNullOrEmpty(job.assignedTeamId) ? FindQrfTeam(job.assignedTeamId) : null;
                if (team == null && !job.regularCrewFallback) continue;

                // Tunnel power requirement (10 kW from camp grid).
                if (job.Kind == QrfCivilJobKind.UndergroundTunnel && job.tileIndex >= 0 && !IsPowered(job.tileIndex))
                    continue;

                // Check printed parts readiness: digging can start up to 50% while parts print, installation waits for print completion.
                bool partsReady = true;
                if (!string.IsNullOrEmpty(job.printOrderId))
                {
                    var order = FindPrintOrder(job.printOrderId);
                    if (order != null && !order.completed) partsReady = false;
                }

                float delta = job.Kind switch
                {
                    QrfCivilJobKind.RegolithBurial or QrfCivilJobKind.ProtectiveBerm or QrfCivilJobKind.HellasLevee =>
                        days * (team != null ? QrfExcavationRateFor(team) : RegularExcavationM3PerDay) * stormMult,
                    QrfCivilJobKind.UndergroundTunnel =>
                        days * (job.inBasalt ? TunnelBasaltMPerDay : TunnelRegolithMPerDay), // underground: unaffected by dust storms
                    QrfCivilJobKind.SinteredRoadPad =>
                        days * (team != null ? SinteredRoadM2PerDay : SinteredRoadM2PerDay * 0.5f) * stormMult,
                    QrfCivilJobKind.PiledFoundation =>
                        days * 24f * stormMult,
                    _ => days * 24f * stormMult
                };

                float cap = partsReady ? job.workTotal : job.workTotal * 0.5f;
                if (job.workDone < cap)
                    job.workDone = Math.Min(cap, job.workDone + delta);

                if (job.workDone + 0.01f >= job.workTotal && partsReady)
                    CompleteCivilJob(job, team);
            }
        }

        void CompleteCivilJob(MainGameQrfCivilJobSave job, MainGameQrfTeamSave team)
        {
            job.workDone = job.workTotal;
            job.completed = true;

            if (job.tileIndex >= 0 && job.tileIndex < Board.Tiles.Count)
            {
                var t = Board.At(job.tileIndex);
                switch (job.Kind)
                {
                    case QrfCivilJobKind.RegolithBurial:
                        t.RegolithBuried = true;
                        t.BurialOrdered = false;
                        t.BurialHoursDone = BurialCrewHoursTotal(t.Building);
                        break;
                    case QrfCivilJobKind.ProtectiveBerm:
                        t.BermBuilt = true;
                        break;
                    case QrfCivilJobKind.PiledFoundation:
                        t.Piled = true;
                        t.PileOrdered = false;
                        break;
                }
            }

            if (team != null)
            {
                if (team.activeCivilJobId == job.jobId) team.activeCivilJobId = "";
                if (!job.xpAwarded)
                {
                    job.xpAwarded = true;
                    int xp = (job.Kind == QrfCivilJobKind.UndergroundTunnel || job.Kind == QrfCivilJobKind.HellasLevee || job.Kind == QrfCivilJobKind.SinteredRoadPad)
                        ? CivilXpMajor : CivilXpStandard;
                    team.teamXp += xp;
                    Note($"{team.name} completed {job.label} (+{xp} team XP) and returned to Ready standby.");
                }
            }
            else
            {
                Note($"Regular crew completed {job.label}.");
            }
        }

        // ── Prevention & Early Warnings (ForecastAlerts) ──

        void AppendQrfCivilForecastAlerts(List<ColonyAlert> list)
        {
            if (list == null || !TerraformChapterActive || ContractCancelled) return;

            // Early radiation warning for unburied occupied buildings matching multi-week realistic burial time.
            if (CosmicRadiationHazardous)
            {
                var unburied = UnburiedOccupiedTiles();
                foreach (int tile in unburied)
                {
                    var t = Board.At(tile);
                    if (t.BurialOrdered) continue;
                    var team = FindReadyCivilQrf(allowLastStandby: true);
                    float rate = team != null ? QrfExcavationRateFor(team) : RegularExcavationM3PerDay;
                    int estDays = Mathf.CeilToInt(BurialVolumeM3(t.Building) / rate);
                    list.Add(new ColonyAlert
                    {
                        Key = "qrf:rad:" + tile,
                        Severity = 1,
                        Text = $"{BurialBuildingName(tile)} is unburied — cosmic-ray shielding takes ~{estDays} days ({(team != null ? team.name : "regular crew")}). Start burial early to prevent radiation sickness."
                    });
                    break;
                }
            }

            // Warn if no QRF team remains on emergency standby.
            if (NoQrfStandbyRemaining)
            {
                list.Add(new ColonyAlert
                {
                    Key = "qrf:no-standby",
                    Severity = 1,
                    Text = "No QRF team remains on emergency standby — recall a team from Civil Work or build another QRF Station."
                });
            }

            // Warn if an active tunnel has lost power.
            foreach (var job in qrfCivilJobs)
            {
                if (job.completed || job.pausedForEmergency) continue;
                if (job.Kind == QrfCivilJobKind.UndergroundTunnel && job.tileIndex >= 0 && !IsPowered(job.tileIndex))
                {
                    list.Add(new ColonyAlert
                    {
                        Key = "qrf:tunnel-pwr:" + job.jobId,
                        Severity = 1,
                        Text = $"{job.label} paused — tunnel cutter needs {TunnelPowerKw} kW power."
                    });
                }
            }
        }

        // ── Save / Restore / Reset ──

        public void ResetQrfCivilWorkForNewRun()
        {
            qrfCivilJobs.Clear();
            qrfCivilJobSeq = 0;
        }

        public void CaptureQrfCivilWorkInto(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.qrfCivilJobSeq = qrfCivilJobSeq;
            s.qrfCivilJobs = new List<MainGameQrfCivilJobSave>(qrfCivilJobs);
        }

        public void RestoreQrfCivilWorkFrom(MainGameColonySnapshot s)
        {
            ResetQrfCivilWorkForNewRun();
            if (s == null) return;
            qrfCivilJobSeq = Math.Max(0, s.qrfCivilJobSeq);
            if (s.qrfCivilJobs != null)
                foreach (var j in s.qrfCivilJobs)
                    if (j != null) qrfCivilJobs.Add(j);
        }
    }
}
