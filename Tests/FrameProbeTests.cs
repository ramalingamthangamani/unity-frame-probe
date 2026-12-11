using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VRKneeSurgery.DevTools.Perf;

namespace VRKneeSurgery.DevTools.Perf.EditorTools.Tests
{
    /// <summary>
    /// The frame probe's reporting rules, provable without a headset: a figure that was not
    /// measured is never printed as a number, the line stays one line, and the 1 % low is the
    /// slow tail and not the average.
    /// </summary>
    public class FrameProbeTests
    {
        private sealed class FixedLabel : IFrameProbeLabel
        {
            public string CurrentLabel { get; set; }
        }

        [Test]
        public void An_unmeasured_figure_is_never_printed_as_a_number()
        {
            Assert.AreEqual(FrameProbeFormat.NotMeasured, FrameProbeFormat.Ms(null));
            Assert.AreEqual(FrameProbeFormat.NotMeasured, FrameProbeFormat.Ms(0.0), "a zero GPU time is a driver that did not report");
            Assert.AreEqual(FrameProbeFormat.NotMeasured, FrameProbeFormat.Count(null));
            Assert.AreEqual(FrameProbeFormat.NotMeasured, FrameProbeFormat.Bytes(null));
            Assert.AreEqual(FrameProbeFormat.NotMeasured, FrameProbeFormat.Megabytes(null));

            Assert.AreEqual("0", FrameProbeFormat.Count(0), "a counter that exists and reads zero IS zero");
            Assert.AreEqual("4.20 ms", FrameProbeFormat.Ms(4.2));
        }

        [Test]
        public void A_sample_is_one_line_carrying_its_scene_and_label()
        {
            var sample = new FrameProbeFormat.Sample
            {
                Scene = "SurgeryScene", Label = "P6_03", Frames = 360,
                AverageFrameMs = 13.9, WorstFrameMs = 41.0, OnePercentLowFps = 30.0,
                CpuMainMs = 9.5, DrawCalls = 412, UsedMemoryBytes = 2L * 1024 * 1024 * 1024
            };

            string line = FrameProbeFormat.Line(sample);

            StringAssert.StartsWith("[Perf] SurgeryScene | P6_03 | frames 360 | fps 71.9 (1% low 30.0)", line);
            StringAssert.DoesNotContain("\n", line);
            StringAssert.Contains("cpu main 9.50 ms", line);
            StringAssert.Contains("gpu n/a", line);
            StringAssert.Contains("draws 412", line);
            StringAssert.Contains("setpass n/a", line);
            StringAssert.Contains("mem 2048 MB", line);
            StringAssert.Contains("textures n/a (n/a)", line, "an unpublished breakdown is not a zero");
            StringAssert.Contains("managed n/a of n/a", line);
        }

        [Test]
        public void One_percent_low_is_the_slow_tail()
        {
            var frames = new List<float>();
            for (int i = 0; i < 198; i++) frames.Add(10f);
            frames.Add(50f);
            frames.Add(50f);

            Assert.AreEqual(20.0, FrameProbeFormat.OnePercentLowFps(frames), 1e-6, "the two slowest of 200 frames");
            Assert.AreEqual(0.0, FrameProbeFormat.OnePercentLowFps(new List<float>()));
            Assert.AreEqual(100.0, FrameProbeFormat.OnePercentLowFps(new List<float> { 5f, 10f }), 1e-6,
                            "under 100 frames it is the single worst");
        }

        [Test]
        public void A_missing_or_silent_label_source_still_gives_a_label()
        {
            IFrameProbeLabel before = FrameProbeLabels.Source;
            try
            {
                FrameProbeLabels.Register(null);
                Assert.AreEqual("-", FrameProbeLabels.Current);

                var source = new FixedLabel();
                FrameProbeLabels.Register(source);
                Assert.AreEqual("-", FrameProbeLabels.Current, "a source with nothing to say");

                source.CurrentLabel = "P1_01";
                Assert.AreEqual("P1_01", FrameProbeLabels.Current);
            }
            finally
            {
                FrameProbeLabels.Register(before);
            }
        }

        [Test]
        public void Every_counter_the_probe_reads_is_one_unity_publishes()
        {
            foreach (FrameProbeCounters.Counter counter in FrameProbeCounters.All)
            {
                using (var recorder = Unity.Profiling.ProfilerRecorder.StartNew(counter.Category, counter.Name))
                    Assert.IsTrue(recorder.Valid, $"'{counter.Name}' is not a counter this Unity publishes; " +
                                                  "the probe would print n/a for it on the headset.");
            }
        }

        [Test]
        public void Triangles_are_counted_from_the_index_buffer()
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                Assert.AreEqual(12, SceneCostReport.Triangles(cube.GetComponent<MeshFilter>().sharedMesh));
                Assert.AreEqual(0, SceneCostReport.Triangles(null));
            }
            finally
            {
                Object.DestroyImmediate(cube);
            }
        }
    }
}
