using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-357 (Brian approved 2026-12-26): bury the Starship and colonist-occupied buildings under Martian regolith
    /// to shield colonists from cosmic rays / galactic radiation. Burial is a crew job that runs in continuous
    /// real-time work hours (no shifts). Unburied occupied buildings stay exposed until the planetary magnetic
    /// shield is online AND the atmosphere is thick enough, or Mars reaches Age V (Living World).
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>Atmosphere (atm) that, together with the magnetic shield, cuts surface cosmic-ray dose enough.</summary>
        public static float RadiationSafeAtmosphereAtm => MainGameRealisticPlanetData.Enabled ? (float)(MainGameRealisticPlanetData.RadiationSafePa / MainGameRealisticPlanetData.PaPerAtm) : 0.5f;
        /// <summary>Burial crew: colonists assigned to the regolith burial detail (crew-hours per work hour).</summary>
        public const float BurialCrewSize = 3f;
        /// <summary>Exposed colony-days of dose before one more colonist falls sick with cosmic-ray exposure sickness (adjusted for realistic multi-week burials).</summary>
        public const float CosmicSickDoseDays = 60f;
        /// <summary>Days of unburied exposure (after the terraform chapter starts) before colonists raise the early burial warning.</summary>
        public const float BurialComplaintAfterDays = 7f;
        public const float BurialPromiseDays = 20f;
        public const float BurialDeferDays = 30f;

        public const float CosmicPopupCooldownMinDays = 14f;

        float cosmicDoseDays;
        float burialExposedDays;
        float burialComplaintDelayDays;
        int burialComplaints;
        int cosmicSickTotal;
        bool cosmicPopupPending;
        float cosmicPopupCooldownDays;
        string cosmicPopupVictimName = "";

        public float CosmicDoseDays => cosmicDoseDays;
        public int CosmicSickTotal => cosmicSickTotal;
        public int BurialComplaints => burialComplaints;
        public string CosmicPopupVictimName => cosmicPopupVictimName ?? "";

        /// <summary>Starship / Command Post and every building where colonists stay, sleep or work indoors.</summary>
        public static bool IsColonistOccupiedBuilding(MainGameBuildingId id) =>
            id == MainGameBuildingId.CommandPost || id == MainGameBuildingId.Habitat
            || id == MainGameBuildingId.Greenhouse || id == MainGameBuildingId.Hydroponics
            || id == MainGameBuildingId.Commons || id == MainGameBuildingId.ScienceLab;

        public static int BurialMaterialsCost(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.CommandPost => 8,
            MainGameBuildingId.Habitat => 6,
            _ => 4
        };

        /// <summary>Crew-hours to haul, pile and compact the regolith cover (3 crew: Starship ~12 work days, dome ~8).</summary>
        public static float BurialCrewHoursTotal(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.CommandPost => 288f,
            MainGameBuildingId.Habitat => 192f,
            MainGameBuildingId.Commons => 168f,
            _ => 144f
        };

        public bool RadiationShieldingEased => MainGameRealisticPlanetData.Enabled
            ? LivingPlanetWon || realisticPlanet.Pressure >= MainGameRealisticPlanetData.RadiationSafePa
            : CurrentEra == MarsEra.LivingWorld || LivingPlanetWon
            || (MagneticShieldOnline && PlanetAtmosphere + 1e-4f >= RadiationSafeAtmosphereAtm);

        /// <summary>Cosmic rays are still hazardous for people living and working in unburied structures.</summary>
        public bool CosmicRadiationHazardous => !RadiationShieldingEased;

        public string RadiationShieldingLine()
        {
            if (MainGameRealisticPlanetData.Enabled)
            {
                string air = MainGameRealisticWorks.Pa(realisticPlanet.Pressure);
                if (RadiationShieldingEased) return $"Air {air}: cosmic-ray dose is low";
                return $"Cosmic rays hazardous (air {air}, safe at 10 kPa{(MagneticShieldOnline ? ", magnetic shield halves sickness" : "")})";
            }
            if (CurrentEra == MarsEra.LivingWorld || LivingPlanetWon) return "Age V living world: open-sky living, burial no longer required";
            if (MagneticShieldOnline && PlanetAtmosphere + 1e-4f >= RadiationSafeAtmosphereAtm)
                return $"Magnetic shield online, air {PlanetAtmosphere:0.00} atm: cosmic-ray dose is low";
            string shield = MagneticShieldOnline ? "magnetic shield online" : "no magnetic shield";
            return $"Cosmic rays hazardous ({shield}, air {PlanetAtmosphere:0.000} atm)";
        }

        bool BurialTileValid(int tile, out MainGameTile t)
        {
            t = null;
            if (tile < 0 || tile >= Board.Tiles.Count) return false;
            t = Board.At(tile);
            return t.Building != MainGameBuildingId.None && IsColonistOccupiedBuilding(t.Building);
        }

        public bool IsRegolithBuried(int tile) => BurialTileValid(tile, out var t) && t.RegolithBuried;

        /// <summary>0..1 cover progress (1 when buried).</summary>
        public float RegolithBurialProgress(int tile)
        {
            if (!BurialTileValid(tile, out var t)) return 0f;
            if (t.RegolithBuried) return 1f;
            if (!t.BurialOrdered) return 0f;
            var job = FindActiveCivilJobForTile(tile, QrfCivilJobKind.RegolithBurial);
            if (job != null) return job.Progress;
            return Math.Clamp(t.BurialHoursDone / BurialCrewHoursTotal(t.Building), 0f, 1f);
        }

        public string BurialBuildingName(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return "";
            var id = Board.At(tile).Building;
            return id == MainGameBuildingId.CommandPost ? MainGameOutpostHub.HubName : MainGameData.Get(id).DisplayName;
        }

        public bool CanOrderRegolithBurial(int tile, out string why)
        {
            why = "";
            if (!BurialTileValid(tile, out var t)) { why = "Only the Starship and buildings where colonists stay, sleep or work indoors can be buried."; return false; }
            foreach (var s in Board.Sites) if (s.Tile == tile) { why = "Still under construction."; return false; }
            if (t.RegolithBuried) { why = "Already buried under regolith."; return false; }
            if (t.BurialOrdered) { why = "Burial crew already working."; return false; }
            int cost = BurialMaterialsCost(t.Building);
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < cost) { why = $"Needs {cost} Materials (have {have})."; return false; }
            return true;
        }

        public bool TryOrderRegolithBurial(int tile, out string message)
        {
            if (!CanOrderRegolithBurial(tile, out message)) return false;
            var t = Board.At(tile);
            int cost = BurialMaterialsCost(t.Building);
            TrySpendStock(MainGameResourceId.Minerals, cost);
            t.BurialOrdered = true;
            t.BurialHoursDone = 0f;
            var job = CreateBurialCivilJob(tile, t.Building, cost);
            var qrfTeam = !string.IsNullOrEmpty(job.assignedTeamId) ? FindQrfTeam(job.assignedTeamId) : null;
            float rate = QrfExcavationRateFor(qrfTeam);
            int days = (int)Math.Ceiling(job.workTotal / rate);
            string who = qrfTeam != null ? qrfTeam.name : "Regular burial detail";
            message = $"{who} ordered to bury {BurialBuildingName(tile)} (-{cost} Materials). About {days} days to excavate and compact {(int)Math.Round(job.workTotal)} m³ of regolith.";
            return true;
        }

        public bool TryCancelRegolithBurial(int tile, out string message)
        {
            message = "";
            if (!BurialTileValid(tile, out var t) || !t.BurialOrdered || t.RegolithBuried) { message = "No burial crew is working here."; return false; }
            int refund = BurialMaterialsCost(t.Building);
            AddStock(MainGameResourceId.Minerals, refund);
            t.BurialOrdered = false;
            t.BurialHoursDone = 0f;
            message = $"Regolith burial of {BurialBuildingName(tile)} cancelled (+{refund} Materials).";
            return true;
        }

        public string RegolithBurialStatusLine(int tile)
        {
            if (!BurialTileValid(tile, out var t)) return "";
            string rad = RadiationShieldingLine();
            if (t.RegolithBuried) return $"Buried under regolith: shielded from cosmic rays.\n<size=85%>{rad}</size>";
            if (t.BurialOrdered)
            {
                var job = FindActiveCivilJobForTile(tile, QrfCivilJobKind.RegolithBurial);
                if (job != null)
                {
                    var qrfTeam = !string.IsNullOrEmpty(job.assignedTeamId) ? FindQrfTeam(job.assignedTeamId) : null;
                    float rate = QrfExcavationRateFor(qrfTeam);
                    int daysLeft = Math.Max(1, (int)Math.Ceiling(Math.Max(0f, job.workTotal - job.workDone) / rate));
                    string who = qrfTeam != null ? qrfTeam.name : "Regular crew";
                    string pause = job.pausedForEmergency ? " (QRF diverted to emergency)" : OutdoorWorkPaused ? " (sheltering)" : "";
                    return $"{who} burying: {(int)Math.Round(job.Progress * 100f)}% ({daysLeft} d left){pause}.\n<size=85%>{rad}</size>";
                }
                float left = Math.Max(0f, BurialCrewHoursTotal(t.Building) - t.BurialHoursDone);
                float days = left / (BurialCrewSize * 8f);
                string wait = OutdoorWorkPaused ? " (crew sheltering)" : !ColonistsWorking ? " (crew stopped)" : "";
                return $"Burial crew piling regolith: {Math.Round(RegolithBurialProgress(tile) * 100f)}% covered, about {Math.Max(1, Math.Ceiling(days))} work days left{wait}.\n<size=85%>{rad}</size>";
            }
            return (CosmicRadiationHazardous ? "Unburied: colonists inside are exposed to cosmic rays." : "Unburied (shielding no longer required).")
                + $"\n<size=85%>{rad}</size>";
        }

        /// <summary>Tiles of finished occupied buildings that are not buried (this camp).</summary>
        public List<int> UnburiedOccupiedTiles()
        {
            var list = new List<int>();
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || !IsColonistOccupiedBuilding(t.Building) || t.RegolithBuried) continue;
                bool site = false;
                foreach (var s in Board.Sites) if (s.Tile == t.Index) { site = true; break; }
                if (!site) list.Add(t.Index);
            }
            return list;
        }

        int BuriedOccupiedCount()
        {
            int n = 0;
            foreach (var t in Board.Tiles)
                if (t.Building != MainGameBuildingId.None && IsColonistOccupiedBuilding(t.Building) && t.RegolithBuried) n++;
            return n;
        }

        /// <summary>Every work hour: burial crews pile regolith on each ordered building (continuous real time).</summary>
        public void TickRegolithBurialWorkHour(List<string> log)
        {
            if (OutdoorWorkPaused || !ColonistsWorking) return;
            float rate = BurialCrewSize * OutdoorStormBuildMult;
            foreach (var t in Board.Tiles)
            {
                if (!t.BurialOrdered || t.RegolithBuried) continue;
                if (FindActiveCivilJobForTile(t.Index, QrfCivilJobKind.RegolithBurial) != null) continue; // HGW-431: advanced by QRF CivilWork
                if (t.Building == MainGameBuildingId.None || !IsColonistOccupiedBuilding(t.Building)) { t.BurialOrdered = false; t.BurialHoursDone = 0f; continue; }
                t.BurialHoursDone += rate;
                if (t.BurialHoursDone + 1e-3f < BurialCrewHoursTotal(t.Building)) continue;
                CompleteBurial(t, log);
            }
        }

        void CompleteBurial(MainGameTile t, List<string> log)
        {
            t.RegolithBuried = true;
            t.BurialOrdered = false;
            t.BurialHoursDone = BurialCrewHoursTotal(t.Building);
            log?.Add($"{BurialBuildingName(t.Index)} is buried under compacted Martian regolith — shielded from cosmic rays.");
        }

        /// <summary>Every midnight: cosmic-ray dose for colonists in unburied occupied buildings, and the complaint clock.</summary>
        public void TickRegolithBurialDay(List<string> log)
        {
            if (!TerraformChapterActive || ContractCancelled) return;
            var unburied = UnburiedOccupiedTiles();
            int buried = BuriedOccupiedCount();
            int total = unburied.Count + buried;
            if (!CosmicRadiationHazardous || total == 0 || unburied.Count == 0)
            {
                burialExposedDays = 0f;
                cosmicDoseDays = Math.Max(0f, cosmicDoseDays - 0.5f);
                return;
            }
            cosmicPopupCooldownDays = Math.Max(0f, cosmicPopupCooldownDays - 1f);
            float frac = unburied.Count / (float)total;
            burialExposedDays += 1f;
            float baseDose = MainGameRealisticPlanetData.Enabled && MagneticShieldOnline ? frac * 0.5f : frac;
            cosmicDoseDays += baseDose * MedicalCosmicDoseMultiplier();
            while (cosmicDoseDays >= CosmicSickDoseDays)
            {
                cosmicDoseDays -= CosmicSickDoseDays;
                if (MedicalPreventsMajorOutbreaks) break;
                var pick = PickCosmicSickColonist();
                if (pick == null || IsSicknessSuppressedAt(ActiveCampIndex)) break;
                if (pick.TrySetState(ColonistState.Sick, Week))
                {
                    pick.SickWeeksLeft = Math.Max(pick.SickWeeksLeft, ApplyMedicalSicknessDuration(CycleCount(1) * 2));
                    cosmicSickTotal++;
                    cosmicPopupVictimName = pick.FirstName ?? "";
                    if (HasUnburiedUnorderedShelter() && cosmicPopupCooldownDays <= 0f)
                        cosmicPopupPending = true;
                    Satisfaction = Math.Clamp(Satisfaction - 2, 0, 100);
                    log?.Add($"{pick.FirstName} has cosmic-ray exposure sickness — living and working in unburied structures ({unburied.Count} still unburied). Bury them under regolith.");
                }
            }
        }

        MainGameColonist PickCosmicSickColonist()
        {
            MainGameColonist pick = null;
            foreach (var c in Roster)
            {
                if (c.State == ColonistState.Sick || c.State == ColonistState.Surveying) continue;
                if (pick == null || c.Morale + c.PendingMorale < pick.Morale + pick.PendingMorale) pick = c;
            }
            return pick;
        }

        /// <summary>Multi-year Time Skip: real elapsed work hours for burial crews and real elapsed days of exposure.</summary>
        double burialDayFrac;

        public void AdvanceRegolithBurialYears(float years, List<string> log)
        {
            if (years <= 0f) return;
            float workHours = years * MainGameWorksData.HoursPerYear * (8f / 24f);
            int steps = Math.Max(1, (int)Math.Ceiling(workHours / 8f));
            float per = workHours / steps;
            for (int i = 0; i < steps; i++)
            {
                if (OutdoorWorkPaused || !ColonistsWorking) break;
                foreach (var t in Board.Tiles)
                {
                    if (!t.BurialOrdered || t.RegolithBuried || !IsColonistOccupiedBuilding(t.Building)) continue;
                    t.BurialHoursDone += BurialCrewSize * per;
                    if (t.BurialHoursDone + 1e-3f >= BurialCrewHoursTotal(t.Building)) CompleteBurial(t, log);
                }
            }
            // HGW-407: short Globe steps carry their part of a day, so exposure is not lost.
            burialDayFrac += years * (double)MainGameWorksData.HoursPerYear / 24.0;
            int days = (int)Math.Floor(burialDayFrac + 1e-4);
            burialDayFrac = Math.Max(0.0, burialDayFrac - days);
            for (int d = 0; d < days; d++) TickRegolithBurialDay(log);
            burialComplaintDelayDays = Math.Max(0f, burialComplaintDelayDays - days);
            cosmicPopupCooldownDays = Math.Max(0f, cosmicPopupCooldownDays - days);
        }

        // ── Frostpunk 2-style burial complaint situation card ──

        public bool BurialComplaintDue()
        {
            if (!TerraformChapterActive || ContractCancelled || !CosmicRadiationHazardous) return false;
            if (burialComplaintDelayDays > 0f) return false;
            if (burialExposedDays < BurialComplaintAfterDays) return false;
            foreach (int tile in UnburiedOccupiedTiles())
                if (!Board.At(tile).BurialOrdered) return true;
            return false;
        }

        public string BurialComplaintSummary()
        {
            var un = UnburiedOccupiedTiles();
            bool ship = false;
            foreach (int t in un) if (Board.At(t).Building == MainGameBuildingId.CommandPost) ship = true;
            string list = ship ? "the Starship" : "";
            int others = un.Count - (ship ? 1 : 0);
            if (others > 0) list += (list.Length > 0 ? " and " : "") + $"{others} occupied building{(others == 1 ? "" : "s")}";
            return list.Length > 0 ? list : "no buildings";
        }

        /// <summary>0 = order immediate burial crews, 1 = promise burial soon, 2 = defer (satisfaction / sickness cost).</summary>
        /// <summary>HGW-407: why ORDER IMMEDIATE REGOLITH BURIAL would start no crew ("" when it would).</summary>
        public string WhyCannotOrderBurialNow()
        {
            var un = UnburiedOccupiedTiles();
            un.Sort((a, b) => (Board.At(a).Building == MainGameBuildingId.CommandPost ? 0 : 1) - (Board.At(b).Building == MainGameBuildingId.CommandPost ? 0 : 1));
            foreach (int tile in un)
            {
                if (Board.At(tile).BurialOrdered) continue;
                return CanOrderRegolithBurial(tile, out string why) ? "" : "Burial can't start yet: " + why;
            }
            return "Burial crews are already at work.";
        }

        public bool ResolveBurialComplaint(int choice, out string outcome)
        {
            outcome = "";
            burialComplaints++;
            OnBurialChoice(choice, 0);
            burialExposedDays = 0f;
            if (choice == 0)
            {
                int started = 0, cost = 0;
                var un = UnburiedOccupiedTiles();
                un.Sort((a, b) => (Board.At(a).Building == MainGameBuildingId.CommandPost ? 0 : 1) - (Board.At(b).Building == MainGameBuildingId.CommandPost ? 0 : 1));
                foreach (int tile in un)
                {
                    if (Board.At(tile).BurialOrdered) continue;
                    if (!TryOrderRegolithBurial(tile, out _)) break;
                    started++;
                    cost += BurialMaterialsCost(Board.At(tile).Building);
                }
                burialComplaintDelayDays = BurialPromiseDays;
                Satisfaction = Math.Clamp(Satisfaction + (started > 0 ? 2 : -2), 0, 100);
                outcome = started > 0
                    ? $"Burial crews ordered to {started} structure{(started == 1 ? "" : "s")} (-{cost} Materials). The colonists see the regolith crews at work (+2 Satisfaction)."
                    : "No burial crew could start — not enough Materials. The colonists are unconvinced (-2 Satisfaction).";
                return true;
            }
            if (choice == 1)
            {
                burialComplaintDelayDays = BurialPromiseDays;
                Satisfaction = Math.Clamp(Satisfaction - 1, 0, 100);
                outcome = $"You promised to bury the shelters soon (-1 Satisfaction). The colonists will hold you to it in about {(int)BurialPromiseDays} days.";
                return true;
            }
            burialComplaintDelayDays = BurialDeferDays;
            Satisfaction = Math.Clamp(Satisfaction - 6, 0, 100);
            cosmicDoseDays += CosmicSickDoseDays * 0.5f;
            var sick = PickCosmicSickColonist();
            string sickText = "";
            if (sick != null && !MedicalPreventsMajorOutbreaks && sick.TrySetState(ColonistState.Sick, Week))
            {
                sick.SickWeeksLeft = Math.Max(sick.SickWeeksLeft, ApplyMedicalSicknessDuration(CycleCount(1) * 2));
                cosmicSickTotal++;
                sickText = $" {sick.FirstName} reports radiation sickness.";
            }
            outcome = $"You deferred the regolith burial procedure. Colonists feel ignored (-6 Satisfaction).{sickText}";
            return true;
        }

        // ── HGW-421: Cosmic Radiation Exposure Situation Popup ──

        public int UnburiedUnorderedCount()
        {
            int n = 0;
            foreach (int tile in UnburiedOccupiedTiles())
                if (!Board.At(tile).BurialOrdered) n++;
            return n;
        }

        public bool HasUnburiedUnorderedShelter() => UnburiedUnorderedCount() > 0;

        public bool CosmicRadiationExposureDue()
        {
            if (!TerraformChapterActive || ContractCancelled || !CosmicRadiationHazardous) return false;
            if (cosmicPopupCooldownDays > 0f) return false;
            if (!HasUnburiedUnorderedShelter()) return false;
            if (cosmicPopupPending) return true;
            return CountState(ColonistState.Sick) > 0 && IsRadiationDrivenSickness();
        }

        /// <summary>0 = Order regolith burial on unburied shelters, 1 = Run Emergency Outbreak Protocol, 2 = Defer for now.</summary>
        public bool ResolveCosmicRadiationExposure(int choice, out string outcome)
        {
            outcome = "";
            cosmicPopupPending = false;
            cosmicPopupCooldownDays = CosmicPopupCooldownMinDays;

            if (choice == 0)
            {
                int started = 0, cost = 0;
                var un = UnburiedOccupiedTiles();
                un.Sort((a, b) => (Board.At(a).Building == MainGameBuildingId.CommandPost ? 0 : 1) - (Board.At(b).Building == MainGameBuildingId.CommandPost ? 0 : 1));
                foreach (int tile in un)
                {
                    if (Board.At(tile).BurialOrdered) continue;
                    if (!TryOrderRegolithBurial(tile, out _)) break;
                    started++;
                    cost += BurialMaterialsCost(Board.At(tile).Building);
                }
                string medNote = "";
                if (ActiveSickCount() > 0 && TryStartOutbreakProtocol(ActiveCampIndex, out _))
                    medNote = " Emergency Outbreak Protocol also started for sick crew.";
                Satisfaction = Math.Clamp(Satisfaction + (started > 0 ? 2 : -1), 0, 100);
                outcome = started > 0
                    ? $"Regolith burial ordered on {started} unburied shelter{(started == 1 ? "" : "s")} (-{cost} Materials). Cosmic-ray sickness will stop once cover is compacted.{medNote}"
                    : "Not enough Materials to start regolith burial yet. Gather Materials and right-click unburied shelters to bury them.";
                return true;
            }

            if (choice == 1)
            {
                if (TryStartOutbreakProtocol(ActiveCampIndex, out string msg))
                {
                    outcome = msg + " Remember to bury unburied shelters under regolith or cosmic rays will cause new cases.";
                }
                else
                {
                    int treated = 0;
                    foreach (var c in Roster)
                    {
                        if (c.State != ColonistState.Sick && c.SickWeeksLeft <= 0) continue;
                        c.SickWeeksLeft = Math.Max(1, c.SickWeeksLeft / 2);
                        treated++;
                    }
                    outbreakImmunityHours[ActiveCampIndex] = Math.Max(
                        outbreakImmunityHours.TryGetValue(ActiveCampIndex, out float cur) ? cur : 0f, 72f);
                    outcome = treated > 0
                        ? $"Field medics treated {treated} sick colonist{(treated == 1 ? "" : "s")} and suppressed new cases briefly. Bury unburied shelters to stop cosmic-ray exposure."
                        : "Medical triage on standby — bury unburied shelters under regolith to prevent cosmic-ray sickness.";
                }
                return true;
            }

            int left = UnburiedUnorderedCount();
            outcome = $"Deferred shielding for now. Cosmic-ray sickness will keep recurring while {left} shelter{(left == 1 ? "" : "s")} remain unburied.";
            return true;
        }

        public void DebugForceCosmicRadiationPopup()
        {
            cosmicPopupPending = true;
            cosmicPopupCooldownDays = 0f;
            if (string.IsNullOrEmpty(cosmicPopupVictimName) && Roster.Count > 0)
                cosmicPopupVictimName = Roster[0].FirstName ?? "Crew";
        }

        internal void CaptureRegolithBurial(MainGameColonySnapshot s)
        {
            s.cosmicDoseDays = cosmicDoseDays;
            s.burialExposedDays = burialExposedDays;
            s.burialComplaintDelayDays = burialComplaintDelayDays;
            s.burialComplaints = burialComplaints;
            s.cosmicSickTotal = cosmicSickTotal;
            s.cosmicPopupPending = cosmicPopupPending;
            s.cosmicPopupCooldownDays = cosmicPopupCooldownDays;
            s.cosmicPopupVictimName = cosmicPopupVictimName ?? "";
        }

        internal void RestoreRegolithBurial(MainGameColonySnapshot s)
        {
            cosmicDoseDays = Math.Max(0f, s.cosmicDoseDays);
            burialExposedDays = Math.Max(0f, s.burialExposedDays);
            burialComplaintDelayDays = Math.Max(0f, s.burialComplaintDelayDays);
            burialComplaints = Math.Max(0, s.burialComplaints);
            cosmicSickTotal = Math.Max(0, s.cosmicSickTotal);
            cosmicPopupPending = s.cosmicPopupPending;
            cosmicPopupCooldownDays = Math.Max(0f, s.cosmicPopupCooldownDays);
            cosmicPopupVictimName = s.cosmicPopupVictimName ?? "";
        }

        /// <summary>Demolish: a new building on this tile starts unburied.</summary>
        internal static void ClearRegolithBurial(MainGameTile t)
        {
            if (t == null) return;
            t.RegolithBuried = false;
            t.BurialOrdered = false;
            t.BurialHoursDone = 0f;
        }

        // ── Verification driver (inert unless TT_HGW357_VERIFY_DIR is set; never used in normal play) ──
        public void DebugFinishAllBurials()
        {
            foreach (var t in Board.Tiles)
                if (t.BurialOrdered && !t.RegolithBuried) CompleteBurial(t, null);
        }

        public void DebugForceBurialComplaint()
        {
            burialExposedDays = BurialComplaintAfterDays + 1f;
            burialComplaintDelayDays = 0f;
        }
    }
}
