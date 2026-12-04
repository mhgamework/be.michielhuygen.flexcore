namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// Where a browser window sits by its shape: a narrow, tall side dock (the tree over the details) or a wide, short bottom dock
    /// (columns beside the details)
    /// </summary>
    public enum MultiBrowserDock
    {
        Side,
        Bottom
    }

    /// <summary>
    /// The Auto layout's choice of dock from a window's size, with hysteresis so a resize near the line does not flip it back and forth
    /// </summary>
    public static class MultiBrowserAutoDock
    {
        /// <summary>
        /// The line: at least this wide and this many times as wide as high is a bottom dock
        /// </summary>
        public const float MinBottomWidth = 1100;

        public const float MinBottomRatio = 2.5f;

        /// <summary>
        /// A bottom dock stays one until the window is this fraction under the line in either measure
        /// </summary>
        public const float Hysteresis = 0.1f;

        /// <summary>
        /// The dock for a window of <paramref name="width"/> x <paramref name="height"/> that shows <paramref name="shown"/> now: a side
        /// dock turns bottom on or over the line, a bottom dock turns side only once it is under 90 % of the width (990) or of the ratio
        /// (2.25 x height)
        /// </summary>
        public static MultiBrowserDock Choose(float width, float height, MultiBrowserDock shown)
        {
            var slack = shown == MultiBrowserDock.Bottom ? 1 - Hysteresis : 1;
            return width >= MinBottomWidth * slack && width >= MinBottomRatio * slack * height ? MultiBrowserDock.Bottom : MultiBrowserDock.Side;
        }
    }
}
