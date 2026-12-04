using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The UI Toolkit browser window, one tab, the shell of its views: shows its tab state and settings through the top bar, the Places
    /// rail, the Folders column, the rows, the filter bar and the detail pane, arranges them as the side or the bottom dock, and turns their
    /// callbacks, its keys and Unity's Edit menu commands into tab state and setting changes and calls on the host's
    /// <see cref="MultiBrowserController"/>. Every instance is one Unity tab with its own state
    /// </summary>
    public sealed class MultiBrowserUitkWindow : EditorWindow
    {
        /// <summary>
        /// Unity's Edit menu items and their shortcuts (F2, Ctrl+D, Del, Ctrl+X, Ctrl+C, Ctrl+V) reach the focused window as these commands
        /// </summary>
        private static readonly Dictionary<string, MultiBrowserUitkAction> commandActions = new Dictionary<string, MultiBrowserUitkAction>
        {
            { "Rename", MultiBrowserUitkAction.Rename },
            { "Duplicate", MultiBrowserUitkAction.Duplicate },
            { "Delete", MultiBrowserUitkAction.Delete },
            { "SoftDelete", MultiBrowserUitkAction.Delete },
            { "Cut", MultiBrowserUitkAction.Cut },
            { "Copy", MultiBrowserUitkAction.Copy },
            { "Paste", MultiBrowserUitkAction.Paste }
        };

        /// <summary>
        /// UI Toolkit hands a command no element stopped to every IMGUI container, and a stopped validate counts as valid: this internal
        /// flag of the event (Unity 6) is the only way to refuse one that the IMGUI containers then never see
        /// </summary>
        private static readonly PropertyInfo propagateToImgui = typeof(EventBase).GetProperty("propagateToIMGUI", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>
        /// The smallest side dock: its top row fits (the Places and Folders toggles, back / forward, the search field at its min-width with
        /// its toggles, Locate, ⋯: 434 px). The bottom dock is as wide as its shown Places and Folders columns and the list at their widths,
        /// as high as this
        /// </summary>
        private static readonly Vector2 minSideSize = new Vector2(442, 320);

        /// <summary>
        /// The bottom dock's Places rail and Folders column widths; the side dock's rail is the style sheet's strip, its Folders flyout the
        /// style sheet's too
        /// </summary>
        private const float RailWidth = 200;

        private const float FoldersWidth = 260;

        /// <summary>
        /// The list's minimum beside the details pane in the bottom dock (Status, Type, Size and Modified at their widths, the scrollbar
        /// and 120 px of Name), and above it in the side dock (its header, five rows and the footer)
        /// </summary>
        private const float ListMinWidth = 480;

        private const float ListMinHeight = 160;

        /// <summary>
        /// Below these the details pane (with the filter bar on top) hides instead of shrinking further: its width in the bottom dock,
        /// its height in the side dock
        /// </summary>
        private const float MinDetailWidth = 240;

        private const float MinDetailHeight = 180;

        /// <summary>
        /// A selection the keys move settles this long after the last move, so holding an arrow builds no inspector and hands Unity's
        /// Selection no asset per row passed
        /// </summary>
        private const long SettleDelayMs = 120;

        [SerializeField] private MultiBrowserTabState tab = new MultiBrowserTabState();
        [SerializeField] private MultiBrowserUitkRowsState rowsState = new MultiBrowserUitkRowsState();

        /// <summary>
        /// The top bar's sidebar toggle: the Places rail (the bottom dock's column, the side dock's strip) shows
        /// </summary>
        [SerializeField] private bool placesShown = true;

        /// <summary>
        /// The top bar's Folders toggle: the Folders column (the bottom dock's column, the side dock's strip button and flyout) is on, and
        /// the views show the Contents folder (<see cref="ShownFolder"/>)
        /// </summary>
        [SerializeField] private bool foldersShown;

        /// <summary>
        /// The ⋯ menu's settings besides Control Unity selection (in the tab)
        /// </summary>
        [SerializeField] private bool detailsOn = true;

        /// <summary>
        /// The details pane embeds the asset's inspector editors; off, it builds none (the embedded editors are the pane's shaky part)
        /// </summary>
        [SerializeField] private bool inlineInspector = true;

        [SerializeField] private MultiBrowserUitkLayout layout;

        /// <summary>
        /// The dock shown: the Layout setting, or with Auto the window's shape (<see cref="MultiBrowserAutoDock"/>, which needs the last
        /// one for its hysteresis). Kept across a domain reload, so a window near the line comes back as it was
        /// </summary>
        [SerializeField] private MultiBrowserDock dock;

        /// <summary>
        /// The folder picked in the Folders column, inside the zoom root: the views show it while the column is on. Kept while the column
        /// is off, so showing it again returns there
        /// </summary>
        [SerializeField] private string contentsFolder = "";

        /// <summary>
        /// The Grid's tile size: the status bar's slider while Grid shows, Ctrl+mouse wheel over the grid
        /// </summary>
        [SerializeField] private int tileSize = MultiBrowserUitkGrid.DefaultTileSize;

        private MultiBrowserController controller;
        private StyleSheet styleSheet;

        /// <summary>
        /// The side dock's Places and Folders flyouts are open; at most one at a time
        /// </summary>
        [NonSerialized] private bool placesOpen;

        [NonSerialized] private bool foldersOpen;

        /// <summary>
        /// The Folders column had keyboard focus last of the two lists: a blur to nothing gives it back there
        /// </summary>
        [NonSerialized] private bool foldersFocused;

        /// <summary>
        /// The views' rebuild for a folder the arrow keys picked in the Folders column, waiting <see cref="SettleDelayMs"/> after the last
        /// pick
        /// </summary>
        private IVisualElementScheduledItem pendingPick;

        private MultiBrowserUitkTopBar topBar;
        private MultiBrowserUitkRail rail;
        private MultiBrowserUitkFolders folders;
        private MultiBrowserUitkRows rows;
        private MultiBrowserUitkFilterBar filterBar;
        private MultiBrowserUitkDetailPane pane;
        private Label footer;

        /// <summary>
        /// The status bar's view switch, by <see cref="MultiBrowserView"/>: the tab's view highlighted
        /// </summary>
        private readonly Button[] viewButtons = new Button[3];

        /// <summary>
        /// The status bar's tile size slider at its right, shown while the tab's view is Grid
        /// </summary>
        private SliderInt tileSlider;

        /// <summary>
        /// The shown folder's direct children, which List and Grid show: the footer counts them
        /// </summary>
        private readonly List<int> listed = new List<int>();

        private readonly MultiBrowserUitkTopBar.VM topBarVm = new MultiBrowserUitkTopBar.VM();
        private readonly MultiBrowserUitkRail.VM railVm = new MultiBrowserUitkRail.VM { Rows = new List<MultiBrowserRailRow>() };
        private readonly MultiBrowserUitkFolders.VM foldersVm = new MultiBrowserUitkFolders.VM();
        private readonly MultiBrowserUitkRows.VM rowsVm = new MultiBrowserUitkRows.VM();
        private readonly MultiBrowserUitkFilterBar.VM filterBarVm = new MultiBrowserUitkFilterBar.VM();
        private readonly MultiBrowserUitkDetailPane.VM paneVm = new MultiBrowserUitkDetailPane.VM();
        private readonly MultiBrowserSearchOutput search = new MultiBrowserSearchOutput();
        private readonly MultiBrowserChipCounts chipCounts = new MultiBrowserChipCounts();
        private readonly List<MultiBrowserChip> chipsOn = new List<MultiBrowserChip>();
        private readonly MultiBrowserAssetDetails details = new MultiBrowserAssetDetails();

        /// <summary>
        /// The asset whose name the rows' name field edits, null for none; not kept across a domain reload
        /// </summary>
        [NonSerialized] private string renaming;

        /// <summary>
        /// What the shown rows were built from; a part's version that moved shows the tab again
        /// </summary>
        [NonSerialized] private int shownCatalogueVersion;

        [NonSerialized] private int shownSettingsVersion;

        /// <summary>
        /// The count of the controller's moves the tab and the Contents folder follow already (the moves version, <see cref="FollowMoves"/>)
        /// </summary>
        [NonSerialized] private int followedMoves;

        /// <summary>
        /// The controller's navigate to request count this window took or noted last (<see cref="MultiBrowserController.NavigateVersion"/>)
        /// </summary>
        [NonSerialized] private int handledNavigate;

        /// <summary>
        /// The clipboard version the rows show; its cut paths, dimmed in the rows and the Folders column
        /// </summary>
        [NonSerialized] private int shownClipboardVersion;

        private readonly HashSet<string> cutPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The usages version and cache state the tab and the progress texts show. While the cache builds, its version moves per
        /// percent: only the progress texts follow
        /// </summary>
        [NonSerialized] private int shownUsagesVersion;

        private MultiBrowserAssetUsagesCache.State shownUsagesState;
        [NonSerialized] private bool unusedOn;

        /// <summary>
        /// The footer's counts; <see cref="ShowFooter"/> adds the selection count or the usages cache's wait
        /// </summary>
        [NonSerialized] private string footerText = "";

        /// <summary>
        /// The path the detail pane shows: the focused path once the selection settled ("" = the shown folder)
        /// </summary>
        [NonSerialized] private string paneFocus = "";

        /// <summary>
        /// <see cref="SettleSelection"/> for a selection the keys moved, waiting <see cref="SettleDelayMs"/> after the last move
        /// </summary>
        private IVisualElementScheduledItem pendingSettle;

        /// <summary>
        /// Set by a key and cleared by a mouse button: whether the keys moved the selection
        /// </summary>
        [NonSerialized] private bool keySelects;

        /// <summary>
        /// Set from a key the window takes until the next key. Unity sends that key's character half and its navigation event after it,
        /// to the element focused by then, which may be the one the key gave focus to (Enter from the search field reaching the list as
        /// a submit); both go to no one. Not kept across a domain reload
        /// </summary>
        [NonSerialized] private bool keyTaken;

        /// <summary>
        /// The object this window last handed to Unity's Selection (Browser → Unity, Open's and Open in Inspector's hand-over, a created
        /// asset, the selection a creation gave back): Both ways takes a change to it as the browser's own. Forgotten at another change
        /// </summary>
        [NonSerialized] private UnityEngine.Object handedToUnity;

        /// <summary>
        /// The pane's entry, the catalogue, LFS and pins versions it was described at (-1 = describe again), the usages version and
        /// cache state
        /// </summary>
        [NonSerialized] private int detailEntry = -1;

        [NonSerialized] private int detailVersion = -1;
        [NonSerialized] private int detailUsagesVersion = -1;
        private MultiBrowserAssetUsagesCache.State detailUsagesState;
        [NonSerialized] private bool detailHideThirdParty;

        /// <summary>
        /// The shown file's usages asked again, to see whether a usages version move changed its answer
        /// </summary>
        private readonly MultiBrowserUsages usagesProbe = new MultiBrowserUsages();

        /// <summary>
        /// A new window each time, docked next to an open one: several windows are several tabs. The first one floats, at a size with
        /// room for the tree and the detail pane (Unity's default float is 321x552)
        /// </summary>
        [MenuItem("Window/Project Browser (UI Toolkit)")]
        private static void Open()
        {
            var docksNextToOne = HasOpenInstances<MultiBrowserUitkWindow>();
            var window = CreateWindow<MultiBrowserUitkWindow>(typeof(MultiBrowserUitkWindow));
            if (!docksNextToOne) window.position = new Rect(window.position.position, new Vector2(1100, 680));
        }

        /// <summary>
        /// Ctrl+K: the search field. A shortcut of this window, so it beats Unity Search's global Ctrl+K while the window has focus
        /// </summary>
        [Shortcut("Project Browser (UI Toolkit)/Search", typeof(MultiBrowserUitkWindow), KeyCode.K, ShortcutModifiers.Action)]
        private static void SearchShortcut(ShortcutArguments args) => ((MultiBrowserUitkWindow)args.context).topBar?.FocusSearch();

        /// <summary>
        /// Ctrl+I: the details pane on or off, as the ⋯ menu's item. A shortcut of this window, so it also works from a text field
        /// </summary>
        [Shortcut("Project Browser (UI Toolkit)/Details pane", typeof(MultiBrowserUitkWindow), KeyCode.I, ShortcutModifiers.Action)]
        private static void DetailsShortcut(ShortcutArguments args)
        {
            var window = (MultiBrowserUitkWindow)args.context;
            window.topBarVm.OnDetails?.Invoke(!window.detailsOn);
        }

        /// <summary>
        /// Ctrl+P: pins the selection, or unpins it when all of it is pinned. A shortcut of this window, so it beats Unity's global Ctrl+P
        /// (Play) while the window has focus
        /// </summary>
        [Shortcut("Project Browser (UI Toolkit)/Pin", typeof(MultiBrowserUitkWindow), KeyCode.P, ShortcutModifiers.Action)]
        private static void PinShortcut(ShortcutArguments args)
        {
            var window = (MultiBrowserUitkWindow)args.context;
            window.RunAction(MultiBrowserUitkAction.Pin, window.tab.Selected, null);
        }

        /// <summary>
        /// Unity's Selection changes reach <see cref="OnUnitySelectionChanged"/> while the window lives (Both ways)
        /// </summary>
        private void OnEnable()
        {
            Selection.selectionChanged += OnUnitySelectionChanged;
        }

        /// <summary>
        /// Closing the window and an assembly reload: the pane's editors go, this window's creation is cancelled, the window leaves the
        /// controller
        /// </summary>
        private void OnDisable()
        {
            Selection.selectionChanged -= OnUnitySelectionChanged;
            pane?.Close();
            if (controller == null) return;
            if (ReferenceEquals(UnityAssetCreateMenuHackApi.Owner, this)) controller.FinishCreate(null);
            controller.DisconnectWindow(GetInstanceID());
        }

        /// <summary>
        /// The window focused last takes navigate to's requests
        /// </summary>
        private void OnFocus()
        {
            if (controller != null) controller.NavigateWindow = GetInstanceID();
        }

        /// <summary>
        /// Focus leaving the window ends a running name edit, accepted, as a click away in the window does
        /// </summary>
        private void OnLostFocus()
        {
            if (controller != null && rowsVm.NamingPath != null) rows.EndName(true);
        }

        private void CreateGUI()
        {
            // The style sheet sits next to this script, found through the window's MonoScript
            var root = rootVisualElement;
            var scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(Path.ChangeExtension(scriptPath, ".uss"));
            if (styleSheet == null) Debug.LogError($"Project Browser (UI Toolkit): no style sheet next to {scriptPath}");
            else root.styleSheets.Add(styleSheet);
            root.AddToClassList("pb-root");

            // The top bar; below it the body: the Places rail, the Folders column, the rows with the footer, and the filter bar over the
            // detail pane, on the right in the bottom dock, under the rest in the side dock
            topBar = new MultiBrowserUitkTopBar();
            root.Add(topBar);
            var body = new VisualElement();
            body.AddToClassList("pb-body");
            root.Add(body);
            var lists = new VisualElement();
            lists.AddToClassList("pb-lists");
            body.Add(lists);
            rail = new MultiBrowserUitkRail();
            lists.Add(rail);
            folders = new MultiBrowserUitkFolders();
            folders.style.display = DisplayStyle.None;
            lists.Add(folders);
            var main = new VisualElement();
            main.AddToClassList("pb-main");
            lists.Add(main);
            rows = new MultiBrowserUitkRows(rowsState);
            main.Add(rows);
            // The status bar: the view switch (Tree, List, Grid), then the counts, at its right the Grid's tile size
            var footerRow = new VisualElement();
            footerRow.AddToClassList("pb-footer");
            main.Add(footerRow);
            var viewSwitch = new VisualElement();
            viewSwitch.AddToClassList("pb-view-switch");
            footerRow.Add(viewSwitch);
            foreach (var (view, shape, tooltip) in new[]
                     {
                         (MultiBrowserView.Tree, MultiBrowserUitkIcon.Shape.Tree, "Tree view (Alt+1)"),
                         (MultiBrowserView.List, MultiBrowserUitkIcon.Shape.List, "List view (Alt+2)"),
                         (MultiBrowserView.Grid, MultiBrowserUitkIcon.Shape.Grid, "Grid view (Alt+3)")
                     })
            {
                var button = new Button(() => SwitchView(view)) { tooltip = tooltip, focusable = false };
                button.AddToClassList("pb-icon-button");
                button.AddToClassList("pb-view-button");
                button.Add(new MultiBrowserUitkIcon(shape));
                viewSwitch.Add(button);
                viewButtons[(int)view] = button;
            }

            footer = new Label();
            footer.AddToClassList("pb-footer-text");
            footerRow.Add(footer);
            tileSlider = new SliderInt(MultiBrowserUitkGrid.MinTileSize, MultiBrowserUitkGrid.MaxTileSize) { tooltip = "Tile size (Ctrl+wheel)", focusable = false };
            tileSlider.AddToClassList("pb-tile-size");
            tileSlider.style.display = DisplayStyle.None;
            tileSlider.RegisterValueChangedCallback(e => SetTileSize(e.newValue));
            footerRow.Add(tileSlider);
            var paneColumn = new VisualElement();
            paneColumn.AddToClassList("pb-details-column");
            body.Add(paneColumn);
            filterBar = new MultiBrowserUitkFilterBar();
            pane = new MultiBrowserUitkDetailPane();
            paneColumn.Add(pane);
            root.Add(rail.Flyout);
            pendingSettle = root.schedule.Execute(SettleSelection);
            pendingSettle.Pause();
            pendingPick = root.schedule.Execute(() => ShowTab(tab.ShowsResults() ? MultiBrowserUitkScroll.Keep : MultiBrowserUitkScroll.Top));
            pendingPick.Pause();

            // The dock arranges the same views: the body's direction, the rail's and the Folders column's widths, the lists' minimums and
            // the window's; the two toggles show or hide the rail and the Folders column. In the side dock the strip shows while either is
            // on and the Folders column is the flyout over the views, last in the lists so it draws over them. The rail's strip, the list's
            // columns and the top bar's breadcrumb row follow from the dock when the tab shows
            float ShownColumnsWidth() => (placesShown ? RailWidth : 0) + (foldersShown ? FoldersWidth : 0);

            void ShowDock()
            {
                var side = dock == MultiBrowserDock.Side;
                var bottomMin = ShownColumnsWidth() + ListMinWidth;
                body.EnableInClassList("pb-body--side", side);
                rail.style.display = placesShown || side && foldersShown ? DisplayStyle.Flex : DisplayStyle.None;
                rail.style.width = side ? StyleKeyword.Null : new StyleLength(RailWidth);
                folders.style.width = side ? StyleKeyword.Null : new StyleLength(FoldersWidth);
                folders.EnableInClassList("pb-folders--flyout", side);
                if (side) folders.BringToFront();
                else folders.PlaceInFront(rail);
                main.style.minWidth = side ? StyleKeyword.Null : new StyleLength(ListMinWidth);
                lists.style.minWidth = side ? StyleKeyword.Null : new StyleLength(bottomMin);
                lists.style.minHeight = side ? new StyleLength(ListMinHeight) : StyleKeyword.Null;
                minSize = side ? minSideSize : new Vector2(bottomMin, minSideSize.y);
                if (!side || !placesShown) placesOpen = false;
                if (!side || !foldersShown) foldersOpen = false;
            }

            // The pane shows while it is on and what is left beside the lists (bottom dock) or under them (side dock) holds its minimum;
            // it shrinks first and hides below that. The filter bar sits on top of the pane, else it is the window's bottom bar. The rail's
            // flyout spans the body's height at most
            void ArrangeBody()
            {
                var paneShown = detailsOn && (dock == MultiBrowserDock.Side
                    ? body.layout.height - ListMinHeight >= MinDetailHeight
                    : body.layout.width - ShownColumnsWidth() - ListMinWidth >= MinDetailWidth);
                paneColumn.style.display = paneShown ? DisplayStyle.Flex : DisplayStyle.None;
                if (paneShown && filterBar.parent != paneColumn) paneColumn.Insert(0, filterBar);
                else if (!paneShown && filterBar.parent != root) root.Add(filterBar);
                rail.Flyout.style.top = body.layout.y;
                rail.Flyout.style.maxHeight = body.layout.height;
            }

            // A new dock: the views stay and show the same folder, the tab shows again. The rows go back to the current place's anchor once
            // the new dock has laid out: a layout pass at the new size may have clamped their offset already
            void ChangeDock(MultiBrowserDock nextDock)
            {
                dock = nextDock;
                ShowDock();
                ArrangeBody();
                if (controller != null) ShowTab(MultiBrowserUitkScroll.Restore);
            }

            // The dock from the Layout setting, or with Auto from the window's shape, decided when the window's size changes
            MultiBrowserDock ChosenDock() =>
                layout == MultiBrowserUitkLayout.Side ? MultiBrowserDock.Side :
                layout == MultiBrowserUitkLayout.Bottom ? MultiBrowserDock.Bottom :
                MultiBrowserAutoDock.Choose(root.layout.width, root.layout.height, dock);

            ShowDock();
            root.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (ChosenDock() != dock) ChangeDock(ChosenDock());
            });
            body.RegisterCallback<GeometryChangedEvent>(_ => ArrangeBody());

            // The views' callbacks: tab state and setting changes, then the tab shown again; file work goes through RunAction
            topBarVm.OnPlaces = on =>
            {
                // The rail's column or strip comes and goes; the details pane may fit beside the lists now, or no more
                placesShown = on;
                ShowDock();
                ArrangeBody();
                ShowTopBar();
                if (controller != null) ShowRail();
            };
            topBarVm.OnFolders = on =>
            {
                // The Folders column comes and goes (in the side dock the strip's Folders button); the views show the Contents folder while
                // it is on, the zoom root while it is off, and the Contents folder stays for the next show
                foldersShown = on;
                ShowDock();
                ArrangeBody();
                ShowTopBar();
                if (controller != null) ShowTab(MultiBrowserUitkScroll.Reveal);
            };
            topBarVm.OnBack = () =>
            {
                if (tab.Back()) ShowTab(MultiBrowserUitkScroll.Restore, true);
            };
            topBarVm.OnForward = () =>
            {
                if (tab.Forward()) ShowTab(MultiBrowserUitkScroll.Restore, true);
            };
            topBarVm.OnZoom = folder => ZoomTo(folder, tab.ZoomRoot);
            topBarVm.OnQuery = query =>
            {
                // Emptying the query by editing ends the search as Esc does; the chips stay
                if (string.IsNullOrWhiteSpace(query) && !string.IsNullOrWhiteSpace(tab.Query))
                {
                    tab.LeaveSearch(true, RevealsIntoFolder());
                    ShowTab(MultiBrowserUitkScroll.Reveal, true);
                    return;
                }

                tab.Query = query;
                ShowTab(MultiBrowserUitkScroll.Top);
            };
            topBarVm.OnClear = () =>
            {
                // As Esc: the query and the chips clear, the selection stays (one the search hid comes back) and is revealed; focus goes to
                // the list
                if (tab.IsSearching())
                {
                    tab.LeaveSearch(false, RevealsIntoFolder());
                    topBar.ClearSearch();
                    ShowTab(MultiBrowserUitkScroll.Reveal, true);
                }

                rows.FocusList();
            };
            topBarVm.OnWholeProject = on =>
            {
                tab.WholeProject = on;
                ShowTab(MultiBrowserUitkScroll.Keep);
            };
            topBarVm.OnHideThirdParty = on =>
            {
                tab.HideThirdParty = on;
                ShowTab(MultiBrowserUitkScroll.Keep);
            };
            topBarVm.OnFuzzy = on =>
            {
                tab.Fuzzy = on;
                ShowTab(MultiBrowserUitkScroll.Keep);
            };
            topBarVm.OnMatchCase = on =>
            {
                tab.MatchCase = on;
                ShowTab(MultiBrowserUitkScroll.Keep);
            };
            topBarVm.OnDetails = on =>
            {
                // A pane coming back describes what is focused now
                detailsOn = on;
                ArrangeBody();
                detailEntry = -1;
                ShowTopBar();
                ShowDetails();
            };
            topBarVm.OnInlineInspector = on =>
            {
                // The pane builds the shown asset's editors again, or drops them
                inlineInspector = on;
                detailEntry = -1;
                ShowTopBar();
                ShowDetails();
            };
            topBarVm.OnUnitySelection = value =>
            {
                tab.UnitySelection = value;
                ShowTopBar();
            };
            topBarVm.OnLocate = RevealUnitySelection;
            topBarVm.OnLayout = on =>
            {
                layout = on;
                ChangeDock(ChosenDock());
            };
            filterBarVm.OnToggle = label =>
            {
                if (!tab.ActiveChips.Remove(label)) tab.ActiveChips.Add(label);
                ShowTab(MultiBrowserUitkScroll.Keep);
            };
            filterBarVm.OnClear = () =>
            {
                tab.ActiveChips.Clear();
                ShowTab(MultiBrowserUitkScroll.Keep);
            };
            rowsVm.OnSelect = selection =>
            {
                // The user's selection is the selection: one the search hid is forgotten. A click shows in the pane at once, a selection
                // the keys move settles a moment after the last move. A rail row of the selection left is selected no more
                var entries = controller.Catalogue.Entries;
                var railShowed = rail.Shows(tab.Focused);
                tab.HiddenSelected.Clear();
                tab.Selected.Clear();
                foreach (var entry in selection) tab.Selected.Add(entries[entry].Path);
                tab.Focused = tab.Selected.Count > 0 ? tab.Selected[0] : "";
                if (railShowed) ShowRail();
                ShowFooter();
                if (keySelects) pendingSettle.ExecuteLater(SettleDelayMs);
                else
                {
                    pendingSettle.Pause();
                    SettleSelection();
                }
            };
            railVm.OnSelect = row =>
            {
                // A rail row is the selection, one asset, shown in the pane at once; the rows select it too where they show it
                tab.Select(controller.Catalogue.Entries[railVm.Rows[row].Entry].Path);
                ShowTab(MultiBrowserUitkScroll.Keep);
            };
            railVm.OnClick = row =>
            {
                // A pinned or recent folder zooms in on a click; the flyout closes
                var entry = controller.Catalogue.Entries[railVm.Rows[row].Entry];
                if (!entry.IsFolder) return;
                placesOpen = false;
                ZoomTo(entry.Path, null);
                ShowRail();
            };
            railVm.OnOpen = row =>
            {
                // As Enter in the rows: a folder zooms in, a file opens; the flyout closes
                placesOpen = false;
                RunAction(MultiBrowserUitkAction.Open, new List<string> { controller.Catalogue.Entries[railVm.Rows[row].Entry].Path }, null);
                ShowRail();
            };
            railVm.OnAction = (action, menuPath) =>
            {
                // The rail's row is the selection. Its rename happens in the rows: the asset is revealed there first
                if (action == MultiBrowserUitkAction.Rename && tab.Selected.Count == 1) SelectPath(tab.Selected[0]);
                RunAction(action, tab.Selected, menuPath);
            };
            railVm.OnClock = () =>
            {
                placesOpen = !placesOpen;
                foldersOpen = false;
                ShowRail();
                if (placesOpen) rail.FocusList();
            };
            railVm.OnFolders = () =>
            {
                foldersOpen = !foldersOpen;
                placesOpen = false;
                ShowRail();
                if (foldersOpen) folders.FocusTree();
            };
            rowsVm.OnExpanded = (path, expanded) =>
            {
                if (!expanded) tab.Expanded.Remove(path);
                else if (!tab.Expanded.Contains(path)) tab.Expanded.Add(path);
            };
            rowsVm.OnAction = (action, menuPath) => RunAction(action, tab.Selected, menuPath);
            rowsVm.OnNamed = EndNaming;
            rowsVm.OnScrolled = anchor => tab.Scroll = anchor;
            rowsVm.OnTileSize = SetTileSize;
            rowsVm.OnDrop = (DragAndDropData data, int onto, bool ctrl, bool perform, out int folder, out string label) =>
            {
                // The catalogue's drop rule, its action and folder named under the cursor. What the drop changes is selected a tick later,
                // outside the view's drop event, whose rows the change's rebind replaces; it carries paths, so the rebind changes nothing
                // of what it means
                folder = -1;
                label = null;
                if (data == null) return DragVisualMode.Rejected;
                var paths = data.paths ?? new string[0];
                var sceneObjects = 0;
                // unityObjectReferences is [Obsolete] (entityIDs) but still filled for drags from the Hierarchy; it hands the objects
                // themselves, which IsPersistent needs
#pragma warning disable CS0618
                if (data.unityObjectReferences != null)
                    foreach (var dragged in data.unityObjectReferences)
                        if (dragged != null && !EditorUtility.IsPersistent(dragged))
                            sceneObjects++;
#pragma warning restore CS0618
                var catalogue = controller.Catalogue;
                var action = catalogue.Drop(paths, sceneObjects > 0, onto, ctrl, out folder);
                if (action == MultiBrowserDropAction.Refuse) return DragVisualMode.Rejected;
                var target = catalogue.Entries[folder].Path;
                var targetName = catalogue.Entries[folder].Name;
                if (action == MultiBrowserDropAction.UnityDrop)
                {
                    // Explorer files and Hierarchy objects: Unity's own Project window drop onto the folder, here inside the drop event,
                    // its Link for a prefab shown as a copy (UI Toolkit has no link cursor)
                    var added = new List<string>();
                    var unityMode = MultiBrowserController.UnityDrop(target, perform, added);
                    if (unityMode == DragAndDropVisualMode.None || unityMode == DragAndDropVisualMode.Rejected)
                    {
                        folder = -1;
                        return DragVisualMode.Rejected;
                    }

                    label = paths.Length == 1 ? $"Import 1 file into {targetName}" : paths.Length > 1 ? $"Import {paths.Length} files into {targetName}" :
                        sceneObjects == 1 ? $"Make prefab in {targetName}" : $"Make {sceneObjects} prefabs in {targetName}";
                    var unityShown = unityMode == DragAndDropVisualMode.Move ? DragVisualMode.Move : DragVisualMode.Copy;
                    if (!perform) return unityShown;

                    // The imported files or the new prefabs become the selection as a created asset does: out of the search, revealed,
                    // their rows shown once the catalogue has them. None (a cancelled question): the selection stays
                    rootVisualElement.schedule.Execute(() =>
                    {
                        if (controller == null || added.Count == 0) return;
                        ClearSearch();
                        ZoomToShow(added[0], true);
                        tab.Select(added[0]);
                        tab.Selected.AddRange(added.GetRange(1, added.Count - 1));
                        ShowTab(MultiBrowserUitkScroll.Reveal, true);
                    });
                    return unityShown;
                }

                // Dragged assets move into the folder, or with Ctrl are copied there and selected as a duplicate's
                var mode = action == MultiBrowserDropAction.Copy ? DragVisualMode.Copy : DragVisualMode.Move;
                label = action == MultiBrowserDropAction.Copy ? $"Copy to {targetName}" : $"Move to {targetName}";
                if (!perform) return mode;
                var dropped = new List<string>(paths);
                rootVisualElement.schedule.Execute(() =>
                {
                    if (controller == null) return;
                    var changed = new List<string>(dropped.Count);
                    if (action == MultiBrowserDropAction.Move)
                    {
                        controller.Move(dropped, target, changed);
                        ShowMoved(dropped, changed);
                        return;
                    }

                    controller.Duplicate(dropped, target, changed);
                    if (changed.Count > 0) SelectPath(changed[0]);
                });
                return mode;
            };
            foldersVm.OnSelect = entry =>
            {
                // A folder picked in the Folders column is the Contents folder, which the views show (another one from their top; search
                // results stay as they are), and the selection; no history step. A click shows at once; a pick the arrow keys moved shows
                // a moment after the last move, so holding an arrow rebuilds no view per folder passed
                var path = controller.Catalogue.Entries[entry].Path;
                var scroll = path != contentsFolder && !tab.ShowsResults() ? MultiBrowserUitkScroll.Top : MultiBrowserUitkScroll.Keep;
                contentsFolder = path;
                tab.Select(path);
                if (keySelects) pendingPick.ExecuteLater(SettleDelayMs);
                else
                {
                    pendingPick.Pause();
                    ShowTab(scroll);
                }
            };
            foldersVm.OnExpanded = rowsVm.OnExpanded;
            foldersVm.OnOpen = entry =>
            {
                // Enter zooms into the folder; the flyout closes
                foldersOpen = false;
                RunAction(MultiBrowserUitkAction.Open, new List<string> { controller.Catalogue.Entries[entry].Path }, null);
                ShowRail();
            };
            foldersVm.OnAction = rowsVm.OnAction;
            foldersVm.OnDrop = rowsVm.OnDrop;
            paneVm.OnAction = (action, path) => RunAction(action, new List<string> { path }, null);

            // Window keys, ahead of the views: the key map of the spec's Keys section, one branch per key
            root.RegisterCallback<KeyDownEvent>(e =>
            {
                // A key can come as a KeyDown with its key code, then one with its character only: a taken key's character goes to no one
                if (e.keyCode != KeyCode.None) keyTaken = false;
                else if (keyTaken)
                {
                    root.focusController.IgnoreEvent(e);
                    e.StopPropagation();
                    return;
                }

                keySelects = true;
                if (controller == null) return;
                var inSearch = topBar.InSearchField(e.target as VisualElement);
                var inView = InView(e);
                var inFolders = inView && folders.Contains(e.target as VisualElement);
                var inRail = rail.Holds(e.target as VisualElement);
                var plain = !e.altKey && !e.actionKey && !e.shiftKey;
                var searchToggle = e.altKey && !e.actionKey && !e.shiftKey && (inSearch || !MultiBrowserUitkRowParts.InTextField(e));
                var searching = tab.IsSearching();
                if (inSearch && plain && (e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.PageDown || e.keyCode == KeyCode.PageUp))
                {
                    // A query still waiting for its delay runs now; the list selects its best hit when nothing is selected
                    topBar.FlushQuery();
                    rows.EnterList();
                    rows.FocusList();
                }
                else if (inSearch && plain && e.keyCode == KeyCode.UpArrow)
                {
                    // Nothing is above the search field; the field itself would move the caret to the start
                }
                else if (inSearch && plain && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                {
                    // As Enter in the list; a zoom into a folder gives focus to the list, an opened file leaves it where Unity puts it
                    var zoomRoot = tab.ZoomRoot;
                    topBar.FlushQuery();
                    rows.EnterList();
                    RunAction(MultiBrowserUitkAction.Open, tab.Selected, null);
                    if (tab.ZoomRoot != zoomRoot) rows.FocusList();
                }
                else if (inSearch && plain && e.keyCode == KeyCode.Tab)
                {
                    // Straight to the list; the focus ring's own move is held back
                    root.focusController.IgnoreEvent(e);
                    rows.FocusList();
                }
                else if (searchToggle && e.keyCode == KeyCode.S) topBarVm.OnWholeProject(!tab.WholeProject);
                else if (searchToggle && e.keyCode == KeyCode.Z) topBarVm.OnFuzzy(!tab.Fuzzy);
                else if (searchToggle && e.keyCode == KeyCode.C) topBarVm.OnMatchCase(!tab.MatchCase);
                else if (searchToggle && e.keyCode == KeyCode.H) topBarVm.OnHideThirdParty(!tab.HideThirdParty);
                else if ((inRail || inFolders && foldersOpen) && (e.keyCode == KeyCode.Escape || plain && e.keyCode == KeyCode.Tab))
                {
                    // From the rail or a flyout back to the list, the flyout closed; the focus ring's own move is held back
                    root.focusController.IgnoreEvent(e);
                    if (placesOpen || foldersOpen)
                    {
                        placesOpen = false;
                        foldersOpen = false;
                        ShowRail();
                    }

                    rows.FocusList();
                }
                else if (rowsVm.NamingPath != null && MultiBrowserUitkRowParts.InTextField(e) && rows.Contains(e.target as VisualElement) &&
                         (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape))
                {
                    // The name field's Enter accepts, Esc cancels, on the first press: taken before the text field ends its edit on them,
                    // and taken whole, so the list that gets focus back does not open its row on the same Enter
                    rows.EndName(e.keyCode != KeyCode.Escape);
                }
                else if (MultiBrowserUitkRowParts.InTextField(e) && (e.keyCode != KeyCode.Escape || rowsVm.NamingPath != null)) return;
                else if (inFolders && plain && (e.keyCode == KeyCode.Tab || e.keyCode == KeyCode.RightArrow && !folders.ExpandsOnRight()))
                {
                    // On to the asset view, showing a pick still waiting for its delay, with a row selected as a click would; the focus
                    // ring's own move is held back
                    root.focusController.IgnoreEvent(e);
                    if (pendingPick.isActive)
                    {
                        pendingPick.Pause();
                        ShowTab(MultiBrowserUitkScroll.Top);
                    }

                    rows.EnterList();
                    rows.FocusList();
                }
                else if (inView && !inFolders && FoldersVisible() && plain && e.keyCode == KeyCode.Tab)
                {
                    // Back to the Folders column, whose folder is the selection again
                    root.focusController.IgnoreEvent(e);
                    tab.Select(contentsFolder);
                    ShowTab(MultiBrowserUitkScroll.Keep);
                    folders.FocusTree();
                }
                else if (inView && plain && e.keyCode == KeyCode.F2) RunAction(MultiBrowserUitkAction.Rename, tab.Selected, null);
                else if (e.altKey && e.actionKey && e.keyCode == KeyCode.M) RunAction(MultiBrowserUitkAction.MoveTo, tab.Selected, null);
                else if (e.altKey && !e.actionKey && !e.shiftKey && e.keyCode == KeyCode.Alpha1) SwitchView(MultiBrowserView.Tree);
                else if (e.altKey && !e.actionKey && !e.shiftKey && e.keyCode == KeyCode.Alpha2) SwitchView(MultiBrowserView.List);
                else if (e.altKey && !e.actionKey && !e.shiftKey && e.keyCode == KeyCode.Alpha3) SwitchView(MultiBrowserView.Grid);
                else if (e.altKey && !e.actionKey && !e.shiftKey && e.keyCode == KeyCode.F1) RevealUnitySelection();
                else if (e.altKey && e.keyCode == KeyCode.LeftArrow) topBarVm.OnBack();
                else if (e.altKey && e.keyCode == KeyCode.RightArrow) topBarVm.OnForward();
                else if (inView && e.altKey && e.keyCode == KeyCode.Period) RunAction(MultiBrowserUitkAction.ZoomIn, new List<string> { tab.Focused }, null);
                else if (e.altKey && e.keyCode == KeyCode.Comma) RunAction(MultiBrowserUitkAction.ZoomOut, tab.Selected, null);
                else if (e.actionKey && e.keyCode == KeyCode.Quote) ZoomTo("Assets", tab.ZoomRoot);
                else if (e.keyCode == KeyCode.Escape && (inSearch || inView && searching)) topBarVm.OnClear();
                else if (inView && e.keyCode == KeyCode.Escape && controller.Clipboard.Cut) controller.Clipboard.Clear();
                else if (inView && e.shiftKey && !e.altKey && !e.actionKey && e.keyCode == KeyCode.Tab)
                {
                    root.focusController.IgnoreEvent(e);
                    topBar.FocusSearch();
                }
                else if (inView && plain && e.keyCode == KeyCode.Backspace)
                {
                    // Typed letters stay with Unity (its tool shortcuts W, E, R take them before the window sees them): no type-to-search
                    if (!topBar.BackspaceQuery()) return;
                }
                else return;

                keyTaken = true;
                e.StopPropagation();
            }, TrickleDown.TrickleDown);

            // A key the KeyDown above took neither navigates nor moves focus: Down from the search field would move the list's selection,
            // Enter open its row
            root.RegisterCallback<NavigationMoveEvent>(e => StopTakenKey(e), TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationSubmitEvent>(e => StopTakenKey(e), TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationCancelEvent>(e => StopTakenKey(e), TrickleDown.TrickleDown);

            // Unity's Edit menu items Rename, Duplicate, Delete, Cut, Copy and Paste and their shortcuts come as commands; the window takes
            // them for its selection while focus is in the list. Elsewhere they stay with the focused element: a text field, or the
            // inspector's object field that Del clears. A selection of Assets alone leaves them greyed out, Rename anything but one row
            // that is not Assets, Paste a clipboard whose assets cannot go into the target folder. The window answers them from a list
            // itself, also when it refuses: a refused one reaches no IMGUI container (the pane's inspector would enable Paste)
            bool Owns(EventBase e, string command, out MultiBrowserUitkAction action) =>
                commandActions.TryGetValue(command, out action) && InView(e) && !MultiBrowserUitkRowParts.InTextField(e);

            bool Applies(MultiBrowserUitkAction action) =>
                action == MultiBrowserUitkAction.Paste ? controller != null && controller.PasteFolder(PasteOnto(tab.Selected)) >= 0 :
                action == MultiBrowserUitkAction.Rename ? tab.Selected.Count == 1 && MultiBrowserController.CanChange(tab.Selected[0]) :
                tab.Selected.Exists(MultiBrowserController.CanChange);

            if (propagateToImgui == null)
                Debug.LogError("Project Browser (UI Toolkit): no EventBase.propagateToIMGUI, the pane's inspector can enable an Edit menu item the list refuses");
            root.RegisterCallback<ValidateCommandEvent>(e =>
            {
                if (!Owns(e, e.commandName, out var action)) return;
                if (Applies(action)) e.StopPropagation();
                else propagateToImgui?.SetValue(e, false);
            }, TrickleDown.TrickleDown);
            root.RegisterCallback<ExecuteCommandEvent>(e =>
            {
                if (!Owns(e, e.commandName, out var action)) return;
                if (Applies(action)) RunAction(action, tab.Selected, null);
                e.StopPropagation();
            }, TrickleDown.TrickleDown);

            // Mouse buttons 4 / 5: back / forward. Any button means the next selection change is a click; a press outside the rail and the
            // flyouts closes the open flyout
            root.RegisterCallback<PointerDownEvent>(e =>
            {
                keySelects = false;
                if (controller == null) return;
                var target = e.target as VisualElement;
                if ((placesOpen || foldersOpen) && !rail.Holds(target) && target != folders && !folders.Contains(target))
                {
                    placesOpen = false;
                    foldersOpen = false;
                    ShowRail();
                }

                if (e.button == 3) topBarVm.OnBack();
                else if (e.button == 4) topBarVm.OnForward();
                else return;

                e.StopPropagation();
            }, TrickleDown.TrickleDown);

            // A click on a filter badge or Clear while the search field has focus leaves focus there, so typing goes on
            filterBar.RegisterCallback<PointerDownEvent>(e =>
            {
                if (topBar.InSearchField(root.focusController?.focusedElement as VisualElement)) root.focusController.IgnoreEvent(e);
            }, TrickleDown.TrickleDown);

            // Chrome takes no focus: a click on it, or a rebind that hides the focused element, blurs to nothing and the keys reach no one.
            // A tick later, unless focus moved, a running name edit ends accepted, else a list takes it; a window losing focus is left alone
            // here (OnLostFocus ends a name edit)
            root.RegisterCallback<FocusOutEvent>(e =>
            {
                if (e.relatedTarget != null) return;
                root.schedule.Execute(() =>
                {
                    if (!hasFocus || controller == null || root.focusController?.focusedElement != null) return;
                    if (rowsVm.NamingPath != null) rows.EndName(true);
                    else if (foldersFocused && FoldersVisible()) folders.FocusTree();
                    else rows.FocusList();
                });
            }, TrickleDown.TrickleDown);

            // Which of the two lists had focus last, for the blur above
            root.RegisterCallback<FocusInEvent>(e =>
            {
                if (folders.Contains(e.target as VisualElement)) foldersFocused = true;
                else if (rows.Contains(e.target as VisualElement)) foldersFocused = false;
            }, TrickleDown.TrickleDown);

            footer.text = "Editor services not ready";
            root.SetEnabled(false);
            controller = null;
            Update();

            // A window that opens or reloads with keyboard focus starts with focus in the list, so the arrows work at once; a window in
            // the background takes none
            root.schedule.Execute(() =>
            {
                if (hasFocus && controller != null && root.focusController?.focusedElement == null) rows.FocusList();
            });
        }

        /// <summary>
        /// Polls the controller's parts: the host can hand out a new controller; a moved catalogue, a moved clipboard (any window's cut) or
        /// (with the Unused chip on) usages that can change its result show the tab again, new pins or recents the rail, a usages build's
        /// progress only the footer; a template window's creation is named here once picked; the pane follows
        /// </summary>
        private void Update()
        {
            if (rows == null) return;
            var found = MultiBrowserHost.Find?.Invoke();
            if (!ReferenceEquals(found, controller))
            {
                controller?.DisconnectWindow(GetInstanceID());
                controller = found;
                detailEntry = -1;
                rootVisualElement.SetEnabled(controller != null);
                if (controller == null)
                {
                    footer.text = "Editor services not ready";
                    return;
                }

                // A reopened window or a domain reload comes back where the current place was scrolled. Navigate to's requests so far
                // were for the windows connected already; with none connected, a waiting one is for this window, which navigate to opened
                followedMoves = controller.Moves.Count;
                ShowTab(MultiBrowserUitkScroll.Restore, true);
                handledNavigate = controller.OpenWindows > 0 ? controller.NavigateVersion : controller.NavigateVersion - 1;
                controller.ConnectWindow(GetInstanceID(), hasFocus);
            }

            if (controller == null) return;

            // Navigate to's new request: revealed here when this is the window focused last, or none is set and this one updates first
            // (claiming it, so the others leave it); the others only note it
            if (handledNavigate != controller.NavigateVersion)
            {
                handledNavigate = controller.NavigateVersion;
                var self = GetInstanceID();
                if (controller.NavigatePath != null && (controller.NavigateWindow == self || controller.NavigateWindow == 0))
                {
                    controller.NavigateWindow = self;
                    RevealHere(controller.NavigatePath);
                }
            }

            FollowMoves();
            var catalogue = controller.Catalogue;
            var creating = ReferenceEquals(UnityAssetCreateMenuHackApi.Owner, this) && UnityAssetCreateMenuHackApi.State == UnityAssetCreateMenuHackState.Naming;

            // The Unused chip filters only once the cache is Ready (MultiBrowserSearch): before that its result moves only with the cache's
            // state, and the per-percent moves of a build change only the progress texts. A swapped catalogue's rows go back to the
            // current place's anchor, stored while the rows still matched
            var usagesState = catalogue.UsagesState;
            var usagesMoved = shownUsagesVersion != catalogue.UsagesVersion;
            var unusedMoved = unusedOn && usagesMoved && (usagesState != shownUsagesState || usagesState == MultiBrowserAssetUsagesCache.State.Ready);
            var catalogueMoved = shownCatalogueVersion != catalogue.Version;
            var clipboardMoved = shownClipboardVersion != controller.Clipboard.Version;
            if (catalogueMoved || unusedMoved || clipboardMoved || creating != rowsVm.NamingCreate)
                ShowTab(catalogueMoved ? MultiBrowserUitkScroll.Restore : MultiBrowserUitkScroll.Keep);
            else
            {
                // New pins or recents change only the rail
                if (shownSettingsVersion != controller.Settings.Version) ShowRail();
                if (usagesMoved)
                {
                    shownUsagesVersion = catalogue.UsagesVersion;
                    shownUsagesState = usagesState;
                    ShowFooter();
                }
            }

            if (ReferenceEquals(UnityAssetCreateMenuHackApi.Owner, this) && UnityAssetCreateMenuHackApi.State == UnityAssetCreateMenuHackState.Armed && controller.PollCreate())
                RevealCreation();
            ShowDetails();
        }

        /// <summary>
        /// Shows the tab in every view, the rows scrolled as <paramref name="scroll"/> says; <paramref name="reveal"/> opens the first
        /// selected asset's folders and makes its folder the Contents folder. A selection the rows do not show gives way to a stand-in
        /// </summary>
        private void ShowTab(MultiBrowserUitkScroll scroll, bool reveal = false)
        {
            FollowMoves();

            // The anchor row of the rows as they are, before the search output they show changes
            var anchor = scroll == MultiBrowserUitkScroll.Restore ? tab.Scroll : rows.CaptureAnchor(tab.Scroll);
            var catalogue = controller.Catalogue;
            var entries = catalogue.Entries;
            shownCatalogueVersion = catalogue.Version;
            shownUsagesVersion = catalogue.UsagesVersion;
            shownUsagesState = catalogue.UsagesState;
            shownClipboardVersion = controller.Clipboard.Version;
            cutPaths.Clear();
            if (controller.Clipboard.Cut) cutPaths.UnionWith(controller.Clipboard.Paths);
            int root;
            while (!(catalogue.IndexOfPath.TryGetValue(tab.ZoomRoot, out root) && entries[root].IsFolder))
                tab.ZoomRoot = tab.ZoomRoot.LastIndexOf('/') > 0 ? tab.ZoomRoot.Substring(0, tab.ZoomRoot.LastIndexOf('/')) : "Assets";

            // A selection the search hid is selected again, so the rows show it when they can (then revealed); a gone one is dropped
            if (tab.HiddenSelected.Count > 0)
            {
                tab.HiddenSelected.RemoveAll(path => !catalogue.IndexOfPath.ContainsKey(path));
                if (tab.HiddenSelected.Count > 0)
                {
                    tab.Selected = new List<string>(tab.HiddenSelected);
                    if (scroll == MultiBrowserUitkScroll.Keep) scroll = MultiBrowserUitkScroll.Reveal;
                }
            }

            // A stored chip the chip bar no longer has makes no search
            tab.DropUnknownChips(catalogue.Chips);
            if (!tab.Selected.Contains(tab.Focused)) tab.Focused = tab.Selected.Count > 0 ? tab.Selected[0] : "";
            var searching = tab.IsSearching();
            var results = tab.ShowsResults();
            if (reveal && !results && tab.Selected.Count > 0) OpenFoldersTo(tab.Selected[0]);

            // The Contents folder: on a reveal the first selected asset's folder, during this window's creation its folder; one gone or
            // outside the zoom root falls back to its nearest existing folder inside it, else the zoom root. Kept while the Folders column
            // is off; the views show it while the column is on
            var creating = ReferenceEquals(UnityAssetCreateMenuHackApi.Owner, this) && UnityAssetCreateMenuHackApi.State == UnityAssetCreateMenuHackState.Naming;
            if (reveal && tab.Selected.Count > 0) contentsFolder = tab.Selected[0].Substring(0, Math.Max(0, tab.Selected[0].LastIndexOf('/')));
            if (creating) contentsFolder = controller.CreateFolder;
            while (!(catalogue.IndexOfPath.TryGetValue(contentsFolder, out var contents) && entries[contents].IsFolder &&
                     MultiBrowserPaths.IsOrInside(contentsFolder, tab.ZoomRoot)))
                contentsFolder = MultiBrowserPaths.IsOrInside(contentsFolder, tab.ZoomRoot) ? contentsFolder.Substring(0, contentsFolder.LastIndexOf('/')) : tab.ZoomRoot;
            var shown = catalogue.IndexOfPath[ShownFolder()];

            // The search with the chips that are on, or without a query (in the tree) the chips' filter of the normal tree, both below the
            // scope root, not the shown folder; the footer counts the hits and their folders, or what the view lists of the shown folder:
            // the tree its whole subtree, List and Grid its direct children
            var zoomName = entries[root].Name;
            unusedOn = false;
            chipsOn.Clear();
            MultiBrowserSearch.ChipsOn(catalogue, tab.ActiveChips, chipsOn);
            var input = new MultiBrowserSearchInput
            {
                Text = tab.Query, Fuzzy = tab.Fuzzy, MatchCase = tab.MatchCase, ScopeRoot = !results ? tab.ZoomRoot : tab.WholeProject ? "Assets" : tab.ZoomRoot,
                Chips = chipsOn, HideThirdParty = tab.HideThirdParty, Flat = tab.FlatResults()
            };
            if (searching)
            {
                if (results) MultiBrowserSearch.Run(catalogue, input, search);
                else MultiBrowserSearch.FilterTree(catalogue, input, search);
                unusedOn = search.UnusedOn;
                footerText = $"{search.Hits} {(search.Hits == 1 ? "hit" : "hits")} in {search.HitFolders} {(search.HitFolders == 1 ? "folder" : "folders")}";
                var searchName = string.IsNullOrWhiteSpace(tab.Query) ? string.Join(", ", tab.ActiveChips) : tab.Query.Trim();
                titleContent = new GUIContent($"Search: {searchName} · UITK", EditorGUIUtility.IconContent("Search Icon").image);
            }
            else
            {
                listed.Clear();
                if (tab.View != MultiBrowserView.Tree) MultiBrowserSearch.AddChildren(catalogue, shown, tab.HideThirdParty, null, listed);
                var items = tab.View == MultiBrowserView.Tree ? catalogue.CountShown(shown, tab.HideThirdParty) : listed.Count;
                footerText = $"{items} items in {entries[shown].Name}";
                titleContent = new GUIContent($"{zoomName} · UITK", EditorGUIUtility.IconContent("Folder Icon").image);
            }

            // The rail, with the chip filter the rows get. While a name field is open no view drags or shows its row menu
            var naming = creating || renaming != null;
            rowsVm.Filter = searching && !results ? search : null;
            railVm.Naming = naming;
            ShowRail();

            // A stand-in is asked for when nothing is selected, the selection is gone from the disk (one not in the catalogue yet, just
            // created, copied or moved, waits for the next catalogue), or the search, the chips or the List's one level may hide it; not
            // while a rail row or the Folders column shows the selection, nor for the folder this window's creation names in
            var selectedEntry = -1;
            for (var i = 0; i < tab.Selected.Count && selectedEntry < 0; i++)
                if (catalogue.IndexOfPath.TryGetValue(tab.Selected[i], out var found))
                    selectedEntry = found;
            var gone = selectedEntry < 0 && tab.Selected.TrueForAll(path => string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets)));
            var shownElsewhere = placesShown && rail.Shows(tab.Focused) || foldersShown && tab.Focused == contentsFolder || creating;
            var mayHide = searching || tab.View != MultiBrowserView.Tree;
            var standInAfter = gone ? -1 : selectedEntry >= 0 && mayHide && !shownElsewhere ? selectedEntry : MultiBrowserUitkRows.NoStandIn;

            // The rows, with the name field on a rename or this window's creation waiting for its name: the shown folder in the tab's view
            // outside search results; the side dock's columns
            var renamed = renaming != null && catalogue.IndexOfPath.TryGetValue(renaming, out var renamedEntry) ? entries[renamedEntry] : default;
            rowsVm.Catalogue = catalogue;
            rowsVm.ZoomRoot = tab.ZoomRoot;
            rowsVm.Folder = ShownFolder();
            rowsVm.Narrow = dock == MultiBrowserDock.Side;
            rowsVm.Search = results ? search : null;
            rowsVm.View = tab.View;
            rowsVm.TileSize = tileSize;
            rowsVm.HideThirdParty = tab.HideThirdParty;
            rowsVm.Expanded = tab.Expanded;
            rowsVm.Selected = tab.Selected;
            rowsVm.Pinned = controller.Settings.Pinned;
            rowsVm.Cut = cutPaths;
            rowsVm.NamingCreate = creating;
            rowsVm.NamingPath = creating ? controller.CreateFolder : renaming;
            rowsVm.NamingText = creating ? UnityAssetCreateMenuHackApi.DefaultName : renamed.IsFolder ? renamed.Name : Path.GetFileNameWithoutExtension(renaming ?? "");
            rowsVm.NamingExtension = creating ? UnityAssetCreateMenuHackApi.Extension : null;
            var standIn = rows.Bind(rowsVm, scroll, anchor, standInAfter);

            // The stand-in is selected without a notify, so Unity's Selection stays; a hidden selection is remembered, a gone one dropped
            if (standIn == MultiBrowserUitkRows.NoStandIn) tab.HiddenSelected.Clear();
            else
            {
                var standInPath = standIn >= 0 ? entries[standIn].Path : "";
                if (!gone) tab.StandIn(standInPath);
                else tab.Select(standInPath);
            }

            // The Folders column (also the side dock's closed flyout, so it opens filled): the Contents folder selected; each folder's
            // files, while searching its hits, the folders without one dimmed
            if (foldersShown)
            {
                foldersVm.Catalogue = catalogue;
                foldersVm.ZoomRoot = tab.ZoomRoot;
                foldersVm.HideThirdParty = tab.HideThirdParty;
                foldersVm.Expanded = tab.Expanded;
                foldersVm.Folder = contentsFolder;
                foldersVm.Focused = tab.Focused;
                foldersVm.Counts = searching ? search.Matches : controller.FilesBelow(MultiBrowserSearch.HidesThirdParty(catalogue, root, tab.HideThirdParty));
                foldersVm.Searching = searching;
                foldersVm.Pinned = controller.Settings.Pinned;
                foldersVm.Cut = cutPaths;
                foldersVm.Naming = naming;
                folders.Bind(foldersVm);
            }

            // The filter bar: a badge per chip with a tag, in its kind's colour, with the files that chip alone shows; the files the text
            // matches and how many of them the chips that are on show. The Unused chip has no badge: the status names it while it is on
            MultiBrowserSearch.CountChips(catalogue, input, chipCounts);
            filterBarVm.Badges.Clear();
            for (var c = 0; c < catalogue.Chips.Count; c++)
            {
                var chip = catalogue.Chips[c];
                if (chip.Tag == null) continue;
                filterBarVm.Badges.Add(new MultiBrowserUitkFilterBar.VM.Badge
                    { Label = chip.Label, Tag = chip.Tag, Kind = MultiBrowserSearch.KindOf(chip), Count = chipCounts.PerChip[c], On = tab.ActiveChips.Contains(chip.Label) });
            }

            var files = $"{chipCounts.Files} {(chipCounts.Files == 1 ? "file" : "files")}";
            filterBarVm.AnyOn = chipsOn.Count > 0;
            filterBarVm.Status = (unusedOn ? "Unused · " : "") + (chipsOn.Count > 0 ? $"{chipCounts.FilesShown} of {files}" : files);
            filterBar.Bind(filterBarVm);

            pendingSettle.Pause();
            paneFocus = tab.Focused;
            ShowTopBar();
            ShowFooter();
            ShowDetails();
        }

        /// <summary>
        /// The Places rail: the pinned and recent assets the catalogue has, with the rows' chip filter, around the focused path; the
        /// full rail (bottom dock) or the strip with its flyout and the Folders button (side dock). The Folders column shows with it:
        /// beside the views, or as the strip's open flyout
        /// </summary>
        private void ShowRail()
        {
            shownSettingsVersion = controller.Settings.Version;
            railVm.Rows.Clear();
            MultiBrowserSearch.AddRailRows(controller.Catalogue, controller.Settings.Pinned, controller.Settings.Recent, tab.ZoomRoot, rowsVm.Filter, railVm.Rows);
            railVm.Catalogue = controller.Catalogue;
            railVm.Pinned = controller.Settings.Pinned;
            railVm.ZoomRoot = tab.ZoomRoot;
            railVm.Focused = tab.Focused;
            railVm.Strip = dock == MultiBrowserDock.Side;
            railVm.FlyoutOpen = railVm.Strip && placesOpen;
            railVm.PlacesShown = placesShown;
            railVm.FoldersButton = foldersShown;
            railVm.FoldersOpen = foldersOpen;
            rail.Bind(railVm);
            folders.style.display = FoldersVisible() ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>
        /// The footer: the view switch with the tab's view highlighted; the counts, outside a search the selection's count, in a search
        /// with the Unused chip on the usages cache's wait; the tile size slider while Grid shows
        /// </summary>
        private void ShowFooter()
        {
            // An icon's colour follows its button's classes only through a repaint
            for (var view = 0; view < viewButtons.Length; view++)
            {
                viewButtons[view].EnableInClassList("pb-view-button--on", view == (int)tab.View);
                viewButtons[view][0].MarkDirtyRepaint();
            }

            tileSlider.style.display = tab.View == MultiBrowserView.Grid ? DisplayStyle.Flex : DisplayStyle.None;
            tileSlider.SetValueWithoutNotify(tileSize);

            var catalogue = controller.Catalogue;
            var text = footerText;
            if (!tab.IsSearching()) text += $" · {tab.Selected.Count} selected";
            else if (unusedOn && catalogue.UsagesState == MultiBrowserAssetUsagesCache.State.Building)
                text += $" · Unused waits for the usages cache, building {catalogue.UsagesProgress * 100:0}%";
            else if (unusedOn && catalogue.UsagesState != MultiBrowserAssetUsagesCache.State.Ready) text += " · Unused waits for the usages cache";
            footer.text = text;
        }

        /// <summary>
        /// The top bar from the tab, the last search and the window's settings; the side dock puts the breadcrumb on its own row
        /// </summary>
        private void ShowTopBar()
        {
            var searching = tab.IsSearching();
            topBarVm.PlacesShown = placesShown;
            topBarVm.FoldersShown = foldersShown;
            topBarVm.BreadcrumbOwnRow = dock == MultiBrowserDock.Side;
            topBarVm.ZoomRoot = tab.ZoomRoot;
            topBarVm.CanGoBack = tab.HistoryIndex > 0;
            topBarVm.CanGoForward = tab.HistoryIndex < tab.History.Count - 1;
            topBarVm.Query = tab.Query;
            topBarVm.HitCount = searching ? $"{search.Hits} {(search.Hits == 1 ? "hit" : "hits")}" : "";
            topBarVm.Searching = searching;
            topBarVm.WholeProject = tab.WholeProject;
            topBarVm.Fuzzy = tab.Fuzzy;
            topBarVm.MatchCase = tab.MatchCase;
            topBarVm.HideThirdParty = tab.HideThirdParty;
            topBarVm.DetailsOn = detailsOn;
            topBarVm.InlineInspector = inlineInspector;
            topBarVm.UnitySelection = tab.UnitySelection;
            topBarVm.Layout = layout;
            topBar.Bind(topBarVm);
        }

        /// <summary>
        /// The selection settled: Browser → Unity and Both ways hand the focused asset to Unity's Selection, and the pane shows it
        /// </summary>
        private void SettleSelection()
        {
            if (tab.UnitySelection != MultiBrowserUnitySelection.Off && tab.Focused != "") HandToUnity(AssetDatabase.LoadMainAssetAtPath(tab.Focused));
            paneFocus = tab.Focused;
            ShowDetails();
        }

        /// <summary>
        /// The detail pane for the settled focused asset, else the shown folder: described again when the entry or a version moved
        /// (catalogue, a finished LFS check, pins; each only grows, so their sum moves with any of them), the usages cache's state or the
        /// shown file's usages answer moved; a build's progress alone only updates the pane's progress texts. The pane makes again only
        /// what changed. Nothing while the details pane is off: turning it on describes again
        /// </summary>
        private void ShowDetails()
        {
            if (!detailsOn) return;
            var catalogue = controller.Catalogue;
            var shown = catalogue.IndexOfPath.TryGetValue(paneFocus, out var focused) ? focused : catalogue.IndexOfPath.TryGetValue(ShownFolder(), out var folder) ? folder : 0;
            var version = catalogue.Version + controller.Lfs.Version + controller.Settings.Version;
            var usagesState = catalogue.UsagesState;
            if (shown == detailEntry && version == detailVersion && tab.HideThirdParty == detailHideThirdParty)
            {
                if (catalogue.UsagesVersion == detailUsagesVersion) return;

                // Before the cache is Ready its version moves per percent of a build and with Unity Search's answers for any asset: the
                // pane shows the progress only, unless the state or the shown file's answer moved. A folder shows no answer
                var progressOnly = usagesState == detailUsagesState && usagesState != MultiBrowserAssetUsagesCache.State.Ready;
                if (progressOnly && !details.Asset.IsFolder)
                {
                    usagesProbe.Users.Clear();
                    catalogue.GetUsages(shown, usagesProbe);
                    progressOnly = usagesProbe.SameAnswer(details.Usages);
                }

                if (progressOnly)
                {
                    detailUsagesVersion = catalogue.UsagesVersion;
                    pane.ShowUsagesProgress();
                    return;
                }
            }

            detailEntry = shown;
            detailVersion = version;
            detailUsagesVersion = catalogue.UsagesVersion;
            detailUsagesState = usagesState;
            detailHideThirdParty = tab.HideThirdParty;
            controller.Describe(shown, details, tab.HideThirdParty);
            paneVm.Catalogue = catalogue;
            paneVm.Details = details;
            paneVm.Pinned = controller.Settings.Pinned.Contains(details.Asset.Path);
            paneVm.InlineInspector = inlineInspector;
            pane.Bind(paneVm);
        }

        /// <summary>
        /// Runs what the rows, the pane, the keys or Unity's Edit menu ask for on <paramref name="paths"/> (the selection, or the
        /// pane's one path); <paramref name="menuPath"/> is the Unity Create item for Create. New and copied assets enter the catalogue
        /// with its rebuild after the project change: the tab selects them by path, the rows show them then
        /// </summary>
        private void RunAction(MultiBrowserUitkAction action, List<string> paths, string menuPath)
        {
            if (controller == null) return;
            var catalogue = controller.Catalogue;
            var first = paths.Count > 0 ? paths[0] : null;

            // Assets itself is never renamed, copied, deleted or moved. New assets go into the first path when it is a folder, else its
            // folder, or the shown folder without a path
            var editable = paths.FindAll(MultiBrowserController.CanChange);
            var firstEntry = first != null && catalogue.IndexOfPath.TryGetValue(first, out var e) ? e : -1;
            var isFolder = firstEntry >= 0 && catalogue.Entries[firstEntry].IsFolder;
            var folder = first == null ? ShownFolder() : isFolder ? first : first.Substring(0, first.LastIndexOf('/'));
            switch (action)
            {
                case MultiBrowserUitkAction.Open:
                    // A folder becomes the zoom root; opened from a search it ends the query (the chips stay). Files open the Unity way and
                    // go to the top of Recent. Configs, materials, textures and assets Unity cannot open go to Unity's Inspector instead
                    foreach (var path in new List<string>(paths))
                    {
                        if (!catalogue.IndexOfPath.TryGetValue(path, out var entry)) continue;
                        var kind = catalogue.Entries[entry].Kind;
                        if (kind == MultiBrowserKind.Folder)
                        {
                            var leftQuery = !string.IsNullOrWhiteSpace(tab.Query);
                            if (leftQuery)
                            {
                                tab.Query = "";
                                topBar.ClearSearch();
                            }

                            if (leftQuery && path == tab.ZoomRoot) ShowTab(MultiBrowserUitkScroll.Top, true);
                            else ZoomTo(path, null);
                            return;
                        }

                        var asset = AssetDatabase.LoadMainAssetAtPath(path);
                        if (asset == null) continue;
                        var inspect = kind == MultiBrowserKind.Config || kind == MultiBrowserKind.Material || kind == MultiBrowserKind.Texture;
                        if (inspect || !AssetDatabase.OpenAsset(asset)) HandToUnity(asset);
                        controller.Settings.MarkRecent(path);
                    }

                    break;

                case MultiBrowserUitkAction.ZoomIn:
                    if (isFolder) ZoomTo(first, null);
                    break;

                case MultiBrowserUitkAction.ShowFolder:
                    // A List or Grid folder's double-click: with the Folders column on, picked there as a click on its row would (the column opens
                    // down to it, the views show it from their top, no history step); with it off, zoomed into
                    if (!isFolder) return;
                    if (!foldersShown)
                    {
                        ZoomTo(first, null);
                        return;
                    }

                    OpenFoldersTo(first);
                    contentsFolder = first;
                    tab.Select(first);
                    ShowTab(MultiBrowserUitkScroll.Top);
                    break;

                case MultiBrowserUitkAction.ZoomOut:
                    // The folder it came from is selected
                    if (tab.ZoomRoot != "Assets") ZoomTo(tab.ZoomRoot.Substring(0, tab.ZoomRoot.LastIndexOf('/')), tab.ZoomRoot);
                    break;

                case MultiBrowserUitkAction.Cut:
                case MultiBrowserUitkAction.Copy:
                    // Onto the clipboard all windows share; the rows dim cut assets once the windows see its version move
                    if (editable.Count > 0) controller.Clipboard.Take(editable, action == MultiBrowserUitkAction.Cut);
                    break;

                case MultiBrowserUitkAction.Paste:
                {
                    // Into the selected folder, the selected file's folder or the shown folder. Cut assets move there and are selected as
                    // a move's are; copies are selected as a duplicate's
                    var onto = PasteOnto(paths);
                    if (controller.PasteFolder(onto) < 0) return;
                    var cut = controller.Clipboard.Cut;
                    var taken = new List<string>(controller.Clipboard.Paths);
                    var pasted = new List<string>();
                    controller.Paste(onto, pasted);
                    if (cut) ShowMoved(taken, pasted);
                    else if (pasted.Count > 0) SelectPath(pasted[0]);
                    break;
                }

                case MultiBrowserUitkAction.Rename:
                    // The name field sits on the asset's row: one the rows do not show (the Contents folder picked in the Folders column) is
                    // revealed there first
                    if (paths.Count != 1 || editable.Count != 1) return;
                    if (!rows.Shows(first)) SelectPath(first);
                    renaming = first;
                    ShowTab(MultiBrowserUitkScroll.Keep);
                    break;

                case MultiBrowserUitkAction.Duplicate:
                {
                    var copies = new List<string>();
                    controller.Duplicate(editable, null, copies);
                    if (copies.Count > 0) SelectPath(copies[0]);
                    break;
                }

                case MultiBrowserUitkAction.Delete:
                {
                    // To the OS trash after a confirm; the deleted ones leave the tab, what could not go stays selected. When everything
                    // went, the neighbour row is selected: chosen while the rows are still there, it is also the scroll anchor
                    if (editable.Count == 0) return;
                    const int listed = 15;
                    var text = string.Join("\n", editable.GetRange(0, Math.Min(listed, editable.Count)));
                    if (editable.Count > listed) text += $"\n… and {editable.Count - listed} more";
                    var title = editable.Count == 1 ? "Delete this asset?" : $"Delete these {editable.Count} assets?";
                    if (!EditorUtility.DisplayDialog(title, text + "\n\nThey go to the trash, where you can restore them.", "Delete", "Cancel")) return;
                    var neighbour = rows.Neighbour(editable, out var neighbourAnchor);
                    var failed = new List<string>();
                    controller.Delete(editable, failed);
                    foreach (var path in editable)
                        if (!failed.Contains(path))
                            tab.Remap(path, null);
                    if (failed.Count > 0)
                    {
                        tab.HiddenSelected.Clear();
                        tab.Selected = failed;
                    }
                    else
                    {
                        tab.Select(neighbour ?? "");
                        tab.Scroll = neighbourAnchor;
                    }

                    ShowTab(MultiBrowserUitkScroll.Restore);
                    break;
                }

                case MultiBrowserUitkAction.Create:
                    // Named in a row of the folder at once, or once a template window's pick arrives (Update)
                    if (controller.StartCreate(menuPath, folder, this) == UnityAssetCreateMenuHackState.Naming) RevealCreation();
                    break;

                case MultiBrowserUitkAction.MoveTo:
                {
                    // The picker opens over the top of the window; the moved assets keep their names and become the selection
                    if (editable.Count == 0) return;
                    var heading = editable.Count == 1 ? $"Move {Path.GetFileName(editable[0])} to…" : $"Move {editable.Count} assets to…";
                    var below = new Rect(position.x + (position.width - 330) / 2, position.y + 64, 330, 1);
                    MultiBrowserUitkMoveToWindow.Open(below, heading, catalogue, tab.HideThirdParty, editable, styleSheet, target =>
                    {
                        if (this == null || controller == null) return;
                        var moved = new List<string>(editable.Count);
                        controller.Move(editable, target, moved);
                        ShowMoved(editable, moved);
                    });
                    break;
                }

                case MultiBrowserUitkAction.FindReferences:
                    // The asset alone selected and in the pane, the pane on, its Used by open; showing the tab also settles a selection the
                    // keys moved into the pane
                    if (first == null || isFolder) return;
                    tab.Select(first);
                    ShowTab(MultiBrowserUitkScroll.Keep);
                    if (!detailsOn) topBarVm.OnDetails(true);
                    pane.RevealUsedBy();
                    break;

                case MultiBrowserUitkAction.Pin:
                    controller.Settings.TogglePins(new List<string>(paths));
                    break;

                case MultiBrowserUitkAction.CopyPath:
                    if (paths.Count > 0) EditorGUIUtility.systemCopyBuffer = string.Join("\n", paths);
                    break;

                case MultiBrowserUitkAction.ShowInExplorer:
                    if (first != null) EditorUtility.RevealInFinder(first);
                    break;

                case MultiBrowserUitkAction.OpenInNewTab:
                {
                    // Another window as a Unity tab next to this one, zoomed into the folder, or the file's folder with the file selected.
                    // Its CreateGUI may run now or later
                    var selected = first != null && !isFolder ? new List<string> { first } : new List<string>();
                    var window = CreateWindow<MultiBrowserUitkWindow>(typeof(MultiBrowserUitkWindow));
                    window.tab = new MultiBrowserTabState
                        { ZoomRoot = folder, Selected = selected, Focused = selected.Count > 0 ? first : "", HideThirdParty = tab.HideThirdParty, Fuzzy = tab.Fuzzy, MatchCase = tab.MatchCase };
                    window.tab.History[0] = new MultiBrowserPlace { ZoomRoot = folder, Selected = new List<string>(selected) };
                    if (window.controller != null) window.ShowTab(MultiBrowserUitkScroll.Reveal, true);
                    break;
                }

                case MultiBrowserUitkAction.Reveal:
                    // A usage row: out of the search, selected as a history step, the zoom root moved to show it without a second step
                    ClearSearch();
                    tab.Reveal(first);
                    ZoomToShow(first, false);
                    ShowTab(MultiBrowserUitkScroll.Reveal, true);
                    break;

                case MultiBrowserUitkAction.OpenInInspector:
                {
                    var asset = AssetDatabase.LoadMainAssetAtPath(first);
                    if (asset != null) HandToUnity(asset);
                    break;
                }

                case MultiBrowserUitkAction.MarkRecent:
                    controller.Settings.MarkRecent(first);
                    break;

                case MultiBrowserUitkAction.ListUnused:
                    // Zoomed into the folder with the Unused chip alone on
                    tab.Zoom(first);
                    tab.Selected = new List<string>();
                    ClearSearch();
                    tab.WholeProject = false;
                    tab.ActiveChips.Add(MultiBrowserSearch.UnusedChip.Label);
                    ShowTab(MultiBrowserUitkScroll.Top);
                    break;
            }
        }

        /// <summary>
        /// The rows' name field ended: a rename goes to the controller, this window's creation is written under the name; a null or
        /// empty name cancels. The renamed or created asset stays selected; a rename commits the selection, so a renamed stand-in stays
        /// the selection
        /// </summary>
        private void EndNaming(string name)
        {
            // The name goes as typed: the controller trims it and refuses a blank one or one that is no file name
            if (rowsVm.NamingCreate)
            {
                // A newer creation (any window) has cancelled this one already. The Selection the creation gives back is the browser's own
                string created = null;
                if (ReferenceEquals(UnityAssetCreateMenuHackApi.Owner, this))
                {
                    created = controller.FinishCreate(name);
                    handedToUnity = Selection.activeObject;
                }

                if (created != null)
                {
                    if (tab.UnitySelection != MultiBrowserUnitySelection.Off) HandToUnity(AssetDatabase.LoadMainAssetAtPath(created));
                    SelectPath(created);
                }
                else ShowTab(MultiBrowserUitkScroll.Keep);
            }
            else
            {
                // The rename moves the catalogue before it returns: the rows are stale, the current place's anchor stands in. The tab and
                // the Contents folder follow the move Unity reported when the tab is shown
                var from = renaming;
                renaming = null;
                var renamed = name != null && name.Trim() != rowsVm.NamingText ? controller.Rename(from, name) : null;
                if (renamed != null) tab.HiddenSelected.Clear();
                ShowTab(MultiBrowserUitkScroll.Restore);
            }

            rows.FocusList();
        }

        /// <summary>
        /// Makes <paramref name="folder"/> the zoom root as a history step with <paramref name="select"/> selected (null = the zoom root's
        /// first row stands in), scrolled to the top; nothing when it is the zoom root already
        /// </summary>
        private void ZoomTo(string folder, string select)
        {
            if (!tab.Zoom(folder)) return;
            tab.Select(select ?? "");
            ShowTab(MultiBrowserUitkScroll.Top, true);
        }

        /// <summary>
        /// Selects <paramref name="path"/>, which may enter the catalogue only with its next rebuild: out of the search, the zoom root
        /// moved to show it as a history step (<see cref="ZoomToShow"/>), the row revealed
        /// </summary>
        private void SelectPath(string path)
        {
            ClearSearch();
            ZoomToShow(path, true);
            tab.Select(path);
            ShowTab(MultiBrowserUitkScroll.Reveal, true);
        }

        /// <summary>
        /// The zoom root for a reveal of <paramref name="path"/>, a history step when <paramref name="historyStep"/>: the tree, and the
        /// views with the Folders column on (its Contents folder then goes to the path's folder), widen it until it holds the path; List
        /// and Grid with the column off list one level only, so they zoom into the path's folder
        /// </summary>
        private void ZoomToShow(string path, bool historyStep)
        {
            if (!RevealsIntoFolder()) tab.ZoomOutToShow(path, historyStep);
            else tab.ZoomToFolderOf(path, historyStep);
        }

        /// <summary>
        /// A reveal (also leaving a search, a creation's folder) zooms into the asset's folder: List and Grid list one level of the zoom
        /// root while the Folders column is off. Else the zoom root widens to hold it (the column then shows its folder)
        /// </summary>
        private bool RevealsIntoFolder() => tab.View != MultiBrowserView.Tree && !foldersShown;

        /// <summary>
        /// The status bar's view switch and Alt+1 / 2 / 3: the tab's view, the selection kept and revealed (the tree opens its folders,
        /// also those of a selection a List stand-in hid); the shown folder stays
        /// </summary>
        private void SwitchView(MultiBrowserView view)
        {
            if (controller == null || view == tab.View) return;
            tab.View = view;
            var selected = tab.HiddenSelected.Count > 0 ? tab.HiddenSelected : tab.Selected;
            if (view == MultiBrowserView.Tree && selected.Count > 0 && !tab.ShowsResults()) OpenFoldersTo(selected[0]);
            ShowTab(MultiBrowserUitkScroll.Reveal);
        }

        /// <summary>
        /// The status bar's slider or Ctrl+mouse wheel over the grid: the Grid's tile size, kept with the window; the tiles show again
        /// around their anchor
        /// </summary>
        private void SetTileSize(int size)
        {
            size = Mathf.Clamp(size, MultiBrowserUitkGrid.MinTileSize, MultiBrowserUitkGrid.MaxTileSize);
            if (controller == null || size == tileSize) return;
            tileSize = size;
            ShowTab(MultiBrowserUitkScroll.Keep);
        }

        /// <summary>
        /// Opens the folders between the zoom root and <paramref name="path"/> in the tab, so the tree and the Folders column show it
        /// </summary>
        private void OpenFoldersTo(string path)
        {
            if (!path.StartsWith(tab.ZoomRoot + "/", StringComparison.OrdinalIgnoreCase)) return;
            for (var slash = path.IndexOf('/', tab.ZoomRoot.Length + 1); slash > 0; slash = path.IndexOf('/', slash + 1))
                if (!tab.Expanded.Contains(path.Substring(0, slash)))
                    tab.Expanded.Add(path.Substring(0, slash));
        }

        /// <summary>
        /// After a move (Move to…, a drop, a cut's paste) of <paramref name="paths"/> to <paramref name="moved"/> (the same order, a refused
        /// one unchanged): the tab and the Contents folder follow the moves Unity reported, and the moved assets become the selection,
        /// out of the search, the zoom root widened to the first as a history step and the row revealed. A zoom root that moved with them
        /// (it is one of them or inside one) stays the zoom root: the selection then does not widen it
        /// </summary>
        private void ShowMoved(List<string> paths, List<string> moved)
        {
            FollowMoves();
            var done = new List<string>();
            var zoomMoved = false;
            for (var i = 0; i < moved.Count; i++)
            {
                if (moved[i] == paths[i]) continue;
                done.Add(moved[i]);
                zoomMoved |= MultiBrowserPaths.IsOrInside(tab.ZoomRoot, moved[i]);
            }

            if (done.Count == 0) return;
            ClearSearch();
            if (!zoomMoved) ZoomToShow(done[0], true);
            tab.Select(done[0]);
            tab.Selected.AddRange(done.GetRange(1, done.Count - 1));
            ShowTab(zoomMoved ? MultiBrowserUitkScroll.Restore : MultiBrowserUitkScroll.Reveal, !zoomMoved);
        }

        /// <summary>
        /// The tab and the Contents folder follow every move Unity reported since they last looked (this window's own, another
        /// window's, an undo or redo, Unity's Project window): the one path by which moves reach them. Before anything reads them against
        /// the catalogue, which follows a move as Unity reports it
        /// </summary>
        private void FollowMoves()
        {
            var moves = controller.Moves;
            for (; followedMoves < moves.Count; followedMoves++)
            {
                var (from, to) = moves[followedMoves];
                tab.Remap(from, to);
                contentsFolder = MultiBrowserPaths.Follow(contentsFolder, from, to);
            }
        }

        /// <summary>
        /// The entry a paste goes onto (<see cref="MultiBrowserController.PasteFolder"/> takes its folder): the first of
        /// <paramref name="paths"/>, the shown folder without one; -1 when the catalogue lacks it
        /// </summary>
        private int PasteOnto(List<string> paths) =>
            controller.Catalogue.IndexOfPath.TryGetValue(paths.Count > 0 ? paths[0] : ShownFolder(), out var onto) ? onto : -1;

        /// <summary>
        /// This window's creation waits for its name: its folder selected and open, out of the search, then shown with the name row. The
        /// views show the name row at the top of the folder: the tree opens it, the Folders column picks it (ShowTab), and List and Grid
        /// with the column off zoom into it
        /// </summary>
        private void RevealCreation()
        {
            var folder = controller.CreateFolder;
            if (!tab.Expanded.Contains(folder)) tab.Expanded.Add(folder);
            if (!RevealsIntoFolder())
            {
                SelectPath(folder);
                return;
            }

            ClearSearch();
            tab.Zoom(folder);
            tab.Select(folder);
            ShowTab(MultiBrowserUitkScroll.Reveal, true);
        }

        /// <summary>
        /// Navigate to's reveal (the controller's <see cref="MultiBrowserController.NavigatePath"/>, the Locate button, Alt+F1):
        /// <paramref name="path"/> revealed as a usage row's (out of the search, a history step, the zoom root or the Contents folder moved
        /// to show it), the window focused with the keys in the list
        /// </summary>
        private void RevealHere(string path)
        {
            if (controller == null) return;
            RunAction(MultiBrowserUitkAction.Reveal, new List<string> { path }, null);
            Focus();
            rows.FocusList();
        }

        /// <summary>
        /// The Locate button and Alt+F1: Unity's active object revealed here when it is an asset under Assets, a prefab instance in a scene
        /// as its prefab asset (of the nearest instance root); anything else does nothing
        /// </summary>
        private void RevealUnitySelection()
        {
            var active = Selection.activeObject;
            var path = MultiBrowserController.AssetPath(active);
            var instanceRoot = path == null && active is GameObject sceneObject ? PrefabUtility.GetNearestPrefabInstanceRoot(sceneObject) : null;
            if (instanceRoot != null) path = MultiBrowserController.AssetPath(PrefabUtility.GetCorrespondingObjectFromSource(instanceRoot));
            if (path != null) RevealHere(path);
        }

        /// <summary>
        /// Unity's Selection changed. Both ways: a new active object that is an asset under Assets is selected here, without a history
        /// step where the shown view holds it, else revealed (a history step only when the zoom root moves). This window's own hand-over
        /// and any change while a creation runs are the browser's own; scene objects and non-assets do nothing
        /// </summary>
        private void OnUnitySelectionChanged()
        {
            var active = Selection.activeObject;
            var own = active == handedToUnity;
            if (!own) handedToUnity = null;
            if (own || controller == null || tab.UnitySelection != MultiBrowserUnitySelection.BothWays ||
                UnityAssetCreateMenuHackApi.State != UnityAssetCreateMenuHackState.None) return;
            var path = MultiBrowserController.AssetPath(active);
            if (path == null || tab.Selected.Count == 1 && tab.Selected[0] == path) return;
            if (!rows.Shows(path))
            {
                SelectPath(path);
                return;
            }

            tab.Select(path);
            ShowTab(MultiBrowserUitkScroll.Reveal);
        }

        /// <summary>
        /// Unity's Selection = <paramref name="asset"/>, remembered as this window's hand-over so Both ways does not reveal it back
        /// </summary>
        private void HandToUnity(UnityEngine.Object asset)
        {
            handedToUnity = asset;
            Selection.activeObject = asset;
        }

        /// <summary>
        /// Clears the query and the chips, and forgets a selection the search hid, without showing: for an action that selects
        /// something else
        /// </summary>
        private void ClearSearch()
        {
            tab.Query = "";
            tab.ActiveChips.Clear();
            tab.HiddenSelected.Clear();
            topBar.ClearSearch();
        }

        /// <summary>
        /// A navigation event of a key the window's KeyDown took goes to no one
        /// </summary>
        private void StopTakenKey(EventBase e)
        {
            if (!keyTaken) return;
            rootVisualElement.focusController.IgnoreEvent(e);
            e.StopPropagation();
        }

        /// <summary>
        /// Whether the event comes from the rows or the Folders column: the view keys and the Edit menu commands act only from there
        /// </summary>
        private bool InView(EventBase e) => e.target is VisualElement target && (target == rows || rows.Contains(target) || folders.Contains(target));

        /// <summary>
        /// The folder the views show: the Contents folder while the Folders column is on (the second-level zoom), else the zoom root
        /// </summary>
        private string ShownFolder() => foldersShown ? contentsFolder : tab.ZoomRoot;

        /// <summary>
        /// The Folders column is on screen: beside the views in the bottom dock, as the open flyout in the side dock
        /// </summary>
        private bool FoldersVisible() => foldersShown && (dock == MultiBrowserDock.Bottom || foldersOpen);
    }
}
