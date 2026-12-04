using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// One item of a browser's Create menu: its label ("Create/Material", '/' makes submenus) and the Unity menu item under Assets/Create
    /// that <see cref="MultiBrowserController.StartCreate"/> runs, enabled where Unity enables it. A null MenuPath is a separator in the
    /// Label's submenu
    /// </summary>
    public struct MultiBrowserCreateItem
    {
        public string Label;
        public string MenuPath;
        public bool Enabled;
    }

    /// <summary>
    /// The one API the browser windows use, owned by the host (created on the first window's <see cref="MultiBrowserHost.Find"/>, disposed
    /// by the host). Exposes its parts for reading; its own methods span them: <see cref="Describe"/>, file operations, Unity's
    /// drop, create and navigate to. Owns the Unity hooks (project changed, imports, Unity Search's index ready, the Inspector's property menu) and polls
    /// its parts from its editor update; windows compare the parts' versions, nothing calls a window. Search is the static
    /// <see cref="MultiBrowserSearch.Run"/>
    /// </summary>
    public sealed class MultiBrowserController : IDisposable
    {
        /// <summary>
        /// A fixed string, not a nameof: the users' stored pins and recents live under it
        /// </summary>
        private const string SettingsKey = "MHGameWork.ProjectBrowser.ProjectBrowserUserPrefs";

        /// <summary>
        /// Unity's Create menu: the source of More… and the root of every item <see cref="StartCreate"/> runs
        /// </summary>
        private const string UnityCreateMenu = "Assets/Create";

        /// <summary>
        /// The UI Toolkit window's menu item (its assembly owns it): <see cref="Navigate"/> runs it by path when no UITK window is open
        /// </summary>
        private const string UitkWindowMenu = "Window/Project Browser (UI Toolkit)";

        /// <summary>
        /// The Create menu's own items above More…
        /// </summary>
        private static readonly MultiBrowserCreateItem[] ownCreateItems =
        {
            new MultiBrowserCreateItem { Label = "New folder", MenuPath = UnityCreateMenu + "/Folder" },
            new MultiBrowserCreateItem { Label = "Create/Material", MenuPath = UnityCreateMenu + "/Material" },
            new MultiBrowserCreateItem { Label = "Create/Shader Graph (URP Lit)", MenuPath = UnityCreateMenu + "/Shader Graph/URP/Lit Shader Graph" },
            new MultiBrowserCreateItem { Label = "Create/VFX Graph", MenuPath = UnityCreateMenu + "/Visual Effects/Visual Effect Graph" }
        };

        public readonly MultiBrowserAssetCatalogue Catalogue;
        public readonly MultiBrowserLfsLookup Lfs = new MultiBrowserLfsLookup();
        public readonly MultiBrowserSettingsRepository Settings = new MultiBrowserSettingsRepository(SettingsKey);
        public readonly MultiBrowserClipboard Clipboard = new MultiBrowserClipboard();

        /// <summary>
        /// Every move inside Assets Unity reported since the controller's creation, in order, without the files a folder's move carries
        /// along: the browser's own, an undo or redo, Unity's Project window's. Its count is the moves version: each window follows
        /// the moves after the count it read last with its tab and Contents folder
        /// </summary>
        public readonly List<(string From, string To)> Moves = new List<(string From, string To)>();

        /// <summary>
        /// The folder the running creation lands in, null when none runs
        /// </summary>
        public string CreateFolder;

        /// <summary>
        /// Navigate to's request (<see cref="Navigate"/>): the path, null for none, and a count that moves on each request. A UITK window
        /// takes a request once, when it is <see cref="NavigateWindow"/> or none is set; the others only note its count
        /// </summary>
        public string NavigatePath;

        public int NavigateVersion;

        /// <summary>
        /// The instance id of the UITK window focused last, which takes navigate to's request; 0 for none (none focused since it
        /// connected, or it closed): then the first window to update takes it
        /// </summary>
        public int NavigateWindow;

        /// <summary>
        /// The UITK windows connected to this controller: <see cref="Navigate"/> opens one when none is
        /// </summary>
        public int OpenWindows;

        private readonly IDarkieDataProvider darkie;

        /// <summary>
        /// Unity's own asset-move undo (OPS-15), Undo.RegisterAssetsMoveUndo(string[] assetPaths): the paths about to move or be renamed
        /// are registered with it, so Ctrl+Z and Ctrl+Y anywhere in Unity put them back and move them again, in order with every other
        /// edit, as in Unity's Project window. Internal, so by reflection; null when not found: moves run without undo
        /// </summary>
        private readonly MethodInfo registerMoveUndo;

        /// <summary>
        /// Behind <see cref="Catalogue"/>'s GetUsages; fed with the file changes here
        /// </summary>
        private readonly MultiBrowserAssetUsagesCache usages;

        /// <summary>
        /// The project changed or files were imported since the last rebuild started
        /// </summary>
        private bool catalogueDirty;

        /// <summary>
        /// The rebuild running on a background thread, null when none; at most one at a time
        /// </summary>
        private Task<MultiBrowserAssetCatalogue> catalogueBuild;

        /// <summary>
        /// Unsubscribes <see cref="OnSearchIndexReady"/>; null when Unity's internal event was not found
        /// </summary>
        private readonly Action offSearchIndexReady;

        /// <summary>
        /// <see cref="Describe"/>'s folder counts by folder path and Hide third-party, for the catalogue version they were counted at:
        /// worked out once per catalogue and shared by every window (counting walks the folder's whole subtree)
        /// </summary>
        private readonly Dictionary<(string Path, bool HideThirdParty), FolderSummary> folderSummaries = new Dictionary<(string, bool), FolderSummary>();

        private int folderSummariesVersion = -1;

        /// <summary>
        /// <see cref="FilesBelow"/> per Hide third-party (index 1 = on), each for the catalogue version it was counted at
        /// </summary>
        private readonly (MultiBrowserSearchOutput Output, int Version)[] filesBelow = { (new MultiBrowserSearchOutput(), -1), (new MultiBrowserSearchOutput(), -1) };

        /// <summary>
        /// Builds the catalogue here and starts the usages cache's build in the background
        /// </summary>
        public MultiBrowserController(IDarkieDataProvider darkie)
        {
            this.darkie = darkie;
            usages = new MultiBrowserAssetUsagesCache(Path.GetDirectoryName(Application.dataPath));
            Catalogue = new MultiBrowserAssetCatalogue(usages);
            RebuildNow();
            usages.StartBuild();
            EditorApplication.update += OnUpdate;
            EditorApplication.projectChanged += OnProjectChanged;
            EditorApplication.contextualPropertyMenu += OnPropertyMenu;
            AssetsChangedHook.Changed += OnAssetsChanged;
            registerMoveUndo = typeof(Undo).GetMethod("RegisterAssetsMoveUndo", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(string[]) }, null);
            if (registerMoveUndo == null) Debug.LogError("Project Browser: Undo.RegisterAssetsMoveUndo not found, renames and moves have no undo");

            // Unity Search's "search-index-ready", on the main thread after an index loads, builds or applies a change: internal, so by
            // reflection; the handler's object parameter takes the internal ISearchEvent
            var searchAssembly = typeof(UnityEditor.Search.SearchService).Assembly;
            var handlerType = searchAssembly.GetType("UnityEditor.Search.SearchEventHandler");
            var on = handlerType == null ? null : searchAssembly.GetType("UnityEditor.Search.Dispatcher")?.GetMethod("On", BindingFlags.Static | BindingFlags.NonPublic,
                null, new[] { typeof(string), handlerType }, null);
            if (on == null || on.ReturnType != typeof(Action))
                Debug.LogError("Project Browser: UnityEditor.Search.Dispatcher.On(string, SearchEventHandler) not found, Used by can stay out of date after a save until the next change");
            else
            {
                var handler = Delegate.CreateDelegate(handlerType, this, typeof(MultiBrowserController).GetMethod(nameof(OnSearchIndexReady), BindingFlags.Instance | BindingFlags.NonPublic));
                offSearchIndexReady = (Action)on.Invoke(null, new object[] { "search-index-ready", handler });
            }
        }

        /// <summary>
        /// Clears <paramref name="into"/> and fills it for <paramref name="entry"/>: a file's badges, LFS state and rule, users (never blocks:
        /// Unity Search's answer may be Pending) and uses; a folder's badges, the counts of its subtree as the tree shows it, without the
        /// Assets/ThirdParty* folders with <paramref name="hideThirdParty"/>, and its first files git gave no LFS answer for. LFS answers that are not there yet are asked; describe again
        /// when <see cref="MultiBrowserLfsLookup.Version"/> moves
        /// </summary>
        public void Describe(int entry, MultiBrowserAssetDetails into, bool hideThirdParty)
        {
            var e = Catalogue.Entries[entry];
            into.Entry = entry;
            into.Asset = e;
            into.Badges.Clear();
            into.Usages.Users.Clear();
            into.Uses.Clear();
            into.Lfs = MultiBrowserLfsState.Unknown;
            into.LfsRule = null;
            Array.Clear(into.KindCounts, 0, into.KindCounts.Length);
            into.Files = 0;
            into.Folders = 0;
            into.FolderSize = 0;
            into.InConfigFiles = 0;
            into.LfsCount = default;
            into.LfsUnknown.Clear();
            Catalogue.AddBadges(entry, into.Badges);

            if (!e.IsFolder)
            {
                Catalogue.GetUsages(entry, into.Usages);
                Catalogue.GetDependencies(entry, into.Uses);
                into.Lfs = Lfs.Get(e.Path);
                if (into.Lfs == MultiBrowserLfsState.Yes) into.LfsRule = Lfs.Rule(e.Path);
                return;
            }

            // The folder's subtree is the entries up to its End; a hidden third-party folder skips to its own. Counted once per catalogue
            if (folderSummariesVersion != Catalogue.Version)
            {
                folderSummaries.Clear();
                folderSummariesVersion = Catalogue.Version;
            }

            if (!folderSummaries.TryGetValue((e.Path, hideThirdParty), out var summary))
            {
                summary = new FolderSummary();
                var entries = Catalogue.Entries;
                for (var i = entry + 1; i < e.End; i++)
                {
                    var inside = entries[i];
                    if (hideThirdParty && MultiBrowserSearch.IsThirdParty(inside))
                    {
                        i = inside.End - 1;
                        continue;
                    }

                    if (inside.IsFolder)
                    {
                        summary.Folders++;
                        continue;
                    }

                    summary.KindCounts[(int)inside.Kind]++;
                    summary.Size += inside.Size;
                    if (inside.InConfig) summary.InConfigFiles++;
                    summary.Files.Add(inside.Path);
                }

                folderSummaries.Add((e.Path, hideThirdParty), summary);
            }

            Array.Copy(summary.KindCounts, into.KindCounts, into.KindCounts.Length);
            into.Files = summary.Files.Count;
            into.Folders = summary.Folders;
            into.FolderSize = summary.Size;
            into.InConfigFiles = summary.InConfigFiles;
            into.LfsCount = Lfs.CountInFolder(summary.Files);

            // The first files git gave no answer for (asked by the count already, so no lookup queues)
            if (into.LfsCount.Unknown == 0) return;
            foreach (var file in summary.Files)
            {
                if (into.LfsUnknown.Count == MultiBrowserAssetDetails.LfsUnknownListed) break;
                if (Lfs.Get(file) == MultiBrowserLfsState.Unknown) into.LfsUnknown.Add(file);
            }
        }

        /// <summary>
        /// Per catalogue entry the files at or below it (a file itself 1), the Assets/ThirdParty* subtrees left out with
        /// <paramref name="hideThirdParty"/>: the Folders pane's counts outside a search. Counted once per catalogue version in one pass
        /// over the flat array (<see cref="MultiBrowserSearch.FilterTree"/> without chips) and shared by every window; read it before the
        /// catalogue moves again
        /// </summary>
        public int[] FilesBelow(bool hideThirdParty)
        {
            var at = hideThirdParty ? 1 : 0;
            if (filesBelow[at].Version != Catalogue.Version)
            {
                MultiBrowserSearch.FilterTree(Catalogue, new MultiBrowserSearchInput { ScopeRoot = "Assets", HideThirdParty = hideThirdParty }, filesBelow[at].Output);
                filesBelow[at].Version = Catalogue.Version;
            }

            return filesBelow[at].Output.Matches;
        }

        /// <summary>
        /// Whether the file operations may change <paramref name="path"/>: Assets itself is never renamed, moved, duplicated or deleted.
        /// The windows grey out those menu items and keys with it; <see cref="Move"/>, <see cref="Rename"/>, <see cref="Delete"/> and
        /// <see cref="Duplicate"/> refuse it (logged)
        /// </summary>
        public static bool CanChange(string path) => !string.Equals(path, "Assets", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Moves the assets into <paramref name="folder"/> as one step of Unity's undo and adds each one's path after it to
        /// <paramref name="moved"/>: the new one, or the old one when Unity or <see cref="CanChange"/> refused (logged). Unity reports each
        /// move inside MoveAsset (<see cref="OnAssetsChanged"/>): pins, recents, the clipboard, the catalogue and <see cref="Moves"/> follow
        /// before it returns
        /// </summary>
        public void Move(List<string> paths, string folder, List<string> moved)
        {
            // The ones Unity accepts are registered together before the first moves, so one Ctrl+Z puts them all back
            var targets = new string[paths.Count];
            var errors = new string[paths.Count];
            var valid = new List<string>(paths.Count);
            for (var i = 0; i < paths.Count; i++)
            {
                var source = paths[i];
                targets[i] = folder + "/" + source.Substring(source.LastIndexOf('/') + 1);
                errors[i] = CanChange(source) ? AssetDatabase.ValidateMoveAsset(source, targets[i]) : "Assets itself never moves";
                if (string.IsNullOrEmpty(errors[i])) valid.Add(source);
            }

            if (valid.Count > 0) registerMoveUndo?.Invoke(null, new object[] { valid.ToArray() });
            for (var i = 0; i < paths.Count; i++)
            {
                var source = paths[i];
                var error = string.IsNullOrEmpty(errors[i]) ? AssetDatabase.MoveAsset(source, targets[i]) : errors[i];
                if (string.IsNullOrEmpty(error))
                {
                    moved.Add(targets[i]);
                    continue;
                }

                Debug.LogError($"Project Browser: cannot move {source} to {targets[i]}: {error}");
                moved.Add(source);
            }
        }

        /// <summary>
        /// Renames the asset or folder to <paramref name="newName"/>, trimmed (a file keeps its extension), as one step of Unity's undo:
        /// its new path, null when the name is blank (quietly) or no file name, or Unity or <see cref="CanChange"/> refused (logged). Unity
        /// reports the rename as a move inside RenameAsset (<see cref="OnAssetsChanged"/>): pins, recents, the clipboard, the catalogue and
        /// <see cref="Moves"/> follow before it returns
        /// </summary>
        public string Rename(string path, string newName)
        {
            newName = FileName(newName);
            if (newName == null) return null;
            var extension = AssetDatabase.IsValidFolder(path) ? "" : Path.GetExtension(path);
            var error = CanChange(path) ? null : "Assets itself is never renamed";
            if (error == null)
            {
                registerMoveUndo?.Invoke(null, new object[] { new[] { path } });
                error = AssetDatabase.RenameAsset(path, newName);
            }

            if (!string.IsNullOrEmpty(error))
            {
                Debug.LogError($"Project Browser: cannot rename {path} to {newName}: {error}");
                return null;
            }

            return path.Substring(0, path.LastIndexOf('/') + 1) + newName + extension;
        }

        /// <summary>
        /// Moves the assets to the OS trash, no confirmation; adds the ones that could not go, or that <see cref="CanChange"/> refuses, to
        /// <paramref name="failed"/> (logged). The others leave the pins, the recents, the clipboard and, on return, the catalogue
        /// </summary>
        public void Delete(List<string> paths, List<string> failed)
        {
            var start = failed.Count;
            failed.AddRange(paths.FindAll(path => !CanChange(path)));
            AssetDatabase.MoveAssetsToTrash(paths.FindAll(CanChange).ToArray(), failed);
            for (var i = start; i < failed.Count; i++) Debug.LogError($"Project Browser: cannot delete {failed[i]}");
            var deleted = new List<string>();
            foreach (var path in paths)
                if (failed.IndexOf(path, start) < 0)
                {
                    Settings.Remap(path, null);
                    Clipboard.Remap(path, null);
                    deleted.Add(path);
                }

            if (deleted.Count == 0) return;
            Catalogue.Remove(deleted);
            RebuildAfterInPlaceChange();
        }

        /// <summary>
        /// Copies each asset into <paramref name="folder"/> (null = next to itself) under a free name ("Name 1") and adds the copies'
        /// paths to <paramref name="created"/>; one that fails, that <see cref="CanChange"/> refuses or a folder copied into itself is
        /// logged
        /// </summary>
        public void Duplicate(List<string> paths, string folder, List<string> created)
        {
            foreach (var source in paths)
            {
                var into = folder == null ? source : folder + "/" + source.Substring(source.LastIndexOf('/') + 1);
                var copy = CanChange(source) && (folder == null || !MultiBrowserPaths.IsOrInside(folder, source)) ? AssetDatabase.GenerateUniqueAssetPath(into) : null;
                if (copy != null && AssetDatabase.CopyAsset(source, copy)) created.Add(copy);
                else Debug.LogError(folder == null ? $"Project Browser: cannot duplicate {source}" : $"Project Browser: cannot copy {source} into {folder}");
            }
        }

        /// <summary>
        /// The folder entry a paste onto <paramref name="onto"/> puts the <see cref="Clipboard"/>'s assets into, by the drop rule
        /// (<see cref="MultiBrowserAssetCatalogue.DropFolder"/>; a copy may go into its own folder); -1 when the clipboard is empty or
        /// they cannot go there
        /// </summary>
        public int PasteFolder(int onto) => Catalogue.DropFolder(Clipboard.Paths, onto, !Clipboard.Cut);

        /// <summary>
        /// Pastes the <see cref="Clipboard"/> into <see cref="PasteFolder"/> of <paramref name="onto"/>, adding the pasted paths to
        /// <paramref name="pasted"/>: cut assets move there (<see cref="Move"/>, one path each, in order) and the clipboard empties; copied
        /// ones are copied there under a free name (<see cref="Duplicate"/>) and stay on the clipboard for the next paste. Nothing when
        /// there is no such folder
        /// </summary>
        public void Paste(int onto, List<string> pasted)
        {
            var into = PasteFolder(onto);
            if (into < 0) return;
            var folder = Catalogue.Entries[into].Path;
            var paths = new List<string>(Clipboard.Paths);
            if (!Clipboard.Cut)
            {
                Duplicate(paths, folder, pasted);
                return;
            }

            Clipboard.Clear();
            Move(paths, folder, pasted);
        }

        /// <summary>
        /// Adds the Create menu's items, in order: New folder, the Create submenu's own items, a separator, then under Create/More… Unity's
        /// whole Create menu; each enabled where Unity enables it
        /// </summary>
        public static void AddCreateItems(List<MultiBrowserCreateItem> into)
        {
            foreach (var item in ownCreateItems)
                into.Add(new MultiBrowserCreateItem { Label = item.Label, MenuPath = item.MenuPath, Enabled = Menu.GetEnabled(item.MenuPath) });
            into.Add(new MultiBrowserCreateItem { Label = "Create/" });
            foreach (var menuPath in Unsupported.GetSubmenus(UnityCreateMenu))
                if (menuPath.StartsWith(UnityCreateMenu + "/", StringComparison.Ordinal))
                    into.Add(new MultiBrowserCreateItem
                        { Label = "Create/More…/" + menuPath.Substring(UnityCreateMenu.Length + 1), MenuPath = menuPath, Enabled = Menu.GetEnabled(menuPath) });
        }

        /// <summary>
        /// Runs a menu item under Assets/Create for <paramref name="owner"/>, the window that names the creation, into
        /// <paramref name="folder"/>: Naming when it waits for its name (<see cref="FinishCreate"/>), Armed while a template window is open
        /// (<see cref="PollCreate"/>), None when it is done without a name. Cancels a creation still running
        /// </summary>
        public UnityAssetCreateMenuHackState StartCreate(string menuPath, string folder, object owner)
        {
            UnityAssetCreateMenuHackApi.Start(menuPath, owner);
            CreateFolder = UnityAssetCreateMenuHackApi.State == UnityAssetCreateMenuHackState.None ? null : folder;
            return UnityAssetCreateMenuHackApi.State;
        }

        /// <summary>
        /// The owner calls it every update while Armed: true when the template was picked and the creation waits for its name
        /// </summary>
        public bool PollCreate() => UnityAssetCreateMenuHackApi.Poll();

        /// <summary>
        /// Ends the creation: with a <paramref name="name"/> (no extension, trimmed) the asset is created in <see cref="CreateFolder"/> at
        /// a free path, which it returns; a null or blank name cancels, as does one that is no file name (logged)
        /// </summary>
        public string FinishCreate(string name)
        {
            var created = UnityAssetCreateMenuHackApi.End(CreateFolder, FileName(name));
            CreateFolder = null;
            return created;
        }

        /// <summary>
        /// The project path of <paramref name="target"/> when it is an asset under Assets (a sub-asset: its file), else null: none, a
        /// scene object, a package asset, Assets itself. What navigate to and Control Unity selection's Both ways reveal
        /// </summary>
        public static string AssetPath(UnityEngine.Object target)
        {
            var path = target == null ? null : AssetDatabase.GetAssetPath(target);
            return path != null && path.StartsWith("Assets/", StringComparison.Ordinal) ? path : null;
        }

        /// <summary>
        /// Navigate to: <paramref name="path"/> becomes the request (<see cref="NavigatePath"/>) that <see cref="NavigateWindow"/>, the
        /// UITK window focused last, reveals in its next update; with none connected, opens one, which takes it once connected
        /// </summary>
        public void Navigate(string path)
        {
            NavigatePath = path;
            NavigateVersion++;
            if (OpenWindows > 0 || EditorApplication.ExecuteMenuItem(UitkWindowMenu)) return;
            NavigatePath = null;
            Debug.LogError($"Project Browser: no menu item {UitkWindowMenu}, cannot show {path}");
        }

        /// <summary>
        /// A UITK window connected: counted in <see cref="OpenWindows"/>, and navigate to's window when it has focus
        /// </summary>
        public void ConnectWindow(int window, bool focused)
        {
            OpenWindows++;
            if (focused) NavigateWindow = window;
        }

        /// <summary>
        /// A UITK window closed or left this controller: no longer navigate to's window when it was. With the last one gone a request
        /// none took lapses, so the next window to open does not take it
        /// </summary>
        public void DisconnectWindow(int window)
        {
            OpenWindows--;
            if (NavigateWindow == window) NavigateWindow = 0;
            if (OpenWindows == 0) NavigatePath = null;
        }

        /// <summary>
        /// Unity's own Project window drop of the drag onto <paramref name="folder"/> (Explorer files, Hierarchy objects): Unity's answer
        /// for the cursor (Copy for files, Link for a prefab), None or Rejected when it refuses. With <paramref name="perform"/> it copies
        /// the files in or makes the prefabs, asking Original or Variant as Unity's Project window does, and adds the folder's new assets
        /// to <paramref name="added"/> (none for a cancelled question). Called inside the drop event: Unity's drag state, which it reads,
        /// is only sure to hold the drag there
        /// </summary>
        public static DragAndDropVisualMode UnityDrop(string folder, bool perform, List<string> added)
        {
            var folderAsset = AssetDatabase.LoadMainAssetAtPath(folder);
            var before = perform ? new HashSet<string>(Directory.GetFileSystemEntries(folder), StringComparer.OrdinalIgnoreCase) : null;
            var mode = DragAndDropVisualMode.Rejected;

            // HierarchyProperty and ProjectWindowDrag are [Obsolete] for HierarchyIterator and ProjectWindowDragV2; the old pair is the one
            // checked in Unity 6000.3, the folder found by its instance id as Unity's Project window tree does
#pragma warning disable CS0618
            var property = new HierarchyProperty(HierarchyType.Assets);
            if (folderAsset != null && property.Find(folderAsset.GetInstanceID(), null)) mode = InternalEditorUtility.ProjectWindowDrag(property, perform);
#pragma warning restore CS0618

            if (!perform || mode == DragAndDropVisualMode.None || mode == DragAndDropVisualMode.Rejected) return mode;
            foreach (var entry in Directory.GetFileSystemEntries(folder))
            {
                var path = folder + "/" + Path.GetFileName(entry);
                if (!before.Contains(entry) && !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets))) added.Add(path);
            }

            return mode;
        }

        /// <summary>
        /// A running rebuild finishes on its own thread and is dropped: it only touches its own catalogue. The usages cache's work stops,
        /// a running creation is cancelled
        /// </summary>
        public void Dispose()
        {
            EditorApplication.update -= OnUpdate;
            EditorApplication.projectChanged -= OnProjectChanged;
            EditorApplication.contextualPropertyMenu -= OnPropertyMenu;
            AssetsChangedHook.Changed -= OnAssetsChanged;
            offSearchIndexReady?.Invoke();
            catalogueBuild = null;
            usages.Dispose();
            if (UnityAssetCreateMenuHackApi.State != UnityAssetCreateMenuHackState.None) FinishCreate(null);
        }

        /// <summary>
        /// Every editor update: the parts take their finished work over (the usages cache also builds when its next build is due: stale,
        /// or a failed build's back-off passed; it re-reads only the files whose size or date changed). Swaps a finished catalogue rebuild in, then starts the next one after a project change: the
        /// AssetDatabase and Darkie reads here (about 85 ms over 25k assets), the directory walk and the build on a background thread
        /// (about 0.4 s); windows show the old catalogue meanwhile
        /// </summary>
        private void OnUpdate()
        {
            usages.Poll();
            if (usages.BuildDue()) usages.StartBuild();
            Lfs.Poll();

            // A finished rebuild replaces the catalogue; a failed one keeps the old catalogue until the next change
            if (catalogueBuild != null && catalogueBuild.IsCompleted)
            {
                if (catalogueBuild.IsFaulted) Debug.LogError($"Project Browser: catalogue rebuild failed, the old catalogue stays: {catalogueBuild.Exception}");
                else Catalogue.TakeFrom(catalogueBuild.Result);
                catalogueBuild = null;
            }

            // One rebuild at a time: a change during one starts the next after it
            if (!catalogueDirty || catalogueBuild != null) return;
            catalogueDirty = false;
            var items = MultiBrowserAssetCatalogue.ReadAssetDatabase();
            var input = MultiBrowserAssetCatalogue.ReadCatalogueInput(darkie);
            var assetsDir = Path.GetFullPath("Assets");
            var cache = usages;
            catalogueBuild = Task.Run(() =>
            {
                var built = new MultiBrowserAssetCatalogue(cache);
                built.Rebuild(assetsDir, items, input);
                return built;
            });
        }

        /// <summary>
        /// Main thread: the catalogue from the AssetDatabase now (about 1.2 s over 25k assets): the first build, and the fallback when an
        /// in-place update missed a path. A running rebuild started before it is dropped
        /// </summary>
        private void RebuildNow()
        {
            catalogueBuild = null;
            catalogueDirty = false;
            var built = new MultiBrowserAssetCatalogue(usages);
            built.Rebuild(Path.GetFullPath("Assets"), MultiBrowserAssetCatalogue.ReadAssetDatabase(), MultiBrowserAssetCatalogue.ReadCatalogueInput(darkie));
            Catalogue.TakeFrom(built);
        }

        /// <summary>
        /// After a reported move or our own delete, which the catalogue followed in place so a window shows it at once instead of falling
        /// back on a path the background rebuild has not added yet: a running rebuild started before the change is dropped and the next
        /// update starts one, for the sizes, dates and Darkie data the change moved
        /// </summary>
        private void RebuildAfterInPlaceChange()
        {
            catalogueBuild = null;
            catalogueDirty = true;
        }

        /// <summary>
        /// The catalogue rebuilds in the next update; the LFS answers are dropped, a pane asks again
        /// </summary>
        private void OnProjectChanged()
        {
            catalogueDirty = true;
            Lfs.Clear();
        }

        /// <summary>
        /// Hands each import's added, changed, deleted and moved files to the usages cache, and the catalogue rebuilds in the next update
        /// for their sizes and dates: saving an asset (AssetDatabase.SaveAssets) imports it without a projectChanged. Every move is
        /// followed here and nowhere else (OPS-15): Unity calls this inside MoveAsset, RenameAsset, an undo and a redo, so the browser's own
        /// moves arrive here before those calls return, and undone or redone ones arrive only here
        /// </summary>
        private void OnAssetsChanged(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (imported.Length + deleted.Length + moved.Length == 0) return;
            var moves = new (string From, string To)[moved.Length];
            for (var i = 0; i < moved.Length; i++) moves[i] = (movedFrom[i], moved[i]);
            usages.FilesChanged(imported, deleted, moves);
            catalogueDirty = true;

            // Moves inside Assets: pins, recents and the clipboard follow, the catalogue follows in place (synchronously rebuilt when it
            // lacks a path), and the windows see the moves version move. A move into or out of Packages is a new or gone entry the
            // rebuild brings
            var start = Moves.Count;
            MultiBrowserPaths.AddOutermost(Array.FindAll(moves, move => MultiBrowserPaths.IsOrInside(move.From, "Assets") && MultiBrowserPaths.IsOrInside(move.To, "Assets")), Moves);
            if (Moves.Count == start) return;
            var batch = Moves.GetRange(start, Moves.Count - start);
            foreach (var (from, to) in batch)
            {
                Settings.Remap(from, to);
                Clipboard.Remap(from, to);
            }

            if (Catalogue.Move(batch)) RebuildAfterInPlaceChange();
            else RebuildNow();
        }

        /// <summary>
        /// A right-click on a property in Unity's Inspector: an object field holding an asset under Assets offers "Show in Project Browser"
        /// (<see cref="Navigate"/>); nothing for none, a scene object, a package asset or differing values of several objects
        /// </summary>
        private void OnPropertyMenu(GenericMenu menu, SerializedProperty property)
        {
            if (property.propertyType != SerializedPropertyType.ObjectReference || property.hasMultipleDifferentValues) return;
            var path = AssetPath(property.objectReferenceValue);
            if (path != null) menu.AddItem(new GUIContent("Show in Project Browser"), false, () => Navigate(path));
        }

        /// <summary>
        /// Unity Search applied a change to its index: answers since the import came from the index without it (Search takes an import
        /// 1 s after it and IsIndexReady stays true until then)
        /// </summary>
        private void OnSearchIndexReady(object searchEvent)
        {
            usages.SearchIndexReady();
        }

        /// <summary>
        /// The typed name trimmed, as <see cref="Rename"/> and <see cref="FinishCreate"/> take it: null when null or blank, and when it holds
        /// '/' or '\', which Unity would refuse (logged)
        /// </summary>
        private static string FileName(string typed)
        {
            var name = typed?.Trim();
            if (string.IsNullOrEmpty(name)) return null;
            if (name.IndexOfAny(new[] { '/', '\\' }) < 0) return name;
            Debug.LogError($"Project Browser: \"{name}\" is no file name");
            return null;
        }

        /// <summary>
        /// A folder's subtree as <see cref="Describe"/> reports it: its files per kind, its folders, bytes and asset loader files, and its
        /// files' paths for the LFS count
        /// </summary>
        private sealed class FolderSummary
        {
            public readonly int[] KindCounts = new int[MultiBrowserAssetCatalogue.Kinds.Length];
            public readonly List<string> Files = new List<string>();
            public int Folders;
            public long Size;
            public int InConfigFiles;
        }

        /// <summary>
        /// Unity calls an import callback statically: it goes on to the living controller's <see cref="OnAssetsChanged"/>
        /// </summary>
        private sealed class AssetsChangedHook : AssetPostprocessor
        {
            public static event Action<string[], string[], string[], string[]> Changed;

            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) =>
                Changed?.Invoke(imported, deleted, moved, movedFrom);
        }
    }
}
