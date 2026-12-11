# Frame Probe

[![Unity 6](https://img.shields.io/badge/Unity-6000.0-000000?logo=unity&logoColor=white)](https://unity.com/releases/editor/archive)
[![UPM](https://img.shields.io/badge/UPM-com.ram.frame--probe-2563eb)](package.json)
[![License: MIT](https://img.shields.io/badge/License-MIT-22c55e.svg)](LICENSE.md)
[![GitHub release](https://img.shields.io/github/v/release/ramalingamthangamani/unity-frame-probe?label=release)](https://github.com/ramalingamthangamani/unity-frame-probe/releases)

> **Frame Probe** — a lightweight VR/URP frame profiler and scene cost auditor for Unity 6.

Lightweight performance probe and editor cost-auditing tools for **Unity 6 / URP 17**:

- **Runtime (`FrameProbe`)**: self-installing development/editor profiler logging average/worst frame ms, 1% low FPS, CPU/GPU times, draw calls, and memory to `[Perf]` (`logcat` + `perf.log`). Implement `IFrameProbeLabel` and register with `FrameProbeLabels.Register(...)` to tag windows by scene/step.
- **Editor (`SceneCostReport`, `EmbeddedModelTextures`)**: read-only scene triangle/memory census and `.glb`/`.gltf` embedded texture extractor so textures compress properly on mobile/Quest builds.

## Install

Package Manager ▸ **Add package from git URL** (or **Add package from disk…** pointing at `package.json`), or add to `Packages/manifest.json`:

```json
"com.ram.frame-probe": "https://github.com/ramalingamthangamani/unity-frame-probe.git#v1.0.0"
```

---

## Requirements

- Unity **6000.0** (Unity 6) or newer
- Universal Render Pipeline (URP) 17
- Runtime probing is development-build / editor only by design

## Documentation

- [Documentation~/index.md](Documentation~/index.md) - full package guide
- [CHANGELOG.md](CHANGELOG.md) - release history
- [LICENSE.md](LICENSE.md) - MIT license

## Contributing

Issues and pull requests are welcome. For larger changes, please open an issue first so the approach can be discussed.

## License

MIT License — Copyright (c) 2026 VR Knee Surgery. See [LICENSE.md](LICENSE.md).
