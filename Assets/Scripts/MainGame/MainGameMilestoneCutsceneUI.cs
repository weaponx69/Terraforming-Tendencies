using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GameDevTV.RTS.Audio;
using GameDevTV.RTS.Diagnostics;
using GameDevTV.RTS.UI;
using GameDevTV.RTS.Utilities;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-338: Bitmask of milestone FMV situation cards already shown in this save.
    /// Stored backward-compatibly in <see cref="MainGameColonySnapshot.seenCutsceneFlags"/>.
    /// </summary>
    [Flags]
    public enum MilestoneCutsceneFlag
    {
        None               = 0,
        Landing            = 1 << 0,
        OutpostFounded     = 1 << 1,
        AgeIndustrial      = 1 << 2,
        AgeAtmospheric     = 1 << 3,
        AgeGreen           = 1 << 4,
        AgeLiving          = 1 << 5,
        FirstLiquidWater   = 1 << 6,
        FirstOutdoorPlants = 1 << 7,
        BreathableAir         = 1 << 8,
        TimeSkipMilestone     = 1 << 9,
        LivingPlanet          = 1 << 10,
        Age1EquatorialThaw    = 1 << 11,
        Age1AerogelOasis      = 1 << 12,
        Age1MicrobeBloom      = 1 << 13,
        Age1PolarFrostRetreat = 1 << 14,
        Age1OverlandRoute     = 1 << 15
    }

    /// <summary>One queued situation-card FMV milestone cutscene payload.</summary>
    public sealed class MilestoneCutsceneRequest
    {
        public MilestoneCutsceneFlag Flag;
        /// <summary>Clip stem inside Assets/StreamingAssets/Cutscenes/ (e.g. "landing" -> landing.mp4 / landing.webm).</summary>
        public string ClipId = "";
        /// <summary>Optional Resources path to a 16:9 milestone illustration shown with subtle Ken Burns motion when no video clip exists.</summary>
        public string ArtworkResourcePath = "";
        public string Badge = "";
        public string AccentTag = "";
        public string Title = "";
        public string Subtitle = "";
        public Color AccentColor = new(0.45f, 0.85f, 1f, 1f);
        public bool Repeatable;
    }

    /// <summary>
    /// HGW-338: Colony-side state, save serialization, and trigger helpers for situation-card FMV milestone cutscenes.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public int SeenCutsceneFlags { get; private set; }

        readonly Queue<MilestoneCutsceneRequest> pendingMilestoneCutscenes = new();

        public bool HasPendingMilestoneCutscene => pendingMilestoneCutscenes.Count > 0;

        public bool HasSeenCutscene(MilestoneCutsceneFlag flag) =>
            flag != MilestoneCutsceneFlag.None && (SeenCutsceneFlags & (int)flag) != 0;

        public void MarkCutsceneSeen(MilestoneCutsceneFlag flag)
        {
            if (flag != MilestoneCutsceneFlag.None)
                SeenCutsceneFlags |= (int)flag;
        }

        public bool TryDequeueMilestoneCutscene(out MilestoneCutsceneRequest req)
        {
            if (pendingMilestoneCutscenes.Count > 0)
            {
                req = pendingMilestoneCutscenes.Dequeue();
                return true;
            }
            req = null;
            return false;
        }

        public void EnqueueMilestoneCutscene(MilestoneCutsceneRequest req)
        {
            if (req == null) return;
            if (!req.Repeatable && HasSeenCutscene(req.Flag)) return;
            if (req.Flag != MilestoneCutsceneFlag.None)
                SeenCutsceneFlags |= (int)req.Flag;
            pendingMilestoneCutscenes.Enqueue(req);
        }

        internal void ResetMilestoneCutscenesForNewRun()
        {
            SeenCutsceneFlags = 0;
            pendingMilestoneCutscenes.Clear();
        }

        internal void CaptureMilestoneCutscenes(MainGameColonySnapshot snap)
        {
            if (snap == null) return;
            snap.seenCutsceneFlags = SeenCutsceneFlags;
        }

        internal void RestoreMilestoneCutscenes(MainGameColonySnapshot snap)
        {
            pendingMilestoneCutscenes.Clear();
            SeenCutsceneFlags = snap != null ? snap.seenCutsceneFlags : 0;

            // Backward compatibility: older saves (seenCutsceneFlags == 0) that already progressed past initial landing
            // seed already-passed one-shot flags so loading an existing save never replays past cutscenes.
            if (SeenCutsceneFlags == 0 && IsProgressedExistingSave())
            {
                MarkCutsceneSeen(MilestoneCutsceneFlag.Landing);
                if (FoundedSiteCount() >= 2) MarkCutsceneSeen(MilestoneCutsceneFlag.OutpostFounded);
                if (CurrentEra >= MarsEra.IndustrialOutposts) MarkCutsceneSeen(MilestoneCutsceneFlag.AgeIndustrial);
                if (CurrentEra >= MarsEra.AtmosphericDawn) MarkCutsceneSeen(MilestoneCutsceneFlag.AgeAtmospheric);
                if (CurrentEra >= MarsEra.GreenFrontier) MarkCutsceneSeen(MilestoneCutsceneFlag.AgeGreen);
                if (CurrentEra >= MarsEra.LivingWorld) MarkCutsceneSeen(MilestoneCutsceneFlag.AgeLiving);
                if ((MainGameRealisticPlanetData.Enabled ? realisticPlanet.WaterStands : PlanetTemperature >= 0f) && PlanetWater >= 0.5f) MarkCutsceneSeen(MilestoneCutsceneFlag.FirstLiquidWater);
                if (PlantCover > 0.01f) MarkCutsceneSeen(MilestoneCutsceneFlag.FirstOutdoorPlants);
                if (MainGameRealisticPlanetData.Enabled ? Breathable : PlanetOxygen >= MainGameWorksData.BreathableOxygen && PlanetAtmosphere >= 0.65f)
                    MarkCutsceneSeen(MilestoneCutsceneFlag.BreathableAir);
                if (LivingPlanetWon) MarkCutsceneSeen(MilestoneCutsceneFlag.LivingPlanet);
                if (PlanetTemperature >= -50f && (Built(MainGamePlanetProject.NanorodLoft) > 0 || PolarReleaseRunning))
                    MarkCutsceneSeen(MilestoneCutsceneFlag.Age1PolarFrostRetreat);
                if (PlanetTemperature >= -40f)
                    MarkCutsceneSeen(MilestoneCutsceneFlag.Age1EquatorialThaw);
                if (AerogelCovers >= 1)
                    MarkCutsceneSeen(MilestoneCutsceneFlag.Age1AerogelOasis);
                if (MicrobesSeeded && (!MainGameRealisticPlanetData.Enabled || realisticPlanet.S.microbes >= 2.0))
                    MarkCutsceneSeen(MilestoneCutsceneFlag.Age1MicrobeBloom);
                if (FoundedSiteCount() >= 2)
                    MarkCutsceneSeen(MilestoneCutsceneFlag.Age1OverlandRoute);
            }
        }

        // ── Age I Celebratory Milestones (non-blocking to the 50-year Age I deadline) ──

        public float RealisticMicrobesPercent =>
            MainGameRealisticPlanetData.Enabled ? (float)realisticPlanet.S.microbes : (MicrobesSeeded ? 5f : 0f);

        public bool HasPolarFrostRetreatMilestone =>
            HasSeenCutscene(MilestoneCutsceneFlag.Age1PolarFrostRetreat)
            || (PlanetTemperature >= -50f && (Built(MainGamePlanetProject.NanorodLoft) > 0 || PolarReleaseRunning));

        public bool HasEquatorialThawMilestone =>
            HasSeenCutscene(MilestoneCutsceneFlag.Age1EquatorialThaw)
            || PlanetTemperature >= -40f;

        public bool HasAerogelOasisMilestone =>
            HasSeenCutscene(MilestoneCutsceneFlag.Age1AerogelOasis)
            || AerogelCovers >= 1;

        public bool HasMicrobeBloomMilestone =>
            HasSeenCutscene(MilestoneCutsceneFlag.Age1MicrobeBloom)
            || (MicrobesSeeded && (!MainGameRealisticPlanetData.Enabled || realisticPlanet.S.microbes >= 2.0));

        public bool HasOverlandRouteMilestone =>
            HasSeenCutscene(MilestoneCutsceneFlag.Age1OverlandRoute)
            || FoundedSiteCount() >= 2;

        /// <summary>
        /// Evaluates the five celebratory Age I milestones. Each fires once per save, updates the 3D Mars Globe,
        /// and queues its custom unlock cutscene without blocking the 50-year Age I deadline.
        /// </summary>
        public void CheckAge1CelebratoryMilestones(List<string> log = null)
        {
            if (!HasSeenCutscene(MilestoneCutsceneFlag.Age1PolarFrostRetreat)
                && PlanetTemperature >= -50f
                && (Built(MainGamePlanetProject.NanorodLoft) > 0 || PolarReleaseRunning))
            {
                EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
                {
                    Flag = MilestoneCutsceneFlag.Age1PolarFrostRetreat,
                    ClipId = "age1_polar_frost_retreat",
                    ArtworkResourcePath = "UI/Age1Milestones/age1_polar_frost_retreat",
                    Badge = $"YEAR {Year}  ·  AGE I MILESTONE",
                    AccentTag = "CO2 SUBLIMATION",
                    Title = "POLAR FROST RETREAT",
                    Subtitle = $"Graphene aerosol warming has lifted Mars to {PlanetTemperature:0.0}°C, sublimating seasonal polar CO2 frost.\nThe polar caps are visibly receding as a warm amber haze thickens the sky.",
                    AccentColor = new Color(1.0f, 0.72f, 0.30f, 1f),
                    Repeatable = false
                });
                log?.Add("Age I Milestone: Polar frost retreat — seasonal polar CO2 frost is sublimating into amber atmospheric haze.");
            }

            if (!HasSeenCutscene(MilestoneCutsceneFlag.Age1EquatorialThaw)
                && PlanetTemperature >= -40f)
            {
                EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
                {
                    Flag = MilestoneCutsceneFlag.Age1EquatorialThaw,
                    ClipId = "age1_equatorial_thaw",
                    ArtworkResourcePath = "UI/Age1Milestones/age1_equatorial_thaw",
                    Badge = $"YEAR {Year}  ·  AGE I MILESTONE",
                    AccentTag = "SEASONAL MELTWATER",
                    Title = "FIRST EQUATORIAL THAW",
                    Subtitle = $"Midday sun over Hellas and Valles Marineris has crossed 0°C at {PlanetTemperature:0.0}°C global mean.\nThe first seasonal meltwater pockets and runoff channels now glisten across Martian lowlands.",
                    AccentColor = new Color(0.30f, 0.84f, 1.0f, 1f),
                    Repeatable = false
                });
                log?.Add("Age I Milestone: First equatorial thaw — seasonal meltwater pockets have appeared in sunny equatorial lowlands.");
            }

            if (!HasSeenCutscene(MilestoneCutsceneFlag.Age1AerogelOasis)
                && AerogelCovers >= 1)
            {
                EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
                {
                    Flag = MilestoneCutsceneFlag.Age1AerogelOasis,
                    ClipId = "age1_aerogel_oasis",
                    ArtworkResourcePath = "UI/Age1Milestones/age1_aerogel_oasis",
                    Badge = $"YEAR {Year}  ·  AGE I MILESTONE",
                    AccentTag = "SILICA-AEROGEL GREENHOUSE",
                    Title = "FIRST AEROGEL OASIS",
                    Subtitle = "Translucent silica-aerogel covers now blanket an icy lowland basin, trapping sunlight while blocking UV.\nA warm liquid-water microclimate is open for early surface farms and life.",
                    AccentColor = new Color(0.55f, 0.94f, 0.92f, 1f),
                    Repeatable = false
                });
                log?.Add("Age I Milestone: First Aerogel oasis — translucent silica-aerogel covers have created a warm surface pocket.");
            }

            if (!HasSeenCutscene(MilestoneCutsceneFlag.Age1MicrobeBloom)
                && MicrobesSeeded
                && (!MainGameRealisticPlanetData.Enabled || realisticPlanet.S.microbes >= 2.0))
            {
                float pct = RealisticMicrobesPercent;
                EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
                {
                    Flag = MilestoneCutsceneFlag.Age1MicrobeBloom,
                    ClipId = "age1_microbe_bloom",
                    ArtworkResourcePath = "UI/Age1Milestones/age1_microbe_bloom",
                    Badge = $"YEAR {Year}  ·  AGE I MILESTONE",
                    AccentTag = "EXTREMOPHILE FOOTHOLD",
                    Title = "FIRST WILD MICROBE BLOOM",
                    Subtitle = $"Pioneer microbes have spread beyond the domes, reaching {pct:0.0}% wild basin coverage.\nDark-olive microbial mats are stripping perchlorates and awakening Martian regolith.",
                    AccentColor = new Color(0.40f, 0.92f, 0.62f, 1f),
                    Repeatable = false
                });
                log?.Add($"Age I Milestone: First wild microbe bloom — pioneer microbes established at {pct:0.0}% wild coverage.");
            }

            if (!HasSeenCutscene(MilestoneCutsceneFlag.Age1OverlandRoute)
                && FoundedSiteCount() >= 2)
            {
                EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
                {
                    Flag = MilestoneCutsceneFlag.Age1OverlandRoute,
                    ClipId = "age1_overland_route",
                    ArtworkResourcePath = "UI/Age1Milestones/age1_overland_route",
                    Badge = $"YEAR {Year}  ·  AGE I MILESTONE",
                    AccentTag = "SURFACE LOGISTICS",
                    Title = "FIRST OVERLAND SUPPLY ROUTE",
                    Subtitle = $"Pressurized rover convoys now link {FoundedSiteCount()} active Martian settlements across the surface.\nRegular overland supply runs keep both colonies fed, fueled, and connected.",
                    AccentColor = new Color(1.0f, 0.84f, 0.34f, 1f),
                    Repeatable = false
                });
                log?.Add("Age I Milestone: First overland supply route — pressurized rover convoys now link your Martian settlements.");
            }
        }

        bool IsProgressedExistingSave()
        {
            if (Week > 1 || CurrentEra > MarsEra.FrontierLanding || TerraformChapterActive || LivingPlanetWon) return true;
            if (SkipsTaken > 0 || FoundedSiteCount() >= 2) return true;
            if (Board != null && Board.Tiles != null)
            {
                foreach (var t in Board.Tiles)
                    if (t.Building != MainGameBuildingId.None) return true;
            }
            return false;
        }

        // ── Trigger Helpers ──────────────────────────────────────────────

        public void QueueLandingCutscene()
        {
            EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
            {
                Flag = MilestoneCutsceneFlag.Landing,
                ClipId = "landing",
                Badge = $"YEAR {Year}  ·  {MainGameEraData.EraRoman(CurrentEra)}",
                AccentTag = "LANDING BASIN",
                Title = "STARSHIP TOUCHDOWN",
                Subtitle = "Engines cut over Landing Basin as the dust settles across Mars.\nEstablish power, locate ice, and secure humanity's first foothold.",
                AccentColor = new Color(0.45f, 0.85f, 1f, 1f),
                Repeatable = false
            });
        }

        public void QueueOutpostFoundedCutscene(string sectorName, string specialtyLabel)
        {
            string site = string.IsNullOrWhiteSpace(sectorName) ? "New Settlement" : sectorName;
            string spec = string.IsNullOrWhiteSpace(specialtyLabel) ? "Frontier Outpost" : specialtyLabel;
            EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
            {
                Flag = MilestoneCutsceneFlag.OutpostFounded,
                ClipId = "expedition_launch",
                Badge = $"YEAR {Year}  ·  {MainGameEraData.EraRoman(CurrentEra)}",
                AccentTag = "EXPEDITION ARRIVAL",
                Title = $"OUTPOST FOUNDED: {site.ToUpperInvariant()}",
                Subtitle = $"Expedition crews have anchored a permanent {spec} settlement at {site}.\nMars now hosts {FoundedSiteCount()} active settlements under your banner.",
                AccentColor = new Color(1f, 0.78f, 0.28f, 1f),
                Repeatable = true
            });
        }

        public void QueueAgeTransitionCutscene(MarsEra newEra)
        {
            MilestoneCutsceneFlag flag;
            string clipId;
            Color accent;
            switch (newEra)
            {
                case MarsEra.IndustrialOutposts:
                    flag = MilestoneCutsceneFlag.AgeIndustrial;
                    clipId = "age_industrial";
                    accent = new Color(1f, 0.76f, 0.26f, 1f);
                    break;
                case MarsEra.AtmosphericDawn:
                    flag = MilestoneCutsceneFlag.AgeAtmospheric;
                    clipId = "age_atmospheric";
                    accent = new Color(0.45f, 0.86f, 1f, 1f);
                    break;
                case MarsEra.GreenFrontier:
                    flag = MilestoneCutsceneFlag.AgeGreen;
                    clipId = "age_green";
                    accent = new Color(0.42f, 0.90f, 0.56f, 1f);
                    break;
                case MarsEra.LivingWorld:
                    flag = MilestoneCutsceneFlag.AgeLiving;
                    clipId = "age_living";
                    accent = new Color(0.50f, 0.94f, 0.72f, 1f);
                    break;
                default:
                    return;
            }

            string eraName = MainGameEraData.EraName(newEra);
            string arch = MainGameEraData.ArchitectureStyle(newEra);
            string legacy = ColonyLegacyTitle;
            EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
            {
                Flag = flag,
                ClipId = clipId,
                Badge = $"YEAR {Year}  ·  NEW MARS AGE",
                AccentTag = MainGameEraData.EraRoman(newEra),
                Title = eraName.ToUpperInvariant(),
                Subtitle = MainGameRealisticPlanetData.Enabled
                    ? $"{legacy} enters a new epoch with {MainGameEraData.FormatPopulation(PlanetaryPopulation)} people.\nNext mission: {MainGameMissionData.For(newEra).Title}. {AgeMissionBrief(newEra)}"
                    : $"{legacy} enters a new epoch — architecture evolves to {arch}.\nPlanetary population: {MainGameEraData.FormatPopulation(PlanetaryPopulation)} across {FoundedSiteCount()} settlements.",
                AccentColor = accent,
                Repeatable = false
            });
        }

        static string AgeMissionBrief(MarsEra era) => era switch
        {
            MarsEra.IndustrialOutposts => "Grow microbes and algae in the ice-covered lakes.",
            MarsEra.AtmosphericDawn => "Build oxygen and spread lichen and moss.",
            MarsEra.GreenFrontier => "Grow hardy plants across half of Mars.",
            _ => "Grow crops and forests and finish a breathable world."
        };

        public void QueueTerraformBreakthroughCutscene(string goalKey)
        {
            switch (goalKey)
            {
                case "thaw":
                    EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
                    {
                        Flag = MilestoneCutsceneFlag.FirstLiquidWater,
                        ClipId = "first_liquid_water",
                        Badge = $"YEAR {Year}  ·  PLANETARY BREAKTHROUGH",
                        AccentTag = "HYDROSPHERE ONLINE",
                        Title = "FIRST LIQUID WATER",
                        Subtitle = $"Mars has crossed {PlanetTemperature:0.0}°C at {PlanetAtmosphere:0.000} atm — meltwater now stands in open basins.\n{(MainGameRealisticPlanetData.Enabled ? "Camp ground is soft now; pile foundations to keep buildings steady. Pioneer microbes can be seeded now." : "Detoxify perchlorate soil next so outdoor ecosystems can take root.")}",
                        AccentColor = new Color(0.38f, 0.84f, 1f, 1f),
                        Repeatable = false
                    });
                    break;
                case "plants":
                    EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
                    {
                        Flag = MilestoneCutsceneFlag.FirstOutdoorPlants,
                        ClipId = "first_outdoor_plants",
                        Badge = $"YEAR {Year}  ·  PLANETARY BREAKTHROUGH",
                        AccentTag = "BIOSPHERE IGNITED",
                        Title = "FIRST OUTDOOR PLANTS",
                        Subtitle = $"{(MainGameRealisticPlanetData.Enabled ? "Hardy pioneer plants" : "Hardy crops and pioneer flora")} now grow under open Martian skies ({PlanetTemperature:0.0}°C).\n{(MainGameRealisticPlanetData.Enabled ? "Oxygen will climb over millennia as the biosphere grows." : "Oxygen will climb across decades as your planetary biosphere expands.")}",
                        AccentColor = new Color(0.42f, 0.90f, 0.56f, 1f),
                        Repeatable = false
                    });
                    break;
                case "living":
                    EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
                    {
                        Flag = MilestoneCutsceneFlag.LivingPlanet,
                        ClipId = "living_planet",
                        Badge = $"YEAR {Year}  ·  VICTORY",
                        AccentTag = "A LIVING PLANET",
                        Title = "MARS IS ALIVE",
                        Subtitle = $"{ColonyLegacyTitle} ({ColonyLegacyEpithet}) has forged a breathing second home.\n{PlanetAtmosphere:0.00} atm · {PlanetOxygen:0.0}{(MainGameRealisticPlanetData.Enabled ? " kPa" : "%")} O2 · {PlanetTemperature:0.0}°C · Pop {MainGameEraData.FormatPopulation(PlanetaryPopulation)}.",
                        AccentColor = new Color(0.50f, 0.95f, 0.72f, 1f),
                        Repeatable = false
                    });
                    break;
            }
        }

        public void QueueBreathableAirCutscene()
        {
            EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
            {
                Flag = MilestoneCutsceneFlag.BreathableAir,
                ClipId = "breathable_air",
                Badge = $"YEAR {Year}  ·  PLANETARY BREAKTHROUGH",
                AccentTag = MainGameRealisticPlanetData.Enabled ? "BREATHABLE ATMOSPHERE" : "SHIRTSLEEVE ATMOSPHERE",
                Title = "BREATHABLE MARTIAN AIR",
                Subtitle = MainGameRealisticPlanetData.Enabled ? $"Open-sky air reached {MainGameRealisticWorks.Pa(realisticPlanet.S.o2)} of O2 with CO2 under 1 kPa.\nColonists can work outside in outdoor workwear for the first time in history." : $"Open-sky air reached {PlanetAtmosphere:0.00} atm and {PlanetOxygen:0.0}% O2 under the magnetic shield.\nColonists can step outside without EVA suits for the first time in history.",
                AccentColor = new Color(0.52f, 0.92f, 1f, 1f),
                Repeatable = false
            });
        }

        public void QueueTimeSkipCutscene(float simulatedYears, float t0, float p0, int pop0, string stopReason)
        {
            if (simulatedYears < 5f) return;
            string span = MainGameWorksData.FormatYears(simulatedYears);
            var delta = new StringBuilder();
            delta.Append($"Temp {t0:0.0} -> {PlanetTemperature:0.0}°C  ·  ");
            delta.Append($"Air {p0:0.000} -> {PlanetAtmosphere:0.000} atm  ·  ");
            delta.Append($"Pop {pop0} -> {PopulationTotal} (Planet {MainGameEraData.FormatPopulation(PlanetaryPopulation)})");

            string line2 = string.IsNullOrWhiteSpace(stopReason)
                ? $"Colony operations and terraforming megaprojects advanced cleanly across {span}."
                : $"Paused early: {stopReason}.";

            EnqueueMilestoneCutscene(new MilestoneCutsceneRequest
            {
                Flag = MilestoneCutsceneFlag.TimeSkipMilestone,
                ClipId = "time_skip",
                Badge = $"YEAR {Year}  ·  TIME SKIP (+{span.ToUpperInvariant()})",
                AccentTag = MainGameEraData.EraRoman(CurrentEra),
                Title = $"{span.ToUpperInvariant()} ON MARS",
                Subtitle = $"{delta}\n{line2}",
                AccentColor = new Color(0.48f, 0.84f, 1f, 1f),
                Repeatable = true
            });
        }

        internal static string FormatSpecialtyLabel(MainGameSectorSpecialty spec)
        {
            string raw = spec.ToString();
            if (string.IsNullOrEmpty(raw)) return "Frontier";
            var sb = new StringBuilder(raw.Length + 4);
            for (int i = 0; i < raw.Length; i++)
            {
                if (i > 0 && char.IsUpper(raw[i])) sb.Append(' ');
                sb.Append(raw[i]);
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// HGW-338: Frostpunk 2 / Civilization style situation-card FMV overlay for key colony & planetary milestones.
    /// Plays real .mp4 / .webm clips from Assets/StreamingAssets/Cutscenes/&lt;clipId&gt; when present, and falls back
    /// seamlessly to a live slow-panning in-game camera + animated hard-sci-fi telemetry backdrop when no clip file exists yet.
    /// </summary>
    public sealed class MainGameMilestoneCutsceneUI : MonoBehaviour
    {
        public static MainGameMilestoneCutsceneUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance.activeReq != null;

        /// <summary>Clip id of the milestone cutscene card on screen ("landing", "living_planet", ...), or null when none.</summary>
        public static string ActiveClipId => Instance != null && Instance.activeReq != null ? Instance.activeReq.ClipId : null;

        const float CardWidth = 920f;
        const float ViewportHeight = 404f;
        const float LandingDelaySeconds = 1.2f;
        const float VideoPrepareTimeout = 5.0f;

        // Heavenly Games Workshop bold navy palette (no rainbow strip)
        static readonly Color ScrimColor = new(0.015f, 0.032f, 0.068f, 0.78f);
        static readonly Color CardNavy = new(0.043f, 0.086f, 0.157f, 0.98f);    // #0B1628
        static readonly Color HeaderNavy = new(0.075f, 0.149f, 0.259f, 1.00f);  // #132642
        static readonly Color FooterNavy = new(0.055f, 0.106f, 0.192f, 1.00f);
        static readonly Color ButtonNavy = new(0.115f, 0.245f, 0.420f, 1.00f);
        static readonly Color Cyan = new(0.45f, 0.85f, 1f, 1f);

        MilestoneCutsceneRequest activeReq;
        MainGameColony seenColony;
        float activeSince = -1f;
        bool pausedClockForCard;
        bool usingVideo;
        bool usingArtwork;
        Texture2D activeArtworkTex;
        float videoPrepareDeadline = -1f;
        float cardOpenTime;

        // UI references
        Canvas canvas;
        GameObject scrimGo;
        Outline cardBorder;
        Image accentRule;
        TextMeshProUGUI badgeLabel;
        TextMeshProUGUI accentTagLabel;
        RawImage viewportImage;
        TextMeshProUGUI feedStatusLabel;
        TextMeshProUGUI telemetryLabel;
        TextMeshProUGUI titleLabel;
        TextMeshProUGUI subtitleLabel;
        RectTransform scanlineRt;
        Image reticleImg;

        // Video + live fallback camera
        RenderTexture viewportRt;
        VideoPlayer vp;
        AudioSource audioSrc;
        Camera fallbackCam;
        Texture2D proceduralFallbackTex;
        Vector3 fallbackPivot;
        float fallbackOrbitRadius;
        float fallbackOrbitHeight;
        float fallbackOrbitAngle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureExists()
        {
            if (TTFastBoot.InBootScene) return;
            Ensure();
        }

        public static MainGameMilestoneCutsceneUI Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject(nameof(MainGameMilestoneCutsceneUI));
            return go.AddComponent<MainGameMilestoneCutsceneUI>();
        }

        /// <summary>Debug / manual preview helper to open a specific cutscene clip card immediately.</summary>
        public static void PreviewCard(string clipId, string title, string subtitle, string badge = "MILESTONE PREVIEW")
        {
            var ui = Ensure();
            ui.OpenCard(new MilestoneCutsceneRequest
            {
                Flag = MilestoneCutsceneFlag.None,
                ClipId = clipId ?? "",
                Badge = badge,
                AccentTag = "PREVIEW",
                Title = title ?? "MILESTONE",
                Subtitle = subtitle ?? "",
                AccentColor = Cyan,
                Repeatable = true
            });
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ReleaseClockIfPaused();
            CleanupFallbackCamera();
            if (viewportRt != null) { viewportRt.Release(); Destroy(viewportRt); viewportRt = null; }
            if (proceduralFallbackTex != null) { Destroy(proceduralFallbackTex); proceduralFallbackTex = null; }
            if (canvas != null) { Destroy(canvas.gameObject); canvas = null; }
        }

        static bool IsAutomatedOrHeadless()
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                return true;
#if UNITY_EDITOR
            if (BlindUiBot.Instance != null)
                return true;
#endif
            return false;
        }

        void Update()
        {
            bool live = MainGameController.IsActive && MainGameController.Instance.Colony != null && !MainMenuUI.IsOpen;
            if (!live)
            {
                if (activeReq != null) CloseCurrentCard(resumeClock: true);
                activeSince = -1f;
                seenColony = null;
                return;
            }

            var col = MainGameController.Instance.Colony;
            if (col != seenColony)
            {
                seenColony = col;
                activeSince = Time.unscaledTime;
            }
            if (activeSince < 0f) activeSince = Time.unscaledTime;

            bool loadPending = MainGameSaveSlots.PendingLoad != null
                || MainGameSaveSlots.SceneReloadPending
                || MainGameSaveSlots.ApplyingSnapshot;
            if (loadPending)
            {
                activeSince = Time.unscaledTime;
                return;
            }

            // Headless / BlindUiBot safety: never block automated playtests with modal cutscene cards.
            if (IsAutomatedOrHeadless())
            {
                if (activeReq != null) CloseCurrentCard(resumeClock: true);
                while (col.TryDequeueMilestoneCutscene(out var skipped))
                    Debug.Log($"[MilestoneCutscene] Auto-dismissed (automated/headless): {skipped.ClipId} — {skipped.Title}");
                return;
            }

            // Fresh game start: queue the Landing touchdown card once after boot settles.
            if (!col.HasSeenCutscene(MilestoneCutsceneFlag.Landing)
                && col.Week <= 1
                && col.CurrentEra == MarsEra.FrontierLanding
                && !col.TerraformChapterActive
                && Time.unscaledTime - activeSince >= LandingDelaySeconds)
            {
                col.QueueLandingCutscene();
            }

            // Open next queued cutscene if nothing else is blocking the player.
            var hud = MainGameHUD.Instance;
            bool briefingOpen = hud != null && hud.BriefingBlocksClicks;
            if (activeReq == null && !briefingOpen && !PauseMenuUI.IsOpen && col.HasPendingMilestoneCutscene)
            {
                if (col.TryDequeueMilestoneCutscene(out var next))
                    OpenCard(next);
            }

            if (activeReq == null) return;

            // Keyboard dismiss: Space, Enter, or Esc (after brief 0.25s guard so accidental held keys don't instantly skip).
            if (Time.unscaledTime - cardOpenTime > 0.25f)
            {
                var kb = Keyboard.current;
                if (kb != null && (kb.spaceKey.wasPressedThisFrame
                    || kb.escapeKey.wasPressedThisFrame
                    || kb.enterKey.wasPressedThisFrame
                    || kb.numpadEnterKey.wasPressedThisFrame))
                {
                    Dismiss();
                    return;
                }
            }

            // Video prepare timeout -> fall back cleanly to live animated backdrop.
            if (usingVideo && videoPrepareDeadline > 0f && Time.unscaledTime > videoPrepareDeadline && (vp == null || !vp.isPlaying))
            {
                ActivateLiveFallback(activeReq);
            }

            if (usingVideo)
                ApplyVideoVolume();
            else if (usingArtwork)
                TickArtworkMotion();
            else
                TickLiveFallback(col);

            TickHudMotion(col);
        }

        // ── Card Lifecycle ───────────────────────────────────────────────

        void OpenCard(MilestoneCutsceneRequest req)
        {
            if (req == null) return;
            EnsureUiBuilt();

            activeReq = req;
            cardOpenTime = Time.unscaledTime;

            // Pause colony clock while the milestone card is displayed.
            var clock = MainGameTimeLapse.Instance;
            if (clock != null && !clock.RunEnded && !clock.IsPaused && !pausedClockForCard)
            {
                clock.PauseForOverlay();
                pausedClockForCard = true;
            }

            // Populate card chrome & copy.
            Color accent = req.AccentColor.a > 0.01f ? req.AccentColor : Cyan;
            if (cardBorder != null) cardBorder.effectColor = new Color(accent.r, accent.g, accent.b, 0.85f);
            if (accentRule != null) accentRule.color = accent;
            if (badgeLabel != null) badgeLabel.text = MainGameUiText.SanitizeForTmp(req.Badge);
            if (accentTagLabel != null)
            {
                accentTagLabel.text = MainGameUiText.SanitizeForTmp(req.AccentTag);
                accentTagLabel.color = accent;
            }
            if (titleLabel != null) titleLabel.text = MainGameUiText.SanitizeForTmp(req.Title);
            if (subtitleLabel != null) subtitleLabel.text = MainGameUiText.SanitizeForTmp(req.Subtitle);

            scrimGo.SetActive(true);
            StartMediaOrFallback(req);
        }

        public void Dismiss()
        {
            if (activeReq == null) return;
            var col = MainGameController.IsActive ? MainGameController.Instance.Colony : null;
            bool hasMore = col != null && col.HasPendingMilestoneCutscene;
            CloseCurrentCard(resumeClock: !hasMore);

            if (hasMore && col.TryDequeueMilestoneCutscene(out var next))
                OpenCard(next);
        }

        void CloseCurrentCard(bool resumeClock)
        {
            activeReq = null;
            usingVideo = false;
            usingArtwork = false;
            activeArtworkTex = null;
            videoPrepareDeadline = -1f;
            if (viewportImage != null) viewportImage.uvRect = new Rect(0f, 0f, 1f, 1f);
            if (vp != null)
            {
                vp.Stop();
                vp.url = "";
            }
            if (fallbackCam != null) fallbackCam.enabled = false;
            if (scrimGo != null) scrimGo.SetActive(false);
            if (resumeClock) ReleaseClockIfPaused();
        }

        void ReleaseClockIfPaused()
        {
            if (!pausedClockForCard) return;
            pausedClockForCard = false;
            var clock = MainGameTimeLapse.Instance;
            if (clock != null && !clock.RunEnded && !PauseMenuUI.IsOpen)
                clock.ResumeAfterOverlay();
        }

        // ── VideoPlayer + Live Animated Fallback ─────────────────────────

        void StartMediaOrFallback(MilestoneCutsceneRequest req)
        {
            usingArtwork = false;
            activeArtworkTex = null;
            if (viewportImage != null) viewportImage.uvRect = new Rect(0f, 0f, 1f, 1f);

            string url = ResolveClipUrl(req.ClipId);
            if (!string.IsNullOrEmpty(url))
            {
                usingVideo = true;
                videoPrepareDeadline = Time.unscaledTime + VideoPrepareTimeout;
                if (fallbackCam != null) fallbackCam.enabled = false;
                if (viewportImage != null) viewportImage.texture = viewportRt;
                if (feedStatusLabel != null) feedStatusLabel.text = "FMV PLAYBACK";

                vp.Stop();
                vp.source = VideoSource.Url;
                vp.url = url;
                // HGW-413 Pass 3: play milestone/touchdown cutscenes once (hold cleanly on final frame) with weighty pacing.
                vp.isLooping = false;
                vp.playbackSpeed = 0.78f;
                ApplyVideoVolume();
                vp.Prepare();
                return;
            }

            if (!string.IsNullOrEmpty(req.ArtworkResourcePath))
            {
                var tex = Resources.Load<Texture2D>(req.ArtworkResourcePath);
                if (tex != null)
                {
                    usingVideo = false;
                    usingArtwork = true;
                    activeArtworkTex = tex;
                    videoPrepareDeadline = -1f;
                    if (vp != null) vp.Stop();
                    if (fallbackCam != null) fallbackCam.enabled = false;
                    if (viewportImage != null)
                    {
                        viewportImage.texture = tex;
                        viewportImage.uvRect = new Rect(0.03f, 0.03f, 0.94f, 0.94f);
                    }
                    if (feedStatusLabel != null) feedStatusLabel.text = "CHRONICLE FEED";
                    return;
                }
            }

            ActivateLiveFallback(req);
        }

        void TickArtworkMotion()
        {
            if (viewportImage == null || activeArtworkTex == null) return;
            float elapsed = Mathf.Max(0f, Time.unscaledTime - cardOpenTime);
            float cycle = 0.5f - 0.5f * Mathf.Cos(elapsed * 0.22f);
            float scale = Mathf.Lerp(0.95f, 0.87f, cycle);
            float maxOff = 1f - scale;
            float ox = maxOff * (0.5f + 0.35f * Mathf.Sin(elapsed * 0.16f));
            float oy = maxOff * (0.5f + 0.25f * Mathf.Cos(elapsed * 0.13f));
            viewportImage.uvRect = new Rect(ox, oy, scale, scale);
        }

        static string ResolveClipUrl(string clipId)
        {
            if (string.IsNullOrWhiteSpace(clipId)) return null;
            string dir = Path.Combine(Application.streamingAssetsPath, "Cutscenes");

#if UNITY_WEBGL && !UNITY_EDITOR
            // WebGL cannot probe File.Exists; use live animated fallback unless clips are bundled.
            return null;
#else
            // Linux Unity Editor / desktop players decode VP8 .webm reliably; Windows/macOS also support .mp4.
            string[] candidates =
            {
                Path.Combine(dir, clipId + ".webm"),
                Path.Combine(dir, clipId + ".mp4")
            };
            foreach (string path in candidates)
            {
                if (File.Exists(path))
                    return "file://" + path;
            }
            return null;
#endif
        }

        void OnVideoPrepared(VideoPlayer player)
        {
            if (!usingVideo || activeReq == null) return;
            videoPrepareDeadline = -1f;
            ApplyVideoVolume();
            player.Play();
        }

        void OnVideoError(VideoPlayer player, string message)
        {
            if (activeReq == null) return;
            Debug.LogWarning($"[MainGameMilestoneCutsceneUI] Video fallback for '{activeReq.ClipId}': {message}");
            ActivateLiveFallback(activeReq);
        }

        void ApplyVideoVolume()
        {
            if (vp == null) return;
            var audio = AudioManager.Instance;
            float vol = (audio != null ? audio.SfxVolume : 0.85f) * MainGameFmvCommsUI.FmvVolume;
            if (audioSrc != null && !Mathf.Approximately(audioSrc.volume, vol)) audioSrc.volume = vol;
            if (vp.audioOutputMode == VideoAudioOutputMode.Direct && vp.controlledAudioTrackCount > 0)
                vp.SetDirectAudioVolume(0, vol);
        }

        void ActivateLiveFallback(MilestoneCutsceneRequest req)
        {
            usingVideo = false;
            videoPrepareDeadline = -1f;
            if (vp != null) vp.Stop();

            var mainCam = Camera.main;
            if (mainCam != null && viewportRt != null)
            {
                EnsureFallbackCamera(mainCam);
                Vector3 fwd = mainCam.transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                fwd.Normalize();
                fallbackPivot = mainCam.transform.position + fwd * 22f;
                fallbackPivot.y = Mathf.Max(0f, mainCam.transform.position.y - 14f);
                fallbackOrbitRadius = 26f;
                fallbackOrbitHeight = 15f;
                fallbackOrbitAngle = Mathf.Atan2(mainCam.transform.position.z - fallbackPivot.z, mainCam.transform.position.x - fallbackPivot.x);
                fallbackCam.enabled = true;
                if (viewportImage != null) viewportImage.texture = viewportRt;
                if (feedStatusLabel != null) feedStatusLabel.text = "LIVE ORBITAL FEED";
            }
            else
            {
                EnsureProceduralFallbackTexture();
                if (viewportImage != null) viewportImage.texture = proceduralFallbackTex;
                if (feedStatusLabel != null) feedStatusLabel.text = "CHRONICLE TELEMETRY";
            }
        }

        void EnsureFallbackCamera(Camera mainCam)
        {
            if (fallbackCam != null) return;
            var camGo = new GameObject("MilestoneCutsceneCamera");
            DontDestroyOnLoad(camGo);
            fallbackCam = camGo.AddComponent<Camera>();
            fallbackCam.CopyFrom(mainCam);
            fallbackCam.targetTexture = viewportRt;
            fallbackCam.depth = -10f;
            fallbackCam.fieldOfView = 42f;
            fallbackCam.enabled = false;
        }

        void CleanupFallbackCamera()
        {
            if (fallbackCam != null)
            {
                Destroy(fallbackCam.gameObject);
                fallbackCam = null;
            }
        }

        void TickLiveFallback(MainGameColony col)
        {
            if (fallbackCam == null || !fallbackCam.enabled) return;
            // Gentle slow orbital pan around the Martian site — smooth real in-game motion, never whipped.
            fallbackOrbitAngle += Time.unscaledDeltaTime * 0.085f;
            float bob = Mathf.Sin(Time.unscaledTime * 0.35f) * 1.1f;
            Vector3 pos = fallbackPivot + new Vector3(
                Mathf.Cos(fallbackOrbitAngle) * fallbackOrbitRadius,
                fallbackOrbitHeight + bob,
                Mathf.Sin(fallbackOrbitAngle) * fallbackOrbitRadius);
            fallbackCam.transform.position = pos;
            fallbackCam.transform.LookAt(fallbackPivot + Vector3.up * 1.5f);
        }

        void TickHudMotion(MainGameColony col)
        {
            if (scanlineRt != null)
            {
                float t = Mathf.Repeat(Time.unscaledTime * 0.22f, 1f);
                scanlineRt.anchorMin = new Vector2(0f, 1f - t);
                scanlineRt.anchorMax = new Vector2(1f, 1f - t);
                scanlineRt.anchoredPosition = Vector2.zero;
            }
            if (reticleImg != null)
            {
                var c = reticleImg.color;
                c.a = 0.28f + 0.22f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 2.2f));
                reticleImg.color = c;
            }
            if (telemetryLabel != null && col != null)
            {
                telemetryLabel.text = MainGameUiText.SanitizeForTmp(
                    $"TEMP {col.PlanetTemperature:0.0}°C   ·   AIR {col.PlanetAtmosphere:0.000} ATM   ·   O2 {col.PlanetOxygen:0.0}{(MainGameRealisticPlanetData.Enabled ? " KPA" : "%")}   ·   POP {MainGameEraData.FormatPopulation(col.PlanetaryPopulation)}");
            }
        }

        void EnsureProceduralFallbackTexture()
        {
            if (proceduralFallbackTex != null) return;
            const int w = 512, h = 256;
            proceduralFallbackTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[w * h];
            Color skyTop = new(0.03f, 0.06f, 0.13f, 1f);
            Color skyHorizon = new(0.28f, 0.14f, 0.10f, 1f);
            Color ridgeFar = new(0.18f, 0.09f, 0.07f, 1f);
            Color ridgeNear = new(0.08f, 0.05f, 0.06f, 1f);

            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)(h - 1);
                for (int x = 0; x < w; x++)
                {
                    float nx = x / (float)(w - 1);
                    float farH = 0.34f + 0.06f * Mathf.Sin(nx * 6.5f) + 0.03f * Mathf.Sin(nx * 19f + 1.2f);
                    float nearH = 0.22f + 0.05f * Mathf.Sin(nx * 4.2f + 2.1f) + 0.02f * Mathf.Cos(nx * 15f);
                    Color c;
                    if (ny < nearH) c = Color.Lerp(ridgeNear, ridgeFar, ny / Mathf.Max(0.01f, nearH));
                    else if (ny < farH) c = Color.Lerp(ridgeFar, skyHorizon, (ny - nearH) / Mathf.Max(0.01f, farH - nearH));
                    else c = Color.Lerp(skyHorizon, skyTop, Mathf.Pow((ny - farH) / Mathf.Max(0.01f, 1f - farH), 0.7f));
                    pixels[y * w + x] = c;
                }
            }
            proceduralFallbackTex.SetPixels(pixels);
            proceduralFallbackTex.Apply();
        }

        // ── UI Construction ──────────────────────────────────────────────

        void EnsureUiBuilt()
        {
            if (scrimGo != null) return;

            // Dedicated overlay canvas above HUD, below system dialogs.
            var canvasGo = new GameObject("MilestoneCutsceneCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(canvasGo);
            canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5500; // HGW-413: strictly above Colony HUD, hand cards, DecisionWindow, ObjectiveBox, ResearchPicker
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Full-screen scrim
            scrimGo = new GameObject("Scrim", typeof(RectTransform), typeof(Image));
            scrimGo.transform.SetParent(canvasGo.transform, false);
            var scrimRt = scrimGo.GetComponent<RectTransform>();
            scrimRt.anchorMin = Vector2.zero;
            scrimRt.anchorMax = Vector2.one;
            scrimRt.offsetMin = scrimRt.offsetMax = Vector2.zero;
            scrimGo.GetComponent<Image>().color = ScrimColor;

            // Centered situation card
            var cardGo = new GameObject("SituationCard", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            cardGo.transform.SetParent(scrimGo.transform, false);
            var cardRt = cardGo.GetComponent<RectTransform>();
            cardRt.anchorMin = cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(CardWidth, 640f);
            cardGo.GetComponent<Image>().color = CardNavy;
            cardBorder = cardGo.AddComponent<Outline>();
            cardBorder.effectColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.85f);
            cardBorder.effectDistance = new Vector2(2f, -2f);
            var cardLayout = cardGo.GetComponent<VerticalLayoutGroup>();
            cardLayout.padding = new RectOffset(0, 0, 0, 0);
            cardLayout.spacing = 0f;
            cardLayout.childControlWidth = true;
            cardLayout.childControlHeight = true;
            cardLayout.childForceExpandWidth = true;
            cardLayout.childForceExpandHeight = false;
            cardGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Header bar (Era / Year badge + AccentTag)
            var headerGo = new GameObject("Header", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            headerGo.transform.SetParent(cardGo.transform, false);
            headerGo.GetComponent<Image>().color = HeaderNavy;
            headerGo.GetComponent<LayoutElement>().preferredHeight = 44f;
            var hLayout = headerGo.GetComponent<HorizontalLayoutGroup>();
            hLayout.padding = new RectOffset(22, 22, 8, 8);
            hLayout.childAlignment = TextAnchor.MiddleLeft;
            hLayout.childControlWidth = true;
            hLayout.childControlHeight = true;
            hLayout.childForceExpandWidth = true;

            badgeLabel = CreateTmp(headerGo.transform, "Badge", 15f, FontStyles.Bold, new Color(0.84f, 0.92f, 1f, 1f), TextAlignmentOptions.MidlineLeft);
            accentTagLabel = CreateTmp(headerGo.transform, "AccentTag", 14f, FontStyles.Bold, Cyan, TextAlignmentOptions.MidlineRight);

            // Crisp 2px accent rule
            var ruleGo = new GameObject("AccentRule", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            ruleGo.transform.SetParent(cardGo.transform, false);
            accentRule = ruleGo.GetComponent<Image>();
            accentRule.color = Cyan;
            ruleGo.GetComponent<LayoutElement>().preferredHeight = 2f;

            // Viewport container (16:9 FMV / Live Camera feed + telemetry overlay)
            var vpBox = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(RectMask2D));
            vpBox.transform.SetParent(cardGo.transform, false);
            vpBox.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.08f, 1f);
            vpBox.GetComponent<LayoutElement>().preferredHeight = ViewportHeight;

            var rawGo = new GameObject("Feed", typeof(RectTransform), typeof(RawImage));
            rawGo.transform.SetParent(vpBox.transform, false);
            viewportImage = rawGo.GetComponent<RawImage>();
            viewportImage.color = Color.white;
            StretchFull(rawGo.GetComponent<RectTransform>());

            // Subtle sweeping scanline
            var scanGo = new GameObject("Scanline", typeof(RectTransform), typeof(Image));
            scanGo.transform.SetParent(vpBox.transform, false);
            scanGo.GetComponent<Image>().color = new Color(0.55f, 0.90f, 1f, 0.14f);
            scanGo.GetComponent<Image>().raycastTarget = false;
            scanlineRt = scanGo.GetComponent<RectTransform>();
            scanlineRt.anchorMin = new Vector2(0f, 0.5f);
            scanlineRt.anchorMax = new Vector2(1f, 0.5f);
            scanlineRt.sizeDelta = new Vector2(0f, 2f);

            // Subtle corner reticle accent
            var retGo = new GameObject("Reticle", typeof(RectTransform), typeof(Image));
            retGo.transform.SetParent(vpBox.transform, false);
            reticleImg = retGo.GetComponent<Image>();
            reticleImg.color = new Color(0.45f, 0.85f, 1f, 0.35f);
            reticleImg.raycastTarget = false;
            var retRt = retGo.GetComponent<RectTransform>();
            retRt.anchorMin = retRt.anchorMax = new Vector2(0f, 1f);
            retRt.pivot = new Vector2(0f, 1f);
            retRt.anchoredPosition = new Vector2(16f, -14f);
            retRt.sizeDelta = new Vector2(10f, 10f);

            // Top-left feed status pill
            feedStatusLabel = CreateTmp(vpBox.transform, "FeedStatus", 12f, FontStyles.Bold, new Color(0.75f, 0.93f, 1f, 0.90f), TextAlignmentOptions.MidlineLeft);
            var fsRt = feedStatusLabel.rectTransform;
            fsRt.anchorMin = fsRt.anchorMax = new Vector2(0f, 1f);
            fsRt.pivot = new Vector2(0f, 1f);
            fsRt.anchoredPosition = new Vector2(32f, -10f);
            fsRt.sizeDelta = new Vector2(260f, 20f);

            // Bottom telemetry strip inside viewport
            var teleBar = new GameObject("TelemetryBar", typeof(RectTransform), typeof(Image));
            teleBar.transform.SetParent(vpBox.transform, false);
            teleBar.GetComponent<Image>().color = new Color(0.03f, 0.06f, 0.12f, 0.72f);
            teleBar.GetComponent<Image>().raycastTarget = false;
            var tbRt = teleBar.GetComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(0f, 0f);
            tbRt.anchorMax = new Vector2(1f, 0f);
            tbRt.pivot = new Vector2(0.5f, 0f);
            tbRt.sizeDelta = new Vector2(0f, 28f);

            telemetryLabel = CreateTmp(teleBar.transform, "TelemetryText", 13f, FontStyles.Normal, new Color(0.80f, 0.92f, 1f, 0.95f), TextAlignmentOptions.Center);
            StretchFull(telemetryLabel.rectTransform);

            // Footer: Title, 2-line Chronicle subtitle, Continue button
            var footerGo = new GameObject("Footer", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            footerGo.transform.SetParent(cardGo.transform, false);
            footerGo.GetComponent<Image>().color = FooterNavy;
            var fLayout = footerGo.GetComponent<VerticalLayoutGroup>();
            fLayout.padding = new RectOffset(26, 26, 18, 20);
            fLayout.spacing = 10f;
            fLayout.childControlWidth = true;
            fLayout.childControlHeight = true;
            fLayout.childForceExpandWidth = true;
            fLayout.childForceExpandHeight = false;

            titleLabel = CreateTmp(footerGo.transform, "Title", 28f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            titleLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;

            subtitleLabel = CreateTmp(footerGo.transform, "Subtitle", 17f, FontStyles.Normal, new Color(0.84f, 0.90f, 0.97f, 0.96f), TextAlignmentOptions.TopLeft);
            subtitleLabel.textWrappingMode = TextWrappingModes.Normal;
            subtitleLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;

            // Action bar
            var actionRow = new GameObject("ActionRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            actionRow.transform.SetParent(footerGo.transform, false);
            actionRow.GetComponent<LayoutElement>().preferredHeight = 44f;
            var aLayout = actionRow.GetComponent<HorizontalLayoutGroup>();
            aLayout.childAlignment = TextAnchor.MiddleRight;
            aLayout.childControlWidth = true;
            aLayout.childControlHeight = true;
            aLayout.childForceExpandWidth = false;

            var hint = CreateTmp(actionRow.transform, "KeyHint", 13f, FontStyles.Normal, new Color(0.62f, 0.74f, 0.88f, 0.90f), TextAlignmentOptions.MidlineLeft);
            hint.text = "PRESS SPACE, ENTER, OR ESC TO CONTINUE";
            var hintLe = hint.gameObject.AddComponent<LayoutElement>();
            hintLe.flexibleWidth = 1f;

            var btnGo = new GameObject("ContinueButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            btnGo.transform.SetParent(actionRow.transform, false);
            btnGo.GetComponent<Image>().color = ButtonNavy;
            var btnBorder = btnGo.AddComponent<Outline>();
            btnBorder.effectColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.85f);
            btnBorder.effectDistance = new Vector2(1.5f, -1.5f);
            var btnLe = btnGo.GetComponent<LayoutElement>();
            btnLe.preferredWidth = 220f;
            btnLe.preferredHeight = 42f;
            var btn = btnGo.GetComponent<Button>();
            btn.onClick.AddListener(Dismiss);

            var btnText = CreateTmp(btnGo.transform, "Label", 16f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            btnText.text = "CONTINUE";
            StretchFull(btnText.rectTransform);

            // RenderTexture + VideoPlayer + AudioSource
            viewportRt = new RenderTexture(960, 540, 16, RenderTextureFormat.ARGB32);
            viewportRt.Create();

            audioSrc = gameObject.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 0f;

            vp = gameObject.AddComponent<VideoPlayer>();
            vp.playOnAwake = false;
            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = viewportRt;
            vp.aspectRatio = VideoAspectRatio.FitOutside;
            vp.audioOutputMode = VideoAudioOutputMode.AudioSource;
            vp.EnableAudioTrack(0, true);
            vp.SetTargetAudioSource(0, audioSrc);
            vp.prepareCompleted += OnVideoPrepared;
            vp.errorReceived += OnVideoError;

            scrimGo.SetActive(false);
        }

        static TextMeshProUGUI CreateTmp(Transform parent, string name, float size, FontStyles style, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
