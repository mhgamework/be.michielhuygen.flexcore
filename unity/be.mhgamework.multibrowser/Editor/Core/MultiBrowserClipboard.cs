using System.Collections.Generic;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The browser's own clipboard for assets, one per controller and so shared by all windows, like the pins: what a cut or a copy
    /// took and whether a paste moves or copies it (<see cref="MultiBrowserController.Paste"/>). Every reported rename and move and our
    /// own delete carry its paths along
    /// </summary>
    public sealed class MultiBrowserClipboard
    {
        /// <summary>
        /// The assets a paste takes, in the order they were taken
        /// </summary>
        public readonly List<string> Paths = new List<string>();

        /// <summary>
        /// A paste moves the assets (and empties the clipboard); else it copies them and they stay for the next paste. The windows dim
        /// cut assets until they are pasted or the cut is cancelled
        /// </summary>
        public bool Cut;

        /// <summary>
        /// Counts the changes: a window that shows an older one marks its cut rows again
        /// </summary>
        public int Version;

        /// <summary>
        /// Takes <paramref name="paths"/> in place of what the clipboard held: a new cut or copy replaces the last one
        /// </summary>
        public void Take(List<string> paths, bool cut)
        {
            Paths.Clear();
            Paths.AddRange(paths);
            Cut = cut && paths.Count > 0;
            Version++;
        }

        /// <summary>
        /// Empties the clipboard: a cut cancelled (Esc) or pasted
        /// </summary>
        public void Clear()
        {
            if (Paths.Count == 0) return;
            Paths.Clear();
            Cut = false;
            Version++;
        }

        /// <summary>
        /// An asset or folder moved or was renamed from <paramref name="from"/> to <paramref name="to"/> (null = deleted): the paths at or
        /// inside it follow, deleted ones leave
        /// </summary>
        public void Remap(string from, string to)
        {
            if (!Paths.Exists(path => MultiBrowserPaths.IsOrInside(path, from))) return;
            MultiBrowserPaths.FollowAll(Paths, from, to);
            Cut &= Paths.Count > 0;
            Version++;
        }
    }
}
