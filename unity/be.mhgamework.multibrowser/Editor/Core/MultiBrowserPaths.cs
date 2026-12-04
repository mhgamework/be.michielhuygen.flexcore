using System;
using System.Collections.Generic;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// Asset paths as the AssetDatabase spells them ("Assets/Art/Rock.prefab"), compared case-insensitively: a folder's subtree and the
    /// paths that follow a move. Public, the front ends are other assemblies
    /// </summary>
    public static class MultiBrowserPaths
    {
        /// <summary>
        /// <paramref name="path"/> is <paramref name="folder"/> or below it
        /// </summary>
        public static bool IsOrInside(string path, string folder) =>
            path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && (path.Length == folder.Length || path[folder.Length] == '/');

        /// <summary>
        /// <paramref name="path"/> after <paramref name="from"/> moved or was renamed to <paramref name="to"/> (null = deleted): under
        /// <paramref name="to"/> when it is <paramref name="from"/> or inside it (null when <paramref name="to"/> is), else unchanged
        /// </summary>
        public static string Follow(string path, string from, string to)
        {
            if (!IsOrInside(path, from)) return path;
            return to == null ? null : to + path.Substring(from.Length);
        }

        /// <summary>
        /// Each of <paramref name="paths"/> after <see cref="Follow"/>; the deleted ones leave the list
        /// </summary>
        public static void FollowAll(List<string> paths, string from, string to)
        {
            for (var i = paths.Count - 1; i >= 0; i--)
            {
                var followed = Follow(paths[i], from, to);
                if (followed == null) paths.RemoveAt(i);
                else paths[i] = followed;
            }
        }

        /// <summary>
        /// Adds the moves of one batch Unity reported to <paramref name="into"/>, in order, without the ones another move of the batch
        /// carries along: Unity can list a moved folder's files as moved too, and a path inside the folder that lands where the folder's
        /// move puts it follows that move already
        /// </summary>
        public static void AddOutermost(IReadOnlyList<(string From, string To)> moves, List<(string From, string To)> into)
        {
            foreach (var move in moves)
            {
                var carried = false;
                foreach (var outer in moves)
                    carried |= outer.From.Length < move.From.Length && IsOrInside(move.From, outer.From) &&
                               string.Equals(Follow(move.From, outer.From, outer.To), move.To, StringComparison.OrdinalIgnoreCase);
                if (!carried) into.Add(move);
            }
        }
    }
}
