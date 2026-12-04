using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The Move to… picker: a drop-down with a search field over the catalogue's folders, matched as the browser's search does with
    /// Fuzzy off, without the folders the move refuses. Enter or a double-click hands the highlighted folder to the caller, Esc or a
    /// click elsewhere closes it
    /// </summary>
    public sealed class MultiBrowserUitkMoveToWindow : EditorWindow
    {
        private static readonly List<MultiBrowserChip> foldersOnly = new List<MultiBrowserChip>
        {
            new MultiBrowserChip { Label = "Folders", Kinds = MultiBrowserKindMask.Folder }
        };

        private MultiBrowserAssetCatalogue catalogue;
        private StyleSheet styleSheet;
        private bool hideThirdParty;
        private string heading;
        private Action<string> chosen;

        /// <summary>
        /// The moving assets the catalogue has: a folder a drop of them would refuse is not listed
        /// </summary>
        private List<string> moving;

        /// <summary>
        /// The list's items: paths of the folders that match, best first; paths, so a catalogue rebuild while the picker is open
        /// changes nothing
        /// </summary>
        private readonly List<string> folders = new List<string>();

        private readonly MultiBrowserSearchOutput search = new MultiBrowserSearchOutput();

        /// <summary>
        /// Opens the picker for <paramref name="moving"/> under <paramref name="below"/> (screen space) with the browser's
        /// <paramref name="styleSheet"/>. <paramref name="chosen"/> gets the chosen folder's path after the picker closed
        /// </summary>
        public static void Open(Rect below, string heading, MultiBrowserAssetCatalogue catalogue, bool hideThirdParty, List<string> moving, StyleSheet styleSheet,
            Action<string> chosen)
        {
            var window = CreateInstance<MultiBrowserUitkMoveToWindow>();
            window.catalogue = catalogue;
            window.moving = moving.FindAll(catalogue.IndexOfPath.ContainsKey);
            window.hideThirdParty = hideThirdParty;
            window.styleSheet = styleSheet;
            window.heading = heading;
            window.chosen = chosen;
            window.ShowAsDropDown(below, new Vector2(330, 360));
        }

        private void CreateGUI()
        {
            // A domain reload keeps the window but not the caller: nothing to pick for
            if (catalogue == null)
            {
                Close();
                return;
            }

            var root = rootVisualElement;
            if (styleSheet != null) root.styleSheets.Add(styleSheet);
            root.AddToClassList("pb-move");

            var header = new VisualElement();
            header.AddToClassList("pb-move-header");
            root.Add(header);
            var headingLabel = new Label(heading);
            headingLabel.AddToClassList("pb-move-title");
            header.Add(headingLabel);
            var field = new TextField();
            field.AddToClassList("pb-move-search");
            field.textEdition.placeholder = "Folder";
            header.Add(field);

            var list = new ListView { fixedItemHeight = 26, selectionType = SelectionType.Single, itemsSource = folders, focusable = false };
            list.AddToClassList("pb-move-list");
            root.Add(list);
            var folderIcon = EditorGUIUtility.IconContent("Folder Icon").image;
            list.makeItem = () =>
            {
                var row = new VisualElement();
                row.AddToClassList("pb-move-row");
                var icon = new Image { image = folderIcon };
                icon.AddToClassList("pb-folder-icon");
                row.Add(icon);
                var name = new Label();
                name.AddToClassList("pb-move-name");
                row.Add(name);
                var path = new Label();
                path.AddToClassList("pb-move-path");
                row.Add(path);
                return row;
            };
            list.bindItem = (row, i) =>
            {
                var path = folders[i];
                ((Label)row[1]).text = path.Substring(path.LastIndexOf('/') + 1);
                ((Label)row[2]).text = path.Length > "Assets/".Length ? path.Substring("Assets/".Length) : "";
            };

            var footer = new Label("Enter moves · Esc cancels · same matching as search");
            footer.AddToClassList("pb-move-footer");
            root.Add(footer);

            // The chosen folder goes to the caller after the picker closed, so a dialog the caller opens is not under it
            Action<int> choose = i =>
            {
                if (i < 0 || i >= folders.Count) return;
                var path = folders[i];
                Close();
                chosen(path);
            };
            list.itemsChosen += _ => choose(list.selectedIndex);

            // Every key filters the folders: without text all of them in tree order, with text the search's ranking; never one the move
            // refuses for one of the assets, by the drop rule (the folder it is in, a moving folder or one below it). The best match is
            // highlighted
            Action filter = () =>
            {
                folders.Clear();
                var entries = catalogue.Entries;
                if (field.value.Trim().Length == 0)
                {
                    for (var i = 0; i < entries.Count; i++)
                    {
                        if (hideThirdParty && MultiBrowserSearch.IsThirdParty(entries[i])) i = entries[i].End - 1;
                        else if (entries[i].IsFolder) folders.Add(entries[i].Path);
                    }
                }
                else
                {
                    MultiBrowserSearch.Run(catalogue, new MultiBrowserSearchInput
                        { Text = field.value, ScopeRoot = "Assets", Chips = foldersOnly, HideThirdParty = hideThirdParty, Flat = true }, search);
                    foreach (var row in search.Rows) folders.Add(entries[row.Entry].Path);
                }

                if (moving.Count > 0) folders.RemoveAll(path => catalogue.DropFolder(moving, catalogue.IndexOfPath[path], false) < 0);
                list.RefreshItems();
                list.SetSelectionWithoutNotify(folders.Count > 0 ? new[] { 0 } : Array.Empty<int>());
                if (folders.Count > 0) list.ScrollToItem(0);
            };
            field.RegisterValueChangedCallback(_ => filter());
            filter();

            // Keys while typing: Up / Down move the highlight, Enter chooses it, Esc closes
            root.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.UpArrow)
                {
                    if (folders.Count == 0) return;
                    var at = Mathf.Clamp(list.selectedIndex + (e.keyCode == KeyCode.DownArrow ? 1 : -1), 0, folders.Count - 1);
                    list.SetSelectionWithoutNotify(new[] { at });
                    list.ScrollToItem(at);
                }
                else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) choose(list.selectedIndex);
                else if (e.keyCode == KeyCode.Escape) Close();
                else return;

                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationMoveEvent>(e => e.StopPropagation(), TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationSubmitEvent>(e => e.StopPropagation(), TrickleDown.TrickleDown);
            field.schedule.Execute(() => field.Focus());
        }
    }
}
