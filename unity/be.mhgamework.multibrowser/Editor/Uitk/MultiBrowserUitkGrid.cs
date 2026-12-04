using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The asset view's Grid (VIEW-11): the shown folder's direct children, or the results ranked, as tiles in the rows of a virtualized
    /// list, as many a row as its width holds. A tile is a square preview (Unity's asset preview for textures, materials, prefabs and
    /// models, the folder icon, else the kind tag), the name under it, the asset loader dot. Selection, keys, the name field, drag out and
    /// in are its own; shows the rows' VM and raises its callbacks
    /// </summary>
    internal sealed class MultiBrowserUitkGrid : VisualElement
    {
        public const int MinTileSize = 48;
        public const int MaxTileSize = 160;
        public const int DefaultTileSize = 96;

        /// <summary>
        /// Ctrl+mouse wheel changes the tile size by this per notch
        /// </summary>
        private const int TileSizeStep = 8;

        /// <summary>
        /// Around the preview: a 1 px border and 4 px padding a side; 6 px above it, 3 px under it, the name line (18 px, the name field's
        /// height), 4 px. Results add the folder line
        /// </summary>
        private const float TileSides = 10;

        private const float TileChromeHeight = 1 + 6 + 3 + 18 + 4 + 1;
        private const float FolderLineHeight = 12;

        /// <summary>
        /// Between tiles and above each row; the rows' left padding; the vertical scrollbar's width, which the tiles a row holds never
        /// count on (a scrollbar that comes and goes would flip their number)
        /// </summary>
        private const float Gap = 8;

        private const float RowPadding = 10;
        private const float ScrollbarWidth = 13;

        /// <summary>
        /// The size Unity gives the asset preview cache of its shared client (id 0), which has no getter: the grids never set less
        /// </summary>
        private const int UnityPreviewCacheSize = 50;

        private const int PendingEntry = -2;

        /// <summary>
        /// The shared preview cache size the grids set last, across windows: it only grows, so one grid never shrinks it under another's
        /// visible tiles
        /// </summary>
        private static int previewCacheSize = UnityPreviewCacheSize;

        /// <summary>
        /// A tile's item: its entry (PendingEntry for the pending creation) and its search row, -1 outside a search
        /// </summary>
        private struct Item
        {
            public int Entry;
            public int SearchRow;
        }

        /// <summary>
        /// One tile's elements, made once and bound to an item as the list recycles its rows, and its preview's state
        /// </summary>
        private sealed class Tile
        {
            public VisualElement Root;
            public Image Image;
            public Label Tag;
            public VisualElement Dot;
            public Label Name;
            public Label Folder;
            public TextField Field;

            /// <summary>
            /// The item it shows, -1 for none; the path its image is for, null for none
            /// </summary>
            public int Index = -1;

            public string ImagePath;

            /// <summary>
            /// The asset whose preview it waits for: polled until the preview arrives or Unity stops loading it
            /// </summary>
            public Object Asset;

            public bool Waiting;
        }

        /// <summary>
        /// The list of tile rows; it takes the keyboard focus
        /// </summary>
        public readonly ListView List;

        private readonly ScrollView scrollView;
        private readonly MultiBrowserUitkScrollKeeper scrollKeeper;
        private readonly MultiBrowserUitkViewDrop drop;
        private readonly IVisualElementScheduledItem poll;
        private readonly Texture folderIcon = EditorGUIUtility.IconContent("Folder Icon").image;

        /// <summary>
        /// The tiles in their order, each tile's item index by entry, and the list's items: the row numbers
        /// </summary>
        private readonly List<Item> items = new List<Item>();

        private readonly Dictionary<int, int> tileOf = new Dictionary<int, int>();
        private readonly List<int> rowIndices = new List<int>();

        /// <summary>
        /// Every tile element of the list's rows, bound or not: the preview poll and the selection style go over them
        /// </summary>
        private readonly HashSet<Tile> tiles = new HashSet<Tile>();

        private readonly List<int> listed = new List<int>();
        private readonly List<MultiBrowserBadge> badges = new List<MultiBrowserBadge>();
        private MultiBrowserUitkRows.VM vm;

        /// <summary>
        /// The selected tiles in selection order (the first is the focused one), the tile the keys move from, the tile a Shift range
        /// starts at, and a plain press on a tile of a bigger selection that selects it alone at its release unless a drag starts
        /// </summary>
        private readonly List<int> selected = new List<int>();

        private int cursor = -1;
        private int pivot = -1;
        private int pressedInSelection = -1;

        private int tileSize = DefaultTileSize;
        private int perRow = 1;

        /// <summary>
        /// The tiles show results: they add the folder line
        /// </summary>
        private bool results;

        /// <summary>
        /// The catalogue version the tiles were built from: after a swap their entry indices are stale until the next Bind
        /// </summary>
        private int boundVersion = -1;

        /// <summary>
        /// Set while the list rebinds its rows, so a name field the rebind hides ends nothing
        /// </summary>
        private bool binding;

        /// <summary>
        /// The name field's target as last bound ("+" before a creation's folder), its text, and whether it had focus once
        /// </summary>
        private string namingKey;

        private string namingText;
        private bool namingFocused;

        /// <param name="scrollKeeper">The asset view's scroll policy, shared with its other views</param>
        public MultiBrowserUitkGrid(MultiBrowserUitkScrollKeeper scrollKeeper)
        {
            this.scrollKeeper = scrollKeeper;
            style.flexGrow = 1;
            style.minHeight = 0;

            // Rows of tiles, recycled as the list scrolls; its own selection stays off (a tile is selected, not a row)
            List = new ListView
            {
                fixedItemHeight = RowHeight(), selectionType = SelectionType.None, itemsSource = rowIndices,
                makeItem = () =>
                {
                    var row = new VisualElement();
                    row.AddToClassList("pb-grid-row");
                    return row;
                },
                bindItem = BindRow,
                unbindItem = (row, _) =>
                {
                    foreach (var child in row.Children()) Unbind((Tile)child.userData);
                },
                destroyItem = row =>
                {
                    foreach (var child in row.Children()) tiles.Remove((Tile)child.userData);
                }
            };
            List.AddToClassList("pb-grid");
            Add(List);
            scrollView = List.Q<ScrollView>();

            // A new width holds another number of tiles a row: the rows are cut again, the anchor tile's row kept in its place. Behind the
            // list's own resize handler, ahead of a waiting bind's scroll on the same scroll view, which then reads the new rows
            scrollView.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (vm == null) return;
                var anchor = CaptureAnchor(default);
                if (ShowRows(false) && !scrollKeeper.Waiting())
                    scrollKeeper.Apply(scrollView, RowHeight(), vm.Narrow, MultiBrowserUitkScroll.Keep, anchor, RowCount, RowOf, SelectedRow, Applied);
                GrowPreviewCache();
            });

            // The anchor follows the user's scrolling. A layout pass that shrinks the scroll range under the offset clamps it: no scroll of
            // the user's, so the anchor from before stays
            var last = 0f;
            scrollView.verticalScroller.valueChanged += value =>
            {
                var clamped = last > scrollView.verticalScroller.highValue;
                last = value;
                if (!clamped) ReportAnchor();
            };

            // Previews render in the background: polled until they arrive or Unity stops loading them, the mini thumbnail until then
            poll = schedule.Execute(() =>
            {
                var waiting = false;
                foreach (var tile in tiles)
                {
                    if (!tile.Waiting) continue;
                    var texture = tile.Asset == null ? null : AssetPreview.GetAssetPreview(tile.Asset);
                    if (texture != null)
                    {
                        tile.Image.image = texture;
                        tile.Image.RemoveFromClassList("pb-grid-image--icon");
                    }

                    tile.Waiting = texture == null && tile.Asset != null && AssetPreview.IsLoadingAssetPreview(tile.Asset.GetEntityId());
                    waiting |= tile.Waiting;
                }

                if (!waiting) poll.Pause();
            }).Every(100);
            poll.Pause();

            // A click selects the tile, Shift a range from the last plain click, Ctrl adds or removes it; a plain press on a tile of a bigger
            // selection waits for its release, so the selection can be dragged. A double-click shows a folder outside results (the window
            // picks it in the Folders column or zooms into it) and opens a file, or anything among results
            List.RegisterCallback<PointerDownEvent>(e =>
            {
                pressedInSelection = -1;
                if (vm == null || e.button != 0 || MultiBrowserUitkRowParts.InNameField(e.target as VisualElement)) return;
                var tile = TileAt(e.position);
                if (tile < 0 || items[tile].Entry < 0) return;
                if (!e.shiftKey && !e.actionKey && selected.Count > 1 && selected.Contains(tile) && e.clickCount == 1)
                {
                    pressedInSelection = tile;
                    return;
                }

                Select(tile, e.shiftKey, e.actionKey);
                if (e.clickCount != 2 || e.shiftKey || e.actionKey) return;
                var showFolder = vm.Search == null && vm.Catalogue.Entries[items[tile].Entry].IsFolder;
                vm.OnAction(showFolder ? MultiBrowserUitkAction.ShowFolder : MultiBrowserUitkAction.Open, null);
            }, TrickleDown.TrickleDown);
            List.RegisterCallback<PointerUpEvent>(e =>
            {
                if (pressedInSelection >= 0 && pressedInSelection < items.Count && TileAt(e.position) == pressedInSelection) Select(pressedInSelection, false, false);
                pressedInSelection = -1;
            });

            // Ctrl+mouse wheel: the tile size, not the scroll
            List.RegisterCallback<WheelEvent>(e =>
            {
                if (vm == null || !e.actionKey) return;
                var size = Mathf.Clamp(tileSize + (e.delta.y < 0 ? TileSizeStep : -TileSizeStep), MinTileSize, MaxTileSize);
                if (size != tileSize) vm.OnTileSize(size);
                e.StopPropagation();
            }, TrickleDown.TrickleDown);

            // Row menu on the selection; a right-click outside it selects that tile first. The pending tile and empty space get none
            List.AddManipulator(new ContextualMenuManipulator(e =>
            {
                if (vm == null || namingKey != null) return;
                var tile = TileAt(e.mousePosition);
                if (tile < 0 || items[tile].Entry < 0) return;
                if (!selected.Contains(tile)) Select(tile, false, false);
                var selection = SelectedEntries();
                if (selection.Count > 0) MultiBrowserUitkRowParts.AppendRowMenu(e.menu, vm.Catalogue, selection, vm.Pinned, vm.ZoomRoot, vm.OnAction);
            }));

            // Drag out of the selection
            List.canStartDrag += _ => SelectedEntries().Count > 0 && namingKey == null;
            List.setupDragAndDrop += _ => MultiBrowserUitkRowParts.DragOut(vm.Catalogue, SelectedEntries());

            // Drag in, drop-on: a folder tile takes the drop; a file tile or empty space goes into the shown folder, which lights the whole
            // grid. Among results only folder tiles take drops (a hit's folder is not shown). No drops while the name field is open or onto
            // tiles of an older catalogue (stale entries)
            drop = new MultiBrowserUitkViewDrop(List, position =>
            {
                var tile = TileAt(position);
                return tile < 0 || items[tile].Entry < 0 ? -1 : items[tile].Entry;
            }, entry =>
            {
                if (!tileOf.TryGetValue(entry, out var index)) return List;
                foreach (var tile in tiles)
                    if (tile.Index == index)
                        return tile.Root;
                return null;
            });
            DragVisualMode Drop(HandleDragAndDropArgs args, bool perform)
            {
                var over = -1;
                var folder = -1;
                string label = null;
                var mode = DragVisualMode.Rejected;
                if (vm != null && namingKey == null && boundVersion == vm.Catalogue.Version)
                {
                    over = drop.RowAt(args.position);
                    var onto = over >= 0 && vm.Catalogue.Entries[over].IsFolder ? over : vm.Search == null ? vm.Catalogue.IndexOfPath[vm.Folder] : -1;
                    if (onto >= 0) mode = vm.OnDrop(args.dragAndDropData, onto, drop.Ctrl, perform, out folder, out label);
                }

                drop.Show(perform ? -1 : over, perform ? -1 : folder, perform ? null : label, args.position);
                return mode;
            }

            List.dragAndDropUpdate += args => Drop(args, false);
            List.handleDrop += args => Drop(args, true);

            // The keys in two dimensions, ahead of the list's own: Up / Down a row, Left / Right a tile, Home / End, PageUp / PageDown a
            // page of rows, Shift extending from the last plain move; Enter opens. A text field keeps its own; Alt is the window's
            RegisterCallback<KeyDownEvent>(e =>
            {
                if (vm == null || e.altKey || MultiBrowserUitkRowParts.InTextField(e)) return;
                var first = FirstTile();
                var lastTile = items.Count - 1;
                if (lastTile < first) return;
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    if (selected.Count > 0) vm.OnAction(MultiBrowserUitkAction.Open, null);
                    e.StopPropagation();
                    return;
                }

                var page = Math.Max(1, (int)(scrollView.contentViewport.layout.height / RowHeight())) * perRow;
                var from = cursor >= first && cursor <= lastTile ? cursor : -1;
                int to;
                switch (e.keyCode)
                {
                    case KeyCode.LeftArrow:
                        to = from < 0 ? first : Math.Max(first, from - 1);
                        break;
                    case KeyCode.RightArrow:
                        to = from < 0 ? first : Math.Min(lastTile, from + 1);
                        break;
                    case KeyCode.UpArrow:
                        to = from < 0 ? first : from - perRow >= first ? from - perRow : from;
                        break;
                    case KeyCode.DownArrow:
                        // Into a shorter last row: its last tile
                        to = from < 0 ? first : from + perRow <= lastTile ? from + perRow : from / perRow < lastTile / perRow ? lastTile : from;
                        break;
                    case KeyCode.PageUp:
                        to = from < 0 ? first : Math.Max(first, from - page);
                        break;
                    case KeyCode.PageDown:
                        to = from < 0 ? first : Math.Min(lastTile, from + page);
                        break;
                    case KeyCode.Home:
                        to = first;
                        break;
                    case KeyCode.End:
                        to = lastTile;
                        break;
                    default:
                        return;
                }

                e.StopPropagation();
                Select(to, e.shiftKey, false);

                // The tile's row into view
                var height = RowHeight();
                var top = to / perRow * height;
                var offset = scrollView.scrollOffset.y;
                var viewport = scrollView.contentViewport.layout.height;
                if (scrollKeeper.Waiting() || !(viewport > 0)) return;
                var y = top < offset ? top : top + height > offset + viewport ? top + height - viewport : offset;
                if (y != offset) scrollView.scrollOffset = new Vector2(scrollView.scrollOffset.x, y);
            }, TrickleDown.TrickleDown);

            // The list's own navigation and submit stay out: the keys above move the tiles
            RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (e.direction == NavigationMoveEvent.Direction.Up || e.direction == NavigationMoveEvent.Direction.Down ||
                    e.direction == NavigationMoveEvent.Direction.Left || e.direction == NavigationMoveEvent.Direction.Right)
                    e.StopPropagation();
            }, TrickleDown.TrickleDown);
            RegisterCallback<NavigationSubmitEvent>(e => e.StopPropagation(), TrickleDown.TrickleDown);
        }

        /// <summary>
        /// Shows <paramref name="vm"/> as tiles: the shown folder's direct children (a pending creation there first) or the results
        /// ranked, the selection by path, scrolled as <paramref name="scroll"/> says around <paramref name="anchor"/> with a tile's row as
        /// the anchor row. Returns the stand-in's entry (-1 = none could), or <see cref="MultiBrowserUitkRows.NoStandIn"/>
        /// </summary>
        public int Bind(MultiBrowserUitkRows.VM vm, MultiBrowserUitkScroll scroll, MultiBrowserScrollAnchor anchor, int standInAfter)
        {
            this.vm = vm;
            var catalogue = vm.Catalogue;
            var root = catalogue.IndexOfPath[vm.Folder];
            tileSize = Mathf.Clamp(vm.TileSize, MinTileSize, MaxTileSize);
            results = vm.Search != null;

            // A new name target starts with its text
            var key = vm.NamingPath == null ? null : (vm.NamingCreate ? "+" : "") + vm.NamingPath;
            if (key != namingKey)
            {
                namingKey = key;
                namingText = vm.NamingText;
                namingFocused = false;
            }

            // The tiles: the shown folder's direct children in tree order (folders first, by name), the third-party folders left out, a
            // creation waiting for its name there first; or the results as the search ranks them
            items.Clear();
            if (!results)
            {
                if (vm.NamingCreate && catalogue.IndexOfPath.TryGetValue(vm.NamingPath, out var pendingFolder) && pendingFolder == root)
                    items.Add(new Item { Entry = PendingEntry, SearchRow = -1 });
                listed.Clear();
                MultiBrowserSearch.AddChildren(catalogue, root, vm.HideThirdParty, vm.Filter, listed);
                foreach (var i in listed) items.Add(new Item { Entry = i, SearchRow = -1 });
            }
            else
                for (var r = 0; r < vm.Search.Rows.Count; r++)
                    items.Add(new Item { Entry = vm.Search.Rows[r].Entry, SearchRow = r });

            tileOf.Clear();
            for (var t = 0; t < items.Count; t++) tileOf[items[t].Entry] = t;

            // The selection by path, in the tab's order. A stand-in for a selection the tiles do not hold, unless standInAfter is
            // NoStandIn, selected without a notify: the first result, or the first tile after entry standInAfter in tree order (-1 = the
            // first), else the last
            selected.Clear();
            foreach (var path in vm.Selected)
                if (catalogue.IndexOfPath.TryGetValue(path, out var entry) && tileOf.TryGetValue(entry, out var tile) && !selected.Contains(tile))
                    selected.Add(tile);
            var standIn = MultiBrowserUitkRows.NoStandIn;
            if (standInAfter != MultiBrowserUitkRows.NoStandIn && selected.Count == 0)
            {
                var standInTile = -1;
                for (var t = FirstTile(); t < items.Count; t++)
                {
                    standInTile = t;
                    if (results || items[t].Entry > standInAfter) break;
                }

                standIn = standInTile < 0 ? -1 : items[standInTile].Entry;
                if (standInTile >= 0) selected.Add(standInTile);
            }

            cursor = pivot = selected.Count > 0 ? selected[0] : -1;
            boundVersion = catalogue.Version;
            ShowRows(true);
            GrowPreviewCache();
            scrollKeeper.Apply(scrollView, RowHeight(), vm.Narrow, scroll, anchor, RowCount, RowOf, SelectedRow, Applied);
            return standIn;
        }

        /// <summary>
        /// Down, PageUp, PageDown or Enter from the search field, or the keys from the Folders column: without a selected tile the first
        /// one (the best hit among results) is selected as a click does, and the selected tile's row is centred when it is off screen
        /// </summary>
        public void EnterList()
        {
            if (selected.Count == 0 && FirstTile() < items.Count) Select(FirstTile(), false, false);
            var viewport = scrollView.contentViewport.layout.height;
            if (scrollKeeper.Waiting() || selected.Count == 0) return;
            var height = RowHeight();
            var row = selected[0] / perRow;
            var top = scrollView.scrollOffset.y;
            if (row * height < top || (row + 1) * height > top + viewport)
                scrollView.scrollOffset = new Vector2(scrollView.scrollOffset.x, Mathf.Clamp((row + 0.5f) * height - viewport / 2, 0, Mathf.Max(0, RowCount() * height - viewport)));
        }

        /// <summary>
        /// Before a delete: the tile after the last selected one that stays, else the one before it; tiles of <paramref name="deleted"/>
        /// and of anything under a deleted folder do not stay. Its path (null = none) and its row's anchor
        /// </summary>
        public string Neighbour(List<string> deleted, out MultiBrowserScrollAnchor anchor)
        {
            var entries = vm.Catalogue.Entries;
            var last = -1;
            foreach (var tile in selected) last = Math.Max(last, tile);
            bool Stays(int tile)
            {
                if (items[tile].Entry < 0) return false;
                foreach (var path in deleted)
                    if (MultiBrowserPaths.IsOrInside(entries[items[tile].Entry].Path, path))
                        return false;
                return true;
            }

            var neighbour = last + 1;
            while (neighbour < items.Count && !Stays(neighbour)) neighbour++;
            if (neighbour >= items.Count)
            {
                neighbour = last - 1;
                while (neighbour >= 0 && !Stays(neighbour)) neighbour--;
            }

            anchor = default;
            if (neighbour < 0) return null;
            var neighbourPath = entries[items[neighbour].Entry].Path;
            anchor = new MultiBrowserScrollAnchor
                { Section = MultiBrowserSections.ZoomRoot, Path = neighbourPath, Dy = neighbour / perRow * RowHeight() - scrollView.scrollOffset.y };
            return neighbourPath;
        }

        /// <summary>
        /// Whether a tile shows <paramref name="path"/>, on screen or scrolled off: the name field needs one
        /// </summary>
        public bool Shows(string path) =>
            vm != null && boundVersion == vm.Catalogue.Version && vm.Catalogue.IndexOfPath.TryGetValue(path, out var entry) && tileOf.ContainsKey(entry);

        /// <summary>
        /// Ends the open name field: accepted (Enter, a blur to nothing, the window losing focus) raises OnNamed with its text, else (Esc)
        /// with null. A field that has not had focus yet waits for it
        /// </summary>
        public void EndName(bool accept)
        {
            if (namingKey != null && namingFocused) vm.OnNamed(accept ? namingText : null);
        }

        /// <summary>
        /// The anchor: the selected tile when its row is on screen, else the top row's first tile (the pending tile has no path, the one
        /// after it stands in), with its row's distance below the view's top. While a bind's scroll waits for a layout, the anchor it
        /// applies. Tiles not bound yet, or bound to an older catalogue, give <paramref name="fallback"/>
        /// </summary>
        public MultiBrowserScrollAnchor CaptureAnchor(MultiBrowserScrollAnchor fallback)
        {
            if (scrollKeeper.Waiting()) return scrollKeeper.WaitingAnchor;
            if (vm == null || boundVersion != vm.Catalogue.Version) return fallback;
            var top = scrollView.scrollOffset.y;
            var height = RowHeight();
            var tile = selected.Count > 0 ? selected[0] : -1;
            var row = tile < 0 ? -1 : tile / perRow;
            if (row < 0 || (row + 1) * height <= top || row * height >= top + scrollView.contentViewport.layout.height) tile = Math.Max(0, (int)(top / height)) * perRow;
            if (tile < items.Count && items[tile].Entry == PendingEntry) tile++;
            if (tile >= items.Count) return default;
            return new MultiBrowserScrollAnchor { Section = MultiBrowserSections.ZoomRoot, Path = vm.Catalogue.Entries[items[tile].Entry].Path, Dy = tile / perRow * height - top };
        }

        /// <summary>
        /// Cuts the tiles into rows of as many as the width holds and has the list show them, when that number changed or
        /// <paramref name="force"/>; a new row height rebuilds the list's rows. Whether it showed them
        /// </summary>
        private bool ShowRows(bool force)
        {
            var width = scrollView.layout.width;
            var fits = width > 0 ? Math.Max(1, (int)((width - ScrollbarWidth - RowPadding + Gap) / (tileSize + TileSides + Gap))) : perRow;
            if (fits == perRow && !force) return false;
            perRow = fits;
            rowIndices.Clear();
            for (var r = 0; r * perRow < items.Count; r++) rowIndices.Add(r);
            binding = true;
            if (List.fixedItemHeight != RowHeight())
            {
                List.fixedItemHeight = RowHeight();
                List.Rebuild();
            }
            else List.RefreshItems();

            binding = false;
            return true;
        }

        /// <summary>
        /// The shared preview cache holds the visible tiles and a row above and below them; it never shrinks (another grid may need it)
        /// </summary>
        private void GrowPreviewCache()
        {
            var viewport = scrollView.contentViewport.layout.height;
            if (!(viewport > 0)) return;
            var wanted = perRow * ((int)Math.Ceiling(viewport / RowHeight()) + 2);
            if (wanted <= previewCacheSize) return;
            previewCacheSize = wanted;
            AssetPreview.SetPreviewTextureCacheSize(wanted);
        }

        /// <summary>
        /// Row <paramref name="rowIndex"/> of the list: its tiles bound, tile elements added as a wider row needs them, the rest hidden
        /// </summary>
        private void BindRow(VisualElement row, int rowIndex)
        {
            var count = Math.Max(perRow, row.childCount);
            for (var k = 0; k < count; k++)
            {
                if (k >= row.childCount) row.Add(MakeTile());
                var tile = (Tile)row[k].userData;
                tiles.Add(tile);
                var index = rowIndex * perRow + k;
                if (k < perRow && index < items.Count) BindTile(tile, index);
                else
                {
                    tile.Root.style.display = DisplayStyle.None;
                    Unbind(tile);
                }
            }
        }

        /// <summary>
        /// A tile's elements: the preview square (image, kind tag, loader dot), the name, the folder line and the name field
        /// </summary>
        private VisualElement MakeTile()
        {
            var tile = new Tile { Root = new VisualElement() };
            tile.Root.userData = tile;
            tile.Root.AddToClassList("pb-grid-tile");
            var preview = new VisualElement();
            preview.AddToClassList("pb-grid-preview");
            tile.Root.Add(preview);
            tile.Image = new Image { scaleMode = ScaleMode.ScaleToFit };
            tile.Image.AddToClassList("pb-grid-image");
            preview.Add(tile.Image);
            tile.Tag = new Label();
            preview.Add(tile.Tag);
            tile.Dot = new VisualElement();
            preview.Add(tile.Dot);
            tile.Name = new Label();
            tile.Name.AddToClassList("pb-grid-name");
            tile.Root.Add(tile.Name);
            tile.Folder = new Label();
            tile.Folder.AddToClassList("pb-grid-folder");
            tile.Root.Add(tile.Folder);

            // Focus moving elsewhere in the window accepts the name; Enter and Esc are the window's keys (EndName). A rebind ends nothing:
            // hiding the field moves focus nowhere. No key the field had reaches the grid
            var field = new TextField();
            field.AddToClassList("pb-name-field");
            field.AddToClassList("pb-grid-name-field");
            field.style.display = DisplayStyle.None;
            tile.Root.Add(field);
            tile.Field = field;
            field.RegisterValueChangedCallback(e =>
            {
                if (field.style.display == DisplayStyle.Flex) namingText = e.newValue;
            });
            field.RegisterCallback<KeyDownEvent>(e => e.StopPropagation());
            field.RegisterCallback<FocusOutEvent>(e =>
            {
                if (binding || field.style.display != DisplayStyle.Flex || namingKey == null || e.relatedTarget == null ||
                    MultiBrowserUitkRowParts.InNameField(e.relatedTarget as VisualElement)) return;
                vm.OnNamed(namingText);
            });
            return tile.Root;
        }

        /// <summary>
        /// A tile shows item <paramref name="index"/>: its preview, the folder icon or its kind tag (in the corner over an image, in the
        /// middle without one), its marker's dot, the name (results: highlighted, the folder under it) or the name field
        /// </summary>
        private void BindTile(Tile tile, int index)
        {
            tile.Index = index;
            var item = items[index];
            var pending = item.Entry == PendingEntry;

            // The pending creation reads as the entry it becomes, from its extension
            var newFolder = pending && vm.NamingExtension == "";
            var e = !pending ? vm.Catalogue.Entries[item.Entry] : new MultiBrowserAssetCatalogue.Entry
            {
                Name = vm.NamingText + vm.NamingExtension, IsFolder = newFolder,
                Kind = newFolder ? MultiBrowserKind.Folder : MultiBrowserAssetCatalogue.KindOf(vm.NamingExtension ?? "", out _)
            };
            var root = tile.Root;
            root.style.display = DisplayStyle.Flex;
            root.style.width = tileSize + TileSides;
            root.style.height = tileSize + TileChromeHeight + (results ? FolderLineHeight : 0);
            root[0].style.width = tileSize;
            root[0].style.height = tileSize;
            root.EnableInClassList("pb-grid-tile--selected", selected.Contains(index));
            root.EnableInClassList("pb-grid-tile--cut", !pending && vm.Cut.Contains(e.Path));
            root.tooltip = pending ? "" : e.Path;

            // Only textures, materials, prefabs and models load their asset for a preview; a folder shows the folder icon
            var path = pending ? null : e.Path;
            if (path == null || path != tile.ImagePath)
            {
                tile.ImagePath = path;
                tile.Asset = null;
                tile.Waiting = false;
                Texture image = null;
                var icon = e.IsFolder;
                if (e.IsFolder) image = folderIcon;
                else if (path != null && (e.Kind == MultiBrowserKind.Texture || e.Kind == MultiBrowserKind.Material || e.Kind == MultiBrowserKind.Prefab ||
                                          e.Kind == MultiBrowserKind.Model))
                {
                    tile.Asset = AssetDatabase.LoadMainAssetAtPath(path);
                    if (tile.Asset != null) image = AssetPreview.GetAssetPreview(tile.Asset);
                    if (tile.Asset != null && image == null)
                    {
                        image = AssetPreview.GetMiniThumbnail(tile.Asset);
                        icon = true;
                        tile.Waiting = true;
                        poll.Resume();
                    }
                }

                tile.Image.image = image;
                tile.Image.EnableInClassList("pb-grid-image--icon", icon);
            }

            var hasImage = tile.Image.image != null;
            tile.Image.style.display = hasImage ? DisplayStyle.Flex : DisplayStyle.None;
            var tag = tile.Tag;
            tag.style.display = e.IsFolder ? DisplayStyle.None : DisplayStyle.Flex;
            tag.ClearClassList();
            tag.AddToClassList("pb-tag");
            tag.AddToClassList("pb-grid-tag");
            tag.AddToClassList(MultiBrowserUitkRowParts.KindClasses[(int)e.Kind]);
            tag.EnableInClassList("pb-grid-tag--large", !hasImage);
            tag.text = MultiBrowserUitkRowParts.TagText(e);

            // The marker's dot: the asset loader's, with its tooltip
            badges.Clear();
            if (!pending) vm.Catalogue.AddBadges(item.Entry, badges);
            var badge = badges.Find(b => b.Icon != null);
            tile.Dot.style.display = badge.Icon != null ? DisplayStyle.Flex : DisplayStyle.None;
            tile.Dot.ClearClassList();
            tile.Dot.AddToClassList("pb-grid-dot");
            tile.Dot.AddToClassList(MultiBrowserUitkRowParts.ColourClasses[(int)badge.Color]);
            tile.Dot.tooltip = badge.Detail == null ? badge.Tooltip : $"{badge.Tooltip} · {badge.Detail}";

            // The name field replaces the name in the named tile. A bind replaces the tiles, so the field gets the text and the focus
            // back; the first focus selects the text
            var editing = pending || !vm.NamingCreate && vm.NamingPath != null && string.Equals(e.Path, vm.NamingPath, StringComparison.OrdinalIgnoreCase);
            var field = tile.Field;
            field.style.display = editing ? DisplayStyle.Flex : DisplayStyle.None;
            tile.Name.style.display = editing ? DisplayStyle.None : DisplayStyle.Flex;
            tile.Folder.style.display = results ? DisplayStyle.Flex : DisplayStyle.None;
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

            if (item.SearchRow < 0)
            {
                tile.Name.text = e.Name;
                return;
            }

            // Results: the matched characters highlighted, the folder below the zoom root under the name (the zoom root's name for one
            // right in it, the full path outside it)
            var row = vm.Search.Rows[item.SearchRow];
            tile.Name.text = row.HighlightCount == 0 ? row.Label : MultiBrowserUitkRowParts.Highlighted(row.Label, row.NameStart, vm.Search.Highlights, row.HighlightStart, row.HighlightCount);
            var parent = e.Path.Substring(0, Math.Max(0, e.Path.LastIndexOf('/')));
            var zoomRoot = vm.ZoomRoot;
            tile.Folder.text = parent == zoomRoot ? zoomRoot.Substring(zoomRoot.LastIndexOf('/') + 1) :
                parent.StartsWith(zoomRoot + "/", StringComparison.OrdinalIgnoreCase) ? parent.Substring(zoomRoot.Length + 1) : parent;
        }

        /// <summary>
        /// A tile the list no longer shows: no item, no preview to wait for
        /// </summary>
        private static void Unbind(Tile tile)
        {
            tile.Index = -1;
            tile.ImagePath = null;
            tile.Asset = null;
            tile.Waiting = false;
        }

        /// <summary>
        /// Selects tile <paramref name="tile"/> as a click or a key does: alone, with <paramref name="shift"/> the range from the last
        /// plain pick (the pending tile left out), with <paramref name="ctrl"/> added or removed. Raises the selection and the anchor
        /// </summary>
        private void Select(int tile, bool shift, bool ctrl)
        {
            if (ctrl)
            {
                if (!selected.Remove(tile)) selected.Add(tile);
                pivot = tile;
            }
            else if (shift && pivot >= 0 && pivot < items.Count)
            {
                selected.Clear();
                var step = tile >= pivot ? 1 : -1;
                for (var t = pivot;; t += step)
                {
                    if (items[t].Entry >= 0) selected.Add(t);
                    if (t == tile) break;
                }
            }
            else
            {
                selected.Clear();
                selected.Add(tile);
                pivot = tile;
            }

            cursor = tile;
            foreach (var each in tiles)
                if (each.Index >= 0)
                    each.Root.EnableInClassList("pb-grid-tile--selected", selected.Contains(each.Index));
            ReportAnchor();
            vm.OnSelect(SelectedEntries());
        }

        /// <summary>
        /// The anchor moved (scrolled, another tile selected): the window keeps it as the current place's. Not while a bind sets the
        /// scroll or waits for its layout, nor for tiles of an older catalogue
        /// </summary>
        private void ReportAnchor()
        {
            if (vm != null && !binding && !scrollKeeper.Applying && !scrollKeeper.Waiting() && boundVersion == vm.Catalogue.Version) vm.OnScrolled(CaptureAnchor(default));
        }

        /// <summary>
        /// The selected entries, the focused one first; the pending tile left out
        /// </summary>
        private List<int> SelectedEntries()
        {
            var entries = new List<int>(selected.Count);
            foreach (var tile in selected)
                if (items[tile].Entry >= 0)
                    entries.Add(items[tile].Entry);
            return entries;
        }

        /// <summary>
        /// The item index of the tile under <paramref name="position"/> (world space), -1 for empty space: the gaps between tiles too
        /// </summary>
        private int TileAt(Vector2 position)
        {
            var local = scrollView.contentContainer.WorldToLocal(position);
            var height = RowHeight();
            if (local.y < 0 || local.x < RowPadding) return -1;
            var row = (int)(local.y / height);
            var column = (int)((local.x - RowPadding) / (tileSize + TileSides + Gap));
            var inTile = local.x - RowPadding - column * (tileSize + TileSides + Gap) <= tileSize + TileSides && local.y - row * height >= Gap;
            var index = row * perRow + column;
            return inTile && column < perRow && index < items.Count ? index : -1;
        }

        /// <summary>
        /// The first tile a key or a stand-in can select: the pending tile is never selected
        /// </summary>
        private int FirstTile() => items.Count > 0 && items[0].Entry == PendingEntry ? 1 : 0;

        /// <summary>
        /// A row of tiles and the gap above it; results add the folder line
        /// </summary>
        private float RowHeight() => tileSize + TileChromeHeight + (results ? FolderLineHeight : 0) + Gap;

        /// <summary>
        /// The scroll policy's reads: the rows, an anchor path's row (-1 = none), the selected tile's row; and the anchor once applied
        /// </summary>
        private int RowCount() => rowIndices.Count;

        private int RowOf(string path) => vm.Catalogue.IndexOfPath.TryGetValue(path, out var entry) && tileOf.TryGetValue(entry, out var tile) ? tile / perRow : -1;

        private int SelectedRow() => selected.Count > 0 ? selected[0] / perRow : -1;

        private void Applied(MultiBrowserScrollAnchor anchor) => vm.OnScrolled(CaptureAnchor(anchor));
    }
}
