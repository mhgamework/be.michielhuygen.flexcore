using System.Collections.Generic;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The tint of a badge's icon and chip, resolved to a colour by each front end
    /// </summary>
    public enum MultiBrowserBadgeColor : byte
    {
        /// <summary>
        /// A plain grey chip
        /// </summary>
        None,

        Teal,
        Blue
    }

    /// <summary>
    /// A marker on an asset: an icon in the tree's Status column, a chip in the detail pane ("Asset loader · Buildings/Barracks")
    /// </summary>
    public struct MultiBrowserBadge
    {
        public string Label;

        /// <summary>
        /// Shown after the label in the detail pane's chip, null = none
        /// </summary>
        public string Detail;

        public string Tooltip;

        /// <summary>
        /// Tints the icon and the chip
        /// </summary>
        public MultiBrowserBadgeColor Color;

        /// <summary>
        /// The Status column's icon, a Unity editor icon name in its light-skin spelling ("Linked"); null = a chip only
        /// </summary>
        public string Icon;
    }

    /// <summary>
    /// Everything a detail pane shows for one entry, filled by <see cref="MultiBrowserController.Describe"/>. A window keeps one and
    /// describes again when the selection, the catalogue, the usages or the LFS lookup moves
    /// </summary>
    public sealed class MultiBrowserAssetDetails
    {
        /// <summary>
        /// <see cref="LfsUnknown"/> lists at most this many files: a git failure leaves every file unanswered
        /// </summary>
        public const int LfsUnknownListed = 10;

        /// <summary>
        /// The catalogue entry described, -1 before the first Describe
        /// </summary>
        public int Entry = -1;

        /// <summary>
        /// The entry as the catalogue had it: path, name, kind, size, date, Darkie data
        /// </summary>
        public MultiBrowserAssetCatalogue.Entry Asset;

        public readonly List<MultiBrowserBadge> Badges = new List<MultiBrowserBadge>();

        /// <summary>
        /// A file: whether git stores it in LFS, and the .gitattributes pattern that makes it so (null when not LFS or no line matches)
        /// </summary>
        public MultiBrowserLfsState Lfs;

        public string LfsRule;

        /// <summary>
        /// A file: the assets that mention it with where that answer comes from, then the assets it uses directly (entry indices, tree
        /// order). The configuration store, a user that is no asset, is <see cref="Asset"/>'s InConfig
        /// </summary>
        public readonly MultiBrowserUsages Usages = new MultiBrowserUsages();
        public readonly List<int> Uses = new List<int>();

        /// <summary>
        /// A folder: its files per kind (indexed by <c>(int)kind</c>), files, folders and bytes below it
        /// </summary>
        public readonly int[] KindCounts = new int[MultiBrowserAssetCatalogue.Kinds.Length];

        public int Files;
        public int Folders;
        public long FolderSize;

        /// <summary>
        /// A folder: its files the configuration uses through the asset loader, and its LFS files
        /// </summary>
        public int InConfigFiles;

        public MultiBrowserLfsCount LfsCount;

        /// <summary>
        /// A folder: its first files git gave no answer for, in tree order, at most <see cref="LfsUnknownListed"/>; its LFS chip's
        /// tooltip names them
        /// </summary>
        public readonly List<string> LfsUnknown = new List<string>();
    }
}
