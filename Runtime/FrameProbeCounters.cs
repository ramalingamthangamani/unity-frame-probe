using Unity.Profiling;

namespace VRKneeSurgery.DevTools.Perf
{
    /// <summary>
    /// The profiler counters the frame probe reads, by the names Unity publishes them under.
    ///
    /// <b>⚠ A COUNTER IS FOUND BY ITS NAME, AND A WRONG NAME IS NOT AN ERROR.</b> The recorder
    /// for a name Unity does not know is simply invalid and reads nothing. Kept here, apart
    /// from the probe, so a test can start every one of them in the editor and fail on a
    /// misspelling before anybody spends a headset build finding it.
    /// </summary>
    public static class FrameProbeCounters
    {
        public readonly struct Counter
        {
            public readonly ProfilerCategory Category;
            public readonly string Name;

            public Counter(ProfilerCategory category, string name)
            {
                Category = category;
                Name = name;
            }
        }

        public static readonly Counter DrawCalls = new Counter(ProfilerCategory.Render, "Draw Calls Count");
        public static readonly Counter SetPassCalls = new Counter(ProfilerCategory.Render, "SetPass Calls Count");
        public static readonly Counter Triangles = new Counter(ProfilerCategory.Render, "Triangles Count");
        public static readonly Counter SkinnedMeshes = new Counter(ProfilerCategory.Render, "Visible Skinned Meshes Count");
        public static readonly Counter GcAllocated = new Counter(ProfilerCategory.Memory, "GC Allocated In Frame");
        public static readonly Counter UsedMemory = new Counter(ProfilerCategory.Memory, "System Used Memory");
        public static readonly Counter GfxMemory = new Counter(ProfilerCategory.Memory, "Gfx Used Memory");

        // ── What the memory is MADE OF. "mem" and "gfx" say how much; these say whose. ──
        // Added 2026-12-01 after a run whose memory climbed 600 MB with nothing to attribute it to.
        public static readonly Counter GcUsed = new Counter(ProfilerCategory.Memory, "GC Used Memory");
        public static readonly Counter GcReserved = new Counter(ProfilerCategory.Memory, "GC Reserved Memory");
        public static readonly Counter AudioMemory = new Counter(ProfilerCategory.Memory, "Audio Used Memory");
        public static readonly Counter TextureMemory = new Counter(ProfilerCategory.Memory, "Texture Memory");
        public static readonly Counter TextureCount = new Counter(ProfilerCategory.Memory, "Texture Count");
        public static readonly Counter MeshMemory = new Counter(ProfilerCategory.Memory, "Mesh Memory");
        public static readonly Counter MeshCount = new Counter(ProfilerCategory.Memory, "Mesh Count");
        public static readonly Counter MaterialCount = new Counter(ProfilerCategory.Memory, "Material Count");
        public static readonly Counter ObjectCount = new Counter(ProfilerCategory.Memory, "Object Count");

        public static readonly Counter[] All =
        {
            DrawCalls, SetPassCalls, Triangles, SkinnedMeshes, GcAllocated, UsedMemory, GfxMemory,
            GcUsed, GcReserved, AudioMemory, TextureMemory, TextureCount, MeshMemory, MeshCount,
            MaterialCount, ObjectCount
        };
    }
}
