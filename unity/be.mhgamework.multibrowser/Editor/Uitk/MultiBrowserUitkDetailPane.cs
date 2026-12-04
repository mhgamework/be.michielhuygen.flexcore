using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UIElements;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The window's right pane for one described entry: header and chips, then for a file its preview, an embedded editable inspector
    /// (while the inline inspector is on), Used by and Uses, for a folder its contents by type and its unused files' link. Shows its VM
    /// and raises its callbacks; the inspector editors, the collapsed sections and the preview's polling are its own
    /// </summary>
    public sealed class MultiBrowserUitkDetailPane : VisualElement
    {
        /// <summary>
        /// Unity's Inspector links an importer editor to the imported asset's editor from native code; nothing public does that for an
        /// embedded editor, and the importer editors read the asset through it (preview, texture size, model rig)
        /// </summary>
        private static readonly MethodInfo setImporterTargetEditor =
            typeof(AssetImporterEditor).GetMethod("InternalSetAssetImporterTargetEditor", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>
        /// The Inspector marks its first editor: a material draws its properties only then, or when its header foldout is open (the
        /// user's expanded state of the asset, which the pane leaves alone)
        /// </summary>
        private static readonly PropertyInfo firstInspected = typeof(UnityEditor.Editor).GetProperty("firstInspectedEditor", BindingFlags.Instance | BindingFlags.NonPublic);

        private const string UsedByTitle = "Used by";

        public sealed class VM
        {
            /// <summary>
            /// The catalogue the details were described from: their entry indices point into it
            /// </summary>
            public MultiBrowserAssetCatalogue Catalogue;

            public MultiBrowserAssetDetails Details;
            public bool Pinned;

            /// <summary>
            /// The window's Inline inspector setting: off, a file gets no editors at all, only the asset preview and a line with Open in
            /// Inspector
            /// </summary>
            public bool InlineInspector;

            /// <summary>
            /// A button or link, with the shown path or the clicked row's: Open (Zoom in), Pin, CopyPath, Reveal, OpenInInspector,
            /// MarkRecent (an inspector edit), ListUnused
            /// </summary>
            public Action<MultiBrowserUitkAction, string> OnAction;
        }

        private readonly Texture folderIcon = EditorGUIUtility.IconContent("Folder Icon").image;
        private readonly VisualElement header;
        private readonly VisualElement preview;
        private readonly ScrollView sections;

        /// <summary>
        /// The sections built once per asset (inspector), then those built once per target and catalogue (Used by, Uses; a folder's
        /// contents and unused block), each rebuilt alone when its data moved
        /// </summary>
        private readonly VisualElement assetSections;

        private readonly VisualElement dataSections;

        /// <summary>
        /// The catalogue version the data sections were built at, -1 = build them
        /// </summary>
        private int shownVersion = -1;

        /// <summary>
        /// A file's Used by box and the answer it shows; rebuilt only when the answer moved
        /// </summary>
        private VisualElement usedByBox;

        private readonly MultiBrowserUsages shownUsages = new MultiBrowserUsages();

        /// <summary>
        /// A folder's contents by type and the counts it shows (they move with Hide third-party), then its unused block, rebuilt per Bind
        /// </summary>
        private VisualElement folderContents;

        private readonly int[] shownKindCounts = new int[MultiBrowserAssetCatalogue.Kinds.Length];
        private VisualElement folderUnused;

        /// <summary>
        /// The editors made for the shown asset, in creation order; destroyed when another asset is shown or the window closes
        /// </summary>
        private readonly List<UnityEditor.Editor> editors = new List<UnityEditor.Editor>();

        /// <summary>
        /// Titles of the sections the user collapsed; they stay collapsed for the next asset
        /// </summary>
        private readonly HashSet<string> collapsedSections = new HashSet<string>();

        /// <summary>
        /// The path the preview and the inspector show, "" for none, and whether they were built with the inline inspector
        /// </summary>
        private string shownPath = "";

        private bool shownInlineInspector;

        /// <summary>
        /// The shown file's Used by header row, null for a folder
        /// </summary>
        private VisualElement usedByHeader;

        /// <summary>
        /// What shows the usages cache's progress: a file's Used by note, a folder's unused line and its bar while the cache builds;
        /// null when not shown
        /// </summary>
        private Label usedByNote;

        private Label unusedText;
        private VisualElement unusedProgressFill;

        private VM vm;

        public MultiBrowserUitkDetailPane()
        {
            AddToClassList("pb-detail");
            header = new VisualElement();
            header.AddToClassList("pb-detail-header");
            Add(header);
            preview = new VisualElement();
            preview.AddToClassList("pb-detail-preview");
            Add(preview);
            sections = new ScrollView(ScrollViewMode.Vertical);
            sections.AddToClassList("pb-detail-sections");
            Add(sections);
            assetSections = new VisualElement();
            sections.Add(assetSections);
            dataSections = new VisualElement();
            sections.Add(dataSections);
        }

        /// <summary>
        /// Shows <paramref name="vm"/>. The window binds after every Describe; the header is made again, the rest only where its data
        /// moved: the same asset keeps its preview and editors, the same target its sections while the catalogue is unchanged (they keep
        /// their scroll and fold state); Used by follows a moved usages answer, a folder's contents moved counts
        /// </summary>
        public void Bind(VM vm)
        {
            this.vm = vm;
            var details = vm.Details;
            var entry = details.Asset;
            var path = entry.Path;

            // The same asset with live editors keeps them: an Apply re-imports, which describes again mid-edit. Another asset, or the inline
            // inspector turned on or off, asks about unapplied import settings first, as Unity's Inspector does
            var keep = path == shownPath && vm.InlineInspector == shownInlineInspector && (entry.IsFolder || !vm.InlineInspector || editors.Count > 0);
            foreach (var editor in editors) keep &= editor != null && editor.target != null;
            if (!keep)
            {
                foreach (var editor in editors)
                {
                    if (editor == null || !editor.hasUnsavedChanges) continue;
                    if (EditorUtility.DisplayDialog("Unapplied changes", editor.saveChangesMessage, "Apply", "Revert")) editor.SaveChanges();
                    else editor.DiscardChanges();
                }

                DestroyEditors();
                shownPath = path;
                shownInlineInspector = vm.InlineInspector;
                shownVersion = -1;
                if (!entry.IsFolder) ShowAsset(entry);
            }

            // Header: folder icon or type tag, name, Pin, Zoom in for a folder; the path as selectable text with Copy. The pane's buttons
            // never take focus, it stays with the list or the inspector
            header.Clear();
            var titleRow = new VisualElement();
            titleRow.AddToClassList("pb-detail-title-row");
            header.Add(titleRow);
            if (entry.IsFolder)
            {
                var icon = new Image { image = folderIcon };
                icon.AddToClassList("pb-detail-folder-icon");
                titleRow.Add(icon);
            }
            else
            {
                var tag = new Label(MultiBrowserUitkRowParts.TagText(entry));
                tag.AddToClassList("pb-tag");
                tag.AddToClassList("pb-detail-tag");
                tag.AddToClassList(MultiBrowserUitkRowParts.KindClasses[(int)entry.Kind]);
                titleRow.Add(tag);
            }

            var name = new Label(entry.Name);
            name.AddToClassList("pb-detail-name");
            titleRow.Add(name);
            var pin = new Button(() => this.vm.OnAction(MultiBrowserUitkAction.Pin, path)) { text = vm.Pinned ? "Unpin" : "Pin", tooltip = "Ctrl+P", focusable = false };
            pin.AddToClassList("pb-detail-button");
            pin.EnableInClassList("pb-detail-button--on", vm.Pinned);
            titleRow.Add(pin);
            if (entry.IsFolder)
            {
                var zoom = new Button(() => this.vm.OnAction(MultiBrowserUitkAction.Open, path)) { text = "Zoom in  Alt+.", focusable = false };
                zoom.AddToClassList("pb-detail-button");
                titleRow.Add(zoom);
            }

            var pathRow = new VisualElement();
            pathRow.AddToClassList("pb-detail-path-row");
            header.Add(pathRow);
            var pathLabel = new Label(path);
            pathLabel.selection.isSelectable = true;
            pathLabel.AddToClassList("pb-detail-path");
            pathRow.Add(pathLabel);
            var copy = new Button(() => this.vm.OnAction(MultiBrowserUitkAction.CopyPath, path)) { text = "Copy", tooltip = "Copy path", focusable = false };
            copy.AddToClassList("pb-detail-copy");
            pathRow.Add(copy);

            // Chips: a file's badges, type, size and date, always-used reason, LFS; a folder's counts, its asset loader files, LFS files
            var chips = new VisualElement();
            chips.AddToClassList("pb-detail-chips");
            header.Add(chips);
            void AddChip(string text, MultiBrowserBadgeColor color, string icon, string tooltip)
            {
                var chip = new VisualElement { tooltip = tooltip };
                chip.AddToClassList("pb-detail-chip");
                chip.AddToClassList(MultiBrowserUitkRowParts.ColourClasses[(int)color]);
                if (icon != null)
                {
                    var image = new VisualElement();
                    image.AddToClassList("pb-detail-chip-icon");
                    image.style.backgroundImage = EditorGUIUtility.IconContent(icon).image as Texture2D;
                    chip.Add(image);
                }

                chip.Add(new Label(text));
                chips.Add(chip);
            }

            if (entry.IsFolder)
            {
                var items = details.Files + details.Folders;
                AddChip($"{items} {(items == 1 ? "item" : "items")} · {details.Folders} {(details.Folders == 1 ? "folder" : "folders")} · " +
                        MultiBrowserAssetCatalogue.SizeLabel(details.FolderSize), MultiBrowserBadgeColor.None, null, null);
                if (details.InConfigFiles > 0)
                    AddChip($"Asset loader: {details.InConfigFiles} of {details.Files}", MultiBrowserBadgeColor.Teal, "Linked", "Files the configuration uses through the asset loader");
                var lfs = details.LfsCount;
                var unknown = lfs.Unknown == 0 ? null :
                    $"git gave no answer (no git, no repository, or a timeout) for {lfs.Unknown} {(lfs.Unknown == 1 ? "file" : "files")}:\n{string.Join("\n", details.LfsUnknown)}" +
                    (lfs.Unknown > details.LfsUnknown.Count ? $"\n… and {lfs.Unknown - details.LfsUnknown.Count} more" : "");
                AddChip(lfs.Pending > 0 ? $"LFS: {lfs.Lfs} files, {lfs.Pending} asked…" : $"LFS: {lfs.Lfs} {(lfs.Lfs == 1 ? "file" : "files")}",
                    lfs.Lfs > 0 ? MultiBrowserBadgeColor.Blue : MultiBrowserBadgeColor.None, null, unknown ?? "git check-attr filter");
            }
            else
            {
                foreach (var badge in details.Badges)
                    AddChip(badge.Detail == null ? badge.Label : $"{badge.Label} · {badge.Detail}", badge.Color, badge.Icon, badge.Tooltip);
                AddChip($"{MultiBrowserUitkRowParts.TypeText(entry)} · {MultiBrowserAssetCatalogue.SizeLabel(entry.Size)} · {MultiBrowserUitkRowParts.ModifiedText(entry.Modified)}",
                    MultiBrowserBadgeColor.None, null, null);
                if (entry.AlwaysUsedReason != null) AddChip("Always used", MultiBrowserBadgeColor.None, null, entry.AlwaysUsedReason);
                AddChip(details.Lfs == MultiBrowserLfsState.Yes ? details.LfsRule != null ? $"LFS: yes · rule {details.LfsRule}" : "LFS: yes" :
                    details.Lfs == MultiBrowserLfsState.No ? "LFS: no" : details.Lfs == MultiBrowserLfsState.Pending ? "LFS: …" : "LFS: ?",
                    details.Lfs == MultiBrowserLfsState.Yes ? MultiBrowserBadgeColor.Blue : MultiBrowserBadgeColor.None, null,
                    details.Lfs == MultiBrowserLfsState.Unknown ? "git gave no answer (no git, no repository, or a timeout)" : "git check-attr filter");
            }

            // The data sections of a new target or catalogue: for a file Used by and Uses, for a folder its contents and unused block
            var rebuild = shownVersion != vm.Catalogue.Version;
            shownVersion = vm.Catalogue.Version;
            if (rebuild)
            {
                dataSections.Clear();
                usedByBox = null;
                folderContents = null;
                folderUnused = null;
                usedByHeader = null;
                usedByNote = null;
                unusedText = null;
                unusedProgressFill = null;
            }

            if (entry.IsFolder)
            {
                ShowFolder(details, rebuild);
                return;
            }

            var usages = details.Usages;
            if (rebuild)
            {
                usedByBox = new VisualElement();
                dataSections.Add(usedByBox);
                var usesCount = new Label(details.Uses.Count.ToString());
                usesCount.AddToClassList("pb-detail-section-count");
                var uses = AddSection(dataSections, "Uses", usesCount, out _);
                foreach (var used in details.Uses) AddEntryRow(uses, used);
                if (details.Uses.Count == 0)
                {
                    var none = new Label("None");
                    none.AddToClassList("pb-detail-placeholder");
                    uses.Add(none);
                }
            }
            else
            {
                // A kept Used by follows only a moved answer; a build's progress alone moves its note (the warning has none)
                if (usages.SameAnswer(shownUsages) && usages.CacheState == shownUsages.CacheState)
                {
                    if (usedByNote != null) usedByNote.text = UsedByNoteText(usages, usages.Progress);
                    return;
                }
            }

            shownUsages.CopyAnswerFrom(usages);
            shownUsages.CacheState = usages.CacheState;

            // Used by (the configuration first, then the usages) with where the answer comes from, with its count (… while Unity Search
            // runs). Without a dependency index a warning with the setting that gives Unity Search one replaces the note
            usedByBox.Clear();
            var pending = usages.Status == MultiBrowserUsagesStatus.Pending;
            var usedByCount = new Label(pending ? "…" : ((entry.InConfig ? 1 : 0) + usages.Users.Count).ToString());
            usedByCount.AddToClassList("pb-detail-section-count");
            var usedBy = AddSection(usedByBox, UsedByTitle, usedByCount, out usedByHeader);
            if (usages.Status == MultiBrowserUsagesStatus.NoDependencyIndex)
            {
                usedByNote = null;
                var warning = new HelpBox("Unity Search index has no dependencies: enable Dependencies in Preferences › Search › Indexing", HelpBoxMessageType.Warning);
                warning.AddToClassList("pb-detail-warning");
                usedBy.Add(warning);
            }
            else
            {
                usedByNote = new Label(UsedByNoteText(usages, usages.Progress));
                usedByNote.AddToClassList("pb-detail-placeholder");
                usedBy.Add(usedByNote);
            }
            if (entry.InConfig)
                AddUsageRow(usedBy, "CFG", MultiBrowserUitkRowParts.ColourClasses[(int)MultiBrowserBadgeColor.Teal], "Config store", entry.LoaderSubPath, null);
            foreach (var user in usages.Users) AddEntryRow(usedBy, user);

            // An answer that found nothing; without a dependency index there is no answer, the warning says why
            if ((entry.InConfig ? 1 : 0) + usages.Users.Count == 0 && usages.Status == MultiBrowserUsagesStatus.Ready)
            {
                var none = new Label(entry.AlwaysUsedReason != null ? $"None, always used: {entry.AlwaysUsedReason}" :
                    usages.Source == MultiBrowserUsagesSource.Cache ? "None: no file mentions it (unused)" : "No references found by Unity Search (maybe unused)");
                none.AddToClassList("pb-detail-placeholder");
                usedBy.Add(none);
            }
        }

        /// <summary>
        /// Find references: expands the shown file's Used by section and scrolls it into view, after the next layout when the body has
        /// its size; no-op for a folder
        /// </summary>
        public void RevealUsedBy()
        {
            if (usedByHeader == null) return;
            if (collapsedSections.Remove(UsedByTitle))
            {
                shownVersion = -1;
                Bind(vm);
            }

            sections.schedule.Execute(() =>
            {
                if (usedByHeader != null) sections.ScrollTo(usedByHeader);
            });
        }

        /// <summary>
        /// The usages cache's build moved its progress and nothing else: the shown Used by note or folder unused line and bar follow,
        /// without a rebuild of the sections
        /// </summary>
        public void ShowUsagesProgress()
        {
            var catalogue = vm.Catalogue;
            if (usedByNote != null) usedByNote.text = UsedByNoteText(vm.Details.Usages, catalogue.UsagesProgress);
            if (unusedText != null) unusedText.text = UnusedText(catalogue.UsagesState, catalogue.UsagesProgress);
            if (unusedProgressFill != null) unusedProgressFill.style.width = Length.Percent(100 * catalogue.UsagesProgress);
        }

        /// <summary>
        /// Destroys the editors; the window's OnDisable calls it, before an assembly reload too
        /// </summary>
        public void Close()
        {
            DestroyEditors();
            shownPath = "";
        }

        /// <summary>
        /// A file's preview and inspector, once per asset: they hold the editors
        /// </summary>
        private void ShowAsset(in MultiBrowserAssetCatalogue.Entry entry)
        {
            var path = entry.Path;
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (asset == null)
            {
                var failed = new Label("The asset does not load");
                failed.AddToClassList("pb-detail-empty");
                assetSections.Add(failed);
                return;
            }

            // The inline inspector off makes no editor at all, so the interactive preview, which needs one, goes too
            var importer = AssetImporter.GetAtPath(path);
            var assetEditor = vm.InlineInspector ? UnityEditor.Editor.CreateEditor(asset) : null;
            if (assetEditor != null) editors.Add(assetEditor);

            // Preview: drag to orbit where the asset's editor has an interactive preview, else Unity's asset preview, which renders in the
            // background, so it is polled until it arrives or Unity stops loading it; the mini thumbnail until then
            preview.style.display = DisplayStyle.Flex;
            if (assetEditor != null && (asset is GameObject || asset is Material || asset is Mesh) && assetEditor.HasPreviewGUI())
            {
                var previewGui = new IMGUIContainer();
                previewGui.AddToClassList("pb-detail-preview-gui");
                previewGui.onGUIHandler = () => assetEditor.OnInteractivePreviewGUI(new Rect(0, 0, previewGui.contentRect.width, previewGui.contentRect.height), GUIStyle.none);
                preview.Add(previewGui);
            }
            else
            {
                var image = new Image { image = AssetPreview.GetMiniThumbnail(asset), scaleMode = ScaleMode.ScaleToFit };
                image.AddToClassList("pb-detail-preview-image");
                preview.Add(image);
                var arrived = false;
                image.schedule.Execute(() =>
                {
                    var texture = AssetPreview.GetAssetPreview(asset);
                    if (texture != null) image.image = texture;
                    arrived = texture != null || !AssetPreview.IsLoadingAssetPreview(asset.GetEntityId());
                }).Every(100).Until(() => arrived);
            }

            if (asset is Texture2D texture2D)
            {
                var info = new VisualElement();
                info.AddToClassList("pb-detail-preview-info");
                info.Add(new Label($"{texture2D.width}×{texture2D.height}"));
                info.Add(new Label($"{texture2D.format} · {(importer is TextureImporter { sRGBTexture: false } ? "Linear" : "sRGB")}"));
                info.Add(new Label($"{MultiBrowserAssetCatalogue.SizeLabel(Profiler.GetRuntimeMemorySizeLong(texture2D))} in memory"));
                preview.Add(info);
            }

            var openInInspector = new Button(() => vm.OnAction(MultiBrowserUitkAction.OpenInInspector, path)) { text = "Open in Inspector", focusable = false };
            openInInspector.AddToClassList("pb-detail-link");
            if (assetEditor == null)
            {
                var off = new VisualElement();
                off.AddToClassList("pb-detail-section-header");
                var offText = new Label("Inline inspector off");
                offText.AddToClassList("pb-detail-inspector-off");
                off.Add(offText);
                off.Add(openInInspector);
                assetSections.Add(off);
                return;
            }

            // Inspector: a prefab's root components as collapsed foldouts; textures, models and audio through their importer with Apply /
            // Revert; anything else through the asset's own editor. An edit is a change to an inspected object's serialized data: the
            // tracker polls it, so it sees UI Toolkit fields, IMGUI editors and importer settings before Apply alike; it stops when its
            // element leaves the pane. Its first poll can report a change no one made (a material with another pipeline's shader), so a
            // change counts only once the object's dirty count moved since the pane showed it; an asset dirty from an earlier edit does
            // not count again
            var inspector = AddSection(assetSections, "Inspector", openInInspector, out _);
            Action<VisualElement, UnityEditor.Editor> trackEdits = (element, editor) =>
            {
                var dirtyCount = EditorUtility.GetDirtyCount(editor.target);
                element.TrackSerializedObjectValue(editor.serializedObject, _ =>
                {
                    if (EditorUtility.GetDirtyCount(editor.target) != dirtyCount) vm.OnAction(MultiBrowserUitkAction.MarkRecent, path);
                });
            };
            var kind = entry.Kind;
            if (kind == MultiBrowserKind.Prefab && asset is GameObject root)
            {
                foreach (var component in root.GetComponents<Component>())
                {
                    if (component == null)
                    {
                        var missing = new Label("Missing script");
                        missing.AddToClassList("pb-detail-component-missing");
                        inspector.Add(missing);
                        continue;
                    }

                    // A component's editor is made on its first expand: a prefab root can carry many components. Change events of the
                    // fields inside bubble up through the foldout, so only its own toggle counts
                    var foldout = new Foldout { text = ObjectNames.GetInspectorTitle(component), value = false };
                    foldout.AddToClassList("pb-detail-component");
                    foldout.RegisterValueChangedCallback(e =>
                    {
                        if (e.target != foldout || !e.newValue || foldout.contentContainer.childCount > 0) return;
                        var componentEditor = UnityEditor.Editor.CreateEditor(component);
                        editors.Add(componentEditor);
                        foldout.Add(new InspectorElement(componentEditor));
                        trackEdits(foldout, componentEditor);
                    });
                    inspector.Add(foldout);
                }
            }
            else if (importer != null && (kind == MultiBrowserKind.Texture || kind == MultiBrowserKind.Model || kind == MultiBrowserKind.Audio))
            {
                var importerEditor = UnityEditor.Editor.CreateEditor(importer);
                editors.Add(importerEditor);
                if (setImporterTargetEditor == null)
                    Debug.LogError($"Project Browser (UI Toolkit): no AssetImporterEditor.InternalSetAssetImporterTargetEditor, {importerEditor.GetType().Name} runs without the asset");
                else if (importerEditor is AssetImporterEditor) setImporterTargetEditor.Invoke(importerEditor, new object[] { assetEditor });
                inspector.Add(new InspectorElement(importerEditor));
                trackEdits(inspector, importerEditor);
            }
            else
            {
                // The asset's editor is the first inspected one, as in the Inspector. A material's shader picker lives in its editor's header
                if (firstInspected == null) Debug.LogError("Project Browser (UI Toolkit): no Editor.firstInspectedEditor, a material's properties show only with its header foldout open");
                else firstInspected.SetValue(assetEditor, true);
                if (asset is Material) inspector.Add(new IMGUIContainer(assetEditor.DrawHeader));
                inspector.Add(new InspectorElement(assetEditor));
                trackEdits(inspector, assetEditor);
            }
        }

        /// <summary>
        /// A folder's body: a bar per kind relative to the largest count, made again only when <paramref name="rebuild"/> or the counts
        /// moved; then its unused files' state and link, made again on every Bind
        /// </summary>
        private void ShowFolder(MultiBrowserAssetDetails details, bool rebuild)
        {
            if (rebuild)
            {
                var folderBody = new VisualElement();
                folderBody.AddToClassList("pb-detail-folder-body");
                dataSections.Add(folderBody);
                folderContents = new VisualElement();
                folderBody.Add(folderContents);
                folderUnused = new VisualElement();
                folderBody.Add(folderUnused);
            }

            var counts = details.KindCounts;
            var moved = rebuild;
            for (var k = 0; !moved && k < counts.Length; k++) moved = counts[k] != shownKindCounts[k];
            var body = folderUnused;
            unusedText = null;
            unusedProgressFill = null;
            folderUnused.Clear();
            if (moved)
            {
                // Contents by type: per kind with files, most first, its tag, name, a bar relative to the largest count and the count
                Array.Copy(counts, shownKindCounts, counts.Length);
                folderContents.Clear();
                var contentsCaption = new Label("CONTENTS BY TYPE");
                contentsCaption.AddToClassList("pb-detail-caption");
                folderContents.Add(contentsCaption);
                var kinds = new List<int>();
                for (var k = 0; k < counts.Length; k++)
                    if (counts[k] > 0)
                        kinds.Add(k);
                kinds.Sort((a, b) => counts[a] != counts[b] ? counts[b].CompareTo(counts[a]) : a.CompareTo(b));
                foreach (var k in kinds)
                {
                    var row = new VisualElement();
                    row.AddToClassList("pb-detail-kind-row");
                    var kindTag = new Label(MultiBrowserAssetCatalogue.Kinds[k].Tag);
                    kindTag.AddToClassList("pb-tag");
                    kindTag.AddToClassList("pb-detail-kind-tag");
                    kindTag.AddToClassList(MultiBrowserUitkRowParts.KindClasses[k]);
                    row.Add(kindTag);
                    var kindName = new Label(MultiBrowserAssetCatalogue.Kinds[k].Label);
                    kindName.AddToClassList("pb-detail-kind-name");
                    row.Add(kindName);
                    var track = new VisualElement();
                    track.AddToClassList("pb-detail-bar");
                    var fill = new VisualElement();
                    fill.AddToClassList("pb-detail-bar-fill");
                    fill.style.width = Length.Percent(100f * counts[k] / counts[kinds[0]]);
                    track.Add(fill);
                    row.Add(track);
                    var count = new Label(counts[k].ToString());
                    count.AddToClassList("pb-detail-kind-count");
                    row.Add(count);
                    folderContents.Add(row);
                }
            }

            // Unused: the Unused chip below this folder, from the usages cache; its state and progress while it builds
            var unusedCaption = new Label("UNUSED IN THIS FOLDER");
            unusedCaption.AddToClassList("pb-detail-caption");
            unusedCaption.AddToClassList("pb-detail-caption--spaced");
            body.Add(unusedCaption);
            var unused = new VisualElement();
            unused.AddToClassList("pb-detail-unused");
            body.Add(unused);
            var state = vm.Catalogue.UsagesState;
            unusedText = new Label(UnusedText(state, vm.Catalogue.UsagesProgress));
            unusedText.AddToClassList("pb-detail-unused-text");
            unused.Add(unusedText);
            var path = details.Asset.Path;
            var show = new Button(() => vm.OnAction(MultiBrowserUitkAction.ListUnused, path)) { text = "Show unused", tooltip = "Zooms in here with the Unused chip on", focusable = false };
            show.AddToClassList("pb-detail-button");
            unused.Add(show);
            if (state != MultiBrowserAssetUsagesCache.State.Building) return;
            var progress = new VisualElement();
            progress.AddToClassList("pb-detail-bar");
            progress.AddToClassList("pb-detail-progress");
            unusedProgressFill = new VisualElement();
            unusedProgressFill.AddToClassList("pb-detail-progress-fill");
            unusedProgressFill.style.width = Length.Percent(100 * vm.Catalogue.UsagesProgress);
            progress.Add(unusedProgressFill);
            body.Add(progress);
        }

        /// <summary>
        /// A file's Used by note: where the answer comes from, with the usages cache's <paramref name="progress"/> while it builds; not
        /// for an answer without a dependency index, which shows a warning instead
        /// </summary>
        private static string UsedByNoteText(MultiBrowserUsages usages, float progress)
        {
            var cacheNote = usages.CacheState == MultiBrowserAssetUsagesCache.State.Building ? $", cache building {progress * 100:0}%" :
                usages.CacheState == MultiBrowserAssetUsagesCache.State.Stale ? ", cache out of date" : "";
            return usages.Source == MultiBrowserUsagesSource.Cache ? "From the usages cache" :
                usages.Status == MultiBrowserUsagesStatus.Pending ? (usages.SearchIndexing ? "Searching… Unity Search is indexing" : "Searching Unity Search…") + cacheNote :
                "From Unity Search, may be incomplete" + cacheNote;
        }

        /// <summary>
        /// A folder's unused line for the usages cache's state and build progress
        /// </summary>
        private static string UnusedText(MultiBrowserAssetUsagesCache.State state, float progress) =>
            state == MultiBrowserAssetUsagesCache.State.Ready ? "Files no other file mentions, from the usages cache" :
            state == MultiBrowserAssetUsagesCache.State.Building ? $"Usages cache building {progress * 100:0}%, the list waits for it" :
            "Usages cache not ready, the list waits for it";

        /// <summary>
        /// A section: a header row that collapses its body, an optional control on its right; returns the body
        /// </summary>
        private VisualElement AddSection(VisualElement parent, string title, VisualElement headerControl, out VisualElement row)
        {
            row = new VisualElement();
            row.AddToClassList("pb-detail-section-header");
            parent.Add(row);
            var toggle = new VisualElement();
            toggle.AddToClassList("pb-detail-section-toggle");
            row.Add(toggle);
            var chevron = new Label();
            chevron.AddToClassList("pb-detail-chevron");
            toggle.Add(chevron);
            toggle.Add(new Label(title));
            if (headerControl != null) row.Add(headerControl);
            var body = new VisualElement();
            body.AddToClassList("pb-detail-section-body");
            parent.Add(body);
            Action apply = () =>
            {
                var collapsed = collapsedSections.Contains(title);
                chevron.text = collapsed ? "▸" : "▾";
                body.style.display = collapsed ? DisplayStyle.None : DisplayStyle.Flex;
            };
            toggle.AddManipulator(new Clickable(() =>
            {
                if (!collapsedSections.Remove(title)) collapsedSections.Add(title);
                apply();
            }));
            apply();
            return body;
        }

        /// <summary>
        /// A usage row of a catalogue entry: its type tag, name and dimmed folder; a click reveals it
        /// </summary>
        private void AddEntryRow(VisualElement parent, int entry)
        {
            var e = vm.Catalogue.Entries[entry];
            AddUsageRow(parent, MultiBrowserUitkRowParts.TagText(e), MultiBrowserUitkRowParts.KindClasses[(int)e.Kind], e.Name, e.Path.Substring(0, Math.Max(0, e.Path.Length - e.Name.Length - 1)), e.Path);
        }

        /// <summary>
        /// A usage row: a tag tinted by <paramref name="tagClass"/>, label, dimmed detail; with a <paramref name="reveal"/> path a click
        /// reveals that asset
        /// </summary>
        private void AddUsageRow(VisualElement parent, string tag, string tagClass, string label, string detail, string reveal)
        {
            var row = new VisualElement();
            row.AddToClassList("pb-detail-usage");
            var tagLabel = new Label(tag);
            tagLabel.AddToClassList("pb-tag");
            tagLabel.AddToClassList(tagClass);
            row.Add(tagLabel);
            var labelLabel = new Label(label);
            labelLabel.AddToClassList("pb-detail-usage-label");
            row.Add(labelLabel);
            var detailLabel = new Label(detail);
            detailLabel.AddToClassList("pb-detail-usage-sub");
            row.Add(detailLabel);
            if (reveal != null)
            {
                row.tooltip = reveal;
                row.AddToClassList("pb-detail-usage--link");
                row.AddManipulator(new Clickable(() => vm.OnAction(MultiBrowserUitkAction.Reveal, reveal)));
            }

            parent.Add(row);
        }

        /// <summary>
        /// Removes the preview and the sections, then destroys the editors made for them, newest first (an importer editor holds the
        /// asset editor)
        /// </summary>
        private void DestroyEditors()
        {
            preview.Clear();
            preview.style.display = DisplayStyle.None;
            assetSections.Clear();
            for (var i = editors.Count - 1; i >= 0; i--)
                if (editors[i] != null)
                    UnityEngine.Object.DestroyImmediate(editors[i]);
            editors.Clear();
        }
    }
}
