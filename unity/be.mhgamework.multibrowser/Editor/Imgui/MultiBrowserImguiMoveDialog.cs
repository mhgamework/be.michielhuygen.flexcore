using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MHGameWork.MultiBrowser
{
    public enum MultiBrowserImguiDialogResult : byte { None, Cancel, Submit }

    /// <summary>
    /// The Move to… picker: a drop-down window with a query field and the project's folders, in tree order without a query, else ranked
    /// by the search's score, fuzzy off; never one the move refuses. Up/Down pick, Enter or a double-click = Submit, Escape or a click
    /// outside = Cancel. Its owner reads <see cref="Result"/> and <see cref="Folder"/>; what Submit means is the owner's, the dialog
    /// never knows
    /// </summary>
    public sealed class MultiBrowserImguiMoveDialog : EditorWindow
    {
        /// <summary>
        /// None while open. Readable after the window closed: the owner keeps the reference (Unity's == null is true by then)
        /// </summary>
        public MultiBrowserImguiDialogResult Result;

        /// <summary>
        /// The picked folder, on Submit
        /// </summary>
        public string Folder;

        private const float RowHeight = 22;
        private const string QueryControl = "ProjectBrowserMoveQuery";

        private static readonly List<MultiBrowserChip> foldersOnly = new List<MultiBrowserChip>
            { new MultiBrowserChip { Label = "Folders", Kinds = MultiBrowserKindMask.Folder } };

        private MultiBrowserAssetCatalogue catalogue;
        private bool hideThirdParty;
        private string caption;
        private string query = "";

        /// <summary>
        /// The assets that move and may, which the catalogue has (Assets itself never moves): the folders their move refuses are left out
        /// </summary>
        private List<string> moving;

        /// <summary>
        /// The query the rows are for; null = rebuild
        /// </summary>
        private string shownQuery;

        /// <summary>
        /// The rows: entry indices of the folders for the query
        /// </summary>
        private readonly List<int> folders = new List<int>();

        private readonly MultiBrowserSearchOutput found = new MultiBrowserSearchOutput();
        private int selected;
        private int top;
        private bool focusQuery = true;

        private readonly GUIContent content = new GUIContent();
        private GUIStyle captionStyle;
        private GUIStyle nameStyle;
        private GUIStyle pathStyle;
        private GUIStyle footerStyle;

        /// <summary>
        /// Opens the picker for <paramref name="moving"/> centred near the top of <paramref name="owner"/> (screen space). Folders below
        /// Assets/ThirdParty* are left out with <paramref name="hideThirdParty"/>
        /// </summary>
        public static MultiBrowserImguiMoveDialog Open(Rect owner, string caption, MultiBrowserAssetCatalogue catalogue, bool hideThirdParty, List<string> moving)
        {
            var dialog = CreateInstance<MultiBrowserImguiMoveDialog>();
            dialog.catalogue = catalogue;
            dialog.hideThirdParty = hideThirdParty;
            dialog.caption = caption;
            dialog.moving = moving.FindAll(path => MultiBrowserController.CanChange(path) && catalogue.IndexOfPath.ContainsKey(path));
            var size = new Vector2(Mathf.Clamp(owner.width - 40, 320, 560), 380);
            dialog.ShowAsDropDown(new Rect(owner.x + (owner.width - size.x) * 0.5f, owner.y + 48, size.x, 0), size);
            return dialog;
        }

        private void OnGUI()
        {
            // A domain reload drops the owner's link: nothing to answer to
            if (catalogue == null)
            {
                Close();
                GUIUtility.ExitGUI();
            }

            var e = Event.current;
            var area = new Rect(0, 0, position.width, position.height);
            var visibleRows = Mathf.Max(1, (int)((area.height - 84) / RowHeight));

            // Keys before the query field, which keeps the rest: Escape cancels, Enter submits, Up/Down/PageUp/PageDown move the pick
            if (e.type == EventType.KeyDown)
            {
                var step = e.keyCode switch
                {
                    KeyCode.UpArrow => -1, KeyCode.DownArrow => 1, KeyCode.PageUp => -visibleRows, KeyCode.PageDown => visibleRows, _ => 0
                };
                if (e.keyCode == KeyCode.Escape) Result = MultiBrowserImguiDialogResult.Cancel;
                else if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && folders.Count > 0)
                {
                    Folder = catalogue.Entries[folders[selected]].Path;
                    Result = MultiBrowserImguiDialogResult.Submit;
                }
                else if (step != 0) selected = Mathf.Clamp(selected + step, 0, Mathf.Max(folders.Count - 1, 0));

                if (step != 0 || e.keyCode is KeyCode.Escape or KeyCode.Return or KeyCode.KeypadEnter) e.Use();
                if (Result != MultiBrowserImguiDialogResult.None)
                {
                    Close();
                    GUIUtility.ExitGUI();
                }
            }

            // The rows for the query: without one every folder in tree order, Assets first; else the matching folders best first, Assets
            // itself where its score puts it when it matches
            if (shownQuery != query)
            {
                shownQuery = query;
                folders.Clear();
                var entries = catalogue.Entries;
                var assets = catalogue.IndexOfPath.TryGetValue("Assets", out var a) ? a : 0;
                if (query.Trim().Length == 0)
                {
                    folders.Add(assets);
                    MultiBrowserSearch.AddFolders(catalogue, assets, hideThirdParty, folders);
                }
                else
                {
                    var input = new MultiBrowserSearchInput { Text = query, ScopeRoot = "Assets", Chips = foldersOnly, HideThirdParty = hideThirdParty, Flat = true };
                    MultiBrowserSearch.Run(catalogue, input, found);
                    var assetsScore = MultiBrowserSearch.Score(input, entries[assets], found.Highlights);
                    foreach (var row in found.Rows)
                    {
                        if (assetsScore >= 0 && row.Score < assetsScore)
                        {
                            folders.Add(assets);
                            assetsScore = -1;
                        }

                        folders.Add(row.Entry);
                    }

                    if (assetsScore >= 0) folders.Add(assets);
                }

                // Never a folder the move refuses for one of the assets, by the drop rule: the folder it is in already, a moving folder
                // itself or one below it
                if (moving.Count > 0) folders.RemoveAll(f => catalogue.DropFolder(moving, f, false) < 0);

                selected = 0;
                top = 0;
            }

            if (captionStyle == null)
            {
                captionStyle = new GUIStyle(EditorStyles.boldLabel) { padding = new RectOffset(10, 10, 0, 0) };
                nameStyle = new GUIStyle(EditorStyles.label) { padding = new RectOffset(10, 4, 0, 0) };
                pathStyle = new GUIStyle(EditorStyles.label) { normal = { textColor = MultiBrowserImguiStyles.DimColor }, clipping = TextClipping.Clip };
                footerStyle = new GUIStyle(EditorStyles.miniLabel) { padding = new RectOffset(10, 10, 0, 0), normal = { textColor = MultiBrowserImguiStyles.SubColor } };
            }

            // Caption and query field, focused when the picker opens
            if (e.type == EventType.Repaint) EditorStyles.toolbar.Draw(new Rect(0, 0, area.width, 26), false, false, false, false);
            GUI.Label(new Rect(0, 0, area.width, 26), caption, captionStyle);
            GUI.SetNextControlName(QueryControl);
            query = EditorGUI.TextField(new Rect(10, 32, area.width - 20, 20), query, EditorStyles.toolbarSearchField);
            if (focusQuery)
            {
                EditorGUI.FocusTextInControl(QueryControl);
                focusQuery = false;
            }

            // The rows that fit, scrolled so the pick shows; the wheel scrolls, a click picks, a double-click submits
            var listRect = new Rect(0, 58, area.width, visibleRows * RowHeight);
            if (selected < top) top = selected;
            if (selected >= top + visibleRows) top = selected - visibleRows + 1;
            if (e.type == EventType.ScrollWheel && listRect.Contains(e.mousePosition))
            {
                top = Mathf.Clamp(top + (e.delta.y > 0 ? 3 : -3), 0, Mathf.Max(folders.Count - visibleRows, 0));
                selected = Mathf.Clamp(selected, top, Mathf.Max(top + visibleRows - 1, 0));
                e.Use();
            }

            for (var k = top; k < folders.Count && k < top + visibleRows; k++)
            {
                var rowRect = new Rect(listRect.x, listRect.y + (k - top) * RowHeight, listRect.width, RowHeight);
                if (e.type == EventType.MouseDown && e.button == 0 && rowRect.Contains(e.mousePosition))
                {
                    selected = k;
                    if (e.clickCount == 2)
                    {
                        Folder = catalogue.Entries[folders[k]].Path;
                        Result = MultiBrowserImguiDialogResult.Submit;
                        Close();
                        GUIUtility.ExitGUI();
                    }

                    e.Use();
                }

                if (e.type != EventType.Repaint) continue;

                // The folder's name, then its path from below Assets dimmed
                if (k == selected) EditorGUI.DrawRect(rowRect, new Color32(0x2c, 0x5d, 0x87, 255));
                var entry = catalogue.Entries[folders[k]];
                content.text = entry.Name;
                var nameWidth = nameStyle.CalcSize(content).x;
                nameStyle.Draw(new Rect(rowRect.x, rowRect.y, nameWidth, rowRect.height), content, false, false, false, false);
                content.text = entry.Path.Length > 7 ? entry.Path.Substring(7) : entry.Path;
                pathStyle.Draw(new Rect(rowRect.x + nameWidth + 6, rowRect.y, Mathf.Max(rowRect.width - nameWidth - 16, 0), rowRect.height), content, false, false, false, false);
            }

            content.text = null;
            GUI.Label(new Rect(0, area.height - 22, area.width, 22), folders.Count == 0 ? "No folder matches" : "Enter moves · Esc cancels · substring of the name, with '/' of the path", footerStyle);
        }

        /// <summary>
        /// Closed without an answer (a click outside closes a drop-down): Cancel
        /// </summary>
        private void OnDestroy()
        {
            if (Result == MultiBrowserImguiDialogResult.None) Result = MultiBrowserImguiDialogResult.Cancel;
        }
    }
}
