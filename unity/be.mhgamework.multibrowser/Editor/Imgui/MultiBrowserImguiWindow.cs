using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// What the window runs in its Update, outside any IMGUI event: the app effects (controller calls, Unity's Selection and Inspector,
    /// clipboard, Explorer, a new tab or the Move to… picker) and the tab steps the tree, the pane and the context menu report from inside
    /// their own events, where the tree cannot be shown again
    /// </summary>
    internal enum MultiBrowserImguiActionKind : byte
    {
        None, Select, Zoom,

        /// <summary>
        /// A reference row's click: the asset alone selected and in the detail pane, with a history entry; the tree shows it
        /// </summary>
        Reveal,

        /// <summary>
        /// A Places rail row: the asset alone selected and in the detail pane; the tree selects it where it shows it
        /// </summary>
        SelectPlace,

        /// <summary>
        /// Rename from the Places rail: the asset selected and revealed in the tree, out of a search, its rename field opened there
        /// </summary>
        RevealRename,

        FindReferences, Open, OpenInNewTab, Move,

        /// <summary>
        /// Opens the Move to… picker for the assets; its Submit adds the Move
        /// </summary>
        MoveTo,

        Rename, Delete, Duplicate, Create, FinishCreate, TogglePins, MarkRecent, OpenInInspector, CopyPath, ShowInExplorer
    }

    /// <summary>
    /// Something the user asked of a <see cref="MultiBrowserImguiWindow"/>, run by its drain in Update. Plain data: paths, never row ids,
    /// so a catalogue rebuild between the event and the drain does not change what it means
    /// </summary>
    internal struct MultiBrowserImguiAction
    {
        public MultiBrowserImguiActionKind Kind;

        /// <summary>
        /// Select: the last clicked row; Move, Create: the target folder; the others: the folder or asset
        /// </summary>
        public string Path;

        /// <summary>
        /// Select: the new selection; Move, MoveTo, Delete, Duplicate, TogglePins: the assets
        /// </summary>
        public List<string> Paths;

        /// <summary>
        /// Rename: the new name, without the extension; FinishCreate: the new asset's name without the extension, null = cancelled
        /// </summary>
        public string Name;

        /// <summary>
        /// Create: Unity's menu item under Assets/Create
        /// </summary>
        public string MenuPath;
    }

    /// <summary>
    /// One window's IMGUI layout beside its <see cref="MultiBrowserTabState"/>, serialized with the window: survives domain reloads and
    /// editor restarts
    /// </summary>
    [Serializable]
    public struct MultiBrowserImguiWindowState
    {
        public bool ShowDetails;

        /// <summary>
        /// The detail pane's width in pixels, set by the splitter
        /// </summary>
        public float DetailWidth;

        /// <summary>
        /// Column widths, visibility and the sort column + direction
        /// </summary>
        public MultiColumnHeaderState Columns;

        /// <summary>
        /// The header's sort column while not searching: a search starts sorted by score and gives it back when it ends
        /// </summary>
        public int SortBeforeSearch;
    }

    /// <summary>
    /// Project browser editor window: the Places rail and a zoomable asset tree with its toolbar, footer and detail pane, on the host's
    /// <see cref="MultiBrowserController"/>. Several instances are several tabs, each with its own <see cref="MultiBrowserTabState"/>.
    /// OnGUI draws, changes the tab and adds actions; Update runs the actions and shows the changed tab
    /// </summary>
    public sealed class MultiBrowserImguiWindow : EditorWindow, IHasCustomMenu
    {
        /// <summary>
        /// The host's controller: a new one (domain reload, the host's services rebuilt) is connected in the next Update; null while
        /// the host has none
        /// </summary>
        private MultiBrowserController controller;

        [SerializeField] private MultiBrowserTabState tab = new MultiBrowserTabState();
        [SerializeField] private MultiBrowserImguiWindowState state;

        /// <summary>
        /// The detail pane embeds the asset's inspector editors; off, it builds none (the embedded editors are the pane's shaky part). The
        /// window tab's ⋮ menu toggles it. A field of its own, so a window serialized without it starts with it on
        /// </summary>
        [SerializeField] private bool inlineInspector = true;

        private readonly List<MultiBrowserImguiAction> actions = new List<MultiBrowserImguiAction>();

        /// <summary>
        /// The batch <see cref="RunActions"/> runs, taken out of <see cref="actions"/>
        /// </summary>
        private readonly List<MultiBrowserImguiAction> running = new List<MultiBrowserImguiAction>();

        /// <summary>
        /// OnGUI changed the tab (zoom, history step, query, chips, toggles): Update shows it
        /// </summary>
        private bool reshow;

        /// <summary>
        /// The tab showed the search's rows when the header's sort last switched between the search's score order and its own column
        /// </summary>
        private bool headerSearching;

        /// <summary>
        /// OnGUI ended the search (Esc, an emptied query): Update reveals the selection, also when chips stay and filter the tree
        /// </summary>
        private bool leftSearch;

        private readonly GUIContent footer = new GUIContent();
        private readonly MultiBrowserImguiRail rail = new MultiBrowserImguiRail();

        /// <summary>
        /// The rail's pinned and recent rows, built when the tab or the pins and recents change
        /// </summary>
        private readonly List<MultiBrowserRailRow> railRows = new List<MultiBrowserRailRow>();

        private MultiBrowserImguiTree tree;
        private MultiBrowserImguiDetailPane detailPane;
        private SearchField searchField;

        /// <summary>
        /// The open Move to… picker, and the Move its Submit re-issues with the picked folder
        /// </summary>
        private MultiBrowserImguiMoveDialog moveDialog;

        private MultiBrowserImguiAction pendingMove;

        /// <summary>
        /// Duplicate's copies until the catalogue has them (its next background rebuild), and the selection they then replace: one the
        /// user changed meanwhile stays
        /// </summary>
        private readonly List<string> copies = new List<string>();

        private readonly List<string> copiesReplace = new List<string>();

        /// <summary>
        /// Find references: the detail pane's next draw opens and shows Used by
        /// </summary>
        private bool revealUsedBy;

        /// <summary>
        /// The detail pane's data, described for <see cref="detailEntry"/> at the catalogue, usages and LFS versions and the hide third-party
        /// setting below; Describe calls are counted so the pane rebuilds its text once per call
        /// </summary>
        private readonly MultiBrowserAssetDetails details = new MultiBrowserAssetDetails();

        private int detailEntry = -1;
        private int detailCatalogueVersion;
        private int detailUsagesVersion;
        private int detailLfsVersion;
        private bool detailHideThirdParty;
        private int described;

        private const float MinDetailWidth = 260;
        private const float SplitterWidth = 4;

        /// <summary>
        /// The rail (200) and the tree's minimum with its default columns in the flat list, the widest default: the vertical scrollbar
        /// (13), Name and Path at their minimum (120, 80), Status, Type and Modified at their width (64, 90, 120), 687 in all; narrower,
        /// the tree gets a horizontal scrollbar. The toolbar's row fits at a short breadcrumb ("Assets"), the chip bar wraps. Height: the
        /// bars and a few rows
        /// </summary>
        private static readonly Vector2 minWindowSize = new Vector2(690, 200);

        /// <summary>
        /// The chip bar's rows: the first chip of each, reused per event
        /// </summary>
        private readonly List<int> chipRowStarts = new List<int>();

        /// <summary>
        /// The search result the tree shows, rebuilt only when the tab or the catalogue changes; with its chips and footer text
        /// </summary>
        private readonly MultiBrowserSearchOutput search = new MultiBrowserSearchOutput();

        private readonly List<MultiBrowserChip> chipsOn = new List<MultiBrowserChip>();
        private string searchFooter;

        /// <summary>
        /// Outside a search, the footer's item count: the zoom root's subtree without the hidden third-party folders
        /// </summary>
        private int treeItems;

        /// <summary>
        /// The catalogue and settings versions the tree shows, and with the Unused chip on the usages version its search ran at
        /// </summary>
        private int shownCatalogueVersion;

        private int shownSettingsVersion;
        private int shownUsagesVersion;
        private bool unusedOn;

        /// <summary>
        /// The count of the controller's moves the tab follows already (the moves version, <see cref="FollowMoves"/>)
        /// </summary>
        private int followedMoves;

        /// <summary>
        /// The Unused chip's text at <see cref="unusedChipVersion"/>: "Unused · building 40%" until the usages cache is Ready
        /// </summary>
        private readonly GUIContent unusedChip = new GUIContent(MultiBrowserSearch.UnusedChip.Label);

        private int unusedChipVersion = -1;

        /// <summary>
        /// The zoom root's segments and the scope labels, rebuilt when the zoom root changes
        /// </summary>
        private string[] crumbs;

        private string[] scopeLabels;
        private string crumbsFor;
        private readonly string[] layoutLabels = { "Tree", "Flat" };

        private GUIStyle crumbStyle;
        private GUIStyle crumbCurrentStyle;
        private GUIStyle footerStyle;
        private readonly GUIContent backContent = new GUIContent("‹", "Back (Alt+Left, mouse button 4)");
        private readonly GUIContent forwardContent = new GUIContent("›", "Forward (Alt+Right, mouse button 5)");
        private readonly GUIContent followContent = new GUIContent("Follow Selection", "A click also selects the asset in Unity (Inspector)");
        private readonly GUIContent detailsContent = new GUIContent("Details", "The detail pane on the right");
        private readonly GUIContent chipContent = new GUIContent();
        private readonly GUIContent matchCaseContent = new GUIContent("Aa");
        private readonly GUIContent hideThirdPartyContent = new GUIContent("Hide third-party");

        /// <summary>
        /// A new window each time, docked next to an open one: several windows are several tabs
        /// </summary>
        [MenuItem("Window/Project Browser (IMGUI)")]
        private static void OpenNew() => CreateWindow<MultiBrowserImguiWindow>(typeof(MultiBrowserImguiWindow));

        /// <summary>
        /// Ctrl+K: the search field. A shortcut of this window, so it beats Unity Search's global Ctrl+K while the window has focus
        /// </summary>
        [Shortcut("Project Browser/Search", typeof(MultiBrowserImguiWindow), KeyCode.K, ShortcutModifiers.Action)]
        private static void SearchShortcut(ShortcutArguments args)
        {
            var window = (MultiBrowserImguiWindow)args.context;
            window.searchField.SetFocus();
            window.Repaint();
        }

        /// <summary>
        /// Ctrl+P: pins the selection, or unpins it when all of it is pinned. A shortcut of this window, so it beats Unity's global Ctrl+P
        /// (Play) while the window has focus
        /// </summary>
        [Shortcut("Project Browser/Pin", typeof(MultiBrowserImguiWindow), KeyCode.P, ShortcutModifiers.Action)]
        private static void PinShortcut(ShortcutArguments args)
        {
            var window = (MultiBrowserImguiWindow)args.context;
            if (window.tab.Selected.Count > 0)
                window.actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.TogglePins, Paths = new List<string>(window.tab.Selected) });
        }

        /// <summary>
        /// The window tab's ⋮ menu: Inline inspector, checked while on. The pane builds or drops its editors in its next Layout
        /// </summary>
        public void AddItemsToMenu(GenericMenu menu)
        {
            menu.AddItem(new GUIContent("Inline inspector"), inlineInspector, () =>
            {
                inlineInspector = !inlineInspector;
                Repaint();
            });
        }

        private void OnEnable()
        {
            // A new window shows the detail pane; a deserialized one keeps its layout
            if (state.DetailWidth <= 0) state = new MultiBrowserImguiWindowState { ShowDetails = true, DetailWidth = 400 };
            minSize = minWindowSize;
            detailPane = new MultiBrowserImguiDetailPane();
            searchField = new SearchField();
            Connect(MultiBrowserHost.Find?.Invoke());
        }

        /// <summary>
        /// Takes the host's controller: a new tree on its catalogue, the tab shown again. No controller: the window says so until one
        /// comes
        /// </summary>
        private void Connect(MultiBrowserController found)
        {
            controller = found;
            detailEntry = -1;
            unusedChipVersion = -1;
            if (controller == null) return;
            tree = new MultiBrowserImguiTree(controller.Catalogue, state.Columns, actions);
            state.Columns = tree.multiColumnHeader.state;
            tab.DropUnknownChips(controller.Catalogue.Chips);
            headerSearching = tab.ShowsResults();
            shownCatalogueVersion = controller.Catalogue.Version;
            shownSettingsVersion = controller.Settings.Version;
            followedMoves = controller.Moves.Count;
            ApplyState(false);
        }

        /// <summary>
        /// The tab follows every move Unity reported since it last looked (this window's own, another window's, an undo or redo, Unity's
        /// Project window): the one path by which moves reach the tab. Before anything reads the tab against the catalogue, which follows
        /// a move as Unity reports it
        /// </summary>
        private void FollowMoves()
        {
            var moves = controller.Moves;
            for (; followedMoves < moves.Count; followedMoves++)
            {
                var (from, to) = moves[followedMoves];
                tab.Remap(from, to);
            }
        }

        /// <summary>
        /// Closing the window and an assembly reload: the pane's inspector editors go, this window's creation is cancelled and its picker
        /// closes
        /// </summary>
        private void OnDisable()
        {
            detailPane.Dispose();
            if (controller != null && ReferenceEquals(UnityAssetCreateMenuHackApi.Owner, this)) controller.FinishCreate(null);
            if (moveDialog != null) moveDialog.Close();
        }

        /// <summary>
        /// Shows the tab in the tree, the Places rail and the tab title, running the search when there is one, or with chips and no query
        /// (outside Flat) the chips' filter of the asset tree and the rail: after a zoom, a history step, a search change, a catalogue
        /// rebuild, a selection from the rail, or for a new window. <paramref name="reveal"/> opens the selection's folders and scrolls to
        /// it
        /// </summary>
        private void ApplyState(bool reveal)
        {
            FollowMoves();
            var catalogue = controller.Catalogue;
            if (!catalogue.IndexOfPath.ContainsKey(tab.ZoomRoot)) tab.ZoomRoot = "Assets";
            tab.DropUnknownChips(catalogue.Chips);
            var zoomName = tab.ZoomRoot.Substring(tab.ZoomRoot.LastIndexOf('/') + 1);
            unusedOn = false;
            railRows.Clear();
            if (!tab.IsSearching())
            {
                tree.Show(tab, null, null, reveal);
                MultiBrowserSearch.AddRailRows(catalogue, controller.Settings.Pinned, controller.Settings.Recent, tab.ZoomRoot, null, railRows);
                treeItems = catalogue.CountShown(tree.ZoomIndex, tab.HideThirdParty);
                titleContent = new GUIContent(zoomName, EditorGUIUtility.IconContent("Folder Icon").image);
                return;
            }

            chipsOn.Clear();
            MultiBrowserSearch.ChipsOn(catalogue, tab.ActiveChips, chipsOn);
            var results = tab.ShowsResults();
            var input = new MultiBrowserSearchInput
            {
                Text = tab.Query, Fuzzy = tab.Fuzzy, MatchCase = tab.MatchCase, ScopeRoot = results && tab.WholeProject ? "Assets" : tab.ZoomRoot,
                Chips = chipsOn, HideThirdParty = tab.HideThirdParty, Flat = tab.FlatResults()
            };
            if (results) MultiBrowserSearch.Run(catalogue, input, search);
            else MultiBrowserSearch.FilterTree(catalogue, input, search);
            unusedOn = search.UnusedOn;
            shownUsagesVersion = catalogue.UsagesVersion;
            tree.Show(tab, results ? search : null, results ? null : search, reveal);
            MultiBrowserSearch.AddRailRows(catalogue, controller.Settings.Pinned, controller.Settings.Recent, tab.ZoomRoot, results ? null : search, railRows);

            // Footer: the hits and the folders they are in; the Unused chip's wait for the usages cache
            searchFooter = $"{search.Hits} {(search.Hits == 1 ? "hit" : "hits")} in {search.HitFolders} {(search.HitFolders == 1 ? "folder" : "folders")}";
            if (unusedOn && search.UsagesState != MultiBrowserAssetUsagesCache.State.Ready)
                searchFooter += search.UsagesState == MultiBrowserAssetUsagesCache.State.Building
                    ? $" · Unused waits for the usages cache, building {search.UsagesProgress * 100:0}%"
                    : " · Unused waits for the usages cache";
            var searchName = string.IsNullOrWhiteSpace(tab.Query) ? string.Join(", ", tab.ActiveChips) : tab.Query.Trim();
            titleContent = new GUIContent("Search: " + searchName, EditorGUIUtility.IconContent("Search Icon").image);
        }

        private void Update()
        {
            // The host can hand out a new controller
            var found = MultiBrowserHost.Find?.Invoke();
            if (!ReferenceEquals(found, controller))
            {
                Connect(found);
                Repaint();
            }

            if (controller == null) return;
            FollowMoves();

            // The window reloads its tree in its next Layout once a catalogue rebuild is swapped in or a move followed in place, after a
            // pin or recent change by any window, and with the Unused chip on when the usages move
            var catalogue = controller.Catalogue;
            if (shownCatalogueVersion != catalogue.Version || shownSettingsVersion != controller.Settings.Version || unusedOn && shownUsagesVersion != catalogue.UsagesVersion)
                Repaint();

            // The Unused chip says how far the usages cache is until it is Ready; the cache moves its version per percent
            if (unusedChipVersion != catalogue.UsagesVersion)
            {
                unusedChipVersion = catalogue.UsagesVersion;
                var label = MultiBrowserSearch.UnusedChip.Label;
                unusedChip.text = catalogue.UsagesState switch
                {
                    MultiBrowserAssetUsagesCache.State.Ready => label,
                    MultiBrowserAssetUsagesCache.State.Building => $"{label} · building {catalogue.UsagesProgress * 100:0}%",
                    MultiBrowserAssetUsagesCache.State.Stale => $"{label} · cache out of date",
                    _ => $"{label} · cache not built"
                };
                unusedChip.tooltip = catalogue.UsagesState == MultiBrowserAssetUsagesCache.State.Ready
                    ? "Files no other file mentions, the configuration does not use and nothing keeps used"
                    : "Filters once the usages cache is ready";
                Repaint();
            }

            // This window's creation from a template window: once the user picks a template there, it is named here
            string naming = null;
            if (ReferenceEquals(UnityAssetCreateMenuHackApi.Owner, this) && UnityAssetCreateMenuHackApi.State == UnityAssetCreateMenuHackState.Armed && controller.PollCreate())
                naming = controller.CreateFolder;

            // The Move to… picker answered: Submit re-issues the stored Move with the picked folder. A closed window is null by Unity's ==,
            // its answer is still there
            if (!ReferenceEquals(moveDialog, null) && moveDialog.Result != MultiBrowserImguiDialogResult.None)
            {
                pendingMove.Path = moveDialog.Folder;
                if (moveDialog.Result == MultiBrowserImguiDialogResult.Submit) actions.Add(pendingMove);
                moveDialog = null;
            }

            // Duplicate's copies came with a catalogue swap: the drain selects them
            var copiesArrived = copies.Count > 0 && copies.Exists(catalogue.IndexOfPath.ContainsKey);
            if (actions.Count > 0 || reshow || naming != null || copiesArrived)
            {
                RunActions(naming);
                Repaint();
            }

            // The detail pane, while it is on: the focused row, or with none the zoom root. Described again when the asset changes or the
            // catalogue, the usages or the LFS answers move. From the tab, not the tree: the tree takes a rebuilt catalogue in the next Layout
            if (!state.ShowDetails) return;
            var shown = catalogue.IndexOfPath.TryGetValue(tab.Focused, out var focused) ? focused :
                catalogue.IndexOfPath.TryGetValue(tab.ZoomRoot, out var zoom) ? zoom : 0;
            if (shown == detailEntry && catalogue.Version == detailCatalogueVersion && catalogue.UsagesVersion == detailUsagesVersion &&
                controller.Lfs.Version == detailLfsVersion && tab.HideThirdParty == detailHideThirdParty)
                return;
            detailEntry = shown;
            detailCatalogueVersion = catalogue.Version;
            detailUsagesVersion = catalogue.UsagesVersion;
            detailLfsVersion = controller.Lfs.Version;
            detailHideThirdParty = tab.HideThirdParty;
            controller.Describe(shown, details, tab.HideThirdParty);
            described++;
            Repaint();
        }

        /// <summary>
        /// The one place that acts on the actions OnGUI added, in order, then shows the tab when it changed. Runs in Update, outside any
        /// IMGUI event. <paramref name="naming"/>: the folder a template window's creation is named in, null = none
        /// </summary>
        private void RunActions(string naming)
        {
            var show = reshow;
            reshow = false;

            // A chip a swapped catalogue no longer has makes no search, dropped before anything here asks whether the tab searches: the
            // tree takes the catalogue only in the next Layout, and a stale chip would cost the header its sort for one drain, then
            // count as leaving a search in the next
            tab.DropUnknownChips(controller.Catalogue.Chips);

            // A reference row's asset, moved assets or copies are selected and revealed (stepped: its history step is taken already;
            // keepZoom: the zoom root moved with the moved assets and stays). A rename from the rail opens its field once the tree
            // shows the asset
            var revealed = false;
            var stepped = false;
            var keepZoom = false;
            List<string> select = null;
            string renameInTree = null;

            // The batch leaves the list before it runs, so actions added from here on (a naming row that finds no folder) go to the next
            // drain; an action that throws is logged and the next one runs
            running.Clear();
            running.AddRange(actions);
            actions.Clear();
            foreach (var a in running)
            {
                try
                {
                    switch (a.Kind)
                    {
                        case MultiBrowserImguiActionKind.Select:
                        {
                            // A click shows in the detail pane only; with Follow Selection Unity's Selection follows it too, the last clicked
                            // row as the active object: set alone first, then first in the set, which keeps it active
                            tab.Selected = a.Paths;
                            tab.Focused = a.Path;
                            if (tab.UnitySelection == MultiBrowserUnitySelection.Off) break;
                            var focusedAsset = AssetDatabase.LoadMainAssetAtPath(a.Path);
                            var objects = new List<UnityEngine.Object>(a.Paths.Count);
                            if (focusedAsset != null) objects.Add(focusedAsset);
                            foreach (var path in a.Paths)
                            {
                                var asset = path == a.Path ? null : AssetDatabase.LoadMainAssetAtPath(path);
                                if (asset != null) objects.Add(asset);
                            }

                            if (focusedAsset != null) Selection.activeObject = focusedAsset;
                            Selection.objects = objects.ToArray();
                            break;
                        }
                        case MultiBrowserImguiActionKind.SelectPlace:
                            // As a click in the tree on that asset alone; the tree selects it where it shows it
                            tab.Selected = new List<string> { a.Path };
                            tab.Focused = a.Path;
                            if (tab.UnitySelection != MultiBrowserUnitySelection.Off) Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(a.Path);
                            show = true;
                            break;
                        case MultiBrowserImguiActionKind.RevealRename:
                            tab.Query = "";
                            tab.ActiveChips.Clear();
                            tab.Selected = new List<string> { a.Path };
                            tab.Focused = a.Path;
                            renameInTree = a.Path;
                            show = true;
                            break;
                        case MultiBrowserImguiActionKind.Zoom:
                            show |= tab.Zoom(a.Path);
                            break;
                        case MultiBrowserImguiActionKind.Reveal:
                            // A history step for the place left; the zoom root widens to the asset below, without a second step
                            if (!tab.Reveal(a.Path)) break;
                            revealed = true;
                            stepped = true;
                            show = true;
                            break;
                        case MultiBrowserImguiActionKind.FindReferences:
                            // The asset alone in the detail pane, its Used by open
                            tab.Selected = new List<string> { a.Path };
                            tab.Focused = a.Path;
                            state.ShowDetails = true;
                            revealUsedBy = true;
                            show = true;
                            break;
                        case MultiBrowserImguiActionKind.Open:
                        {
                            // Assets without an open action show in the Inspector instead; either way the asset is recent
                            var asset = AssetDatabase.LoadMainAssetAtPath(a.Path);
                            if (asset != null && !AssetDatabase.OpenAsset(asset)) Selection.activeObject = asset;
                            if (asset != null) controller.Settings.MarkRecent(a.Path);
                            break;
                        }
                        case MultiBrowserImguiActionKind.OpenInNewTab:
                        {
                            var window = CreateWindow<MultiBrowserImguiWindow>(typeof(MultiBrowserImguiWindow));
                            if (window.controller == null) break;
                            window.tab.ZoomRoot = a.Path;
                            window.ApplyState(false);
                            break;
                        }
                        case MultiBrowserImguiActionKind.Move:
                        {
                            // The tab follows the moves Unity reported; the catalogue has the new paths. The assets that moved become the
                            // selection (below), a refused one (the controller gives its old path back) is left out
                            var moved = new List<string>(a.Paths.Count);
                            controller.Move(a.Paths, a.Path, moved);
                            FollowMoves();
                            var done = new List<string>(moved.Count);
                            for (var i = 0; i < moved.Count; i++)
                            {
                                if (moved[i] == a.Paths[i]) continue;
                                done.Add(moved[i]);
                                keepZoom |= MultiBrowserPaths.IsOrInside(tab.ZoomRoot, moved[i]);
                            }

                            if (done.Count > 0) select = done;
                            break;
                        }
                        case MultiBrowserImguiActionKind.MoveTo:
                        {
                            // The picker answers in a later Update
                            if (moveDialog != null) moveDialog.Close();
                            var what = a.Paths.Count == 1 ? a.Paths[0].Substring(a.Paths[0].LastIndexOf('/') + 1) : $"{a.Paths.Count} assets";
                            pendingMove = new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.Move, Paths = a.Paths };
                            moveDialog = MultiBrowserImguiMoveDialog.Open(position, $"Move {what} to…", controller.Catalogue, tab.HideThirdParty, a.Paths);
                            break;
                        }
                        case MultiBrowserImguiActionKind.Rename:
                            // The tab follows the rename Unity reported: a selected asset stays selected, an expanded folder expanded
                            controller.Rename(a.Path, a.Name);
                            FollowMoves();
                            break;
                        case MultiBrowserImguiActionKind.Delete:
                        {
                            // Into the OS trash after a confirm; the deleted ones leave the tab, what could not be deleted stays selected
                            var message = a.Paths.Count == 1 ? $"Delete {a.Paths[0]}?" : $"Delete {a.Paths.Count} assets?";
                            if (!EditorUtility.DisplayDialog("Delete assets", message + "\n\nThey go to the trash.", "Delete", "Cancel")) break;
                            var failed = new List<string>();
                            controller.Delete(a.Paths, failed);
                            foreach (var path in a.Paths)
                                if (!failed.Contains(path))
                                    tab.Remap(path, null);
                            tab.Selected = failed;
                            break;
                        }
                        case MultiBrowserImguiActionKind.Duplicate:
                        {
                            // The copies become the selection once the catalogue has them (below)
                            copies.Clear();
                            controller.Duplicate(a.Paths, null, copies);
                            copiesReplace.Clear();
                            copiesReplace.AddRange(tab.Selected);
                            break;
                        }
                        case MultiBrowserImguiActionKind.Create:
                            // Unity's menu item for this window; one that waits for its name is named below, a template window's creation
                            // comes back through PollCreate in a later Update
                            controller.StartCreate(a.MenuPath, a.Path, this);
                            if (ReferenceEquals(UnityAssetCreateMenuHackApi.Owner, this) && UnityAssetCreateMenuHackApi.State == UnityAssetCreateMenuHackState.Naming)
                                naming = a.Path;
                            break;
                        case MultiBrowserImguiActionKind.FinishCreate:
                        {
                            // The end gives Unity's Selection back as it was at the Create; with Follow Selection the new asset is selected
                            // there too. A newer creation (any window) has cancelled this one already
                            if (!ReferenceEquals(UnityAssetCreateMenuHackApi.Owner, this)) break;
                            var created = controller.FinishCreate(a.Name);
                            if (created == null) break;
                            tab.Selected = new List<string> { created };
                            tab.Focused = created;
                            if (tab.UnitySelection != MultiBrowserUnitySelection.Off) Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(created);
                            break;
                        }
                        case MultiBrowserImguiActionKind.TogglePins:
                            controller.Settings.TogglePins(a.Paths);
                            break;
                        case MultiBrowserImguiActionKind.MarkRecent:
                            controller.Settings.MarkRecent(a.Path);
                            break;
                        case MultiBrowserImguiActionKind.OpenInInspector:
                        {
                            // Unity's Inspector shows Selection; its menu item opens or focuses it
                            var asset = AssetDatabase.LoadMainAssetAtPath(a.Path);
                            if (asset != null) Selection.activeObject = asset;
                            EditorApplication.ExecuteMenuItem("Window/General/Inspector");
                            break;
                        }
                        case MultiBrowserImguiActionKind.CopyPath:
                            EditorGUIUtility.systemCopyBuffer = a.Path;
                            break;
                        case MultiBrowserImguiActionKind.ShowInExplorer:
                            EditorUtility.RevealInFinder(a.Path);
                            break;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }

            // Duplicate's copies, once a catalogue swap brought them (the controller copies without updating the catalogue): the ones it
            // has become the selection, unless the selection changed since the Duplicate
            var catalogue = controller.Catalogue;
            if (copies.Count > 0 && copies.Exists(catalogue.IndexOfPath.ContainsKey))
            {
                if (tab.Selected.Count == copiesReplace.Count && tab.Selected.TrueForAll(copiesReplace.Contains)) select = copies.FindAll(catalogue.IndexOfPath.ContainsKey);
                copies.Clear();
            }

            // Moved assets and copies are selected and revealed as a reference row's asset is: one history step with the zoom root's
            // widening, none when it is the single selection already
            if (select != null)
            {
                if (!keepZoom && tab.Reveal(select[0])) stepped = true;
                else tab.Select(select[0]);
                tab.Selected = select;
                revealed = true;
            }

            // A pending creation is named in a row of its folder: the folder is selected, open and out of a search
            if (naming != null)
            {
                tab.Query = "";
                tab.ActiveChips.Clear();
                tab.Selected = new List<string> { naming };
                tab.Focused = naming;
                if (!tab.Expanded.Contains(naming)) tab.Expanded.Add(naming);
                show = true;
            }

            // The pane shows the last clicked of the selected rows; a history step, a move or a deselect that drops it shows the last
            // selected one
            if (!tab.Selected.Contains(tab.Focused)) tab.Focused = tab.Selected.Count > 0 ? tab.Selected[tab.Selected.Count - 1] : "";

            // The search's rows start sorted by score (no header column) and give the sort back when they end; chips without a query
            // keep the asset tree and its sort
            var searching = tab.ShowsResults();
            var left = leftSearch;
            leftSearch = false;
            if (searching != headerSearching)
            {
                var header = tree.multiColumnHeader;
                if (searching)
                {
                    state.SortBeforeSearch = header.sortedColumnIndex;
                    header.sortedColumnIndex = -1;
                }
                else
                {
                    header.sortedColumnIndex = state.SortBeforeSearch;
                    left = true;
                }

                headerSearching = searching;
            }

            // Leaving the search (its rows, Esc, an emptied query) keeps its selection and reveals it, as does naming a creation, a
            // reference row's click, a move, copies or a rename from the rail: in the asset tree the zoom root widens until it holds the
            // first selected asset (or is it), unless it moved with the moved assets
            var reveal = left || naming != null || revealed || renameInTree != null;
            if (reveal && !searching && !keepZoom && tab.Selected.Count > 0) tab.ZoomOutToShow(tab.Selected[0], !stepped);

            if (show || reveal) ApplyState(reveal);

            // The rail's rename, in the tree's row of the asset
            if (renameInTree != null && controller.Catalogue.IndexOfPath.TryGetValue(renameInTree, out var renameEntry))
            {
                tree.Rename(renameEntry);
                Focus();
            }

            // The naming row, with the keys in this window (a template window had them)
            if (naming == null) return;
            tree.BeginNaming(naming, UnityAssetCreateMenuHackApi.DefaultName);
            Focus();
        }

        private void OnGUI()
        {
            if (controller == null)
            {
                GUILayout.Label("Editor services not ready", EditorStyles.centeredGreyMiniLabel, GUILayout.ExpandHeight(true));
                return;
            }

            var e = Event.current;
            var catalogue = controller.Catalogue;

            // The tree's row ids are entry indices: a rebuilt catalogue (with its chips; or new settings: the rail's rows; with the Unused
            // chip on, moved usages) is shown before anything reads them, in the Layout every event starts with
            if (e.type == EventType.Layout && (shownCatalogueVersion != catalogue.Version || shownSettingsVersion != controller.Settings.Version ||
                                               unusedOn && shownUsagesVersion != catalogue.UsagesVersion))
            {
                shownCatalogueVersion = catalogue.Version;
                shownSettingsVersion = controller.Settings.Version;
                ApplyState(false);
            }

            var searching = tab.IsSearching();
            var renaming = tree.Renaming;
            var treeFocused = tree.HasFocus() && !renaming;
            var railFocused = rail.HasFocus() && !renaming;

            // Assets itself is never renamed, moved, duplicated or deleted: a selection of nothing else turns those keys off
            var editable = tab.Selected.Exists(MultiBrowserController.CanChange);

            // Keys and mouse buttons: decided here and nowhere else, before the search field, the rail, the tree and the pane see the
            // event. In this order:
            // 1. Mouse buttons 4/5, Alt+Left / Alt+Right: back / forward. Alt+. / Alt+, : zoom into the first selected folder / out to
            //    the parent. Alt+Ctrl+M: Move to… for the selection. Ctrl+' : zoom to Assets. With any focus: none of them is a text key.
            //    Alt+C: Match case, from the search field or outside any other text field
            // 2. With the rail focused (a click gives it the keys): Esc or Tab go back to the tree
            // 3. Esc with the search field or the tree focused: leaves the search, keeping the selection
            // 4. With the tree focused: Enter opens a file / zooms into a folder, F2 renames, Ctrl+Space folds the folder, Ctrl+Down /
            //    Ctrl+Up expand / collapse the folders at its level; Unity's Edit menu turns Del, Ctrl+D and F2 into the commands Delete
            //    or SoftDelete, Duplicate and Rename for the focused window. Typed letters stay with Unity (its tool shortcuts W, E, R): no
            //    type-to-search
            // 5. Anything else goes on: a focused text field (the search field, a rename, a field in the pane) gets its text keys; the
            //    tree its own keys: Up/Down, Right/Left expand-collapse / parent, Shift and Ctrl multi-select, Home/End, PageUp/Down; the
            //    rail its own: Up/Down, Enter
            // While the tree's rename field is open (F2, a creation's naming row) 2, 3 and 4 are off: the focus checks above do not see the
            // field, which needs Esc, Enter, Del and the typed text
            // Ctrl+K (search) and Ctrl+P (pin) are window shortcuts, SearchShortcut and PinShortcut: the ShortcutManager runs them before
            // OnGUI and they win over Unity's global Ctrl+K (Search) and Ctrl+P (Play) while this window has focus, also from a text
            // field. Ctrl+F is the search field's own Find command
            if (e.type == EventType.MouseDown && (e.button == 3 || e.button == 4))
            {
                reshow |= e.button == 3 ? tab.Back() : tab.Forward();
                e.Use();
            }
            else if (e.type == EventType.KeyDown && e.alt)
            {
                switch (e.keyCode)
                {
                    case KeyCode.LeftArrow:
                        reshow |= tab.Back();
                        e.Use();
                        break;
                    case KeyCode.RightArrow:
                        reshow |= tab.Forward();
                        e.Use();
                        break;
                    case KeyCode.Period:
                        // Into the first selected folder
                        foreach (var id in tree.GetSelection())
                        {
                            var entry = tree.EntryOf(id);
                            if (entry < 0 || !catalogue.Entries[entry].IsFolder) continue;
                            reshow |= tab.Zoom(catalogue.Entries[entry].Path);
                            break;
                        }

                        e.Use();
                        break;
                    case KeyCode.Comma:
                    {
                        var slash = tab.ZoomRoot.LastIndexOf('/');
                        if (slash > 0) reshow |= tab.Zoom(tab.ZoomRoot.Substring(0, slash));
                        e.Use();
                        break;
                    }
                    case KeyCode.C when !renaming && (!EditorGUIUtility.editingTextField || searchField.HasFocus()):
                        tab.MatchCase = !tab.MatchCase;
                        reshow = true;
                        e.Use();
                        break;
                    case KeyCode.None when e.character is 'c' or 'C' && !renaming && (!EditorGUIUtility.editingTextField || searchField.HasFocus()):
                        // Alt+C's character half: the search field types no 'c'
                        e.Use();
                        break;
                    case KeyCode.M when EditorGUI.actionKey:
                        if (editable) actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.MoveTo, Paths = new List<string>(tab.Selected) });
                        e.Use();
                        break;
                }
            }
            else if (e.type == EventType.KeyDown && EditorGUI.actionKey && e.keyCode == KeyCode.Quote)
            {
                reshow |= tab.Zoom("Assets");
                e.Use();
            }
            else if (railFocused && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Escape || e.keyCode == KeyCode.Tab && !e.shift && !EditorGUI.actionKey))
            {
                tree.SetFocus();
                e.Use();
            }
            else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && (tab.Query.Length > 0 || tab.ActiveChips.Count > 0) && !renaming &&
                     (searchField.HasFocus() || treeFocused || GUIUtility.keyboardControl == 0))
            {
                tab.LeaveSearch(false);
                leftSearch = true;
                reshow = true;
                tree.SetFocus();
                e.Use();
            }
            else if (treeFocused && e.type == EventType.KeyDown && (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter || e.keyCode == KeyCode.F2 && editable ||
                                                                    EditorGUI.actionKey && e.keyCode is KeyCode.Space or KeyCode.DownArrow or KeyCode.UpArrow))
            {
                tree.ActOnFocusedRow(e.keyCode switch
                {
                    KeyCode.F2 => MultiBrowserImguiRowAction.Rename,
                    KeyCode.Space => MultiBrowserImguiRowAction.ToggleExpand,
                    KeyCode.DownArrow => MultiBrowserImguiRowAction.ExpandSiblings,
                    KeyCode.UpArrow => MultiBrowserImguiRowAction.CollapseSiblings,
                    _ => MultiBrowserImguiRowAction.Activate
                });
                e.Use();
            }
            else if (treeFocused && editable && (e.type == EventType.ValidateCommand || e.type == EventType.ExecuteCommand) &&
                     e.commandName is "Delete" or "SoftDelete" or "Duplicate" or "Rename")
            {
                // A used ValidateCommand enables the Edit menu item, which then sends the ExecuteCommand
                if (e.type == EventType.ExecuteCommand && e.commandName == "Rename") tree.ActOnFocusedRow(MultiBrowserImguiRowAction.Rename);
                else if (e.type == EventType.ExecuteCommand)
                    actions.Add(new MultiBrowserImguiAction
                    {
                        Kind = e.commandName == "Duplicate" ? MultiBrowserImguiActionKind.Duplicate : MultiBrowserImguiActionKind.Delete, Paths = new List<string>(tab.Selected)
                    });
                e.Use();
            }

            if (crumbStyle == null)
            {
                crumbStyle = new GUIStyle(EditorStyles.toolbarButton) { normal = { background = null }, padding = new RectOffset(3, 3, 0, 0) };
                crumbCurrentStyle = new GUIStyle(crumbStyle) { fontStyle = FontStyle.Bold };
                footerStyle = new GUIStyle(EditorStyles.miniLabel)
                    { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 8, 0, 0), clipping = TextClipping.Ellipsis, wordWrap = false };
            }

            if (crumbsFor != tab.ZoomRoot)
            {
                crumbsFor = tab.ZoomRoot;
                crumbs = tab.ZoomRoot.Split('/');
                scopeLabels = new[] { crumbs[crumbs.Length - 1], "Whole project" };
            }

            // Toolbar: back, forward, the zoom root's breadcrumb (a segment zooms out to it), then search, scope, layout and fuzzy. Each
            // changes the tab here; Update shows it
            var barHeight = EditorStyles.toolbar.fixedHeight;
            GUILayout.BeginArea(new Rect(0, 0, position.width, barHeight));
            GUILayout.BeginHorizontal(EditorStyles.toolbar);
            using (new EditorGUI.DisabledScope(tab.HistoryIndex <= 0))
                if (GUILayout.Button(backContent, EditorStyles.toolbarButton, GUILayout.Width(24)))
                    reshow |= tab.Back();
            using (new EditorGUI.DisabledScope(tab.HistoryIndex >= tab.History.Count - 1))
                if (GUILayout.Button(forwardContent, EditorStyles.toolbarButton, GUILayout.Width(24)))
                    reshow |= tab.Forward();
            GUILayout.Space(6);
            for (var i = 0; i < crumbs.Length; i++)
            {
                if (i > 0) GUILayout.Label("›", crumbStyle, GUILayout.ExpandWidth(false));
                var current = i == crumbs.Length - 1;
                if (GUILayout.Button(crumbs[i], current ? crumbCurrentStyle : crumbStyle, GUILayout.ExpandWidth(false)) && !current)
                    reshow |= tab.Zoom(string.Join("/", crumbs, 0, i + 1));
            }

            GUILayout.FlexibleSpace();
            // Emptying the query by editing ends the search as Esc does; the chips stay
            var typed = searchField.OnToolbarGUI(tab.Query, GUILayout.MaxWidth(300));
            if (typed != tab.Query)
            {
                if (string.IsNullOrWhiteSpace(typed) && !string.IsNullOrWhiteSpace(tab.Query))
                {
                    tab.LeaveSearch(true);
                    leftSearch = true;
                }
                else tab.Query = typed;
                reshow = true;
            }

            var scope = tab.WholeProject ? 1 : 0;
            if (GUILayout.Toolbar(scope, scopeLabels, EditorStyles.toolbarButton, GUI.ToolbarButtonSize.FitToContents) != scope)
            {
                tab.WholeProject = !tab.WholeProject;
                reshow = true;
            }

            // Tree | Flat sets the shared view Tree or List; List and Grid (the UITK window's) read as Flat
            var layout = tab.FlatResults() ? 1 : 0;
            var pickedLayout = GUILayout.Toolbar(layout, layoutLabels, EditorStyles.toolbarButton, GUI.ToolbarButtonSize.FitToContents);
            if (pickedLayout != layout)
            {
                tab.View = pickedLayout == 1 ? MultiBrowserView.List : MultiBrowserView.Tree;
                reshow = true;
            }

            if (GUILayout.Toggle(tab.Fuzzy, "Fuzzy", EditorStyles.toolbarButton) != tab.Fuzzy)
            {
                tab.Fuzzy = !tab.Fuzzy;
                reshow = true;
            }

            matchCaseContent.tooltip = tab.MatchCase ? "Match case: on (Alt+C)" : "Match case: off (Alt+C)";
            if (GUILayout.Toggle(tab.MatchCase, matchCaseContent, EditorStyles.toolbarButton) != tab.MatchCase)
            {
                tab.MatchCase = !tab.MatchCase;
                reshow = true;
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            // Chip bar: the catalogue's chips (several kind chips on = any of them, and the query; Unused on top of them), then Hide
            // third-party. The Unused chip is dimmed with the cache's progress until the usages cache is Ready; on meanwhile, it filters
            // once it is. A chip that does not fit its row starts the next one; Hide third-party ends the last row, or takes its own
            var chips = catalogue.Chips;
            var chipStyle = EditorStyles.toolbarButton;
            var rowRoom = position.width - EditorStyles.toolbar.padding.horizontal;
            chipRowStarts.Clear();
            chipRowStarts.Add(0);
            var rowUsed = 0f;
            for (var i = 0; i < chips.Count; i++)
            {
                chipContent.text = chips[i].Label;
                var chipWidth = chipStyle.CalcSize(chips[i].Unused ? unusedChip : chipContent).x + chipStyle.margin.horizontal;
                if (rowUsed > 0 && rowUsed + chipWidth > rowRoom)
                {
                    chipRowStarts.Add(i);
                    rowUsed = 0;
                }

                rowUsed += chipWidth;
            }

            var hideWidth = EditorStyles.toggle.CalcSize(hideThirdPartyContent).x + EditorStyles.toggle.margin.horizontal + 6;
            var chipRows = chipRowStarts.Count + (rowUsed > 0 && rowUsed + hideWidth > rowRoom ? 1 : 0);
            var contentColor = GUI.contentColor;
            for (var row = 0; row < chipRows; row++)
            {
                GUILayout.BeginArea(new Rect(0, barHeight * (row + 1), position.width, barHeight));
                GUILayout.BeginHorizontal(EditorStyles.toolbar);
                var first = row < chipRowStarts.Count ? chipRowStarts[row] : chips.Count;
                var end = row + 1 < chipRowStarts.Count ? chipRowStarts[row + 1] : chips.Count;
                for (var i = first; i < end; i++)
                {
                    var chip = chips[i];
                    var on = tab.ActiveChips.Contains(chip.Label);
                    var waits = chip.Unused && catalogue.UsagesState != MultiBrowserAssetUsagesCache.State.Ready;
                    chipContent.text = chip.Label;
                    if (waits) GUI.contentColor = MultiBrowserImguiStyles.DimColor;
                    var toggled = GUILayout.Toggle(on, chip.Unused ? unusedChip : chipContent, chipStyle) != on;
                    GUI.contentColor = contentColor;
                    if (!toggled) continue;
                    if (!tab.ActiveChips.Remove(chip.Label)) tab.ActiveChips.Add(chip.Label);
                    reshow = true;
                }

                if (row == chipRows - 1)
                {
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Toggle(tab.HideThirdParty, hideThirdPartyContent, EditorStyles.toggle) != tab.HideThirdParty)
                    {
                        tab.HideThirdParty = !tab.HideThirdParty;
                        reshow = true;
                    }
                }

                GUILayout.EndHorizontal();
                GUILayout.EndArea();
            }

            // Body: the Places rail, the tree, and right of a splitter the detail pane, when it is on and the window is wide enough for
            // all; the tree keeps the width its columns need, so the pane hides before the tree gets a horizontal scrollbar
            var bodyY = (1 + chipRows) * barHeight;
            var bodyHeight = Mathf.Max(0, position.height - bodyY - barHeight);
            var railData = new MultiBrowserImguiRail.Data { Catalogue = catalogue, Rows = railRows, Pinned = controller.Settings.Pinned, Focused = tab.Focused };
            rail.Render(new Rect(0, bodyY, MultiBrowserImguiRail.Width, bodyHeight), railData, actions);
            var bodyRect = new Rect(MultiBrowserImguiRail.Width, bodyY, position.width - MultiBrowserImguiRail.Width, bodyHeight);
            var minTreeWidth = tree.MinWidth();
            if (!state.ShowDetails || bodyRect.width < minTreeWidth + SplitterWidth + MinDetailWidth) tree.OnGUI(bodyRect);
            else
            {
                // The splitter's drag writes the width straight into the state: it is layout, nothing else reads it
                var maxDetailWidth = bodyRect.width - minTreeWidth - SplitterWidth;
                var detailWidth = Mathf.Clamp(state.DetailWidth, MinDetailWidth, maxDetailWidth);
                var splitRect = new Rect(position.width - detailWidth - SplitterWidth, bodyRect.y, SplitterWidth, bodyRect.height);
                var splitId = GUIUtility.GetControlID(FocusType.Passive);
                EditorGUIUtility.AddCursorRect(splitRect, MouseCursor.ResizeHorizontal);
                switch (e.GetTypeForControl(splitId))
                {
                    case EventType.MouseDown when e.button == 0 && splitRect.Contains(e.mousePosition):
                        GUIUtility.hotControl = splitId;
                        e.Use();
                        break;
                    case EventType.MouseDrag when GUIUtility.hotControl == splitId:
                        state.DetailWidth = Mathf.Clamp(position.width - e.mousePosition.x - SplitterWidth * 0.5f, MinDetailWidth, maxDetailWidth);
                        e.Use();
                        Repaint();
                        break;
                    case EventType.MouseUp when GUIUtility.hotControl == splitId:
                        GUIUtility.hotControl = 0;
                        e.Use();
                        break;
                    case EventType.Repaint:
                        EditorGUI.DrawRect(new Rect(splitRect.x + SplitterWidth * 0.5f - 0.5f, splitRect.y, 1, splitRect.height), new Color32(0x16, 0x16, 0x16, 255));
                        break;
                }

                tree.OnGUI(new Rect(bodyRect.x, bodyRect.y, splitRect.x - bodyRect.x, bodyRect.height));

                // The pane shows the entry Update described; nothing before the first Update
                if (detailEntry >= 0)
                {
                    var pane = new MultiBrowserImguiDetailPane.Data
                    {
                        Catalogue = catalogue, CatalogueVersion = catalogue.Version, Details = details, Described = described, SelectedCount = tab.Selected.Count,
                        RevealUsedBy = revealUsedBy, InlineInspector = inlineInspector
                    };
                    if (detailPane.Draw(new Rect(splitRect.xMax, bodyRect.y, detailWidth, bodyRect.height), pane, actions)) Repaint();
                    revealUsedBy = false;
                }
            }

            // Right-click in the tree: the menu for the clicked row, with the rest of the selection when the row is part of it, or on
            // empty space for the zoom root
            if (tree.ContextRequested)
            {
                var target = new MultiBrowserImguiContextMenu.Target { Folder = catalogue.Entries[tree.ZoomIndex].Path, Assets = new List<string>() };
                if (tree.ContextEntry >= 0)
                {
                    var clicked = catalogue.Entries[tree.ContextEntry];
                    target.Asset = clicked.Path;
                    target.IsFolder = clicked.IsFolder;
                    target.Folder = clicked.IsFolder ? clicked.Path : catalogue.Entries[clicked.Parent].Path;
                    foreach (var id in tree.GetSelection())
                    {
                        var selected = tree.EntryOf(id);
                        if (selected >= 0 && !target.Assets.Contains(catalogue.Entries[selected].Path)) target.Assets.Add(catalogue.Entries[selected].Path);
                    }

                    if (!target.Assets.Contains(clicked.Path))
                    {
                        target.Assets.Clear();
                        target.Assets.Add(clicked.Path);
                    }

                    target.Pinned = target.Assets.TrueForAll(controller.Settings.Pinned.Contains);
                }

                MultiBrowserImguiContextMenu.Show(target, () => tree.ActOnFocusedRow(MultiBrowserImguiRowAction.Rename), actions);
            }

            // Footer: the search's hits, or the item count of the zoom root's subtree and the selection count; the toggles on the right
            var footerRect = new Rect(0, position.height - barHeight, position.width, barHeight);
            if (e.type == EventType.Repaint) EditorStyles.toolbar.Draw(footerRect, false, false, false, false);
            var toggleRect = new Rect(footerRect.xMax - 8, footerRect.y, 0, footerRect.height);
            toggleRect.width = EditorStyles.toggle.CalcSize(followContent).x;
            toggleRect.x -= toggleRect.width;
            // Off or Browser -> Unity; Both ways (the UITK window's) reads as on
            var follows = tab.UnitySelection != MultiBrowserUnitySelection.Off;
            if (GUI.Toggle(toggleRect, follows, followContent, EditorStyles.toggle) != follows)
                tab.UnitySelection = follows ? MultiBrowserUnitySelection.Off : MultiBrowserUnitySelection.ToUnity;
            toggleRect.width = EditorStyles.toggle.CalcSize(detailsContent).x;
            toggleRect.x -= toggleRect.width + 12;
            state.ShowDetails = GUI.Toggle(toggleRect, state.ShowDetails, detailsContent, EditorStyles.toggle);

            // The text in the space left of the toggles, ellipsized where it does not fit. The selection count is the tab's: an asset
            // selected from the rail or outside the zoom root counts too
            if (e.type == EventType.Repaint)
            {
                footer.text = searching
                    ? searchFooter
                    : $"{treeItems} {(treeItems == 1 ? "item" : "items")} in {crumbs[crumbs.Length - 1]} · {tab.Selected.Count} selected";
                footerStyle.Draw(new Rect(0, footerRect.y, Mathf.Max(toggleRect.x - 4, 0), footerRect.height), footer, false, false, false, false);
            }
        }
    }
}
