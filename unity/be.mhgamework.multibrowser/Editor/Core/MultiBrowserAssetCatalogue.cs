using System;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// What an asset is, from its extension (no asset loads). Order = the order of <see cref="MultiBrowserAssetCatalogue.Kinds"/>
    /// </summary>
    public enum MultiBrowserKind : byte
    {
        Folder,
        Prefab,
        Material,
        Texture,
        Model,
        Animation,

        /// <summary>
        /// .asset: ScriptableObjects and other serialized assets
        /// </summary>
        Config,

        Scene,
        Script,
        ShaderGraph,
        VfxGraph,
        Audio,
        Shader,
        Other
    }

    /// <summary>
    /// A set of <see cref="MultiBrowserKind"/>s: bit = 1 &lt;&lt; (int)kind
    /// </summary>
    [Flags]
    public enum MultiBrowserKindMask
    {
        None = 0,
        Folder = 1 << (int)MultiBrowserKind.Folder,
        Prefab = 1 << (int)MultiBrowserKind.Prefab,
        Material = 1 << (int)MultiBrowserKind.Material,
        Texture = 1 << (int)MultiBrowserKind.Texture,
        Model = 1 << (int)MultiBrowserKind.Model,
        Animation = 1 << (int)MultiBrowserKind.Animation,
        Config = 1 << (int)MultiBrowserKind.Config,
        Scene = 1 << (int)MultiBrowserKind.Scene,
        Script = 1 << (int)MultiBrowserKind.Script,
        ShaderGraph = 1 << (int)MultiBrowserKind.ShaderGraph,
        VfxGraph = 1 << (int)MultiBrowserKind.VfxGraph,
        Audio = 1 << (int)MultiBrowserKind.Audio,
        Shader = 1 << (int)MultiBrowserKind.Shader,
        Other = 1 << (int)MultiBrowserKind.Other
    }

    /// <summary>
    /// How a <see cref="MultiBrowserKind"/> reads: the tag drawn before the name ("" = none) and the Type column's text. The tag's
    /// colour belongs to each front end
    /// </summary>
    public struct MultiBrowserKindInfo
    {
        public string Tag;
        public string Label;
    }

    /// <summary>
    /// What a catalogue build merges into the entries besides the file list, read on the main thread
    /// </summary>
    public struct MultiBrowserCatalogueInput
    {
        /// <summary>
        /// Build scenes (the global list, and the active build profile's when it overrides that list) and, added by
        /// <see cref="MultiBrowserAssetCatalogue.Rebuild"/>, the guids ProjectSettings mentions: guid → the reason the detail pane shows
        /// </summary>
        public Dictionary<string, string> ReasonByGuid;

        /// <summary>
        /// Owned by the build: read for it, never changed after
        /// </summary>
        public DarkieBrowserData Darkie;
    }

    /// <summary>
    /// What a drop does, one action for the whole drop (<see cref="MultiBrowserAssetCatalogue.Drop"/>)
    /// </summary>
    public enum MultiBrowserDropAction : byte
    {
        Refuse,

        /// <summary>
        /// The project's assets move into the folder
        /// </summary>
        Move,

        /// <summary>
        /// The project's assets are copied into the folder under a free name (Ctrl held)
        /// </summary>
        Copy,

        /// <summary>
        /// Files from outside the project or scene objects: Unity's own Project window drop onto the folder imports them
        /// </summary>
        UnityDrop
    }

    /// <summary>
    /// Every folder and file under Assets/ as a flat pre-order list (a folder's descendants follow it, up to its End; siblings folders
    /// first, then by name), with Darkie's data and what uses what: the AssetDatabase's dependencies, the usages cache's users and the
    /// always-used reason per entry
    /// </summary>
    public sealed class MultiBrowserAssetCatalogue
    {
        public struct Entry
        {
            /// <summary>
            /// "Assets/Source/Foo.prefab", as the AssetDatabase spells it
            /// </summary>
            public string Path;

            public string Name;

            /// <summary>
            /// Entry index of the containing folder, -1 for Assets
            /// </summary>
            public int Parent;

            /// <summary>
            /// 0 for Assets
            /// </summary>
            public int Depth;

            /// <summary>
            /// The entry index after the last descendant: children are i + 1, then each child's End, until End
            /// </summary>
            public int End;

            public bool IsFolder;
            public MultiBrowserKind Kind;

            /// <summary>
            /// Bytes on disk, 0 for folders
            /// </summary>
            public long Size;

            /// <summary>
            /// Last write time on disk, local time
            /// </summary>
            public DateTime Modified;

            public string Guid;

            /// <summary>
            /// Why the file counts as used without a reference (a script, a build scene, a Resources folder, the asset loader's root),
            /// null = it does not; null for folders
            /// </summary>
            public string AlwaysUsedReason;

            /// <summary>
            /// The asset loader's sub path ("Buildings/Barracks"), null = the loader does not serve it
            /// </summary>
            public string LoaderSubPath;

            /// <summary>
            /// The configuration references it through the asset loader: the badge and the Config store user
            /// </summary>
            public bool InConfig;
        }

        /// <summary>
        /// The always-used reason of a file under <see cref="DarkieBrowserData.LoaderRoot"/>: code loads it by sub path string
        /// ("AbilityIcons/Skirmish"), which neither the configuration nor a guid scan sees
        /// </summary>
        public const string LoaderRootReason = "loaded by sub path through the asset loader";

        /// <summary>
        /// Unity loads what is under these without a reference
        /// </summary>
        private static readonly (string Folder, string Reason)[] specialFolders =
        {
            ("/Resources/", "in a folder named Resources"), ("/StreamingAssets/", "in a folder named StreamingAssets"), ("/Editor/", "in a folder named Editor"),
            ("/Editor Default Resources/", "in a folder named Editor Default Resources"), ("/Gizmos/", "in a folder named Gizmos")
        };

        /// <summary>
        /// Per <see cref="MultiBrowserKind"/>, indexed by <c>(int)kind</c>
        /// </summary>
        public static readonly MultiBrowserKindInfo[] Kinds =
        {
            new MultiBrowserKindInfo { Tag = "", Label = "Folder" },
            new MultiBrowserKindInfo { Tag = "PF", Label = "Prefab" },
            new MultiBrowserKindInfo { Tag = "MT", Label = "Material" },
            new MultiBrowserKindInfo { Tag = "TX", Label = "Texture" },
            new MultiBrowserKindInfo { Tag = "FBX", Label = "Model" },
            new MultiBrowserKindInfo { Tag = "AN", Label = "Animation" },
            new MultiBrowserKindInfo { Tag = "SO", Label = "Config" },
            new MultiBrowserKindInfo { Tag = "SC", Label = "Scene" },
            new MultiBrowserKindInfo { Tag = "CS", Label = "Script" },
            new MultiBrowserKindInfo { Tag = "SG", Label = "Shader Graph" },
            new MultiBrowserKindInfo { Tag = "VFX", Label = "VFX Graph" },
            new MultiBrowserKindInfo { Tag = "AU", Label = "Audio" },
            new MultiBrowserKindInfo { Tag = "SH", Label = "Shader" },
            new MultiBrowserKindInfo { Tag = "", Label = "Other" }
        };

        /// <summary>
        /// A file's kind from its extension (".prefab", any case, "" = none), and why the extension alone makes it always used (a script,
        /// a library), null = it does not
        /// </summary>
        public static MultiBrowserKind KindOf(string extension, out string alwaysUsedReason)
        {
            alwaysUsedReason = null;
            switch (extension.ToLowerInvariant())
            {
                case ".asmdef": case ".asmref": alwaysUsedReason = "assembly definition"; return MultiBrowserKind.Other;
                case ".dll": alwaysUsedReason = "library"; return MultiBrowserKind.Other;
                case ".rsp": alwaysUsedReason = "compiler options"; return MultiBrowserKind.Other;
                case ".prefab": return MultiBrowserKind.Prefab;
                case ".mat": return MultiBrowserKind.Material;
                case ".png": case ".jpg": case ".jpeg": case ".tga": case ".psd": case ".tif": case ".tiff": case ".exr":
                case ".hdr": case ".bmp": case ".gif":
                    return MultiBrowserKind.Texture;
                case ".fbx": case ".obj": case ".blend": case ".dae": case ".3ds": case ".max": case ".ma": case ".mb":
                    return MultiBrowserKind.Model;
                case ".anim": case ".controller": case ".overridecontroller": case ".mask":
                    return MultiBrowserKind.Animation;
                case ".asset": return MultiBrowserKind.Config;
                case ".unity": return MultiBrowserKind.Scene;
                case ".cs": alwaysUsedReason = "script"; return MultiBrowserKind.Script;
                case ".shadergraph": case ".shadersubgraph": return MultiBrowserKind.ShaderGraph;
                case ".vfx": case ".vfxoperator": case ".vfxblock": return MultiBrowserKind.VfxGraph;
                case ".wav": case ".mp3": case ".ogg": case ".aif": case ".aiff": case ".flac":
                    return MultiBrowserKind.Audio;
                case ".shader": case ".hlsl": case ".cginc": case ".compute":
                    alwaysUsedReason = "shader"; return MultiBrowserKind.Shader;
                default: return MultiBrowserKind.Other;
            }
        }

        /// <summary>
        /// "512 B", "48 KB", "5.6 MB", "1.2 GB": the Size column and the detail pane's chips
        /// </summary>
        public static string SizeLabel(long bytes) =>
            bytes < 1024 ? $"{bytes} B" :
            bytes < 1024 * 1024 ? $"{bytes / 1024} KB" :
            bytes < 1024L * 1024 * 1024 ? $"{bytes / (1024f * 1024f):0.0} MB" : $"{bytes / (1024f * 1024f * 1024f):0.0} GB";

        /// <summary>
        /// Replaced as a whole by <see cref="TakeFrom"/>, so holders never see a half-built one; changed in place on the main thread by
        /// <see cref="Move"/> and <see cref="Remove"/>
        /// </summary>
        public List<Entry> Entries = new List<Entry>();

        public Dictionary<string, int> IndexOfPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The chip bar, in order: the built-in chips with Darkie's after the one of their kinds, Unused last
        /// </summary>
        public List<MultiBrowserChip> Chips = new List<MultiBrowserChip>();

        /// <summary>
        /// Counts the builds swapped in by <see cref="TakeFrom"/> and the in-place <see cref="Move"/>s and <see cref="Remove"/>s: a window
        /// that shows an older one reloads, its entry indices are stale
        /// </summary>
        public int Version;

        /// <summary>
        /// What the last <see cref="Build"/> merged in; <see cref="Move"/> works out a moved entry's reason and Darkie data from it
        /// </summary>
        private MultiBrowserCatalogueInput input;

        /// <summary>
        /// Answers <see cref="GetUsages"/>; shared with the catalogues a background rebuild makes
        /// </summary>
        private readonly MultiBrowserAssetUsagesCache usages;

        /// <summary>
        /// <see cref="GetUsages"/>'s user paths before they become entry indices
        /// </summary>
        private readonly List<string> userPaths = new List<string>();

        /// <summary>
        /// Moves when a <see cref="GetUsages"/> or <see cref="IsUnused"/> answer may differ: a window that showed an older one asks again
        /// </summary>
        public int UsagesVersion => usages.Version;

        /// <summary>
        /// The usages cache's state and build progress (0 to 1): <see cref="IsUnused"/> answers only once it is Ready
        /// </summary>
        public MultiBrowserAssetUsagesCache.State UsagesState => usages.CacheState;

        public float UsagesProgress => usages.Progress;

        public MultiBrowserAssetCatalogue(MultiBrowserAssetUsagesCache usages)
        {
            this.usages = usages;
        }

        /// <summary>
        /// Main thread: the build scenes and Darkie's data; <see cref="Rebuild"/> adds ProjectSettings' references
        /// </summary>
        public static MultiBrowserCatalogueInput ReadCatalogueInput(IDarkieDataProvider darkie)
        {
            var reasons = new Dictionary<string, string>();
            foreach (var scene in EditorBuildSettings.scenes) reasons[scene.guid.ToString()] = "scene in the build settings";

            // A build profile's own scene list counts only when it replaces the global one
            var profile = BuildProfile.GetActiveBuildProfile();
            if (profile != null && profile.overrideGlobalScenes)
                foreach (var scene in profile.scenes)
                    reasons[scene.guid.ToString()] = "scene in the active build profile";
            var data = new DarkieBrowserData();
            darkie.Read(data);
            return new MultiBrowserCatalogueInput { ReasonByGuid = reasons, Darkie = data };
        }

        /// <summary>
        /// Adds the badges of <paramref name="entry"/>: the asset loader's when the configuration uses it
        /// </summary>
        public void AddBadges(int entry, List<MultiBrowserBadge> into)
        {
            var e = Entries[entry];
            if (e.InConfig)
                into.Add(new MultiBrowserBadge
                {
                    Label = "Asset loader", Detail = e.LoaderSubPath, Tooltip = "Used by the configuration through the asset loader", Color = MultiBrowserBadgeColor.Teal,
                    Icon = "Linked"
                });
        }

        /// <summary>
        /// A file no other file mentions, the configuration does not use and nothing keeps used. Main thread, no allocation; false while
        /// the usages cache is not Ready
        /// </summary>
        public bool IsUnused(int entry)
        {
            var e = Entries[entry];
            return !e.IsFolder && e.AlwaysUsedReason == null && !e.InConfig && usages.CacheState == MultiBrowserAssetUsagesCache.State.Ready &&
                   !usages.HasUsers(e.Guid);
        }

        /// <summary>
        /// Main thread: adds the entry indices of the assets <paramref name="entry"/> uses directly (the AssetDatabase's dependencies,
        /// instant), in tree order; dependencies outside Assets (packages) are not entries
        /// </summary>
        public void GetDependencies(int entry, List<int> into)
        {
            var path = Entries[entry].Path;
            var start = into.Count;
            foreach (var dependency in AssetDatabase.GetDependencies(path, false))
                if (dependency != path && IndexOfPath.TryGetValue(dependency, out var used))
                    into.Add(used);
            into.Sort(start, into.Count - start, Comparer<int>.Default);
        }

        /// <summary>
        /// Main thread, never blocks: who uses <paramref name="entry"/>, from the usages cache or while it is not ready from Unity Search,
        /// into <paramref name="into"/>; its Users get the entry indices added, in tree order
        /// </summary>
        public void GetUsages(int entry, MultiBrowserUsages into)
        {
            userPaths.Clear();
            usages.GetUsages(Entries[entry].Guid, Entries[entry].Path, into, userPaths);
            var start = into.Users.Count;
            foreach (var path in userPaths)
                if (IndexOfPath.TryGetValue(path, out var user))
                    into.Users.Add(user);
            into.Users.Sort(start, into.Users.Count - start, Comparer<int>.Default);
        }

        /// <summary>
        /// The entries below <paramref name="folder"/> the tree shows: its whole subtree, without the Assets/ThirdParty* subtrees with
        /// <paramref name="hideThirdParty"/>
        /// </summary>
        public int CountShown(int folder, bool hideThirdParty)
        {
            var entries = Entries;
            var count = 0;
            for (var i = folder + 1; i < entries[folder].End; i++)
            {
                if (hideThirdParty && MultiBrowserSearch.IsThirdParty(entries[i])) i = entries[i].End - 1;
                else count++;
            }

            return count;
        }

        /// <summary>
        /// The folder <paramref name="paths"/> go into when dropped or pasted onto <paramref name="onto"/>: the entry when it is a folder,
        /// else its folder. -1 when nothing happens, for all of them: a path the catalogue lacks (a file from outside the project), the
        /// folder being one of them or inside one, or, unless <paramref name="copy"/>, the folder one of them is in already
        /// </summary>
        public int DropFolder(IList<string> paths, int onto, bool copy)
        {
            if (onto < 0 || onto >= Entries.Count || paths.Count == 0) return -1;
            var folder = Entries[onto].IsFolder ? onto : Entries[onto].Parent;
            foreach (var path in paths)
                if (!IndexOfPath.TryGetValue(path, out var i) || folder >= i && folder < Entries[i].End || !copy && Entries[i].Parent == folder)
                    return -1;
            return folder;
        }

        /// <summary>
        /// What a drop of <paramref name="paths"/> (and scene objects, from the Hierarchy) onto <paramref name="onto"/> does, and the
        /// folder entry it goes into (-1 with Refuse). Absolute OS paths or scene objects only: Unity's drop onto the entry's folder.
        /// Project paths: a move, or with <paramref name="ctrl"/> a copy, into <see cref="DropFolder"/> (a copy may go into its own
        /// folder). Refused: package paths, project paths mixed with outside ones, nothing dragged, an onto the catalogue lacks
        /// </summary>
        public MultiBrowserDropAction Drop(IList<string> paths, bool hasSceneObjects, int onto, bool ctrl, out int folder)
        {
            folder = -1;
            if (onto < 0 || onto >= Entries.Count) return MultiBrowserDropAction.Refuse;
            var outside = 0;
            foreach (var path in paths)
                if (Path.IsPathRooted(path))
                    outside++;
            if (hasSceneObjects || outside > 0)
            {
                if (outside < paths.Count) return MultiBrowserDropAction.Refuse;
                folder = Entries[onto].IsFolder ? onto : Entries[onto].Parent;
                return MultiBrowserDropAction.UnityDrop;
            }

            folder = DropFolder(paths, onto, ctrl);
            return folder < 0 ? MultiBrowserDropAction.Refuse : ctrl ? MultiBrowserDropAction.Copy : MultiBrowserDropAction.Move;
        }

        /// <summary>
        /// Main thread: what Unity imported under Assets/ (.meta files are never listed) and Assets itself, with Path, IsFolder and Guid
        /// set; <see cref="Rebuild"/> adds the rest
        /// </summary>
        public static List<Entry> ReadAssetDatabase()
        {
            using (new ProfilerMarker("MultiBrowser.Catalogue.ReadAssetDatabase").Auto())
            {
                var all = AssetDatabase.GetAllAssetPaths();
                var items = new List<Entry>(all.Length) { new Entry { Path = "Assets", IsFolder = true, Guid = AssetDatabase.AssetPathToGUID("Assets") } };
                foreach (var path in all)
                    if (path.StartsWith("Assets/", StringComparison.Ordinal))
                        items.Add(new Entry { Path = path, IsFolder = AssetDatabase.IsValidFolder(path), Guid = AssetDatabase.AssetPathToGUID(path) });
                return items;
            }
        }

        /// <summary>
        /// The catalogue of <paramref name="items"/> from <see cref="ReadAssetDatabase"/>, with Size and Modified read from the disk under
        /// <paramref name="assetsDir"/> (the full path of Assets) and <paramref name="input"/> from <see cref="ReadCatalogueInput"/>
        /// plus the guids ProjectSettings/*.asset mention (render pipeline, input, global settings assets). No Unity API: runs on a
        /// background thread
        /// </summary>
        public void Rebuild(string assetsDir, List<Entry> items, MultiBrowserCatalogueInput input)
        {
            using (new ProfilerMarker("MultiBrowser.Catalogue.Rebuild").Auto())
            {
                // ProjectSettings' references; a build scene keeps its own reason (EditorBuildSettings.asset lists the scenes too)
                var projectDir = Path.GetDirectoryName(Path.GetFullPath(assetsDir));
                var guids = new List<string>();
                var block = new byte[1 << 16];
                foreach (var file in Directory.GetFiles(Path.Combine(projectDir, "ProjectSettings"), "*.asset"))
                {
                    var settings = "ProjectSettings/" + Path.GetFileName(file);
                    guids.Clear();
                    MultiBrowserAssetUsagesCache.AddMentionedGuids(projectDir, settings, guids, block);
                    foreach (var guid in guids)
                        if (!input.ReasonByGuid.ContainsKey(guid))
                            input.ReasonByGuid.Add(guid, "referenced by " + settings);
                }

                // Size and modified time from one directory walk instead of a FileInfo per asset: on Windows the listing carries them
                // (measured in .NET Framework over 23k assets, warm cache: 86 ms for the walk, 194 ms for a FileInfo each)
                var stats = new Dictionary<string, FileSystemInfo>(items.Count, StringComparer.OrdinalIgnoreCase);
                var dir = new DirectoryInfo(assetsDir);
                var projectPrefix = dir.FullName.Length - "Assets".Length;
                foreach (var info in dir.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
                    if (!info.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                        stats[info.FullName.Substring(projectPrefix).Replace('\\', '/')] = info;

                for (var i = 0; i < items.Count; i++)
                {
                    if (!stats.TryGetValue(items[i].Path, out var stat)) continue;
                    var item = items[i];
                    item.Size = stat is FileInfo file ? file.Length : 0;
                    item.Modified = stat.LastWriteTime;
                    items[i] = item;
                }

                Build(items, input);
            }
        }

        /// <summary>
        /// Main thread: shows the entries and chips of <paramref name="built"/>, a catalogue a background <see cref="Rebuild"/> made
        /// </summary>
        public void TakeFrom(MultiBrowserAssetCatalogue built)
        {
            Entries = built.Entries;
            IndexOfPath = built.IndexOfPath;
            Chips = built.Chips;
            input = built.input;
            Version++;
        }

        /// <summary>
        /// Main thread: follows the renames and moves Unity reports in place instead of a rebuild (about 1 s over 25k assets). Each From
        /// (a file, or a folder with its subtree) leaves its place and goes in at its sorted place under To's folder, with paths, names,
        /// depths, parents, subtree ends and always-used reasons fixed; Size, Modified and Guid stay (Unity keeps guids). False when a
        /// From or To's folder is not an entry (the background rebuild has not added it yet): the moves before it are applied, the caller
        /// rebuilds
        /// </summary>
        public bool Move(List<(string From, string To)> moves)
        {
            // The path map catches up once, over the indices between the lowest and highest place a move touched (a later move shifts
            // an earlier one's entries only inside its own span); until then Find looks entries up
            var low = Entries.Count;
            var high = 0;
            var moved = true;
            foreach (var (from, to) in moves)
            {
                var at = Find(from);
                var slash = to.LastIndexOf('/');
                var parent = slash < 0 ? -1 : Find(to.Substring(0, slash));
                if (at < 0 || parent < 0 || !Entries[parent].IsFolder || parent >= at && parent < Entries[at].End)
                {
                    moved = false;
                    break;
                }

                var range = Cut(at);
                var count = range.Count;
                if (parent > at) parent -= count;

                // In before the first child of the folder that sorts after it, by the build's own sort key, else after the last
                var key = SortKey(to, range[0].IsFolder);
                var into = parent + 1;
                while (into < Entries[parent].End && string.CompareOrdinal(SortKey(Entries[into].Path, Entries[into].IsFolder), key) < 0) into = Entries[into].End;

                // The entries from the insertion on shift by count; of those before it, only the folder and its ancestors grow
                for (var k = into; k < Entries.Count; k++)
                {
                    var e = Entries[k];
                    e.End += count;
                    if (e.Parent >= into) e.Parent += count;
                    Entries[k] = e;
                }

                for (var a = parent; a >= 0; a = Entries[a].Parent)
                {
                    var e = Entries[a];
                    e.End += count;
                    Entries[a] = e;
                }

                var depth = Entries[parent].Depth + 1 - range[0].Depth;
                for (var k = 0; k < count; k++)
                {
                    var e = range[k];
                    e.Path = MultiBrowserPaths.Follow(e.Path, from, to);
                    e.Parent = k == 0 ? parent : e.Parent - at + into;
                    e.End += into - at;
                    e.Depth += depth;
                    Derive(ref e);
                    range[k] = e;
                }

                Entries.InsertRange(into, range);

                // Only the indices between the old and the new place change
                low = Math.Min(low, Math.Min(at, into));
                high = Math.Max(high, Math.Max(at, into) + count);
            }

            for (var k = low; k < high; k++) IndexOfPath[Entries[k].Path] = k;
            Version++;
            return moved;
        }

        /// <summary>
        /// Main thread: follows the browser's own deletes in place instead of a rebuild: each path, a file or a folder with its subtree,
        /// leaves the entries; a path that is not an entry (inside a folder removed before it) is skipped
        /// </summary>
        public void Remove(List<string> paths)
        {
            // The path map catches up once, from the lowest place a path left
            var low = Entries.Count;
            foreach (var path in paths)
            {
                var at = Find(path);
                if (at < 0) continue;
                Cut(at);
                low = Math.Min(low, at);
            }

            for (var k = low; k < Entries.Count; k++) IndexOfPath[Entries[k].Path] = k;
            Version++;
        }

        /// <summary>
        /// The entry index of <paramref name="path"/>, -1 when it is not an entry: a walk down from Assets through the folders that hold
        /// it, for <see cref="Move"/> and <see cref="Remove"/> while the path map lags behind their changes
        /// </summary>
        private int Find(string path)
        {
            if (Entries.Count == 0 || !MultiBrowserPaths.IsOrInside(path, Entries[0].Path)) return -1;
            var at = 0;
            while (Entries[at].Path.Length < path.Length)
            {
                var child = at + 1;
                while (child < Entries[at].End && !MultiBrowserPaths.IsOrInside(path, Entries[child].Path)) child = Entries[child].End;
                if (child == Entries[at].End) return -1;
                at = child;
            }

            return at;
        }

        /// <summary>
        /// Takes the entry at <paramref name="at"/> and its subtree out of the entries and the path map and returns them as they were;
        /// the parents and subtree ends of the rest close the gap. The other paths' indices in the map are the caller's to bring up to date
        /// </summary>
        private List<Entry> Cut(int at)
        {
            var count = Entries[at].End - at;
            var range = Entries.GetRange(at, count);
            Entries.RemoveRange(at, count);
            foreach (var e in range) IndexOfPath.Remove(e.Path);

            // An entry before the gap ends after it only as an ancestor; every index after the gap moves back by count
            for (var k = 0; k < Entries.Count; k++)
            {
                var e = Entries[k];
                if (e.End <= at && e.Parent < at) continue;
                if (e.End > at) e.End -= count;
                if (e.Parent >= at + count) e.Parent -= count;
                Entries[k] = e;
            }

            return range;
        }

        /// <summary>
        /// The catalogue of <paramref name="items"/>, which have Path, IsFolder, Size, Modified and Guid set and include "Assets": puts
        /// them in pre-order and works out Name, Kind, Parent, Depth, End and, for files, the Darkie data and AlwaysUsedReason: a guid of
        /// <paramref name="input"/>, else a special folder, else code and compiler input (scripts, assembly definitions, libraries,
        /// compiler options, shaders and their includes), else the asset loader's root. Then the chips
        /// </summary>
        public void Build(List<Entry> items, MultiBrowserCatalogueInput input)
        {
            Entries.Clear();
            IndexOfPath.Clear();
            this.input = input;

            // Pre-order, folders first among siblings, then by name: the sort keys sorted ordinally with the entry indices
            var keys = new string[items.Count];
            var order = new int[items.Count];
            for (var i = 0; i < items.Count; i++)
            {
                keys[i] = SortKey(items[i].Path, items[i].IsFolder);
                order[i] = i;
            }

            Array.Sort(keys, order, StringComparer.Ordinal);
            if (Entries.Capacity < items.Count) Entries.Capacity = items.Count;
            foreach (var i in order) Entries.Add(items[i]);

            // One pass in pre-order. open holds the entry indices of the folders that contain the current path, outermost first; a
            // path closes the open folders it is not inside, each closed folder's subtree ends there
            var open = new List<int>();
            for (var i = 0; i < Entries.Count; i++)
            {
                var entry = Entries[i];
                var path = entry.Path;
                while (open.Count > 0)
                {
                    var top = Entries[open[open.Count - 1]].Path;
                    if (MultiBrowserPaths.IsOrInside(path, top)) break;
                    var closed = Entries[open[open.Count - 1]];
                    closed.End = i;
                    Entries[open[open.Count - 1]] = closed;
                    open.RemoveAt(open.Count - 1);
                }

                Derive(ref entry);
                entry.Parent = open.Count > 0 ? open[open.Count - 1] : -1;
                entry.Depth = open.Count;
                entry.End = i + 1;
                Entries[i] = entry;
                IndexOfPath[path] = i;
                if (entry.IsFolder) open.Add(i);
            }

            foreach (var f in open)
            {
                var closed = Entries[f];
                closed.End = Entries.Count;
                Entries[f] = closed;
            }

            // The chip bar: Darkie's chip after the built-in one of the same kinds (Game prefabs after Prefabs), Unused last
            Chips.Clear();
            Chips.AddRange(MultiBrowserSearch.BuiltInChips);
            foreach (var chip in input.Darkie.Chips)
            {
                var at = Chips.FindLastIndex(p => p.Kinds == chip.Kinds);
                Chips.Insert(at < 0 ? Chips.Count : at + 1, chip);
            }

            Chips.Add(MultiBrowserSearch.UnusedChip);
        }

        /// <summary>
        /// The tree order's key of a path: upper-cased, '/' becomes '\0', which sorts before every other character, so a folder's
        /// subtree directly follows it ("A", "A/x", "A-b"); each segment starts with '\u0001' for a folder, '\u0002' for a file, so
        /// folders come first among siblings. Keys are compared ordinally: a per-character case-folding comparer over the long shared
        /// prefixes took about 0.8 s of a 1.2 s rebuild over 25k assets in the editor
        /// </summary>
        private static string SortKey(string path, bool isFolder)
        {
            var last = path.LastIndexOf('/');
            var segments = 1;
            foreach (var c in path)
                if (c == '/')
                    segments++;
            var chars = new char[path.Length + segments];
            var at = 0;
            chars[at++] = last < 0 && !isFolder ? '\u0002' : '\u0001';
            for (var c = 0; c < path.Length; c++)
            {
                if (path[c] != '/') chars[at++] = char.ToUpperInvariant(path[c]);
                else
                {
                    chars[at++] = '\0';
                    chars[at++] = c == last && !isFolder ? '\u0002' : '\u0001';
                }
            }

            return new string(chars);
        }

        /// <summary>
        /// Sets what follows from an entry's Path, IsFolder and Guid with <see cref="input"/>: Name, Kind and, for a file, the
        /// AlwaysUsedReason and the asset loader's data
        /// </summary>
        private void Derive(ref Entry entry)
        {
            var path = entry.Path;
            entry.Name = path.Substring(path.LastIndexOf('/') + 1);
            entry.Kind = MultiBrowserKind.Folder;
            entry.AlwaysUsedReason = null;
            if (entry.IsFolder) return;

            var dot = entry.Name.LastIndexOf('.');
            entry.Kind = KindOf(dot < 0 ? "" : entry.Name.Substring(dot), out var reason);

            // A special folder beats the extension, a listed guid beats both; the loader root counts only without another reason
            foreach (var special in specialFolders)
                if (path.IndexOf(special.Folder, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    reason = special.Reason;
                    break;
                }

            if (entry.Guid != null && input.ReasonByGuid.TryGetValue(entry.Guid, out var listed)) reason = listed;
            var loaderRoot = input.Darkie.LoaderRoot;
            if (reason == null && !string.IsNullOrEmpty(loaderRoot) && path.Length > loaderRoot.Length && path[loaderRoot.Length] == '/' &&
                path.StartsWith(loaderRoot, StringComparison.Ordinal))
                reason = LoaderRootReason;
            entry.AlwaysUsedReason = reason;

            if (entry.Guid != null && input.Darkie.Assets.TryGetValue(entry.Guid, out var loaded))
            {
                entry.LoaderSubPath = loaded.SubPath;
                entry.InConfig = loaded.InConfig;
            }
        }
    }
}
