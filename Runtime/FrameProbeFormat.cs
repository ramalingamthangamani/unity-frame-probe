using System;
using System.Collections.Generic;
using System.Globalization;

namespace VRKneeSurgery.DevTools.Perf
{
    /// <summary>
    /// How a frame-probe sample is turned into one line of text. Pure, so the rules are provable
    /// without a headset.
    ///
    /// <b>⚠ A FIGURE THAT WAS NOT MEASURED IS PRINTED AS "n/a", NEVER AS 0.</b> A counter the
    /// platform does not provide, and a GPU time the driver does not report, both arrive as
    /// zero. A zero in the log reads as "this costs nothing" and sends the reader to the wrong
    /// suspect; "n/a" reads as what it is.
    /// </summary>
    public static class FrameProbeFormat
    {
        public const string NotMeasured = "n/a";

        /// <summary>One window of frames, already reduced to the figures that are logged.</summary>
        public struct Sample
        {
            public string Scene, Label;
            public int Frames;
            public double AverageFrameMs, WorstFrameMs, OnePercentLowFps;
            public double? CpuMainMs, CpuRenderMs, GpuMs;
            public long? DrawCalls, SetPassCalls, Triangles, SkinnedMeshes, GcAllocBytes;
            public long? UsedMemoryBytes, GfxMemoryBytes;
            public long? GcUsedBytes, GcReservedBytes, AudioBytes, TextureBytes, MeshBytes;
            public long? TextureCount, MeshCount, MaterialCount, ObjectCount;
        }

        public static string Line(in Sample s)
        {
            double fps = s.AverageFrameMs > 1e-6 ? 1000.0 / s.AverageFrameMs : 0.0;

            return string.Join(" | ", new[]
            {
                "[Perf] " + (string.IsNullOrEmpty(s.Scene) ? "-" : s.Scene),
                string.IsNullOrEmpty(s.Label) ? "-" : s.Label,
                "frames " + s.Frames.ToString(CultureInfo.InvariantCulture),
                "fps " + Number(fps, "0.0") + " (1% low " + Number(s.OnePercentLowFps, "0.0") + ")",
                "frame " + Number(s.AverageFrameMs, "0.00") + " ms (worst " + Number(s.WorstFrameMs, "0.0") + ")",
                "cpu main " + Ms(s.CpuMainMs),
                "cpu render " + Ms(s.CpuRenderMs),
                "gpu " + Ms(s.GpuMs),
                "draws " + Count(s.DrawCalls),
                "setpass " + Count(s.SetPassCalls),
                "tris " + Count(s.Triangles),
                "skinned " + Count(s.SkinnedMeshes),
                "gc/frame " + Bytes(s.GcAllocBytes),
                "mem " + Megabytes(s.UsedMemoryBytes),
                "gfx " + Megabytes(s.GfxMemoryBytes),
                "managed " + Megabytes(s.GcUsedBytes) + " of " + Megabytes(s.GcReservedBytes),
                "audio " + Megabytes(s.AudioBytes),
                "textures " + Count(s.TextureCount) + " (" + Megabytes(s.TextureBytes) + ")",
                "meshes " + Count(s.MeshCount) + " (" + Megabytes(s.MeshBytes) + ")",
                "materials " + Count(s.MaterialCount),
                "objects " + Count(s.ObjectCount)
            });
        }

        public static string Ms(double? value) =>
            value.HasValue && value.Value > 0.0 ? Number(value.Value, "0.00") + " ms" : NotMeasured;

        public static string Count(long? value) =>
            value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : NotMeasured;

        public static string Bytes(long? value) =>
            value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) + " B" : NotMeasured;

        public static string Megabytes(long? value) =>
            value.HasValue ? Number(value.Value / (1024.0 * 1024.0), "0") + " MB" : NotMeasured;

        /// <summary>
        /// The frame rate of the slowest 1 % of frames: the figure that says whether a run that
        /// averages well still hitches. With fewer than 100 frames it is the single worst frame.
        /// The list is sorted in place.
        /// </summary>
        public static double OnePercentLowFps(List<float> frameMs)
        {
            if (frameMs == null || frameMs.Count == 0) return 0.0;

            frameMs.Sort();

            int slowest = Math.Max(1, frameMs.Count / 100);
            double sum = 0.0;
            for (int i = frameMs.Count - slowest; i < frameMs.Count; i++) sum += frameMs[i];

            double mean = sum / slowest;
            return mean > 1e-6 ? 1000.0 / mean : 0.0;
        }

        private static string Number(double value, string format) =>
            value.ToString(format, CultureInfo.InvariantCulture);
    }
}
