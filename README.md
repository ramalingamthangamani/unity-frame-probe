# Frame Probe

Lightweight performance probe and editor cost-auditing tools for **Unity 6 / URP 17**:

- **Runtime (`FrameProbe`)**: self-installing development/editor profiler logging average/worst frame ms, 1% low FPS, CPU/GPU times, draw calls, and memory to `[Perf]` (`logcat` + `perf.log`). Implement `IFrameProbeLabel` and register with `FrameProbeLabels.Register(...)` to tag windows by scene/step.
- **Editor (`SceneCostReport`, `EmbeddedModelTextures`)**: read-only scene triangle/memory census and `.glb`/`.gltf` embedded texture extractor so textures compress properly on mobile/Quest builds.

## Install

Package Manager ▸ **Add package from git URL** (or **Add package from disk…** pointing at `package.json`), or add to `Packages/manifest.json`:

```json
"com.ram.frame-probe": "https://github.com/ramalingamthangamani/Frame-Probe.git#v1.0.0"
```
