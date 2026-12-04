using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The row pieces the UI Toolkit views share: kind and badge colour classes, the tag, Type and Modified texts, the highlighted search
    /// label, drag out, the row menu and the text field check that keeps keys with a field
    /// </summary>
    internal static class MultiBrowserUitkRowParts
    {
        /// <summary>
        /// USS class per kind and per badge colour, the tags' and icons' tint
        /// </summary>
        internal static readonly string[] KindClasses = Array.ConvertAll(Enum.GetNames(typeof(MultiBrowserKind)), n => "pb-kind-" + n.ToLowerInvariant());

        internal static readonly string[] ColourClasses = Array.ConvertAll(Enum.GetNames(typeof(MultiBrowserBadgeColor)), n => "pb-colour-" + n.ToLowerInvariant());

        /// <summary>
        /// Whether the event comes from a text field, UI Toolkit or an IMGUI one being edited; those keep their keys
        /// </summary>
        internal static bool InTextField(EventBase e)
        {
            for (var element = e.target as VisualElement; element != null; element = element.parent)
            {
                if (element.ClassListContains(TextInputBaseField<string>.ussClassName)) return true;
                if (element is IMGUIContainer) return EditorGUIUtility.editingTextField;
            }

            return false;
        }

        /// <summary>
        /// Whether <paramref name="element"/> is an inline name field or inside one: an event's target, a focus change's other end
        /// </summary>
        internal static bool InNameField(VisualElement element)
        {
            for (; element != null; element = element.parent)
                if (element.ClassListContains("pb-name-field"))
                    return true;
            return false;
        }

        /// <summary>
        /// The tag before an entry's name: its kind's, or for Other its extension, upper case, at most 3 letters (what fits one line)
        /// </summary>
        internal static string TagText(in MultiBrowserAssetCatalogue.Entry entry)
        {
            if (entry.Kind != MultiBrowserKind.Other) return MultiBrowserAssetCatalogue.Kinds[(int)entry.Kind].Tag;
            var extension = Path.GetExtension(entry.Name).TrimStart('.').ToUpperInvariant();
            return extension.Length > 3 ? extension.Substring(0, 3) : extension;
        }

        /// <summary>
        /// The Type column's text: the kind's label, or for Other the extension
        /// </summary>
        internal static string TypeText(in MultiBrowserAssetCatalogue.Entry entry) =>
            entry.Kind == MultiBrowserKind.Other ? Path.GetExtension(entry.Name).TrimStart('.') : MultiBrowserAssetCatalogue.Kinds[(int)entry.Kind].Label;

        /// <summary>
        /// "27 Oct 14:02" this year, "03 Sep 2025" before
        /// </summary>
        internal static string ModifiedText(DateTime modified) =>
            modified.ToString(modified.Year == DateTime.Now.Year ? "dd MMM HH:mm" : "dd MMM yyyy", CultureInfo.InvariantCulture);

        /// <summary>
        /// A search row's label as rich text, its matched characters (<paramref name="count"/> runs from <paramref name="start"/>, inside
        /// the name, which starts at <paramref name="nameStart"/>) highlighted. Windows file names cannot hold '&lt;', so the label needs no
        /// escaping
        /// </summary>
        internal static string Highlighted(string label, int nameStart, List<MultiBrowserHighlight> highlights, int start, int count)
        {
            var text = new StringBuilder();
            var at = 0;
            for (var h = start; h < start + count; h++)
            {
                var run = highlights[h];
                var runStart = nameStart + run.Start;
                text.Append(label, at, runStart - at).Append("<color=#f0b44c><b>").Append(label, runStart, run.Length).Append("</b></color>");
                at = runStart + run.Length;
            }

            return text.Append(label, at, label.Length - at).ToString();
        }

        /// <summary>
        /// Drag out of a row of any view: the assets of <paramref name="entries"/> and their paths, for the scene, the
        /// hierarchy and object fields, loaded only now
        /// </summary>
        internal static StartDragArgs DragOut(MultiBrowserAssetCatalogue catalogue, List<int> entries)
        {
            var paths = new List<string>();
            var assets = new List<EntityId>();
            foreach (var entry in entries)
            {
                var path = catalogue.Entries[entry].Path;
                paths.Add(path);
                var asset = AssetDatabase.LoadMainAssetAtPath(path);
                if (asset != null) assets.Add(asset.GetEntityId());
            }

            var start = new StartDragArgs(paths.Count == 1 ? Path.GetFileName(paths[0]) : $"{paths.Count} assets", DragVisualMode.Copy);
            start.SetPaths(paths.ToArray());
            start.SetEntityIds(assets);
            return start;
        }

        /// <summary>
        /// The row menu of any view on <paramref name="selection"/> (entries, the active one first), each item
        /// raising <paramref name="onAction"/>. Unity's native menu: "/" makes submenus, a " _F2" / " %d" suffix shows as shortcut
        /// </summary>
        internal static void AppendRowMenu(DropdownMenu menu, MultiBrowserAssetCatalogue catalogue, List<int> selection, List<string> pinned,
            string zoomRoot, Action<MultiBrowserUitkAction, string> onAction)
        {
            var entries = catalogue.Entries;
            var active = entries[selection[0]];
            var allPinned = true;
            var editable = false;
            foreach (var entry in selection)
            {
                allPinned &= pinned.Contains(entries[entry].Path);
                editable |= MultiBrowserController.CanChange(entries[entry].Path);
            }

            DropdownMenuAction.Status EnabledIf(bool on) => on ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled;
            menu.AppendAction("Zoom in &.", _ => onAction(MultiBrowserUitkAction.ZoomIn, null), EnabledIf(active.IsFolder));
            menu.AppendAction("Zoom out &,", _ => onAction(MultiBrowserUitkAction.ZoomOut, null), EnabledIf(zoomRoot != "Assets"));
            menu.AppendSeparator();
            menu.AppendAction("Rename _F2", _ => onAction(MultiBrowserUitkAction.Rename, null), EnabledIf(selection.Count == 1 && editable));
            menu.AppendAction("Duplicate %d", _ => onAction(MultiBrowserUitkAction.Duplicate, null), EnabledIf(editable));
            menu.AppendAction("Delete _DEL", _ => onAction(MultiBrowserUitkAction.Delete, null), EnabledIf(editable));
            menu.AppendSeparator();
            var createItems = new List<MultiBrowserCreateItem>();
            MultiBrowserController.AddCreateItems(createItems);
            foreach (var item in createItems)
                if (item.MenuPath == null) menu.AppendSeparator(item.Label);
                else menu.AppendAction(item.Label, _ => onAction(MultiBrowserUitkAction.Create, item.MenuPath), EnabledIf(item.Enabled));
            menu.AppendSeparator();
            menu.AppendAction("Move to… %&m", _ => onAction(MultiBrowserUitkAction.MoveTo, null), EnabledIf(editable));
            menu.AppendAction("Find references", _ => onAction(MultiBrowserUitkAction.FindReferences, null), EnabledIf(!active.IsFolder));
            menu.AppendAction(allPinned ? "Unpin %p" : "Pin %p", _ => onAction(MultiBrowserUitkAction.Pin, null));
            menu.AppendSeparator();
            menu.AppendAction("Copy path", _ => onAction(MultiBrowserUitkAction.CopyPath, null));
            menu.AppendAction("Show in Explorer", _ => onAction(MultiBrowserUitkAction.ShowInExplorer, null));
            menu.AppendAction("Open in new tab", _ => onAction(MultiBrowserUitkAction.OpenInNewTab, null));
        }
    }

    /// <summary>
    /// A view's answer to a drag of <paramref name="data"/> over entry <paramref name="onto"/>, Ctrl held or not, and with
    /// <paramref name="perform"/> dropped there: the cursor, <paramref name="folder"/> the folder entry the drop goes into (-1 = none) and
    /// <paramref name="label"/> the text under the cursor naming the action and the folder (null = none)
    /// </summary>
    public delegate DragVisualMode MultiBrowserUitkDropHandler(DragAndDropData data, int onto, bool ctrl, bool perform, out int folder, out string label);

    /// <summary>
    /// A view's drag in, drop-on: the row or tile under the pointer wherever it is on it (the views' own between-rows position means
    /// nothing), Ctrl at the last drag event, and the feedback: the row or tile of the folder a drop goes into highlighted (the view
    /// itself when that folder has none: the shown folder), the label under the cursor, and in a tree a collapsed folder hovered for
    /// <see cref="HoverExpandMs"/> opened, as Unity's Project window does. Rows and tiles are told apart by their entry
    /// </summary>
    internal sealed class MultiBrowserUitkViewDrop
    {
        private const long HoverExpandMs = 700;

        /// <summary>
        /// The label's top left from the pointer: below the cursor, left-aligned with its tip
        /// </summary>
        private static readonly Vector2 LabelOffset = new Vector2(0, 26);

        /// <summary>
        /// Ctrl (the action key: Cmd on macOS) held at the last drag update or drop over the view: the drop copies.
        /// <see cref="HandleDragAndDropArgs"/> carries no modifiers
        /// </summary>
        public bool Ctrl;

        private readonly VisualElement view;

        /// <summary>
        /// The entry under a drag's pointer (world space, -1 for empty space), and the element lit for a folder entry a drop goes into:
        /// its row or tile, the view itself for a folder with none (the shown folder), null while it is scrolled off
        /// </summary>
        private readonly Func<Vector2, int> entryAt;

        private readonly Func<int, VisualElement> elementOf;

        private readonly IVisualElementScheduledItem expand;
        private VisualElement highlighted;

        /// <summary>
        /// UI Toolkit has no drag title to change during a drag: the label is the view's own element, last in its hierarchy so it draws over
        /// the rows, never picked (the drag's events reach the rows under it)
        /// </summary>
        private readonly Label label = new Label { pickingMode = PickingMode.Ignore };

        /// <summary>
        /// The entry of the row the pointer is over, -1 for none: in a tree it opens when the pointer stays
        /// </summary>
        private int hovered = -1;

        /// <summary>
        /// A view of fixed-height rows: <paramref name="entryAt"/> a row index's entry, <paramref name="rowOf"/> an entry's row index (-1 =
        /// no row): a tree's ids, a list's items
        /// </summary>
        public MultiBrowserUitkViewDrop(BaseVerticalCollectionView view, Func<int, int> entryAt, Func<int, int> rowOf)
            : this(view, position =>
            {
                var y = view.Q<ScrollView>().contentContainer.WorldToLocal(position).y;
                var index = y < 0 ? -1 : (int)(y / view.fixedItemHeight);
                return index >= 0 && index < view.viewController.GetItemsCount() ? entryAt(index) : -1;
            }, entry =>
            {
                var index = rowOf(entry);
                return index < 0 ? view : view.GetRootElementForIndex(index);
            })
        {
        }

        public MultiBrowserUitkViewDrop(VisualElement view, Func<Vector2, int> entryAt, Func<int, VisualElement> elementOf)
        {
            this.view = view;
            this.entryAt = entryAt;
            this.elementOf = elementOf;
            expand = view.schedule.Execute(() =>
            {
                if (view is BaseTreeView tree && hovered >= 0 && tree.viewController.GetIndexForId(hovered) >= 0 && tree.viewController.HasChildren(hovered) &&
                    !tree.IsExpanded(hovered))
                    tree.ExpandItem(hovered);
            });
            expand.Pause();
            label.AddToClassList("pb-drop-label");
            label.style.display = DisplayStyle.None;
            view.hierarchy.Add(label);
            view.RegisterCallback<DragLeaveEvent>(_ => Show(-1, -1, null, default));
            view.RegisterCallback<DragExitedEvent>(_ => Show(-1, -1, null, default));

            // Trickle down: read before the view's own drag handling below it asks for the answer
            view.RegisterCallback<DragUpdatedEvent>(e => Ctrl = e.actionKey, TrickleDown.TrickleDown);
            view.RegisterCallback<DragPerformEvent>(e => Ctrl = e.actionKey, TrickleDown.TrickleDown);
        }

        /// <summary>
        /// The entry of the row or tile under <paramref name="position"/> (world space, the drag's pointer), -1 for empty space
        /// </summary>
        public int RowAt(Vector2 position) => entryAt(position);

        /// <summary>
        /// A drag over the row of entry <paramref name="over"/> (-1 = none) whose drop goes into the folder <paramref name="folder"/>
        /// (-1 = rejected), <paramref name="text"/> under the pointer at <paramref name="position"/> (world space; null = no label); -1, -1
        /// and null when the drag left or dropped
        /// </summary>
        public void Show(int over, int folder, string text, Vector2 position)
        {
            highlighted?.RemoveFromClassList("pb-drop-target");
            highlighted = folder >= 0 ? elementOf(folder) : null;
            highlighted?.AddToClassList("pb-drop-target");

            // The label below the cursor, kept inside the view: above the pointer where it would run off the bottom. Its size is the last
            // layout's (none before its first: placed as is)
            label.style.display = text != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (text != null)
            {
                label.text = text;
                var at = view.WorldToLocal(position) + LabelOffset;
                var size = label.layout.size;
                if (size.x > 0) at.x = Mathf.Max(0, Mathf.Min(at.x, view.layout.width - size.x));
                if (size.y > 0 && at.y + size.y > view.layout.height) at.y = Mathf.Max(0, at.y - LabelOffset.y - size.y - 4);
                label.style.left = at.x;
                label.style.top = at.y;
            }

            if (over == hovered) return;
            hovered = over;
            if (over >= 0) expand.ExecuteLater(HoverExpandMs);
            else expand.Pause();
        }
    }
}
