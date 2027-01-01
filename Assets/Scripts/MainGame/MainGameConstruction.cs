using System.Collections.Generic;
using System.Diagnostics;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Utilities;
using UnityEngine;
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// MainGame card builds finish over their build weeks on the colony clock.
    /// Every building stays on the pad under scaffolding until the weeks are done.
    /// Part C: the job is crew-hours (no haul penalty). Nothing rises out of the ground.
    /// </summary>
    public class MainGameConstruction : MonoBehaviour
    {
        static readonly List<MainGameConstruction> Active = new();

        // HGW-407 pass 2: the name label over each construction site, so the HUD can keep labels from overlapping.
        Transform siteNameplate;
        bool siteNameplateSearched;
        public static void CollectSiteNameplates(List<Transform> into)
        {
            into.Clear();
            foreach (var job in Active)
            {
                if (job == null) continue;
                if (!job.siteNameplateSearched)
                {
                    job.siteNameplateSearched = true;
                    foreach (var cv in job.GetComponentsInChildren<Canvas>(true))
                        if (cv.name == "Label Canvas") { job.siteNameplate = cv.transform; break; }
                }
                if (job.siteNameplate != null && job.siteNameplate.gameObject.activeInHierarchy) into.Add(job.siteNameplate);
            }
        }

        BaseBuilding building;
        int weeks = 1;
        int baseWeeks = 1;
        bool haulSet;
        int tile = -1;
        bool hasSite;
        int localWeeks;
        bool firstSlice = true;
        float startFraction;
        float shown;
        bool finished;
        bool aquiferJob;
        bool aquiferProximityAtPlacement;
        bool aquiferProximityAtCompletion;
        bool hideMeshesUntilComplete;
        MainGameBuildRiseVisual rise; // material pile for the haul loop (visual only; no rising building)
        MainGameSite cachedSite;
        bool siteCached;
        struct SavedRenderer
        {
            public Renderer Renderer;
            public Material[] Original;
            public Vector3 LocalPosition;
        }

        readonly List<SavedRenderer> parts = new();
        readonly List<Material[]> faded = new();

        public static void NotifyWeekAdvanced()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var job = Active[i];
                if (job == null) continue;
                job.firstSlice = false;
                job.InvalidateSiteCache();
                if (!job.hasSite)
                    job.localWeeks++;
            }
        }

        /// <summary>Colony sim marked the pad finished (End Week) — reveal the building if timelapse had not.</summary>
        public static void CompleteVisualAtTile(int tile)
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var job = Active[i];
                if (job == null || job.finished || job.tile != tile) continue;
                job.Finish();
            }
        }

        /// <summary>Fix pads the sim already finished while meshes stayed hidden (loads / End Week).</summary>
        public static void ReconcileActiveJobs()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var job = Active[i];
                if (job == null || job.finished) continue;
                job.InvalidateSiteCache();
                if (job.ColonyMarkedPadComplete())
                    job.Finish();
            }
        }

        /// <summary>Save (PK item 16).</summary>
        public bool IsFinished => finished;
        public int SavedLocalWeeks => localWeeks;

        /// <summary>Mine cards and other pads without a colony <see cref="MainGameSite"/> still run week-based jobs here.</summary>
        /// <summary>HGW-407 pass 4: unfinished jobs, whose BaseBuilding is still disabled and so missing from ActiveBuildings.</summary>
        public static List<BaseBuilding> UnfinishedBuildings()
        {
            var list = new List<BaseBuilding>();
            foreach (var job in Active)
                if (job != null && !job.finished && job.building != null) list.Add(job.building);
            return list;
        }

        public static bool AnyUnfinishedJobs()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var job = Active[i];
                if (job != null && !job.finished)
                    return true;
            }
            return false;
        }

        /// <summary>Load (PK item 16): call after <see cref="Begin"/>. Finished buildings complete right away.</summary>
        public void RestoreFromSave(bool done, int savedLocalWeeks)
        {
            localWeeks = Mathf.Max(0, savedLocalWeeks);
            firstSlice = false;
            if (done) Finish();
        }

        public void Begin(Owner owner, int buildWeeks)
        {
            building = GetComponent<BaseBuilding>();
            ColonyGroundMesh.Apply(gameObject);
            baseWeeks = Mathf.Max(1, buildWeeks);
            weeks = baseWeeks;
            CacheParts();
            if (building != null)
            {
                building.Owner = owner;
                building.InitializeAsGhost(null, owner);
            }

            var ctrl = MainGameController.Instance;
            if (ctrl != null && ctrl.TryGetTileIndex(transform.position, out int index))
            {
                tile = index;
                hasSite = FindSite() != null;
            }

            startFraction = MainGameTimeLapse.Instance != null
                ? MainGameTimeLapse.Instance.WeekProgress01
                : 0f;

            aquiferJob = building != null && building.BuildingSO != null
                && building.BuildingSO.Name.IndexOf("Aquifer", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (aquiferJob)
            {
                WaterIceAquiferMeshBuilder.Apply(gameObject);
                RunAquiferIceProximityAtPlacement();
            }
            else if (building != null && WindTurbineMeshBuilder.IsWindBuilding(building.BuildingSO))
                WindTurbineMeshBuilder.Apply(gameObject);
            if (building != null && building.ResolvedBuildingSO != null)
            {
                string bName = building.ResolvedBuildingSO.Name ?? "";
                if (bName.IndexOf("Waste Recycler", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyWasteRecycler(gameObject); // PK item 67
                else if (bName.IndexOf("Moderate Heater", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyModerateHeater(gameObject); // M85
                else if (bName.IndexOf("Water Pump", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyWaterPump(gameObject); // M86
                else if (bName.IndexOf("Outdoor Farm", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyOutdoorFarm(gameObject); // HGW-340
                else if (bName.IndexOf("Hydroponics", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyHydroponics(gameObject); // HGW-423
                else if (bName.IndexOf("QRF Station", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyQrfStation(gameObject); // HGW-425
                else if (bName.IndexOf("Foundry", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyFoundry(gameObject); // HGW-431
            }
            ApplyHaul();
            ConstructionScaffold.Ensure(transform);

            hideMeshesUntilComplete = MainGameController.IsActive;
            if (hideMeshesUntilComplete)
            {
                SetBuildingRenderersVisible(false);
                rise = MainGameBuildRiseVisual.Ensure(transform, tile, PartRenderers());
            }
            else
                Apply(0f);

            if (!Active.Contains(this))
                Active.Add(this);
            MainGameBuildingRegistry.Invalidate();
        }

        void OnDestroy()
        {
            Active.Remove(this);
            if (!finished)
                ClearBuildSite();
        }

        const float MinProgressTickInterval = 0.12f;
        static float nextProgressTickUnscaled;
        static int ticksPending;

        /// <summary>Queue at most one construction progress pass per frame.</summary>
        public static void RequestTimeLapseTick() => ticksPending = 1;

        /// <summary>Single tick from <see cref="MainGameTimeLapse"/> — not one Update per building.</summary>
        public static void TickAllFromTimeLapse()
        {
            if (ticksPending <= 0) return;

            var sw = Stopwatch.StartNew();
            int safetyCounter = 0;
            int iterations = 0;
            while (ticksPending > 0 && safetyCounter < 50)
            {
                if (Time.unscaledTime < nextProgressTickUnscaled)
                    break;

                ticksPending--;
                safetyCounter++;
                iterations++;
                nextProgressTickUnscaled = Time.unscaledTime + MinProgressTickInterval;

                for (int i = Active.Count - 1; i >= 0; i--)
                {
                    var job = Active[i];
                    if (job == null) continue;
                    job.TickProgress();
                }
            }

            sw.Stop();
            if (sw.Elapsed.TotalMilliseconds > 2.0)
            {
                // A warning, not an error: a building finishing (instantiate) is a harmless one-frame spike (GB-46).
                Debug.LogWarning(
                    $"[MainGameConstruction] TickAllFromTimeLapse exceeded 2ms: " +
                    $"{sw.Elapsed.TotalMilliseconds:F2}ms iterations={iterations} " +
                    $"ticksPending={ticksPending} activeJobs={Active.Count}");
            }
        }

        void TickProgress()
        {
            if (finished) return;
            if (hasSite && ColonyMarkedPadComplete())
            {
                Finish();
                return;
            }
            float target = Target01();
            if (hideMeshesUntilComplete)
            {
                if (rise != null) rise.SetTarget(target); // pile shrinks with progress
                if (Ready(target))
                    Finish();
                return;
            }

            float step = Time.unscaledDeltaTime * 1.4f;
            if (Time.timeScale > 0.01f)
                step = Mathf.Max(step, Time.deltaTime / (weeks * MainGameTimeLapse.SecondsPerWeekNormal));
            shown = Mathf.MoveTowards(shown, target, step);
            Apply(shown);
            if (Ready(target))
                Finish();
        }

        float Target01()
        {
            float intra = Intra();
            if (hasSite)
            {
                var site = GetSite();
                if (site == null) return 1f;
                // No full crew on the pad yet: the scaffolding holds where it is.
                var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
                if (colony != null && colony.RealtimeClock)
                    return Mathf.Clamp01(site.WorkHours / MainGameColony.SiteWorkHoursTotal(site));
                if (colony != null && !colony.SiteCrewOnSiteNow(site))
                    return Mathf.Clamp01(site.WeeksDone / (float)Mathf.Max(1, site.WeeksTotal));
                return Mathf.Clamp01((site.WeeksDone + intra) / Mathf.Max(1, site.WeeksTotal));
            }
            return Mathf.Clamp01((localWeeks + intra) / weeks);
        }

        float Intra()
        {
            float frac = MainGameTimeLapse.Instance != null
                ? MainGameTimeLapse.Instance.WeekProgress01
                : 0f;
            if (!firstSlice) return frac;
            float span = Mathf.Max(0.02f, 1f - startFraction);
            return Mathf.Clamp01((frac - startFraction) / span);
        }

        bool Ready(float target)
        {
            if (target < 0.995f) return false;
            if (hasSite)
                return GetSite() != null || ColonyMarkedPadComplete();
            return localWeeks >= weeks;
        }

        bool ColonyMarkedPadComplete()
        {
            if (tile < 0) return false;
            var colony = MainGameController.Instance?.Colony;
            if (colony == null) return false;
            if (FindSite() != null) return false;
            return colony.Board.At(tile).Building != MainGameBuildingId.None;
        }

        void InvalidateSiteCache() => siteCached = false;

        MainGameSite GetSite()
        {
            if (siteCached) return cachedSite;
            cachedSite = FindSite();
            siteCached = true;
            return cachedSite;
        }

        MainGameSite FindSite()
        {
            var colony = MainGameController.Instance?.Colony;
            if (colony == null || tile < 0) return null;
            foreach (var site in colony.Board.Sites)
            {
                if (site.Tile == tile) return site;
            }
            return null;
        }

        void RunAquiferIceProximityAtPlacement()
        {
            if (!aquiferJob || aquiferProximityAtPlacement || tile < 0) return;
            aquiferProximityAtPlacement = true;
            TouchAquiferIceRangeCheck();
        }

        void RunAquiferIceProximityAtCompletion()
        {
            if (!aquiferJob || aquiferProximityAtCompletion || tile < 0) return;
            aquiferProximityAtCompletion = true;
            TouchAquiferIceRangeCheck();
        }

        /// <summary>One board pass for ice range — only from placement / completion hooks.</summary>
        void TouchAquiferIceRangeCheck()
        {
            var colony = MainGameController.Instance?.Colony;
            if (colony == null) return;
            _ = colony.AquiferReachesIce(tile);
        }

        void CacheParts()
        {
            parts.Clear();
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;
                string n = renderer.gameObject.name.ToLowerInvariant();
                if (n.Contains("label") || n.Contains("canvas") || n.Contains("vision") || n.Contains("selection"))
                {
                    renderer.gameObject.SetActive(false);
                    continue;
                }
                parts.Add(new SavedRenderer
                {
                    Renderer = renderer,
                    Original = renderer.sharedMaterials,
                    LocalPosition = renderer.transform.localPosition
                });
            }
        }

        void Apply(float progress)
        {
            EnsureFadedMaterials();
            float alpha = Mathf.Lerp(0.32f, 1f, progress);
            for (int p = 0; p < parts.Count; p++)
            {
                var part = parts[p];
                if (part.Renderer == null) continue;
                part.Renderer.transform.localPosition = part.LocalPosition;
                var mats = faded[p];
                for (int i = 0; i < mats.Length; i++)
                    SetAlpha(mats[i], alpha);
                part.Renderer.shadowCastingMode = progress > 0.85f
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        void EnsureFadedMaterials()
        {
            if (faded.Count == parts.Count) return;
            faded.Clear();
            foreach (var part in parts)
            {
                var mats = new Material[part.Original.Length];
                for (int i = 0; i < part.Original.Length; i++)
                    mats[i] = Fade(part.Original[i], 0.32f);
                if (part.Renderer != null)
                    part.Renderer.materials = mats;
                faded.Add(mats);
            }
        }

        static void SetAlpha(Material mat, float alpha)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor"))
            {
                Color c = mat.GetColor("_BaseColor");
                c.a = alpha;
                mat.SetColor("_BaseColor", c);
            }
            if (mat.HasProperty("_Color"))
            {
                Color c = mat.GetColor("_Color");
                c.a = alpha;
                mat.SetColor("_Color", c);
            }
            if (alpha >= 0.98f)
            {
                if (mat.HasProperty("_SurfaceType")) mat.SetFloat("_SurfaceType", 0f);
                mat.SetInt("_ZWrite", 1);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = -1;
            }
        }

        static Material Fade(Material source, float alpha)
        {
            Shader shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            var mat = source != null ? new Material(source) : (shader != null ? new Material(shader) : null);
            if (mat == null) return source;
            Color color = Color.white;
            if (mat.HasProperty("_BaseColor")) color = mat.GetColor("_BaseColor");
            else if (mat.HasProperty("_Color")) color = mat.color;
            color.a = alpha;
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", color);
            else if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (alpha < 0.98f)
            {
                if (mat.HasProperty("_SurfaceType")) mat.SetFloat("_SurfaceType", 1f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = 3000;
            }
            return mat;
        }

        void ApplyHaul()
        {
            var colony = MainGameController.Instance?.Colony;
            if (colony == null || tile < 0) return;
            // Part C (2026-12-11): no haul penalty — builders walk out in real time; site length is crew-hours.
            int want = colony.ApplyFasterBuild(Mathf.Max(1, baseWeeks));
            if (hasSite) return;
            if (!haulSet)
            {
                weeks = want;
                haulSet = true;
            }
            else if (want < weeks)
            {
                weeks = want;
            }
        }

        /// <summary>
        /// Stay on the pad the player chose. NavMesh grounding slides XZ by several meters.
        /// </summary>
        static void SeatWherePlaced(BaseBuilding building)
        {
            if (building == null) return;
            ReservedSiteBuildUtility.GroundBuilding(building);
        }

        void ClearBuildSite()
        {
            ConstructionScaffold.Clear(transform);
            MainGameBuildRiseVisual.Clear(transform);
            rise = null;
        }

        List<Renderer> PartRenderers()
        {
            var list = new List<Renderer>(parts.Count);
            foreach (var part in parts)
                if (part.Renderer != null) list.Add(part.Renderer);
            return list;
        }

        void SetBuildingRenderersVisible(bool on)
        {
            for (int p = 0; p < parts.Count; p++)
            {
                var part = parts[p];
                if (part.Renderer == null) continue;
                part.Renderer.enabled = on;
                if (on)
                {
                    part.Renderer.transform.localPosition = part.LocalPosition;
                    part.Renderer.sharedMaterials = part.Original;
                }
            }
        }

        void Finish()
        {
            if (finished) return;
            Profiler.BeginSample("Construction Finish");
            try
            {
                finished = true;
                Active.Remove(this);
                ApplyHaul();
                if (aquiferJob)
                    RunAquiferIceProximityAtCompletion();
                ClearBuildSite();

                Profiler.BeginSample("Show Renderers and Colliders");
                try
                {
                    SetBuildingRenderersVisible(true);
                    foreach (var part in parts)
                    {
                        if (part.Renderer == null) continue;
                        part.Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    }

                    foreach (var col in GetComponentsInChildren<Collider>(true))
                    {
                        if (col != null) col.enabled = true;
                    }
                }
                finally
                {
                    Profiler.EndSample();
                }

                if (building != null)
                {
                    building.enabled = true;
                    // Keep the drill. Completion used to drop a blue sphere on top of it.
                    Profiler.BeginSample("Mesh Swap");
                    try
                    {
                        if (aquiferJob)
                            WaterIceAquiferMeshBuilder.Apply(building.gameObject);
                        else if (WindTurbineMeshBuilder.IsWindBuilding(building.BuildingSO))
                            WindTurbineMeshBuilder.Apply(building.gameObject);
                        if (building.ResolvedBuildingSO != null)
                        {
                            string bName = building.ResolvedBuildingSO.Name ?? "";
                            if (bName.IndexOf("Waste Recycler", System.StringComparison.OrdinalIgnoreCase) >= 0)
                                GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyWasteRecycler(building.gameObject); // PK item 67
                            else if (bName.IndexOf("Moderate Heater", System.StringComparison.OrdinalIgnoreCase) >= 0)
                                GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyModerateHeater(building.gameObject); // M85
                            else if (bName.IndexOf("Water Pump", System.StringComparison.OrdinalIgnoreCase) >= 0)
                                GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyWaterPump(building.gameObject); // M86
                            else if (bName.IndexOf("Outdoor Farm", System.StringComparison.OrdinalIgnoreCase) >= 0)
                                GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyOutdoorFarm(building.gameObject); // HGW-340
                            else if (bName.IndexOf("Hydroponics", System.StringComparison.OrdinalIgnoreCase) >= 0)
                                GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyHydroponics(building.gameObject); // HGW-423
                            else if (bName.IndexOf("QRF Station", System.StringComparison.OrdinalIgnoreCase) >= 0)
                                GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyQrfStation(building.gameObject); // HGW-425
                            else if (bName.IndexOf("Foundry", System.StringComparison.OrdinalIgnoreCase) >= 0)
                                GameDevTV.RTS.Units.ColonyBuildingMeshLibrary.ApplyFoundry(building.gameObject); // HGW-431
                        }
                    }
                    finally
                    {
                        Profiler.EndSample();
                    }

                    if (MainGamePowerCableVisuals.IsPowerCableBuilding(building))
                        MainGamePowerCableVisuals.HideLegacyMesh(building.gameObject);

                    Profiler.BeginSample("Complete Construction");
                    try
                    {
                        building.CompleteConstruction();
                    }
                    finally
                    {
                        Profiler.EndSample();
                    }

                    Profiler.BeginSample("Seat and Ground Building");
                    try
                    {
                        SeatWherePlaced(building);
                    }
                    finally
                    {
                        Profiler.EndSample();
                    }

                    // Ensure PowerNode + pressurized tubes after final pad seat
                    // (CompleteConstruction may have skipped AutoConnect if no node yet).
                    Profiler.BeginSample("Power Link");
                    try
                    {
                        building.NotifyMainGamePowerLink();
                    }
                    finally
                    {
                        Profiler.EndSample();
                    }

                    if (building.BuildingSO != null)
                    {
                        Profiler.BeginSample("Mine Attach");
                        try
                        {
                            MainGameMineExtractor.TryAttachToBuilding(building, building.BuildingSO);
                        }
                        finally
                        {
                            Profiler.EndSample();
                        }
                    }
                }

                Profiler.BeginSample("Invalidate Building Registry");
                try
                {
                    MainGameBuildingRegistry.Invalidate();
                }
                finally
                {
                    Profiler.EndSample();
                }

                if (building != null)
                {
                    Profiler.BeginSample("Remove Reveal Ghost");
                    try
                    {
                        MainGameRevealGhosts.OnPadBuilt(building.transform.position);
                    }
                    finally
                    {
                        Profiler.EndSample();
                    }
                }

                var colony = MainGameController.Instance?.Colony;
                if (colony != null && MainGameController.IsActive)
                {
                    if (tile >= 0)
                    {
                        Profiler.BeginSample("Complete Colony Site");
                        try
                        {
                            colony.TryCompleteSiteFromConstruction(tile);
                        }
                        finally
                        {
                            Profiler.EndSample();
                        }
                    }

                    Profiler.BeginSample("Story Check");
                    try
                    {
                        MainGameController.Instance.StoryCheckAndAnnounce();
                    }
                    finally
                    {
                        Profiler.EndSample();
                    }

                    Profiler.BeginSample("Rebuild Hand");
                    try
                    {
                        MainGameController.Instance.RefreshHandUnlocks();
                    }
                    finally
                    {
                        Profiler.EndSample();
                    }

                    Profiler.BeginSample("HUD Refresh");
                    try
                    {
                        GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(colony);
                    }
                    finally
                    {
                        Profiler.EndSample();
                    }

                    if (building != null && building.BuildingSO != null
                        && !MainGamePowerCableVisuals.IsPowerCableBuilding(building))
                        MainGameRadioChatter.OnBuildingOnline(building.BuildingSO.Name);
                }

                Destroy(this);
            }
            finally
            {
                Profiler.EndSample();
            }
        }
    }
}
