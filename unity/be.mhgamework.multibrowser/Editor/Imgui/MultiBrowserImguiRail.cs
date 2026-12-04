using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The IMGUI window's Places rail: a Pinned and a Recent header, each over its rows (folder icon or type tag, the name, its folder
    /// dimmed), in a column with its own scroll. Draws the data it is given and adds what the user asked for to the window's actions; the
    /// scroll, the highlighted row and its keyboard focus are its own
    /// </summary>
    internal sealed class MultiBrowserImguiRail
    {
        public struct Data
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
            /// The tab's focused path: the highlighted row shows as selected only while it is this path
            /// </summary>
            public string Focused;
        }

        public const float Width = 200;
        private const float RowHeight = 20;

        /// <summary>
        /// A drag starts once the pointer moved this far from the press
        /// </summary>
        private const float DragDistance = 6;

        /// <summary>
        /// The control id's hint, so the id stays the same while the controls drawn before the rail change (the breadcrumb's buttons)
        /// </summary>
        private static readonly int controlHint = nameof(MultiBrowserImguiRail).GetHashCode();

        private static readonly Color32 background = new Color32(0x20, 0x20, 0x20, 255);
        private static readonly Color32 border = new Color32(0x16, 0x16, 0x16, 255);
        private static readonly Color32 hoverColor = new Color32(0x2a, 0x2a, 0x2a, 255);
        private static readonly Color32 selectedColor = new Color32(0x2c, 0x5d, 0x87, 255);
        private static readonly Color32 selectedUnfocusedColor = new Color32(0x4d, 0x4d, 0x4d, 255);

        private Vector2 scroll;

        /// <summary>
        /// The highlighted row by its section and path: entry indices change with every catalogue
        /// </summary>
        private MultiBrowserSections highlightSection;

        private string highlightPath;

        /// <summary>
        /// The rail's control id in the last event, for its keyboard focus (a press on the rail takes it)
        /// </summary>
        private int controlId;

        /// <summary>
        /// The row the left button went down on (-1 = none) and where: a release on it without a drag is a click
        /// </summary>
        private int pressed = -1;

        private Vector2 pressPoint;

        private readonly GUIContent content = new GUIContent();
        private GUIStyle nameStyle;
        private GUIStyle subStyle;

        public bool HasFocus() => controlId != 0 && GUIUtility.keyboardControl == controlId;

        /// <summary>
        /// Call in every event from the window's OnGUI. A click selects a row (a folder zooms in), a double-click or Enter opens it (a
        /// folder zooms in), Up / Down move the selection, a drag carries the asset out, a right-click shows the row menu
        /// </summary>
        public void Render(Rect rect, in Data data, List<MultiBrowserImguiAction> output)
        {
            var e = Event.current;
            controlId = GUIUtility.GetControlID(controlHint, FocusType.Keyboard, rect);
            if (nameStyle == null)
            {
                nameStyle = new GUIStyle(EditorStyles.label) { padding = new RectOffset(), clipping = TextClipping.Clip };
                subStyle = new GUIStyle(EditorStyles.miniLabel) { padding = new RectOffset(), clipping = TextClipping.Clip, normal = { textColor = MultiBrowserImguiStyles.DimColor } };
            }

            // Lines: the Pinned header, the pinned rows, the Recent header, the recent rows. Row r sits on line r + 1, or r + 2 once it is
            // a recent one
            var rows = data.Rows;
            var pinnedCount = 0;
            while (pinnedCount < rows.Count && rows[pinnedCount].Section == MultiBrowserSections.Pinned) pinnedCount++;
            var lineCount = rows.Count + 2;
            var entries = data.Catalogue.Entries;
            var highlighted = -1;
            for (var r = 0; r < rows.Count && highlighted < 0; r++)
                if (rows[r].Section == highlightSection && entries[rows[r].Entry].Path == highlightPath && highlightPath == data.Focused)
                    highlighted = r;

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, background);
                EditorGUI.DrawRect(new Rect(rect.xMax - 1, rect.y, 1, rect.height), border);
            }

            var view = new Rect(rect.x, rect.y + 2, rect.width - 1, rect.height - 2);
            scroll = GUI.BeginScrollView(view, scroll, new Rect(0, 0, 0, lineCount * RowHeight), false, false, GUIStyle.none, GUI.skin.verticalScrollbar);

            // Scroll view space from here: the visible band is [scroll.y, scroll.y + view.height)
            var pointerLine = -1;
            if (e.mousePosition.y >= scroll.y && e.mousePosition.y < scroll.y + view.height && e.mousePosition.x >= 0 && e.mousePosition.x < view.width)
                pointerLine = (int)(e.mousePosition.y / RowHeight);
            var pointerRow = pointerLine < 1 || pointerLine == pinnedCount + 1 || pointerLine >= lineCount ? -1 : pointerLine <= pinnedCount ? pointerLine - 1 : pointerLine - 2;
            var moveTo = -1;
            switch (e.type)
            {
                case EventType.MouseDown when pointerLine >= 0 && pointerLine < lineCount && (e.button == 0 || e.button == 1):
                {
                    // The rail takes the keys. A left press on a file selects it; a folder waits for the release, so a drag does not zoom
                    GUIUtility.keyboardControl = controlId;
                    e.Use();
                    if (pointerRow < 0 || e.button != 0) break;
                    var entry = entries[rows[pointerRow].Entry];
                    highlightSection = rows[pointerRow].Section;
                    highlightPath = entry.Path;
                    if (e.clickCount == 2)
                    {
                        output.Add(new MultiBrowserImguiAction { Kind = entry.IsFolder ? MultiBrowserImguiActionKind.Zoom : MultiBrowserImguiActionKind.Open, Path = entry.Path });
                        break;
                    }

                    if (!entry.IsFolder) output.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.SelectPlace, Path = entry.Path });
                    pressed = pointerRow;
                    pressPoint = e.mousePosition;
                    GUIUtility.hotControl = controlId;
                    break;
                }
                case EventType.MouseDrag when GUIUtility.hotControl == controlId && pressed >= 0 && pressed < rows.Count &&
                                              (e.mousePosition - pressPoint).magnitude > DragDistance:
                {
                    // Drag out: scene, hierarchy and object fields take the object, loaded only now; folders and other windows the path
                    var entry = entries[rows[pressed].Entry];
                    var asset = AssetDatabase.LoadMainAssetAtPath(entry.Path);
                    GUIUtility.hotControl = 0;
                    pressed = -1;
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.paths = new[] { entry.Path };
                    DragAndDrop.objectReferences = asset != null ? new[] { asset } : new Object[0];
                    DragAndDrop.StartDrag(entry.Name);
                    e.Use();
                    break;
                }
                case EventType.DragUpdated when pointerLine >= 0:
                    // The rail takes no drops; the rejected cursor says so
                    DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == controlId:
                {
                    // A click on a folder zooms in
                    GUIUtility.hotControl = 0;
                    if (pressed >= 0 && pressed == pointerRow && entries[rows[pressed].Entry].IsFolder)
                        output.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.Zoom, Path = entries[rows[pressed].Entry].Path });
                    pressed = -1;
                    e.Use();
                    break;
                }
                case EventType.ContextClick when pointerRow >= 0:
                {
                    // The row becomes the selection and gets the menu; its Rename opens the field in the tree
                    var entry = entries[rows[pointerRow].Entry];
                    highlightSection = rows[pointerRow].Section;
                    highlightPath = entry.Path;
                    output.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.SelectPlace, Path = entry.Path });
                    var target = new MultiBrowserImguiContextMenu.Target
                    {
                        Asset = entry.Path, IsFolder = entry.IsFolder, Pinned = data.Pinned.Contains(entry.Path),
                        Folder = entry.IsFolder ? entry.Path : entries[entry.Parent].Path, Assets = new List<string> { entry.Path }
                    };
                    var path = entry.Path;
                    MultiBrowserImguiContextMenu.Show(target, () => output.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.RevealRename, Path = path }), output);
                    e.Use();
                    break;
                }
                case EventType.KeyDown when HasFocus() && rows.Count > 0:
                {
                    // Up / Down move the selection (a folder is selected, not zoomed into), Enter opens the selected row
                    var plain = !e.alt && !e.control && !e.command && !e.shift;
                    if (plain && e.keyCode == KeyCode.DownArrow) moveTo = highlighted < 0 ? 0 : Mathf.Min(highlighted + 1, rows.Count - 1);
                    else if (plain && e.keyCode == KeyCode.UpArrow) moveTo = highlighted < 0 ? rows.Count - 1 : Mathf.Max(highlighted - 1, 0);
                    else if (plain && highlighted >= 0 && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                    {
                        var entry = entries[rows[highlighted].Entry];
                        output.Add(new MultiBrowserImguiAction { Kind = entry.IsFolder ? MultiBrowserImguiActionKind.Zoom : MultiBrowserImguiActionKind.Open, Path = entry.Path });
                    }
                    else break;

                    e.Use();
                    break;
                }
                case EventType.Repaint:
                {
                    // Only the lines inside the viewport
                    var first = Mathf.Max(0, (int)(scroll.y / RowHeight));
                    var end = Mathf.Min(lineCount, Mathf.CeilToInt((scroll.y + view.height) / RowHeight));
                    for (var line = first; line < end; line++)
                    {
                        var lineRect = new Rect(0, line * RowHeight, view.width, RowHeight);
                        var r = line == 0 || line == pinnedCount + 1 ? -1 : line <= pinnedCount ? line - 1 : line - 2;
                        if (r < 0)
                        {
                            content.text = line == 0 ? "PINNED" : "RECENT";
                            MultiBrowserImguiStyles.Caption.Draw(new Rect(10, lineRect.y, lineRect.width - 20, RowHeight), content, false, false, false, false);
                            continue;
                        }

                        if (r == highlighted) EditorGUI.DrawRect(lineRect, HasFocus() ? selectedColor : selectedUnfocusedColor);
                        else if (line == pointerLine) EditorGUI.DrawRect(lineRect, hoverColor);
                        var entry = entries[rows[r].Entry];
                        if (entry.IsFolder) GUI.DrawTexture(new Rect(12, lineRect.y + 3, 14, 14), MultiBrowserImguiStyles.FolderIcon, ScaleMode.ScaleToFit);
                        else MultiBrowserImguiStyles.DrawKindTag(new Rect(12, lineRect.y + 3.5f, 20, 13), entry.Kind, MultiBrowserImguiStyles.Tag);
                        content.text = entry.Name;
                        var x = 38f;
                        var nameWidth = Mathf.Min(nameStyle.CalcSize(content).x, lineRect.width - x - 8);
                        nameStyle.Draw(new Rect(x, lineRect.y + 2, nameWidth, RowHeight - 4), content, false, false, false, false);
                        content.text = rows[r].Folder;
                        x += nameWidth + 6;
                        if (x < lineRect.width - 8) subStyle.Draw(new Rect(x, lineRect.y + 3, lineRect.width - 8 - x, RowHeight - 5), content, false, false, false, false);
                    }

                    content.text = null;
                    break;
                }
            }

            // A key move: the new row is the selection and comes into view
            if (moveTo >= 0)
            {
                var entry = entries[rows[moveTo].Entry];
                highlightSection = rows[moveTo].Section;
                highlightPath = entry.Path;
                output.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.SelectPlace, Path = entry.Path });
                var top = (moveTo < pinnedCount ? moveTo + 1 : moveTo + 2) * RowHeight;
                if (top < scroll.y) scroll.y = top;
                else if (top + RowHeight > scroll.y + view.height) scroll.y = top + RowHeight - view.height;
            }

            GUI.EndScrollView();
        }
    }
}
