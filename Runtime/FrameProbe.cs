#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace VRKneeSurgery.DevTools.Perf
{
    /// <summary>
    /// Writes down what a frame costs, in the headset, in a build: one line every few seconds
    /// and one whenever the application moves on to something else (a new step, a new scene).
    ///
    /// <b>WHY THIS EXISTS.</b> The Quest build lagged and the project had nothing that measured
    /// a frame. The editor is no guide: it renders with a different pipeline asset and a
    /// desktop GPU. The device's own numbers, filed under the step they were taken in, are the
    /// only thing that separates "the GPU is full in every step" from "the CPU cost grows as
    /// the operation goes on" — and those two want opposite fixes.
    ///
    /// <b>⚠ IT SELF-INSTALLS</b> before the first scene and persists, so nothing is authored
    /// into a scene and it measures the menu, the load and the theatre alike.
    ///
    /// <b>⚠ EDITOR AND DEVELOPMENT BUILDS ONLY.</b> This file is compiled out of a release
    /// build. Make a DEVELOPMENT build to read it on a Quest.
    ///
    /// <b>⚠ A WINDOW ENDS WHEN THE LABEL CHANGES</b>, so no line mixes two steps. A window cut
    /// short that way can hold very few frames; the line says how many.
    ///
    /// Read it with <c>adb logcat -s Unity</c> (filter on <c>[Perf]</c>), or pull
    /// <c>perf.log</c> from the application's persistent data folder afterwards. The file is
    /// started afresh on every launch.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class FrameProbe : MonoBehaviour
    {
        private const string ObjectName = "[DEV] Frame Probe";
        private const string FileName = "perf.log";
        private const float WindowSeconds = 5f;

        private readonly List<float> _frameMs = new List<float>(1024);
        private readonly FrameTiming[] _timing = new FrameTiming[1];

        private ProfilerRecorder _drawCalls, _setPass, _triangles, _skinned, _gcAlloc, _usedMemory, _gfxMemory;
        private ProfilerRecorder _gcUsed, _gcReserved, _audio, _textureMemory, _textureCount, _meshMemory, _meshCount,
                                 _materialCount, _objectCount;

        private double _cpuMainSum, _cpuRenderSum, _gpuSum;
        private int _timingFrames, _gpuFrames;
        private double _drawSum, _setPassSum, _triangleSum, _skinnedSum, _gcSum;
        private int _counterFrames;

        private float _windowStarted;
        private string _label, _scene;
        private Scene _sceneHandle;
        private bool _settingsLogged;
        private float _settingsDeadline;
        private string _filePath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void CreateHost()
        {
            if (FindFirstObjectByType<FrameProbe>() != null) return;

            var go = new GameObject(ObjectName);
            DontDestroyOnLoad(go);
            go.AddComponent<FrameProbe>();
        }

        private void OnEnable()
        {
            _drawCalls = Record(FrameProbeCounters.DrawCalls);
            _setPass = Record(FrameProbeCounters.SetPassCalls);
            _triangles = Record(FrameProbeCounters.Triangles);
            _skinned = Record(FrameProbeCounters.SkinnedMeshes);
            _gcAlloc = Record(FrameProbeCounters.GcAllocated);
            _usedMemory = Record(FrameProbeCounters.UsedMemory);
            _gfxMemory = Record(FrameProbeCounters.GfxMemory);
            _gcUsed = Record(FrameProbeCounters.GcUsed);
            _gcReserved = Record(FrameProbeCounters.GcReserved);
            _audio = Record(FrameProbeCounters.AudioMemory);
            _textureMemory = Record(FrameProbeCounters.TextureMemory);
            _textureCount = Record(FrameProbeCounters.TextureCount);
            _meshMemory = Record(FrameProbeCounters.MeshMemory);
            _meshCount = Record(FrameProbeCounters.MeshCount);
            _materialCount = Record(FrameProbeCounters.MaterialCount);
            _objectCount = Record(FrameProbeCounters.ObjectCount);

            _filePath = Path.Combine(Application.persistentDataPath, FileName);
            try { File.WriteAllText(_filePath, string.Empty); }
            catch (Exception e)
            {
                Debug.LogWarning($"[Perf] cannot write {_filePath} ({e.Message}); the log is the only record.");
                _filePath = null;
            }

            _windowStarted = Time.realtimeSinceStartup;
            _settingsDeadline = _windowStarted + 20f;
            _label = FrameProbeLabels.Current;
            _sceneHandle = SceneManager.GetActiveScene();
            _scene = _sceneHandle.name;

            Write($"[Perf] probe up | file {(_filePath ?? "none")} | window {WindowSeconds:0} s | " +
                  $"counters: draws {Has(_drawCalls)}, setpass {Has(_setPass)}, tris {Has(_triangles)}, " +
                  $"skinned {Has(_skinned)}, gc {Has(_gcAlloc)}, mem {Has(_usedMemory)}, gfx {Has(_gfxMemory)}");
        }

        private void OnDisable()
        {
            _drawCalls.Dispose(); _setPass.Dispose(); _triangles.Dispose(); _skinned.Dispose();
            _gcAlloc.Dispose(); _usedMemory.Dispose(); _gfxMemory.Dispose();
            _gcUsed.Dispose(); _gcReserved.Dispose(); _audio.Dispose(); _textureMemory.Dispose();
            _textureCount.Dispose(); _meshMemory.Dispose(); _meshCount.Dispose(); _materialCount.Dispose();
            _objectCount.Dispose();
        }

        private static ProfilerRecorder Record(FrameProbeCounters.Counter counter) =>
            ProfilerRecorder.StartNew(counter.Category, counter.Name);

        private static string Has(ProfilerRecorder recorder) => recorder.Valid ? "yes" : "NO";

        private void Update()
        {
            // ── This frame ──
            _frameMs.Add(Time.unscaledDeltaTime * 1000f);

            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timing) > 0)
            {
                _cpuMainSum += _timing[0].cpuMainThreadFrameTime;
                _cpuRenderSum += _timing[0].cpuRenderThreadFrameTime;
                _timingFrames++;

                // Not every driver reports a GPU time; a frame without one must not pull the mean down.
                if (_timing[0].gpuFrameTime > 0.0)
                {
                    _gpuSum += _timing[0].gpuFrameTime;
                    _gpuFrames++;
                }
            }

            _drawSum += Last(_drawCalls);
            _setPassSum += Last(_setPass);
            _triangleSum += Last(_triangles);
            _skinnedSum += Last(_skinned);
            _gcSum += Last(_gcAlloc);
            _counterFrames++;

            if (!_settingsLogged) TryLogSettings();

            // ── Close the window on time, or the moment the subject changes ──
            string label = FrameProbeLabels.Current;
            // The handle is compared, not the name: reading a scene's name allocates, and a
            // probe that allocates every frame can never report a clean GC figure.
            Scene scene = SceneManager.GetActiveScene();
            bool moved = !string.Equals(label, _label, StringComparison.Ordinal) ||
                         scene != _sceneHandle;

            if (!moved && Time.realtimeSinceStartup - _windowStarted < WindowSeconds) return;

            Flush();
            _label = label;
            _sceneHandle = scene;
            _scene = scene.name;
        }

        private static long Last(ProfilerRecorder recorder) => recorder.Valid ? recorder.LastValue : 0L;

        /// <summary>A level (not a per-frame amount) as it stands now; null when the build does not publish it.</summary>
        private static long? Now(ProfilerRecorder recorder) => recorder.Valid ? recorder.LastValue : (long?)null;

        private void Flush()
        {
            int frames = _frameMs.Count;
            if (frames > 0)
            {
                double total = 0.0, worst = 0.0;
                foreach (float ms in _frameMs)
                {
                    total += ms;
                    if (ms > worst) worst = ms;
                }

                var sample = new FrameProbeFormat.Sample
                {
                    Scene = _scene,
                    Label = _label,
                    Frames = frames,
                    AverageFrameMs = total / frames,
                    WorstFrameMs = worst,
                    OnePercentLowFps = FrameProbeFormat.OnePercentLowFps(_frameMs),
                    CpuMainMs = _timingFrames > 0 ? _cpuMainSum / _timingFrames : (double?)null,
                    CpuRenderMs = _timingFrames > 0 ? _cpuRenderSum / _timingFrames : (double?)null,
                    GpuMs = _gpuFrames > 0 ? _gpuSum / _gpuFrames : (double?)null,
                    DrawCalls = Mean(_drawCalls, _drawSum),
                    SetPassCalls = Mean(_setPass, _setPassSum),
                    Triangles = Mean(_triangles, _triangleSum),
                    SkinnedMeshes = Mean(_skinned, _skinnedSum),
                    GcAllocBytes = Mean(_gcAlloc, _gcSum),
                    UsedMemoryBytes = _usedMemory.Valid ? _usedMemory.LastValue : (long?)null,
                    GfxMemoryBytes = Now(_gfxMemory),
                    GcUsedBytes = Now(_gcUsed),
                    GcReservedBytes = Now(_gcReserved),
                    AudioBytes = Now(_audio),
                    TextureBytes = Now(_textureMemory),
                    MeshBytes = Now(_meshMemory),
                    TextureCount = Now(_textureCount),
                    MeshCount = Now(_meshCount),
                    MaterialCount = Now(_materialCount),
                    ObjectCount = Now(_objectCount)
                };

                Write(FrameProbeFormat.Line(sample));
            }

            _frameMs.Clear();
            _cpuMainSum = _cpuRenderSum = _gpuSum = 0.0;
            _timingFrames = _gpuFrames = 0;
            _drawSum = _setPassSum = _triangleSum = _skinnedSum = _gcSum = 0.0;
            _counterFrames = 0;
            _windowStarted = Time.realtimeSinceStartup;
        }

        private long? Mean(ProfilerRecorder recorder, double sum) =>
            recorder.Valid && _counterFrames > 0 ? (long)Math.Round(sum / _counterFrames) : (long?)null;

        /// <summary>
        /// The settings this run was measured under, once. It waits for Meta's plugin, because
        /// the plugin is what rewrites the render scale when dynamic resolution is on, and a
        /// line written before that would record the authored value rather than the live one.
        /// </summary>
        private void TryLogSettings()
        {
            bool ovrUp = OVRManager.OVRManagerinitialized && OVRManager.instance != null;
            if (!ovrUp && Time.realtimeSinceStartup < _settingsDeadline) return;

            _settingsLogged = true;

            UniversalRenderPipelineAsset urp = UniversalRenderPipeline.asset;
            string pipeline = urp != null
                ? $"{urp.name} scale {urp.renderScale:0.00} msaa {urp.msaaSampleCount} hdr {urp.supportsHDR}"
                : "no URP asset";

            string meta = ovrUp
                ? $"dynamic resolution {(OVRManager.instance.enableDynamicResolution ? "ON" : "off")}, " +
                  $"foveation {OVRManager.foveatedRenderingLevel}"
                : "Meta plugin not initialised (no headset)";

            Write($"[Perf] settings | {Application.platform} | quality {QualitySettings.names[QualitySettings.GetQualityLevel()]} | " +
                  $"{pipeline} | {meta} | eye {UnityEngine.XR.XRSettings.eyeTextureWidth}x{UnityEngine.XR.XRSettings.eyeTextureHeight} " +
                  $"viewport {UnityEngine.XR.XRSettings.renderViewportScale:0.00} | target {Application.targetFrameRate} | " +
                  $"{SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}");
        }

        private void Write(string line)
        {
            Debug.Log(line);

            if (_filePath == null) return;
            try { File.AppendAllText(_filePath, line + "\n"); }
            catch (Exception) { _filePath = null; }
        }
    }
}
#endif
