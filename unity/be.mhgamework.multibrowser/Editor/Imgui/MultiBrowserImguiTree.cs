using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// What a key does to the tree's focused row (the last clicked one)
    /// </summary>
    public enum MultiBrowserImguiRowAction : byte
    {
        /// <summary>
        /// As a double-click: opens a file, zooms into a folder
        /// </summary>
        Activate,

        Rename,

        /// <summary>
        /// Folds or unfolds the folder
        /// </summary>
        ToggleExpand,

        /// <summary>
        /// Expands / collapses every folder at the row's level, the row's own included
        /// </summary>
        ExpandSiblings,

        CollapseSiblings
    }

    /// <summary>
    /// The asset tree of one window: the catalogue's entries under the zoom root as virtualized rows with columns, folders first, sorted
    /// per folder by the header, without what chips without a query filter out; while searching, the search rows. Writes its expanded
    /// folders into the tab and reports the rest as actions. Row id = entry index in the catalogue; the naming row has a negative id
    /// </summary>
    internal sealed class MultiBrowserImguiTree : TreeView<int>
    {
        private enum Column { Name, Status, Type, Modified, Size, Path }

        /// <summary>
        /// The naming row's id, below the root's -1
        /// </summary>
        private const int NamingId = -2;

        /// <summary>
        /// Entry index of the zoom root: its children are the top rows
        /// </summary>
        public int ZoomIndex;

        /// <summary>
        /// A right-click in the last <see cref="OnGUI"/>, and the entry it was on (-1 = empty space or the naming row). The window reads it
        /// after the tree's draw and shows the context menu
        /// </summary>
        public bool ContextRequested;

        public int ContextEntry;

        /// <summary>
        /// A rename field (F2 or a creation's naming row) is open, from its BeginRename to its RenameEnded; Unity's TreeView has no public
        /// flag for it. The window's key block leaves every key to the field meanwhile
        /// </summary>
        public bool Renaming;

        private readonly MultiBrowserAssetCatalogue catalogue;
        private readonly List<MultiBrowserImguiAction> actions;
        private readonly List<TreeViewItem<int>> rows = new List<TreeViewItem<int>>();
        private readonly GUIContent content = new GUIContent();

        /// <summary>
        /// One row's badges for the Status column, and the tooltip of one of them
        /// </summary>
        private readonly List<MultiBrowserBadge> badges = new List<MultiBrowserBadge>();

        private readonly GUIContent badgeTip = new GUIContent();
        private readonly StringBuilder richLabel = new StringBuilder();
        private GUIStyle dimStyle;
        private GUIStyle richNameStyle;

        /// <summary>
        /// The tab shown, its expanded folders written back here, and the search result shown, null = the asset tree
        /// </summary>
        private MultiBrowserTabState tab;

        private MultiBrowserSearchOutput search;

        /// <summary>
        /// The asset tree's chip filter (<see cref="MultiBrowserSearch.FilterTree"/>), null = unfiltered: the tree keeps the entries with
        /// Matches
        /// </summary>
        private MultiBrowserSearchOutput filter;

        /// <summary>
        /// The tab's toggles at the Show: the window changes the tab before it shows it again
        /// </summary>
        private bool flat;

        private bool hideThirdParty;

        /// <summary>
        /// The folder that shows the naming row of a pending creation at its top, and the row's default name; null = none
        /// </summary>
        private string namingFolder;

        private string namingName;

        /// <param name="serializedColumns">The window's serialized header state (widths, visibility, sort), null or stale for a new
        /// window; read <c>multiColumnHeader.state</c> back to serialize it</param>
        public MultiBrowserImguiTree(MultiBrowserAssetCatalogue catalogue, MultiColumnHeaderState serializedColumns, List<MultiBrowserImguiAction> actions)
            : base(new TreeViewState<int>())
        {
            this.catalogue = catalogue;
            this.actions = actions;
            var columns = new MultiColumnHeaderState(new[]
            {
                new MultiColumnHeaderState.Column { headerContent = new GUIContent("Name"), width = 320, minWidth = 120, autoResize = true, allowToggleVisibility = false, sortedAscending = true },
                new MultiColumnHeaderState.Column { headerContent = new GUIContent("Status"), width = 64, minWidth = 40, autoResize = false, canSort = false },
                new MultiColumnHeaderState.Column { headerContent = new GUIContent("Type"), width = 90, minWidth = 50, autoResize = false, sortedAscending = true },
                new MultiColumnHeaderState.Column { headerContent = new GUIContent("Modified"), width = 120, minWidth = 60, autoResize = false, sortedAscending = true },
                new MultiColumnHeaderState.Column { headerContent = new GUIContent("Size"), width = 70, minWidth = 40, autoResize = false, sortedAscending = true },
                new MultiColumnHeaderState.Column { headerContent = new GUIContent("Path"), width = 280, minWidth = 80, autoResize = true, allowToggleVisibility = false, sortedAscending = true }
            }) { visibleColumns = new[] { 0, 1, 2, 3 }, sortedColumnIndex = (int)Column.Name };
            if (serializedColumns != null && MultiColumnHeaderState.CanOverwriteSerializedFields(serializedColumns, columns))
                MultiColumnHeaderState.OverwriteSerializedFields(serializedColumns, columns);

            multiColumnHeader = new MultiColumnHeader(columns);
            multiColumnHeader.sortingChanged += _ => Reload();
            columnIndexForTreeFoldouts = (int)Column.Name;
            showAlternatingRowBackgrounds = true;
            rowHeight = 20;
        }

        /// <summary>
        /// A tab: the rows under its zoom root with its expanded folders open, without what <paramref name="filter"/> (null = unfiltered)
        /// hides; or <paramref name="search"/>'s rows (null = not searching) as a tree or a flat list. The selected paths that have a row
        /// are selected; <paramref name="reveal"/> opens their folders and scrolls to them. For a zoom, a history step, a search change, a
        /// catalogue rebuild, a selection from the Places rail; paths the catalogue does not have are skipped
        /// </summary>
        public void Show(MultiBrowserTabState tab, MultiBrowserSearchOutput search, MultiBrowserSearchOutput filter, bool reveal)
        {
            ZoomIndex = catalogue.IndexOfPath.TryGetValue(tab.ZoomRoot, out var zoom) ? zoom : 0;
            this.tab = tab;
            this.search = search;
            this.filter = filter;
            flat = tab.FlatResults();
            hideThirdParty = tab.HideThirdParty;

            // The Path column shows in the flat list only, after Name
            var visible = new List<int>(multiColumnHeader.state.visibleColumns);
            visible.Remove((int)Column.Path);
            if (search != null && flat) visible.Insert(1, (int)Column.Path);
            multiColumnHeader.state.visibleColumns = visible.ToArray();

            var expandedIds = new List<int>(tab.Expanded.Count);
            foreach (var path in tab.Expanded)
                if (catalogue.IndexOfPath.TryGetValue(path, out var i))
                    expandedIds.Add(i);
            SetExpanded(expandedIds);
            Reload();

            // Searching: the selected paths among the rows; otherwise those below the zoom root that neither the chip filter nor Hide
            // third-party hides. A hidden one stays out of the tree's selection: no reveal opens its folders, no row menu takes it along
            var entries = catalogue.Entries;
            var end = entries[ZoomIndex].End;
            var hidesThirdParty = search == null && MultiBrowserSearch.HidesThirdParty(catalogue, ZoomIndex, hideThirdParty);
            var selectedIds = new List<int>(tab.Selected.Count);
            foreach (var path in tab.Selected)
            {
                if (!catalogue.IndexOfPath.TryGetValue(path, out var i)) continue;
                var shows = search == null && i > ZoomIndex && i < end && (filter == null || filter.Matches[i] > 0);
                shows &= !(hidesThirdParty && MultiBrowserSearch.InThirdParty(catalogue, i));

                if (search != null)
                    foreach (var row in rows)
                        if (row.id == i)
                        {
                            shows = true;
                            break;
                        }

                if (shows) selectedIds.Add(i);
            }

            SetSelection(selectedIds, reveal ? TreeViewSelectionOptions.RevealAndFrame : TreeViewSelectionOptions.None);
        }

        protected override TreeViewItem<int> BuildRoot() => new TreeViewItem<int>(-1, -1, "Root");

        /// <summary>
        /// The visible rows only: the zoom root's children, and the children of every expanded folder among them, depth-first. While
        /// searching: the search rows, the matched characters marked
        /// </summary>
        protected override IList<TreeViewItem<int>> BuildRows(TreeViewItem<int> root)
        {
            var entries = catalogue.Entries;
            var sortColumn = (Column)multiColumnHeader.sortedColumnIndex;
            var ascending = multiColumnHeader.sortedColumnIndex < 0 || multiColumnHeader.IsSortedAscending(multiColumnHeader.sortedColumnIndex);
            Comparison<int> compare = (a, b) =>
            {
                if (entries[a].IsFolder != entries[b].IsFolder) return entries[a].IsFolder ? -1 : 1;
                var c = 0;
                if (sortColumn == Column.Type)
                    c = string.CompareOrdinal(MultiBrowserAssetCatalogue.Kinds[(int)entries[a].Kind].Label, MultiBrowserAssetCatalogue.Kinds[(int)entries[b].Kind].Label);
                else if (sortColumn == Column.Modified) c = entries[a].Modified.CompareTo(entries[b].Modified);
                else if (sortColumn == Column.Size) c = entries[a].Size.CompareTo(entries[b].Size);
                else if (sortColumn == Column.Path) c = string.Compare(entries[entries[a].Parent].Path, entries[entries[b].Parent].Path, StringComparison.OrdinalIgnoreCase);
                if (c == 0) c = string.Compare(entries[a].Name, entries[b].Name, StringComparison.OrdinalIgnoreCase);
                return ascending ? c : -c;
            };

            rows.Clear();
            if (search != null)
            {
                // Labels as rich text, the matched characters of the name bold in the accent colour; built once per reload
                root.children = new List<TreeViewItem<int>>(search.Rows.Count);
                foreach (var row in search.Rows)
                {
                    var label = row.Label;
                    if (row.HighlightCount > 0)
                    {
                        richLabel.Clear();
                        var at = 0;
                        for (var h = row.HighlightStart; h < row.HighlightStart + row.HighlightCount; h++)
                        {
                            var run = search.Highlights[h];
                            var start = row.NameStart + run.Start;
                            if (start < at) continue;
                            richLabel.Append(row.Label, at, start - at).Append("<b><color=#f0b44c>").Append(row.Label, start, run.Length).Append("</color></b>");
                            at = start + run.Length;
                        }

                        richLabel.Append(row.Label, at, row.Label.Length - at);
                        label = richLabel.ToString();
                    }

                    var item = new TreeViewItem<int>(row.Entry, row.Depth, label) { parent = root };
                    root.children.Add(item);
                    rows.Add(item);
                }

                // The flat list by the header's column; with no column sorted it keeps the search's order, best score first
                if (flat && multiColumnHeader.sortedColumnIndex >= 0) rows.Sort((a, b) => compare(a.id, b.id));
                return rows;
            }

            // Depth-first without recursion. An opened folder pushes its sorted children in reverse, so they pop in order; the stack
            // holds the entries still to emit with the row item of their folder
            var zoomDepth = entries[ZoomIndex].Depth;
            var stack = new Stack<(int Entry, TreeViewItem<int> Folder)>();
            var children = new List<int>();
            var opened = root;
            var openedIndex = ZoomIndex;
            root.children = new List<TreeViewItem<int>>();
            while (true)
            {
                if (opened != null)
                {
                    children.Clear();
                    MultiBrowserSearch.AddChildren(catalogue, openedIndex, hideThirdParty, filter, children);
                    children.Sort(compare);
                    for (var k = children.Count - 1; k >= 0; k--) stack.Push((children[k], opened));

                    // A pending creation's naming row (entry -1) first in its folder
                    if (entries[openedIndex].Path == namingFolder) stack.Push((-1, opened));
                    opened = null;
                }

                if (stack.Count == 0) break;
                var (i, folder) = stack.Pop();
                if (i < 0)
                {
                    var naming = new TreeViewItem<int>(NamingId, folder.depth + 1, namingName) { parent = folder };
                    folder.children.Add(naming);
                    rows.Add(naming);
                    continue;
                }

                var entry = entries[i];
                var item = new TreeViewItem<int>(i, entry.Depth - zoomDepth - 1, entry.Name) { parent = folder };
                folder.children.Add(item);
                rows.Add(item);

                // A foldout only for a folder with something in it (or the naming row); a collapsed one gets Unity's placeholder child list
                if (!entry.IsFolder || entry.End == i + 1 && entry.Path != namingFolder) continue;
                if (!IsExpanded(i))
                {
                    item.children = CreateChildListForCollapsedParent();
                    continue;
                }

                item.children = new List<TreeViewItem<int>>();
                opened = item;
                openedIndex = i;
            }

            return rows;
        }

        /// <summary>
        /// The entry index a row shows; -1 for the root and the naming row
        /// </summary>
        public int EntryOf(int id) => id >= 0 && id < catalogue.Entries.Count ? id : -1;

        /// <summary>
        /// Needed with own BuildRows: the folders that contain <paramref name="id"/>, up to the zoom root; none for the naming row
        /// </summary>
        protected override IList<int> GetAncestors(int id)
        {
            var ancestors = new List<int>();
            if (id < 0) return ancestors;
            for (var p = catalogue.Entries[id].Parent; p >= 0 && p != ZoomIndex; p = catalogue.Entries[p].Parent) ancestors.Add(p);
            return ancestors;
        }

        /// <summary>
        /// Needed with own BuildRows (Alt+click on a foldout expands them all): the folder <paramref name="id"/> itself when it is not empty
        /// and every non-empty folder below it, as TreeView's own version includes the item
        /// </summary>
        protected override IList<int> GetDescendantsThatHaveChildren(int id)
        {
            var folders = new List<int>();
            if (id == -1) id = ZoomIndex;
            else if (id >= 0 && catalogue.Entries[id].IsFolder && catalogue.Entries[id].End > id + 1) folders.Add(id);
            if (id < 0) return folders;
            for (var i = id + 1; i < catalogue.Entries[id].End; i++)
                if (catalogue.Entries[i].IsFolder && catalogue.Entries[i].End > i + 1)
                    folders.Add(i);
            return folders;
        }

        protected override void SelectionChanged(IList<int> selectedIds)
        {
            // The naming row is no asset
            var paths = new List<string>(selectedIds.Count);
            foreach (var id in selectedIds)
            {
                var entry = EntryOf(id);
                if (entry >= 0) paths.Add(catalogue.Entries[entry].Path);
            }

            // The last clicked row (or the one the keys moved to) is the item the detail pane shows
            var clicked = EntryOf(state.lastClickedID);
            var focused = clicked >= 0 ? catalogue.Entries[clicked].Path : "";
            actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.Select, Path = focused, Paths = paths });
        }

        /// <summary>
        /// The expanded folders go into the tab as paths: they stay expanded across a catalogue rebuild and a reload
        /// </summary>
        protected override void ExpandedStateChanged()
        {
            var expandedIds = GetExpanded();
            var paths = new List<string>(expandedIds.Count);
            foreach (var id in expandedIds)
                if (id >= 0)
                    paths.Add(catalogue.Entries[id].Path);
            tab.Expanded = paths;
        }

        /// <summary>
        /// Double-click and Enter: a file opens, a folder becomes the zoom root
        /// </summary>
        protected override void DoubleClickedItem(int id)
        {
            var e = EntryOf(id);
            if (e < 0) return;
            var entry = catalogue.Entries[e];
            actions.Add(new MultiBrowserImguiAction { Kind = entry.IsFolder ? MultiBrowserImguiActionKind.Zoom : MultiBrowserImguiActionKind.Open, Path = entry.Path });
        }

        /// <summary>
        /// The window's keys on the last clicked row, when it is one of the rows shown
        /// </summary>
        public void ActOnFocusedRow(MultiBrowserImguiRowAction action)
        {
            TreeViewItem<int> item = null;
            foreach (var row in rows)
                if (row.id == state.lastClickedID)
                {
                    item = row;
                    break;
                }

            if (item == null) return;
            var e = EntryOf(item.id);
            switch (action)
            {
                case MultiBrowserImguiRowAction.Activate:
                    DoubleClickedItem(item.id);
                    break;
                case MultiBrowserImguiRowAction.Rename:
                    if (e >= 0) Rename(e);
                    break;
                case MultiBrowserImguiRowAction.ToggleExpand:
                    if (item.id >= 0 && item.hasChildren) SetExpanded(item.id, !IsExpanded(item.id));
                    break;
                case MultiBrowserImguiRowAction.ExpandSiblings:
                case MultiBrowserImguiRowAction.CollapseSiblings:
                {
                    // One change to the expanded set, so the tab gets one write
                    var expanded = new List<int>(GetExpanded());
                    foreach (var sibling in item.parent.children)
                    {
                        if (sibling.id < 0 || !sibling.hasChildren) continue;
                        expanded.Remove(sibling.id);
                        if (action == MultiBrowserImguiRowAction.ExpandSiblings) expanded.Add(sibling.id);
                    }

                    SetExpanded(expanded);
                    break;
                }
            }
        }

        /// <summary>
        /// Opens the rename field on <paramref name="entry"/>'s row, when the tree shows one: F2, and a rename the Places rail asks for
        /// after the tab revealed the asset (then outside the tree's draw). The field starts with the bare name, a file's without its
        /// extension (RenameAsset keeps it); RenameEnded reloads the label
        /// </summary>
        public void Rename(int entry)
        {
            // Rows a reveal just opened come with the next row build
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var row in rows)
                    if (row.id == entry)
                    {
                        var e = catalogue.Entries[entry];
                        row.displayName = e.IsFolder ? e.Name : System.IO.Path.GetFileNameWithoutExtension(e.Name);
                        Renaming = BeginRename(row);
                        return;
                    }

                Reload();
            }
        }

        /// <summary>
        /// A pending creation's naming row at the top of <paramref name="folder"/>, its field open on <paramref name="name"/>; the end of
        /// the rename adds FinishCreate with the name, null = cancelled. Call after Show has the folder open, outside a search, outside the
        /// tree's draw
        /// </summary>
        public void BeginNaming(string folder, string name)
        {
            namingFolder = folder;
            namingName = name;
            Reload();
            foreach (var row in rows)
                if (row.id == NamingId)
                {
                    FrameItem(NamingId);
                    Renaming = BeginRename(row);
                    return;
                }

            Debug.LogError($"Project Browser: no row for {folder} to name the new asset in, creation cancelled");
            namingFolder = null;
            Reload();
            actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.FinishCreate });
        }

        /// <summary>
        /// Only F2 renames (<see cref="ActOnFocusedRow"/>, BeginRename skips this check): no rename on a slow second click
        /// </summary>
        protected override bool CanRename(TreeViewItem<int> item) => false;

        protected override void RenameEnded(RenameEndedArgs args)
        {
            Renaming = false;

            // The name as typed, null on Escape; the controller trims it and refuses a blank one or one that is no file name
            var name = args.acceptedRename ? args.newName : null;

            // The naming row goes with its rename
            if (args.itemID == NamingId)
            {
                namingFolder = null;
                Reload();
                actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.FinishCreate, Name = name });
                return;
            }

            // An unchanged name, once trimmed, cancels too
            var e = EntryOf(args.itemID);
            Reload();
            if (name == null || e < 0 || name.Trim() == args.originalName) return;
            actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.Rename, Path = catalogue.Entries[e].Path, Name = name });
        }

        /// <summary>
        /// The narrowest width that shows the visible columns without a horizontal scrollbar: the autoResize ones (Name, Path) at their
        /// minimum, the others as wide as they are. In OnGUI only (reads the skin)
        /// </summary>
        public float MinWidth()
        {
            var columns = multiColumnHeader.state;
            var width = GUI.skin.verticalScrollbar.fixedWidth;
            foreach (var c in columns.visibleColumns) width += columns.columns[c].autoResize ? columns.columns[c].minWidth : columns.columns[c].width;
            return width;
        }

        /// <summary>
        /// The tree's draw for one event; a right-click in it sets <see cref="ContextRequested"/>
        /// </summary>
        public override void OnGUI(Rect rect)
        {
            ContextRequested = false;

            // Unity grows and shrinks the autoResize columns (Name, Path) with the tree, but a shrink stops at their minimum width and the
            // difference is lost: after a narrow moment, or with Path added, Status / Type / Modified end up behind a horizontal scrollbar,
            // and with Path removed a gap stays. Off the tree's width (its vertical scrollbar off), the autoResize columns fit it again; the
            // other widths stay as the user set them. Both directions fit to the same width, so they never undo each other
            var columns = multiColumnHeader.state;
            var available = rect.width - GUI.skin.verticalScrollbar.fixedWidth;
            var total = 0f;
            var shrinkable = 0f;
            var growable = false;
            foreach (var c in columns.visibleColumns)
            {
                var column = columns.columns[c];
                total += column.width;
                if (!column.autoResize) continue;
                shrinkable += column.width - column.minWidth;
                growable |= column.width < column.maxWidth;
            }

            if ((total > available + 0.5f && shrinkable >= 1) || (total < available - 0.5f && growable)) multiColumnHeader.ResizeToFit();
            base.OnGUI(rect);
        }

        /// <summary>
        /// Right-click on a row: Unity's tree has selected it already (keeping a selection it is part of)
        /// </summary>
        protected override void ContextClickedItem(int id)
        {
            ContextRequested = true;
            ContextEntry = EntryOf(id);
        }

        /// <summary>
        /// Right-click on empty space; the same event can come after <see cref="ContextClickedItem"/>, which wins
        /// </summary>
        protected override void ContextClicked()
        {
            if (ContextRequested) return;
            ContextRequested = true;
            ContextEntry = -1;
        }

        /// <summary>
        /// The naming row does not drag
        /// </summary>
        protected override bool CanStartDrag(CanStartDragArgs args)
        {
            foreach (var id in args.draggedItemIDs)
                if (EntryOf(id) < 0)
                    return false;
            return true;
        }

        /// <summary>
        /// Drag out: scene, hierarchy and object fields take the objects, loaded only now; folders and other windows take the paths
        /// </summary>
        protected override void SetupDragAndDrop(SetupDragAndDropArgs args)
        {
            var paths = new string[args.draggedItemIDs.Count];
            var objects = new List<UnityEngine.Object>(paths.Length);
            for (var k = 0; k < paths.Length; k++)
            {
                paths[k] = catalogue.Entries[EntryOf(args.draggedItemIDs[k])].Path;
                var asset = AssetDatabase.LoadMainAssetAtPath(paths[k]);
                if (asset != null) objects.Add(asset);
            }

            DragAndDrop.PrepareStartDrag();
            DragAndDrop.paths = paths;
            DragAndDrop.objectReferences = objects.ToArray();
            DragAndDrop.StartDrag(paths.Length == 1 ? catalogue.Entries[EntryOf(args.draggedItemIDs[0])].Name : $"{paths.Length} assets");
        }

        /// <summary>
        /// Drag in, drop-on: assets of this project dropped anywhere on a row move into it (a file: into its folder); the tree's between
        /// rows position counts as the row the pointer is over. Empty space = the zoom root, among search results none (their rows show
        /// no folder). Not onto the naming row. No copy and no Unity drop (Explorer files, Hierarchy objects): those are rejected
        /// </summary>
        protected override DragAndDropVisualMode HandleDragAndDrop(DragAndDropArgs args)
        {
            // Between rows Unity names only the level's parent; the event's pointer, in the rows' space here, names the row
            var target = search == null ? ZoomIndex : -1;
            if (args.dragAndDropPosition == DragAndDropPosition.UponItem) target = EntryOf(args.parentItem.id);
            else if (args.dragAndDropPosition == DragAndDropPosition.BetweenItems)
            {
                var y = Event.current.mousePosition.y;
                var shown = GetRows();
                GetFirstAndLastVisibleRows(out var first, out var last);
                for (var row = Math.Max(first, 0); row <= last && row < shown.Count; row++)
                {
                    var rect = GetRowRect(row);
                    if (y >= rect.yMin && y < rect.yMax) target = EntryOf(shown[row].id);
                }
            }

            var paths = DragAndDrop.paths ?? new string[0];
            var sceneObjects = false;
            foreach (var dragged in DragAndDrop.objectReferences)
                sceneObjects |= dragged != null && !EditorUtility.IsPersistent(dragged);
            if (catalogue.Drop(paths, sceneObjects, target, false, out var folder) != MultiBrowserDropAction.Move) return DragAndDropVisualMode.Rejected;

            if (args.performDrop)
                actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.Move, Path = catalogue.Entries[folder].Path, Paths = new List<string>(paths) });
            return DragAndDropVisualMode.Move;
        }

        protected override void RowGUI(RowGUIArgs args)
        {
            var e = Event.current;
            var entryIndex = EntryOf(args.item.id);
            if (dimStyle == null)
            {
                dimStyle = new GUIStyle(DefaultStyles.label) { normal = { textColor = MultiBrowserImguiStyles.DimColor } };
                richNameStyle = new GUIStyle(DefaultStyles.label) { richText = true };
            }

            // The naming row is only its rename field, which the tree draws over it
            if (entryIndex < 0) return;

            var entry = catalogue.Entries[entryIndex];

            // Middle click on a folder opens it in a new tab
            if (e.type == EventType.MouseDown && e.button == 2 && entry.IsFolder && args.rowRect.Contains(e.mousePosition))
            {
                actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.OpenInNewTab, Path = entry.Path });
                e.Use();
            }

            if (e.type != EventType.Repaint) return;

            for (var c = 0; c < args.GetNumVisibleColumns(); c++)
            {
                var rect = args.GetCellRect(c);
                CenterRectUsingSingleLineHeight(ref rect);
                var style = dimStyle;
                switch ((Column)args.GetColumn(c))
                {
                    case Column.Name:
                    {
                        // Folder icon or the kind's coloured tag, then the name
                        var x = rect.x + GetContentIndent(args.item);
                        if (entry.IsFolder) GUI.DrawTexture(new Rect(x + 3, rect.y + (rect.height - 16) * 0.5f, 16, 16), MultiBrowserImguiStyles.FolderIcon, ScaleMode.ScaleToFit);
                        else MultiBrowserImguiStyles.DrawKindTag(new Rect(x, rect.y + (rect.height - 14) * 0.5f, 24, 14), entry.Kind, MultiBrowserImguiStyles.Tag);

                        // The row's label: the name, or while searching a folder chain, with the matched characters as rich text
                        x += 28;
                        rect = new Rect(x, rect.y, rect.xMax - x, rect.height);
                        content.text = args.item.displayName;
                        style = search != null ? richNameStyle : DefaultStyles.label;
                        break;
                    }
                    case Column.Status:
                    {
                        // The badge icons, tinted, each with its tooltip; asked per visible row, no folder roll-up
                        badges.Clear();
                        catalogue.AddBadges(entryIndex, badges);
                        var x = rect.x + 2;
                        foreach (var badge in badges)
                        {
                            if (badge.Icon == null) continue;
                            var iconRect = new Rect(x, rect.y + (rect.height - 14) * 0.5f, 14, 14);
                            GUI.DrawTexture(iconRect, MultiBrowserImguiStyles.BadgeIcon(badge.Icon), ScaleMode.ScaleToFit, true, 0,
                                MultiBrowserImguiStyles.BadgeColors[(int)badge.Color], 0, 0);
                            badgeTip.tooltip = badge.Tooltip;
                            GUI.Label(iconRect, badgeTip, GUIStyle.none);
                            x += 16;
                        }

                        content.text = null;
                        break;
                    }
                    case Column.Path:
                        content.text = entry.Parent >= 0 ? catalogue.Entries[entry.Parent].Path : "";
                        break;
                    case Column.Type:
                        content.text = MultiBrowserAssetCatalogue.Kinds[(int)entry.Kind].Label;
                        break;
                    case Column.Modified:
                        content.text = entry.Modified == default ? "" : entry.Modified.ToString("dd MMM HH:mm");
                        break;
                    case Column.Size:
                        content.text = entry.IsFolder ? "" : MultiBrowserAssetCatalogue.SizeLabel(entry.Size);
                        break;
                    default:
                        content.text = null;
                        break;
                }

                if (!string.IsNullOrEmpty(content.text)) style.Draw(rect, content, false, false, args.selected, args.focused);
            }

            content.text = null;
        }
    }
}
