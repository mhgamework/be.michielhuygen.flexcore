using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// What a <see cref="MultiBrowserUitkRows.Bind"/> does with the scroll position of the shown view
    /// </summary>
    public enum MultiBrowserUitkScroll
    {
        /// <summary>
        /// The anchor row keeps its place on screen: the selected row when it is on screen, else the top row
        /// </summary>
        Keep,

        /// <summary>
        /// The top, or the selected row when it is in view
        /// </summary>
        Top,

        /// <summary>
        /// As Keep, then the selected row centred when it is off screen
        /// </summary>
        Reveal,

        /// <summary>
        /// The stored anchor Bind gets (the current history place's), else as Reveal
        /// </summary>
        Restore
    }

    /// <summary>
    /// The asset view's scroll policy (VIEW-8) for one bind of a view of fixed-height rows, shared by the tree, the list and the Grid: the
    /// scroll waits for the view's first layout, or after a dock change for a viewport other than the old dock's, then puts the anchor's
    /// row back or goes to the top, and centres the selected row where the policy says
    /// </summary>
    internal sealed class MultiBrowserUitkScrollKeeper
    {
        /// <summary>
        /// Set while <see cref="Apply"/> sets the scroll offset, so the scroller's change is not reported as the user's
        /// </summary>
        public bool Applying;

        /// <summary>
        /// The anchor a waiting scroll applies: until then the view's scroll offset means nothing, so it stands for the view's anchor
        /// </summary>
        public MultiBrowserScrollAnchor WaitingAnchor;

        private EventCallback<GeometryChangedEvent> waiting;

        /// <summary>
        /// The columns of the last bind, and the shown viewport from before a bind with the other columns (a dock change), null when
        /// none waits: until the viewport differs from it, the new dock has not laid out and a bind's scroll waits
        /// </summary>
        private bool boundNarrow;

        private Rect? staleViewport;

        /// <summary>
        /// A bind's scroll waits for a layout
        /// </summary>
        public bool Waiting() => waiting != null;

        /// <summary>
        /// Scrolls <paramref name="scrollView"/> (rows <paramref name="rowHeight"/> high) as <paramref name="scroll"/> says around
        /// <paramref name="anchor"/>, now or once the view has laid out. The row count, the anchor path's row (-1 = none) and the selected
        /// row (-1 = none) are read when the scroll applies, in that order; <paramref name="applied"/> gets the anchor once it has
        /// </summary>
        public void Apply(ScrollView scrollView, float rowHeight, bool narrow, MultiBrowserUitkScroll scroll, MultiBrowserScrollAnchor anchor, Func<int> rowCount,
            Func<string, int> rowOf, Func<int> selectedRow, Action<MultiBrowserScrollAnchor> applied)
        {
            // Rows have a fixed height, so a row's top is its index times the height. A view a bind shows, or a window not laid out yet,
            // has no viewport height before its first layout, so the scroll waits for it, on the scroll view behind the collection view's
            // own resize handler, which sets the scroll range. After a dock change the viewport is the old dock's until the new one lays
            // out (a resize's first pass at the new size is still the old dock, clamped): the scroll waits for a viewport that differs
            // from it, and the anchor stays until then
            if (narrow != boundNarrow) staleViewport = scrollView.contentViewport.layout;
            boundNarrow = narrow;
            EventCallback<GeometryChangedEvent> apply = null;
            apply = _ =>
            {
                var viewportRect = scrollView.contentViewport.layout;
                var viewport = viewportRect.height;
                if (waiting == apply && (!(viewport > 0) || viewportRect == staleViewport)) return;
                scrollView.UnregisterCallback(apply);
                if (waiting != apply) return;
                waiting = null;
                staleViewport = null;

                // Keep, Reveal and Restore put the anchor row back at its place, Top starts at the top. Top, Reveal and a Restore whose
                // anchor row is gone then centre the selected row when it is off screen
                var count = rowCount();
                var anchorRow = anchor.Section == MultiBrowserSections.ZoomRoot && !string.IsNullOrEmpty(anchor.Path) ? rowOf(anchor.Path) : -1;
                var y = scroll == MultiBrowserUitkScroll.Top ? 0f : anchorRow >= 0 ? anchorRow * rowHeight - anchor.Dy : scrollView.scrollOffset.y;
                var selected = selectedRow();
                var reveal = scroll == MultiBrowserUitkScroll.Top || scroll == MultiBrowserUitkScroll.Reveal || scroll == MultiBrowserUitkScroll.Restore && anchorRow < 0;
                if (reveal && selected >= 0 && (selected * rowHeight < y || (selected + 1) * rowHeight > y + viewport)) y = (selected + 0.5f) * rowHeight - viewport / 2;
                Applying = true;
                scrollView.scrollOffset = new Vector2(scrollView.scrollOffset.x, Mathf.Clamp(y, 0, Mathf.Max(0, count * rowHeight - viewport)));
                Applying = false;
                applied(anchor);
            };
            waiting = apply;
            WaitingAnchor = anchor;
            scrollView.RegisterCallback(apply);
            apply(null);
        }
    }

    /// <summary>
    /// What a row's menu, a key or a detail pane link asks the window to do: with the selection, or with the one path the pane shows
    /// </summary>
    public enum MultiBrowserUitkAction
    {
        /// <summary>
        /// Enter, a double-click on a file or among the flat list's results: a folder becomes the zoom root, a file opens the Unity way
        /// </summary>
        Open,

        /// <summary>
        /// A double-click on a folder in the List or the Grid outside results: picked in the Folders column while it is on, else zoomed
        /// into
        /// </summary>
        ShowFolder,

        /// <summary>
        /// The row menu's zoom into the active folder, zoom out one level
        /// </summary>
        ZoomIn,

        ZoomOut,

        Rename,
        Duplicate,
        Delete,

        /// <summary>
        /// Unity's Edit menu Cut / Copy (Ctrl+X / Ctrl+C) on the selection, Paste (Ctrl+V) into the selected folder
        /// </summary>
        Cut,

        Copy,
        Paste,

        /// <summary>
        /// A Unity Create menu item into the target folder, its name typed in the tree
        /// </summary>
        Create,

        MoveTo,
        FindReferences,
        Pin,
        CopyPath,
        ShowInExplorer,
        OpenInNewTab,

        /// <summary>
        /// A usage row's click: the asset selected in the tree as a history step
        /// </summary>
        Reveal,

        OpenInInspector,

        /// <summary>
        /// A value changed in the detail pane's inspector: the asset goes to the top of Recent
        /// </summary>
        MarkRecent,

        /// <summary>
        /// A folder's unused files: zoomed into it with the Unused chip on
        /// </summary>
        ListUnused
    }

    /// <summary>
    /// One column as the user left it
    /// </summary>
    [Serializable]
    public struct MultiBrowserUitkColumnState
    {
        public string Name;
        public float Width;
        public bool Visible;
    }

    /// <summary>
    /// One view's columns in one dock as the user left them, and its sort column ("" = none). No columns = never changed there
    /// </summary>
    [Serializable]
    public sealed class MultiBrowserUitkColumnLayout
    {
        public List<MultiBrowserUitkColumnState> Columns = new List<MultiBrowserUitkColumnState>();
        public string SortColumn = "";
        public SortDirection SortDirection;
    }

    /// <summary>
    /// The rows' own state, serialized with their window: the tree's and the list's column layout per dock (Flat* = the list, for the
    /// List and the flat list), so the side dock's choices leave the bottom dock's alone
    /// </summary>
    [Serializable]
    public sealed class MultiBrowserUitkRowsState
    {
        public MultiBrowserUitkColumnLayout TreeBottom = new MultiBrowserUitkColumnLayout();
        public MultiBrowserUitkColumnLayout TreeSide = new MultiBrowserUitkColumnLayout();
        public MultiBrowserUitkColumnLayout FlatBottom = new MultiBrowserUitkColumnLayout();
        public MultiBrowserUitkColumnLayout FlatSide = new MultiBrowserUitkColumnLayout();

        public MultiBrowserUitkColumnLayout For(bool flat, bool side) => flat ? side ? FlatSide : FlatBottom : side ? TreeSide : TreeBottom;
    }

    /// <summary>
    /// The window's asset view: the shown folder as a tree (Tree), as its direct children (List) or as their tiles (Grid,
    /// <see cref="MultiBrowserUitkGrid"/>), a search result as the search tree (Tree), the flat list (List) or ranked tiles (Grid), with
    /// drag out and in, the inline name field and the row menu. Shows its VM, raises its callbacks; sort order, column widths and the
    /// name field's text are its own
    /// </summary>
    public sealed class MultiBrowserUitkRows : VisualElement
    {
        private const int PendingEntry = -2;
        private const int PendingId = int.MaxValue;

        public sealed class VM
        {
            public MultiBrowserAssetCatalogue Catalogue;

            /// <summary>
            /// A folder of the catalogue: the row menu's Zoom out is off at Assets
            /// </summary>
            public string ZoomRoot;

            /// <summary>
            /// The shown folder, the zoom root or inside it: the normal tree's root, the List's parent, where a drop on empty space goes
            /// </summary>
            public string Folder;

            /// <summary>
            /// The search result to show, null = the normal tree
            /// </summary>
            public MultiBrowserSearchOutput Search;

            /// <summary>
            /// The normal tree's chip filter (<see cref="MultiBrowserSearch.FilterTree"/>), null = unfiltered: the tree keeps the entries
            /// with Matches
            /// </summary>
            public MultiBrowserSearchOutput Filter;

            /// <summary>
            /// The side dock: the views show its column layouts (by default Name and Modified, the flat list adds Path); else the bottom
            /// dock's
            /// </summary>
            public bool Narrow;

            /// <summary>
            /// The tab's view: Tree shows the tree and the search tree; List the shown folder's direct children and the flat list of
            /// results; Grid the same as tiles
            /// </summary>
            public MultiBrowserView View;

            /// <summary>
            /// The Grid's tile size, the preview's side in pixels (<see cref="MultiBrowserUitkGrid.MinTileSize"/> to
            /// <see cref="MultiBrowserUitkGrid.MaxTileSize"/>)
            /// </summary>
            public int TileSize;

            public bool HideThirdParty;
            public List<string> Expanded;
            public List<string> Selected;

            /// <summary>
            /// The pinned paths: the row menu says Unpin when the selection is all pinned
            /// </summary>
            public List<string> Pinned;

            /// <summary>
            /// The cut assets' paths: their rows show dimmed
            /// </summary>
            public HashSet<string> Cut;

            /// <summary>
            /// The inline name field: the renamed asset, or with NamingCreate the folder a new asset is named in; null = none.
            /// NamingText is what the field starts with
            /// </summary>
            public string NamingPath;

            public bool NamingCreate;
            public string NamingText;

            /// <summary>
            /// With NamingCreate, the new asset's extension (".mat", "" for a folder): the pending row's tag or folder icon
            /// </summary>
            public string NamingExtension;

            /// <summary>
            /// The selected entries, the active one first; a selection of the pending row only raises nothing
            /// </summary>
            public Action<List<int>> OnSelect;

            /// <summary>
            /// A folder expanded or collapsed in the normal tree
            /// </summary>
            public Action<string, bool> OnExpanded;

            /// <summary>
            /// On the selection; the menu path for Create
            /// </summary>
            public Action<MultiBrowserUitkAction, string> OnAction;

            /// <summary>
            /// The name field's text on Enter or when focus leaves it, null on Esc
            /// </summary>
            public Action<string> OnNamed;

            /// <summary>
            /// A drag over a row's entry or the shown folder, and its drop
            /// </summary>
            public MultiBrowserUitkDropHandler OnDrop;

            /// <summary>
            /// The shown view's anchor row moved: scrolled, another row selected, or a bind's scroll applied
            /// </summary>
            public Action<MultiBrowserScrollAnchor> OnScrolled;

            /// <summary>
            /// Ctrl+mouse wheel over the Grid: the tile size it asks for, within the size range
            /// </summary>
            public Action<int> OnTileSize;
        }

        /// <summary>
        /// <see cref="Bind"/>'s standInAfter for no stand-in, and its answer when no row stood in: the selection shows, or none was asked for
        /// </summary>
        public const int NoStandIn = -2;

        /// <summary>
        /// A row's item data in both views: its entry (PendingEntry for the pending creation) and its search row, -1 outside a search
        /// </summary>
        private struct Row
        {
            public int Entry;
            public int SearchRow;
        }

        private readonly MultiColumnTreeView tree;
        private readonly MultiColumnListView flat;
        private readonly ScrollView treeScroll;
        private readonly ScrollView flatScroll;

        /// <summary>
        /// The Grid view's tiles; while it shows, the tree and the list are hidden and the rows' calls go to it
        /// </summary>
        private readonly MultiBrowserUitkGrid grid;

        /// <summary>
        /// The view the rows show besides the Grid: the list (the List's children, the flat list of results) or the tree
        /// </summary>
        private BaseVerticalCollectionView Shown => flat.style.display == DisplayStyle.Flex ? flat : tree;

        /// <summary>
        /// The bound view is the Grid: the rows' calls go to it
        /// </summary>
        private bool GridShown() => vm != null && vm.View == MultiBrowserView.Grid;

        /// <summary>
        /// The catalogue version the rows were built from: after a swap their entry indices are stale until the next Bind
        /// </summary>
        private int boundVersion = -1;

        /// <summary>
        /// The scroll policy of the last bind, shared with the Grid: one asset view, one waiting scroll
        /// </summary>
        private readonly MultiBrowserUitkScrollKeeper scrollKeeper = new MultiBrowserUitkScrollKeeper();

        /// <summary>
        /// The list's items in its order: the shown folder's children (the pending creation first), or the search rows of the results
        /// </summary>
        private readonly List<Row> flatRows = new List<Row>();

        private readonly List<int> listed = new List<int>();

        private readonly List<MultiBrowserBadge> badges = new List<MultiBrowserBadge>();
        private readonly Texture folderIcon = EditorGUIUtility.IconContent("Folder Icon").image;
        private VM vm;

        /// <summary>
        /// Set while Bind fills the views, so their expand and selection events stay in: CollapseAll and SetRootItems drop the old
        /// selection with a notify
        /// </summary>
        private bool binding;

        /// <summary>
        /// The name field's target as last bound ("+" before a creation's folder), its text, and whether it had focus once
        /// </summary>
        private string namingKey;

        private string namingText;
        private bool namingFocused;

        /// <summary>
        /// The shown view's last press was a double-click and no key came since: the rows it chooses come from it, not from Enter
        /// </summary>
        private bool doubleClicked;

        private readonly MultiBrowserUitkRowsState columnState;

        /// <summary>
        /// The dock whose column layouts the views show (true = side), null before the first bind applies one
        /// </summary>
        private bool? columnsSide;

        /// <summary>
        /// Set while a bind applies a column layout, so its writes are not saved as the user's
        /// </summary>
        private bool applyingColumns;

        /// <param name="columnState">The window's serialized rows state: a dock's column layout is applied from it and the user's column
        /// changes are written into it</param>
        public MultiBrowserUitkRows(MultiBrowserUitkRowsState columnState)
        {
            this.columnState = columnState;
            style.flexGrow = 1;
            style.minHeight = 0;

            // Tree, for the normal view and the search tree. Ids are entry indices, except the pending creation's row
            tree = new MultiColumnTreeView { fixedItemHeight = 22, selectionType = SelectionType.Multiple, sortingMode = ColumnSortingMode.Custom };
            tree.AddToClassList("pb-tree");
            Add(tree);
            treeScroll = tree.Q<ScrollView>();

            // The anchor row moved (scrolled, another row selected): the window keeps it as the current place's. Not while a bind sets
            // the rows or waits for its layout, nor for rows of an older catalogue
            Action reportAnchor = () =>
            {
                if (vm != null && !binding && !scrollKeeper.Applying && !scrollKeeper.Waiting() && boundVersion == vm.Catalogue.Version) vm.OnScrolled(CaptureAnchor(default));
            };
            // The cells both views share, from a row's item data; the pending row has no entry and shows only its name field
            void BindName(VisualElement cell, Row row)
            {
                if (row.Entry == PendingEntry) BindNameCell(cell, -1, null, 0, 0, 0, true);
                else if (row.SearchRow < 0) BindNameCell(cell, row.Entry, vm.Catalogue.Entries[row.Entry].Name, 0, 0, 0, false);
                else
                {
                    var r = vm.Search.Rows[row.SearchRow];
                    BindNameCell(cell, row.Entry, r.Label, r.NameStart, r.HighlightStart, r.HighlightCount, false);
                }
            }

            void BindText(VisualElement cell, Row row, Func<MultiBrowserAssetCatalogue.Entry, string> text) =>
                ((Label)cell).text = row.Entry < 0 ? "" : text(vm.Catalogue.Entries[row.Entry]);

            Func<MultiBrowserAssetCatalogue.Entry, string> typeText = e => MultiBrowserUitkRowParts.TypeText(e);
            Func<MultiBrowserAssetCatalogue.Entry, string> sizeText = e => SizeText(e);
            Func<MultiBrowserAssetCatalogue.Entry, string> modifiedText = e => MultiBrowserUitkRowParts.ModifiedText(e.Modified);

            var nameColumn = new Column
            {
                name = "name", title = "Name", width = 320, stretchable = true, makeCell = MakeNameCell,
                bindCell = (cell, index) => BindName(cell, tree.GetItemDataForIndex<Row>(index))
            };
            var statusColumn = new Column
            {
                name = "status", title = "Status", width = 64, sortable = false, makeCell = MakeStatusCell,
                bindCell = (cell, index) => BindStatusCell(cell, tree.GetItemDataForIndex<Row>(index).Entry)
            };
            var typeColumn = new Column
            {
                name = "type", title = "Type", width = 90, makeCell = MakeDimCell,
                bindCell = (cell, index) => BindText(cell, tree.GetItemDataForIndex<Row>(index), typeText)
            };
            var sizeColumn = new Column
            {
                name = "size", title = "Size", width = 70, makeCell = MakeDimCell,
                bindCell = (cell, index) => BindText(cell, tree.GetItemDataForIndex<Row>(index), sizeText)
            };
            var modifiedColumn = new Column
            {
                name = "modified", title = "Modified", width = 120, makeCell = MakeDimCell,
                bindCell = (cell, index) => BindText(cell, tree.GetItemDataForIndex<Row>(index), modifiedText)
            };
            tree.columns.Add(nameColumn);
            tree.columns.Add(statusColumn);
            tree.columns.Add(typeColumn);
            tree.columns.Add(sizeColumn);
            tree.columns.Add(modifiedColumn);
            foreach (var column in tree.columns) column.propertyChanged += (_, _) => SaveColumns(tree.columns, tree.sortedColumns, false);
            tree.columnSortingChanged += () =>
            {
                if (applyingColumns) return;
                SaveColumns(tree.columns, tree.sortedColumns, false);
                if (vm != null) Bind(vm, MultiBrowserUitkScroll.Keep, CaptureAnchor(default), NoStandIn);
            };

            // Expand state belongs to the tab, by path; the search tree shows everything expanded and leaves it alone
            tree.itemExpandedChanged += args =>
            {
                if (binding || vm.Search != null || args.id >= vm.Catalogue.Entries.Count) return;
                var entries = vm.Catalogue.Entries;
                var last = args.isAppliedToAllChildren ? entries[args.id].End : args.id + 1;
                for (var i = args.id; i < last; i++)
                    if (entries[i].IsFolder)
                        vm.OnExpanded(entries[i].Path, args.isExpanded);
            };

            // A selection of the pending row only changes nothing
            Action<IEnumerable<int>> selected = _ =>
            {
                if (binding) return;
                reportAnchor();
                var selection = SelectedEntries();
                if (selection.Count == 0 && Shown.selectedIndex >= 0) return;
                vm.OnSelect(selection);
            };
            tree.selectedIndicesChanged += selected;

            // Enter opens. A double-click on a folder opens or closes it; on a file it opens
            tree.RegisterCallback<PointerDownEvent>(e => doubleClicked = e.button == 0 && e.clickCount == 2, TrickleDown.TrickleDown);
            tree.itemsChosen += _ =>
            {
                var selection = SelectedEntries();
                if (selection.Count == 0) return;
                var id = selection[0];
                if (!doubleClicked || !vm.Catalogue.Entries[id].IsFolder) vm.OnAction(MultiBrowserUitkAction.Open, null);
                else if (tree.viewController.HasChildren(id))
                {
                    if (tree.IsExpanded(id)) tree.CollapseItem(id, false, true);
                    else tree.ExpandItem(id, false, true);
                }
            };

            // Drag in, drop-on: a drag goes onto the row under the pointer (the window answers: a file's folder), onto empty space the
            // shown folder; among search results the tree takes drops on its rows only and the flat list none (a hit's row does not show
            // the folder it is in). The target folder's row lights up. No drops while the name field is open or onto rows of an older
            // catalogue (stale entries)
            DragVisualMode Drop(MultiBrowserUitkViewDrop viewDrop, HandleDragAndDropArgs args, bool perform)
            {
                var over = -1;
                var folder = -1;
                string label = null;
                var mode = DragVisualMode.Rejected;
                if (vm != null && namingKey == null && boundVersion == vm.Catalogue.Version && (Shown == tree || vm.Search == null))
                {
                    over = viewDrop.RowAt(args.position);
                    var onto = over >= 0 ? over : vm.Search == null ? vm.Catalogue.IndexOfPath[vm.Folder] : -1;
                    if (onto >= 0 && onto < vm.Catalogue.Entries.Count) mode = vm.OnDrop(args.dragAndDropData, onto, viewDrop.Ctrl, perform, out folder, out label);
                }

                viewDrop.Show(perform ? -1 : over, perform ? -1 : folder, perform ? null : label, args.position);
                return mode;
            }

            // Drag out of the selection
            tree.canStartDrag += _ => SelectedEntries().Count > 0 && namingKey == null;
            tree.setupDragAndDrop += _ => MultiBrowserUitkRowParts.DragOut(vm.Catalogue, SelectedEntries());
            var treeDrop = new MultiBrowserUitkViewDrop(tree, tree.GetIdForIndex, id => tree.viewController.GetIndexForId(id));
            tree.dragAndDropUpdate += args => Drop(treeDrop, args, false);
            tree.handleDrop += args => Drop(treeDrop, args, true);

            // The list: the shown folder's children (the List view) or the search's rows (the flat list), with the tree's columns; the
            // Path column only for results
            flat = new MultiColumnListView { fixedItemHeight = 22, selectionType = SelectionType.Multiple, sortingMode = ColumnSortingMode.Custom, itemsSource = flatRows };
            flat.AddToClassList("pb-flat");
            Add(flat);
            flatScroll = flat.Q<ScrollView>();
            flat.columns.Add(new Column
            {
                name = "name", title = "Name", width = 280, makeCell = MakeNameCell,
                bindCell = (cell, index) => BindName(cell, flatRows[index])
            });
            flat.columns.Add(new Column
            {
                name = "path", title = "Path", width = 320, stretchable = true, makeCell = MakeDimCell,
                bindCell = (cell, index) => BindText(cell, flatRows[index], e => e.Path.Substring(0, Math.Max(0, e.Path.Length - e.Name.Length - 1)))
            });
            flat.columns.Add(new Column
            {
                name = "status", title = "Status", width = 64, sortable = false, makeCell = MakeStatusCell,
                bindCell = (cell, index) => BindStatusCell(cell, flatRows[index].Entry)
            });
            flat.columns.Add(new Column
            {
                name = "type", title = "Type", width = 90, makeCell = MakeDimCell,
                bindCell = (cell, index) => BindText(cell, flatRows[index], typeText)
            });
            flat.columns.Add(new Column
            {
                name = "size", title = "Size", width = 70, makeCell = MakeDimCell,
                bindCell = (cell, index) => BindText(cell, flatRows[index], sizeText)
            });
            flat.columns.Add(new Column
            {
                name = "modified", title = "Modified", width = 120, makeCell = MakeDimCell,
                bindCell = (cell, index) => BindText(cell, flatRows[index], modifiedText)
            });
            foreach (var column in flat.columns) column.propertyChanged += (_, _) => SaveColumns(flat.columns, flat.sortedColumns, true);
            flat.columnSortingChanged += () =>
            {
                if (applyingColumns) return;
                SaveColumns(flat.columns, flat.sortedColumns, true);
                if (vm != null && Shown == flat) Bind(vm, MultiBrowserUitkScroll.Keep, CaptureAnchor(default), NoStandIn);
            };
            flat.selectedIndicesChanged += selected;

            // The anchor follows the user's scrolling, for back / forward, a domain reload, a dock change and the bind after a catalogue
            // swap. A layout pass that shrinks the scroll range under the offset clamps it (a much taller window scrolls a short list to
            // the top): no scroll of the user's, so the anchor from before stays
            foreach (var scroller in new[] { treeScroll.verticalScroller, flatScroll.verticalScroller })
            {
                var last = 0f;
                scroller.valueChanged += value =>
                {
                    var clamped = last > scroller.highValue;
                    last = value;
                    if (!clamped) reportAnchor();
                };
            }

            // Enter opens. A double-click on a folder of the List's children shows it (the window picks it in the Folders column or zooms
            // into it); on a file, or among results, it opens
            flat.RegisterCallback<PointerDownEvent>(e => doubleClicked = e.button == 0 && e.clickCount == 2, TrickleDown.TrickleDown);
            flat.itemsChosen += _ =>
            {
                var selection = SelectedEntries();
                if (selection.Count == 0) return;
                var showFolder = doubleClicked && vm.Search == null && vm.Catalogue.Entries[selection[0]].IsFolder;
                vm.OnAction(showFolder ? MultiBrowserUitkAction.ShowFolder : MultiBrowserUitkAction.Open, null);
            };
            flat.canStartDrag += _ => SelectedEntries().Count > 0 && namingKey == null;
            flat.setupDragAndDrop += _ => MultiBrowserUitkRowParts.DragOut(vm.Catalogue, SelectedEntries());
            var listDrop = new MultiBrowserUitkViewDrop(flat, index => flatRows[index].Entry, entry => flatRows.FindIndex(row => row.Entry == entry));
            flat.dragAndDropUpdate += args => Drop(listDrop, args, false);
            flat.handleDrop += args => Drop(listDrop, args, true);

            // The Grid, hidden until the tab's view is Grid
            grid = new MultiBrowserUitkGrid(scrollKeeper);
            grid.style.display = DisplayStyle.None;
            Add(grid);

            // Row menu on both views, on the selection; a right-click outside the selection selects that row first. The pending row and
            // empty space get none
            foreach (var view in new BaseVerticalCollectionView[] { tree, flat })
                view.AddManipulator(new ContextualMenuManipulator(e =>
                {
                    if (namingKey != null) return;
                    var index = (int)(view.Q<ScrollView>().contentContainer.WorldToLocal(e.mousePosition).y / view.fixedItemHeight);
                    var rowElement = view.GetRootElementForIndex(index);
                    if (rowElement == null || !rowElement.worldBound.Contains(e.mousePosition)) return;
                    if (RowAt(index).Entry < 0) return;
                    var inSelection = false;
                    foreach (var selected in view.selectedIndices) inSelection |= selected == index;
                    if (!inSelection) view.SetSelection(index);
                    var selection = SelectedEntries();
                    if (selection.Count > 0) MultiBrowserUitkRowParts.AppendRowMenu(e.menu, vm.Catalogue, selection, vm.Pinned, vm.ZoomRoot, vm.OnAction);
                }));

            // The tree's keys, ahead of the tree; a text field keeps its own. Ctrl+Down / Ctrl+Up expand / collapse the folders at the
            // selected row's level, Ctrl+Space toggles the selected folder
            RegisterCallback<KeyDownEvent>(e =>
            {
                doubleClicked = false;
                if (MultiBrowserUitkRowParts.InTextField(e) || GridShown() || Shown != tree || tree.selectedIndex < 0) return;
                var vertical = e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.UpArrow;
                if (e.actionKey && vertical)
                {
                    // The selected row's siblings in the shown tree
                    var expand = e.keyCode == KeyCode.DownArrow;
                    var parent = tree.GetParentIdForIndex(tree.selectedIndex);
                    var selectedIds = new List<int>(tree.selectedIds);
                    foreach (var id in parent < 0 ? tree.GetRootIds() : tree.viewController.GetChildrenIds(parent))
                    {
                        if (id >= vm.Catalogue.Entries.Count || !tree.viewController.HasChildren(id)) continue;
                        if (expand) tree.ExpandItem(id, false, false);
                        else tree.CollapseItem(id, false, false);
                    }

                    tree.RefreshItems();
                    tree.SetSelectionByIdWithoutNotify(selectedIds);
                    tree.ScrollToItemById(selectedIds[0]);
                }
                else if (e.actionKey && e.keyCode == KeyCode.Space)
                {
                    var id = tree.GetIdForIndex(tree.selectedIndex);
                    if (!tree.viewController.HasChildren(id)) return;
                    if (tree.IsExpanded(id)) tree.CollapseItem(id, false, true);
                    else tree.ExpandItem(id, false, true);
                }
                else return;

                e.StopPropagation();
            }, TrickleDown.TrickleDown);

            // The views' own navigation for the same keys stays out: Alt+Left / Right (the window's back / forward), Ctrl+Up / Down,
            // Ctrl+Space / Ctrl+Enter as submit. The name field's keys never navigate its view
            RegisterCallback<NavigationMoveEvent>(e =>
            {
                var horizontal = e.direction == NavigationMoveEvent.Direction.Left || e.direction == NavigationMoveEvent.Direction.Right;
                var vertical = e.direction == NavigationMoveEvent.Direction.Up || e.direction == NavigationMoveEvent.Direction.Down;
                if ((e.altKey && horizontal || e.actionKey && vertical) && !MultiBrowserUitkRowParts.InTextField(e) || MultiBrowserUitkRowParts.InNameField(e.target as VisualElement)) e.StopPropagation();
            }, TrickleDown.TrickleDown);
            RegisterCallback<NavigationSubmitEvent>(e =>
            {
                if (e.actionKey && !MultiBrowserUitkRowParts.InTextField(e) || MultiBrowserUitkRowParts.InNameField(e.target as VisualElement)) e.StopPropagation();
            }, TrickleDown.TrickleDown);

            // Esc reaches a view as a cancel, which clears its selection; the window's keys alone decide what Esc does here
            RegisterCallback<NavigationCancelEvent>(e => e.StopPropagation(), TrickleDown.TrickleDown);
        }

        /// <summary>
        /// The user changed a column (width, the header menu's visibility) or the sort: the view's columns and first sort column are
        /// written into the shown dock's layout. Not before the first bind applied one, nor for the bind's own writes
        /// </summary>
        private void SaveColumns(Columns columns, IEnumerable<SortColumnDescription> sorted, bool flatView)
        {
            if (columnsSide == null || applyingColumns) return;
            var layout = columnState.For(flatView, columnsSide.Value);
            layout.Columns.Clear();
            foreach (var column in columns)
                layout.Columns.Add(new MultiBrowserUitkColumnState { Name = column.name, Width = column.width.value, Visible = column.visible });
            layout.SortColumn = "";
            foreach (var sort in sorted)
            {
                layout.SortColumn = sort.columnName;
                layout.SortDirection = sort.direction;
                break;
            }
        }

        /// <summary>
        /// Shows <paramref name="vm"/> as the normal tree, the List's children, the search tree, the flat list or the Grid's tiles, the
        /// selection by path, scrolled as <paramref name="scroll"/> says around <paramref name="anchor"/>. Returns the stand-in's entry
        /// (-1 = none could), or NoStandIn
        /// </summary>
        public int Bind(VM vm, MultiBrowserUitkScroll scroll, MultiBrowserScrollAnchor anchor, int standInAfter)
        {
            this.vm = vm;

            // The Grid draws its own tiles; the tree and the list hide
            var gridShown = vm.View == MultiBrowserView.Grid;
            grid.style.display = gridShown ? DisplayStyle.Flex : DisplayStyle.None;
            if (gridShown)
            {
                tree.style.display = DisplayStyle.None;
                flat.style.display = DisplayStyle.None;
                return grid.Bind(vm, scroll, anchor, standInAfter);
            }

            var entries = vm.Catalogue.Entries;
            var indexOfPath = vm.Catalogue.IndexOfPath;
            var root = indexOfPath[vm.Folder];
            var end = entries[root].End;
            var matches = vm.Filter?.Matches;

            // The first bind and a dock change show that dock's column layouts: the user's widths (not the stretching column's, the
            // layout fits it), visibility and sort. Never changed there: the side dock leaves out Status, Type and Size, the rest stays
            if (columnsSide != vm.Narrow)
            {
                columnsSide = vm.Narrow;
                applyingColumns = true;
                foreach (var flatView in new[] { false, true })
                {
                    var layout = columnState.For(flatView, vm.Narrow);
                    foreach (var column in flatView ? flat.columns : tree.columns)
                    {
                        var saved = layout.Columns.FindIndex(c => c.Name == column.name);
                        column.visible = saved >= 0 ? layout.Columns[saved].Visible : !vm.Narrow || column.name != "status" && column.name != "type" && column.name != "size";
                        if (saved >= 0 && !column.stretchable) column.width = layout.Columns[saved].Width;
                    }

                    if (layout.Columns.Count == 0) continue;
                    var sorts = flatView ? flat.sortColumnDescriptions : tree.sortColumnDescriptions;
                    sorts.Clear();
                    if (!string.IsNullOrEmpty(layout.SortColumn)) sorts.Add(new SortColumnDescription(layout.SortColumn, layout.SortDirection));
                }

                applyingColumns = false;
            }

            // The list shows Path only for results, its Name stretches without it; the bind's write, not the user's
            var results = vm.Search != null;
            if (flat.columns["path"].visible != results)
            {
                applyingColumns = true;
                flat.columns["path"].visible = results;
                flat.columns["name"].stretchable = !results;
                applyingColumns = false;
            }

            // A new name target starts with its text
            var key = vm.NamingPath == null ? null : (vm.NamingCreate ? "+" : "") + vm.NamingPath;
            if (key != namingKey)
            {
                namingKey = key;
                namingText = vm.NamingText;
                namingFocused = false;
            }

            // A sorted column orders siblings folders first, then by the column's key, ties by name, then entry order; descending reverses
            // all but folders first and the entry order. The tree groups them by parent first
            Comparison<int> SiblingOrder(IEnumerable<SortColumnDescription> sortedColumns)
            {
                foreach (var sorted in sortedColumns)
                {
                    var column = sorted.columnName;
                    var descending = sorted.direction == SortDirection.Descending;
                    return (a, b) =>
                    {
                        var entryA = entries[a];
                        var entryB = entries[b];
                        if (entryA.Parent != entryB.Parent) return entryA.Parent.CompareTo(entryB.Parent);
                        if (entryA.IsFolder != entryB.IsFolder) return entryA.IsFolder ? -1 : 1;
                        var c = column == "type" ? string.Compare(MultiBrowserUitkRowParts.TypeText(entryA), MultiBrowserUitkRowParts.TypeText(entryB), StringComparison.OrdinalIgnoreCase) :
                            column == "size" ? entryA.Size.CompareTo(entryB.Size) :
                            column == "modified" ? entryA.Modified.CompareTo(entryB.Modified) : 0;
                        if (c == 0) c = string.Compare(entryA.Name, entryB.Name, StringComparison.OrdinalIgnoreCase);
                        if (descending) c = -c;
                        return c != 0 ? c : a.CompareTo(b);
                    };
                }

                return null;
            }

            var showFlat = vm.View == MultiBrowserView.List;
            binding = true;
            tree.style.display = showFlat ? DisplayStyle.None : DisplayStyle.Flex;
            flat.style.display = showFlat ? DisplayStyle.Flex : DisplayStyle.None;
            var selectedIds = new List<int>();
            if (vm.Search == null && !showFlat)
            {
                // The subtree in pre-order (folders first, by name), the third-party folders and the filter's misses left out, sorted as
                // a column says
                var order = new List<int>(end - root - 1);
                for (var i = root + 1; i < end; i++)
                {
                    if (vm.HideThirdParty && MultiBrowserSearch.IsThirdParty(entries[i]) || matches != null && matches[i] == 0) i = entries[i].End - 1;
                    else order.Add(i);
                }

                var treeOrder = SiblingOrder(tree.sortedColumns);
                if (treeOrder != null) order.Sort(treeOrder);

                // One pass: every item goes into its parent's child list, which exists already: in both orders a parent comes first
                var zoomItems = new List<TreeViewItemData<Row>>();
                var childLists = new List<TreeViewItemData<Row>>[end - root];
                foreach (var i in order)
                {
                    var entry = entries[i];
                    List<TreeViewItemData<Row>> children = null;
                    if (entry.IsFolder) childLists[i - root] = children = new List<TreeViewItemData<Row>>();
                    (entry.Parent == root ? zoomItems : childLists[entry.Parent - root])
                        .Add(new TreeViewItemData<Row>(i, new Row { Entry = i, SearchRow = -1 }, children));
                }

                // A creation waiting for its name: a row at the top of its folder
                if (vm.NamingCreate && indexOfPath.TryGetValue(vm.NamingPath, out var pendingFolder) && pendingFolder >= root && pendingFolder < end &&
                    (pendingFolder == root || childLists[pendingFolder - root] != null))
                    (pendingFolder == root ? zoomItems : childLists[pendingFolder - root])
                        .Insert(0, new TreeViewItemData<Row>(PendingId, new Row { Entry = PendingEntry, SearchRow = -1 }));
                tree.SetRootItems(zoomItems);

                // The selection (a filtered-out one has no row), then the tab's expanded folders. Everything else starts collapsed: ids are
                // entry indices, which change with every catalogue
                foreach (var path in vm.Selected)
                    if (indexOfPath.TryGetValue(path, out var selected) && selected > root && selected < end && (matches == null || matches[selected] > 0))
                        selectedIds.Add(selected);
                tree.CollapseAll();
                foreach (var path in vm.Expanded)
                    if (indexOfPath.TryGetValue(path, out var folder) && folder > root && folder < end && childLists[folder - root] != null)
                        tree.ExpandItem(folder, false, false);
                tree.Rebuild();
                tree.SetSelectionByIdWithoutNotify(selectedIds);
            }
            else if (vm.Search == null)
            {
                // The List: the shown folder's direct children in tree order (folders first, by name), the third-party folders and the
                // filter's misses left out, sorted as a column says; a creation waiting for its name in the shown folder first
                listed.Clear();
                MultiBrowserSearch.AddChildren(vm.Catalogue, root, vm.HideThirdParty, vm.Filter, listed);
                var listOrder = SiblingOrder(flat.sortedColumns);
                if (listOrder != null) listed.Sort(listOrder);
                flatRows.Clear();
                if (vm.NamingCreate && indexOfPath.TryGetValue(vm.NamingPath, out var pendingFolder) && pendingFolder == root)
                    flatRows.Add(new Row { Entry = PendingEntry, SearchRow = -1 });
                foreach (var i in listed) flatRows.Add(new Row { Entry = i, SearchRow = -1 });
                flat.RefreshItems();
                var selectedRows = new List<int>();
                for (var r = 0; r < flatRows.Count; r++)
                    if (flatRows[r].Entry >= 0 && vm.Selected.Contains(entries[flatRows[r].Entry].Path))
                        selectedRows.Add(r);
                flat.SetSelectionWithoutNotify(selectedRows);
            }
            else if (!showFlat)
            {
                // The search tree from the rows' depths: levels[d] is the child list rows at depth d go into
                var rows = vm.Search.Rows;
                var rootItems = new List<TreeViewItemData<Row>>();
                var levels = new List<List<TreeViewItemData<Row>>> { rootItems };
                for (var r = 0; r < rows.Count; r++)
                {
                    var row = rows[r];
                    if (row.Depth >= levels.Count)
                    {
                        Debug.LogError($"Project Browser (UI Toolkit): search row {row.Label} at depth {row.Depth} has no parent row, levels {levels.Count}");
                        continue;
                    }

                    levels.RemoveRange(row.Depth + 1, levels.Count - row.Depth - 1);
                    List<TreeViewItemData<Row>> children = null;
                    if (entries[row.Entry].IsFolder) levels.Add(children = new List<TreeViewItemData<Row>>());
                    levels[row.Depth].Add(new TreeViewItemData<Row>(row.Entry, new Row { Entry = row.Entry, SearchRow = r }, children));
                    if (vm.Selected.Contains(entries[row.Entry].Path)) selectedIds.Add(row.Entry);
                }

                tree.SetRootItems(rootItems);
                tree.ExpandAll();
                tree.Rebuild();
                tree.SetSelectionByIdWithoutNotify(selectedIds);
            }
            else
            {
                // The flat list: ranked as the search gives it, or in the sorted column's order
                var rows = vm.Search.Rows;
                flatRows.Clear();
                for (var r = 0; r < rows.Count; r++) flatRows.Add(new Row { Entry = rows[r].Entry, SearchRow = r });
                foreach (var sorted in flat.sortedColumns)
                {
                    var column = sorted.columnName;
                    var descending = sorted.direction == SortDirection.Descending;
                    flatRows.Sort((a, b) =>
                    {
                        var entryA = entries[a.Entry];
                        var entryB = entries[b.Entry];
                        var c = column == "name" ? string.Compare(entryA.Name, entryB.Name, StringComparison.OrdinalIgnoreCase) :
                            column == "path" ? string.Compare(entryA.Path, entryB.Path, StringComparison.OrdinalIgnoreCase) :
                            column == "type" ? string.Compare(MultiBrowserUitkRowParts.TypeText(entryA), MultiBrowserUitkRowParts.TypeText(entryB), StringComparison.OrdinalIgnoreCase) :
                            column == "size" ? entryA.Size.CompareTo(entryB.Size) :
                            column == "modified" ? entryA.Modified.CompareTo(entryB.Modified) : 0;
                        if (descending) c = -c;
                        return c != 0 ? c : a.SearchRow.CompareTo(b.SearchRow);
                    });
                    break;
                }

                flat.RefreshItems();
                var selectedRows = new List<int>();
                for (var i = 0; i < flatRows.Count; i++)
                    if (vm.Selected.Contains(entries[flatRows[i].Entry].Path))
                        selectedRows.Add(i);
                flat.SetSelectionWithoutNotify(selectedRows);
            }

            if (!showFlat)
            {
                flatRows.Clear();
                flat.RefreshItems();
            }

            // A stand-in for a selection the shown view has no row of, unless standInAfter is NoStandIn, selected without a notify: the
            // flat list's first row, the search tree's best hit, the normal tree's or the List's first row after entry standInAfter in
            // tree order (-1 = the first), else its last
            BaseVerticalCollectionView view = showFlat ? flat : tree;
            var standIn = NoStandIn;
            if (standInAfter != NoStandIn && view.selectedIndex < 0)
            {
                var standInRow = -1;
                if (showFlat && vm.Search != null) standInRow = flatRows.Count > 0 ? 0 : -1;
                else if (vm.Search != null) standInRow = vm.Search.Best < 0 ? -1 : tree.viewController.GetIndexForId(vm.Search.Rows[vm.Search.Best].Entry);
                else
                    for (var r = 0; r < view.viewController.GetItemsCount(); r++)
                    {
                        var row = RowAt(r);
                        if (row.Entry < 0) continue;
                        standInRow = r;
                        if (row.Entry > standInAfter) break;
                    }

                standIn = standInRow < 0 ? -1 : RowAt(standInRow).Entry;
                if (standInRow >= 0) view.SetSelectionWithoutNotify(new[] { standInRow });
            }

            boundVersion = vm.Catalogue.Version;
            binding = false;

            // The scroll position; the anchor's row among the new rows by its path
            scrollKeeper.Apply(view == flat ? flatScroll : treeScroll, view.fixedItemHeight, vm.Narrow, scroll, anchor, () => view.viewController.GetItemsCount(), path =>
            {
                if (!vm.Catalogue.IndexOfPath.TryGetValue(path, out var anchorEntry)) return -1;
                return view == flat ? flatRows.FindIndex(row => row.Entry == anchorEntry) : tree.viewController.GetIndexForId(anchorEntry);
            }, () => view.selectedIndex, applied => vm.OnScrolled(CaptureAnchor(applied)));
            return standIn;
        }

        /// <summary>
        /// Keyboard focus to the shown view: after a name edit, leaving the search, a blur to nothing. A view this bind showed has no
        /// resolved display yet and cannot take focus, so it takes it after its first layout, unless focus moved meanwhile
        /// </summary>
        public void FocusList()
        {
            VisualElement shown = GridShown() ? grid.List : Shown;
            if (shown.resolvedStyle.display != DisplayStyle.None)
            {
                shown.Focus();
                return;
            }

            var focused = shown.focusController?.focusedElement;
            EventCallback<GeometryChangedEvent> focusWhenShown = null;
            focusWhenShown = _ =>
            {
                shown.UnregisterCallback(focusWhenShown);
                if (shown.resolvedStyle.display != DisplayStyle.None && shown.focusController?.focusedElement == focused) shown.Focus();
            };
            shown.RegisterCallback(focusWhenShown);
        }

        /// <summary>
        /// Down, PageUp, PageDown or Enter from the search field, or the keys from the Folders column: a shown view without a selected
        /// row selects its best hit (the search tree's) or its first row as a click does, and the selected row is centred when it is off
        /// screen. A view still waiting for its first layout scrolls as its bind says then
        /// </summary>
        public void EnterList()
        {
            if (GridShown())
            {
                grid.EnterList();
                return;
            }

            var view = Shown;
            var count = view.viewController.GetItemsCount();
            if (view.selectedIndex < 0 && count > 0)
            {
                var best = 0;
                if (view == tree && vm.Search != null && vm.Search.Best >= 0)
                    best = Math.Max(0, tree.viewController.GetIndexForId(vm.Search.Rows[vm.Search.Best].Entry));
                view.SetSelection(best);
            }

            var scrollView = view == flat ? flatScroll : treeScroll;
            var top = scrollView.scrollOffset.y;
            var viewport = scrollView.contentViewport.layout.height;
            var height = view.fixedItemHeight;
            var row = view.selectedIndex;
            if (!scrollKeeper.Waiting() && row >= 0 && (row * height < top || (row + 1) * height > top + viewport))
                scrollView.scrollOffset = new Vector2(scrollView.scrollOffset.x, Mathf.Clamp((row + 0.5f) * height - viewport / 2, 0, Mathf.Max(0, count * height - viewport)));
        }

        /// <summary>
        /// Before a delete: the row after the last selected one that stays, else the one before it; rows of <paramref name="deleted"/>
        /// and of anything under a deleted folder do not stay. Its path (null = none) and its anchor, chosen while the rows are still there
        /// </summary>
        public string Neighbour(List<string> deleted, out MultiBrowserScrollAnchor anchor)
        {
            if (GridShown()) return grid.Neighbour(deleted, out anchor);
            var view = Shown;
            var entries = vm.Catalogue.Entries;
            var count = view.viewController.GetItemsCount();
            var last = -1;
            foreach (var index in view.selectedIndices)
                if (index > last && RowAt(index).Entry >= 0)
                    last = index;
            bool Stays(int index)
            {
                var candidate = RowAt(index);
                if (candidate.Entry < 0) return false;
                foreach (var path in deleted)
                    if (MultiBrowserPaths.IsOrInside(entries[candidate.Entry].Path, path))
                        return false;
                return true;
            }

            var neighbour = last + 1;
            while (neighbour < count && !Stays(neighbour)) neighbour++;
            if (neighbour >= count)
            {
                neighbour = last - 1;
                while (neighbour >= 0 && !Stays(neighbour)) neighbour--;
            }

            anchor = default;
            if (neighbour < 0) return null;
            var top = (view == flat ? flatScroll : treeScroll).scrollOffset.y;
            var path = entries[RowAt(neighbour).Entry].Path;
            anchor = new MultiBrowserScrollAnchor { Section = MultiBrowserSections.ZoomRoot, Path = path, Dy = neighbour * view.fixedItemHeight - top };
            return path;
        }

        /// <summary>
        /// Whether the shown view has a row of <paramref name="path"/>, on screen or scrolled off but not inside a collapsed folder: the
        /// name field needs one
        /// </summary>
        public bool Shows(string path)
        {
            if (GridShown()) return grid.Shows(path);
            if (vm == null || boundVersion != vm.Catalogue.Version || !vm.Catalogue.IndexOfPath.TryGetValue(path, out var entry)) return false;
            if (Shown == tree) return tree.viewController.GetIndexForId(entry) >= 0;
            foreach (var row in flatRows)
                if (row.Entry == entry)
                    return true;
            return false;
        }

        /// <summary>
        /// Ends the open name field: accepted (Enter, a blur to nothing, the window losing focus) raises OnNamed with its text, else (Esc)
        /// with null. A field that has not had focus yet waits for it
        /// </summary>
        public void EndName(bool accept)
        {
            if (GridShown()) grid.EndName(accept);
            else if (namingKey != null && namingFocused) vm.OnNamed(accept ? namingText : null);
        }

        /// <summary>
        /// The Size column's text: "48 KB", empty for a folder
        /// </summary>
        private static string SizeText(in MultiBrowserAssetCatalogue.Entry entry) => entry.IsFolder ? "" : MultiBrowserAssetCatalogue.SizeLabel(entry.Size);

        /// <summary>
        /// The Name cell, shared by both views. Children: folder icon, type tag, name, name field
        /// </summary>
        private VisualElement MakeNameCell()
        {
            var cell = new VisualElement();
            cell.AddToClassList("pb-name-cell");
            var icon = new Image { image = folderIcon };
            icon.AddToClassList("pb-folder-icon");
            cell.Add(icon);
            cell.Add(new Label());
            var name = new Label();
            name.AddToClassList("pb-name");
            cell.Add(name);

            // Focus moving elsewhere in the window accepts the name; Enter and Esc are the window's keys (EndName). A bind ends nothing:
            // hiding the field moves focus nowhere, and a rebuild that puts the field into another cell moves focus from one name field to
            // the next. No key the field had reaches the view
            var field = new TextField();
            field.AddToClassList("pb-name-field");
            field.style.display = DisplayStyle.None;
            cell.Add(field);
            field.RegisterValueChangedCallback(e =>
            {
                if (field.style.display == DisplayStyle.Flex) namingText = e.newValue;
            });
            field.RegisterCallback<KeyDownEvent>(e => e.StopPropagation());
            field.RegisterCallback<FocusOutEvent>(e =>
            {
                if (binding || field.style.display != DisplayStyle.Flex || namingKey == null || e.relatedTarget == null || MultiBrowserUitkRowParts.InNameField(e.relatedTarget as VisualElement)) return;
                vm.OnNamed(namingText);
            });
            return cell;
        }

        /// <summary>
        /// An entry's Name cell (<paramref name="entry"/> -1 = the pending creation): the folder icon or the type tag, the label with
        /// the search's matched characters highlighted, the name field when the entry is the one named
        /// </summary>
        private void BindNameCell(VisualElement cell, int entry, string label, int nameStart, int highlightStart, int highlightCount, bool pending)
        {
            // The pending creation reads as the entry it becomes, from its extension
            var newFolder = pending && vm.NamingExtension == "";
            var e = !pending ? vm.Catalogue.Entries[entry] : new MultiBrowserAssetCatalogue.Entry
            {
                Name = vm.NamingText + vm.NamingExtension, IsFolder = newFolder,
                Kind = newFolder ? MultiBrowserKind.Folder : MultiBrowserAssetCatalogue.KindOf(vm.NamingExtension ?? "", out _)
            };
            cell[0].style.display = e.IsFolder ? DisplayStyle.Flex : DisplayStyle.None;
            var tag = (Label)cell[1];
            tag.style.display = e.IsFolder ? DisplayStyle.None : DisplayStyle.Flex;
            tag.ClearClassList();
            tag.AddToClassList("pb-tag");
            tag.AddToClassList(MultiBrowserUitkRowParts.KindClasses[(int)e.Kind]);
            tag.text = MultiBrowserUitkRowParts.TagText(e);
            var name = (Label)cell[2];
            name.EnableInClassList("pb-name--folder", e.IsFolder);
            cell.EnableInClassList("pb-name-cell--cut", !pending && vm.Cut.Contains(e.Path));

            // The name field replaces the name label in the named row's cell. A bind replaces the cells, so the field gets the text and
            // the focus back; the first focus selects the text
            var editing = pending || !vm.NamingCreate && vm.NamingPath != null && string.Equals(e.Path, vm.NamingPath, StringComparison.OrdinalIgnoreCase);
            var field = (TextField)cell[3];
            field.style.display = editing ? DisplayStyle.Flex : DisplayStyle.None;
            name.style.display = editing ? DisplayStyle.None : DisplayStyle.Flex;
            if (editing)
            {
                field.SetValueWithoutNotify(namingText);
                field.schedule.Execute(() =>
                {
                    if (field.style.display != DisplayStyle.Flex || namingKey == null) return;
                    field.Focus();
                    if (namingFocused) return;
                    field.SelectAll();
                    namingFocused = true;
                });
            }

            name.text = pending || highlightCount == 0 ? label ?? "" : MultiBrowserUitkRowParts.Highlighted(label, nameStart, vm.Search.Highlights, highlightStart, highlightCount);
        }

        private static VisualElement MakeStatusCell()
        {
            var cell = new VisualElement();
            cell.AddToClassList("pb-status-cell");
            return cell;
        }

        /// <summary>
        /// One tinted icon per badge with an icon, its tooltip and detail as tooltip; empty for the pending row
        /// </summary>
        private void BindStatusCell(VisualElement cell, int entry)
        {
            cell.Clear();
            if (entry < 0) return;
            badges.Clear();
            vm.Catalogue.AddBadges(entry, badges);
            foreach (var badge in badges)
            {
                if (badge.Icon == null) continue;
                var icon = new VisualElement { tooltip = badge.Detail == null ? badge.Tooltip : $"{badge.Tooltip} · {badge.Detail}" };
                icon.AddToClassList("pb-badge-icon");
                icon.AddToClassList(MultiBrowserUitkRowParts.ColourClasses[(int)badge.Color]);
                icon.style.backgroundImage = EditorGUIUtility.IconContent(badge.Icon).image as Texture2D;
                cell.Add(icon);
            }
        }

        private static VisualElement MakeDimCell()
        {
            var label = new Label();
            label.AddToClassList("pb-cell-dim");
            return label;
        }

        /// <summary>
        /// The selected entries of the shown view, the active one first; the pending row left out
        /// </summary>
        private List<int> SelectedEntries()
        {
            var selected = new List<int>();
            foreach (var index in Shown.selectedIndices)
            {
                var entry = RowAt(index).Entry;
                if (entry >= 0) selected.Add(entry);
            }

            return selected;
        }

        /// <summary>
        /// Row <paramref name="index"/> of the shown view
        /// </summary>
        private Row RowAt(int index) => Shown == flat ? flatRows[index] : tree.GetItemDataForIndex<Row>(index);

        /// <summary>
        /// The shown view's anchor row: the selected row when it is on screen, else the top row (the pending row has no path, the row
        /// below it stands in). While a bind's scroll waits for a layout, the anchor it applies. Rows not bound yet, or bound to an
        /// older catalogue (stale entries), give <paramref name="fallback"/>
        /// </summary>
        public MultiBrowserScrollAnchor CaptureAnchor(MultiBrowserScrollAnchor fallback)
        {
            if (GridShown()) return grid.CaptureAnchor(fallback);
            if (scrollKeeper.Waiting()) return scrollKeeper.WaitingAnchor;
            if (vm == null || boundVersion != vm.Catalogue.Version) return fallback;
            var shown = Shown;
            var scrollView = shown == flat ? flatScroll : treeScroll;
            var top = scrollView.scrollOffset.y;
            var height = shown.fixedItemHeight;
            var count = shown.viewController.GetItemsCount();
            var row = shown.selectedIndex;
            if (row < 0 || (row + 1) * height <= top || row * height >= top + scrollView.contentViewport.layout.height) row = Math.Max(0, (int)(top / height));
            if (row < count && RowAt(row).Entry == PendingEntry) row++;
            if (row >= count) return default;
            return new MultiBrowserScrollAnchor { Section = MultiBrowserSections.ZoomRoot, Path = vm.Catalogue.Entries[RowAt(row).Entry].Path, Dy = row * height - top };
        }
    }
}
