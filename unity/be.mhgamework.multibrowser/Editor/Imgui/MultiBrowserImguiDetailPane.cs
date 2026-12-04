using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEditorInternal;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The detail pane of a <see cref="MultiBrowserImguiWindow"/>: one asset's header, preview, editable inspector (while the inline
    /// inspector is on) and reference sections, or one folder's summary. Draws the details it is given and adds actions; the inspector's
    /// editors, the chips and lines built from the details, the foldouts and the scroll are its own state
    /// </summary>
    internal sealed class MultiBrowserImguiDetailPane : IDisposable
    {
        public struct Data
        {
            public MultiBrowserAssetCatalogue Catalogue;

            /// <summary>
            /// The catalogue's rebuild count: a new one reloads the asset (a rebuilt catalogue can keep the path)
            /// </summary>
            public int CatalogueVersion;

            /// <summary>
            /// The asset or folder shown: its badges, LFS state, users (the configuration's first, then the assets, with where the answer
            /// comes from) and uses, a folder's counts
            /// </summary>
            public MultiBrowserAssetDetails Details;

            /// <summary>
            /// Counts the window's Describe calls: a new one rebuilds the chips, the folder's kinds and Used by's source line
            /// </summary>
            public int Described;

            /// <summary>
            /// Rows selected in the tree: more than one shows "n selected" next to the name
            /// </summary>
            public int SelectedCount;

            /// <summary>
            /// Find references: opens the Used by section and scrolls down to it, in the draw it is set for
            /// </summary>
            public bool RevealUsedBy;

            /// <summary>
            /// The window's Inline inspector setting: off, the pane builds no editors at all and shows a line with Open in Inspector in the
            /// inspector's place; the preview is Unity's asset preview
            /// </summary>
            public bool InlineInspector;
        }

        private const float PreviewHeight = 170;

        /// <summary>
        /// Where a reference row's name starts, after its indent and type tag
        /// </summary>
        private const float RowNameX = 46;

        private const float RowHeight = 20;

        /// <summary>
        /// A tracker locks on given objects only through this internal method, which the Properties window uses; unlocked it follows
        /// Selection. The tracker builds the editors as the Inspector does: an importer editor wired to its asset, with Apply / Revert
        /// </summary>
        private static readonly MethodInfo lockObjects = typeof(ActiveEditorTracker).GetMethod("SetObjectsLockedByThisTracker", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>
        /// The Inspector marks its first editor: a material draws its properties without a foldout only then
        /// </summary>
        private static readonly PropertyInfo firstInspected = typeof(UnityEditor.Editor).GetProperty("firstInspectedEditor", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>
        /// What <c>EditorGUIUtility.currentViewWidth</c> returns when above 0, else the window's width; editors size by it (Transform's
        /// fields, an importer's Apply / Revert). The UI Toolkit Inspector sets it to its own width through the internal setter, which
        /// writes only this field; the field also gives back an outer override exactly
        /// </summary>
        private static readonly FieldInfo overriddenViewWidth = typeof(EditorGUIUtility).GetField("s_OverriddenViewWidth", BindingFlags.Static | BindingFlags.NonPublic);

        private ActiveEditorTracker tracker;

        /// <summary>
        /// The main asset the tracker is locked on, null for a folder
        /// </summary>
        private Object inspected;

        /// <summary>
        /// The tracker's editors and the one that draws the preview, taken in Layout so every event of a frame draws the same ones
        /// </summary>
        private UnityEditor.Editor[] editors = Array.Empty<UnityEditor.Editor>();

        /// <summary>
        /// Of <see cref="editors"/>, the ones the inspector section draws, in order
        /// </summary>
        private readonly List<UnityEditor.Editor> drawn = new List<UnityEditor.Editor>();

        private UnityEditor.Editor previewEditor;

        private string shownPath;
        private int shownVersion = -1;
        private int shownDescribed = -1;

        /// <summary>
        /// The inline inspector setting the shown asset was built with, taken in Layout
        /// </summary>
        private bool shownInlineInspector;

        /// <summary>
        /// The chip row: the badges, the summary ("Prefab · 48 KB · 27 Oct 14:02", for a folder "13 items · 1 folder · 38 MB"), then a
        /// file's LFS chip or a folder's asset loader and LFS counts
        /// </summary>
        private readonly List<MultiBrowserBadge> chips = new List<MultiBrowserBadge>();

        /// <summary>
        /// Used by's source: "From the usages cache", "From Unity Search, may be incomplete, cache building 40%", "Searching Unity Search…"
        /// </summary>
        private string usedByNote;

        /// <summary>
        /// Folder: the kinds that have files, most first
        /// </summary>
        private readonly List<int> kindsShown = new List<int>();

        private bool inspectorOpen = true;
        private bool usedByOpen = true;
        private bool usesOpen = true;
        private Vector2 scroll;

        /// <summary>
        /// Find references: the next repaint scrolls to the Used by header
        /// </summary>
        private bool scrollToUsedBy;

        private readonly GUIContent content = new GUIContent();
        private readonly Color32 chipColor = new Color32(0x35, 0x35, 0x35, 255);
        private readonly Color32 chipTextColor = new Color32(0xbd, 0xbd, 0xbd, 255);
        private readonly Color32 previewColor = new Color32(0x1f, 0x1f, 0x1f, 255);
        private readonly Color32 lineColor = new Color32(0x1f, 0x1f, 0x1f, 255);
        private GUIStyle nameStyle;
        private GUIStyle headerTagStyle;
        private GUIStyle pathStyle;
        private GUIStyle chipStyle;
        private GUIStyle sectionStyle;
        private GUIStyle dimStyle;
        private GUIStyle dimWrapStyle;
        private GUIStyle countStyle;
        private GUIStyle noteStyle;
        private GUIStyle unusedStyle;

        /// <summary>
        /// Call in every event from the window's OnGUI. True while it needs more repaints: an asset preview loads or an editor animates
        /// </summary>
        public bool Draw(Rect rect, in Data data, List<MultiBrowserImguiAction> actions)
        {
            var e = Event.current;
            var details = data.Details;
            var entry = details.Asset;
            var repaint = false;

            // Rebuilt in Layout, so every event of the frame draws the same: the tracker when the asset changes (a rebuilt catalogue can
            // keep the path and still reload the asset) or the inline inspector turns on or off, the chips and lines with every Describe
            if (e.type == EventType.Layout && (entry.Path != shownPath || data.CatalogueVersion != shownVersion || data.InlineInspector != shownInlineInspector))
            {
                var asset = entry.IsFolder ? null : AssetDatabase.LoadMainAssetAtPath(entry.Path);
                if (asset != inspected || data.InlineInspector != shownInlineInspector)
                {
                    // Unapplied importer settings are applied or reverted before the editors go, as the Inspector asks on a selection change.
                    // An importer editor sets hasUnsavedChanges only while it draws: a folded inspector keeps it false, so ask HasModified
                    if (tracker != null)
                        foreach (var editor in tracker.activeEditors)
                        {
                            if (editor == null || !(editor is AssetImporterEditor importerEditor ? importerEditor.HasModified() : editor.hasUnsavedChanges)) continue;
                            var message = string.IsNullOrEmpty(editor.saveChangesMessage) ? $"Unapplied import settings for '{shownPath}'" : editor.saveChangesMessage;
                            if (EditorUtility.DisplayDialog("Unapplied changes", message, "Apply", "Revert")) editor.SaveChanges();
                            else editor.DiscardChanges();
                        }

                    // The inline inspector off builds no tracker and no editor; the preview is then Unity's asset preview
                    Dispose();
                    inspected = asset;
                    shownInlineInspector = data.InlineInspector;
                    scroll = default;
                    var inspect = asset != null && data.InlineInspector;
                    if (inspect && lockObjects == null) Debug.LogError("Project Browser: ActiveEditorTracker.SetObjectsLockedByThisTracker not found, no inspector");
                    if (inspect && firstInspected == null) Debug.LogError("Project Browser: Editor.firstInspectedEditor not found, a material's properties draw under a foldout");
                    if (inspect && overriddenViewWidth == null) Debug.LogError("Project Browser: EditorGUIUtility.s_OverriddenViewWidth not found, the inspector sizes to the window");
                    if (inspect && lockObjects != null)
                    {
                        // Locked first, as the Inspector's lock does, then on the asset alone
                        tracker = new ActiveEditorTracker();
                        tracker.isLocked = true;
                        lockObjects.Invoke(tracker, new object[] { new List<Object> { asset } });
                        tracker.ForceRebuild();
                    }
                }

                // A folder's summary scrolls too, from the top for another folder
                if (entry.IsFolder && entry.Path != shownPath) scroll = default;
                shownPath = entry.Path;
                shownVersion = data.CatalogueVersion;
            }

            if (e.type == EventType.Layout && data.Described != shownDescribed)
            {
                shownDescribed = data.Described;
                chips.Clear();
                chips.AddRange(details.Badges);
                if (!entry.IsFolder)
                {
                    chips.Add(new MultiBrowserBadge
                    {
                        Label = $"{MultiBrowserAssetCatalogue.Kinds[(int)entry.Kind].Label} · {MultiBrowserAssetCatalogue.SizeLabel(entry.Size)}" +
                                (entry.Modified == default ? "" : $" · {entry.Modified:dd MMM HH:mm}")
                    });

                    // No LFS chip while git runs, or without git or a repository
                    if (details.Lfs == MultiBrowserLfsState.Yes || details.Lfs == MultiBrowserLfsState.No)
                        chips.Add(new MultiBrowserBadge
                        {
                            Label = details.Lfs == MultiBrowserLfsState.Yes ? "LFS: yes" : "LFS: no", Detail = details.LfsRule == null ? null : "rule " + details.LfsRule,
                            Tooltip = "git check-attr filter", Color = MultiBrowserBadgeColor.Blue
                        });

                    // Where Used by comes from, with the cache's progress while Unity Search answers
                    var usages = details.Usages;
                    var cacheNote = usages.CacheState == MultiBrowserAssetUsagesCache.State.Building ? $", cache building {usages.Progress * 100:0}%" :
                        usages.CacheState == MultiBrowserAssetUsagesCache.State.Stale ? ", cache out of date" : "";
                    usedByNote = usages.Source == MultiBrowserUsagesSource.Cache ? "From the usages cache" :
                        usages.Status == MultiBrowserUsagesStatus.Pending && usages.SearchIndexing ? "Searching… Unity Search is indexing" + cacheNote :
                        usages.Status == MultiBrowserUsagesStatus.Pending ? "Searching Unity Search…" + cacheNote :
                        "From Unity Search, may be incomplete" + cacheNote;
                }
                else
                {
                    // The kinds that have files, most first
                    var kindCounts = details.KindCounts;
                    kindsShown.Clear();
                    for (var k = 0; k < kindCounts.Length; k++)
                        if (kindCounts[k] > 0)
                            kindsShown.Add(k);
                    kindsShown.Sort((a, b) => kindCounts[b] - kindCounts[a]);
                    var items = details.Files + details.Folders;
                    chips.Add(new MultiBrowserBadge
                    {
                        Label = $"{items} {(items == 1 ? "item" : "items")} · {details.Folders} {(details.Folders == 1 ? "folder" : "folders")} · " +
                                MultiBrowserAssetCatalogue.SizeLabel(details.FolderSize)
                    });
                    if (details.InConfigFiles > 0)
                        chips.Add(new MultiBrowserBadge
                        {
                            Label = "Asset loader", Detail = $"{details.InConfigFiles} {(details.InConfigFiles == 1 ? "file" : "files")}",
                            Tooltip = "Files the configuration uses through the asset loader", Color = MultiBrowserBadgeColor.Teal
                        });

                    // The LFS count once git answered for every file below; none without git or a repository
                    var lfs = details.LfsCount;
                    if (details.Files > 0 && lfs.Pending == 0 && lfs.Unknown == 0)
                        chips.Add(new MultiBrowserBadge
                        {
                            Label = "LFS", Detail = $"{lfs.Lfs} of {details.Files} {(details.Files == 1 ? "file" : "files")}", Tooltip = "git check-attr filter",
                            Color = MultiBrowserBadgeColor.Blue
                        });
                }
            }

            if (data.RevealUsedBy)
            {
                usedByOpen = true;
                scrollToUsedBy = true;
            }

            // The editors as the tracker has them now: an Apply reimports and replaces the asset's editor
            if (e.type == EventType.Layout && tracker != null)
            {
                tracker.RebuildIfNecessary();
                editors = tracker.activeEditors;

                // The ones the Inspector draws: not hidden objects, no plain importer (a material's editors[0]), the imported asset only
                // when its importer shows it. The first of them gets the Inspector's first-editor mark
                drawn.Clear();
                for (var i = 0; i < editors.Length; i++)
                {
                    var editor = editors[i];
                    if (editor == null || editor.target == null) continue;
                    if ((editor.target.hideFlags & HideFlags.HideInInspector) != 0 || editor.target.GetType() == typeof(AssetImporter)) continue;
                    if (i > 0 && editors[0] is AssetImporterEditor importer && !importer.showImportedObject) continue;
                    drawn.Add(editor);
                }

                if (drawn.Count > 0) firstInspected?.SetValue(drawn[0], true);

                // The preview: an importer's own (it shows the imported asset), else the first editor that has one
                previewEditor = null;
                foreach (var editor in editors)
                {
                    if (editor != null && editor.HasPreviewGUI())
                    {
                        previewEditor = editor;
                        break;
                    }

                    if (editors[0] is AssetImporterEditor) break;
                }
            }

            if (nameStyle == null)
            {
                nameStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 15, normal = { textColor = new Color32(0xf0, 0xf0, 0xf0, 255) } };
                headerTagStyle = new GUIStyle(MultiBrowserImguiStyles.Tag) { fontSize = 10 };
                pathStyle = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = MultiBrowserImguiStyles.DimColor } };
                chipStyle = new GUIStyle(EditorStyles.miniLabel)
                    { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(8, 8, 2, 2), fixedHeight = 20, normal = { textColor = chipTextColor } };
                sectionStyle = new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };
                dimStyle = new GUIStyle(EditorStyles.label) { normal = { textColor = MultiBrowserImguiStyles.DimColor } };
                dimWrapStyle = new GUIStyle(dimStyle) { wordWrap = true };
                countStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight, normal = { textColor = new Color32(0xbd, 0xbd, 0xbd, 255) } };
                noteStyle = new GUIStyle(EditorStyles.miniLabel) { padding = new RectOffset(16, 0, 0, 0), normal = { textColor = MultiBrowserImguiStyles.SubColor } };
                unusedStyle = new GUIStyle(EditorStyles.label) { normal = { textColor = new Color32(0xe0, 0x7a, 0x76, 255) } };
            }

            GUILayout.BeginArea(new Rect(rect.x + 12, rect.y, rect.width - 24, rect.height));
            GUILayout.Space(10);

            // Header: the kind's tag or the folder icon, the name, "n selected" or the folder's Zoom in
            GUILayout.BeginHorizontal();
            var tagRect = GUILayoutUtility.GetRect(34, 34, 24, 24);
            if (e.type == EventType.Repaint)
            {
                if (entry.IsFolder) GUI.DrawTexture(tagRect, MultiBrowserImguiStyles.FolderIcon, ScaleMode.ScaleToFit);
                else MultiBrowserImguiStyles.DrawKindTag(tagRect, entry.Kind, headerTagStyle);
            }

            GUILayout.Space(6);
            GUILayout.Label(entry.Name, nameStyle, GUILayout.MinWidth(0));
            if (data.SelectedCount > 1) GUILayout.Label($"{data.SelectedCount} selected", dimStyle, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            if (entry.IsFolder && GUILayout.Button("Zoom in  Alt+.", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.Zoom, Path = entry.Path });
            GUILayout.EndHorizontal();

            // The path, selectable, and its copy button
            GUILayout.BeginHorizontal();
            EditorGUILayout.SelectableLabel(entry.Path, pathStyle, GUILayout.Height(16), GUILayout.MinWidth(0));
            if (GUILayout.Button("Copy", EditorStyles.miniButton, GUILayout.ExpandWidth(false))) actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.CopyPath, Path = entry.Path });
            GUILayout.EndHorizontal();

            // Chips, a new line where the next one does not fit. A coloured chip is a light shade of its colour on a dark one, a plain one
            // grey
            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            var lineWidth = 0f;
            foreach (var chip in chips)
            {
                content.text = chip.Detail == null ? chip.Label : chip.Label + " · " + chip.Detail;
                content.tooltip = chip.Tooltip;
                var chipWidth = chipStyle.CalcSize(content).x;
                if (lineWidth > 0 && lineWidth + chipWidth > rect.width - 24)
                {
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                    GUILayout.Space(4);
                    GUILayout.BeginHorizontal();
                    lineWidth = 0;
                }

                lineWidth += chipWidth + 6;
                var chipRect = GUILayoutUtility.GetRect(content, chipStyle, GUILayout.ExpandWidth(false));
                if (e.type == EventType.Repaint)
                {
                    var tint = MultiBrowserImguiStyles.BadgeColors[(int)chip.Color];
                    var plain = tint.a == 0;
                    EditorGUI.DrawRect(chipRect, plain ? (Color)chipColor : Color.Lerp(previewColor, tint, 0.15f));
                    chipStyle.normal.textColor = plain ? (Color)chipTextColor : Color.Lerp(tint, Color.white, 0.3f);
                    GUI.Label(chipRect, content, chipStyle);
                }

                GUILayout.Space(6);
            }

            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            content.text = null;
            content.tooltip = null;
            GUILayout.Space(10);
            var lineRect = GUILayoutUtility.GetRect(0, 1, GUILayout.ExpandWidth(true));
            if (e.type == EventType.Repaint) EditorGUI.DrawRect(lineRect, lineColor);
            GUILayout.Space(10);

            if (entry.IsFolder)
            {
                // Contents by type: tag, type, a bar relative to the biggest count, count
                scroll = GUILayout.BeginScrollView(scroll, GUIStyle.none, GUI.skin.verticalScrollbar);
                GUILayout.Label("CONTENTS BY TYPE", MultiBrowserImguiStyles.Caption);
                var kindCounts = details.KindCounts;
                var most = kindsShown.Count > 0 ? kindCounts[kindsShown[0]] : 1;
                foreach (var kind in kindsShown)
                {
                    var row = GUILayoutUtility.GetRect(0, 20, GUILayout.ExpandWidth(true));
                    if (e.type != EventType.Repaint) continue;
                    MultiBrowserImguiStyles.DrawKindTag(new Rect(row.x, row.y + 3, 26, 14), (MultiBrowserKind)kind, MultiBrowserImguiStyles.Tag);
                    content.text = MultiBrowserAssetCatalogue.Kinds[kind].Label;
                    EditorStyles.label.Draw(new Rect(row.x + 34, row.y, 96, row.height), content, false, false, false, false);
                    var bar = new Rect(row.x + 134, row.y + 7, row.width - 134 - 48, 6);
                    EditorGUI.DrawRect(bar, chipColor);
                    EditorGUI.DrawRect(new Rect(bar.x, bar.y, bar.width * kindCounts[kind] / most, bar.height), new Color32(0x7a, 0x7a, 0x7a, 255));
                    content.text = kindCounts[kind].ToString();
                    countStyle.Draw(new Rect(row.xMax - 44, row.y, 44, row.height), content, false, false, false, false);
                }

                content.text = null;

                GUILayout.EndScrollView();
                GUILayout.EndArea();
                return false;
            }

            // Preview: the editor's interactive one (orbit, play) with its settings row, else the asset preview Unity renders async
            if (previewEditor != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                previewEditor.OnPreviewSettings();
                GUILayout.EndHorizontal();
                var previewRect = GUILayoutUtility.GetRect(0, PreviewHeight, GUILayout.ExpandWidth(true));
                if (e.type != EventType.Layout) previewEditor.DrawPreview(previewRect);
            }
            else if (inspected != null)
            {
                var previewRect = GUILayoutUtility.GetRect(0, PreviewHeight, GUILayout.ExpandWidth(true));
                if (e.type == EventType.Repaint)
                {
                    EditorGUI.DrawRect(previewRect, previewColor);
                    var texture = AssetPreview.GetAssetPreview(inspected);
                    repaint = AssetPreview.IsLoadingAssetPreview(inspected.GetEntityId());
                    if (texture == null && !repaint) texture = AssetPreview.GetMiniThumbnail(inspected);
                    if (texture != null) GUI.DrawTexture(new Rect(previewRect.x + 8, previewRect.y + 8, previewRect.width - 16, previewRect.height - 16), texture, ScaleMode.ScaleToFit);
                }
            }

            // No horizontal scrollbar: the inspector is sized to the pane below, wider content clips
            GUILayout.Space(8);
            scroll = GUILayout.BeginScrollView(scroll, GUIStyle.none, GUI.skin.verticalScrollbar);

            // Inspector: the tracker's editors as the Inspector draws them, sized for the pane's content width (the scroll view's, its
            // vertical scrollbar off): the view width, label width and wide mode otherwise follow the window. The inline inspector off:
            // one line in its place
            GUILayout.BeginHorizontal();
            if (shownInlineInspector) inspectorOpen = EditorGUILayout.Foldout(inspectorOpen, "Inspector", true, sectionStyle);
            else GUILayout.Label("Inline inspector off", dimStyle);
            GUILayout.FlexibleSpace();
            if (EditorGUILayout.LinkButton("Open in Inspector")) actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.OpenInInspector, Path = entry.Path });
            GUILayout.EndHorizontal();
            if (inspectorOpen && shownInlineInspector)
            {
                var viewWidth = rect.width - 24 - GUI.skin.verticalScrollbar.fixedWidth - GUI.skin.verticalScrollbar.margin.left;
                var labelWidth = EditorGUIUtility.labelWidth;
                var wideMode = EditorGUIUtility.wideMode;
                var hierarchyMode = EditorGUIUtility.hierarchyMode;
                var outerViewWidth = overriddenViewWidth?.GetValue(null);
                EditorGUIUtility.labelWidth = Mathf.Max(viewWidth * 0.45f - 40, 120);
                EditorGUIUtility.wideMode = viewWidth > 330;
                EditorGUIUtility.hierarchyMode = true;
                overriddenViewWidth?.SetValue(null, viewWidth);
                try
                {
                    foreach (var editor in drawn)
                    {
                        if (editor == null || editor.target == null) continue;
                        if (editor.RequiresConstantRepaint()) repaint = true;

                        // An edit makes the asset recent: in the inspector, a header (a prefab's name, active flag, tag, layer) or a title
                        // bar (a component's enable checkbox); folding a title bar does not count
                        EditorGUI.BeginChangeCheck();

                        // Components fold under a title bar; the asset, its importer and a prefab's GameObject draw their header. In the
                        // scroll view a bare DrawHeader expands to the remaining height and draws nothing: a vertical that does not expand
                        // holds it
                        var open = true;
                        if (editor.target is Component)
                        {
                            var expanded = InternalEditorUtility.GetIsInspectorExpanded(editor.target);
                            open = EditorGUILayout.InspectorTitlebar(expanded, editor);
                            if (open != expanded)
                            {
                                InternalEditorUtility.SetIsInspectorExpanded(editor.target, open);
                                GUI.changed = false;
                            }
                        }
                        else
                        {
                            GUILayout.BeginVertical(GUILayout.ExpandHeight(false));
                            editor.DrawHeader();
                            GUILayout.EndVertical();
                        }

                        if (open)
                        {
                            var margins = editor.UseDefaultMargins();
                            if (margins) EditorGUILayout.BeginVertical(EditorStyles.inspectorDefaultMargins);
                            editor.OnInspectorGUI();
                            if (margins) EditorGUILayout.EndVertical();
                        }

                        if (EditorGUI.EndChangeCheck()) actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.MarkRecent, Path = entry.Path });
                    }
                }
                finally
                {
                    // Also when an editor exits the GUI (ExitGUIException from a picker or a dialog)
                    EditorGUIUtility.labelWidth = labelWidth;
                    EditorGUIUtility.wideMode = wideMode;
                    EditorGUIUtility.hierarchyMode = hierarchyMode;
                    overriddenViewWidth?.SetValue(null, outerViewWidth);
                }
            }

            // Used by: a note on where the users come from, the configuration's entry, then the assets. The header counts them (… while
            // Unity Search runs); Find references scrolls to it once the layout has placed it
            GUILayout.Space(8);
            var usedBy = details.Usages;
            var pending = usedBy.Status == MultiBrowserUsagesStatus.Pending;
            var usedByCount = (entry.InConfig ? 1 : 0) + usedBy.Users.Count;
            content.text = pending ? "Used by  …" : $"Used by  {usedByCount}";
            usedByOpen = EditorGUILayout.Foldout(usedByOpen, content, true, sectionStyle);
            if (scrollToUsedBy && e.type == EventType.Repaint)
            {
                scroll.y = GUILayoutUtility.GetLastRect().y;
                scrollToUsedBy = false;
                repaint = true;
            }

            if (usedByOpen)
            {
                if (usedBy.Status == MultiBrowserUsagesStatus.NoDependencyIndex)
                    EditorGUILayout.HelpBox("Unity Search index has no dependencies: enable Dependencies in Preferences › Search › Indexing", MessageType.Warning);
                else GUILayout.Label(usedByNote, noteStyle);
                if (entry.InConfig)
                {
                    var row = GUILayoutUtility.GetRect(0, 20, GUILayout.ExpandWidth(true));
                    if (e.type == EventType.Repaint)
                    {
                        content.text = "Config store";
                        var labelWidth = EditorStyles.label.CalcSize(content).x;
                        EditorStyles.label.Draw(new Rect(row.x + RowNameX, row.y, labelWidth, row.height), content, false, false, false, false);
                        content.text = entry.LoaderSubPath;
                        dimStyle.Draw(new Rect(row.x + RowNameX + labelWidth + 6, row.y, Mathf.Max(row.width - RowNameX - labelWidth - 6, 0), row.height), content, false, false, false,
                            false);
                    }
                }

                // Nothing found: an always-used asset says why, so no hit does not read as unused; else unused by the cache, maybe unused by
                // Unity Search, which misses some references
                if (usedBy.Status == MultiBrowserUsagesStatus.Ready && usedByCount == 0)
                {
                    if (entry.AlwaysUsedReason != null) GUILayout.Label("Always counts as used: " + entry.AlwaysUsedReason, dimWrapStyle);
                    else if (usedBy.Source == MultiBrowserUsagesSource.Cache) GUILayout.Label("Unused: no file mentions it", unusedStyle);
                    else GUILayout.Label("No references found by Unity Search (maybe unused)", dimStyle);
                }

                AssetRows(data.Catalogue, usedBy.Users, actions);
            }

            // Uses: the direct dependencies
            GUILayout.Space(4);
            content.text = $"Uses  {details.Uses.Count}";
            usesOpen = EditorGUILayout.Foldout(usesOpen, content, true, sectionStyle);
            content.text = null;
            if (usesOpen) AssetRows(data.Catalogue, details.Uses, actions);

            GUILayout.EndScrollView();
            GUILayout.EndArea();
            return repaint;
        }

        /// <summary>
        /// A reference section's rows, entry indices of the catalogue: the kind's tag, the name and its folder dimmed. A row is a link: a
        /// click adds Reveal
        /// </summary>
        private void AssetRows(MultiBrowserAssetCatalogue catalogue, List<int> entries, List<MultiBrowserImguiAction> actions)
        {
            var e = Event.current;
            foreach (var i in entries)
            {
                var row = GUILayoutUtility.GetRect(0, 20, GUILayout.ExpandWidth(true));
                var nameRect = new Rect(row.x + RowNameX, row.y, Mathf.Max(row.width - RowNameX, 0), row.height);
                var entry = catalogue.Entries[i];
                EditorGUIUtility.AddCursorRect(row, MouseCursor.Link);
                if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition))
                {
                    actions.Add(new MultiBrowserImguiAction { Kind = MultiBrowserImguiActionKind.Reveal, Path = entry.Path });
                    e.Use();
                }

                if (e.type != EventType.Repaint) continue;
                if (entry.IsFolder) GUI.DrawTexture(new Rect(row.x + 18, row.y + 2, 16, 16), MultiBrowserImguiStyles.FolderIcon, ScaleMode.ScaleToFit);
                else MultiBrowserImguiStyles.DrawKindTag(new Rect(row.x + 16, row.y + 3, 22, 14), entry.Kind, MultiBrowserImguiStyles.Tag);

                content.text = entry.Name;
                var nameWidth = EditorStyles.label.CalcSize(content).x;
                EditorStyles.label.Draw(nameRect, content, false, false, false, false);
                content.text = entry.Parent >= 0 ? catalogue.Entries[entry.Parent].Path : "";
                dimStyle.Draw(new Rect(nameRect.x + nameWidth + 6, row.y, Mathf.Max(nameRect.width - nameWidth - 6, 0), row.height), content, false, false, false, false);
            }

            content.text = null;
        }

        /// <summary>
        /// Destroys the inspector's editors: when the asset changes, and when the window closes or reloads
        /// </summary>
        public void Dispose()
        {
            tracker?.Destroy();
            tracker = null;
            inspected = null;
            editors = Array.Empty<UnityEditor.Editor>();
            drawn.Clear();
            previewEditor = null;
        }
    }
}
