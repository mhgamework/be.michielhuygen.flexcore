using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The right-click menu of the tree and the Places rail: Rename, Duplicate, Delete, New folder, Create, Move to…, Find references,
    /// Pin, Copy path, Show in Explorer, Open in new tab. Rename runs the caller's rename; each other item adds its action to the
    /// window's list when picked
    /// </summary>
    internal static class MultiBrowserImguiContextMenu
    {
        /// <summary>
        /// What the menu acts on
        /// </summary>
        public struct Target
        {
            /// <summary>
            /// The right-clicked asset or folder; null on empty space, which leaves only New folder and Create
            /// </summary>
            public string Asset;

            public bool IsFolder;

            /// <summary>
            /// Every one of Assets is pinned: the Pin item reads Unpin
            /// </summary>
            public bool Pinned;

            /// <summary>
            /// Where New folder and Create put their asset: the clicked folder, the clicked file's folder, or the zoom root
            /// </summary>
            public string Folder;

            /// <summary>
            /// What Duplicate, Delete, Move to… and Pin act on: the selection when the clicked row is part of it, else the clicked row
            /// </summary>
            public List<string> Assets;
        }

        /// <summary>
        /// Shows the menu at the mouse; call in the ContextClick event. <paramref name="rename"/> opens the rename field on the clicked
        /// row's asset
        /// </summary>
        public static void Show(in Target target, GenericMenu.MenuFunction rename, List<MultiBrowserImguiAction> actions)
        {
            var menu = new GenericMenu();
            GenericMenu.MenuFunction2 run = action => actions.Add((MultiBrowserImguiAction)action);
            void Add(string label, bool enabled, MultiBrowserImguiAction action)
            {
                if (enabled) menu.AddItem(new GUIContent(label), false, run, action);
                else menu.AddDisabledItem(new GUIContent(label));
            }

            // The row's own items, greyed on empty space, and the file operations greyed for Assets itself (a pinned Assets in the rail).
            // Labels end in the window's key in Unity's menu hotkey syntax (as the Hierarchy's menu labels do), which the menu shows on the
            // right
            var onRow = target.Asset != null;
            var editable = onRow && target.Assets.Exists(MultiBrowserController.CanChange);
            if (onRow && MultiBrowserController.CanChange(target.Asset)) menu.AddItem(new GUIContent("Rename _F2"), false, rename);
            else menu.AddDisabledItem(new GUIContent("Rename _F2"));
            Add("Duplicate %d", editable, new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.Duplicate, Paths = target.Assets });
            Add("Delete _DEL", editable, new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.Delete, Paths = target.Assets });
            menu.AddSeparator("");

            // New folder and Create into the target folder
            var createItems = new List<MultiBrowserCreateItem>();
            MultiBrowserController.AddCreateItems(createItems);
            foreach (var item in createItems)
                if (item.MenuPath == null) menu.AddSeparator(item.Label);
                else Add(item.Label, item.Enabled, new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.Create, Path = target.Folder, MenuPath = item.MenuPath });
            menu.AddSeparator("");

            Add("Move to… %&m", editable, new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.MoveTo, Paths = target.Assets });
            Add("Find references", onRow && !target.IsFolder, new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.FindReferences, Path = target.Asset });
            Add((target.Pinned ? "Unpin" : "Pin") + " %p", onRow, new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.TogglePins, Paths = target.Assets });
            menu.AddSeparator("");
            Add("Copy path", onRow, new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.CopyPath, Path = target.Asset });
            Add("Show in Explorer", onRow, new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.ShowInExplorer, Path = target.Asset });
            if (target.IsFolder) Add("Open in new tab", true, new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.OpenInNewTab, Path = target.Asset });
            menu.ShowAsContext();
        }
    }
}
