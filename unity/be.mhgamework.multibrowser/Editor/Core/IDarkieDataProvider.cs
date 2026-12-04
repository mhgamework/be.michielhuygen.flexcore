using System.Collections.Generic;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// One asset the asset loader serves
    /// </summary>
    public struct DarkieLoaderAsset
    {
        /// <summary>
        /// "Buildings/Barracks": its path below the loader root, without the extension
        /// </summary>
        public string SubPath;

        /// <summary>
        /// The configuration references it through the asset loader
        /// </summary>
        public bool InConfig;
    }

    /// <summary>
    /// What only Darkie knows about the project's assets, filled in one batch by <see cref="IDarkieDataProvider.Read"/> and merged into
    /// the catalogue's entries by its build
    /// </summary>
    public sealed class DarkieBrowserData
    {
        /// <summary>
        /// The assets the asset loader serves, by guid
        /// </summary>
        public readonly Dictionary<string, DarkieLoaderAsset> Assets = new Dictionary<string, DarkieLoaderAsset>();

        /// <summary>
        /// "Assets/Source/SpearHat/Prefabs": every file inside counts as used, code loads them by sub path string; null = none
        /// </summary>
        public string LoaderRoot;

        /// <summary>
        /// Darkie's chips: each goes after the built-in chip of the same kinds, else at the end
        /// </summary>
        public readonly List<MultiBrowserChip> Chips = new List<MultiBrowserChip>();
    }

    /// <summary>
    /// Darkie's data for the browser, batch only: the catalogue reads it once per build, on the main thread
    /// </summary>
    public interface IDarkieDataProvider
    {
        /// <summary>
        /// Adds the loader assets and the chips, sets the loader root
        /// </summary>
        void Read(DarkieBrowserData into);
    }
}
