using System;
using System.IO;
using Unity.Profiling;
using UnityEngine;

namespace GameDevTV.RTS.Utilities
{
    /// <summary>
    /// Ultra-lightweight (<1 MB) runtime frame breakdown logger using Unity ProfilerRecorder.
    /// Writes rolling 2-second averages and >=50ms spikes to /tmp/hgw_frame_profile.log without stack-trace spam.
    /// </summary>
    public sealed class FrameProfilerLite : MonoBehaviour
    {
        private const string LogPath = "/tmp/hgw_frame_profile.log";

        private ProfilerRecorder _mainThread;
        private ProfilerRecorder _behaviourUpdate;
        private ProfilerRecorder _behaviourLateUpdate;
        private ProfilerRecorder _guiRepaint;
        private ProfilerRecorder _canvasWillRender;
        private ProfilerRecorder _canvasBuildBatch;
        private ProfilerRecorder _gcCollect;
        private ProfilerRecorder _gcAllocBytes;
        private ProfilerRecorder _gcAllocCount;
        private ProfilerRecorder _gcAllocTime;
        private ProfilerRecorder _cameraRender;
        private ProfilerRecorder _finishRender;
        private ProfilerRecorder _waitForPresent;
        private ProfilerRecorder _physics;
        private ProfilerRecorder _shaderCreate;
        private ProfilerRecorder _setPassCalls;
        private ProfilerRecorder _triangles;

        private float _accumTime;
        private int _frames;
        private int _spikes50;
        private int _spikes80;
        private float _maxFrameMs;
        private double _sumMainMs;
        private double _sumUpdateMs;
        private double _sumLateMs;
        private double _sumGuiMs;
        private double _sumCanvasMs;
        private double _sumGcCollectMs;
        private double _sumFinishRenderMs;
        private double _sumWaitPresentMs;
        private long _sumGcBytes;
        private long _sumGcCount;
        private float _lastSpikeLogTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindFirstObjectByType<FrameProfilerLite>() != null) return;
            var go = new GameObject("[FrameProfilerLite]");
            DontDestroyOnLoad(go);
            go.AddComponent<FrameProfilerLite>();
        }

        private void OnEnable()
        {
            _mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
            _behaviourUpdate = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "BehaviourUpdate", 15);
            _behaviourLateUpdate = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "BehaviourLateUpdate", 15);
            _guiRepaint = ProfilerRecorder.StartNew(ProfilerCategory.Gui, "GUI.Repaint", 15);
            _canvasWillRender = ProfilerRecorder.StartNew(ProfilerCategory.Gui, "Canvas.SendWillRenderCanvases", 15);
            _canvasBuildBatch = ProfilerRecorder.StartNew(ProfilerCategory.Gui, "Canvas.BuildBatch", 15);
            _gcCollect = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Collect", 15);
            _gcAllocBytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 15);
            _gcAllocCount = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count", 15);
            _gcAllocTime = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 15);
            _cameraRender = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Camera.Render", 15);
            _finishRender = ProfilerRecorder.StartNew(ProfilerCategory.Render, "PostLateUpdate.FinishFrameRendering", 15);
            _waitForPresent = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Gfx.WaitForPresentOnGfxThread", 15);
            _physics = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics.Processing", 15);
            _shaderCreate = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shader.CreateGPUProgram", 15);
            _setPassCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 15);
            _triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 15);

            try
            {
                File.WriteAllText(LogPath,
                    $"=== FrameProfilerLite started {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===\n" +
                    $"# Units: gcBytes={_gcAllocBytes.Valid}:{_gcAllocBytes.UnitType} gcCount={_gcAllocCount.Valid}:{_gcAllocCount.UnitType} gcTime={_gcAllocTime.Valid}:{_gcAllocTime.UnitType} gcCollect={_gcCollect.Valid}:{_gcCollect.UnitType} gui={_guiRepaint.Valid} canvas={_canvasWillRender.Valid}/{_canvasBuildBatch.Valid} finish={_finishRender.Valid}\n");
            }
            catch { }
        }

        private void OnDisable()
        {
            _mainThread.Dispose();
            _behaviourUpdate.Dispose();
            _behaviourLateUpdate.Dispose();
            _guiRepaint.Dispose();
            _canvasWillRender.Dispose();
            _canvasBuildBatch.Dispose();
            _gcCollect.Dispose();
            _gcAllocBytes.Dispose();
            _gcAllocCount.Dispose();
            _gcAllocTime.Dispose();
            _cameraRender.Dispose();
            _finishRender.Dispose();
            _waitForPresent.Dispose();
            _physics.Dispose();
            _shaderCreate.Dispose();
            _setPassCalls.Dispose();
            _triangles.Dispose();
        }

        private static double LastMs(ProfilerRecorder r) => r.Valid ? r.LastValue * 1e-6 : -1.0;
        private static long LastVal(ProfilerRecorder r) => r.Valid ? r.LastValue : -1;

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float dtMs = dt * 1000f;
            _accumTime += dt;
            _frames++;
            if (dtMs > _maxFrameMs) _maxFrameMs = dtMs;
            if (dtMs >= 50f) _spikes50++;
            if (dtMs >= 80f) _spikes80++;

            double mainMs = LastMs(_mainThread);
            double updMs = LastMs(_behaviourUpdate);
            double lateMs = LastMs(_behaviourLateUpdate);
            double guiMs = LastMs(_guiRepaint);
            double canvasMs = Math.Max(0, LastMs(_canvasWillRender)) + Math.Max(0, LastMs(_canvasBuildBatch));
            double gcCollectMs = LastMs(_gcCollect);
            double finishMs = LastMs(_finishRender);
            double waitMs = LastMs(_waitForPresent);
            double shaderMs = LastMs(_shaderCreate);
            long gcBytes = LastVal(_gcAllocBytes);
            long gcCount = LastVal(_gcAllocCount);

            if (mainMs >= 0) _sumMainMs += mainMs;
            if (updMs >= 0) _sumUpdateMs += updMs;
            if (lateMs >= 0) _sumLateMs += lateMs;
            if (guiMs >= 0) _sumGuiMs += guiMs;
            _sumCanvasMs += canvasMs;
            if (gcCollectMs >= 0) _sumGcCollectMs += gcCollectMs;
            if (finishMs >= 0) _sumFinishRenderMs += finishMs;
            if (waitMs >= 0) _sumWaitPresentMs += waitMs;
            if (gcBytes > 0) _sumGcBytes += gcBytes;
            if (gcCount > 0) _sumGcCount += gcCount;

            if (dtMs >= 50f && Time.realtimeSinceStartup - _lastSpikeLogTime >= 0.1f)
            {
                _lastSpikeLogTime = Time.realtimeSinceStartup;
                AppendLine($"[SPIKE {DateTime.Now:HH:mm:ss.fff}] dt={dtMs:F1}ms main={mainMs:F1}ms upd={updMs:F1}ms late={lateMs:F1}ms gui={guiMs:F1}ms canvas={canvasMs:F1}ms gcCol={gcCollectMs:F1}ms finish={finishMs:F1}ms wait={waitMs:F1}ms shader={shaderMs:F1}ms gcKB={gcBytes / 1024.0:F1} gcN={gcCount} tris={LastVal(_triangles)}");
            }

            if (_accumTime >= 2f && _frames > 0)
            {
                double inv = 1.0 / _frames;
                float fps = _frames / _accumTime;
                AppendLine($"[AVG   {DateTime.Now:HH:mm:ss}] fps={fps:F1} maxDt={_maxFrameMs:F1}ms s50={_spikes50} s80={_spikes80} | main={_sumMainMs * inv:F1}ms upd={_sumUpdateMs * inv:F1}ms late={_sumLateMs * inv:F1}ms gui={_sumGuiMs * inv:F1}ms canvas={_sumCanvasMs * inv:F1}ms gcCol={_sumGcCollectMs * inv:F1}ms finish={_sumFinishRenderMs * inv:F1}ms | gcKB/f={(_sumGcBytes * inv) / 1024.0:F1} gcN/f={_sumGcCount * inv:F0} gcMB/s={(_sumGcBytes / _accumTime) / (1024.0 * 1024.0):F2} setPass={LastVal(_setPassCalls)} tris={LastVal(_triangles)}");

                _accumTime = 0f;
                _frames = 0;
                _spikes50 = 0;
                _spikes80 = 0;
                _maxFrameMs = 0f;
                _sumMainMs = _sumUpdateMs = _sumLateMs = _sumGuiMs = _sumCanvasMs = _sumGcCollectMs = _sumFinishRenderMs = _sumWaitPresentMs = 0;
                _sumGcBytes = 0;
                _sumGcCount = 0;
            }
        }

        private static void AppendLine(string line)
        {
            try { File.AppendAllText(LogPath, line + "\n"); }
            catch { }
        }
    }
}
