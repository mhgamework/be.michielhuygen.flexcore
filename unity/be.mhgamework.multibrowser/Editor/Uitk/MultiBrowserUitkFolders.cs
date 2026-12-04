using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The Folders column, the second-level zoom: the zoom root and the folders below it as a tree, each with its count dimmed, the
    /// Contents folder (the one the views show) selected, while searching the folders without a hit dimmed. A column in the bottom dock,
    /// a flyout in the side dock (the window places it). Shows its VM and raises its callbacks; its scroll is its own
    /// </summary>
    public sealed class MultiBrowserUitkFolders : VisualElement
    {
        public sealed class VM
        {
            public MultiBrowserAssetCatalogue Catalogue;

            /// <summary>
            /// A folder of the catalogue: the tree's one top row, always open
            /// </summary>
            public string ZoomRoot;

            public bool HideThirdParty;
            public List<string> Expanded;

            /// <summary>
            /// The Contents folder, which the views show: the selected row
            /// </summary>
            public string Folder;

            /// <summary>
            /// The tab's focused path: a click on the selected folder while something else is focused selects it again
            /// </summary>
            public string Focused;

            /// <summary>
            /// Per catalogue entry the count a folder's row shows dimmed after its name, none for 0: the files below it
            /// (<see cref="MultiBrowserController.FilesBelow"/>), while searching the hits at or below it
            /// (<see cref="MultiBrowserSearchOutput.Matches"/>)
            /// </summary>
            public int[] Counts;

            /// <summary>
            /// A folder whose count is 0 is dimmed: it holds no hit
            /// </summary>
            public bool Searching;

            /// <summary>
            /// The pinned paths: the row menu says Unpin for a pinned folder
            /// </summary>
            public List<string> Pinned;

            /// <summary>
            /// The cut assets' paths: their rows show dimmed
            /// </summary>
            public HashSet<string> Cut;

            /// <summary>
            /// A name field is open in the window: the rows have no menu and do not drag
            /// </summary>
            public bool Naming;

            /// <summary>
            /// A folder (its entry) selected: a click, an arrow, a right-click
            /// </summary>
            public Action<int> OnSelect;

            /// <summary>
            /// A folder below the zoom root expanded or collapsed
            /// </summary>
            public Action<string, bool> OnExpanded;

            /// <summary>
            /// Enter on the selected folder
            /// </summary>
            public Action<int> OnOpen;

            /// <summary>
            /// The row menu, on the folder OnSelect raised last; the menu path for Create
            /// </summary>
            public Action<MultiBrowserUitkAction, string> OnAction;

            /// <summary>
            /// A drag over a folder row's entry, and its drop
            /// </summary>
            public MultiBrowserUitkDropHandler OnDrop;
        }

        private readonly TreeView tree;
        private readonly ScrollView scroll;
        private readonly List<int> folders = new List<int>();
        private readonly Texture folderIcon = EditorGUIUtility.IconContent("Folder Icon").image;
        private VM vm;

        /// <summary>
        /// The bound zoom root's entry: its expand state is not reported, it is always open
        /// </summary>
        private int root;

        /// <summary>
        /// Set while Bind fills the tree, so its expand and selection events stay in; and while OnSelect runs, so the window's rebind
        /// leaves the rows it raised from alone
        /// </summary>
        private bool binding;

        private bool selecting;

        /// <summary>
        /// The tree's last press was a double-click and no key came since: the folder it chooses comes from it, not from Enter
        /// </summary>
        private bool doubleClicked;

        /// <summary>
        /// The catalogue version the rows were built from: after a swap their entry ids are stale until the next Bind
        /// </summary>
        private int boundVersion = -1;

        /// <summary>
        /// The folder last scrolled into view: a bind scrolls only to another one, the user's scrolling stays
        /// </summary>
        private string scrolledTo;

        public MultiBrowserUitkFolders()
        {
            AddToClassList("pb-folders");
            var header = new Label("Folders");
            header.AddToClassList("pb-folders-header");
            Add(header);

            // Ids and items are entry indices
            tree = new TreeView { fixedItemHeight = 22, selectionType = SelectionType.Single };
            tree.AddToClassList("pb-folders-tree");
            Add(tree);
            scroll = tree.Q<ScrollView>();
            tree.makeItem = () =>
            {
                var element = new VisualElement();
                element.AddToClassList("pb-folders-row");
                var icon = new Image { image = folderIcon };
                icon.AddToClassList("pb-folder-icon");
                element.Add(icon);
                var name = new Label();
                name.AddToClassList("pb-folders-name");
                element.Add(name);
                var count = new Label();
                count.AddToClassList("pb-folders-count");
                element.Add(count);

                // A click on the selected folder changes no selection, but takes it back from a row of the asset view
                element.RegisterCallback<ClickEvent>(e =>
                {
                    if (e.button == 0 && element.userData is int entry && vm.Catalogue.Entries[entry].Path != vm.Focused) Select(entry);
                });
                return element;
            };
            tree.bindItem = (element, index) =>
            {
                var entry = tree.GetIdForIndex(index);
                element.userData = entry;
                var count = vm.Counts[entry];
                ((Label)element[1]).text = vm.Catalogue.Entries[entry].Name;
                ((Label)element[2]).text = count > 0 ? count.ToString() : "";
                element.EnableInClassList("pb-folders-row--dim", vm.Searching && count == 0);
                element.EnableInClassList("pb-folders-row--cut", vm.Cut.Contains(vm.Catalogue.Entries[entry].Path));
            };
            tree.selectedIndicesChanged += _ =>
            {
                if (!binding && tree.selectedIndex >= 0) Select(tree.GetIdForIndex(tree.selectedIndex));
            };

            // Enter opens the folder; a double-click opens or closes it in the tree (the zoom root stays open)
            tree.RegisterCallback<KeyDownEvent>(_ => doubleClicked = false, TrickleDown.TrickleDown);
            tree.RegisterCallback<PointerDownEvent>(e => doubleClicked = e.button == 0 && e.clickCount == 2, TrickleDown.TrickleDown);
            tree.itemsChosen += _ =>
            {
                if (tree.selectedIndex < 0) return;
                var id = tree.GetIdForIndex(tree.selectedIndex);
                if (!doubleClicked) vm.OnOpen(id);
                else if (id != root && tree.viewController.HasChildren(id))
                {
                    if (tree.IsExpanded(id)) tree.CollapseItem(id, false, true);
                    else tree.ExpandItem(id, false, true);
                }
            };
            tree.itemExpandedChanged += args =>
            {
                if (binding || args.id == root) return;
                var entries = vm.Catalogue.Entries;
                var last = args.isAppliedToAllChildren ? entries[args.id].End : args.id + 1;
                for (var i = args.id; i < last; i++)
                    if (entries[i].IsFolder)
                        vm.OnExpanded(entries[i].Path, args.isExpanded);
            };

            // Drag out carries the folder. Drag in, drop-on: a drag goes onto the folder row under the pointer, where the window answers;
            // empty space takes none. The target folder's row lights up
            tree.canStartDrag += _ => !vm.Naming && tree.selectedIndex >= 0;
            tree.setupDragAndDrop += _ => MultiBrowserUitkRowParts.DragOut(vm.Catalogue, new List<int> { tree.GetIdForIndex(tree.selectedIndex) });
            var treeDrop = new MultiBrowserUitkViewDrop(tree, tree.GetIdForIndex, id => tree.viewController.GetIndexForId(id));
            Func<HandleDragAndDropArgs, bool, DragVisualMode> drop = (args, perform) =>
            {
                // No drops onto rows of an older catalogue (stale entries)
                var over = vm == null || boundVersion != vm.Catalogue.Version ? -1 : treeDrop.RowAt(args.position);
                var folder = -1;
                string label = null;
                var mode = over >= 0 && over < vm.Catalogue.Entries.Count ? vm.OnDrop(args.dragAndDropData, over, treeDrop.Ctrl, perform, out folder, out label) : DragVisualMode.Rejected;
                treeDrop.Show(perform ? -1 : over, perform ? -1 : folder, perform ? null : label, args.position);
                return mode;
            };
            tree.dragAndDropUpdate += args => drop(args, false);
            tree.handleDrop += args => drop(args, true);

            // The row menu on a row, which becomes the selection; none on empty space
            tree.AddManipulator(new ContextualMenuManipulator(e =>
            {
                if (vm.Naming) return;
                var index = (int)(scroll.contentContainer.WorldToLocal(e.mousePosition).y / tree.fixedItemHeight);
                var rowElement = tree.GetRootElementForIndex(index);
                if (rowElement == null || !rowElement.worldBound.Contains(e.mousePosition)) return;
                var entry = tree.GetIdForIndex(index);
                if (tree.selectedIndex != index) tree.SetSelection(index);
                else if (vm.Catalogue.Entries[entry].Path != vm.Focused) Select(entry);
                MultiBrowserUitkRowParts.AppendRowMenu(e.menu, vm.Catalogue, new List<int> { entry }, vm.Pinned, vm.ZoomRoot, vm.OnAction);
            }));

            // Alt+Left / Right are the window's back / forward; Esc reaches the tree as a cancel, which clears its selection: the
            // window's keys alone decide what Esc does here
            tree.RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (e.altKey && (e.direction == NavigationMoveEvent.Direction.Left || e.direction == NavigationMoveEvent.Direction.Right)) e.StopPropagation();
            }, TrickleDown.TrickleDown);
            tree.RegisterCallback<NavigationCancelEvent>(e => e.StopPropagation(), TrickleDown.TrickleDown);
        }

        /// <summary>
        /// Shows <paramref name="vm"/>: the zoom root open, the tab's expanded folders below it open, the rest collapsed, the folder
        /// selected and scrolled into view when it is another one than last time. During this view's own OnSelect only the dimming is
        /// redrawn: the rows already are what the selection was made on
        /// </summary>
        public void Bind(VM vm)
        {
            this.vm = vm;
            if (selecting)
            {
                tree.RefreshItems();
                return;
            }

            var entries = vm.Catalogue.Entries;
            var indexOfPath = vm.Catalogue.IndexOfPath;
            root = indexOfPath[vm.ZoomRoot];
            var selected = indexOfPath.TryGetValue(vm.Folder, out var folder) && folder >= root && folder < entries[root].End ? folder : root;

            // One pass in tree order: every folder goes into its parent's child list, which exists already
            binding = true;
            var offset = scroll.scrollOffset;
            folders.Clear();
            MultiBrowserSearch.AddFolders(vm.Catalogue, root, vm.HideThirdParty, folders);
            var childLists = new List<TreeViewItemData<int>>[entries[root].End - root];
            childLists[0] = new List<TreeViewItemData<int>>();
            foreach (var i in folders)
            {
                childLists[i - root] = new List<TreeViewItemData<int>>();
                childLists[entries[i].Parent - root].Add(new TreeViewItemData<int>(i, i, childLists[i - root]));
            }

            tree.SetRootItems(new List<TreeViewItemData<int>> { new TreeViewItemData<int>(root, root, childLists[0]) });
            tree.CollapseAll();
            tree.ExpandItem(root, false, false);
            foreach (var path in vm.Expanded)
                if (indexOfPath.TryGetValue(path, out var expanded) && expanded > root && expanded < entries[root].End && childLists[expanded - root] != null)
                    tree.ExpandItem(expanded, false, false);
            tree.Rebuild();
            tree.SetSelectionByIdWithoutNotify(new[] { selected });
            scroll.scrollOffset = offset;
            boundVersion = vm.Catalogue.Version;
            binding = false;

            // Another folder: into view once the rows are laid out
            if (vm.Folder == scrolledTo) return;
            scrolledTo = vm.Folder;
            tree.schedule.Execute(() =>
            {
                if (tree.selectedIndex >= 0) tree.ScrollToItem(tree.selectedIndex);
            });
        }

        /// <summary>
        /// Whether Right on the selected folder opens it (it has folders and is collapsed); else Right goes on to the asset view
        /// </summary>
        public bool ExpandsOnRight()
        {
            if (tree.selectedIndex < 0) return false;
            var id = tree.GetIdForIndex(tree.selectedIndex);
            return tree.viewController.HasChildren(id) && !tree.IsExpanded(id);
        }

        /// <summary>
        /// Keyboard focus to the tree, on its selected folder. A flyout this bind opened has no layout yet and takes focus a tick later
        /// </summary>
        public void FocusTree()
        {
            tree.Focus();
            var focused = tree.focusController?.focusedElement as VisualElement;
            if (focused != tree && !tree.Contains(focused)) tree.schedule.Execute(() => tree.Focus());
        }

        /// <summary>
        /// Raises OnSelect; the window's rebind meanwhile leaves the rows alone
        /// </summary>
        private void Select(int entry)
        {
            selecting = true;
            vm.OnSelect(entry);
            selecting = false;
        }
    }
}
