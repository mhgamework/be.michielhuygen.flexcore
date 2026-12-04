using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The Places rail: the pinned, then the recent assets, as a column with its own scroll, or collapsed to a 28 px strip (a clock button,
    /// the Folders column's button, the pinned items as icons) whose clock opens the same list as a flyout over the asset view. Shows its
    /// VM and raises its callbacks; which row is selected is its own. The window places <see cref="Flyout"/> and the Folders flyout
    /// </summary>
    public sealed class MultiBrowserUitkRail : VisualElement
    {
        public sealed class VM
        {
            public MultiBrowserAssetCatalogue Catalogue;

            /// <summary>
            /// The pinned rows, then the recent ones (<see cref="MultiBrowserSearch.AddRailRows"/>)
            /// </summary>
            public List<MultiBrowserRailRow> Rows;

            /// <summary>
            /// The pinned paths: the row menu says Unpin for a pinned row
            /// </summary>
            public List<string> Pinned;

            /// <summary>
            /// The tab's zoom root: the row menu's Zoom out is off at Assets
            /// </summary>
            public string ZoomRoot;

            /// <summary>
            /// The tab's focused path: a selected row of another path is selected no more
            /// </summary>
            public string Focused;

            /// <summary>
            /// The collapsed strip instead of the column; with it, FlyoutOpen shows the list over the asset view
            /// </summary>
            public bool Strip;

            public bool FlyoutOpen;

            /// <summary>
            /// The strip's Places part shows: the clock, the divider and the pinned icons (the Places toggle is on)
            /// </summary>
            public bool PlacesShown;

            /// <summary>
            /// The strip's Folders button shows (the Folders toggle is on), highlighted while FoldersOpen: the Folders flyout is open
            /// </summary>
            public bool FoldersButton;

            public bool FoldersOpen;

            /// <summary>
            /// A name field is open in the window: the rows have no menu and do not drag
            /// </summary>
            public bool Naming;

            /// <summary>
            /// A row (an index into Rows) selected: a click, an arrow, a right-click, a strip icon
            /// </summary>
            public Action<int> OnSelect;

            /// <summary>
            /// A row clicked once with the left button, after its OnSelect
            /// </summary>
            public Action<int> OnClick;

            /// <summary>
            /// Double-click or Enter on a row
            /// </summary>
            public Action<int> OnOpen;

            /// <summary>
            /// The row menu, on the row OnSelect raised last; the menu path for Create
            /// </summary>
            public Action<MultiBrowserUitkAction, string> OnAction;

            /// <summary>
            /// The strip's clock button
            /// </summary>
            public Action OnClock;

            /// <summary>
            /// The strip's Folders button
            /// </summary>
            public Action OnFolders;
        }

        private const int RowHeight = 20;

        /// <summary>
        /// The list's items for the two section headers; every other item is an index into the VM's rows
        /// </summary>
        private const int PinnedHeader = -1;

        private const int RecentHeader = -2;

        /// <summary>
        /// The full Pinned + Recent list over the asset view while the strip's flyout is open; the window adds it to its root, last
        /// </summary>
        public readonly VisualElement Flyout = new VisualElement();

        private readonly ListView list;
        private readonly List<int> items = new List<int>();
        private readonly VisualElement strip;
        private readonly Button clock;
        private readonly Button foldersButton;
        private readonly VisualElement divider;
        private readonly VisualElement stripPins;
        private readonly Texture folderIcon = EditorGUIUtility.IconContent("Folder Icon").image;
        private VM vm;

        /// <summary>
        /// Set while Bind fills the list, so its selection events stay in
        /// </summary>
        private bool binding;

        /// <summary>
        /// The selected row by its section and asset path (None = no row): the row indices change with every bind
        /// </summary>
        private MultiBrowserSections selectedSection;

        private string selectedPath;

        /// <summary>
        /// The last press on the list was the pointer's, not a key: a header it selects takes back the selection it had
        /// </summary>
        private bool pointerSelects;

        public MultiBrowserUitkRail()
        {
            AddToClassList("pb-rail");
            Flyout.AddToClassList("pb-places-flyout");
            Flyout.style.display = DisplayStyle.None;

            // The strip: the clock, the Folders button, a divider, the pinned items as icons. Its buttons never take keyboard focus
            strip = new VisualElement();
            strip.AddToClassList("pb-rail-strip");
            Add(strip);
            clock = new Button(() => vm.OnClock()) { tooltip = "Pinned and recent", focusable = false };
            clock.AddToClassList("pb-icon-button");
            clock.AddToClassList("pb-rail-clock");
            clock.Add(new MultiBrowserUitkIcon(MultiBrowserUitkIcon.Shape.Clock));
            strip.Add(clock);
            foldersButton = new Button(() => vm.OnFolders()) { tooltip = "Folders", focusable = false };
            foldersButton.AddToClassList("pb-icon-button");
            foldersButton.AddToClassList("pb-rail-folders");
            foldersButton.Add(new MultiBrowserUitkIcon(MultiBrowserUitkIcon.Shape.Folder));
            strip.Add(foldersButton);
            divider = new VisualElement();
            divider.AddToClassList("pb-rail-divider");
            strip.Add(divider);
            stripPins = new VisualElement();
            stripPins.AddToClassList("pb-rail-strip-pins");
            strip.Add(stripPins);

            // The list: a header or a row per item. A row: folder icon or type tag, name, its folder dimmed; a header: its caption
            list = new ListView { fixedItemHeight = RowHeight, selectionType = SelectionType.Single, itemsSource = items };
            list.AddToClassList("pb-rail-list");
            Add(list);
            list.makeItem = () =>
            {
                var element = new VisualElement();
                element.AddToClassList("pb-rail-row");
                var icon = new Image { image = folderIcon };
                icon.AddToClassList("pb-rail-folder");
                element.Add(icon);
                element.Add(new Label());
                var name = new Label();
                name.AddToClassList("pb-rail-name");
                element.Add(name);
                var sub = new Label();
                sub.AddToClassList("pb-rail-sub");
                element.Add(sub);

                // A single left click on a row; a drag does not end in one
                element.RegisterCallback<ClickEvent>(e =>
                {
                    if (e.button == 0 && e.clickCount == 1 && element.userData is int index && index < items.Count && items[index] >= 0) vm.OnClick(items[index]);
                });
                return element;
            };
            list.bindItem = (element, index) =>
            {
                element.userData = index;
                var item = items[index];
                var header = item < 0;
                var name = (Label)element[2];
                element.EnableInClassList("pb-rail-row--header", header);
                name.EnableInClassList("pb-rail-header", header);
                if (header)
                {
                    element[0].style.display = DisplayStyle.None;
                    element[1].style.display = DisplayStyle.None;
                    element[3].style.display = DisplayStyle.None;
                    name.text = item == PinnedHeader ? "PINNED" : "RECENT";
                    element.tooltip = null;
                    return;
                }

                var row = vm.Rows[item];
                var entry = vm.Catalogue.Entries[row.Entry];
                element[0].style.display = entry.IsFolder ? DisplayStyle.Flex : DisplayStyle.None;
                var tag = (Label)element[1];
                tag.style.display = entry.IsFolder ? DisplayStyle.None : DisplayStyle.Flex;
                tag.ClearClassList();
                tag.AddToClassList("pb-tag");
                tag.AddToClassList(MultiBrowserUitkRowParts.KindClasses[(int)entry.Kind]);
                tag.text = MultiBrowserUitkRowParts.TagText(entry);
                name.text = entry.Name;
                var sub = (Label)element[3];
                sub.style.display = DisplayStyle.Flex;
                sub.text = row.Folder;
                element.tooltip = entry.Path;
            };

            // A header takes no selection: a key that lands on one goes on to the next row in its direction (else back the other way), a
            // click on one leaves the selection as it was. Enter or a double-click on a row opens it
            list.RegisterCallback<PointerDownEvent>(_ => pointerSelects = true, TrickleDown.TrickleDown);
            list.RegisterCallback<KeyDownEvent>(_ => pointerSelects = false, TrickleDown.TrickleDown);
            list.RegisterCallback<NavigationMoveEvent>(_ => pointerSelects = false, TrickleDown.TrickleDown);
            list.selectedIndicesChanged += _ =>
            {
                if (binding) return;
                var index = list.selectedIndex;
                if (index >= 0 && items[index] < 0)
                {
                    var from = -1;
                    for (var i = 0; i < items.Count && from < 0; i++)
                        if (items[i] >= 0 && vm.Rows[items[i]].Section == selectedSection &&
                            vm.Catalogue.Entries[vm.Rows[items[i]].Entry].Path == selectedPath)
                            from = i;
                    var next = -1;
                    var step = index > from ? 1 : -1;
                    for (var pass = 0; pass < 2 && next < 0 && !pointerSelects; pass++, step = -step)
                        for (var i = index + step; i >= 0 && i < items.Count && next < 0; i += step)
                            if (items[i] >= 0)
                                next = i;
                    if (next < 0) list.SetSelectionWithoutNotify(from >= 0 ? new[] { from } : Array.Empty<int>());
                    else
                    {
                        list.SetSelection(next);
                        list.ScrollToItem(next);
                    }

                    return;
                }

                var item = index >= 0 ? items[index] : -1;
                selectedSection = item >= 0 ? vm.Rows[item].Section : MultiBrowserSections.None;
                selectedPath = item >= 0 ? vm.Catalogue.Entries[vm.Rows[item].Entry].Path : null;
                if (item >= 0) vm.OnSelect(item);
            };
            list.itemsChosen += _ =>
            {
                if (list.selectedIndex >= 0 && items[list.selectedIndex] >= 0) vm.OnOpen(items[list.selectedIndex]);
            };

            // Drag out carries the row's asset; the rail takes no drops
            list.canStartDrag += _ => !vm.Naming && list.selectedIndex >= 0 && items[list.selectedIndex] >= 0;
            list.setupDragAndDrop += _ =>
                MultiBrowserUitkRowParts.DragOut(vm.Catalogue, new List<int> { vm.Rows[items[list.selectedIndex]].Entry });
            list.dragAndDropUpdate += _ => DragVisualMode.Rejected;
            list.handleDrop += _ => DragVisualMode.Rejected;

            // The row menu on a row, which becomes the selection; none on a header or empty space
            list.AddManipulator(new ContextualMenuManipulator(e =>
            {
                if (vm.Naming) return;
                var index = (int)(list.Q<ScrollView>().contentContainer.WorldToLocal(e.mousePosition).y / RowHeight);
                var rowElement = list.GetRootElementForIndex(index);
                if (rowElement == null || !rowElement.worldBound.Contains(e.mousePosition) || items[index] < 0) return;
                var row = items[index];
                if (list.selectedIndex != index) list.SetSelection(index);
                else vm.OnSelect(row);
                MultiBrowserUitkRowParts.AppendRowMenu(e.menu, vm.Catalogue, new List<int> { vm.Rows[row].Entry }, vm.Pinned, vm.ZoomRoot, vm.OnAction);
            }));

            // Esc reaches the list as a cancel, which clears its selection; the window's keys alone decide what Esc does here
            list.RegisterCallback<NavigationCancelEvent>(e => e.StopPropagation(), TrickleDown.TrickleDown);
        }

        /// <summary>
        /// Shows <paramref name="vm"/>: a Pinned header and its rows, a Recent header and its rows; the column or the strip, the flyout
        /// open or not. The selected row stays selected while it still shows and is the focused path
        /// </summary>
        public void Bind(VM vm)
        {
            this.vm = vm;
            binding = true;
            items.Clear();
            items.Add(PinnedHeader);
            var reselect = -1;
            for (var r = 0; r < vm.Rows.Count; r++)
            {
                var row = vm.Rows[r];
                if (row.Section == MultiBrowserSections.Recent && !items.Contains(RecentHeader)) items.Add(RecentHeader);
                var path = vm.Catalogue.Entries[row.Entry].Path;
                if (row.Section == selectedSection && path == selectedPath && path == vm.Focused) reselect = items.Count;
                items.Add(r);
            }

            if (!items.Contains(RecentHeader)) items.Add(RecentHeader);
            if (reselect < 0)
            {
                selectedSection = MultiBrowserSections.None;
                selectedPath = null;
            }

            list.RefreshItems();
            list.SetSelectionWithoutNotify(reselect >= 0 ? new[] { reselect } : Array.Empty<int>());
            binding = false;

            // The column, or the strip with the list in the flyout sized to its rows (the window caps its height)
            EnableInClassList("pb-rail--strip", vm.Strip);
            strip.style.display = vm.Strip ? DisplayStyle.Flex : DisplayStyle.None;
            Flyout.style.display = vm.Strip && vm.FlyoutOpen ? DisplayStyle.Flex : DisplayStyle.None;
            clock.EnableInClassList("pb-rail-clock--open", vm.FlyoutOpen);
            clock.Q<MultiBrowserUitkIcon>().MarkDirtyRepaint();
            foldersButton.EnableInClassList("pb-rail-folders--open", vm.FoldersOpen);
            foldersButton.Q<MultiBrowserUitkIcon>().MarkDirtyRepaint();
            if (vm.Strip && list.parent != Flyout) Flyout.Add(list);
            else if (!vm.Strip && list.parent != this) Add(list);
            list.style.height = vm.Strip ? items.Count * RowHeight : StyleKeyword.Null;
            if (!vm.Strip) return;

            // The strip's parts: the clock and the pinned items as icons while Places shows (each icon as a click on its row), the Folders
            // button while Folders is on
            var places = vm.PlacesShown ? DisplayStyle.Flex : DisplayStyle.None;
            clock.style.display = places;
            divider.style.display = places;
            stripPins.style.display = places;
            foldersButton.style.display = vm.FoldersButton ? DisplayStyle.Flex : DisplayStyle.None;
            stripPins.Clear();
            for (var r = 0; r < vm.Rows.Count && vm.Rows[r].Section == MultiBrowserSections.Pinned; r++)
            {
                var row = r;
                var entry = vm.Catalogue.Entries[vm.Rows[r].Entry];
                var path = entry.Path;
                var pin = new Button(() =>
                {
                    selectedSection = MultiBrowserSections.Pinned;
                    selectedPath = path;
                    this.vm.OnSelect(row);
                    this.vm.OnClick(row);
                }) { tooltip = entry.Path, focusable = false };
                pin.AddToClassList("pb-icon-button");
                pin.AddToClassList("pb-rail-pin");
                if (entry.IsFolder)
                {
                    var icon = new Image { image = folderIcon };
                    icon.AddToClassList("pb-rail-folder");
                    pin.Add(icon);
                }
                else
                {
                    var tag = new Label(MultiBrowserUitkRowParts.TagText(entry));
                    tag.AddToClassList("pb-tag");
                    tag.AddToClassList(MultiBrowserUitkRowParts.KindClasses[(int)entry.Kind]);
                    pin.Add(tag);
                }

                stripPins.Add(pin);
            }
        }

        /// <summary>
        /// Whether the selected row is <paramref name="path"/>: the rail shows the tab's selection, so the asset view needs no stand-in
        /// </summary>
        public bool Shows(string path) => selectedPath != null && selectedPath == path;

        /// <summary>
        /// Keyboard focus to the list (the strip's clock). A flyout this bind opened has no layout yet and takes focus a tick later
        /// </summary>
        public void FocusList()
        {
            list.Focus();
            var focused = list.focusController?.focusedElement as VisualElement;
            if (focused != list && !list.Contains(focused)) list.schedule.Execute(() => list.Focus());
        }

        /// <summary>
        /// Whether <paramref name="element"/> is the rail, its flyout or inside either: an event's target
        /// </summary>
        public bool Holds(VisualElement element) => element != null && (element == this || Contains(element) || element == Flyout || Flyout.Contains(element));
    }
}
