namespace VRKneeSurgery.DevTools.Perf
{
    /// <summary>
    /// Says what the application is doing right now, in a word, so a frame-time sample can be
    /// filed under it ("P6_03", "menu"). The probe defines this seam and knows nothing about
    /// who answers it: the host registers an answerer through <see cref="FrameProbeLabels"/>.
    /// </summary>
    public interface IFrameProbeLabel
    {
        /// <summary>The current label, or null / empty when there is nothing to say.</summary>
        string CurrentLabel { get; }
    }

    /// <summary>
    /// Where the host hands the probe its label source. A static slot rather than a scene
    /// reference because the probe is self-created before any scene and has no inspector.
    /// Kept outside the development-build gate so a caller never needs the gate itself.
    /// </summary>
    public static class FrameProbeLabels
    {
        public static IFrameProbeLabel Source { get; private set; }

        public static void Register(IFrameProbeLabel source) => Source = source;

        /// <summary>The label to file a sample under: never null, never empty.</summary>
        public static string Current
        {
            get
            {
                string label = Source != null ? Source.CurrentLabel : null;
                return string.IsNullOrEmpty(label) ? "-" : label;
            }
        }
    }
}
