using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// How the window arranges its parts: by its shape, or always the side or the bottom dock
    /// </summary>
    public enum MultiBrowserUitkLayout
    {
        Auto,
        Side,
        Bottom
    }

    /// <summary>
    /// The window's top bar: the Places and Folders toggles, back / forward, the zoom root's breadcrumb, the search field with the hit
    /// count, × and the four search toggles at its end, the Locate button, then the ⋯ menu of the window's settings. Shows its VM and
    /// raises its callbacks; the typing delay is its own
    /// </summary>
    public sealed class MultiBrowserUitkTopBar : VisualElement
    {
        /// <summary>
        /// Typing waits this long before the query goes out, so a burst of keys searches once
        /// </summary>
        private const long SearchDelayMs = 120;

        public sealed class VM
        {
            /// <summary>
            /// The Places rail shows: the sidebar toggle is highlighted
            /// </summary>
            public bool PlacesShown;

            /// <summary>
            /// The Folders column is on: the Folders toggle is highlighted
            /// </summary>
            public bool FoldersShown;

            public string ZoomRoot;
            public bool CanGoBack;
            public bool CanGoForward;
            public string Query;

            /// <summary>
            /// At the field's end: "6 hits" while searching, else ""
            /// </summary>
            public string HitCount;

            public bool Searching;
            public bool WholeProject;
            public bool Fuzzy;
            public bool MatchCase;
            public bool HideThirdParty;

            /// <summary>
            /// The breadcrumb on its own row under the search row, where the top row has no room for it; else between forward and the
            /// search field
            /// </summary>
            public bool BreadcrumbOwnRow;

            /// <summary>
            /// The ⋯ menu's settings
            /// </summary>
            public bool DetailsOn;

            public bool InlineInspector;
            public MultiBrowserUnitySelection UnitySelection;
            public MultiBrowserUitkLayout Layout;

            /// <summary>
            /// The sidebar toggle: the Places rail shown or hidden
            /// </summary>
            public Action<bool> OnPlaces;

            /// <summary>
            /// The Folders toggle: the Folders column on or off
            /// </summary>
            public Action<bool> OnFolders;

            public Action OnBack;
            public Action OnForward;

            /// <summary>
            /// A breadcrumb segment: the folder to zoom out to
            /// </summary>
            public Action<string> OnZoom;

            /// <summary>
            /// The search text, once typing paused; an emptied query at once
            /// </summary>
            public Action<string> OnQuery;

            /// <summary>
            /// The × in the field: as Esc
            /// </summary>
            public Action OnClear;

            public Action<bool> OnWholeProject;
            public Action<bool> OnFuzzy;
            public Action<bool> OnMatchCase;
            public Action<bool> OnHideThirdParty;
            public Action<bool> OnDetails;
            public Action<bool> OnInlineInspector;
            public Action<MultiBrowserUnitySelection> OnUnitySelection;
            public Action<MultiBrowserUitkLayout> OnLayout;

            /// <summary>
            /// The Locate button: Unity's selection revealed here
            /// </summary>
            public Action OnLocate;
        }

        private readonly VisualElement topRow;
        private readonly VisualElement breadcrumbRow;
        private readonly Button placesToggle;
        private readonly Button foldersToggle;
        private readonly Button backButton;
        private readonly Button forwardButton;
        private readonly VisualElement breadcrumb;
        private readonly VisualElement searchBox;
        private readonly TextField search;
        private readonly Label hitCount;
        private readonly Button clearButton;
        private readonly Button scopeToggle;
        private readonly Button fuzzyToggle;
        private readonly Button matchCaseToggle;
        private readonly Button thirdPartyToggle;

        /// <summary>
        /// Raises the typed query after <see cref="SearchDelayMs"/>; while it waits, a Bind leaves the field's text alone
        /// </summary>
        private readonly IVisualElementScheduledItem pendingQuery;

        private bool typing;
        private VM vm;

        /// <summary>
        /// Builds the rows; the controls raise the callbacks of the VM bound last. Only the search field takes keyboard focus: buttons
        /// and toggles leave it with the list or the search field
        /// </summary>
        public MultiBrowserUitkTopBar()
        {
            AddToClassList("pb-topbar");
            topRow = new VisualElement();
            topRow.AddToClassList("pb-topbar-row");
            Add(topRow);
            breadcrumbRow = new VisualElement();
            breadcrumbRow.AddToClassList("pb-breadcrumb-row");
            Add(breadcrumbRow);

            // The Places and Folders toggles at the far left, back, forward, the breadcrumb, a spacer
            placesToggle = IconButton(MultiBrowserUitkIcon.Shape.Sidebar, "Places (Pinned / Recent)", () => vm.OnPlaces(!vm.PlacesShown));
            placesToggle.AddToClassList("pb-column-toggle");
            topRow.Add(placesToggle);
            foldersToggle = IconButton(MultiBrowserUitkIcon.Shape.FolderTree, "Folders (second-level zoom)", () => vm.OnFolders(!vm.FoldersShown));
            foldersToggle.AddToClassList("pb-column-toggle");
            topRow.Add(foldersToggle);
            backButton = IconButton(MultiBrowserUitkIcon.Shape.Back, "Back (Alt+Left)", () => vm.OnBack());
            forwardButton = IconButton(MultiBrowserUitkIcon.Shape.Forward, "Forward (Alt+Right)", () => vm.OnForward());
            backButton.AddToClassList("pb-nav-button");
            forwardButton.AddToClassList("pb-nav-button");
            topRow.Add(backButton);
            topRow.Add(forwardButton);
            breadcrumb = new VisualElement();
            breadcrumb.AddToClassList("pb-breadcrumb");
            topRow.Add(breadcrumb);
            var spacer = new VisualElement();
            spacer.AddToClassList("pb-spacer");
            topRow.Add(spacer);

            // The search field: the magnifier, the text, the hit count, × while there is text, a divider and the search toggles
            searchBox = new VisualElement();
            searchBox.AddToClassList("pb-search");
            topRow.Add(searchBox);
            var magnifier = new MultiBrowserUitkIcon(MultiBrowserUitkIcon.Shape.Search);
            magnifier.AddToClassList("pb-search-icon");
            searchBox.Add(magnifier);
            search = new TextField();
            search.AddToClassList("pb-search-field");
            searchBox.Add(search);
            hitCount = new Label();
            hitCount.AddToClassList("pb-search-hits");
            searchBox.Add(hitCount);
            clearButton = IconButton(MultiBrowserUitkIcon.Shape.Clear, "Clear the search (Esc)", () => vm.OnClear());
            clearButton.AddToClassList("pb-search-clear");
            searchBox.Add(clearButton);
            var divider = new VisualElement();
            divider.AddToClassList("pb-search-divider");
            searchBox.Add(divider);
            var toggles = new VisualElement();
            toggles.AddToClassList("pb-search-toggles");
            searchBox.Add(toggles);
            scopeToggle = IconButton(MultiBrowserUitkIcon.Shape.Scope, null, () => vm.OnWholeProject(!vm.WholeProject));
            fuzzyToggle = IconButton(MultiBrowserUitkIcon.Shape.Fuzzy, null, () => vm.OnFuzzy(!vm.Fuzzy));
            matchCaseToggle = IconButton(MultiBrowserUitkIcon.Shape.MatchCase, null, () => vm.OnMatchCase(!vm.MatchCase));
            thirdPartyToggle = IconButton(MultiBrowserUitkIcon.Shape.ThirdParty, null, () => vm.OnHideThirdParty(!vm.HideThirdParty));
            foreach (var toggle in new[] { scopeToggle, fuzzyToggle, matchCaseToggle, thirdPartyToggle })
            {
                toggle.AddToClassList("pb-search-toggle");
                toggles.Add(toggle);
            }

            pendingQuery = search.schedule.Execute(() =>
            {
                typing = false;
                vm.OnQuery(search.value);
            });
            pendingQuery.Pause();
            search.RegisterValueChangedCallback(e =>
            {
                clearButton.style.display = e.newValue.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;

                // Emptying the query ends the search at once, as Esc does
                if (string.IsNullOrWhiteSpace(e.newValue) && !string.IsNullOrWhiteSpace(e.previousValue))
                {
                    pendingQuery.Pause();
                    typing = false;
                    vm.OnQuery(e.newValue);
                    return;
                }

                typing = true;
                pendingQuery.ExecuteLater(SearchDelayMs);
            });

            // The Locate button, then the ⋯ menu: Unity's native menu below the button
            var locate = IconButton(MultiBrowserUitkIcon.Shape.Locate, "Reveal Unity's selection here (Alt+F1)", () => vm.OnLocate());
            locate.AddToClassList("pb-locate-button");
            topRow.Add(locate);
            var more = IconButton(MultiBrowserUitkIcon.Shape.More, "More options", null);
            more.AddToClassList("pb-more-button");
            more.clicked += () =>
            {
                var menu = new GenericMenu();
                menu.AddItem(new GUIContent("Details pane %i"), vm.DetailsOn, () => vm.OnDetails(!vm.DetailsOn));
                menu.AddItem(new GUIContent("Inline inspector"), vm.InlineInspector, () => vm.OnInlineInspector(!vm.InlineInspector));
                menu.AddSeparator("");
                menu.AddDisabledItem(new GUIContent("Control Unity selection"));
                foreach (var (value, label) in new[]
                         {
                             (MultiBrowserUnitySelection.Off, "Off"),
                             (MultiBrowserUnitySelection.ToUnity, "Browser → Unity"),
                             (MultiBrowserUnitySelection.BothWays, "Both ways")
                         })
                    menu.AddItem(new GUIContent(label), vm.UnitySelection == value, () => vm.OnUnitySelection(value));
                menu.AddSeparator("");
                menu.AddDisabledItem(new GUIContent("Layout"));
                menu.AddItem(new GUIContent("Auto (by window shape)"), vm.Layout == MultiBrowserUitkLayout.Auto, () => vm.OnLayout(MultiBrowserUitkLayout.Auto));
                menu.AddItem(new GUIContent("Side (tree over details)"), vm.Layout == MultiBrowserUitkLayout.Side, () => vm.OnLayout(MultiBrowserUitkLayout.Side));
                menu.AddItem(new GUIContent("Bottom (columns)"), vm.Layout == MultiBrowserUitkLayout.Bottom, () => vm.OnLayout(MultiBrowserUitkLayout.Bottom));
                menu.DropDown(more.worldBound);
            };
            topRow.Add(more);

            // A click on a search toggle while the search field has focus leaves focus there, so typing goes on
            toggles.RegisterCallback<PointerDownEvent>(e =>
            {
                if (InSearchField(focusController?.focusedElement as VisualElement)) focusController.IgnoreEvent(e);
            }, TrickleDown.TrickleDown);
        }

        /// <summary>
        /// Whether <paramref name="element"/> is the search field or inside it: an event's target, the focused element
        /// </summary>
        public bool InSearchField(VisualElement element) => element != null && (element == search || search.Contains(element));

        /// <summary>
        /// A query still waiting for its typing delay goes out now: Down, PageUp, PageDown and Enter from the field act on its results
        /// </summary>
        public void FlushQuery()
        {
            if (!pendingQuery.isActive) return;
            pendingQuery.Pause();
            typing = false;
            vm.OnQuery(search.value);
        }

        /// <summary>
        /// Backspace from the list: the query's last character goes, and the field takes focus with the caret at the end; false with an
        /// empty field. Select-all on focus, which the move would apply, comes back on the next tick for Shift+Tab and Ctrl+K
        /// </summary>
        public bool BackspaceQuery()
        {
            if (search.value.Length == 0) return false;
            var query = search.value.Substring(0, search.value.Length - 1);
            search.value = query;
            search.selectAllOnFocus = false;
            search.Focus();
            search.SelectRange(query.Length, query.Length);
            search.schedule.Execute(() => search.selectAllOnFocus = true);
            return true;
        }

        /// <summary>
        /// Shows <paramref name="vm"/>: the breadcrumb is rebuilt, the rest updated in place
        /// </summary>
        public void Bind(VM vm)
        {
            this.vm = vm;
            placesToggle.EnableInClassList("pb-column-toggle--on", vm.PlacesShown);
            foldersToggle.EnableInClassList("pb-column-toggle--on", vm.FoldersShown);
            backButton.SetEnabled(vm.CanGoBack);
            forwardButton.SetEnabled(vm.CanGoForward);

            // Breadcrumb: each segment zooms out to its folder; in the top row or on its own row
            var segments = vm.ZoomRoot.Split('/');
            var rootName = segments[segments.Length - 1];
            breadcrumb.Clear();
            for (var i = 0; i < segments.Length; i++)
            {
                if (i > 0)
                {
                    var separator = new Label("›");
                    separator.AddToClassList("pb-crumb-separator");
                    breadcrumb.Add(separator);
                }

                var target = string.Join("/", segments, 0, i + 1);
                var crumb = new Button(() => this.vm.OnZoom(target)) { text = segments[i], focusable = false };
                crumb.AddToClassList("pb-crumb");
                crumb.EnableInClassList("pb-crumb--current", i == segments.Length - 1);
                breadcrumb.Add(crumb);
            }

            if (vm.BreadcrumbOwnRow && breadcrumb.parent != breadcrumbRow) breadcrumbRow.Add(breadcrumb);
            else if (!vm.BreadcrumbOwnRow && breadcrumb.parent != topRow) topRow.Insert(topRow.IndexOf(forwardButton) + 1, breadcrumb);
            breadcrumbRow.style.display = vm.BreadcrumbOwnRow ? DisplayStyle.Flex : DisplayStyle.None;
            EnableInClassList("pb-topbar--stacked", vm.BreadcrumbOwnRow);

            // The field, its hit count and ×; the toggles light up while on, their tooltips say the state and the click
            if (!typing && search.value != vm.Query) search.SetValueWithoutNotify(vm.Query);
            search.textEdition.placeholder = vm.WholeProject ? "Search the whole project · Ctrl+K" : $"Search in {rootName} · Ctrl+K";
            hitCount.text = vm.HitCount;
            clearButton.style.display = search.value.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            searchBox.EnableInClassList("pb-search--active", vm.Searching);
            scopeToggle.tooltip = vm.WholeProject
                ? $"Scope: whole project (Alt+S) · click to search in {rootName}"
                : $"Scope: search in {rootName} (Alt+S) · click for the whole project";
            fuzzyToggle.tooltip = vm.Fuzzy
                ? "Fuzzy match: on (Alt+Z) · click to match the text as typed"
                : "Fuzzy match: off (Alt+Z) · click to also match initials and scattered letters";
            matchCaseToggle.tooltip = vm.MatchCase ? "Match case: on (Alt+C) · click to ignore case" : "Match case: off (Alt+C) · click to match case";
            thirdPartyToggle.tooltip = vm.HideThirdParty
                ? "Hide third-party: on (Alt+H) · click to show Assets/ThirdParty*"
                : "Hide third-party: off (Alt+H) · click to hide Assets/ThirdParty*";
            scopeToggle.EnableInClassList("pb-search-toggle--on", vm.WholeProject);
            fuzzyToggle.EnableInClassList("pb-search-toggle--on", vm.Fuzzy);
            matchCaseToggle.EnableInClassList("pb-search-toggle--on", vm.MatchCase);
            thirdPartyToggle.EnableInClassList("pb-search-toggle--on", vm.HideThirdParty);

            // An icon's colour follows its button's classes and enabled state only through a repaint
            this.Query<MultiBrowserUitkIcon>().ForEach(icon => icon.MarkDirtyRepaint());
        }

        /// <summary>
        /// Ctrl+K: the search field with its text selected
        /// </summary>
        public void FocusSearch()
        {
            search.Focus();
            search.SelectAll();
        }

        /// <summary>
        /// Leaving the search: the field empties and a query still waiting for its delay is dropped
        /// </summary>
        public void ClearSearch()
        {
            pendingQuery.Pause();
            typing = false;
            search.SetValueWithoutNotify("");
            clearButton.style.display = DisplayStyle.None;
        }

        /// <summary>
        /// A button holding one icon that never takes keyboard focus
        /// </summary>
        private static Button IconButton(MultiBrowserUitkIcon.Shape shape, string tooltip, Action clicked)
        {
            var button = new Button(clicked) { tooltip = tooltip, focusable = false };
            button.AddToClassList("pb-icon-button");
            button.Add(new MultiBrowserUitkIcon(shape));
            return button;
        }
    }
}
