# MultiBrowser spec

## 1. Purpose and scope

MultiBrowser is a project browser editor window next to Unity's own Project window, which stays. It shows the project's `Assets`
folder as a tree you can zoom into, searches as you type, tells you about one asset (what it is, who uses it, what it uses, whether it
goes to LFS, what Darkie knows about it), finds files nothing uses, and does the file chores (create, rename, move, delete) in place.

- Two front ends over one shared core: an IMGUI window and a UI Toolkit (UITK) window. Both stay; the owner compares them.
- Darkie's own data (asset loader sub paths, configuration use, the loader root, the Game prefabs chip) comes in through one provider
  (3.8).
- Editor only. Packages are never shown or searched.
- The screens are the spec for looks: artboards Main, SearchTree, SearchFlat, Details, Menu and the page "Final layout", in the repo
  as renders plus sources in [Documentation~/Mockups](Documentation~/Mockups/README.md) (which also lists where a mockup and this
  spec differ; the spec wins). The editable original is the Design canvas https://claude.ai/artifact/B34WJtizkjrExWzFXtX7bt.
  Styling follows the mockups within Unity's dark skin; the exact values each window uses are in 5.3 and 5.4.
- Out of scope: missing reference / missing script markers and their folder roll-up, tall thumbnail rows (VIEW-2; the grid is
  VIEW-11), an import warnings marker, tabs inside one window, collections, batch rename, undo for anything but renames and moves
  (OPS-15), a new-asset palette (OPS-3).
- The IMGUI window is the owner's comparison point and has no views, Folders column, navigate to or Control Unity selection (UITK
  only). Shared core rules (undo, the drop rule's drop-on targets) reach both windows.

### 1.1 Glossary

One word per concept; the rest of the spec uses only these.

| Word | Meaning |
|---|---|
| entry | One folder or file of the catalogue (3.1). `Assets` itself is entry 0. |
| catalogue | The flat pre-order list of every entry, with Darkie's data merged in (3.1). |
| tree order | The catalogue's order: pre-order, siblings folders first, then by the sort key (3.1). |
| kind | What a file is, from its extension (VIEW-3); folders have kind Folder. |
| kind tag | The 2-3 letter coloured label of a kind ("PF") before a name. |
| tab | One window's navigation and view state (3.4). A window holds exactly one tab, so "per tab" and "per window" mean the same. |
| zoom root | The folder a tab shows as its tree root; its children are the top rows. |
| place | A zoom root with its selection (and in UITK its scroll anchor): what back and forward move between. |
| history step | The current place stored and a new current place started (3.4). |
| query | The search text of a tab. Blank = empty or whitespace only. |
| chip | A filter of the chip bar: a label, kinds, a path prefix, a tag, or the Unused filter (3.3). "Chip" means only this. |
| filter badge | The UITK filter bar's button for a chip with a tag (LAYOUT-3). |
| marker | A fact about one asset shown as a Status column icon and as a pill in the pane; today only "Asset loader" (INFO-3). |
| pill | A rounded label in the detail pane's header (a marker, the type line, LFS, a folder's counts). |
| searching | The query is not blank or a chip is on. |
| shows results | The query is not blank, or a chip is on in a flat view (the tab's view List or Grid, IMGUI's Flat): the search's rows replace the tree. |
| chip filter | Searching without showing results (chips on, blank query, view Tree): the normal tree, hiding what the chips miss (FILT-5). |
| scope root | The folder a search runs below: the zoom root, or `Assets` while results show with Whole project on (SRCH-3). |
| hit | An entry below the scope root that matches the query and passes the chips. |
| chain row | One search-tree row standing for a run of folders that each hold only the next one ("Source / SpearHat"); it is the last folder of the run for everything (selection, keys, menu, drag, rename, anchor). |
| asset view | The rows of a window: the normal tree (UITK: of the shown folder), (UITK) the List's children, the search tree, the flat list or (UITK) the Grid's tiles. |
| tile | (UITK) One entry in the Grid view: a square preview with the name under it (VIEW-11). |
| list | The asset view or (UITK) the Folders column, when it has keyboard focus (the key tables' focus context). |
| rail | The Places rail: the pinned and the recent assets (NAV-3). In the UITK side dock it collapses to the strip, whose clock opens the flyout. |
| focused path | The selected path the detail pane shows; "" = none, the pane then shows the zoom root's folder summary (UITK: the shown folder's; INSP-3). |
| hidden selection | (UITK) The selection the query or the chips hide while a stand-in is selected (NAV-10). |
| stand-in | (UITK) The shown row selected in place of a hidden selection or of no selection (NAV-9, NAV-10). |
| settle | (UITK) A selection the keys moved is shown in the pane 120 ms after the last move (INSP-13). |
| anchor | (UITK) A scroll anchor: a row's path and its top's distance below the view's top (VIEW-8). |
| name field | The inline text field on a row for a rename or a creation's name. |
| pending creation | A Unity Create item that waits for its name; its naming row is a row at the top of its folder holding the name field (CRE-2). |
| dock | (UITK) Side (list over the details) or bottom (columns beside the details) arrangement (LAYOUT-5). |
| Folders column | (UITK) The second-level zoom: the zoom root and its folders as a tree, beside the views in the bottom dock, a flyout in the side dock (NAV-13, LAYOUT-8). |
| Contents folder | (UITK) The folder picked in the Folders column, inside the zoom root; every view shows it while the column is on (NAV-13). |
| view | (UITK) How the asset view draws the shown folder: Tree, List or Grid (VIEW-9). |
| shown folder | (UITK) The folder the views show: the Contents folder while the Folders column is shown, else the zoom root (NAV-13). |
| usages cache | The project-wide "who mentions guid X" index (INFO-4); its states Not built, Building, Ready, Stale (INFO-5). |
| always-used reason | Why a file counts as used without a reference (INFO-7). |
| in config | The configuration references the file through the asset loader (3.8). |
| loader root, sub path | The asset loader's root folder (`Assets/Source/SpearHat/Prefabs`) and a file's path below it without extension. |
| controller | The one core object the windows talk to (6.1). |

### 1.2 Reading this spec

- Requirement IDs SRCH-1, SRCH-3, FILT-1, FILT-2, INSP-1/2, NAV-1, NAV-3, NAV-4, VIEW-1, KEY-1, PERF-1, OPS-4, INFO-1, INFO-2, INFO-3
  are the owner's. The others are numbered on in the same scheme; IDs are never renumbered.
- **Retired / unused IDs:** SRCH-2, NAV-2, OPS-1 and OPS-2 are unused; VIEW-2 (grid or tall thumbnail rows) and OPS-3 (a new-asset
  palette) name out-of-scope features; LAYOUT-6 (the bottom dock's One tree / Split setting) is merged into NAV-13 and LAYOUT-8. None is
  reused.
- A requirement holds for both windows unless it says **(UITK)** or **(IMGUI)**; where the windows differ the difference matrix (5.1)
  says how, and the requirement says "per window".
- "(test: ...)" names the editor-test case that showed a requirement; "(audit: ...)" the code audit case. Section 7 lists them as
  given / when / then.
- **Open: owner** marks current behaviour the owner has not decided yet; it names the two options. The spec describes what the code
  does until the owner picks.
- Code names (types, methods, fields) appear only in the appendix (section 11) and in section 2, where Unity's own internals are the
  subject.

## 2. Unity platform

### 2.1 Version floor

Unity 6. The project runs 6000.3.3f1, the only version the package is built and tested on. The code uses APIs that exist only in
Unity 6: the active build profile (`BuildProfile.GetActiveBuildProfile`, `overrideGlobalScenes`, `scenes`), `EntityId` with
`EditorUtility.EntityIdToObject`, `Object.GetEntityId`, `StartDragArgs.SetEntityIds`, the generic IMGUI `TreeView<int>` /
`TreeViewState<int>`, UI Toolkit's `MultiColumnTreeView` / `MultiColumnListView` and `Painter2D` (2022+), and reads Unity's binary
serialization up to format 22 (Unity 2020 to 6.3). The lowest Unity 6 minor that compiles it is not verified; the package manifest
declares `"unity": "6000.0"`.

### 2.2 Unity internals reached by reflection

Every member below is looked up once; a missing one logs the error given and the feature degrades as stated, never throws (PERF-7).
"Any" = public or non-public, static or instance.

| Internal | Member | Used for | When missing |
|---|---|---|---|
| `UnityEditor.Search.SearchUtils` | static non-public method `SupportsFindDependenciesInProject()` → bool | Whether Unity Search's index has dependencies (INFO-5, NoDependencyIndex) | Error at the usages cache's creation: `Project Browser: SearchUtils.SupportsFindDependenciesInProject not found, Used by assumes the Search index has dependencies`; treated as true |
| `UnityEditor.Search.Dispatcher` (+ type `UnityEditor.Search.SearchEventHandler`, both in the assembly of `SearchService`) | static non-public method `On(string, SearchEventHandler)` returning an unsubscribe `Action`; subscribed to `"search-index-ready"` with a handler taking `object` | Clearing cached Unity Search answers once the index applied a change (INFO-5) | Error at the controller's creation: `Project Browser: UnityEditor.Search.Dispatcher.On(string, SearchEventHandler) not found, Used by can stay out of date after a save until the next change`; answers clear on imports only |
| `UnityEditor.Editor` | instance non-public property `firstInspectedEditor` (bool, set true) | The first drawn editor gets the Inspector's first-editor mark: a material draws its properties without a foldout (INSP-7) | IMGUI: `Project Browser: Editor.firstInspectedEditor not found, a material's properties draw under a foldout`; UITK: `Project Browser (UI Toolkit): no Editor.firstInspectedEditor, a material's properties show only with its header foldout open`; logged per asset shown |
| `UnityEditor.ActiveEditorTracker` | instance non-public method `SetObjectsLockedByThisTracker(List<Object>)` | (IMGUI) Locking the pane's own tracker on one asset, as Unity's Properties window does (INSP-7) | `Project Browser: ActiveEditorTracker.SetObjectsLockedByThisTracker not found, no inspector`: no inspector section content, the preview is Unity's asset preview |
| `UnityEditor.EditorGUIUtility` | static non-public field `s_OverriddenViewWidth` (float) | (IMGUI) Sizing the inspector's editors to the pane's content width | `Project Browser: EditorGUIUtility.s_OverriddenViewWidth not found, the inspector sizes to the window` |
| `UnityEditor.AssetImporters.AssetImporterEditor` | instance non-public method `InternalSetAssetImporterTargetEditor(Editor)` | (UITK) Linking an importer editor to the imported asset's editor (preview, texture size, model rig) | `Project Browser (UI Toolkit): no AssetImporterEditor.InternalSetAssetImporterTargetEditor, <editor type name> runs without the asset` |
| `UnityEditor.ProjectBrowser` (in the assembly of `UnityEditor.Editor`) | static field `s_LastInteractedProjectBrowser`; instance field `m_ListAreaState`; method `EndRenaming()`; the list area state's field `m_CreateAssetUtility`; that utility's fields `m_EndAction` (`EndNameEditAction`), `m_InstanceID` (int), `m_Path` (string), `m_ResourceFile` (string) and method `Clear()`; all looked up with Any | The Create trick (2.4) | Each Create item: `Project Browser: <first missing member> not found, Unity creates '<menu path>' its own way`, then Unity's own menu item runs (into Unity's Project window folder, CRE-6) |
| `UnityEditor.ProjectWindowUtil` | method `EndNameEditAction(EndNameEditAction, int, string, string, bool)`, Any | Ending a pending creation with our path (2.4) | As the row above (it is part of the same check) |
| `UnityEngine.UIElements.EventBase` | instance non-public property `propagateToIMGUI` (bool, set false) | (UITK) Refusing an Edit menu command from a list without an IMGUI container (the pane's inspector) answering it: UI Toolkit offers a command no element stopped to every IMGUI container, and a stopped validate counts as valid (KEY-7) | At each window build: `Project Browser (UI Toolkit): no EventBase.propagateToIMGUI, the pane's inspector can enable an Edit menu item the list refuses` |
| `UnityEditor.Undo` | static non-public method `RegisterAssetsMoveUndo(string[] assetPaths)`, its one overload, called with the source paths before `MoveAsset` / `RenameAsset`. Undo puts the file and its `.meta` back (same guid), redo moves it again, a rename the same; the undo step is named "Move <source file name>", also for a rename. `OnPostprocessAllAssets` reports undone and redone moves (undo: moved `A/x`, moved from `B/x`; redo the reverse; a rename and its undo also list the file as imported), and Unity calls it synchronously inside `MoveAsset`, `Undo.PerformUndo` and `PerformRedo` | Registering a rename or move with Unity's own asset undo (OPS-15) | At the controller's creation: `Project Browser: Undo.RegisterAssetsMoveUndo not found, renames and moves have no undo`; moves run without undo |
| `UnityEditor.Experimental.GraphView.GraphViewTemplateWindow, UnityEditor.GraphViewModule` | the type, by assembly-qualified name | Seeing the VFX / Shader Graph template window an item opened (Armed, CRE-3) | Known only after an item ran: the creation ends at once, a template picked there is created Unity's own way, and once per domain load, at the first item that started no creation: `Project Browser: UnityEditor.Experimental.GraphView.GraphViewTemplateWindow not found, a template picked after '<menu path>' is created Unity's own way (into Unity's Project window folder)` |

Public Unity APIs the behaviour depends on (no reflection): `AssetDatabase.GetAllAssetPaths`, `IsValidFolder`, `AssetPathToGUID`
(with `OnlyExistingAssets` in UITK), `GetDependencies(path, false)`, `OpenAsset`, `RenameAsset`, `ValidateMoveAsset`, `MoveAsset`,
`MoveAssetsToTrash`, `GenerateUniqueAssetPath`, `CopyAsset`, `LoadMainAssetAtPath`; `EditorBuildSettings.scenes`;
`SearchService.CreateContext` / `Request` / `IsIndexReady`, `SearchUtils.GetAssetPath`; `Menu.GetEnabled`, `Unsupported.GetSubmenus`,
`EditorApplication.ExecuteMenuItem`; `EditorUserSettings.Get/SetConfigValue`; `AssetPreview`; `ActiveEditorTracker`; `Editor.CreateEditor`;
`InspectorElement`; `EditorUtility.RevealInFinder`, `DisplayDialog`, `GetDirtyCount`; `AssetPostprocessor.OnPostprocessAllAssets`;
`EditorApplication.update` / `projectChanged`; the `ShortcutManagement` attribute; for navigate to and Control Unity selection (NAV-14,
INSP-16) `Selection.activeObject` / `selectionChanged`, `AssetDatabase.GetAssetPath`, `PrefabUtility.GetNearestPrefabInstanceRoot` /
`GetCorrespondingObjectFromSource`, `SerializedProperty.objectReferenceValue` / `hasMultipleDifferentValues`, `GenericMenu`,
`EditorWindow.Focus`, `Object.GetInstanceID` (the window focused last).
Public APIs with a catch:
- `UnityEditorInternal.InternalEditorUtility.ProjectWindowDrag(HierarchyProperty property, bool perform)` → `DragAndDropVisualMode`
  (OPS-16): public static but `[Obsolete]` ("Use ProjectWindowDragV2 instead"), and `HierarchyProperty` itself is `[Obsolete]` ("Use
  HierarchyIterator instead"); both are called directly, no reflection, their compile warnings suppressed around that one call. The
  target folder: `new HierarchyProperty(HierarchyType.Assets)`, then `Find(folder.GetInstanceID(), null)` (true, a folder), as Unity's
  Project window tree finds its drop target, once per drag update and once at the drop. With an OS temp file in `DragAndDrop.paths` it
  answers Copy, copies the file in and imports it (a second drop names it "x 1.txt"), no dialog; with a plain new scene GameObject in
  `DragAndDrop.objectReferences` it answers Link, creates a prefab, makes the scene object its instance and dirties the scene, no
  dialog. It works outside a real drag too (inside a real drop Unity sets the drag state); there `PrepareStartDrag` does not clear
  `DragAndDrop.paths`, only the internal `DragAndDrop.Cleanup()` does. Also public, not tried: `ProjectWindowDragV2(HierarchyIterator
  iterator, bool perform)`, with `HierarchyIterator(HierarchyType)` and `Find(EntityId, int[])` public; internal:
  `HandleProjectWindowFileDrag(string newParentPath, string[] paths, bool perform, int defaultPromptAction)`,
  `DragAndDropPrefabsFromHierarchyToProjectWindow(string destAssetGuid, bool perform, int prefabVariantCreationModeDialogChoice)`.
- `EditorApplication.contextualPropertyMenu` (NAV-14): a public static field, not an event, of type
  `EditorApplication.SerializedPropertyCallbackFunction` = `void (GenericMenu menu, SerializedProperty property)`; subscribed with `+=` /
  `-=`. A UI Toolkit bound field's right-click (PointerUp) calls `EditorGUI.FillPropertyContextMenu`, which invokes it.
- `AssetPreview.SetPreviewTextureCacheSize(int size)` (VIEW-11): public, sets the shared client's (id 0) cache size; the internal
  `(int size, int clientID)` overload sets one client's; there is no getter. Unity's Project browser, Search and the DopeSheet each set
  their own client's size. The shared client serves the detail pane's preview too, so the Grid never sets it below the size Unity
  starts it at, taken as 50 (unread: no getter), and only grows it, across windows.
- Shortcuts (VIEW-9, NAV-14): Alt+1 / 2 / 3 are bound only in the Scene View (render modes) and the ShaderGraph / VFX Graph contexts;
  Alt+F1 is bound nowhere. The window handles its keys itself, so none clashes while it has focus.

### 2.3 Unity's binary serialization: the externals table

What the usages cache reads from a file in Unity's binary serialization (terrain data, lighting data, binary prefabs, scenes,
materials), to count its references (INFO-4).

- **Detection.** The asset's first read is 64 bytes. A first byte other than `%` (YAML) or `{` (JSON) sends the file here. Fewer than
  20 bytes: not this format, nothing read. Header integers are big-endian. `format` = u32 at offset 8. With format ≥ 22 the header is
  48 bytes and the file size is the u64 at offset 24 (its high u32 at 24, low at 28); before 22 the header is 20 bytes and the file size
  is the u32 at offset 4. A file whose read is shorter than its header or whose stored file size is not its length is another binary:
  nothing read, nothing logged. A matching file with a format outside 14..22 logs the warning `Project Browser: <path> is in binary
  serialization format <format>, its references are not read and Unused can list what it uses` and adds nothing.
- **Header** (format 22): 0 u32 metadata size (old layout), 4 u32 file size (old), 8 u32 format, 12 u32 data offset (old), 16 u8
  endianness (0 = the metadata's integers are little-endian, else big-endian), 17-19 reserved, 20 u32 metadata size, 24 u64 file size,
  32 u64 data offset, 40 8 bytes reserved. Before 22: offsets 0, 4, 8, 12 as above with the metadata size at 0, endianness at 16.
- **Metadata** = the bytes from the header's end, metadata-size long; read whole (into the read buffer when it fits, else its own
  array). A file shorter than that logs `Project Browser: cannot read the references of <path> (binary serialization format <format>),
  Unused can list what it uses` and adds nothing. Offsets below are file offsets; `int` = 4 bytes in the endianness byte's order.
  1. Unity version: a NUL-terminated string. Target platform: int. Type trees: 1 byte, non-zero = the types carry their trees.
  2. Types: int count; per type: int class id; format ≥ 16: 1 byte (stripped); format ≥ 17: 2 bytes (script type index); 16 bytes
     (script hash) when format < 16 and class id < 0, or format ≥ 16 and class id = 114; 16 bytes (type hash); with type trees: int
     node count, int string buffer size, then node count × 32 bytes (format ≥ 19; 24 before) and the string buffer; format ≥ 21: int
     dependency count and 4 bytes per dependency.
  3. Objects: int count; per object: the offset aligned up to a multiple of 4; 8 bytes path id; data offset 8 bytes (format ≥ 22) or 4;
     4 bytes size; 4 bytes type; format < 16: 2 more bytes; format < 17: 2 more; format 15 or 16: 1 more.
  4. Scripts: int count; per script: 4 bytes file index, the offset aligned up to 4, 8 bytes local id.
  5. Externals: int count; per external: a NUL-terminated string (empty), 16 guid bytes, int type, a NUL-terminated path. A guid counts
     when its record ends within the metadata.
- **Guid bytes.** Guid byte b (0..15) is read at b in a little-endian file, at (b with its low two bits replaced by 3 − (b & 3)) in a
  big-endian one (each 4-byte group reversed). Each byte's two hex digits are swapped: the low nibble is the first digit. The 16
  results in order spell the guid. A stored `cc 23 e6 75 f4 c4 f9 45 af ae 49 4d 9a e9 ca 4f` is guid `cc326e574f4c9f54faea94d4a99eacf4`.
- A table that runs past the metadata (or past the bytes read) logs the "cannot read the references" warning above; the guids found
  before it stay counted.

### 2.4 The Create trick

Every Unity creator ends by handing its pending creation to the static last-interacted Project window to rename it (without one the
asset lands in `Assets`). The browser puts a hidden Project window there while the item runs, takes the pending creation out, and ends
it later with its own folder and name. Unity's internals are those of 2.2. One creation at a time across all windows; static state:
the state (None, Armed, Naming), the owner window, the default name and extension.

1. **Start** (menu path, owner window). A running creation is ended cancelled. With a member of 2.2 missing: logged, Unity's menu
   item runs its own way, state None. Else: the real last-interacted Project window is read (before the hidden one exists: its
   OnEnable makes itself the last interacted), Unity's `Selection.objects` is kept, a hidden Project window is created
   (`HideAndDontSave`) and installed as the last interacted, the owner stored, the menu item run (an exception it throws is logged).
2. **Picked** (the creation waits for its name): the hidden window's create utility has a non-empty path. Its end action, instance
   id, resource file and path are taken; extension = the path's extension (`""` for a folder), default name = its file name without
   extension ("New Material"); the utility is cleared and the hidden window's rename ended (else it would later rename the new asset
   back); the real last-interacted window is put back when the hidden one is still installed; state Naming. Start checks this right
   after the item ran.
3. **Armed**: nothing picked yet and a template window (2.2) exists: the hidden window stays installed and the owner checks step 2
   every editor update. The template window closed (destroyed) while nothing was picked = closed without a pick: the creation ends
   cancelled.
4. Neither picked nor a template window: the creation ends (the item did its work without a name, or ran Unity's own way).
5. **End** (folder, name; no name = cancel). Naming: the pending in-memory object is looked up by its instance id; Unity's Selection is
   to be given back when there is no such object or it is still the active selection. The path is `GenerateUniqueAssetPath(folder +
   "/" + name + extension)` with a name, else Unity's default path. With the hidden window installed as last interacted again (Unity's
   end action frames and selects in it), `ProjectWindowUtil.EndNameEditAction(endAction, instanceId, path, resourceFile, accepted)`
   runs (an exception is logged); the real window is put back. Cancelled: a pending object that is not persistent is destroyed (Unity's
   own cancel leaks it). Selection is given back as kept at Start when step 5 said so. Armed or None: the real window is put back if
   the hidden one is still installed. Then the hidden window is destroyed and the state cleared to None. The created path is returned
   (accepted only).
6. **More…** lists Unity's whole Create menu: `Unsupported.GetSubmenus("Assets/Create")`, the paths starting `Assets/Create/`, each as
   label `Create/More…/<rest of the path>`, enabled where `Menu.GetEnabled(path)`.

## 3. Data model and contracts

### 3.1 Entries and the catalogue

**Entry fields.**

| Field | Meaning |
|---|---|
| Path | `Assets/Source/Foo.prefab`, as the AssetDatabase spells it; `Assets` for entry 0 |
| Name | The text after the last `/` |
| Parent | The containing folder's entry index; −1 for `Assets` |
| Depth | 0 for `Assets`, its children 1, … |
| End | The entry index after the last descendant: a folder's subtree is the index range (index, End); children are index + 1, then each child's End, until End |
| IsFolder | From `AssetDatabase.IsValidFolder` |
| Kind | VIEW-3; Folder for folders |
| Size | Bytes on disk; 0 for folders and for a file the directory walk did not see |
| Modified | The last write time, local time; the default value (shown empty) when the walk did not see it; a folder's is its directory's |
| Guid | `AssetDatabase.AssetPathToGUID(path)` |
| AlwaysUsedReason | INFO-7; null for none and for folders |
| LoaderSubPath | Darkie's sub path (3.8); null = the loader does not serve it |
| InConfig | The configuration references it through the asset loader (3.8) |

**Catalogue.** The entries in tree order, a path → index map (case ignored), the chip bar (3.3) and a version (3.9). It is replaced
whole by a rebuild and changed in place only by the moves Unity reports (the browser's own, an undo or redo, Unity's Project window's;
OPS-15) and the browser's own delete (OPS-13).

**Membership.** `AssetDatabase.GetAllAssetPaths()`, the paths starting with `Assets/`, plus `Assets` itself: exactly what Unity
imported. No `.meta` files, nothing Unity ignores (hidden files, names ending in `~`, …), nothing in `Packages`. Size and Modified come
from one recursive walk of the `Assets` directory (names ending `.meta` skipped), matched to the paths case-insensitively.

**Tree order.** Each path gets a sort key; the keys are compared ordinally. The key: each path segment starts with a marker character,
`\u0001` for a folder segment, `\u0002` for the last segment of a file; the segment's characters upper-cased (invariant culture); each
`/` becomes `\0`. So a folder's subtree directly follows it (`\0` sorts before every character), folders come before files among
siblings, and siblings sort by their upper-cased names character code by character code: space (0x20) < `-` (0x2D) < `.` (0x2E) <
digits < letters < `_` (0x5F). Effects: `_Variants` sorts after `Zeta`; `a b.png` < `a-b.png` < `a.png` < `ab.png`; digits sort before
letters; no natural number order (`Item10` before `Item2`). The same key places an entry the in-place update moves (OPS-13). Example
in 7.2.

**Per-entry derivation** (a build, and every entry the in-place update moves): Name from Path; for a file Kind from its extension (the
text from the name's last `.`, `""` without a dot), the always-used reason (INFO-7) and Darkie's data by guid (3.8).

### 3.2 Kinds

| Kind | Tag | Type label | Extensions (case ignored) | Always-used reason from the extension |
|---|---|---|---|---|
| Folder | (folder icon) | Folder | - | - |
| Prefab | PF | Prefab | .prefab | - |
| Material | MT | Material | .mat | - |
| Texture | TX | Texture | .png .jpg .jpeg .tga .psd .tif .tiff .exr .hdr .bmp .gif | - |
| Model | FBX | Model | .fbx .obj .blend .dae .3ds .max .ma .mb | - |
| Animation | AN | Animation | .anim .controller .overridecontroller .mask | - |
| Config | SO | Config | .asset | - |
| Scene | SC | Scene | .unity | - |
| Script | CS | Script | .cs | script |
| Shader Graph | SG | Shader Graph | .shadergraph .shadersubgraph | - |
| VFX Graph | VFX | VFX Graph | .vfx .vfxoperator .vfxblock | - |
| Audio | AU | Audio | .wav .mp3 .ogg .aif .aiff .flac | - |
| Shader | SH | Shader | .shader .hlsl .cginc .compute | shader |
| Other | (none) | Other | everything else | .asmdef .asmref "assembly definition", .dll "library", .rsp "compiler options" |

The kind order above is the kind's number (folder summaries sort ties by it; a kind set is a bit mask, bit = 1 << number). Each window
owns its tag colours and shows Other per window (5.1).

### 3.3 Chips

A chip: **label** (shown, and the key a tab stores), **tag** (the filter badge's text; none = no filter badge), **kinds** (a set;
empty = every kind), **path prefix** (an entry passes when its path starts with it, case ignored; empty = anywhere), **Unused** (the
Unused filter instead of a kind filter).

| Order | Label | Tag | Kinds | Prefix | From |
|---|---|---|---|---|---|
| 1 | Textures | TX | Texture | - | built in |
| 2 | Materials | MT | Material | - | built in |
| 3 | Models | FBX | Model | - | built in |
| 4 | Prefabs | PF | Prefab | - | built in |
| 5 | Game prefabs | GP | Prefab | the loader root + `/` | Darkie (3.8), only with a loader root |
| 6 | Scenes | SC | Scene | - | built in |
| 7 | Configs | SO | Config | - | built in |
| 8 | Audio | AU | Audio | - | built in |
| 9 | Animations | AN | Animation | - | built in |
| last | Unused | (none) | - | - | built in, Unused |

- The chip bar = the built-in chips in that order, then each of Darkie's chips inserted right after the last chip already in the bar
  whose kind set equals its own (which can be a Darkie chip inserted before it), else at the end; then Unused. Built at every catalogue
  build.
- **Passing the chips** (an entry, the chips that are on): with the Unused chip on and the usages cache Ready, the entry must be
  unused (INFO-2); with any kind chip on, the entry must pass one of them (its kind in the chip's kinds, or the chip has no kinds; and
  under the chip's prefix). Several kind chips = OR; Unused AND the kind chips; the chips AND the query.
- **Folders and chips today:** with a kind chip on, a folder passes only a chip whose kinds are empty or include Folder (the bar has
  none; the Move to… pickers use one); with Unused on and the cache Ready, never (folders are never unused); with Unused on and the
  cache not Ready, every folder passes. **Open: owner** — keep this, or "with any chip on, folders are never hits" (a chip with no kinds
  = every file kind, only a chip naming Folder takes folders; it changes a committed test's expectation).
- A filter badge's colour is its chip's first kind in kind order (Game prefabs: Prefab); a chip with no kinds takes Other's.

### 3.4 Tab state and places

**Fields** (all serialized with the window, 3.10):

| Field | Default | Meaning |
|---|---|---|
| zoom root | `Assets` | NAV-5 |
| history, history index | one place (`Assets`, nothing selected), 0 | Oldest first, at most 50 places; the place at the index is the current one, written when the tab leaves it |
| expanded | empty | Paths of the open folders, also outside the zoom root (NAV-8) |
| selected | empty | Paths, in selection order |
| focused | `""` | The focused path |
| hidden selection | empty | (UITK) NAV-10 |
| scroll | none | (UITK) the current place's anchor |
| query | `""` | |
| chips on | empty | Labels |
| Whole project, Fuzzy, Match case | off | SRCH-3, SRCH-5, SRCH-11 |
| view | Tree | Tree, List or Grid (VIEW-9, VIEW-10). List and Grid rank results flat (FILT-1); IMGUI's Tree \| Flat toggle sets Tree or List and reads List and Grid as Flat |
| Hide third-party | on | FILT-4 |
| Control Unity selection | Off | Off, Browser → Unity, Both ways (INSP-16). On = Browser → Unity or Both ways: INSP-1/2's Follow Selection; IMGUI's Follow Selection toggle sets Off or Browser → Unity and reads Both ways as on |

A tab serialized with the older Flat and Follow Selection flags comes back with view Tree and Control Unity selection Off: the old flags
are not read (8).

A **place** = zoom root, selected paths, anchor. An **anchor** = section (None 0, Pinned 1, Recent 2, ZoomRoot 4; None = no anchor),
path, distance in pixels from the view's top to the row's top (Dy).

**Steps** (pure data, no asset access):
- *History step*: the current place is written into its slot (zoom root, a copy of the selection, the anchor), every forward place
  dropped, a new current place appended, the oldest dropped past 50. The new place starts with no anchor and no hidden selection.
- *Zoom(folder)*: nothing when it is the zoom root; else a history step and the zoom root set. The selection stays.
- *Back / Forward*: the current place written, the index moved, that place's zoom root, selection (a copy) and anchor taken, the hidden
  selection dropped. Nothing at either end. The focused path is not part of a place: the window picks one (per window, 5.1).
- *Reveal(path)*: nothing when the selection is that path alone; else a history step, then *Select(path)*.
- *Select(path)*: the selection = the path alone (`""` = nothing), focused = it, the hidden selection dropped. No step.
- *Zoom out to show(path, step?)*: the zoom root's parents are tried upwards (up to `Assets`) until one is or holds the path; when that
  is another folder it becomes the zoom root, with a history step when asked.
- *Zoom to the folder of(path, step?)*: (UITK, a reveal in List or Grid with the Folders column off, NAV-13) the folder the path is in
  becomes the zoom root, with a history step when asked; nothing when it is the zoom root already, or for `Assets`.
- *Stand in(path)*: (UITK) the selection is remembered as the hidden selection unless one is already; the selection = the path alone
  (`""` = nothing), focused = it.
- *Leave search(keep chips, into folder?)*: the query cleared, the chips too unless kept; a hidden selection becomes the selection again
  with its first path focused; then the zoom root widens to show the first selected path, or with into folder (UITK List and Grid with
  the Folders column off, NAV-13) becomes that path's folder (zoom to the folder of), as a history step (when it moves).
- *Remap(from, to; to = none for a delete)*: the selection, the hidden selection, the focused path, the expanded folders, the zoom
  root, the current anchor and every history place's zoom root, selection and anchor follow: a path equal to `from` or inside it
  (case ignored) becomes `to` + the rest; with a delete it leaves the list (focused becomes `""`, an anchor becomes none). A deleted
  zoom root becomes the folder the deleted path was in (`Assets` for a top-level one): a zoom root deep inside a deleted folder jumps to
  that folder's parent.
- *Drop unknown chips(chip bar)*: the stored chip labels the chip bar does not have leave the tab (FILT-5).
- *Searching* and *shows results* as in the glossary.

### 3.5 Search input and output

**Input:** query text, Fuzzy, Match case, scope root (a path; one the catalogue lacks = `Assets`), the chips that are on (in chip bar
order, looked up by the tab's labels), Hide third-party, Flat (the tab's view is List or Grid, 3.4).

**Output** (owned by the caller and reused, PERF-9): rows; highlight runs; the usages cache's state and progress at the run; hits and
hit folders; the best row (−1 = none); whether the Unused chip was on; per entry a count (`matches`, below).

A **row**: entry (a chain row's last folder), depth (0 = a child of the scope root; always 0 in the flat list), label (the name, or the
chain "A / B / C"), where the entry's own name starts in the label, its highlight runs (start and length within the name), score (−1 for
a folder shown only because a hit is inside it).

**Score** (SRCH-4 to SRCH-6): `tier << 20 | (255 − min(name length, 255)) << 10 | (1023 − min(full path length, 1023))`, −1 = no
match. Higher is better. Tiers:

| Value | Tier | Met by |
|---|---|---|
| 0 | Any | a blank query, or a Fuzzy `a/` query with an empty name part |
| 1 | Path, ending in the folders | a `/` query without Fuzzy whose match ends before the name |
| 2 | Path, ending in the name | a `/` query without Fuzzy whose match ends inside the name |
| 3 | Unity fuzzy | Fuzzy only, not with Match case |
| 4 | Initials | Fuzzy only |
| 5 | Substring | |
| 6 | Word start | |
| 7 | Prefix | |
| 8 | Exact | |

One search only meets the tiers of its kind of query. Order of equal scores: label (ordinal, case ignored), then tree order.

**Run** fills: the hits (entries below the scope root, Hide third-party honoured, passing the chips, score ≥ 0); hits = their count;
hit folders = how many distinct folders they are directly in; `matches[e]` = the hits at or below entry e, up to and including the
scope root (0 elsewhere). Flat: the rows are the hits sorted by score as above, best = row 0. Tree: FILT-1's rows in tree order; best =
the first row in row order with the highest score.

**Chip filter pass** (FILT-5): `matches[e]` = the files at or below e that pass the chips (a passing file counts 1 for itself), over the
whole catalogue, with Hide third-party's subtrees counting 0 unless the scope root is inside one (FILT-4); hits = the passing files
below the scope root, hit folders = their distinct folders. With no chip it counts every file: the Folders column's counts outside a
search (NAV-13), worked out by the controller once per catalogue version and Hide third-party setting.

**Badge counts** (LAYOUT-3): per chip of the bar, the files below the scope root (Hide third-party honoured) that the query matches and
that chip alone passes (an Unused chip that is on, with the cache Ready, narrows every chip's count; the Unused chip's own count = the
unused ones); files = the files the query matches; files shown = of those, the ones the chips that are on pass. Flat is not read.

**Rail rows** (NAV-3): the pinned paths, then the recent ones, each the catalogue has; with a chip filter only folders and the files it
keeps. Each row: section (Pinned or Recent), entry, and the dimmed folder text: the parent folder's path from the zoom root's own name
on when the parent is the zoom root or inside it (zoom root `…/Prefabs`, file in `…/Prefabs/Buildings` → `Prefabs/Buildings`; file in
the zoom root → `Prefabs`); else the parent's full path; with zoom root `Assets` always the full path; `""` for `Assets` itself.

**Listings** (the Folders column, NAV-13; the IMGUI tree's rows; the UITK List view, VIEW-10): the folders below a folder in tree order, and a folder's direct children in tree order (with a chip filter only
the files it keeps and the folders with a kept file below), both without Hide third-party's subtrees.

### 3.6 Pane data

What the controller describes for one entry, into a holder the window keeps:
- Always: the entry index and a copy of the entry; its markers (INFO-3).
- A file: its LFS state (Pending, Yes, No, Unknown; asking queues it, LFS-2) and, when Yes, its rule (LFS-1); its usages (3.7); its uses
  (INFO-1).
- A folder: its **folder summary** over its subtree, Hide third-party honoured: files per kind, files, folders, bytes, files in config,
  and the LFS count over its files (LFS answers asked for every file not answered yet, LFS-4). The summary (all but the LFS count) is
  kept per folder path and Hide third-party setting, for one catalogue version, and shared by all windows.

### 3.7 The usages answer

| Field | Values |
|---|---|
| source | None (Unity Search cannot answer: no dependency index), Cache, Unity Search |
| status | Ready, Pending (a Unity Search query runs; the answer lands later and the usages version moves), NoDependencyIndex |
| cache state, progress | The cache's state and build progress at the ask (for the note "cache building 40%") |
| indexing | Pending while Unity Search's index is not ready (`SearchService.IsIndexReady(null)` false) |
| users | Entry indices of the assets whose file or `.meta` mentions the asset, tree order; a user path the catalogue lacks is left out |

Two answers are the same when source, status, indexing and users match (cache state and progress not compared). Note texts per window:
INFO-1 and 5.3 / 5.4.

### 3.8 The Darkie data provider

- **Contract:** one method that fills a holder: assets by guid (sub path below the loader root without extension, in config), the
  loader root folder (null = none), and Darkie's chips. Called on the main thread once per catalogue build: the controller's first
  synchronous build, the main-thread half of every background rebuild, and the synchronous fallback of a reported move (OPS-13).
  The holder is the build's alone once filled.
- **Darkie's implementation** (in Darkie's editor assembly, a service of its editor container): every editor asset of the asset loader's
  editor cache becomes an asset entry (its guid, its sub path); in config = the editor asset loader holds that guid among the editor
  assets the configuration's asset references resolve to (the loader builds that set when it builds its repository from the
  configuration). The loader root = the asset path of the editor cache config's root asset folder; when it is set, the provider adds the
  Game prefabs chip (3.3).
- **A provider that throws:** nothing in the package catches it. In the controller's creation the creation fails (the window keeps
  saying "Editor services not ready" and the exception reaches Unity's log each time the window asks); in an editor update the update
  stops after the usages and LFS polls, the dirty mark is spent, and the old catalogue stays until the next change; in a reported
  move's fallback rebuild the exception leaves the import callback after Unity made the change.

### 3.9 Change counters

The parts never call a window; each moves a counter and the windows compare (PERF and 5.2).

| Counter | Moves on | Read by |
|---|---|---|
| catalogue version | a rebuild swapped in; each batch of moves Unity reports and each delete call, followed in place (once per batch or call) | rows and indices (stale after a move), pane, Folders counts, folder summaries |
| usages version | a build starts; a build ends (taken over or failed); each whole percent of a build's progress; asking the importer files done (Ready or Stale); a re-read landed; queued deletes and moves applied; turning Stale; a Unity Search answer landed; Unity Search answers cleared (only when there were any) | Unused chip results, the progress texts, the pane's Used by |
| LFS version | a git batch landed; every clear | the pane's LFS pills |
| settings version | a written change of the pins or recents | the rail, the pane's Pin button (UITK) |
| moves version | each move Unity reports inside `Assets` (OPS-15): it is the count of the controller's moves log, which keeps every such move since the controller's creation, in order. A version, not the last batch: the browser's own move of several assets arrives as one batch per asset, all before the window looks | each window: its tab (UITK: and the Contents folder) remaps with the moves after the count it read last, before it reads them against the catalogue |
| navigate to version | each navigate to request (NAV-14), its path kept with it | each UITK window: the window focused last reveals the path, or the first to update while none is set; the others note the count. A window that connects notes the count unless none was connected (then the request is for it) |

### 3.10 Persisted data

**Usages cache file** `Library/MultiBrowserUsages.bin`, little-endian, written with .NET's `BinaryWriter` defaults:

| Bytes | Content |
|---|---|
| 4 | int32 magic `0x5355424D` (bytes `4D 42 55 53`) |
| 4 | int32 format, 2 |
| 4 | int32 record count |
| per record | string path (7-bit encoded length of its UTF-8 bytes, then the bytes), int64 file size, int64 file last-write ticks (UTC, 100 ns since 0001-01-01), int64 `.meta` size, int64 `.meta` ticks, int32 guid count, then per guid uint64 high, uint64 low |

- A guid's 32 hex digits: high = the first 16 read as one hexadecimal number, low = the last 16.
- Records: every file under `Assets` (not a `.meta`) that had a `.meta` next to it when read, with its distinct mentioned guids except
  its own (INFO-4), in no defined order. Importer dependencies are not saved (10).
- Read: another magic or format, a count below 0 or above 2^22, or a guid count below 0 or above 2^20 → ignored silently; an I/O,
  access or format error (a truncated file) → ignored with the warning `Project Browser: the saved usages cache <path> is unreadable,
  every file is read again: <message>`. Ignored = the build reads everything.
- Written: on a background thread, to `<path>.tmp`, which then replaces the file (or is renamed to it). A failure logs `Project Browser:
  saving the usages cache to <path> failed, the next build reads more files: <message>`. When: right after a build turns Ready, then
  while Ready at most every 10 s after a change, never while a save runs. Disposing the controller does not save (9).

**Pins and recents** (PERS-2): `EditorUserSettings` key `MHGameWork.ProjectBrowser.ProjectBrowserUserPrefs`, value Unity's
`JsonUtility` text `{"Pinned":["Assets/A","Assets/B.prefab"],"Recent":["Assets/C.mat"]}` (no whitespace).

**Serialized with each window** (survives domain reloads and editor restarts; Unity's window serialization):
- Both: the tab state (3.4, every field; the view and Control Unity selection as their values 0, 1, 2 in the order 3.4 lists), Inline
  inspector (on).
- IMGUI: Details shown (on), the pane's width (400), the column header state (widths, visibility, sort column and direction), the sort
  column held while results show.
- UITK: Places shown (on), Folders shown (off), Details on (on), Layout (Auto), the dock shown (Side until the first layout decides),
  the Contents folder (`""`: the zoom root).
- UITK column layouts (PERS-4), four per window (the tree and the list, bottom and side dock; the list serves the List and the flat
  list): per column its name, width and visibility, and the first sort column with its direction (`""` = none). Written on a user
  resize, a visibility toggle in the header's menu or a sort click; applied by name on the first show and on each dock change, the
  stretching column's width excepted. A layout never written: the dock's default visibility, the widths and sort stay as they are. The
  list's Path column shows for results only, whatever the layout says.
- Not kept: the IMGUI tree's scroll and its fold state per row (its view state is rebuilt), the pane's section folds and scroll, an
  open name field, the Move to… picker.

## 4. Requirements

### 4.1 Search

- **SRCH-1** One search box per window. Results are ranked and every result shows its path (the search tree shows its folders, the
  flat list a Path column). Owner: "fuzzy as toggle/option, default off, non fuzzy behaviour = substring match if contains / then
  path match".
- **SRCH-3** Scope: the zoom root (default, the toggle labelled with its name) or Whole project (= `Assets`). The scope root is the zoom
  root, or `Assets` while results show with Whole project on; the chip filter always runs below the zoom root (Whole project does not
  apply to it). A scope root the catalogue lacks searches all of `Assets`. Packages are not searched. The scope root itself is never a
  result.
- **SRCH-4** Default matching (Fuzzy off), case-insensitive unless Match case is on (SRCH-11):
  - The query is trimmed. A blank query matches every entry alike (tier Any).
  - Quotes around the whole query (2+ characters, `"` first and last) are dropped: the rest is the text. A quoted text holding `/`
    still takes the `/` rule below.
  - Without `/`: a substring of the name's stem, the name without its extension (the text from its last `.`). A folder's name is all
    stem, and so is a name whose only dot is its first character. The first occurrence that starts a word wins, else the first
    occurrence. Tiers: Exact (at 0, as long as the name or the stem), Prefix (at 0), Word start (later, at a word start), Substring.
    A word start is SRCH-5's.
  - The extension takes no part: `prefab` does not hit every `*.prefab` (it hits the folder `Prefabs` and `PrefabBaseTool.cs`),
    `.terrainlayer` and `.prefab` hit nothing.
  - With `/`: a substring of the path from after `Assets/`, ending at the latest at the end of the stem. The occurrence that ends
    latest counts: one ending inside the name is tier Path-in-name (2, its part inside the name highlighted), one ending in the folders
    tier Path-in-folders (1). `buildings/barr` hits `…/Buildings/Barracks.prefab`; `pref/barr` hits nothing (not contiguous); `s/barr`
    also hits `Fence.prefab` (in `Barricades/`), ranked last.
  - No initials, no Unity fuzzy matcher, no segment matching. The Move to… pickers always use this matching, case-insensitive.
- **SRCH-5** Fuzzy (a per-tab toggle, off by default) matches on the name with its extension:
  - Tiers, best first: Exact (at 0, as long as the name or the stem), Prefix, Word start, Substring, Initials, then Unity's
    `FuzzySearch.FuzzyMatch` below all (not with Match case, SRCH-11).
  - Word start: the first character, a character after `_` `-` `.` or a space, a capital after a letter (each capital of a run counts,
    so `test` hits `PB[Test].cs` as a word start and `pbt` hits `PBTest`).
  - Initials: the query's characters are looked for in order, each on the next word start that has it; word starts that do not match
    are skipped (`pbt` → `[P]refab[B]ase[T]ool.cs` and `[PBT]est.cs`). All characters found = a hit.
  - `a/b`: `b` (the name part, after the last `/`) matches the name; each part before it, trimmed (empty parts skipped), is a substring
    of one folder segment of the path, each in a later segment than the one before; `Assets` is a segment (`ass/x` passes every path's
    folder test). An empty name part (`pref/`) matches every entry whose folders pass, at tier Any. `pref/barr` hits the Barracks files
    under `Prefabs/`; `barric/pref` hits `Fence.prefab`.
  - Quoted: only the four substring tiers, `/` is a plain character (`"bt"` hits only `P[BT]est.cs`; `"RACKS."` hits `Bar[racks.]prefab`,
    which the default matching does not).
  - Unity's matcher can report a position twice (`turret` in `ServiceAttributeRegistration_BuildTemplate.cs`: 8, 13, 16, 16, 17, 34):
    positions are sorted and taken once, so highlight runs never overlap.
- **SRCH-6** Ranking. Score = `tier << 20 | (255 − min(name length, 255)) << 10 | (1023 − min(full path length, 1023))`, tier values
  in 3.5; −1 = no match; a folder shown only because a hit is inside it scores −1. So: tier first; within a tier the shorter name, then
  the shorter path (the whole path, `Assets/` included); equal scores by label (ordinal, case ignored), then tree order. The flat list
  shows this order; the search tree keeps tree order and uses the score only for its best hit.
- **SRCH-7** Highlight: the matched characters of the name, bold, `#f0b44c`. With a `/` query only the part of the match inside the
  name. A chain row's highlight sits on its last folder's name.
- **SRCH-8** A folder is a hit by its own name. A matching folder shows without its non-matching children (`spear` → one row
  `Source / [Spear]Hat`).
- **SRCH-9** Footer while searching: `N hits in M folders` (`1 hit`, `1 folder` singular; M = distinct folders the hits are directly
  in; for the chip filter N = the passing files below the zoom root). Tab title `Search: <query, trimmed>`, or the chip labels joined
  with `, ` when the query is blank (UITK adds ` · UITK`).
- **SRCH-10** Every change runs the whole search again (2-5 ms over the project, measured): no incremental filtering.
- **SRCH-11** Match case (owner: "add search bar button for case sensitive/insensitive search"): a per-tab toggle, off by default; an
  `Aa` toggle in each window's search controls and Alt+C. On, every tier that compares text compares ordinally with case: exact, prefix,
  word start, substring, the `/` path rule, a quoted query, Fuzzy's folder segments and initials (`Tower` hits `Tower.prefab`,
  `TowerTargeting.cs`, `WatchTower.cs`, not `Sentrytower.asset`; `TOWER` hits nothing; `"Barr"` misses `Unbarred.prefab`; Fuzzy `PBT`
  hits `PBTest.cs` and `PrefabBaseTool.cs`, `pbt` nothing). Unity's `FuzzySearch.FuzzyMatch` does not run: it has no case mode. Word
  starts (capitals) are unchanged; the highlight is the matched characters as before. The filter badges' counts follow it; the Move to…
  pickers do not (SRCH-4). Like Fuzzy, Whole project, the view and Hide third-party it lives in the tab state, and a window holds one tab.
  **Open: owner** — the wording: call these toggles per tab (as stored), or per window (as a user sees them).

### 4.2 Filters and the results view

- **FILT-1** Results show as a search tree by default (Workflowy style): every hit and its folders up to the scope root, all open, in
  tree order (folders first). A folder that is no hit and holds exactly one shown entry, itself a folder, joins it into one chain row,
  down the chain (`Source / SpearHat`, `UI / Buttons`). The tab's view (3.4) decides: Tree shows the search tree; List and Grid (in
  IMGUI Flat, its Tree | Flat toggle per tab setting Tree or List; in UITK the status bar's view switch, VIEW-9, VIEW-10) a flat list
  of the hits (files and folders) with a Path column (the parent folder's path), best score first until a column header is clicked,
  then by that column (per window, 5.1). The search tree starts fully open on every show; collapsing rows is
  per window (5.1) and never kept.
- **FILT-2** Chips (3.3), in the chip bar's order: Textures · Materials · Models · Prefabs · Game prefabs · Scenes · Configs · Audio ·
  Animations · Unused.
  - The built-in chips come from code; Darkie's from the provider, placed as 3.3 says. Unused is always last.
  - Game prefabs = prefabs under the loader root (`Assets/Source/SpearHat/Prefabs/`).
  - Several kind chips on = OR; with the query = AND. Chips with a blank query filter the normal tree (FILT-5).
  - A tab keeps its chips that are on by label.
  - Folders as hits while a chip is on: 3.3, **Open: owner**.
- **FILT-3** The Unused chip ANDs with the kind chips (Unused + Textures = unused textures). It filters only while the usages cache is
  Ready (INFO-5); before that it filters nothing (folders the query matches are hits too, 3.3), shows the build progress (per window,
  5.1), and the list fills in once the cache is ready.
- **FILT-4** "Hide third-party": per tab, on by default. Hides the entries directly in `Assets` whose name starts with `ThirdParty`
  (case ignored), with their subtrees, below the scope root: in the normal tree and its chip filter, the search, the Move to… pickers,
  the footer count, the Folders column's counts and a folder's summary counts. A scope root inside such a subtree (a pinned third-party
  folder clicked) shows its contents everywhere: the user zoomed there on purpose (audit: the chip filter cleared a third-party zoom
  root's contents while the search showed them).
- **FILT-5** Chips without a query are no search: the normal tree stays, with its own expand state (and in IMGUI its header sort), and
  hides the files the chips miss and the folders with no passing file anywhere below them; the rail keeps its folders and the files
  that pass (NAV-3). The footer says `N hits in M folders` (the passing files below the zoom root, the folders they are in) and the tab
  title is SRCH-9's. Typing text still expands to every result (FILT-1); a flat view (Flat) still lists the matches. A tab drops the stored chips the
  chip bar does not have (a removed or renamed chip) when its window shows it, before anything asks whether it searches: such a label
  never makes a search, a `Search:` title, a hits footer, a stand-in or an Esc stop (audit: a stale label made the tab search with no
  chip on). IMGUI also drops them at the start of its action drain, which can run on a swapped catalogue before the tree shows it (test:
  a stale label with Flat on cost the header its sort for one update, and the next counted as leaving a search: a reveal and a widened
  zoom with a history step).

### 4.3 Navigation, zoom and tabs

- **NAV-5** Zoom (Workflowy): the zoom root's children are the tree's top rows. The breadcrumb shows the zoom root's path (segments
  split by `›`, the current one bold); a click on another segment zooms out to it. Enter on a folder zooms into it (in IMGUI also a
  double-click; UITK: NAV-12); so do Alt+., the folder summary's "Zoom in  Alt+." button and (UITK) the row menu's Zoom in, whose Zoom
  out is Alt+, (OPS-5). Alt+, zooms out one level (nothing at `Assets`), Ctrl+' to `Assets`. Zooming to the current zoom root does
  nothing (no history step). What a zoom selects and whether it ends the query: per window (5.1). **Open: owner** — every zoom keeps the
  query (the search re-scoped), or a zoom ends the query (the chips stay). A zoom
  root that no longer exists falls back per window: IMGUI to `Assets`, UITK to its nearest existing ancestor folder. **Open: owner** —
  one rule for both (they share the tab state): `Assets`, or the nearest existing ancestor.
- **NAV-1** Back / forward over places, at most 50 (the oldest drop). A zoom, a reveal (NAV-6), a move's or copy's selection where it
  reveals (OPS-8, OPS-9), and leaving a search that moves the zoom root each add a history step; a new step drops the forward places.
  Every step and every back / forward drops a hidden selection (NAV-10). Back and forward restore the place's zoom root and selection
  (UITK: and its anchor, VIEW-8); the focused path then falls back as INSP-3 says. Keys Alt+Left / Alt+Right and mouse buttons 4 / 5;
  back and forward buttons, disabled at either end.
- **NAV-3** Pinned and Recent, in the rail (LAYOUT-1), not as tree sections.
  - Shared by all windows, per user per project (PERS-2).
  - Recent = the last 20 files opened (Enter / double-click on a file) or edited in the pane's inspector (INSP-9), newest first; a path
    already there moves to the top. Plain clicks do not count; folders never become recent (a folder's Enter zooms).
  - Pin toggling: pins the given paths not pinned yet, appended at the end in their order; when all of them are pinned already, unpins
    them all.
  - A PINNED caption over the pinned rows, then a RECENT caption over the recent rows; both captions show also when their list is empty,
    and they do not fold (the rail scrolls on its own).
  - Each row shows the folder icon or the kind tag, the name, and its folder dimmed as 3.5's rail rows say; in UITK the row's tooltip is
    its path. Paths the catalogue does not have are not shown (they stay stored). With the chip filter on, the rail hides the files it
    misses (folders stay). With a query, or chips in Flat, the rail is not filtered. **Open: owner** — keep the rail unfiltered while
    results show, or filter it by the chips there too.
  - A click on a pinned or recent folder zooms into it (a press that turns into a drag does not). A click on a file selects it alone
    and shows it in the pane; the asset view selects it too where it shows it. Enter / double-click opens as Enter in the list does (a
    folder zooms in). Up / Down move the rail's selection; a folder is then selected, not zoomed into. The rail takes the keys by a click
    on it (no shortcut focuses it). The captions take no selection: a key moves past them, a click on one changes nothing (test: Down
    landed on the UITK rail's captions).
  - A rail row selected is the window's selection: the pane, Ctrl+P and the row menu act on it. In UITK it needs no stand-in (NAV-10)
    while the query or the chips hide it from the asset view. The rail's highlighted row is its own (by section and path) and shows
    as selected only while it is the tab's focused path.
  - The row menu is the list's (OPS-5) on that row alone. Its Rename reveals the asset in the asset view (leaving a search) and opens
    the name field there. Drag out carries the row's asset (OPS-4; UITK: not while a name field is open, 5.4); the rail takes no
    drops.
  - Every move Unity reports (OPS-15: our own rename and move, an undo or redo, Unity's Project window) and our own delete carry pins
    and recents along (a folder's path and everything inside it); a deleted path leaves both lists.
- **NAV-4** Tabs = several window instances (Unity tabs); the menu item opens a new window each time, docked next to an open window of
  the same front end (UITK: the first one floats, 5.4). Each tab keeps its own zoom root, expanded folders, selection, filters,
  history, column widths and Control Unity selection (Follow Selection). Tab title = the zoom root's name with a folder icon, or SRCH-9's
  search title with a search icon (UITK adds ` · UITK`). "Open in new tab" (the row menu; IMGUI also a middle click on a folder row) opens a new window
  zoomed into the folder; which rows offer it and what the new tab takes over: per window (5.1, **Open: owner**: folders only, or files
  too zooming into the file's folder with the file selected).
- **NAV-6** Reveal (a click on a row in Used by or Uses): the asset alone becomes the selection and shows in the pane, the zoom root
  widens until it holds the asset, and the tree opens its folders and scrolls to it (UITK: List and Grid, and the Folders column, as
  NAV-13's reveal says). Reveal and its widening are one history step;
  back returns to the place before. Revealing the current single selection does nothing. While searching: IMGUI keeps the search
  (results stay; the zoom root widens only outside results; chips without a query stay on, so a chip-filtered asset stays hidden in
  the tree); UITK leaves the search first (query and chips cleared). **Open: owner** — keep the search, or leave it.
- **NAV-7** Leaving a search (Esc, KEY-1; the UITK field's ×): the query and the chips clear, the selection stays (a hidden selection
  comes back, its first path focused), the zoom root widens until it holds the first selected asset (a history step when it moves;
  UITK List and Grid with the Folders column off zoom into its folder instead, NAV-13's reveal), the tree opens the selection's folders
  and scrolls to it, and keyboard focus goes back to the list. Emptying the query by editing (UITK
  at once, without the typing delay) ends the search the same way, keeping the chips; focus stays in the search field. The zoom root
  widens only as far as needed, never straight to `Assets`.
- **NAV-9** (UITK) A selection after every change:
  - A zoom selects the zoom root's first row (a stand-in); zooming out by the breadcrumb, Alt+, , the row menu's Zoom out or Ctrl+'
    selects the folder it came from (the old zoom root).
  - With no selection, or a selection that is gone from the disk, the first row of the asset view is selected (in a search's results
    NAV-10's stand-in row).
  - After a delete, the row of the asset view after the last deleted one that stays is selected, else the one before it; rows of
    deleted assets and of anything under a deleted folder do not count. It is chosen while the rows are still there, so it is also the
    scroll anchor of the rebuild after the index refresh.
  - A stand-in is selected without telling Unity: `Selection` does not change.
- **NAV-10** (UITK) A selection the query or the chips hide, or that List or Grid outside results does not hold (they list one level,
  NAV-13), gives way to a stand-in: the flat list's and the Grid's first result, the search tree's best hit, or in the chip-filtered
  normal tree, the List and the Grid the first row or tile after the hidden asset in tree order (else the last). The hidden asset is
  remembered; it is selected again as soon as a rebuild shows it (then revealed), and leaving the search (Esc, an emptied query) brings
  it back and reveals it. A remembered asset gone from the catalogue is dropped. A selection not in the catalogue yet but on disk (just
  created, copied or moved) gets no stand-in: it waits for the next rebuild. No stand-in while the rail or the Folders column shows the
  focused path, nor for the folder this window's creation names in (CRE-2).
- **NAV-11** (UITK) Opening a folder hit (Enter, or a double-click in the flat list) from a search's results zooms into it and ends the
  query (the chips stay), with the folder's first row selected; Enter on the zoom root itself from results only ends the query.
- **NAV-12** (UITK, owner: "doubleclick folder should toggle open not zoom") A double-click on a folder row:
  - in a tree with expanders (the tree, the search tree, the Folders column) opens or closes it, as its foldout does; the Folders
    column's zoom root row stays open. The tree keeps the new expand state in the tab (NAV-8); the search tree's is its own.
  - in List and Grid outside results as NAV-13 says.
  - in the flat list and the Grid's results opens it as Enter does (NAV-11): a flat result shows no tree to open it in.
  - A view tells a double-click from Enter by its last press: a key since then clears it. Enter keeps zooming into a folder everywhere;
    a double-click on a file opens it (INSP-1/2). Zoom stays on Enter, Alt+., the breadcrumb and the row menu.
- **NAV-8** Expanded folders are stored as paths, so they survive catalogue rebuilds, domain reloads and editor restarts; folders
  outside the zoom root keep their state.
- **NAV-13** (UITK, owner: "the purpose is to have a second level zoom") The Folders column is a second-level zoom below the zoom root,
  in both docks (LAYOUT-8: a column beside the views in the bottom dock, a flyout in the side dock), shown or hidden by its own toggle;
  no other setting changes what the views show.
  - The column: a "Folders" header (22 px), rows 22 px: the zoom root as its one top row, always open, and every folder below it
    (folders only, Hide third-party's subtrees left out), open as the tab's open folders (shared with the tree). The Contents folder is
    its selected row, scrolled into view when it changes (the user's scrolling otherwise stays).
  - Each row shows a dimmed count after its name (artboard FinalBottom), none for 0: the files at or below the folder (Hide
    third-party's subtrees left out below the zoom root, FILT-4: zoomed into a third-party folder its folders count their files; the
    chip filter: the files it passes), while results show the hits at or below it, the number that keeps it lit. The counts are the
    whole subtree's, not the direct children's: Buildings 6 holds `_Variants` 2, and while searching `barr` Buildings 4 = its own 2 hits
    and `_Variants`' 2. No walk per row: outside a search the controller counts every folder in one pass once per catalogue version and
    Hide third-party (3.5); in a search the counts are the search's per-entry ones. While searching, a folder without a hit (count 0)
    dims; one that is a hit, or holds one, stays lit (the chip filter likewise by the files it passes).
  - While the column is on, every view (VIEW-9) shows the Contents folder: the tree its subtree (the folder's children are the top
    rows), List and Grid its direct children; in the side dock also while the flyout is closed. While it is off, every view shows the
    zoom root. Hiding and showing it keeps the Contents folder, so showing it again returns there (the rows reveal the selection where
    they hold it). The breadcrumb, the tab title and the search placeholder always name the zoom root.
  - The Contents folder: a folder picked in the column (a click, an arrow, a right-click); on a reveal (a zoom, back / forward, leaving
    the search, a rail rename, a selected new, copied or moved asset, a usage row: NAV-6) the first selected asset's folder; during this
    window's creation the creation's folder; a gone one falls back to its nearest existing folder inside the zoom root, one outside the
    zoom root to the zoom root. It follows every move Unity reports (OPS-15) and is kept with the window, also while the column is off.
  - A folder picked in the column is the selection (the pane shows its folder summary; no stand-in replaces it while the views do not
    show it) and adds no history step; another folder picked scrolls the views to the top (Keep while results show). A click shows at
    once; the arrow keys move the pick and the views follow 120 ms after the last move (INSP-13's settle), so holding an arrow rebuilds no
    view per folder passed. A row of the views selected is the selection; the column keeps its folder selected. A click on the column's
    selected folder while something else is focused takes the selection back. Enter on a folder zooms into it (NAV-5; the flyout closes).
  - Keys: Up / Down move in each list (the views' own); Tab, or Right on a folder that has no subfolders or is open, goes from the column
    to the views (a pick still waiting shows first; a row selected as from the search field, KEY-8); Tab from the views goes back while
    the column is on screen, the Contents folder the selection again (Left stays the tree's own); Right on a closed folder with
    subfolders and Left in the column open, close or go to the parent (the tree's own). The column counts as a list for KEY-7 (F2,
    Alt+., Del, Ctrl+D, Ctrl+X, Ctrl+C, Ctrl+V, Esc, Shift+Tab, Backspace); F2 on its folder reveals it in the views (its parent becomes
    the Contents folder) and opens the name field there. Its row menu is the list's on that folder; drag out carries the folder, and its
    folder rows take drops (OPS-4). A blur to nothing gives focus back to whichever of the two lists had it last (KEY-6).
  - A double-click on a folder: in a tree it opens or closes it (NAV-12); in List and Grid outside results, with the column on, it picks
    that folder there as a click in the column does (the column opens down to it, the views show it from their top, no history step);
    with the column off it zooms into it (a history step, NAV-9's stand-in). Enter zooms in either way (NAV-5).
  - A search runs below the scope root (the zoom root, or `Assets` with Whole project, SRCH-3), not below the Contents folder; its hits
    replace the view's rows (VIEW-10). The chip filter of the tree hides in the Contents folder's subtree what it hides below the zoom
    root.
  - A reveal (NAV-6, NAV-14, INSP-16 Both ways, a rail rename, a selected new, copied or moved asset, leaving a search with Esc, the
    × or an emptied query: NAV-7, of the first selected asset): with the column on, the Contents folder is set to the asset's folder (the
    zoom root widens first when it does not hold it); with the column off, the tree widens the zoom root (NAV-6), List and Grid zoom
    into the asset's folder (one history step, 3.4's zoom to the folder of), so no stand-in takes its place.
  - A creation (CRE-2) names in its folder's view: with the column on, the Contents folder is the creation's folder; with it off, List
    and Grid zoom into that folder (a history step when it is not the zoom root), its naming row at the top of the list. **Open:
    owner** — zoom into the target folder, or name the new asset on a row under the folder's row in the List as it is.
  - A selection the shown List or Grid does not hold (after back / forward, a switch from Tree, a hidden Folders column) gets a
    stand-in as NAV-10 says; only a reveal changes the shown folder.
  - The footer (VIEW-6) names the shown folder: `N items in <shown folder name> · M selected`.
- **NAV-14** (UITK) Navigate to an asset from outside the browser (owner: "click a material in inspector and it will go to it"):
  - Unity's Inspector: a right-click on an object field that holds an asset under `Assets` offers "Show in Project Browser"
    (`EditorApplication.contextualPropertyMenu`, 2.2): the controller subscribes in its constructor and unsubscribes in its dispose, so
    the item exists while a controller lives, no UITK window needed. No item for an empty field, a scene object, an asset outside
    `Assets` (a package's) or several inspected objects with differing values. A sub-asset reveals its file. The inspector header's own
    menu is not covered.
  - The item reveals in the target: the UITK window focused last (a window becomes it when it takes focus, or connects with focus,
    5.2). While none is (none focused since connecting, or the target closed), one open UITK window reveals it, the first to update,
    and becomes the target. With no UITK window connected, the item opens one through its menu item (`Window/Project Browser (UI
    Toolkit)`, 5.4: the first floats) and that window reveals the asset once it has connected; a request no window took lapses when
    the last one closes. Each request is revealed once, in one window (3.9's navigate to version). The asset is revealed as a usage row's is (NAV-6, UITK: out of the search, a
    history step) with NAV-13's reveal (the Folders column on: the Contents folder becomes its folder; off: the tree widens, List and
    Grid zoom into its folder), and the window is focused with the keys in the list.
  - The Locate button in the top row (crosshair icon, tooltip "Reveal Unity's selection here (Alt+F1)", 5.4) and the window key Alt+F1
    (anywhere in the window but a text field) reveal Unity's `Selection.activeObject` in this window, the same way: an asset under
    `Assets`; a prefab instance in a scene (any object of it) reveals the prefab asset of its nearest instance root; anything else
    (nothing selected, another scene object, an asset outside `Assets`) does nothing.
  - A single click on an object field only pings Unity's own Project window (`EditorGUIUtility.PingObject` raises no event), so the
    browser cannot follow it (9); a double-click selects the asset, which the Locate button and Both ways (INSP-16) see.

### 4.4 List and columns

- **VIEW-1** Columns Name (the tree), Status, Type, Modified, Size, and Path (flat list only); the optional Used-by count column is not
  built (10). Which show and which hide: per window (5.1). Folders first in every sort; a column header click sorts the siblings within
  each folder by Name, Type, Size or Modified. Status does not sort. Default sort: Name ascending.
- **VIEW-3** An asset's kind comes from its extension only; nothing is loaded. The table is 3.2.
- **VIEW-4** A file's row starts with its kind tag (2-3 letters on the kind's colour, `#111` text); a folder's with the folder icon
  (Unity's `Folder Icon`). Each front end owns its tag colours; Other's tag per window (5.1).
- **VIEW-5** Folders come first in every sort (test: files and folders mixed in a column sort). UITK flat list of results: 10.
- **VIEW-6** Footer outside a search: `N items in <zoom root name> · M selected` (UITK: the shown folder, NAV-13). N = the entries the
  view lists outside a search (files and folders): the tree everything below that folder, (UITK) List and Grid its direct children
  (artboards of the canvas page Views v3: 11 items in Buildings as a tree, 9 as a list); without Hide third-party's subtrees when it is
  on (test: the count did not change when the toggle did). M = the tab's
  selection, also assets selected from the rail or outside the zoom root (test: a rail selection counted 0). IMGUI writes `1 item`;
  UITK always `items`.
- **VIEW-7** Size: `bytes < 1024` → `<n> B`; `< 1024²` → `<n / 1024, rounded down> KB`; `< 1024³` → `<n / 1024²> MB`, else `<n /
  1024³> GB`, MB and GB with .NET's `0.0` format in the current culture (one decimal, rounded; the culture's decimal separator); empty for
  folders. Modified: the file's last write time, local: IMGUI `dd MMM HH:mm` in the current culture; UITK `dd MMM HH:mm` this year, `dd
  MMM yyyy` before, English month names (invariant culture). Empty when the file had no date.
- **VIEW-8** (UITK) Every rebuild of the rows says what the scroll position does:
  - Keep: the anchor row keeps its place on screen. The anchor = the selected row when it is on screen, else the top row (the naming
    row has no path: the row below it stands in), stored as its path and distance below the view's top. In the Grid a row is a row of
    tiles: the anchor is the first selected tile while its row is on screen, else the top row's first tile (the naming tile: the next
    one), with its row's distance; a new number of tiles a row (a width or tile size change) puts that tile's row back. Used when the
    place does not change (toggles, chips, a selection change, a rail selection, a rename starting, a clipboard change, the tile size).
    Pins and recents change only the rail, never the asset view's rows.
  - Top: scroll to 0, then the selected row centred when it is off screen (a zoom, a new query, Show unused, another folder picked in
    the Folders column outside results).
  - Reveal: as Keep, then the selected row centred when it is off screen (also the Folders toggle, whose rows show another folder, and
    a view switch).
  - Restore: the current history place's anchor; without one, or when its row is gone, as Reveal (back / forward, a reopened window, a
    domain reload, the rebuild after a catalogue swap, a dock change).
  - Every history place carries its anchor; the current place's follows the view as it scrolls or its selection moves, only while the
    rows match the catalogue, so the rebuild after a catalogue swap (a background one, or a reported move and the window's own delete,
    which change it at once) restores it. A rename, move or delete carries the anchors' paths along; a deleted anchor row is none.
  - A layout pass that shrinks the scroll range under the offset clamps it; that is no scroll of the user's, so the anchor from before
    stays, and a dock change restores it.
  - A dock change's scroll waits for the new dock's layout: until the shown view's viewport differs from the one it had at the change,
    the anchor is not applied and neither layout nor a selection change stores another (test: Prefabs with Buildings open, 41 rows,
    scrolled to 66 at 1300x480 bottom dock, resized to 800x1000 in one step: the first pass at the new size, still the bottom dock,
    clamped to 0, the restore applied in that viewport and stored the top row as the anchor, and the side dock showed the top).
  - A view shown for the first time has no height yet: the scroll waits for its first layout.
  - "Centred": offset = (row + 0.5) × row height − viewport height / 2, clamped to the scroll range.
- **INFO-3** Status column: one tinted icon per marker, with its tooltip, asked per visible row (a lookup, no work). Only one marker
  exists: "Asset loader · <sub path>" (teal, icon `Linked`, tooltip "Used by the configuration through the asset loader") on files in
  config. UITK's icon tooltip adds " · <sub path>" (the icon is the only place in the row that names it); IMGUI's has no sub path. No
  folder roll-up.
- **VIEW-9** (UITK) Three views of the shown folder (NAV-13), part of the tab state (VIEW-10; default Tree): Tree (the shown folder's tree), List
  (VIEW-10) and Grid (VIEW-11). The switch is three icon buttons at the left of the status bar under the views (the
  footer, VIEW-6), the current one highlighted (tooltips "Tree view (Alt+1)", "List view (Alt+2)", "Grid view (Alt+3)"); Alt+1 / 2 / 3
  switch from anywhere in the window but a text field (the search field included). Switching keeps the selection and reveals it (VIEW-8;
  the tree opens its folders, also of a selection a List or Grid stand-in hid); the shown folder stays.
- **VIEW-10** (UITK, owner) The view decides how search results show; there is no Tree | Flat toggle and no Alt+L:
  - Tree: the search tree (FILT-1). List: the flat list with its Path column. Grid: the hits as tiles, ranked as the flat list.
  - List: the shown folder's direct children (3.5's listing), folders first, with the tree's columns and sorts (folders first, then the
    column's key) and no expanders; Name stretches, no Path column. A chip on in List shows results, so the chip filter (FILT-5) never
    applies to it.
  - Shows results (glossary): the query is not blank, or a chip is on in List or Grid; there the chips list every passing file below
    the scope root.
  - The tab state holds the view (Tree, List, Grid; 3.4) in place of a Flat flag, shared by both windows: the IMGUI window's Tree | Flat
    toggle sets Tree or List and reads List and Grid as Flat. The search's Flat is the view being List or Grid.
  - The List does what the tree does: click, Shift and Ctrl selection, Enter (a folder zooms in, NAV-5), the double-click of NAV-13, F2's
    name field, the row menu, drag out, drop-on (OPS-4: a folder row = that folder, a file row or empty space = the shown folder;
    results refuse, as the flat list does), Ctrl copy, the keys of KEY-7 and VIEW-8's scroll policy. A pending creation in the shown
    folder is its first row.
- **VIEW-11** (UITK) Grid view (owner: "Grid view: show in grid the current zoomed folder"; VIEW-2 stays retired):
  - Tiles: the shown folder's direct children (3.5's listing: folders first, then tree order; no column sort), or the results ranked as
    the flat list ranks them. A virtualized list whose rows hold as many tiles as the view's width does (less 13 px for a scrollbar, so
    one that comes and goes changes nothing), cut again when the width or the tile size changes (PERF-1).
  - A tile: a square preview, the name under it on one ellipsized line (results: its matched characters highlighted, and the folder
    dimmed on a second line: its path below the zoom root, the zoom root's name for a hit right in it, the full path outside it); the
    kind tag in the preview's lower-left corner over an image, in its middle without one; the asset loader dot (the marker's colour and
    tooltip) in its upper right; tooltip the path. Selected and cut tiles as 5.4 says.
  - Tile size = the preview's side, 48 to 160 px (default 96): a slider at the status bar's right while Grid shows (tooltip "Tile size
    (Ctrl+wheel)", no keyboard focus), and Ctrl+mouse wheel over the grid (8 px a notch; the grid does not scroll then); stored with the
    window. A change shows the tab again (Keep).
  - Previews: Unity's asset preview for textures, materials, prefabs and models only (by kind), loaded for the tiles the list binds and
    polled every 100 ms until it arrives or Unity stops loading it, the mini thumbnail until then (as INSP-6); folders show the folder
    icon, every other kind its kind tag, so no other asset loads for the grid. The preview cache (`AssetPreview.SetPreviewTextureCacheSize`,
    the shared client, 2.2) holds the visible tiles and a row above and below them; it only grows.
  - Selection: a click selects the tile alone, Shift+click the range (in tile order) from the last plain click or key move, Ctrl+click
    adds or removes it; a plain press on a tile of a bigger selection selects it alone at its release, so the selection can be dragged.
    Keys: Up / Down a row (Down into a shorter last row: its last tile), Left / Right a tile, Home / End the first / last tile, PageUp /
    PageDown a page of rows, Shift extending from the last plain move; the tile's row scrolls into view. Enter opens as in the List (a
    folder zooms in, NAV-5); a double-click on a folder outside results shows it (NAV-13), on a file or among results it opens.
  - As the rows: the row menu (a right-click on a tile; one outside the selection is selected first; none on empty space), F2's name
    field under the tile's preview, drag out of the selection (OPS-4), drag in (OPS-16), Ctrl copy, the keys of KEY-7, NAV-10's
    stand-ins and VIEW-8's scroll policy with a tile's row as the anchor row.
  - A pending creation (CRE-2) shows as a naming tile first in its folder, its name field under the preview (the folder icon or its
    extension's kind tag); it takes no selection, drop, drag or menu.

### 4.5 Keys

- **KEY-1** Workflowy key map (owner); the exact table per window, with focus contexts, is in 5.3 and 5.4:

  | Key | Does |
  |---|---|
  | Up / Down, Shift / Ctrl + click or arrows | move, multi-select (the list's built-ins) |
  | Right / Left | open / close, or go to the parent (built-in) |
  | Ctrl+Down / Ctrl+Up | open / close every folder among the focused row's siblings (the shown children of its folder, the row's own included; in IMGUI search results every folder row) |
  | Ctrl+Space | open / close the selected folder |
  | Alt+. / Alt+, | zoom into the selected folder / out one level (nothing at `Assets`) |
  | Ctrl+' | zoom to `Assets` |
  | Ctrl+K | focus the search field |
  | Esc | leave the search, keeping the selection (NAV-7) |
  | Alt+Ctrl+M | Move to… for the selection |
  | Alt+C | Match case on / off (SRCH-11), from the search field or outside any other text field |
  | Alt+Left / Alt+Right, mouse 4 / 5 | back / forward |
  | Alt+1 / Alt+2 / Alt+3 (UITK) | the Tree / List / Grid view (VIEW-9), outside any text field |
  | Enter, double-click | open a file, zoom into a folder; in UITK a double-click on a folder opens or closes it in a tree (NAV-12), in List and Grid shows it (NAV-13) |
  | F2 | rename |
  | Del | delete (with a confirm) |
  | Ctrl+D | duplicate |
  | Ctrl+X, Ctrl+C (UITK) | cut, copy the selection (OPS-14) |
  | Ctrl+V (UITK) | paste into the selected folder, the selected file's folder, or the shown folder (OPS-14) |
  | Esc (UITK, in a list, no search) | cancel a cut (OPS-14) |
  | Ctrl+P | pin the selection, or unpin it when all of it is pinned |
  | Up / Down, Enter (in the rail, after a click on it) | move the rail's selection, open its row (NAV-3) |
  | Esc, Tab (in the rail) | back to the list (closing the flyout) |
  | Tab, Right (UITK, the Folders column on screen) | between the Folders column and the asset view (NAV-13) |

  No key focuses the rail (owner): a click gives it the keys.
- **KEY-2** Keys are decided in one place per window, before the tree, the rail, the search field and the pane see the event. A focused
  text field keeps its keys, all but Esc (and the keys each window's table lets through: UITK's search field KEY-8's keys and the
  search toggles' Alt keys, LAYOUT-2; IMGUI the Alt keys of its step 1); an open name field keeps Esc too. In UITK the window takes the
  name field's Enter and Esc before the field does, so the first press ends the edit (Enter accepts, Esc cancels), and takes them whole
  (KEY-8): the list that gets focus back opens nothing (test: the first Enter only left the field's edit mode, and the Enter that
  committed also opened the renamed asset).
- **KEY-3** Ctrl+K and Ctrl+P (UITK also Ctrl+I) are shortcuts bound to the window type, so they win over Unity's global Ctrl+K
  (Search) and Ctrl+P (Play) while the window has focus, also from a text field.
- **KEY-4** Del, Ctrl+D and F2 arrive as Unity's Edit menu commands (`Delete` or `SoftDelete`, `Duplicate`, `Rename`) to the focused
  window. The window validates them, so the Edit menu items are enabled, and runs them on the selection. In UITK Ctrl+X, Ctrl+C and
  Ctrl+V arrive the same way (`Cut`, `Copy`, `Paste`), so the Edit menu and the keys agree; Paste validates only when the clipboard's
  assets may go into its target folder (OPS-14).
- **KEY-5** F2 (or the menu's Rename) is the only way to rename: no rename on a slow second click.
- **KEY-6** (UITK) Buttons, filter badges and toggles never take keyboard focus (top bar, filter bar, pane buttons, the rail's strip):
  the keys stay with the list or the search field. A click on a search toggle, a filter badge or Clear while the search field has focus
  leaves focus there, so typing goes on. Any other blur to nothing (a click on chrome, a rebuild that hides or removes the focused
  element such as the pane's inspector of the asset just left) hands focus to the list that had it last (the Folders column while it is
  on screen, else the asset view) a tick later, unless something took it meanwhile; a running name edit then ends, accepted. A window losing focus
  ends a running name edit, accepted, and is otherwise left alone. A window that opens or reloads with keyboard focus starts with focus
  in the asset view.
- **KEY-7** (UITK) View keys act only with focus in the asset view or the Folders column, never from the rail or the pane's inspector:
  F2, Alt+., the tree keys, Esc's cancel of a cut, and the Edit menu's Delete / Duplicate / Rename / Cut / Copy / Paste commands
  (elsewhere they stay with the focused element: a text field, an object field Del clears). From a list the window answers those
  commands itself, valid or not: a refused one is not offered to anything else, so its Edit menu item stays greyed (test: with a file
  selected and the inline inspector shown, Edit › Paste was enabled by the pane's inspector although the window refused it). Esc
  reaching a list as a cancel never clears its selection; Esc inside the pane's inspector stays with the inspector.
- **KEY-8** (UITK) The search field and the results work as one by keyboard:
  - From the search field: Down, PageDown and PageUp go to the shown list with a row selected (a search still waiting for its delay
    runs now; with no selected row the best hit is selected as a click would, else the first row; the row is centred when off screen).
    Up does nothing. Enter opens the selected rows (or the best hit) as Enter in the list does (a zoom gives focus to the list). Tab
    goes to the list. Esc leaves the search, or with no search goes to the list.
  - From the list: Shift+Tab goes to the search field; Backspace deletes the query's last character in the search field, which takes
    focus with the caret at the end (nothing when the query is empty).
  - A key the window takes is taken whole: its character half and its navigation event reach no one.
  - No type-to-search, in both windows: typed letters stay with Unity (its tool shortcuts W, E, R take them before the window sees
    them).

### 4.6 Detail pane

- **INSP-1/2** A click shows the asset in the browser's detail pane and leaves Unity's `Selection` alone; multi-select works.
  Double-click (UITK: on a file, NAV-12) / Enter = open: per window (**Open: owner** — IMGUI: Unity's `AssetDatabase.OpenAsset`
  (prefab stage, scene, script in the IDE), an asset without an open action selected in Unity's Inspector instead; UITK: the same,
  but configs, materials and textures always go to the Inspector). Either way the file goes to the top of Recent. A per-tab "Follow
  Selection" toggle (the tab's Control Unity selection on, 3.4) makes a selection also set Unity's `Selection`, as Unity's Project
  window does; what it hands over and when: per
  window (5.1, **Open: owner** — every selection change, or only the list's clicks and key moves).
- **INSP-3** The pane shows the focused path, settled in UITK (INSP-13). When it leaves the selection (a history step, a move, a
  deselect), another selected path takes over; with nothing selected the pane shows the zoom root's folder summary (UITK: the shown
  folder's, what the views show, NAV-13). Which selected path
  is focused: IMGUI the last clicked row (fallback: the last selected), UITK the first selected row (fallback: the first selected).
  **Open: owner** — last clicked, or first selected. It decides the pane, Find references, Show in Explorer, Open in new tab and the
  Create target.
- **INSP-4** Header: the kind tag (or the folder icon), the name (15 px, bold, `#f0f0f0`), the path as selectable dimmed text with a
  Copy button.
- **INSP-5** A file's pills: its markers ("Asset loader · <sub path>"), "<Type> · <size> · <modified>", the LFS pill (LFS-1); the
  UITK pane adds "Always used". Pills wrap to a new line where the next does not fit; a coloured pill is a light shade of its colour
  on a dark one, a plain one grey (exact colours per window, 5.3 / 5.4).
- **INSP-6** Preview: the asset's editor's interactive preview (orbit, play) where it has one, else Unity's asset preview, polled until
  it has loaded (the mini thumbnail when it does not come). Which editor previews: per window (5.3 / 5.4). The UITK Grid's tiles poll
  their previews the same way (VIEW-11).
- **INSP-7** Embedded inspector (while the inline inspector is on, INSP-15): editable, foldable, never touching `Selection`, sized to
  the pane. Importer editors are wired to their asset, so Apply / Revert work. A material's properties show without a foldout (test:
  they hid under a closed header). An "Open in Inspector" link selects the asset in Unity's Inspector (IMGUI also opens or focuses
  Unity's Inspector window, menu `Window/General/Inspector`).
- **INSP-8** Showing another asset with unapplied importer changes asks "Unapplied changes" (the editor's save message, IMGUI else
  "Unapplied import settings for '<path>'") with Apply / Revert, as Unity's Inspector does. UITK: 10.
- **INSP-9** A value edited in the pane's inspector moves the asset to the top of Recent, also in an editor's header (a prefab
  GameObject's name, active flag, tag, layer; a material's header) and a component's title bar (its enable checkbox); folding a title
  bar does not count (test: a prefab renamed in the pane's header did not become recent).
- **INSP-10** A folder's summary (3.6): a pill `N items · M folders · <size>` (N = files + folders below it, singular `1 item`,
  `1 folder`; Hide third-party honoured; sizes summed), an asset loader pill (x = its files in config, y = its files; shown when x > 0;
  IMGUI: 10), an LFS count pill (LFS-4), "CONTENTS BY TYPE" (per kind that has files, most first, ties in kind order: kind tag, type
  name, a bar relative to the biggest count, the count), and a "Zoom in  Alt+." button.
- **INSP-11** Find references (menu, files only, on the focused file): the file alone selected (no history step) and shown in the pane
  at once (no settle), the pane opened (Details on), Used by expanded and scrolled into view (test: UITK kept a multi-selection and
  showed the asset only in the pane).
- **INSP-12** What the pane shows is described once per change (another entry, a new catalogue, moved usages or LFS answers, the Hide
  third-party toggle; UITK also the pins), not per repaint.
- **INSP-13** (UITK) The pane rebuilds only when its target changes:
  - The same asset keeps its preview, editors and sections; the same folder keeps its sections while the catalogue is unchanged. Kept
    sections keep their scroll and fold state; pin, LFS and usages changes make again only the header, a Used by whose answer moved
    (else only its note) and a folder's unused line; a folder's contents by type follow its counts (Hide third-party).
  - A folder's summary counts are worked out once per catalogue version (and Hide third-party) by the controller and shared by all
    windows.
  - A click shows at once. A selection the keys move settles 120 ms after the last move: holding an arrow builds no inspector and hands
    Unity's `Selection` (Follow Selection) no asset per row passed; until then the pane keeps showing what it showed.
  - While the usages cache builds, its per-percent progress updates only the progress texts and the bar: no list rebuild, no pane
    rebuild, unless the cache's state or the shown file's answer changed (test: the list and pane rebuilt every percent).
  - The pane shows the list's selection, so its actions and the keys act on the same asset.
- **INSP-14** (UITK) Viewing is not an edit: an inspected object's change counts toward Recent (INSP-9) only once its dirty count moved
  since the pane showed it. Watching serialized values alone reports a change no one made on the first poll (a material with another
  render pipeline's shader), and an asset already dirty from an earlier edit does not count again.
- **INSP-15** Inline inspector on / off (owner: "make a triple dots menu option for enable/disable the 'inline inspector' as this
  feature is a bit shaky"): a per-window setting, serialized with the window, on by default; IMGUI: the window tab's own ⋮ menu item
  "Inline inspector"; UITK: the ⋯ menu's "Inline inspector"; each checked while on. Off, the pane builds no editor for a file at all
  (no tracker, no `Editor.CreateEditor`, no `InspectorElement`, no importer editor): the inspector section is one line "Inline
  inspector off" with "Open in Inspector" (INSP-7's action), and the preview is Unity's asset preview (INSP-6's fallback; the
  interactive preview needs an editor). Header, pills, Used by, Uses and a folder's summary stay. Turning it off asks about unapplied
  importer changes as another asset does (INSP-8) and destroys the pane's editors; turning it on builds them for the shown asset.
- **INSP-16** (UITK) "Control Unity selection" (owner: "rename to control unity selection"), the name of INSP-1/2's Follow Selection
  in the UITK window: a per-tab setting with three values, in the ⋯ menu under a disabled "Control Unity selection" caption, the
  current one checked:
  - Off (default): the browser leaves Unity's `Selection` alone (Open's Inspector hand-over and Open in Inspector, INSP-1/2 and INSP-7,
    still set it).
  - Browser → Unity: INSP-1/2's Follow Selection, UITK's hand-over (5.1): the settled focused asset, and a created asset.
  - Both ways: Browser → Unity, and a change of Unity's `Selection.activeObject` (`Selection.selectionChanged`, which each window
    subscribes to while it lives) to an asset under `Assets` (from Unity's Project window, a double-click in an object field, a prefab
    asset picked anywhere) is followed: an asset the shown view already holds is selected there without a history step (a search stays);
    else it is revealed as NAV-13 says (out of the search, the Contents folder or the zoom root moved to show it), a history step only
    when the zoom root changes. Nothing when it is the tab's single selection already. Every window on Both ways follows on its own; the
    window does not take focus.
  - The browser's own changes do nothing: a change to the object this window last handed to Unity (every place it writes `Selection`:
    the hand-over, Open's and Open in Inspector's, a created asset, and the selection a creation gives back, 2.4), remembered until
    Unity's selection becomes something else; and any change while a creation runs (2.4). Scene objects, a prefab instance included,
    and objects that are not assets under `Assets` do nothing.
  - The tab state holds this three-value field in place of a Follow Selection flag, shared by both windows (3.4): the IMGUI footer toggle
    sets Off or Browser → Unity and treats Both ways as Browser → Unity.

### 4.7 Usages and Unused

- **INFO-1** Used by and Uses for a file.
  - Used by: when the file is in config, a "Config store" row with the loader sub path first (not a link); then every asset whose file
    or `.meta` mentions the file's guid, in tree order. The section header counts them (`…` while a Unity Search answer is pending).
  - A note says where the answer comes from: "From the usages cache"; "Searching Unity Search…"; "Searching… Unity Search is indexing";
    "From Unity Search, may be incomplete"; with ", cache building 40%" (progress × 100, no decimals) or ", cache out of date" while the
    cache is Building or Stale (nothing while Not built). Without a dependency index a warning box replaces the note: "Unity Search
    index has no dependencies: enable Dependencies in Preferences › Search › Indexing"; no empty-answer line under it (there is no
    answer). Exact texts per window (5.3 / 5.4).
  - An answer that found nothing (a pending one and the no-dependency-index case show none): an always-used file says it is always
    used and why, so no hit does not read as unused; else "no file mentions it" (from the cache) or "No references found by Unity
    Search (maybe unused)".
  - Uses: `AssetDatabase.GetDependencies(path, false)` without the asset itself and without what is not an entry (outside `Assets`),
    in tree order.
  - Rows: kind tag (or folder icon), name, its folder dimmed; a click reveals (NAV-6).
- **INFO-4** The usages cache answers "who mentions guid X":
  - It reads every file under `Assets` that has a `.meta` next to it (Unity ignores files without one), plus that `.meta`.
  - The `.meta` is read first, then the asset. A mention = the four lower-case bytes `guid` anywhere (also inside a longer word such as
    `assetguid`; `Guid` and `GUID` are none), then 1 to 6 characters each one of `:` space `"` `\`, then exactly 32 lower-case hex
    digits (`0-9a-f`) not followed by another lower-case hex digit. `guid` directly followed by the digits is no mention; upper-case hex
    is none. This covers YAML, JSON and JSON-escaped strings (shader graphs). The first mention in the `.meta` is the asset's own guid; it
    counts nowhere (neither in the `.meta` nor in the file).
  - Files are read in 1 MB blocks that overlap by 43 bytes, so a mention across two blocks is seen whole. The asset file's body is read
    only when its first byte is `%` (YAML) or `{` (JSON). Otherwise, when it is in Unity's binary serialization (formats 14 to 22), the
    guids of its externals table count (2.3). Other binaries and LFS pointers add nothing. A binary file in an unknown format, or a
    table that runs past its metadata, is logged as a warning (2.3). A file that cannot be opened is skipped.
  - Models (`.fbx .obj .blend .dae .3ds .max .ma .mb`) and SpeedTree files (`.spm .st`) also take their direct
    `AssetDatabase.GetDependencies` that their text does not mention (materials and textures the importer finds by name). After a build
    they are asked on the main thread, up to 8 ms per editor update; after a re-read at once, all of them in that update.
  - (test: Unused listed 606 used assets, the ones only binary-serialized assets or model importers reference; after the externals
    table and the importer dependencies, 0 of 12020.)
- **INFO-5** Cache states: Not built, Building (with progress 0-1: files read plus importer files asked, of all), Ready, Stale. A failed
  build leaves the cache Not built (logged, PERF-8) and the next starts after a back-off: 5 s, doubling per failure in a row, at most
  5 min; a Ready build resets it. A new or Stale cache builds at the next editor update. Only the controller's end cancels a build
  (PERF-4) (audit: a failed build left Used by on Unity Search until the editor restarted). While not Ready, Used by falls back to Unity
  Search's `ref:"<path>"` query on the `asset` and `scene` providers, async, cached per guid; the first ask answers Pending and the answer
  lands later. A scene provider hit counts as the path of the scene its object (a component's GameObject, or a GameObject) is in; an
  asset provider hit as `SearchUtils.GetAssetPath`; the asked asset itself, empty paths and duplicates are dropped. The no-dependency-index
  check (2.2) runs before each new query and is not cached. The cached answers clear on every import callback and on Unity Search's
  "search-index-ready" event (Search applies an import about 1 s after it). A query started before a clear drops its answer. A Ready
  cache never asks Unity Search.
- **INFO-6** The cache follows changes:
  - An import re-reads the imported files in the background; their new mentions replace the old (a lost reference makes the asset
    unused). A model or SpeedTree file's importer dependencies are asked again.
  - A delete drops the file's mentions; a move re-keys them to the new path. Only paths under `Assets/` count.
  - Changes during a build (or a re-read) wait for it and apply once it is ready.
  - Waiting changes = the distinct imported paths plus the deletes plus the moves, all under `Assets/`. More than 1000 of them make the
    cache Stale (a branch switch), checked at each import callback while Ready and when a build turns ready; the next editor update
    starts a build that re-reads only files whose size or date changed.
  - A Not built or Stale cache ignores changes: its next build reads the disk.
- **INFO-2** Unused (owner decision, two stages folded into one chip over the cache): an entry is unused when it is a file, has no
  always-used reason, is not in config, the usages cache is Ready and no file mentions its guid. Why the cache and not Unity Search
  alone: Search's reference query missed about 4% of real references in a spike (terrain layer → png, material → emission map,
  controller → animations); on an "unused" list that means used assets shown as deletable.
- **INFO-7** Always used (never unused), with the reason the pane shows, in this precedence:
  1. Listed guids: every scene in the build settings, enabled or not ("scene in the build settings"); the active build profile's
     scenes, enabled or not, only when the profile overrides the global scene list ("scene in the active build profile", which wins when
     both list a scene); every guid that `ProjectSettings/*.asset` mentions (INFO-4's rule; "referenced by ProjectSettings/<file>"; a
     scene keeps its scene reason). Read at each catalogue build.
  2. A path containing `/Resources/`, `/StreamingAssets/`, `/Editor/`, `/Editor Default Resources/` or `/Gizmos/` (case ignored, first
     match in that order): "in a folder named <name>".
  3. The extension (3.2): "script", "assembly definition", "library", "compiler options", "shader". Shader graphs are not always used.
  4. Below the loader root (case-sensitive prefix, then `/`), when nothing above applies: "loaded by sub path through the asset loader"
     (code loads them by sub path string, which neither the configuration nor a guid scan sees).
  Folders have no reason. `EditorIcons.png` or `Resources.png` match no folder rule.
- **INFO-8** A file mentioned only by its own `.meta` is unused. Use is not transitive: a mention from a file that is itself unused
  still counts.

### 4.8 File operations and context menu

- **OPS-5** Own short context menu on right-click on a row (the asset view, the rail, UITK's Folders column). Items, order and labels
  (Unity's menu hotkey syntax shows the key on the right):

  | Item (label) | Key shown | Acts on |
  |---|---|---|
  | (UITK) Zoom in (`Zoom in &.`) | Alt+. | the clicked folder (greyed for a file) |
  | (UITK) Zoom out (`Zoom out &,`) | Alt+, | the zoom root, out one level (greyed at `Assets`) |
  | (UITK) — | | |
  | Rename (`Rename _F2`) | F2 | the clicked row |
  | Duplicate (`Duplicate %d`) | Ctrl+D | the menu's assets |
  | Delete (`Delete _DEL`) | Del | the menu's assets |
  | — | | |
  | New folder, Create ▸ (CRE-1) | | the target folder |
  | — | | |
  | Move to… (`Move to… %&m`) | Alt+Ctrl+M | the menu's assets |
  | Find references | | the focused file (greyed for a folder) |
  | Pin / Unpin (`Pin %p`, `Unpin %p`) | Ctrl+P | the menu's assets; "Unpin" when all of them are pinned |
  | — | | |
  | Copy path, Show in Explorer, Open in new tab | | per window (5.1) |

  - The menu's assets = the selection when the clicked row is part of it, else the clicked row alone (UITK selects that row first).
  - Target folder for New folder and Create: the clicked folder, the clicked file's folder, or with no row the zoom root (UITK: the
    shown folder, NAV-13; per window which row counts as clicked, 5.1).
  - Greying (OPS-11, per window details in 5.1): Rename, Duplicate, Delete and Move to… when the menu's assets are nothing but
    `Assets`; each Create item where Unity greys its menu item.
  - (UITK, owner: "zoom should be in context menu") Zoom in and Zoom out run as Alt+. and Alt+, do (NAV-5, NAV-9).
- **OPS-6** Rename: an inline name field on the row, starting with the name without its extension, its text selected. Enter or a click
  away accepts (in UITK also focus leaving the window); Esc, a blank or an unchanged name (after trimming) cancels; a name holding `/`
  or `\` is logged (`Project Browser: "<name>" is no file name`, both windows: the controller's rename and create check it) and cancels; a blank one
  cancels silently.
  A file keeps its extension. Unity refusing is logged (`Project Browser: cannot rename <path> to <name>: <error>`); nothing changes.
  The rename is one step of Unity's undo, and Unity reports it as a move (OPS-15): the tab follows the new path (Remap, 3.4), and so do
  pins, recents and the clipboard. The catalogue follows the rename in place before the call returns (OPS-13), so a tab zoomed into the
  renamed folder keeps its zoom on the new path (test: the zoom fell back to `Assets`).
- **OPS-7** Delete: a confirm dialog (texts per window, 5.1; buttons "Delete", "Cancel"), then `AssetDatabase.MoveAssetsToTrash` (the
  OS trash). The deleted paths leave the tab (Remap: a deleted zoom root becomes the folder the deleted path was in), the pins, the
  recents and the clipboard; paths that could not go are logged (`Project Browser: cannot delete <path>`) and stay selected. The
  catalogue follows the delete before returning (OPS-13). (UITK) When everything went, the neighbour row is selected (NAV-9).
- **OPS-8** Duplicate: each asset copied next to itself under a free name (`AssetDatabase.GenerateUniqueAssetPath`, "Name 1") with
  `AssetDatabase.CopyAsset`; a failure is logged (`Project Browser: cannot duplicate <path>`). The copies enter the catalogue with its
  next background rebuild (no in-place update for a copy). The selection: IMGUI waits until the catalogue has the copies, then selects
  every copy it has, revealed as NAV-6 reveals (one history step with the widening), unless the selection changed since the Duplicate;
  UITK selects the first copy at once, leaving the search and widening the zoom root as a history step (the row shows once the
  catalogue has it). **Open: owner** — every copy once they arrive, or the first copy at once.
- **OPS-9** Move to…: a drop-down folder picker over the window, captioned "Move <name> to…" or "Move N assets to…". Folders only:
  without a query every folder in tree order (`Assets` first); with one ranked by SRCH-4 (Fuzzy off, case ignored); Hide third-party
  honoured. A folder the move refuses for any one of the assets is not listed: the folder an asset is in already, a moving folder
  itself and every folder below it (the drop rule, OPS-4; `Assets` itself, which never moves, and an asset the catalogue does not have
  yet add none). Up/Down pick,
  Enter or a double-click moves, Esc or a click outside cancels. Each asset moves with `AssetDatabase.ValidateMoveAsset` + `MoveAsset`,
  keeping its name; a refusal is logged (`Project Browser: cannot move <path> to <target>: <error>`) and that asset stays. The assets
  that moved become the selection, refused ones are left out (none moved: the selection stays); they are revealed as NAV-6 reveals (one
  history step with the zoom root's widening; the tree opens their folders and scrolls to the first) — in UITK leaving the search
  first, in IMGUI keeping results that show (NAV-6, **Open: owner**). The assets Unity's validation accepts are registered together
  with Unity's undo before the first moves, so one Ctrl+Z puts them all back (OPS-15). The tab, pins, recents and the clipboard follow
  the moves Unity reports; the catalogue follows them before the move returns (OPS-13). A zoom root that moves with them (one of them, or inside one) stays the zoom root at its
  new path, with no widening and no step (test: zoomed into `Mover/Zoomed`, `Mover` moved into `Beta`: the zoom widened to
  `Beta/Mover` and nothing showed selected).
- **OPS-4** Drag out to the scene, the hierarchy and object fields works (the assets, loaded at drag start, and their paths; the drag's
  title is the file name, or "N assets"). Dragging in moves the dragged assets into a folder, or with Ctrl (UITK) copies them there:
  - The drop rule, one for both windows, answers one action for the whole drop: refuse, move, copy, or Unity's drop. The target is
    the entry dropped on: a folder, or a file's folder. Project assets move, or with Ctrl are copied; nothing happens when one dragged
    path is not in the catalogue (a package asset, one the background rebuild has not added), when the target is one of the dragged
    assets or inside one, or, for a move, when one of them is in the target already (a copy may go into the folder it is in, OPS-14's
    copy rule). Absolute OS paths (files and folders from Explorer) or scene objects (GameObjects from the Hierarchy), with nothing
    else dragged, are Unity's drop onto the target folder (OPS-16); mixed with project or package paths the drop is refused. A move goes
    through the controller's move (OPS-9: `Assets` refused, pins, recents and the clipboard follow, the catalogue updated in place) and
    selects the moved assets as Move to… does; a copy goes through the controller's copy into a folder under a free name (OPS-14's
    paste of copied assets) and selects the first copy as a duplicate does.
  - Drop-on, both windows (owner: "just use drop on style"): the target is the row under the pointer, anywhere on the row (a folder
    row: that folder; a file row: its folder); no position between rows has its own meaning. Empty space below the rows = the view's
    shown folder: the zoom root in the IMGUI tree outside results, the UITK tree's, List's and Grid's shown folder (NAV-13); among
    search results (the search tree, the flat list, the Grid's results) and in the Folders column empty space takes no drop.
  - IMGUI: the tree takes drops, on search rows too (a hit's row: the hit, or its folder); the naming row takes no drop and does not
    drag; the rail answers with the rejected cursor. Ctrl does not copy, and Unity's drop is rejected: IMGUI keeps its features. Unity's
    tree still draws its own line where the pointer is between two rows; it has no switch for it.
  - (UITK, owner: "add dragdrop in the uitoolkit version similar to unity dragdrop") Drag sources: the tree, the List, the search
    tree, the flat list, the Grid, the Folders column and the rail. Drop targets: the tree, the List outside results, the search tree,
    the Grid (OPS-16) and the Folders column (its rows are folders). The flat list of results and the rail take no drops: a flat hit
    does not show the folder it is in.
  - (UITK) Ctrl held at the drop copies instead of moving; the cursor shows a copy while Ctrl is held, a move otherwise.
  - (UITK) A drag from another window carries asset paths too: assets dragged from Unity's Project window move or copy as our own do.
    Files from Explorer and objects from the Hierarchy go through Unity's drop (OPS-16).
  - (UITK) Feedback: the target folder's row or tile is highlighted (the view itself when the target is its shown folder, which has no
    row); the cursor shows a move or a copy, or rejected where the rule refuses; the label under the cursor names the action and the
    folder (OPS-16). The views' own hover mark and their bar between rows stay
    off: the hovered row is not always the target, and the bar reads as reordering. A drag that rests 0.7 s on a collapsed folder with
    something in it opens it (the tree, the Folders column), as Unity's Project window does; the tab keeps it open.
  - (UITK) The move or copy runs a tick after the drop, outside the view's drop event (the rebind replaces that view's rows); it carries
    paths. Unity's drop runs inside the drop event and only its selection a tick later (OPS-16). No drops while a name field is open,
    and none onto rows of an older catalogue.
- **OPS-10** Copy path puts the path on the OS clipboard: IMGUI the clicked row's, UITK every selected path, one per line. **Open:
  owner** — the clicked row, or every selected path. Show in Explorer = `EditorUtility.RevealInFinder` (the clicked row in IMGUI, the
  first selected path in UITK).
- **OPS-11** `Assets` itself is never renamed, duplicated, deleted, moved, cut or copied: one rule in the core, which the file
  operations enforce (a refusal is logged) and the windows use to grey out those menu items and keys (a selection of nothing but
  `Assets`, a pinned `Assets` in the rail).
- **OPS-12** (UITK) A rename commits the selection: renaming a stand-in (NAV-10) while the search hides the remembered asset makes the
  renamed asset the selection.
- **OPS-13** Every move Unity reports (OPS-15: the browser's own rename and move, an undo or redo, Unity's Project window) and the
  browser's own delete never block the editor on a catalogue rebuild: the catalogue is updated in place on the main thread (about
  1.5-2 ms per operation over 25k entries headless, 16 ms for 20 files moved at once; a full rebuild took 1.0-1.6 s per operation in
  the editor). A renamed or moved file or folder leaves its place in the flat pre-order list with its whole subtree and goes in at its
  sorted place under the new folder, by the same sort key as a build (3.1); paths, names, depths, parents, subtree ends, kinds,
  always-used reasons and Darkie's data follow, Size, Modified and guid stay (Unity keeps guids). A deleted one leaves with its subtree.
  The version moves once per reported batch of moves (Unity reports each asset of the browser's own move by itself) and once per
  delete call, so windows rebind. The result equals a fresh build of the changed file list with the same input. A running background
  rebuild started before the operation is dropped and the next update starts one, which brings what the update cannot know (the
  changed folders' dates, Darkie's data for an asset moved into or out of the loader root). A move whose asset, or whose target folder,
  the catalogue does not have yet (one the background rebuild has not added), or whose target folder lies inside the moved folder
  itself, makes the import callback rebuild synchronously instead; the moves of the same batch before it stay applied and the rebuild
  covers the rest. A delete skips the paths the catalogue does not have (one inside a folder deleted before
  it in the same call, or one the rebuild has not added): they are absent already.
- **OPS-14** (UITK, owner: "ctrl x / ctrl v not working") Cut, copy and paste, as Unity 6's Project window:
  - Ctrl+X (Edit › Cut) puts the selection on the clipboard as cut; its rows (the asset view's Name cell, the Folders column's row) show
    dimmed (opacity 0.45) until they are pasted, a new cut or copy replaces them, or Esc in a list with no search running cancels the
    cut. Ctrl+C (Edit › Copy) puts it there as copied. `Assets` itself is left out (OPS-11).
  - Ctrl+V (Edit › Paste) targets the first selected path when it is a folder, else its folder, or the shown folder (NAV-13) when
    nothing is selected. Cut assets move there through the controller's move (OPS-9) and the clipboard empties; copied assets are copied there
    under a free name (`GenerateUniqueAssetPath` + `CopyAsset`, "Name 1" next to an original in that folder; a failure logs `Project
    Browser: cannot copy <path> into <folder>`) and stay on the clipboard for the next paste. Paste is greyed, and does nothing, when
    the drop rule (OPS-4) refuses the target; a copy may go into the folder it is in (a duplicate), never into itself or below.
  - After a paste, moved assets are selected as Move to… selects them; copies as a duplicate's (the first copy).
  - One clipboard in the core, shared by every window, like the pins (a cut in one tab is pasted in another), not kept across a domain
    reload. Every move Unity reports (OPS-15) and our own delete carry its paths along; deleted ones leave it. It is not the OS clipboard: Copy path (OPS-10)
    stays the way to put a path there.
  - Only from a list (KEY-7), through the Edit menu's commands (KEY-4). The IMGUI window has none of it.
- **OPS-15** Undo and redo for renames and moves, as Unity's Project window has them (owner: "all operations in the browser should
  support undo redo similar to the unity one ... not delete"): before each rename or move (the name field, a drop, Move to…, a cut's
  paste) the controller registers the source paths with Unity's own asset-move undo (`Undo.RegisterAssetsMoveUndo`, 2.2), so Ctrl+Z
  and Ctrl+Y anywhere in Unity, and Edit › Undo / Redo, undo and redo it in order with every other edit. A move registers the assets
  Unity's validation accepts together, before the first moves: one undo step for the whole move; a rename registers its path. Unity
  names the step "Move <source file name>".
  - Every move Unity reports (the import callback's moved paths: the browser's own, an undo or redo, Unity's Project window) is handled
    in one place, the import callback, which Unity runs inside the move, the undo or the redo: the controller remaps pins, recents and
    the clipboard, updates the catalogue in place (OPS-13), and appends the moves to its moves log, whose count is the moves version
    (3.9); each window remaps its tab and Contents folder with the moves after the count it read last, before it reads them against the
    catalogue. No other path remaps; the browser's own move and rename find their remap done when they return, and the window then
    selects as OPS-9 and OPS-6 say. An undo or redo selects nothing: the tab's paths follow, the view restores its place (VIEW-8).
  - Only moves with both paths inside `Assets` are followed: a move into or out of `Packages` is a new or a gone entry, which the
    background rebuild brings. Unity can list a moved folder's files as moved too; a move that only follows another move of the batch
    (a path inside the folder that lands where the folder's move puts it) leaves the batch, so the catalogue moves the folder once with
    its subtree and every remap carries the paths inside it (3.4 Remap).
  - Delete, create, duplicate and copy have no undo, as in Unity's Project window. Both windows (the controller does it).
- **OPS-16** (UITK) Grid drops, Unity's drop and the drop label (owner: "please use the built in unity flows"); the drop-on targets,
  Ctrl copy and the drop rule's actions are OPS-4's:
  - A Grid folder tile takes drops, anywhere on the tile; a file tile or empty space (the gaps between tiles too) = the shown folder
    (NAV-13), which lights the whole grid. While results show, empty space and file tiles refuse (a hit's folder is not shown); folder
    tiles still take drops. No drops while a name field is open or onto tiles of an older catalogue.
  - The drop rule's Unity drop (files and folders from outside the project, absolute OS paths from Explorer, and GameObjects from the
    Hierarchy, OPS-4) goes through Unity's own Project window drop (`InternalEditorUtility.ProjectWindowDrag`, 2.2) onto the target
    folder: files are copied in and imported, a GameObject becomes a prefab with Unity's "Original or Variant" question for a prefab
    instance. Every view that takes drops (the tree, the List, the search tree's rows, the Grid, the Folders column) asks it on each
    drag update for the cursor: Copy for files; Link for a prefab, shown as a copy (UI Toolkit has no link cursor); a refusal is
    rejected. The drop itself runs inside the view's drop event, where Unity's drag state (`DragAndDrop.paths`, `objectReferences`) is
    sure to hold the drag; a tick later it may be gone with the drag.
  - Afterwards the assets it added (the folder's entries on disk that were not there before the drop and Unity knows) become the
    selection at once, the first focused, as a duplicate's copy is (OPS-8): out of the search, revealed as NAV-13 says (a history
    step), their rows shown once the catalogue has them (the import callback marks it for the next rebuild); not handed to Unity's
    Selection (5.1). Nothing added (the question cancelled): the selection stays.
  - The label under the cursor names the action and the folder: "Move to _Variants", "Copy to _Variants", "Import 3 files into
    _Variants" ("Import 1 file into …"), "Make prefab in _Variants" ("Make 2 prefabs in …" for several GameObjects). None for a refused
    drop. UI Toolkit has no drag title to change mid-drag, so it is an element of the view the drag is over, drawn over the rows and
    never picked: placed 26 px below the pointer at the pointer's x on each drag update, kept inside the view (above the pointer where
    it would run off the bottom), removed when the drag leaves the view, drops or ends. Style (V3Navigate's DD board): 11 px white text,
    padding 4 8, radius 3, `#2c5d87` background, 1 px `#4c87bd` border, one line.

### 4.9 Create

- **CRE-1** Create items, in this order, each enabled where Unity enables its menu item (`Menu.GetEnabled`): "New folder"
  (`Assets/Create/Folder`); Create ▸ Material (`Assets/Create/Material`), Shader Graph (URP Lit) (`Assets/Create/Shader Graph/URP/Lit
  Shader Graph`), VFX Graph (`Assets/Create/Visual Effects/Visual Effect Graph`); a separator; Create ▸ More… ▸ Unity's whole
  `Assets/Create` menu (2.4 step 6).
- **CRE-2** Every item runs Unity's own menu item, but creates in our target folder and is named in our tree: a naming row at the top
  of the target folder, the search cleared (query and chips), the folder selected, opened and scrolled to (UITK: in List and Grid the
  views show the folder itself, NAV-13; the Grid's naming row is a naming tile first in the folder, VIEW-11), the name field focused
  with Unity's default name ("New Material") selected. The name is typed without the extension; Unity's extension is added. Enter creates it
  at a free path in the folder; Esc, a blank name or one holding `/` or `\` (logged) creates nothing (also for New folder and Material).
  The naming row shows the folder icon or the kind tag of the extension; it takes no drop, does not drag and has no menu.
- **CRE-3** Items that open a template window (VFX Graph, Shader Graph templates) wait for the user's pick there: the creation is armed
  and checked each update of the window that started it; once a template is picked, the naming row opens and the window takes focus. A
  template window closed without a pick ends the creation (2.4).
- **CRE-4** After a creation Unity's `Selection` is as it was before the Create, unless the user selected something else meanwhile; with
  Follow Selection on, the new asset is selected there too. The new asset becomes the tab's selection. A cancelled creation destroys the
  in-memory object Unity made for it (test: Esc on New Material leaked one object per try).
- **CRE-5** One creation at a time, across all windows: starting one cancels a running one (its owner window's naming row goes). Closing
  the window that started it, or a domain reload, cancels it.
- **CRE-6** When a Unity internal the trick needs is missing, the item runs Unity's own way (into Unity's Project window folder) and the
  missing member is logged as an error (2.2). The template window's type (`GraphViewTemplateWindow`) is only missed after an item ran:
  the creation ends at once, a template picked in the window it opened is created Unity's own way, and the missing type is logged once
  per domain load, at the first item that started no creation.

### 4.10 LFS

- **LFS-1** A file's LFS marker: `git check-attr filter` for the path. `lfs` = yes; unspecified, unset, set or another filter = no. The
  pill reads "LFS: yes · rule <pattern>" / "LFS: yes" (no matching line) / "LFS: no", tooltip "git check-attr filter"; while pending or
  unknown per window (5.1). The rule is the pattern of the last line of the repository root's `.gitattributes` that sets or unsets
  `filter` and matches the path, named only when that line sets `filter=lfs`. Git stays the truth for yes / no; the parser only names
  the rule.
- **LFS-2** Lookups never block the pane: asked paths queue (in asking order) and go to one `git check-attr -z --stdin filter` per batch
  of up to 4096 paths, one batch at a time, on a pool thread, working directory = the project folder (the folder holding `Assets`),
  paths NUL-separated in UTF-8 without BOM. Input is written on its own task while the output and error streams are read, so a big
  batch cannot fill git's output pipe. A batch waits up to 3 s for git to exit and up to 3 s more for its output; past either git is
  killed (git answers 4096 paths in about 60 ms). The output is NUL-separated triples (path, attribute, value).
- **LFS-3** A failing git (missing, no repository, a non-zero exit, a timeout) makes that batch and everything queued Unknown, logs one
  warning (`Project browser: git check-attr failed in <project folder>, LFS shows unknown until the project changes: <reason>`; reasons
  `no answer within 3000 ms for N paths`, `exit code N: <stderr>`, or the start exception's message), and every path asked afterwards is
  Unknown without asking git, until the next project change. Paths git gave no answer for are Unknown and logged as an error (`Project
  browser: git check-attr gave no answer for N of M paths, first <path>`).
- **LFS-4** A folder's LFS count over its files (Hide third-party honoured): LFS files, files still pending, files with no answer.
  Describing a folder asks git for every file below it not answered yet.
- **LFS-5** Answers are cached until the project changes: every project change drops all answers, the queue, a failure and the parsed
  rules; a batch running then is ignored.
- **LFS-6** `.gitattributes` parsing for the label (read on the first rule asked after a clear, UTF-8): lines split on `\n` and trimmed;
  blank lines, `#` comments and `[attr]` macro lines skipped; a pattern may be quoted (`\"` and `\\` unescaped), else it ends at the
  first space or tab; a pattern ending in `/` is skipped (folders only); the attribute that counts is the last of `filter=…`, `-filter`,
  `!filter`, `filter` on the line (lfs = `filter=lfs`); a line without one is skipped. Glob to regex: `*` and `?` stay inside a segment,
  `**/` = any folders, other `**` = anything, `[..]` a class (`[!..]` negated) when a `]` follows with something between, `\` escapes
  the next character, a leading `/` dropped, anchored at both ends, case ignored (git on Windows). A pattern without `/` matches the
  file name in any folder; with one, the path from the repository root. The repository root = the nearest folder from the project
  folder upwards holding `.git` (a folder, or a file in a linked worktree); the project folder's path inside it prefixes the asset path.

### 4.11 Persistence

- **PERS-1** Per window, serialized on the window (survives domain reloads and editor restarts): the tab state and the window's own
  settings, as 3.10 lists. The hidden selection and the anchors are serialized in both windows but used only by UITK.
- **PERS-2** Pins and recents: one JSON (3.10) under one `EditorUserSettings` key (per user, per project; a fixed string because stored
  data lives under it). Read once when the controller is created; written on a change only when the JSON text differs from the one last
  read or written. A stored value that is not valid JSON starts both lists empty, logs one error (`Project Browser: the pins and recents
  under <key> are no valid JSON, starting without them: <message>`), and is overwritten by the next change.
- **PERS-3** The usages cache saves to `Library/MultiBrowserUsages.bin` in the byte layout of 3.10, when 3.10 says. A file of another
  magic or format, out-of-bounds counts, or a failed read is ignored and the build reads everything. A build keeps a saved record whose
  file and `.meta` still have their saved size and date (UTC ticks); a build while the cache holds records starts from those instead of
  the file.
- **PERS-4** The UITK column widths, visibility and sort are kept per window, per dock and per view (the tree; the list, which shows
  the List and the flat list), and only a user change writes them, never the layout's own stretching or the dock's default columns
  (owner: "columns dont seem saved. should be per panel obviously"; a column hidden in the bottom dock stays hidden after a trip to the
  side dock). Column order is not kept.

### 4.12 Performance and robustness

- **PERF-1** Rows are virtualized: no lag on 23k files and 1.7k folders.
- **PERF-2** No main-thread stalls on a project change: the catalogue's AssetDatabase and Darkie reads run on the main thread (about 85
  ms over 25k assets), the directory walk and the build on a background thread (about 0.4 s). Windows show the old catalogue until the
  new one is swapped in whole. One rebuild at a time; a change during one starts the next after it. A failed rebuild is logged
  (`Project Browser: catalogue rebuild failed, the old catalogue stays: <exception>`) and the old catalogue stays. The controller's
  first build is synchronous (about 1.2 s over 25k assets).
- **PERF-3** A plain save (an asset modified, no change to the import list) updates the asset's Size and Modified within about 1 s: the
  catalogue rebuilds on every import callback with any path, not only on Unity's project-changed event, which a save does not raise
  (test: a saved prefab kept its old size and date).
- **PERF-4** Usages cache build: 8 threads over 64-file chunks (a cold read of 23k files + `.meta`, 530 MB: 22 s on 8 threads, 153 s on
  1; warm 0.3 s / 1.2 s). Cancelled with the controller: a running build or re-read stops after its current chunk and is dropped.
- **PERF-5** No Unity API off the main thread: paths for background work come from the catalogue or a directory walk.
- **PERF-6** Never Unity Search's `adb` provider: it blocks the main thread for over 30 s.
- **PERF-7** Unity internals reached by reflection that are missing log an error naming the member and degrade; they never throw (2.2).
- **PERF-8** A failing action, rebuild, cache build or re-read is logged and the rest goes on (the next action runs, the last good data
  stays). A failed re-read logs `Project Browser: re-reading changed files failed, their Used by can be out of date: <exception>`.
- **PERF-9** A search writes into output buffers the window owns and reuses: typing does not allocate once they have grown.
- **PERF-10** Testable headless: search, the catalogue build and its drop rule, the usages cache (on temp files), the LFS parsers, the
  tab state, the settings, the clipboard and the Auto dock rule run without a window (section 7).
- **PERF-11** (IMGUI) No asset operation inside OnGUI: the window collects what the user asked during its events and acts on it in its
  editor update, in order; what it collected refers to paths, never row ids, so a rebuild between the event and the update changes
  nothing of its meaning. One that throws is logged and the next runs. A swapped-in catalogue is shown in the next Layout event, before
  anything reads row ids.

## 5. Windows

### 5.1 Difference matrix

Everything not in this table behaves the same in both windows, as section 4 says. "Open" = **Open: owner**, the options in the
requirement named.

| Topic | Shared rule | IMGUI | UITK |
|---|---|---|---|
| Menu item, tab title | NAV-4 | `Window/Project Browser (IMGUI)`; `<zoom root name>` / `Search: …` | `Window/Project Browser (UI Toolkit)`; titles end in ` · UITK` |
| New window | NAV-4 | docks next to an open IMGUI window | the first one floats at 1100x680; later ones dock next to an open UITK window |
| Minimum size | | 690x200 (5.3) | per dock (5.4) |
| Arrangement | | toolbar, chip rows (wrapping), body (rail, tree, splitter, pane), footer (5.3) | one top row, body by dock, filter bar (5.4, 5.5) |
| Search typing | SRCH-10 | every edit searches at once | 120 ms after the last key; an emptied query at once; "N hits" at the field's end |
| Search toggles | SRCH-3, SRCH-5, SRCH-11, FILT-1, FILT-4 | toolbar segments and toggles; Hide third-party a checkbox in the chip row; only Alt+C has a key | icons in the search field; Alt+S, Alt+Z, Alt+C, Alt+H; no Tree \| Flat (the view decides, VIEW-10) |
| Chips | FILT-2, FILT-3 | every chip a toggle in the chip row, Unused included, with its wait text | filter badges for chips with a tag; no Unused badge (Show unused, and "Unused · " in the file count); badge counts |
| Rail | NAV-3, LAYOUT-1 | always the 200 px column | column (bottom dock) or strip + flyout (side dock); sidebar toggle hides it |
| Folders column | NAV-13, LAYOUT-8 | none | the second-level zoom: column (bottom dock) or the strip's flyout (side dock); its own toggle |
| Views | VIEW-9, VIEW-10 | the tree; the Tree \| Flat toggle sets the view Tree or List (results only) | Tree, List, Grid by the status bar's switch and Alt+1 / 2 / 3; the Grid's tile size slider |
| Rail filter | NAV-3 | chip filter only | the same | 
| Focused path | INSP-3 (Open) | last clicked row; fallback last selected | first selected row; fallback first selected; settles after key moves (INSP-13) |
| Follow Selection | INSP-1/2 (Open), INSP-16 | footer toggle (on = Browser → Unity, Both ways reads as on); on a tree click or key move: `Selection.objects` = every selected asset, the focused one active; also a rail selection (active only) and a created asset | the ⋯ menu's Control Unity selection: Off, Browser → Unity, Both ways; Browser → Unity and Both ways: when a list selection settles `Selection.activeObject` = the focused asset only; also a created asset; not for rail, Folders column, reveal, move, paste, duplicate or Unity's drop selections; Both ways also follows Unity's selection (INSP-16) |
| Navigate to | NAV-14 | none | the Inspector's "Show in Project Browser" (the UITK window focused last, or a new one), the Locate button and Alt+F1 |
| Zoom and the query | NAV-5 (Open) | every zoom keeps the query; the search re-scopes (unless Whole project) | Enter / pane Zoom in / flat double-click on a folder end the query (chips stay, NAV-11); breadcrumb, Alt+., Alt+,, Ctrl+', the row menu's zoom and a rail click keep it |
| What a zoom selects | NAV-9 | the selection stays | the first row (a stand-in); zooming out selects the old zoom root |
| Zoom root fallback | NAV-5 (Open) | `Assets` | nearest existing ancestor folder |
| Double-click on a folder | NAV-12 | zooms in | a tree: opens or closes it; List and Grid: picks it in the Folders column, or zooms in with the column off (NAV-13); the flat list and the Grid's results: zooms |
| Enter on several rows | | acts on the last clicked row only | opens every selected file in turn; the first folder met zooms and ends it |
| Open rule | INSP-1/2 (Open) | `OpenAsset`, else Unity's Inspector | configs, materials, textures → Inspector; others `OpenAsset`, else Inspector |
| Reveal, move and paste while searching | NAV-6, OPS-9 (Open) | keeps the search; widens the zoom root only outside results | leaves the search (query and chips) first |
| Duplicate selection | OPS-8 (Open) | every copy, once the catalogue has them, revealed | the first copy at once, out of the search |
| Hidden selection, stand-in, scroll policy | NAV-9, NAV-10, VIEW-8 | none: a selected asset the tree does not show (the chip filter hides it, or Hide third-party at a zoom root outside the third-party folders) stays the tab's and the pane's selection, but no row is selected for it; the tree's scroll is not kept across a reload, back or forward | all of them |
| Copy path | OPS-10 (Open: the clicked row, or every selected) | the clicked row's path | every selected path, one per line |
| Open in new tab | NAV-4 (Open) | folders only; middle click on a folder row too; the new tab's other state is new | files too (zooms into the file's folder, the file selected); takes over Hide third-party, Fuzzy, Match case; no middle click (10) |
| Context menu | OPS-5 | on rows and on empty space (empty space: only New folder and Create, into the zoom root); Rename greyed when the clicked row is `Assets`; Find references greyed unless the clicked row is a file; no Zoom items | on rows only (the rail's captions, the naming row and empty space get none); Zoom in / out first; Rename needs exactly one selected row, not `Assets`; Find references greyed unless the first selected row is a file |
| Create target | OPS-5 | the clicked row (folder, or a file's folder); empty space: the zoom root | the first selected path (folder, or its folder); none: the shown folder |
| Delete dialog | OPS-7 | title "Delete assets", text "Delete <path>?" or "Delete N assets?" + "\n\nThey go to the trash." | title "Delete this asset?" / "Delete these N assets?", text the paths one per line (at most 15, then "… and N more") + "\n\nThey go to the trash, where you can restore them." |
| Drag in | OPS-4, OPS-16 | the tree, drop-on; moves only | the trees, the List outside results, the Grid (folder tiles; outside results also file tiles and empty space), the Folders column, drop-on, Ctrl copies, Explorer files and Hierarchy objects through Unity's drop, with feedback, the label under the cursor and (trees) hover-open |
| Cut / copy / paste | OPS-14 | none | Edit menu commands and keys |
| Columns | VIEW-1 | Name, Status, Type, Modified; Size hidden by default (the header's menu shows Size, Status, Type, Modified); Path in the flat list after Name | tree: Name, Status, Type, Size, Modified; flat: Name, Path, Status, Type, Size, Modified; List: the flat list's without Path; the Grid: none; the side dock shows only Name and Modified (flat adds Path); hideable from the header's menu, kept per dock (PERS-4) |
| Sort | VIEW-1, VIEW-5 | header sort column and direction kept; results start in score order (no column) and give the sort back when they end; the search tree builds no sort (the header only shows it); flat sorts by the column | tree sort per folder by the column, kept per view and dock (PERS-4); List as the tree's (one folder, its own header, kept with the flat list's); the search tree builds no sort; flat sorts by the column alone (no folders first, 10) |
| Sort keys | | Name: name, case ignored; Type: type label, ordinal; Modified; Size; Path: parent folder path, case ignored; ties by name (case ignored); descending reverses all but folders-first | Name; Type: type text, case ignored; Size; Modified; ties by name (case ignored), then entry order; flat Path: the full path; descending reverses all but folders-first and the entry tie-break |
| Other's tag / type | VIEW-4 | no tag (the gap stays); type "Other" | the extension upper-cased, at most 3 letters; type = the extension (lower-case as written) |
| Modified, sizes | VIEW-7 | current culture | invariant, year for other years |
| Tag colours | VIEW-4 | 5.3 | 5.4 |
| Footer | VIEW-6, SRCH-9 | text plus the Details and Follow Selection toggles; `1 item` singular | the view switch, then the text; always `items`; List and Grid count the shown folder's direct children |
| Detail pane | INSP-* | 5.3: splitter-resizable, "n selected" in the header, LFS pill only once answered | 5.4: fixed column, Pin button in the header, "Always used" pill, LFS pill always |
| Details on / off | | footer toggle "Details" | ⋯ menu "Details pane", Ctrl+I |
| Inline inspector toggle | INSP-15 | the window tab's ⋮ menu | the ⋯ menu |
| Move to… picker | OPS-9 | 5.3 | 5.4 |
| Name field | OPS-6 | Unity's TreeView rename field | own text field (5.4); Enter / Esc taken first by the window |
| Unused wait text | FILT-3 | on the chip ("Unused · building 40%", "Unused · cache out of date", "Unused · cache not built", dimmed `#9a9a9a`) and in the footer | in the footer, and the pane's "UNUSED IN THIS FOLDER" block |

### 5.2 Both windows

- **Finding the controller.** The core has one static seam: a function the host sets once per domain load (Darkie's editor root, in
  its static constructor) that returns the current controller from Darkie's active editor container, creating it on the first ask, or
  none. Each window asks it when it opens and in every editor update; a different answer (a domain reload, Refresh Editor Caches, a Hot
  Reload of the configuration assembly, entering play mode with a dirty configuration: each disposes the container and builds a new
  one) connects the window to the new controller and shows the tab again; a UITK window counts itself in the controller's connected
  windows (leaving the old one's), becomes navigate to's target when it has focus, and takes a waiting navigate to request when no
  other window was connected: navigate to opened it (NAV-14). Without a
  controller the window shows "Editor services not ready" and does nothing else.
- **A new controller** costs a synchronous catalogue build on the main thread (about 1.2 s over 25k assets), a usages cache build that
  loads the saved file and asks every model / SpeedTree file again, empty LFS answers and Unity Search answers, and a cancelled
  creation. The old one's dispose unhooks it from Unity, stops the usages cache's work (no save, 9) and cancels a running creation; a
  running catalogue rebuild finishes on its thread and is dropped.
- **Polling.** Each window compares the counters of 3.9 every editor update: a moved moves version remaps the tab first (UITK: and the
  Contents folder), with the moves after the count it read last, and so does each show (OPS-15); a new catalogue version shows the tab
  again; moved usages show it again while the Unused chip is on (UITK: only when the cache's state changed or it is Ready; per-percent moves update only
  the progress texts); new pins or recents rebuild the rail (IMGUI shows the tab again, which leaves the tree's rows as they are); moved
  usages, LFS answers (UITK also pins) describe the pane again (INSP-12). UITK also polls the clipboard (a cut dims rows in every
  window).
- **Closing or reloading** a window destroys the pane's editors (unapplied importer changes are dropped without asking, 9), cancels
  the creation this window started, and closes its open Move to… picker.
- **Shared parts:** the tab state and its steps, the search, the chip filter, the rail rows, the Create item list, the file operations
  and the Remap, the drop rule, the Move to… matching, the pane's data. Both windows' rails take their rows from the same search
  function.

### 5.3 IMGUI window

**Shape.** Menu `Window/Project Browser (IMGUI)`; minimum size 690x200. The width is the rail (200) and the tree's minimum with its
default columns in the flat list, the widest default: the vertical scrollbar (13), Name and Path at their minimum (120, 80), Status,
Type and Modified at their width (64, 90, 120), 687 in all; so with the pane hidden the tree has no horizontal scrollbar at the default
columns (the asset tree needs 607; Size shown adds 70, a widened Status / Type / Modified its extra width). The toolbar row fits at a
short breadcrumb (`Assets`), a longer one clips at its right end; the chip row wraps. Rows top to bottom, each bar
`EditorStyles.toolbar` high:
1. Toolbar: back `‹` and forward `›` (24 px toolbar buttons, tooltips "Back (Alt+Left, mouse button 4)", "Forward (Alt+Right, mouse
   button 5)", disabled at either end), 6 px, the breadcrumb (borderless toolbar buttons, 3 px padding, the current segment bold,
   `›` labels between), then right-aligned: the search field (Unity's toolbar search field, up to 300 px), the scope toggle
   `<zoom root name> | Whole project`, `Tree | Flat`, a `Fuzzy` toggle, an `Aa` toggle (tooltip "Match case: on (Alt+C)" / "Match case:
   off (Alt+C)").
2. Chip row: every chip as a toolbar toggle in chip bar order (the Unused chip's text and tooltip in the matrix: tooltip "Files no other
   file mentions, the configuration does not use and nothing keeps used" when Ready, else "Filters once the usages cache is ready"),
   then right-aligned a "Hide third-party" checkbox. A chip that does not fit the row (its width with the toolbar button's margins,
   within the window width less the toolbar's padding) starts a new chip row below, as the UI Toolkit window's filter bar wraps; the
   checkbox ends the last row, or takes a row of its own when it does not fit there with 6 px to spare. The body starts below the last
   chip row, so every chip and the checkbox stay reachable at the minimum width (test: at 520 px the single row was cut after
   "Animatio…", the Unused chip and Hide third-party out of reach).
3. Body: the rail (200 px), the tree, a splitter and the detail pane.
4. Footer: the text (mini label, 8 px padding, ellipsized), and right-aligned the "Follow Selection" toggle (8 px from the right,
   tooltip "A click also selects the asset in Unity (Inspector)") and 12 px left of it a "Details" toggle (tooltip "The detail pane on
   the right"). Footer text outside a search VIEW-6's; in a search (chip filter included) SRCH-9's, plus " · Unused waits for the usages
   cache, building N%" (Building) or " · Unused waits for the usages cache" (Not built, Stale) while the Unused chip is on.

The window tab's own ⋮ menu holds "Inline inspector" (INSP-15). Without a controller: "Editor services not ready" centred in grey.

**Rail.** A 200 px column, `#202020` with a 1 px `#161616` right border, its own vertical scroll; lines 20 px from 2 px below the
top: the PINNED caption, the pinned rows, the RECENT caption, the recent rows. Captions: mini bold `#a8a8a8` at x 10. A row: the folder
icon (14x14 at x 12) or the kind tag (20x13 at x 12, 8 px bold `#111`), the name at x 38, its folder dimmed (mini label `#9a9a9a`) 6
px after the name, clipped 8 px before the right edge. The row under the pointer `#2a2a2a`; the selected row `#2c5d87` while the rail
has the keys, else `#4d4d4d`, drawn only while it is the tab's focused path. A left or right press anywhere on the rail (captions too)
gives it the keys. A left press on a file selects it; a release on the same folder row zooms in, unless the pointer moved more than 6
px (a drag out, carrying that row's asset); a double-click opens; a right-click selects the row and shows the menu for it alone (its
Rename clears the search, reveals the asset in the tree and opens the tree's name field there). The rail keeps the keys while the
toolbar's buttons change.

**Tree.** Unity's IMGUI tree view with a multi-column header, rows 20 px, alternating backgrounds. Only visible rows are built: the zoom
root's children and the children of every open folder, each folder's children sorted (folders first, then the header's column, then
name). Columns:

| Column | Width | Min | Notes |
|---|---|---|---|
| Name | 320 | 120 | grows / shrinks with the tree, not hideable |
| Status | 64 | 40 | not sortable |
| Type | 90 | 50 | |
| Modified | 120 | 60 | |
| Size | 70 | 40 | hidden by default; the header's menu shows it |
| Path | 280 | 80 | flat search list only, after Name; grows / shrinks; not hideable |

- The growing columns (Name, Path) refit to the tree's width whenever the columns are wider than the tree (and can shrink) or
  narrower (and can grow), so Status / Type / Modified never end up behind a horizontal scrollbar after a narrow moment.
- Cells: the Name cell starts at the row's indent with the folder icon (16x16, 3 px in) or the kind tag (24x14, mini bold 8 px `#111`;
  Other draws none and keeps the gap), the label 28 px after the indent (rich text with the highlight in results); every other cell
  dimmed `#9a9a9a`; Status: one 14 px icon per marker every 16 px from 2 px in, tinted, with the marker's tooltip.
- A folder gets a foldout only when it has something in it. Alt+click on a foldout opens the folder and every non-empty folder below
  it. The search tree's rows hang flat under the root (no foldouts).
- No rename on a slow second click (KEY-5); the name field starts with the bare name (a file's without its extension).
- A selected asset the tree does not show (the chip filter hides it, or Hide third-party at a zoom root outside the third-party
  folders) stays the tab's selection and the pane's, but the tree selects no row for it: a reveal opens none of its hidden folders and
  the row menu does not take it along (audit: a revealed third-party asset opened hidden folders and rode along in the row menu's
  Delete).

**Detail pane.** On by default, 400 px wide, minimum 260, width set by dragging the splitter (1 px `#161616` line centred in a 4 px
grip, horizontal-resize cursor). The pane hides when the window is narrower than the rail (200) + the tree's minimum (vertical scrollbar
+ Name and Path at their minimum + the other visible columns at their width) + 4 + 260; the tree keeps that width, so the pane hides
before the tree gets a horizontal scrollbar. At the default columns the pane hides below 871 px (asset tree: 200 + 407 + 4 + 260) or
951 px (flat list, with Path's 80); below that the tree takes the body alone, and the window's minimum width (690) keeps it at its
minimum or wider. Nothing shows before the first describe.

- Layout: 12 px margins left and right, 10 px at the top. Header: the kind tag (34x24, 10 px) or folder icon, 6 px, the name (bold 15
  px `#f0f0f0`), "n selected" (dimmed) when more than one row is selected, and a folder's "Zoom in  Alt+." mini button on the right.
  The path as a selectable mini label (`#9a9a9a`, 16 px high) with a "Copy" mini button. 4 px, the pills: 20 px high, 8 px padding, 6
  px apart, 4 px between lines; plain `#353535` with `#bdbdbd` text; coloured: background = lerp(`#1f1f1f`, colour, 0.15), text =
  lerp(colour, white, 0.3) (teal `#4cc3b0`, blue `#7fa6f0`). 10 px, a 1 px `#1f1f1f` divider, 10 px.
- File pills: the markers ("Asset loader · <sub path>", teal, tooltip "Used by the configuration through the asset loader"), "<Type
  label> · <size>[ · dd MMM HH:mm]" (plain), and only once git answered yes or no the LFS pill (blue, LFS-1). Folder pills: the count
  pill, "Asset loader · N file(s)" (teal, tooltip "Files the configuration uses through the asset loader") when N > 0, "LFS · x of N
  file(s)" (blue, tooltip "git check-attr filter") only once git answered for every file below (N > 0).
- Folder body (scrolls; reset to the top for another folder): "CONTENTS BY TYPE" (mini bold `#a8a8a8`), rows 20 px: the kind tag
  (26x14, 3 px down), the type label (96 px wide at +34), a bar at +134 (6 px high, 7 px down, track `#353535`, fill `#7a7a7a`,
  ending 48 px before the right), the count right-aligned in the last 44 px (`#bdbdbd`).
- File body: the preview (170 px): the importer editor's own preview when the first editor is an importer editor (only it is
  considered), else the first editor with one, with its preview settings row above; else Unity's async asset preview on `#1f1f1f`,
  inset 8 px, repainting while it loads, the mini thumbnail when none comes. 8 px, then a scroll view (vertical only; reset to the top
  for another asset) with the sections, each a bold foldout that folds per pane (not kept): "Inspector" (with the "Open in Inspector"
  link on its right; inline inspector off: the dim line "Inline inspector off" and the link), 8 px, "Used by  N" (two spaces; "Used by
  …" while pending), 4 px, "Uses  N".
- Used by body: the note (mini label `#8f8f8f`, 16 px indent) or, without a dependency index, a warning box "Unity Search index has no
  dependencies: enable Dependencies in Preferences › Search › Indexing"; the Config store row ("Config store" at +46, the sub path
  dimmed 6 px after; no link); when the answer is ready and empty: "Always counts as used: <reason>" (dim, wrapping), "Unused: no file
  mentions it" (`#e07a76`), or "No references found by Unity Search (maybe unused)" (dim); then the rows. Reference rows (Used by,
  Uses): 20 px, the kind tag 22x14 at +16 (3 px down) or the folder icon 16 at +18, the name at +46, its folder path dimmed 6 px after;
  link cursor; a press reveals (NAV-6).
- Inspector: the pane's own editor tracker, locked, then locked on the asset alone (2.2), then rebuilt: the editors Unity's Inspector
  would build, importer editors wired to their asset. It is rebuilt when the asset or the inline setting changes, also when a new
  catalogue reloads the same path. Drawn editors: not targets hidden in the inspector, no plain `AssetImporter`, the imported asset only
  when its importer shows it; the first drawn editor gets the first-editor mark. Components draw under Inspector title bars (fold state
  shared with Unity's Inspector); the asset, its importer and a prefab's GameObject draw their header inside a non-expanding vertical
  (in a scroll view a bare header expands to the remaining height and draws nothing). One change check spans each editor's header or
  title bar and its inspector; a title bar fold clears the change it makes.
- Sizing while drawing: the view width set to the pane's content width (2.2), label width `max(width × 0.45 − 40, 120)`, wide mode
  above 330 px, hierarchy mode on; all restored afterwards, also when an editor exits the GUI. No horizontal scrollbar; wider content
  clips.
- Apply / Revert before the editors go: asked per editor through the importer editor's modified check (an importer editor sets its
  unsaved flag only while it draws, so a folded inspector would skip the question), else the unsaved flag.
- Find references opens the pane (Details on), opens Used by and scrolls to its header.

**Move to… picker.** A drop-down, width `clamp(window width − 40, 320, 560)`, 380 high, centred, 48 px below the window's top. A 26 px
caption bar (toolbar background, bold caption, 10 px padding); the query field at (10, 32), 20 high, focused on open; rows from y 58,
22 px each, as many as `(height − 84) / 22` (at least 1): the name (10 px padding) and 6 px after it the path below `Assets/` dimmed
(`Assets` itself shows `Assets`); the picked row `#2c5d87`. Up / Down move the pick, PageUp / PageDown by a page, the mouse wheel
scrolls 3 rows; a click picks, a double-click or Enter moves, Esc or a click outside cancels. The pick goes back to the first row when
the query changes. A 22 px footer (mini `#8f8f8f`): "Enter moves · Esc cancels · substring of the name, with '/' of the path", or "No
folder matches". A domain reload closes it.

**Colours.** Kind tags: Prefab `#4c9cf0`, Material `#e0955a`, Texture `#a68be6`, Model `#62c283`, Animation `#d4b13c`, Config
`#a3a3a3`, Scene `#e07a76`, Script `#7ab3e0`, Shader Graph `#5fc0c9`, VFX Graph `#d97cc4`, Audio `#b5c45a`, Shader `#8fa3c2`. Marker
tints: Teal `#4cc3b0`, Blue `#7fa6f0`. Marker icons use the dark-skin variant (`d_` + name) in the dark skin. Dim text `#9a9a9a`, notes
`#8f8f8f`, captions `#a8a8a8`.

**Keys.** Decided in the window's OnGUI before the controls see the event, in this order (the first that matches takes it):

| Key | Focus | Does |
|---|---|---|
| Mouse buttons 4 / 5 | anywhere | back / forward |
| Alt+Left / Alt+Right | anywhere, also a text field | back / forward |
| Alt+. | anywhere | zoom into the first selected folder (the tree's selection order) |
| Alt+, | anywhere | zoom out one level (nothing at `Assets`); the selection stays |
| Alt+C | the search field, or no text field being edited; no name field open | Match case on / off; its character is taken too |
| Alt+Ctrl+M | anywhere | Move to… for the selection, unless it holds nothing but `Assets` |
| Ctrl+' | anywhere | zoom to `Assets` |
| Esc, Tab (no Shift / Ctrl) | the rail; no name field open | the keys back to the tree |
| Esc | the search field, the tree or nothing; a query or a chip on; no name field open | leave the search (NAV-7); the keys to the tree |
| Enter, keypad Enter | the tree | the last clicked row: a file opens, a folder zooms in |
| F2 | the tree; the selection not only `Assets` | rename the last clicked row |
| Ctrl+Space | the tree | open / close the last clicked folder |
| Ctrl+Down / Ctrl+Up | the tree | open / close every non-empty folder among the last clicked row's siblings (in results: every folder row) |
| Edit › Delete (`Delete`, `SoftDelete`), Duplicate, Rename | the tree; the selection not only `Assets` | delete / duplicate the selection; rename the last clicked row |
| Ctrl+K | the window (shortcut `Project Browser/Search`) | focus the search field |
| Ctrl+P | the window (shortcut `Project Browser/Pin`) | pin / unpin the selection (nothing when empty) |
| Up / Down | the rail | move the rail's selection (none yet: Down the first row, Up the last; stops at the ends); selects the row |
| Enter, keypad Enter | the rail, a row selected | open it (a folder zooms in) |
| Arrows, Home / End, PageUp / PageDown, Shift / Ctrl | the tree | Unity's tree view built-ins |
| Ctrl+F | the search field | the field's own Find |
| Letters | the tree | stay with Unity (no type-to-search) |

While the tree's name field is open (F2, a naming row) only the first block (mouse, Alt keys other than Alt+C, Ctrl+') acts; the field
gets everything else.

### 5.4 UI Toolkit window

**Shape and size.** Menu `Window/Project Browser (UI Toolkit)`; tab titles end in ` · UITK`. The first window (none open) floats at
1100x680 (a side dock by LAYOUT-5: 1100 < 2.5 × 680); later ones dock next to an open one. Minimum
size per dock (test: the first window opened at Unity's 321x552 float size): side 442x320 (the top row: the Places and Folders
toggles, back / forward, the search field at its 260 px minimum with its toggles, Locate, ⋯: 434 px); bottom: Places 200 (while shown) +
Folders 260 (while shown) + the list's 480, by 320 high. The style sheet is the `.uss` next to the window's script (found through its script asset; a missing sheet logs
`Project Browser (UI Toolkit): no style sheet next to <script path>` and the window runs unstyled). Until a controller exists the whole
window is disabled with the footer "Editor services not ready".

- Rows top to bottom: the top bar (LAYOUT-2), the body (side or bottom dock, LAYOUT-5), and the filter bar (LAYOUT-3) as the window's
  bottom bar while the detail pane does not show.
- Body, bottom dock: the rail (200 px, while shown), the Folders column (260 px, while shown), the list area (rows + footer) that keeps
  a minimum width of 480 px (Status, Type, Size and Modified at their widths, the scrollbar and 120 px of Name) and never shrinks, on its
  right a 460 px column, the filter bar over the detail pane, which shrinks first; when Details is off, or the body width minus the
  shown rail, the shown Folders column and 480 is under 240 px, the column hides (test: the tree was squeezed before the pane).
- Body, side dock: the rail's 28 px strip (while Places or Folders is on) and the list area (minimum 280 px wide, 160 px high: its
  header, five rows, the footer) over a 360 px high row, the filter bar over the detail pane, which shrinks first; when Details is off,
  or the body height minus 160 is under 180 px, the row hides. The Folders flyout lies over the list area, right of the strip, as high
  as the strip and the list area.
- The views stay in place across a dock change (the window arranges the body around them): the body's direction, the Folders column
  (column or flyout), the rail's strip, the list's columns and the top bar's breadcrumb row follow the dock.
- Footer, the status bar (22 px, padding 0 8 0 4; canvas page Views v3): the view switch (VIEW-9: three 22x18 buttons, icons 12 px, in
  a 1 px `#1f1f1f` frame with radius 3; `#343434` with a `#a8a8a8` icon, the current view `#2c5d87` with a white one; no keyboard focus,
  KEY-6), 8 px, then its text (SRCH-9, VIEW-6, the Unused wait as in 5.3's footer; it ellipsizes), and while Grid shows the tile
  size slider at the right (90 px, 8 px after the text; VIEW-11).
- Search: placeholder "Search in <zoom root name> · Ctrl+K" or "Search the whole project · Ctrl+K"; "N hits" (`1 hit`) at the field's
  end while searching; Ctrl+K focuses the field and selects its text.

**Top bar** (28 px, `#2f2f2f`, 1 px `#161616` bottom border, 6 px side padding). Left to right: the sidebar toggle (22x20, icon 14 px,
tooltip "Places (Pinned / Recent)", `#2c5d87` with white icon while the rail shows), the Folders toggle (the same, a folder-tree icon,
tooltip "Folders (second-level zoom)", highlighted while the Folders column is on), back and forward (22x20, `#3a3a3a`, 1 px `#1f1f1f`
border, radius 3; disabled `#343434` with `#8c8c8c`; tooltips "Back (Alt+Left)", "Forward (Alt+Right)"), the breadcrumb (crumbs 12 px
`#a8a8a8`, the current one `#f0f0f0` bold, `›` separators `#6e6e6e`; it shrinks, clipped at its start), a spacer (none in the side
dock: the search field fills the row), the search field (460 px, shrinks to 260; 22 px high, 1 px `#454545` border, `#4c87bd` while
searching, radius 3, `#1f1f1f`; a 13 px magnifier, text `#e6e6e6`, the hit count 11 px `#8f8f8f`, the × (18x18 round `#3a3a3a`, icon
10 px, tooltip "Clear the search (Esc)", only while there is text), a 1x14 `#3a3a3a` divider, the four toggles (22x18, icons 13 px, on:
`#2c5d87` with a white icon)), the Locate button (NAV-14; 22x20, radius 3, 4 px before ⋯, the crosshair icon 13 px `#d4d4d4`, hover
`#3a3a3a`, tooltip "Reveal Unity's selection here (Alt+F1)", no keyboard focus), the ⋯ button (22x20, icon 14 px, tooltip "More
options"). Only the breadcrumb and the search field
shrink; nothing overlaps (test: toolbar items overlapped at narrow widths). The side dock's breadcrumb row: 22 px, indented 32 px, 1 px
`#262626` top border (artboard FinalSide). Toggle tooltips: "Scope: search in <root> (Alt+S) · click for the whole project" / "Scope:
whole project (Alt+S) · click to search in <root>"; "Fuzzy match: off (Alt+Z) · click to also match initials and scattered letters" / "Fuzzy match: on
(Alt+Z) · click to match the text as typed"; "Match case: off (Alt+C) · click to match case" / "Match case: on (Alt+C) · click to
ignore case"; "Hide third-party: on (Alt+H) · click to show Assets/ThirdParty*" / "Hide third-party: off (Alt+H) · click to hide
Assets/ThirdParty*".

**Line icons** (drawn on a 24x24 grid scaled to the element, stroke 2 grid units in the element's text colour, round caps and joins;
Unity's editor icons have no scope, fuzzy, match case, third-party, clock, sidebar, folder-tree, locate or view icon): Back `M15,18 L9,12 L15,6`; Forward
`M9,18 L15,12 L9,6`; Search circle (11,11) r7 and `M20,20 L16.5,16.5`; Clear `M7,7 L17,17 M17,7 L7,17`; Scope circles (12,12) r7 and
r1.5; Tree view a closed box 4..10 × 4..8, `M7,8 L7,19 L12,19 M7,13 L12,13` and two closed boxes (14..20 × 11..15, 14..20 × 17..21);
List view `M9,6 L20,6 M4,6 L5,6`, the same at y 12 and 18; Grid view four closed boxes (4..11 and 13..20, each way); Fuzzy `M3,14`
cubic to (12,14) via (6,9) (9,9), then to (21,14) via (15,19) (18,19); Match case (`Aa`) `M3,19 L7.5,5 L12,19 M4.6,14 L10.4,14`,
circle (17,15.5) r3.5, `M20.5,11.5 L20.5,19`; Third-party a closed hexagon (4,8) (12,4) (20,8) (20,16) (12,20) (4,16) and `M3,3
L21,21`; Filter (funnel) closed `(3,5) (21,5) (14,13) (14,19) (10,21) (10,13)`; Clock circle (12,12) r8 and `M12,8 L12,12 L15,14`;
Sidebar closed rectangle (3,5)-(21,19) and `M9,5 L9,19`; Folder tree (the Folders toggle) closed `(3,4) (9,4) (11,6) (21,6) (21,11)
(3,11)`, `M6,11 L6,19 L10,19 M6,15 L10,15` and a closed box 13..21 × 13..17; Folder (the strip's Folders button) a closed outline
`(3,6)` arc r2 to `(5,4)`, `(9,4) (11,6) (19,6)` arc r2 to `(21,8)`, `(21,17)` arc r2 to `(19,19)`, `(5,19)` arc r2 to `(3,17)`; Locate
(crosshair) `M12,3 L12,7 M12,17 L12,21 M3,12 L7,12 M17,12 L21,12` and circle (12,12) r4; More
three filled circles r1.8 at (5,12), (12,12), (19,12).

**Rows.** A multi-column tree view (rows 22 px) for the normal tree and the search tree (view Tree), a multi-column list view for the
List's children and the flat list (view List), and for the Grid a list view of tile rows (VIEW-11). The three share one scroll policy
(VIEW-8): one waiting scroll for the asset view.

- Tree columns Name (320, stretches), Status (64, not sortable), Type (90), Size (70), Modified (120).
  Flat columns Name 280, Path 320 (stretches; the parent folder's path), Status 64, Type 90, Size 70, Modified 120; the List shows them
  without Path, Name stretching. The side dock shows only Name and Modified (the flat list adds Path), as the FinalSide artboard; the
  bottom dock every column. Those are defaults: the user's widths, visibility (header menu) and sort are kept per dock (PERS-4).
- The normal tree is built from the shown folder's whole subtree (NAV-13: the zoom root, or the Contents folder while the Folders
  column is on) on each show (hidden third-party and the chip filter's misses left out), everything closed except the tab's open
  folders; the List from the shown folder's direct children (3.5's listing), sorted as the tree's siblings, a pending creation in the
  shown folder its first row; the search tree from the search rows by depth, fully open.
- Each show says what the scroll does (VIEW-8): Restore for back / forward, a new controller (window open, domain reload), the show after
  a catalogue swap or change (a reported move, an undo or redo among them) or the window's own rename and delete, a move or paste that
  keeps the zoom root (OPS-9) and a dock change; Top for a zoom, a new query, Show unused and another folder picked in the Folders
  column (also by a List or Grid double-click; Keep while results show); Reveal for leaving the search, a reveal, a selection that comes
  back (NAV-10), a selected new, copied or moved asset, the Folders toggle and a view switch; Keep for everything else (toggles, chips,
  sorts, a rail selection, a rename starting, a clipboard change, the tile size).
- Name cell: the folder icon (16 px) or the kind tag (22x14, radius 3, 8 px bold `#111`), then the name (folders bold), ellipsized where
  the column is too narrow, never running under the Status icons (test: names clipped hard into the Status icon at 680 px); the
  highlight as rich text. Other cells dimmed `#9a9a9a`, 4 px left padding. Status: one 14 px icon per marker (4 px apart), tinted (none
  `#bdbdbd`, teal `#4cc3b0`, blue `#4c9cf0`), tooltip "<marker tooltip> · <detail>" (INFO-3). Cut rows: the Name cell at opacity 0.45.
- Selection: the pane shows the focused (first selected) row once it settled (INSP-13). Selection colour: Unity's.
- Enter / double-click on a file opens it (open rule, 5.1); Enter on a folder zooms in (NAV-11 from results), a double-click acts per
  view (NAV-12, NAV-13). Alt+click on an expander opens or closes the whole subtree (each folder reported to the tab).
- Drag out carries paths and entity ids (title: the file name, or "N assets"); drag in as OPS-4: the view reports the entry of the
  row under the pointer (its pointer position, wherever on the row; empty space the shown folder, none among results and in the
  Folders column) and whether Ctrl (the action key) was held at the last drag event, the window answers with the drop rule (the cursor:
  move, copy or rejected, Unity's drop asking Unity for it; the folder; the label text) and on the drop moves or copies a tick later, or
  runs Unity's drop at once and selects what it added a tick later (OPS-16). The view lights the folder and draws the label (OPS-16's
  placement and style). The flat list of results and the rail reject every drop. Drop target highlight: `rgba(76, 135, 189, 0.35)`
  with a 1 px `#4c87bd` border.
- Grid (canvas page Views v3, Grid boards): rows of tiles 10 px in from the left, 8 px above each row and between tiles. A tile: 1 px
  border, padding 6 4 4 4, radius 4; the preview square (the tile size, `#1f1f1f`, radius 3; an image scaled to fit, the folder icon
  and a waiting mini thumbnail at 60 %), 3 px, the name (18 px line, 11 px `#d4d4d4`, centred), in results the folder (12 px line, 10 px
  `#8f8f8f`). The corner tag 22x13, 7 px, 3 px in from the preview's lower-left; the middle tag 34x24, 10 px; the dot 8 px round, 3 px
  in from the upper right, teal `#4cc3b0` (blue `#4c9cf0`, none `#a3a3a3`). Selected: `#2c5d87` with a `#4c87bd` border, the name white,
  the folder `#c6d7ea`; cut tiles at opacity 0.45. The list's own row hover and selection marks stay off.

**Name field.** A text field replaces the name label in the renamed row, in the Grid the tile's name line, as wide as the tile (18 px
high, `#1f1f1f`, `#4c87bd` border, `#f0f0f0` text); its text is selected on first focus. Enter accepts and Esc cancels on the first
press (the window's keys, KEY-2); focus moving to another element of the window (not another name field), or leaving the window,
accepts; a rebind keeps the field, its text and focus. A pending creation shows as a row (the Grid: a tile) at the top of its folder
with the folder icon or the kind tag of its extension. While a name field is open the row menu, dragging and drops are off in every
view: the rows, the rail (column, strip, flyout; the strip's pin icons only click) and the Folders column (audit: the rail and the Folders column still dragged and showed menus). Rename works on exactly one selected path
that is not `Assets`; one the rows do not show (the Contents folder picked in the Folders column) is revealed in the asset view first.

**Context menu.** On rows only (the asset view, the rail's rows, the Folders column's rows): none on the rail's captions, the naming row or
empty space. Unity's native menu. A right-click outside the selection selects that row first (the rail and the Folders column: that row
becomes the selection). Items as OPS-5; Rename needs exactly one selected row that is not `Assets`; Duplicate, Delete and Move to… are
off when the selection holds nothing but `Assets` (OPS-11), and so are F2, Del, Ctrl+D, Ctrl+X, Ctrl+C, Alt+Ctrl+M and the Edit menu's
commands; the Edit menu's Rename likewise needs exactly one selected row that is not `Assets` (test: Edit › Rename was enabled with
two rows selected and did nothing). Copy path, Show in Explorer and Open in new tab are always enabled.

**Actions.** The window is the only place that changes the tab or calls the controller; the views report through callbacks.
- Breadcrumb click zooms out and selects the folder it came from. Alt+. zooms into the focused row when it is a folder. Alt+. and
  Alt+, run the same actions as the row menu's Zoom in and Zoom out.
- Reveal: out of the search (query, chips, hidden selection), the asset selected as a history step, the zoom root widened (List and
  Grid with the Folders column off: moved to the asset's folder, NAV-13) without a second step, revealed. A selected new, copied or
  moved asset moves the zoom root the same way, as a history step.
- A double-click on a List or Grid folder outside results: with the Folders column on, the folder becomes the Contents folder and the
  selection (its parents opened in the column), the views shown from their top; with it off, a zoom into it (NAV-13).
- Move to…, a drop and a cut's paste select the moved assets (the first one focused), leaving the search and widening the zoom root to
  the first as a history step, unless the zoom root moved with the assets (OPS-9): then the zoom root stays (Restore) and the moved
  assets are selected where a view shows them. Assets Unity refused stay where they were and are not selected.
- Duplicate and a copy's paste select the first copy: out of the search, the zoom root widened to it as a history step, revealed once
  the catalogue has it.
- Find references: INSP-11 (the focused file selected alone, the tab shown at once with Keep).
- Open in new tab: a new window docked next to this one, its tab new: zoom root = the folder (or the file's folder, the file selected
  and focused), Hide third-party, Fuzzy and Match case taken over.
- Show unused (the folder summary): a zoom into the folder (history step), nothing selected, the search cleared, Whole project off, the
  Unused chip on; Top.
- Open in Inspector: Unity's `Selection.activeObject` = the asset (Unity's Inspector window is not opened).
- Navigate to (NAV-14: the Inspector item in the target window, the Locate button, Alt+F1): the asset revealed as a usage row's, the
  window focused, the keys in the list.
- Both ways (INSP-16): Unity's new active asset selected where the shown view holds it (no history step, Reveal), else revealed as a
  selected new asset is (out of the search, the zoom root moved to show it as a history step when it moves); the window keeps or lacks
  focus as it was. Every write of this window to Unity's `Selection` is remembered as its own.

**Detail pane** (`#2b2b2b`).
- Header (padding 14 16 12 16, 1 px `#1f1f1f` bottom border): the kind tag (34x24, radius 4, 10 px) or the folder icon (24 px), 10 px,
  the name (15 px bold `#f0f0f0`, ellipsized), a Pin / Unpin button (tooltip "Ctrl+P"; `#2c5d87` with a `#4c87bd` border while pinned),
  "Zoom in  Alt+." for a folder (buttons 22 high, `#3a3a3a`, `#e0e0e0` 11 px, 1 px `#222222` border, radius 3, 8 px apart); 8 px
  below, the path as selectable dimmed text (11 px `#9a9a9a`, ellipsized; drag-select, Ctrl+C) with "Copy" (tooltip "Copy path").
  Pane buttons take no focus; the selectable path does take focus on a click (the window's keys then reach no list until a list is
  clicked).
- Pills (8 px below; 20 px high, radius 10, 8 px side padding, 6 px apart and between lines, 11 px text, a 12 px icon 5 px before the
  text): plain `#353535` / `#bdbdbd`; teal `#203a36` / `#7fdccc`; blue `#2a3550` / `#a9c4f5` (icons tinted alike). File: the markers
  (with their icon and tooltip), "<Type text> · <size> · <modified>", "Always used" (tooltip the reason) when the file has a reason, and
  always an LFS pill: "LFS: yes · rule <pattern>" / "LFS: yes" (blue), "LFS: no", "LFS: …" (pending), "LFS: ?" (tooltip "git gave no
  answer (no git, no repository, or a timeout)"; the others "git check-attr filter"). Folder: the count pill; "Asset loader: x of y"
  (teal, icon `Linked`, tooltip "Files the configuration uses through the asset loader") when x > 0; always "LFS: N file(s)", or "LFS:
  N files, P asked…" while pending (blue when N > 0; tooltip "git check-attr filter", or when git gave no answer for U files: "git gave
  no answer (no git, no repository, or a timeout) for U files:" then the first 10 of them in tree order (Hide third-party honoured),
  one path per line, then "… and M more").
- Preview (files; 168 px high, margins 12 16 0 16, 1 px `#191919` border, radius 6, `#1f1f1f`): interactive (drag to orbit) when the main
  asset is a GameObject, Material or Mesh whose editor has an interactive preview; else Unity's asset preview in a 128x128 image,
  polled every 100 ms until it arrives or Unity stops loading it, the mini thumbnail until then. A Texture2D adds three lines (11 px
  `#9a9a9a`, 16 px left): "<width>×<height>", "<format> · sRGB" (or "Linear" when its importer's sRGB is off), "<size of its runtime
  memory> in memory".
- Sections (in a scroll view that keeps its scroll for the same target and is not reset for a new asset): a header row (26 px, padding 0
  16) with a chevron (▾ open / ▸ closed, 9 px `#8c8c8c`), the bold title (`#d4d4d4`) and a control on the right; the body 16 px in. A
  section a click closed stays closed for the next asset (per pane, not kept). "Inspector" (control: the "Open in Inspector" link,
  `#7fb6f2` 11 px); "Used by" (control: the count, `#9a9a9a`, `…` while Unity Search runs); "Uses" (the count).
- Inspector: a prefab's root components as closed foldouts (title = Unity's inspector title, `#333333`, 22 px toggle, radius 3) whose
  editor is made on first open, "Missing script" rows (`#3a2a2a`, `#e07a76`) for missing ones; textures, models and audio through their
  importer editor, linked to the asset's editor (2.2); anything else through the asset's editor marked first inspected, a material's
  header drawn above it. Edits are seen by tracking the inspected objects' serialized data (INSP-14). The same asset keeps its editors
  across a rebind (an Apply re-imports and describes again mid-edit). A main asset that does not load: "The asset does not load" (11
  px `#8f8f8f`, centred, 40 px down). Inline inspector off: a header row "Inline inspector off" (11 px `#8f8f8f`) with the link.
- Used by body: the note (11 px `#8f8f8f`, 16 px in): "From the usages cache"; "Searching… Unity Search is indexing" / "Searching Unity
  Search…"; "From Unity Search, may be incomplete"; plus ", cache building N%" / ", cache out of date"; without a dependency index a
  warning box (UI Toolkit's, warning) "Unity Search index has no dependencies: enable Dependencies in Preferences › Search › Indexing"
  in the note's place, with no cache note; the Config store row (a teal `CFG` tag, "Config store", the sub path dimmed; no link); the
  user rows; for an answer that found nothing: "None, always used: <reason>", "None: no file mentions it (unused)", or "No references
  found by Unity Search (maybe unused)" (from Unity Search). Uses: the rows, or "None". Rows: 22 px, 16 px in, the kind tag, the name
  (`#dcdcdc`), the folder path (11 px `#9a9a9a`); a link row's tooltip is its path, hover `#353535`, a click reveals.
- Folder body (padding 4 16 12 16): "CONTENTS BY TYPE" (10 px bold `#a8a8a8`, letter spacing 0.6), rows 20 px 8 apart: the kind tag
  (26 wide), the type label (90 wide, `#dcdcdc`), a bar (6 px, radius 3, `#353535`, fill `#7a7a7a`), the count (34 wide,
  right-aligned, `#bdbdbd`). Then "UNUSED IN THIS FOLDER" (16 px above) and a 26 px row (`#333333`, radius 3): "Files no other file
  mentions, from the usages cache" (Ready) / "Usages cache building N%, the list waits for it" / "Usages cache not ready, the list waits
  for it", and a "Show unused" button (tooltip "Zooms in here with the Unused chip on"); while Building a 6 px progress bar (fill
  `#4c9cf0`) below.

**Move to… picker.** A drop-down 330x360, centred, 64 px below the window's top, with the browser's style sheet (`#2f2f2f`, 1 px
`#191919` border). A header (padding 10 12 8 12): the caption (bold `#f0f0f0`) and a 26 px field (placeholder "Folder", `#4c87bd`
border, radius 4). Rows 26 px (padding 0 12): the folder icon, the name (`#e0e0e0`), the path below `Assets/` (11 px `#9a9a9a`; empty
for `Assets`). Empty query: every folder in tree order (`Assets` first unless refused); typed: the search's ranking (`Assets` never
listed). The folders the move refuses for one of the assets are left out (OPS-9; the drop rule). The best
match is highlighted; Up / Down move it (stopping at the ends), Enter or a double-click chooses, Esc or a click elsewhere closes; no
line when nothing matches. The chosen folder goes to the window after the picker closed. Rows hold paths, so a rebuild while it is open
changes nothing. Footer "Enter moves · Esc cancels · same matching as search" (11 px `#9a9a9a`, padding 8 12). A domain reload closes it.

**Colours and tokens.** Root `#1c1c1c`, text `#d4d4d4` 12 px. Kind tags: Prefab `#4c9cf0`, Material `#e0955a`, Texture `#a68be6`, Model
`#62c283`, Animation `#d4b13c`, Config `#a3a3a3`, Scene `#e07a76`, Script `#7ab3e0`, Shader Graph `#b58ad6`, VFX Graph `#e0b45c`, Audio
`#4cc3b0`, Shader `#c77dbb`, Other `#6e6e6e`. Tags tinted by a marker colour: none `#a3a3a3`, teal `#4cc3b0`, blue `#4c9cf0`. List area
`#262626`; column header `#2d2d2d`, `#a8a8a8` 11 px; footer `#2d2d2d`, 1 px `#1a1a1a` top border, `#a8a8a8` 11 px, 10 px padding.
Rail `#202020`, 1 px `#161616` right border, 2 px vertical padding; rows 20 px (padding 0 8 0 12), captions 10 px bold `#a8a8a8`
(letter spacing 0.6, padding 0 10), folder icon 14 px (6 px after), tag 20x13 7 px, the folder text 11 px `#9a9a9a` 6 px after the name
(`#c6d7ea` on the selected row); strip 28 px wide, clock, Folders and pin buttons 24x22 (clock and folder icons 13 px; open:
`#2c5d87`, white), a 16x1 `#3a3a3a` divider; flyout `#202020`, 1 px `#4c87bd` border, padding 2 0 6 0. Folders column `#232323`, 1 px
`#161616` right border (the flyout: 230 px, 28 px from the lists' left, 1 px `#4c87bd` border); header "Folders" 22 px, `#2d2d2d`, 11 px bold `#a8a8a8`, padding 0 10; counts 10 px `#8f8f8f` 6 px after the name; dimmed rows: icon
opacity 0.4, name `#8f8f8f`; cut rows opacity 0.45. Details column `#2b2b2b`, 1 px `#161616` left border (side dock: top border).
Filter bar in 5.5 (LAYOUT-3).

**Keys.** Decided on the window root before the views (trickle-down), in this order (the first that matches takes the key whole: its
character half and its navigation event reach no one, KEY-8). "List" = the asset view or the Folders column.

| Key | Focus | Does |
|---|---|---|
| Down, PageDown, PageUp | the search field | run a waiting query now, select the best hit (else the first row) when nothing is selected, centre it, focus the list |
| Up | the search field | nothing |
| Enter, keypad Enter | the search field | run a waiting query, select as Down does, open the selection as Enter in the list; a zoom focuses the list |
| Tab | the search field | focus the list |
| Alt+S / Z / C / H | the search field, or no text field | Whole project / Fuzzy / Match case / Hide third-party on or off |
| Esc, Tab | the rail, its flyout or the Folders flyout | close the flyout, focus the list |
| Enter / Esc | an open name field | accept / cancel the name (first press) |
| any other key | a text field (Esc too while a name field is open) | the field's own |
| Tab, Right (when Right does not open the folder: it has no subfolders or is open) | the Folders column | show a pick still waiting for its settle, select a row of the asset view as the search field's Down does, focus the asset view |
| Tab | the asset view, the Folders column on screen | the Contents folder is the selection again, focus the Folders column |
| F2 | a list | rename the selection (one path, not `Assets`) |
| Alt+Ctrl+M | anywhere but a text field | Move to… for the selection |
| Alt+1 / Alt+2 / Alt+3 | anywhere but a text field | the Tree / List / Grid view (VIEW-9) |
| Alt+F1 | anywhere but a text field | reveal Unity's selection here, as the Locate button (NAV-14) |
| Alt+Left / Alt+Right | anywhere but a text field | back / forward |
| Alt+. | a list | zoom into the focused folder |
| Alt+, | anywhere but a text field | zoom out one level, selecting the old zoom root |
| Ctrl+' | anywhere but a text field | zoom to `Assets`, selecting the old zoom root |
| Esc | the search field, or a list while searching | leave the search (NAV-7; with no search from the field: just focus the list), focus the list |
| Esc | a list, no search, a cut on the clipboard | cancel the cut |
| Shift+Tab | a list | focus the search field |
| Backspace | a list, the query not empty | delete the query's last character, focus the field with the caret at the end |
| Ctrl+Down / Ctrl+Up | the tree, a row selected | open / close every folder among the selected row's siblings |
| Ctrl+Space | the tree, a row selected | open / close the selected folder |
| Enter | a list | open (5.1; a folder zooms in, in every view); the Folders column: zoom into the folder (the flyout closes) |
| Edit › Delete, Duplicate, Rename, Cut, Copy, Paste (Del, Ctrl+D, F2, Ctrl+X, Ctrl+C, Ctrl+V) | a list, not a text field; the selection not only `Assets` (Paste: the drop rule allows the target) | run on the selection |
| Ctrl+K | the window (shortcut `Project Browser (UI Toolkit)/Search`) | focus the search field, its text selected |
| Ctrl+I | the window (shortcut `Project Browser (UI Toolkit)/Details pane`) | Details pane on / off |
| Ctrl+P | the window (shortcut `Project Browser (UI Toolkit)/Pin`) | pin / unpin the selection |
| Mouse buttons 4 / 5 | anywhere | back / forward |
| Up / Down, Shift / Ctrl, Right / Left, Home / End, PageUp / PageDown | a list, the rail | the views' built-ins (the rail skips its captions) |
| Up / Down, Left / Right, Home / End, PageUp / PageDown, Shift; Enter | the Grid | a row, a tile, the first / last tile, a page of rows, extending the range; open (VIEW-11) |

The views' own navigation for Alt+Left / Right and Ctrl+Up / Down and their submit on Ctrl+Enter or Ctrl+Space are stopped; a cancel
(Esc) never reaches the rows, the Folders column or the rail's list (it would clear their selection).

### 5.5 UI Toolkit window: final layout

The owner's decided layout for the UITK window; the screen spec is the Design canvas page "Final layout" (artboards FinalBottom,
FinalBottomTree, FinalSide, FinalComponents, FinalComponentsFlow; in the repo in [Documentation~/Mockups](Documentation~/Mockups/README.md)).
It replaces the two-row toolbar, the chip row, the footer toggles and the Pinned / Recent tree sections. Sizes and the pane-hide rule
per dock: 5.4.

- **LAYOUT-1** Places rail: Pinned and Recent leave the tree for a rail, its own column (200 px) with its own scroll, left of the asset
  view: Pinned, then Recent (NAV-3). A click gives the rail the keys (no shortcut does); Esc or Tab in it go back to the list. The tree
  never shifts when something becomes recent. In the side dock the rail collapses to a 28 px strip: the clock button (tooltip "Pinned
  and recent", highlighted while the flyout is open), the Folders button (LAYOUT-8), a divider, the pinned items as icon buttons
  (tooltip: the path; a click acts as a click on the row). The clock opens the full Pinned + Recent list as a flyout over the tree: 230
  px wide, 28 px from the window's left at the body's top, as high as its rows (20 px each) up to the body's height, with the keys. It
  closes on Esc or Tab in it, a press outside the rail and the flyouts, a zoom or an open from it, the clock, the Folders button (one
  flyout at a time), a change to the bottom dock, or the sidebar toggle hiding Places. The rail keeps its selected row by section and path while it stays the focused path, else it drops it; a key landing on a
  caption goes on to the next row in its direction (else back the other way); a click on a caption keeps the selection. The IMGUI
  window has the same rail (full rail, no strip); neither window keeps Pinned / Recent tree sections.
- **LAYOUT-2** One top row, 28 px: the Places and Folders toggles (LAYOUT-7, LAYOUT-8), back / forward, the breadcrumb, the search field. At the field's end:
  the hit count, a **×** (only while there is text; the same as Esc), a divider, then the four search toggles as icons inside the field:
  Scope (zoom root / whole project, Alt+S), Fuzzy (Alt+Z), Match case (Alt+C, SRCH-11), Hide third-party (Alt+H); how results show is
  the view's (VIEW-10). Then the Locate button (NAV-14) and the **⋯** button. In the side dock the breadcrumb moves to its own 22 px
  row under the search row, indented 32 px (no room at 460 px), and the search field fills the top row (test: an empty spacer took
  half the free room).
  - A toggle is highlighted while on (whole project, fuzzy, match case, hide third-party); its tooltip says its name, key, state and
    what a click does (5.4).
  - The side dock's minimum (442) holds the row with four toggles and Locate: the field's 260 px minimum keeps about 75 px for the
    text while searching with a four-digit hit count and the ×.
  - The Alt keys act from the search field and from anywhere else in the window but another text field.
- **LAYOUT-3** Type filters are filter badges in the rows' tag colours, one per chip with a tag, in chip bar order: TX Textures, MT
  Materials, FBX Models, PF Prefabs, GP Game prefabs, SC Scenes, SO Configs, AU Audio, AN Animations. One 28 px row: the badges, Clear,
  a spacer, the file count. The row sits on top of the details pane; only when the details pane is hidden it becomes the window's
  bottom bar, with a funnel icon at its start. Behaviour as FILT-5: badges without text keep the expand state and hide the files they
  miss and empty folders; typing expands to every result.
  - A badge: 28x22, radius 3, transparent, hover `#333333`; on: `#2c5d87` with a 1 px `#4c87bd` border; its kind tag inside; a zero
    count dims the tag (opacity 0.45). Tooltip "<label> · <count>". Clear: 20 px, `#7fb6f2` 11 px (hover `#a9cdf6`), tooltip "Turn every
    filter off", disabled (`#6e6e6e`) while no chip is on. The count: 11 px `#9a9a9a`. The row: `#262626`, 1 px `#1a1a1a` bottom border,
    8 px side padding; as the bottom bar `#2a2a2a` with a 1 px `#161616` top border.
  - Counts (3.5's badge counts) over the files below the search's scope (the zoom root, or `Assets` while results show with Whole
    project on), Hide third-party honoured, that the query matches. The file count = "N files" (`1 file`) with no chip on, else "<the
    files the chips pass> of N files"; while the Unused chip is on it starts with "Unused · ". The counts come from the search (core),
    not the window.
  - Clear turns every chip off, Unused included (Keep).
  - The GP badge wears the prefab colour (its chip's kind).
  An Unused mark in the badge row is on the backlog; until then the UITK window has no Unused badge. The Unused filter stays reachable
  through the folder summary's "Show unused"; Clear or Esc turn it off.
- **LAYOUT-4** The ⋯ menu, Unity's native menu below the button: "Details pane" (shows `Ctrl+I`) and "Inline inspector" (INSP-15),
  each checked while on and stored with the window; a separator; a disabled "Control Unity selection" caption over "Off", "Browser →
  Unity", "Both ways" (INSP-16, tab state; the current one checked); a separator; a disabled "Layout" caption over "Auto (by window
  shape)", "Side (tree over details)", "Bottom (columns)" (stored with the window; the current one checked). No "Bottom dock" group: the
  Folders toggle (LAYOUT-8) is the one switch for the Folders column.
  - Ctrl+I is a shortcut of the window, so it also works from a text field. Find references turns the pane on.
  - Details off hides the pane and builds nothing for it; turning it on describes the focused asset again.
  - Layout acts at once (LAYOUT-5).
- **LAYOUT-5** Layout from the window's shape (Auto), decided whenever the window's size changes: width ≥ 1100 px and width ≥ 2.5 ×
  height = bottom dock, else side dock, with 10 % hysteresis so a resize near the line does not flip back and forth: a side dock turns
  bottom on or over the line; a bottom dock stays bottom until the window is under 90 % of the line in either measure (width < 990 px,
  or width < 2.25 × height), then turns side. The window's size is its content size (the root element's layout). The Layout setting Side
  or Bottom overrides Auto. Switching keeps the same view instances (the window arranges the body around them); selection, scroll
  position (VIEW-8's anchor: Restore, applied once the new dock has laid out) and expand state survive, also over a resize that crosses
  the line in one step; the views show the same folder in both docks (NAV-13). The views know the dock only through what the window
  hands them: the rail's strip, the list's columns, the top bar's breadcrumb row.
  - Side dock (artboard FinalSide): the top row without the breadcrumb, the breadcrumb row, then the rail's strip beside the list (the
    Folders flyout over it), the filter bar over the details pane below them; the list shows Name and Modified.
  - Bottom dock (artboards FinalBottom, FinalBottomTree): the top row with the breadcrumb, then the full rail, the Folders column while
    on, the list, and on the right the filter bar over the details pane; the list shows every column.
- **LAYOUT-7** (owner) A sidebar toggle at the far left of the top row, before back / forward, as in Rider: a sidebar icon (a window with
  its left panel split off), highlighted while the rail shows, tooltip "Places (Pinned / Recent)". In the bottom dock it shows or hides
  the 200 px rail column (the window's minimum width and the details pane's room follow); in the side dock the strip's Places part (the
  clock, the divider and the pins; hiding it closes the Places flyout; the strip stays while Folders is on, LAYOUT-8). It never takes
  keyboard focus (KEY-6). Stored with the window, shown by default.
- **LAYOUT-8** (UITK, owner: "two columns") Places and Folders are two columns, each with its own toggle at the top row's left:
  LAYOUT-7's Places toggle, then a Folders toggle (a folder-tree icon, highlighted while shown, tooltip "Folders (second-level zoom)",
  no keyboard focus). Both are stored with the window; Places is shown and Folders hidden by default. The Folders column is NAV-13's.
  - Bottom dock (canvas page Views v3): Places (200 px), then Folders (260 px), then the views; the window's minimum width is the shown
    columns plus the list's 480 (5.4). The Folders toggle is the only switch for the Folders column; the ⋯ menu has no "Bottom dock"
    group.
  - Side dock: the strip shows the clock, then a Folders button (a folder icon, tooltip "Folders") while Folders is on, then the pins;
    with Places off and Folders on it shows the Folders button alone. The button opens the Folders column as a flyout over the views
    (230 px, right of the strip, as high as the strip, with the keys), highlighted while open; one flyout is open at a time. It closes
    as the Places flyout does: Esc or Tab in it, a press outside the strip and the flyouts, Enter (a zoom) from it, the button, the
    clock, a change to the bottom dock, or the Folders toggle turning Folders off; a pick in it leaves it open. The views show the
    Contents folder while Folders is on, flyout open or not.
  - The top row, at full: the two toggles, back / forward, the breadcrumb, the search field with four toggles (no Results tree / flat,
    VIEW-10), the Locate button (NAV-14), ⋯; the ⋯ menu: Details pane, Inline inspector, the "Control Unity selection" group
    (INSP-16), Layout (LAYOUT-4).
  - Stored with the window besides LAYOUT-7's: Folders shown, the Contents folder and the tile size (VIEW-11); the
    view and Control Unity selection are tab state (3.4).

### 5.6 Empty and error states

| State | IMGUI | UITK |
|---|---|---|
| No controller (editor services not ready, a failing provider 3.8) | "Editor services not ready", centred grey; nothing else | the window disabled, footer "Editor services not ready" |
| Search with zero hits | empty tree; footer "0 hits in 0 folders"; title `Search: <query>` | empty rows; footer and field "0 hits"; the selection hidden (stand-in none), the pane shows the shown folder's summary |
| Empty zoom root | empty tree; footer "0 items in <name> · M selected" | empty rows; footer "0 items in <name> · M selected" |
| Folder summary of an empty folder | "0 items · 0 folders · 0 B"; no contents rows; no LFS pill | "0 items · 0 folders · 0 B"; no contents rows; "LFS: 0 files" |
| Empty Contents folder (Folders column on) | - | empty rows; footer "0 items in <name> · M selected" |
| Empty pins or recents | both captions, no rows | both captions, no rows (the strip: only the clock) |
| Nothing selected | the pane shows the zoom root's summary | the first row is selected (NAV-9); the pane shows it |
| Usages cache Not built / Building / Stale | the Unused chip's wait text, dimmed; footer wait; Used by from Unity Search with its note | footer wait; Used by from Unity Search; the folder's "Usages cache …" line and bar |
| No dependency index | a warning box under Used by | the same warning box |
| Unity Search pending | "Used by  …"; "Searching Unity Search…" | count `…`; "Searching Unity Search…" |
| Git missing or failed (LFS Unknown) | no LFS pill; a folder shows none | "LFS: ?"; a folder "LFS: N files" with the no-answer tooltip listing up to 10 files |
| Asset does not load | no preview, no inspector | "The asset does not load" |
| Inline inspector off | "Inline inspector off" + link; asset preview | the same |
| Style sheet missing | - | logged; unstyled |
| Reflection member missing | 2.2 | 2.2 |
| Catalogue rebuild failed | logged; the old catalogue stays | the same |

## 6. Components and flows

```
  IMGUI window ──┐                       ┌─ tab state (one per window, serialized with it)
  UITK window ───┤                       │
                 └──► controller ────────┼─ asset catalogue ───── usages cache ──► Library/MultiBrowserUsages.bin
                     (one per host       │      │    ▲                   └──► Unity Search ref: (fallback)
                      container, found   │      │    └─ Darkie data provider ──► asset loader, configuration
                      through the host   │
                      seam, owns Unity   ├─ LFS lookup ──► git check-attr
                      hooks)             ├─ clipboard (cut / copy, shared by the windows)
                                         ├─ settings repository ──► EditorUserSettings
                                         └─ create menu hack ──► hidden Unity Project window
  search: a static function over the catalogue, called by the windows and the Move to… pickers
```

### 6.1 Parts

- **Browser window** (IMGUI, UITK): draws one tab and turns clicks and keys into tab changes and controller calls. Owns only UI state:
  the name field, folds, column widths, scroll, the pane's editors. Polls the counters each update (5.2). The UITK window also hears
  Unity's selection changes while it lives (INSP-16). Main thread.
- **Tab state**: where one tab is and what it shows (3.4): plain serializable data with its steps. Never touches assets. Shared by
  both windows.
- **Controller**: the one API the windows use; a service of Darkie's editor container, constructor-injected with the Darkie data
  provider, created on a window's first ask through the host seam, disposed with the container. Exposes its parts as read-only fields
  (catalogue, LFS lookup, settings, clipboard, the moves log) and has methods only for work across parts: describing an entry for the
  pane (3.6), every entry's file count per catalogue version and Hide third-party (the Folders column's counts), move, rename, delete,
  duplicate (next to itself or into a folder), paste (the clipboard's cut assets moved, its copied ones duplicated into a folder) — all
  refusing `Assets` through one public rule the windows read too; move and rename register with Unity's internal asset-move undo
  first, looked up once in its constructor (2.2, OPS-15), delete remaps pins, recents and the clipboard — Unity's Project window drop
  onto a folder with the assets it added (OPS-16), the Create item list, starting, polling and finishing a creation, and navigate to
  (NAV-14: a request with a version the UITK windows poll, the window focused last and the connected windows' count they report, a
  window opened when none is connected). Owns the Unity hooks, subscribed in its
  constructor and unsubscribed in its dispose: the editor update, project changed, one import-callback relay, which follows every
  reported move (pins, recents, clipboard, catalogue, moves log: OPS-15), Unity Search's "search-index-ready" event (2.2) and the
  Inspector's property menu (NAV-14). Every update it polls the usages cache (and starts its build when due, INFO-5),
  the LFS lookup and the catalogue rebuild.
- **Asset catalogue**: the mirror of Unity's asset state with Darkie's data merged in (3.1). Read side: dependencies (AssetDatabase,
  instant), usages (the usages cache, never blocks, user paths turned into entry indices in tree order), unused, markers, the shown
  count of a subtree, and the drop rule (a drop's action and folder; the folder a paste onto an entry goes into, or none: OPS-4). Built on a background
  thread from the main thread's reads and swapped in whole; every reported move and the browser's own delete update it in place on the
  main thread (OPS-13); windows compare versions because entry indices change.
- **Usages cache** (behind the catalogue): guid → paths that mention it, and per path its record (sizes, dates, mentioned guids,
  importer guids). Background build and re-reads; the main-thread poll takes results over, asks importer dependencies in 8 ms slices,
  applies queued deletes / moves / reads, saves. State, progress, the next build's due time and a version (3.9). The Unity Search
  fallback lives here.
- **Search**: static functions over the catalogue (3.5): the run into a caller-owned output, the score, the chip filter, the rail rows,
  the folder and children listings, the badge counts, the third-party rule for a scope root, the chip lookup by label. Holds nothing
  between calls; catalogue data only, no AssetDatabase.
- **Auto dock rule**: the bottom or side dock for a window's size and the dock it shows now (LAYOUT-5). A pure function in the core,
  tested headless.
- **LFS lookup**: per-path state cache, a queue, one running git batch, the parsed `.gitattributes` rules, a version.
- **Settings repository**: pins and recents, one guarded JSON blob, a version.
- **Clipboard**: the assets the last cut or copy took and whether it was a cut, a version; follows every reported move and our own
  deletes (OPS-14). In memory only.
- **Darkie data provider** (3.8).
- **Create menu hack** (2.4): static state, one creation at a time, an owner window.

**Inside a window: shell and views.** A window splits into a shell and views. Per UITK window in the final layout (5.5): the shell,
the top bar, the rail (with its flyout, which the shell places), the Folders column (a column or a flyout, which the shell places),
the rows (the shown folder's tree, the List's children or the Grid's tiles, the search tree, the flat list or the Grid's results; with
the scroll policy of VIEW-8), the filter bar and the detail pane. The status bar's view switch and tile size slider are the shell's
own.
Views draw what the shell gives them (a view model) and report what the user did (callbacks); they learn of the dock only through
their view model (the rail's strip, the rows' columns and shown folder, the top bar's breadcrumb row). Only the shell changes window and tab state, decides what an action does (one arbiter
for keys, clicks and settings, and the dock) and calls the controller. Asset rules (matching, counting, listings, references, the drop
rule, file operations) live in the shared parts, never in a view; the shared row pieces (the row menu, drag out) read the core's
public rules (`Assets` never changes, the Create item list) directly. The IMGUI rail, tree, pane and menu report through the window's
collected actions (PERF-11), except that the IMGUI tree writes the open folders into the tab and opens its own name field from the
menu's Rename. Both rails take their rows from the search.

### 6.2 Key flows

**Window open and first build.**
1. The window asks the host seam, which reads the active editor container; the first ask creates the controller.
2. The controller builds the catalogue synchronously on the main thread, then starts the usages cache build in the background: loads
   the saved file, walks `Assets`, keeps records whose size and dates match, reads the rest on 8 threads.
3. The window shows its tab. Used by answers come from Unity Search until the cache is Ready; Unused waits and shows progress.
4. The cache poll takes the build over, asks the model and SpeedTree files' importer dependencies in 8 ms slices, turns Ready, clears
   the Unity Search answers, saves.

**Search.** The window updates the tab's query (UITK after 120 ms), looks up the chips that are on by label, runs the search into its
reused output (or, with chips and no query in the Tree view, the chip filter of the normal tree), and shows the rows; a moved catalogue (or
moved usages with Unused on) runs it again.

**UITK layout.** The window's size changes → the shell asks the Auto dock rule with the dock it shows (or takes the Layout setting) →
on a new dock it switches the body's arrangement, the Folders column (column or flyout), the list's and the window's minimum, and shows
the tab again (Restore). The Places toggle shows or hides the rail and redoes the same arrangement; the Folders toggle too, and shows
the tab again with the views on the Contents folder or the zoom root (Reveal). The body's size change then decides whether the details
pane fits (5.4) and where the filter bar sits. A folder picked in the Folders column becomes the Contents folder and the selection (an
arrow key's pick 120 ms after the last move); the rows show its subtree and the Folders column the zoom root's folders through the
search's listing, counted and dimmed by the controller's file counts or, while searching, the search's per-entry hits.

**UITK views.** The status bar's view switch or Alt+1 / 2 / 3 → the shell sets the tab's view (for Tree it first opens the folders down
to the selection, or to the one a List stand-in hid) and shows the tab again (Reveal) → the rows show the shown folder as its tree
(Tree) or as its direct children through the search's listing (List as rows, Grid as tiles), and results as the search tree (Tree),
the flat list (List) or ranked tiles (Grid); the footer counts what the view lists. A selection List or Grid does not hold gets a
stand-in. A List or Grid double-click on a folder raises its own action: the shell picks the folder in the Folders column while it is
on, else zooms into it. A reveal, leaving a search among them, with the Folders column off in List or Grid zooms into the asset's
folder instead of widening the zoom root. The Grid cuts its tiles into rows by its width and the tile size, which the slider and
Ctrl+wheel set in the shell (shown again with Keep).

**Selecting an asset.** The window sets the tab's selection and focused path (UITK: the pane waits for the settle after a key move),
then describes the focused entry once (3.6): markers, usages (cache, or a Unity Search query that answers Pending and lands later),
dependencies and LFS state (queued if unknown); for a folder the summary and the LFS count. When the usages or LFS version moves, it
describes again.

**Project change or save.** Unity's import callback hands imported, deleted and moved paths to the usages cache (re-read, drop,
re-key) and marks the catalogue dirty (when any path came); project changed marks it dirty too and clears the LFS answers. Moved paths
inside `Assets` (the browser's own, an undo or redo, Unity's Project window; OPS-15) are followed in the callback itself, the files a
folder's move carries left out: pins, recents and the clipboard remap, the catalogue follows in place (a synchronous rebuild when it
lacks a path, OPS-13) and the moves go onto the moves log. Each window, in its next update or show, remaps its tab (UITK: and the
Contents folder) with the moves after the count it read last, then sees the catalogue's new version and shows its tab again (Restore).
The next update reads the AssetDatabase and Darkie's data, starts the background rebuild, and swaps it in when done; windows see the
new version and show their tab again. Unity Search's "index ready" clears its cached answers.

**Rename, move, delete through the browser.** The window calls the controller. For a rename or move it registers the source paths
with Unity's asset-move undo, then calls the AssetDatabase; Unity runs the import callback inside each move, which follows it as
"Project change or save" says (a few ms; OPS-13's fallback rebuilds synchronously), so pins, recents, the clipboard, the catalogue and
the moves log have the change when the call returns. For a delete the controller remaps pins, recents and the clipboard itself and has
the catalogue follow in place. A running background rebuild is dropped and one is due at the next update. The window remaps its tab
from the moves log (a delete: with each deleted path) and selects the result. The background rebuild swaps in the full catalogue, equal
to the updated one but for the changed folders' dates and Darkie's data of assets moved into or out of the loader root.

**Undo and redo of a rename or move.** Ctrl+Z / Ctrl+Y anywhere in Unity: Unity moves the files back (or again) and runs the import
callback inside the undo or redo, which follows the moves as the browser's own; each window remaps its tab from the moves log in its
next update and shows it again (Restore), selecting nothing new.

**Drag in, cut and paste (UITK).** A view reports the entry of the row or tile under the pointer and Ctrl; the window asks the catalogue's
drop rule for the action and hands back the cursor, the folder and the label text (the view lights its row and draws the label at the
pointer). On the drop the window calls move, or for a copy the controller's copy into the folder, a tick later and selects the moved
assets or the first copy. Unity's drop (Explorer files, Hierarchy objects): on each drag update the window asks the controller's Unity
drop, which asks Unity's Project window drop on the folder's hierarchy property, for the cursor; on the drop, inside the drop event,
the controller lists the folder on disk, runs Unity's drop (Unity copies and imports the files, or makes the prefabs; the import
callback marks the catalogue for its next rebuild), lists the folder again and hands back the new assets Unity knows; the window names
the label and a tick later selects them. Ctrl+X / Ctrl+C put the selection on the controller's clipboard; every window sees its version move and dims the cut rows.
Ctrl+V: the window checks the target with the drop rule (also to validate the Edit menu item), then calls paste: a move for a cut (the
clipboard empties), a duplicate into the folder for a copy.

**Usages fallback.** Cache not Ready: the cache checks Unity's internal "supports find dependencies" (no dependency index → source None,
status NoDependencyIndex), else starts a Unity Search request with `ref:"<path>"` on `asset` + `scene`, caches the hits per guid, moves
the version. Any import callback or "index ready" clears the cached answers.

**Create.** The window starts the creation with the menu path, target folder and itself as owner. Naming: the window clears its search,
selects and opens the folder, shows the naming row with Unity's default name. Armed (template window): the owner checks each update
until the pick arrives, then names. Enter: the creation ends with the name at a free path; the window selects it. Esc / blank: ends
cancelled. The import then rebuilds the catalogue.

**Navigate to (UITK).** A UITK window taking focus (or connecting with focus) sets itself as the controller's target window; connecting
and leaving (closing, a domain reload, a new controller) move the controller's count of connected windows, and the target that leaves
clears it. The Inspector's right-click on an object field holding an asset under `Assets` runs the controller's property menu hook,
which adds "Show in Project Browser"; its click stores the path and moves the navigate to version. Each UITK window's next update sees
the version move: the target, or with none set the first window to update (which becomes the target), reveals the asset (out of the
search, a history step, the zoom root or the Contents folder moved, NAV-13) and focuses itself; the others note the version. With no
window connected the controller also runs the UITK menu item; the new window, the first to connect, takes the request. The last window
to leave drops a request none took. The Locate button and Alt+F1 reveal Unity's active object in their own window.

**Both ways (UITK).** Every write of a window to Unity's `Selection` remembers the object as its own. Unity's selection changes: each
window on Both ways, unless the new active object is its own or a creation runs, selects an asset under `Assets` where its view shows
it, else reveals it.

## 7. Acceptance fixtures

Headless cases (PERF-10) with their exact expected results; a reimplementation passes them all. A trailing `/` marks a folder. Rows read
`<depth> <label>` with the highlighted characters in `[brackets]`; flat rows have depth 0, written without it.

### 7.1 Search fixture

```
Assets/
Assets/Source/
Assets/Source/SpearHat/
Assets/Source/SpearHat/Core/
Assets/Source/SpearHat/Core/Buildings/
Assets/Source/SpearHat/Core/Buildings/BarracksSystem.cs
Assets/Source/SpearHat/Core/Buildings/BuildingArmorRegenRate.asset
Assets/Source/SpearHat/Core/Buildings/Sentrytower.asset
Assets/Source/SpearHat/Core/Buildings/ThrowerRange.cs
Assets/Source/SpearHat/Core/Buildings/TowerTargeting.cs
Assets/Source/SpearHat/Core/Buildings/WatchTower.cs
Assets/Source/SpearHat/Core/PBTest.cs
Assets/Source/SpearHat/Core/PrefabBaseTool.cs
Assets/Source/SpearHat/Prefabs/
Assets/Source/SpearHat/Prefabs/Barricades/
Assets/Source/SpearHat/Prefabs/Barricades/Fence.prefab
Assets/Source/SpearHat/Prefabs/Buildings/
Assets/Source/SpearHat/Prefabs/Buildings/Barracks.prefab
Assets/Source/SpearHat/Prefabs/Buildings/Barracks_Albedo.png
Assets/Source/SpearHat/Prefabs/Buildings/Barracks_Mat.mat
Assets/Source/SpearHat/Prefabs/Buildings/Tower.prefab
Assets/Source/SpearHat/Prefabs/Buildings/_Variants/
Assets/Source/SpearHat/Prefabs/Buildings/_Variants/Barracks_Ruined.prefab
Assets/Source/SpearHat/Prefabs/UI/
Assets/Source/SpearHat/Prefabs/UI/Buttons/
Assets/Source/SpearHat/Prefabs/UI/Buttons/BuildBarracks_Button.prefab
Assets/Source/SpearHat/Prefabs/Unbarred.prefab
Assets/ThirdParty_Rocks/
Assets/ThirdParty_Rocks/Barrel.prefab
```

Scope root `Assets`, Hide third-party on, Fuzzy and Match case off, no chips, unless the case says otherwise. "Tree" = the search tree,
else the flat list. P = `Assets/Source/SpearHat/Prefabs`.

| Case | Expected rows, in order |
|---|---|
| `tower` | `[Tower].prefab`, `[Tower]Targeting.cs`, `Watch[Tower].cs`, `Sentry[tower].asset` |
| `prefab` | `[Prefab]s`, `[Prefab]BaseTool.cs` |
| `.prefab` | none |
| `pbt` | `[PBT]est.cs` |
| `"acks_"` | `Barr[acks_]Mat.mat`, `Barr[acks_]Albedo.png`, `Barr[acks_]Ruined.prefab`, `BuildBarr[acks_]Button.prefab` |
| `test` | `PB[Test].cs` |
| `buildings/barr` | `[Barr]acks.prefab`, `[Barr]acks_Mat.mat`, `[Barr]acksSystem.cs`, `[Barr]acks_Albedo.png` |
| `pref/barr` | none |
| `s/barr` | `[Barr]icades`, `[Barr]acks.prefab`, `[Barr]acks_Mat.mat`, `[Barr]acksSystem.cs`, `[Barr]acks_Albedo.png`, `[Barr]acks_Ruined.prefab`, `Fence.prefab` |
| Fuzzy `tower` | `[Tower].prefab`, `[Tower]Targeting.cs`, `Watch[Tower].cs`, `Sentry[tower].asset`, `[T]hr[ower]Range.cs` |
| Fuzzy `barr` | `[Barr]icades`, `[Barr]acks.prefab`, `[Barr]acks_Mat.mat`, `[Barr]acksSystem.cs`, `[Barr]acks_Albedo.png`, `[Barr]acks_Ruined.prefab`, `Build[Barr]acks_Button.prefab`, `Un[barr]ed.prefab`, `[B]uilding[A]rmor[R]egen[R]ate.asset` |
| Fuzzy `pbt` | `[PBT]est.cs`, `[P]refab[B]ase[T]ool.cs` |
| Fuzzy `bt` | `P[BT]est.cs`, `Prefab[B]ase[T]ool.cs`, `[B]u[t]tons`, `[B]arracks_Ma[t].mat`, `[B]arracksSys[t]em.cs`, `[B]uildBarracks_Bu[t]ton.prefab`, `[B]uildingArmorRegenRa[t]e.asset` |
| Fuzzy `pref/barr` | `[Barr]icades`, `[Barr]acks.prefab`, `[Barr]acks_Mat.mat`, `[Barr]acks_Albedo.png`, `[Barr]acks_Ruined.prefab`, `Build[Barr]acks_Button.prefab`, `Un[barr]ed.prefab` |
| Fuzzy `barric/pref` | `Fence.[pref]ab` |
| Fuzzy `spearhat` | `[SpearHat]` |
| Fuzzy `"acks_"` | as without Fuzzy |
| Fuzzy `"bt"` | `P[BT]est.cs` |
| Tree `barr` | `0 Source / SpearHat`, `1 Core / Buildings`, `2 [Barr]acksSystem.cs`, `1 Prefabs`, `2 [Barr]icades`, `2 Buildings`, `3 _Variants`, `4 [Barr]acks_Ruined.prefab`, `3 [Barr]acks.prefab`, `3 [Barr]acks_Albedo.png`, `3 [Barr]acks_Mat.mat`, `2 UI / Buttons`, `3 Build[Barr]acks_Button.prefab`, `2 Un[barr]ed.prefab` |
| Tree `barr`, scope P/Buildings | `0 _Variants`, `1 [Barr]acks_Ruined.prefab`, `0 [Barr]acks.prefab`, `0 [Barr]acks_Albedo.png`, `0 [Barr]acks_Mat.mat` |
| Tree `spear` | `0 Source / [Spear]Hat` |
| Tree `buttons` | `0 Source / SpearHat / Prefabs / UI / [Buttons]` |
| Tree `fence` | `0 Source / SpearHat / Prefabs / Barricades`, `1 [Fence].prefab` |
| Tree Fuzzy `"RACKS."` | `0 Source / SpearHat / Prefabs / Buildings`, `1 Bar[racks.]prefab` |
| Tree `"RACKS."` | none |
| `barr`, chips Materials and "Building prefabs" (Prefab, prefix `P/Buildings/`) | `[Barr]acks.prefab`, `[Barr]acks_Mat.mat`, `[Barr]acks_Ruined.prefab` |
| blank, chip Prefabs | `Tower.prefab`, `Fence.prefab`, `Unbarred.prefab`, `Barracks.prefab`, `Barracks_Ruined.prefab`, `BuildBarracks_Button.prefab` |
| Tree blank, chips Materials and "Barricade prefabs" (Prefab, prefix `P/Barricades/`) | `0 Source / SpearHat / Prefabs`, `1 Barricades`, `2 Fence.prefab`, `1 Buildings`, `2 Barracks_Mat.mat` |
| Tree `barr`, the same chips | `0 Source / SpearHat / Prefabs / Buildings`, `1 [Barr]acks_Mat.mat` |
| `barr`, Hide third-party off | `[Barr]icades`, `[Barr]el.prefab`, `[Barr]acks.prefab`, `[Barr]acks_Mat.mat`, `[Barr]acksSystem.cs`, `[Barr]acks_Albedo.png`, `[Barr]acks_Ruined.prefab`, `Build[Barr]acks_Button.prefab`, `Un[barr]ed.prefab` |
| Tree `barrel`, Hide third-party off / on | `0 ThirdParty_Rocks`, `1 [Barrel].prefab` / none |
| `barr`, scope `Assets/ThirdParty_Rocks`, Hide third-party on | `[Barr]el.prefab` |
| Match case `tower` / `Tower` / `TOWER` | `Sentry[tower].asset` / `[Tower].prefab`, `[Tower]Targeting.cs`, `Watch[Tower].cs` / none (without Match case `TOWER` gives the four of `tower`) |
| Match case `buildings/barr` / `Buildings/Barr` | none / `[Barr]acks.prefab`, `[Barr]acks_Mat.mat`, `[Barr]acksSystem.cs`, `[Barr]acks_Albedo.png` |
| Match case `"Barr"` | `[Barr]icades`, `[Barr]acks.prefab`, `[Barr]acks_Mat.mat`, `[Barr]acksSystem.cs`, `[Barr]acks_Albedo.png`, `[Barr]acks_Ruined.prefab`, `Build[Barr]acks_Button.prefab` |
| Match case, Fuzzy `PBT` / `pbt` / `Tower` | `[PBT]est.cs`, `[P]refab[B]ase[T]ool.cs` / none / `[Tower].prefab`, `[Tower]Targeting.cs`, `Watch[Tower].cs` |
| Fuzzy `turret` on a catalogue of `Assets/ServiceAttributeRegistration_BuildTemplate.cs` only | `ServiceA[t]trib[u]te[Re]gistration_Build[T]emplate.cs` |

Counts on the same fixture (`matches` of 3.5, per listed entry):

| Case | Entries → counts |
|---|---|
| Run `barr`, scope P, tree and flat alike | Assets/Source 0, P 7, P/Barricades 1, P/Barricades/Fence.prefab 0, P/Buildings 4, P/Buildings/_Variants 1, P/Buildings/Tower.prefab 0, P/UI 1, P/UI/Buttons 1 |
| Chip filter, chips Materials and "Barricade prefabs", scope P (the query ignored) | Assets 2, …/Core 0, P 2, P/Barricades 1, P/Buildings 1, P/Buildings/Barracks.prefab 0, P/Buildings/Barracks_Mat.mat 1, P/UI 0; hits 2 in 2 folders |
| Chip filter, chip Prefabs, scope Assets, Hide third-party off / on | Assets 7, ThirdParty_Rocks 1, Barrel.prefab 1 / Assets 6, ThirdParty_Rocks 0, Barrel.prefab 0 |
| Chip filter, no chip, Hide third-party on / off | Assets 16 / 17, …/Core 8, P 8, P/Buildings 5, P/Buildings/_Variants 1, P/UI 1, P/Unbarred.prefab 1, ThirdParty_Rocks 0 / 1 |
| Chip filter, chip Prefabs, scope `Assets/ThirdParty_Rocks`, Hide third-party on | ThirdParty_Rocks 1, Barrel.prefab 1; hits 1 in 1 folder; badge counts files 1, shown 1; shown count of the scope root 1 |
| Third-party rule for a scope root (scope, Hide third-party) | (`Assets`, on) hides; (`Assets/ThirdParty_Rocks`, on) does not; (`Assets/Source/SpearHat`, off) does not |
| Badge counts `barr`, scope P, chip Materials on | the chip bar (no Darkie chips) Textures, Materials, Models, Prefabs, Scenes, Configs, Audio, Animations, Unused → 1, 1, 0, 4, 0, 0, 0, 0, 0; files 6, shown 1 |
| Badge counts blank, scope Assets, Hide third-party off, chip Prefabs on | 1, 1, 0, 7, 0, 2, 0, 0, 0; files 17, shown 7 |
| Rail rows, zoom root P; pinned P/Buildings, P/Buildings/Barracks.prefab, `Assets/Gone.prefab`, …/Core/PBTest.cs; recent P/Buildings/Barracks_Mat.mat, P/Unbarred.prefab | Pinned Buildings `Prefabs`; Pinned Barracks.prefab `Prefabs/Buildings`; Pinned PBTest.cs `Assets/Source/SpearHat/Core`; Recent Barracks_Mat.mat `Prefabs/Buildings`; Recent Unbarred.prefab `Prefabs`. With the chip filter of Materials (scope P): Pinned Buildings, Recent Barracks_Mat.mat |
| Folders below P (Hide on) | Barricades, Buildings, Buildings/_Variants, UI, UI/Buttons |
| Folders below Assets (Hide off) | Source, Source/SpearHat, …/Core, …/Core/Buildings, …/Prefabs, …/Prefabs/Barricades, …/Prefabs/Buildings, …/Buildings/_Variants, …/Prefabs/UI, …/UI/Buttons, ThirdParty_Rocks |
| Children of P (Hide on): no filter / Materials chip filter | Barricades, Buildings, UI, Unbarred.prefab / Buildings |
| Children of Assets: Hide on / off | Source / Source, ThirdParty_Rocks |

### 7.2 Tree order

Derived from the sort key (3.1). Given the entries of `Assets/T/`: folders `Zeta/`, `_Variants/`, `a/`; files `b.png`, `_x.png`,
`Zeta.png`, `10.png`, `9.png`, `a-b.png`, `a b.png`, `a.png`, `ab.png`, `Item10.png`, `Item2.png`. Then the order is `a/` (and its
subtree), `Zeta/`, `_Variants/`, `10.png`, `9.png`, `a b.png`, `a-b.png`, `a.png`, `ab.png`, `b.png`, `Item10.png`, `Item2.png`,
`Zeta.png`, `_x.png`.

### 7.3 Catalogue

- **Darkie data.** Given entries `Assets`, `Assets/Game/`, `Assets/Game/Loaded/`, `Assets/Game/Loaded/Barracks.prefab` (guid 1),
  `Assets/Game/Loaded/Icon.png` (2), `Assets/Game/Loaded/Editor/Tool.cs` (3, its folder not an entry), `Assets/Game/LoadedNot.prefab`
  (4), and a provider with loader root `Assets/Game/Loaded`, guid 1 = sub path `Barracks` in config, guid 2 = `Icon`, and the chip Game
  prefabs (Prefab, prefix `Assets/Game/Loaded/`). Then in order (sub path, in config, reason): `Assets` -; `Assets/Game` -;
  `Assets/Game/Loaded` -; `…/Loaded/Editor/Tool.cs` (-, -, "in a folder named Editor"); `…/Loaded/Barracks.prefab` (Barracks, in
  config, "loaded by sub path through the asset loader"); `…/Loaded/Icon.png` (Icon, -, the same reason); `Assets/Game/LoadedNot.prefab`
  (-, -, -). One marker: Barracks.prefab's "Asset loader" with detail `Barracks`. Chip bar: Textures, Materials, Models, Prefabs, Game
  prefabs, Scenes, Configs, Audio, Animations, Unused.
- **Always-used reasons.** Given files `Assets/Art/Rock.prefab`, `Art/Resources/Icon.png`, `StreamingAssets/data.bin`,
  `Tools/Editor/Gizmo.png`, `Gizmos/Light.png`, `Code/Unit.cs`, `Code/Game.asmdef`, `Code/csc.rsp`, `Plugins/Native.dll`,
  `Shaders/Water.shader`, `Shaders/Common.hlsl`, `Shaders/Water.shadergraph`, `Scenes/Main.unity` (listed "scene in the build
  settings"), `Scenes/Test.unity`, `Settings/Pipeline.asset` (listed "referenced by ProjectSettings/GraphicsSettings.asset"),
  `Game/Loaded/Barracks.prefab`, `Game/Loaded/Editor/Tool.cs`, `Art/EditorIcons.png`, `Art/Resources.png` (all below `Assets/`), loader
  root `Assets/Game/Loaded`. Then exactly these have a reason: Icon.png "in a folder named Resources", data.bin "… StreamingAssets",
  Gizmo.png "… Editor", Light.png "… Gizmos", Unit.cs "script", Game.asmdef "assembly definition", csc.rsp "compiler options",
  Native.dll "library", Water.shader and Common.hlsl "shader", Main.unity "scene in the build settings", Pipeline.asset "referenced by
  ProjectSettings/GraphicsSettings.asset", Barracks.prefab "loaded by sub path through the asset loader", Game/Loaded/Editor/Tool.cs "in
  a folder named Editor".
- **In-place update.** Given the entries `Assets/`, `Art/`, `Art/Editor/`, `Art/Editor/Tool.cs`, `Art/Icons/`, `Art/Icons/a.png`,
  `Art/Icons/b.png`, `Art/Rock.fbx`, `Art/stone.mat`, `Game/`, `Game/Loaded/`, `Game/Loaded/Barracks.prefab` (in config), `Game/Units/`,
  `Game/Units/Sub/`, `Game/Units/Sub/Deep.asset`, `Game/Units/Marine.prefab`, `Game/Readme.txt`, `Zeta/`, `Zeta/z.png`, `top.png` (a
  build-listed guid), loader root `Assets/Game/Loaded`, each with its own guid and size. When any of these moves (paths below `Assets/`)
  is applied in place — `Art/stone.mat > Art/Alpha.mat`; `Art/stone.mat > Art/Stone.mat`; `Game/Units > Game/AUnits`; `Art/Icons >
  Art/Zicons`; `Zeta/z.png > Art/z.png`; `Art/Icons/a.png > Zeta/a.png`; `Game/Units > Art/Units`; `Art/Icons > Zeta/Icons`;
  `Game/Units > Art/Editor/Units`; `Art/Rock.fbx > Game/Loaded/Rock.fbx`; `Game/Readme.txt > Readme.txt`; and in one call `Art/Rock.fbx >
  Zeta/Rock.fbx`, `Game/Loaded/Barracks.prefab > Zeta/Barracks.prefab`, `Zeta > Art/Zeta` — then it succeeds, the version moves by
  one, and every entry's fields and the path map equal a fresh build of the moved paths (guids and sizes travel). When `Art/Rock.fbx`,
  `Game/Units`, or `Game` + `Game/Readme.txt` + `top.png` are removed in place, the version moves by one and the result equals a fresh
  build without them. Moving `Assets/Nope.png` (no entry) or into `Assets/New/` (no such folder) answers false.
- **Drop rule.** Given `Assets/`, `Art/`, `Art/Icons/`, `Art/Icons/a.png`, `Art/Rock.fbx`, `Game/`, `Game/Units/`,
  `Game/Units/Marine.prefab`, `top.png`: (dragged; onto; copy → folder) `Art/Rock.fbx`; `Game`; no → `Game`. `Art/Rock.fbx`;
  `Game/Units/Marine.prefab`; no → `Game/Units`. `Art/Rock.fbx` + `top.png`; `Game/Units`; no → `Game/Units`. `Art`; `Game/Units`; no →
  `Game/Units`. `Art`; `Art`; no → none. `Art`; `Art/Icons`; no → none. `Art`; `Art/Icons/a.png`; yes → none. `Art/Rock.fbx`; `Art`;
  no → none. `Art/Rock.fbx`; `Art/Icons/a.png`; no → `Art/Icons`. `Art/Rock.fbx`; `Art`; yes → `Art`. `Art/Rock.fbx` +
  `Game/Units/Marine.prefab`; `Game/Units`; no → none. `Art/Rock.fbx` + `C:/Users/me/Desktop/photo.png`; `Game`; no → none.
  `Packages/com.unity.ugui/Runtime/Text.cs`; `Game`; no → none. `Assets`; `Game`; yes → none. No dragged paths, or no entry → none.
  The drop's action, same tree (dragged; scene objects; onto; Ctrl → action, folder): `Art/Rock.fbx`; no; `Game`; no → move, `Game`.
  `Art/Rock.fbx`; no; `Art`; yes → copy, `Art`. `Art/Rock.fbx` + `top.png`; no; `Game/Units/Marine.prefab`; yes → copy, `Game/Units`.
  `Art/Rock.fbx`; no; `Art`; no → refuse. `Art`; no; `Art/Icons`; yes → refuse. `Packages/com.unity.ugui/Runtime/Text.cs`; no; `Game`;
  no → refuse. `Art/Rock.fbx` + `C:/Users/me/Desktop/photo.png`; no; `Game`; no → refuse. The package path +
  `C:/Users/me/Desktop/photo.png`; no; `Game`; no → refuse. `Art/Rock.fbx`; yes; `Game`; no → refuse. Nothing; no; `Game`; no →
  refuse. `C:/Users/me/Desktop/photo.png` + `C:/Users/me/Desktop/Textures`; no; `Game/Units/Marine.prefab`; no → Unity's drop,
  `Game/Units`. `C:/Users/me/Desktop/photo.png`; yes; `Art`; yes → Unity's drop, `Art`. Nothing; yes; `top.png`; no → Unity's drop,
  `Assets`. An outside path onto no entry → refuse.

### 7.4 Usages cache (a temp project)

Given `Assets/A.prefab` (YAML mentioning guids M, T and its own A) with a `.meta` holding guid A; `Assets/B.mat` (YAML mentioning M, a
33-digit `c…` run, 32 upper-case `D`s, a padding line of 2^20 − 273 characters, then guid F so that F starts 14 bytes before the end of
the reader's second read) with its `.meta`; `Assets/Model.fbx` (binary, `guid: X` inside) whose `.meta` maps a material to guid R;
`Assets/Graph.shadergraph` (JSON, guid G inside an escaped string) with its `.meta`; `Assets/Notes.asset` (YAML mentioning W, no
`.meta`); `Assets/Terrain.asset` in binary serialization format 22, little-endian, no type trees (version `6000.3.3f1`, platform −2,
one type class 156, one object, no scripts, one external whose guid bytes are `cc 23 e6 75 f4 c4 f9 45 af ae 49 4d 9a e9 ca 4f`) with
its `.meta`.
- When the cache builds: Ready, progress 1; M ← A.prefab, B.mat; T ← A.prefab; F ← B.mat; R ← Model.fbx; G ← Graph.shadergraph;
  `cc326e574f4c9f54faea94d4a99eacf4` ← Terrain.asset; A, X, W ← nobody; and the saved file exists.
- When A.prefab is rewritten to mention only N1 and a new `Assets/C.asset` (with `.meta`) mentions N2, and the import callback names
  both plus `Packages/com.unity.x/Y.asset`: M ← B.mat; T ← nobody; N1 ← A.prefab; N2 ← C.asset.
- When A.prefab and its `.meta` move to `Assets/Sub/` and the shader graph is deleted (callback: deleted Graph, moved A → Sub/A): M ←
  B.mat, Sub/A.prefab; T ← Sub/A.prefab; G ← nobody.
- When, between two builds, the shader graph's text changes to mention N1 with its size and date kept, B.mat is rewritten to mention
  N2, and the model and its `.meta` are deleted: G ← Graph.shadergraph (the saved record stays); N1 ← nobody; N2 ← B.mat; M ←
  A.prefab; F ← nobody; R ← nobody.
- **Unused.** Given catalogue entries `Assets`, `A.prefab` (guid A), `Art/`, `Art/Material.mat` (M), `Art/Texture.png` (T),
  `Art/Lonely.png` (X), `Art/Loaded.prefab` (in config), `Code/`, `Code/Tool.cs`: with a Not built cache the Unused chip (flat) lists all
  8 entries below `Assets` (folders included); with the cache above Ready: flat `A.prefab`, `Lonely.png`; tree `0 Art`, `1 Lonely.png`,
  `0 A.prefab`; Unused + Textures (flat) `Lonely.png`.

### 7.5 Tab state

- Zoom `Assets/Art` (selection `A.prefab` before) → true; select `Art/B.png`; zoom `Art/Sub`; zoom `Art/Sub` again → false. Back →
  (`Assets/Art`, `Assets/Art/B.png`); back → (`Assets`, `Assets/A.prefab`); back → false; forward → (`Assets/Art`, `B.png`); zoom
  `Assets/Other`; forward → false; back → zoom root `Assets/Art`.
- 60 zooms → history holds 50 places; 49 backs reach `Assets/F10`.
- Zoom `Art/Sub`, select `Art/Sub/C.mat`; reveal `Code/X.cs` → true; zoom out to show it (no step) → true, zoom root `Assets`; reveal
  it again → false; then (`Assets`, `Code/X.cs` selected and focused); back → (`Assets/Art/Sub`, `C.mat`).
- Zoom `Art`, select `Art/Rock.png`; reveal `Code/Sub/X.cs` → true; zoom to its folder (no step) → true, (`Assets/Code/Sub`, history
  index 2); zoom to the folder of `Code/Sub/Y.cs` with a step → false; of `Deep/Mat.mat` with a step → true, index 3; of `Assets` →
  false. Back → `Assets/Code/Sub`; back → (`Assets/Art`, `Art/Rock.png`).
- Select `Source/Art/Rock.prefab`; zoom `Source/Art/Sub`; select `Sub/Tex.png`, `Source/Artwork.png`, `Old.mat`, focused `Tex.png`;
  expanded `Source`, `Source/Art`, `Source/Art/Sub`, `Gone`. Remap `Source/Art → Source/Props`, delete `Old.mat`, delete `Gone` → zoom
  root `Source/Props/Sub`, selection `Props/Sub/Tex.png`, `Source/Artwork.png`, focused `Props/Sub/Tex.png`, expanded `Source`,
  `Source/Props`, `Source/Props/Sub`. Back → (`Assets`, `Source/Props/Rock.prefab`). Forward, delete `Source/Props` → zoom root
  `Assets/Source`, selection `Source/Artwork.png`, focused `""`, expanded `Source`; back → (`Assets`, nothing selected).
- Reported moves (OPS-15): zoomed into `Mover/Zoomed`, selected `Mover/Zoomed/Rock.png` and `Other.mat`, expanded `Mover`. A batch
  `Mover/Zoomed/Rock.png → Beta/Mover/Zoomed/Rock.png`, `Mover → Beta/Mover`, `Mover/Zoomed → Beta/Mover/Zoomed`, `Mover/Sub.png →
  Elsewhere/Sub.png`, `Other.mat → Beta/Other.mat` leaves `Mover → Beta/Mover`, `Mover/Sub.png → Elsewhere/Sub.png` (it lands
  elsewhere), `Other.mat → Beta/Other.mat`; remapped with them → zoom root `Beta/Mover/Zoomed`, selection
  `Beta/Mover/Zoomed/Rock.png`, `Beta/Other.mat`, expanded `Beta/Mover`. The undo's batch (every move reversed) leaves the three
  reversed; remapped → back to `Mover/Zoomed`, the old selection and expanded `Mover`.
- Zoom `Art`, select `Code/X.cs`, query `rock`, chip Textures; stand in `Art/Rock.png`, stand in `Art/Rock2.png` → selected and focused
  `Rock2.png`, hidden `Code/X.cs`. Leave search keeping chips → (`Assets`, `Code/X.cs` selected and focused, no hidden, query `""`,
  chips `Textures`). Back → `Assets/Art`. Stand in `""`, zoom `Art/Sub` → nothing selected, nothing hidden.
- Leave search into the folder (List, Grid; NAV-13): zoom `Art`, select `Code/Sub/X.cs`, query `x`, stand in `Art/X.png`; leave search
  into the folder → (`Assets/Code/Sub`, `Code/Sub/X.cs` selected and focused, history index 2); query `x`, leave it again → still
  `Assets/Code/Sub`, index 2. Back → `Assets/Art`.
- Anchor (ZoomRoot, `Art/Rock.png`, 44); zoom `Art` → anchor none; anchor (`Art/Sub`, 22); back → (`Rock.png`, 44); remap `Art →
  Props` → `Props/Rock.png`; forward → (`Props/Sub`, 22); delete `Props/Sub` → none.
- Drop unknown chips: a List tab with chips `Gone`, `Old prefabs` searches and shows results; after dropping against the built-in bar
  it has no chips and does neither. Chips `Gone`, `Textures`, `Unused` → `Textures`, `Unused`, still searching.
- View: with chip `Textures` on, Tree → flat results no, shows results no; List and Grid → yes, yes.
- Stored flags: a tab read from `{"ZoomRoot":"Assets/Art","Flat":true,"FollowSelection":true}` → zoom root `Assets/Art`, view List,
  Browser → Unity; one read from `{"ZoomRoot":"Assets/Art"}` → Tree, Off; the first set back to Tree, written and read again → Tree,
  Browser → Unity.

### 7.6 LFS, settings, dock, clipboard

- **check-attr output** `Assets/Art/Icon.png␀filter␀lfs␀Assets/My Folder/Some Script.cs␀filter␀unspecified␀Assets/Data/Table.bin␀filter␀crypt␀Assets/Docs/Read me.txt␀filter␀unset␀Assets/Terrains/New Terrain 2.asset␀filter␀lfs␀`
  → Icon.png Yes, Table.bin No, Read me.txt No, Some Script.cs No, New Terrain 2.asset Yes.
- **.gitattributes** (CRLF lines): `* text=auto`; `*.cs text diff=csharp`; `*.asset -text`; `"New Terrain [0-9]*.asset" filter=lfs
  diff=lfs merge=lfs -text`; `*.terrain.asset filter=lfs …`; `elemental.bytes filter=lfs …`; `Assets/StreamingAssets/Scenarios/**/*.txt
  text eol=lf`; `**/ThirdParty*/**/*.unity filter=lfs …`; `*.[Pp][Nn][Gg] filter=lfs …`; `Assets/Generated/*.png -filter`. Rules
  found: `Assets/Art/Icon.PNG` → `*.[Pp][Nn][Gg]`; `Assets/Generated/Shot.png` → none; `Assets/Generated/Sub/Shot.png` →
  `*.[Pp][Nn][Gg]`; `Assets/Terrains/New Terrain 2.asset` → `New Terrain [0-9]*.asset`; `Assets/Maps/Big.terrain.asset` →
  `*.terrain.asset`; `Assets/StreamingAssets/Scenarios/Desert/elemental.bytes` → `elemental.bytes`;
  `Assets/ThirdParty_Rocks/Scenes/Demo.unity` → `**/ThirdParty*/**/*.unity`; `Assets/Scenarios/Desert.unity` → none;
  `Assets/Source/Thing.cs` → none.
- **Settings.** A stored value `{"Pinned": ["Assets/A.prefab"` (no valid JSON) → one error logged, both lists empty; after pinning
  `B.prefab` and marking `C.mat` recent, a new repository reads Pinned `B.prefab`, Recent `C.mat`. Pins `Art`, `Art/Rock.prefab`,
  `Artwork.png`, recents `Art/Sub/Tex.png` then `Old.mat`; remap `Art → Props`, delete `Old.mat` → Pinned `Props`, `Props/Rock.prefab`,
  `Artwork.png`; Recent `Props/Sub/Tex.png`. Toggle `B.prefab`; toggle `A.mat`, `B.prefab`, `C.png` → `B.prefab`, `A.mat`, `C.png`;
  toggle `C.png`, `A.mat` → `B.prefab`.
- **Auto dock.** From side: 1100x440 bottom, 1800x350 bottom, 1099x300 side, 1100x441 side, 1100x680 side. From bottom: 990x440
  bottom, 1100x488 bottom, 989x300 side, 1100x489 side.
- **Clipboard.** Copy `Art/Rock.fbx` → paths `Art/Rock.fbx`, not a cut. Cut `Art/Icons/a.png`, `Art/Rock.fbx`, `top.png`; remap `Game →
  Gameplay` → version unchanged; remap `Art → Game/Art`, delete `Game/Art/Rock.fbx` → `Game/Art/Icons/a.png`, `top.png`, a cut, version
  +2; delete `Game`, delete `top.png` → empty, no cut; clearing an empty clipboard does not move the version. Cut `top.png`, clear →
  empty, no cut, version +1.

### 7.7 Editor cases

Given / when / then for the "(test: …)" cases; they need a running editor.

| ID | Given | When | Then |
|---|---|---|---|
| NAV-3 | UITK rail with pinned and recent rows, the last pinned row selected | Down | the first recent row is selected (the RECENT caption skipped) |
| VIEW-5 | a folder holding files and subfolders | a column header click (both directions) | the folders stay first |
| VIEW-6 | zoom root `Assets` with a `ThirdParty*` folder | Hide third-party toggled | the footer's item count changes |
| VIEW-6 | a file selected from the rail | the footer draws | "1 selected" |
| VIEW-8 | UITK bottom dock 1300x480, `Prefabs` with Buildings open (41 rows), scrolled to 66 | resized to 800x1000 in one step (side dock) | the same anchor row at the same place, not the top; the place's anchor is still Buildings' row |
| KEY-7 | UITK, focus in the list, a file selected, the inline inspector shown, a clipboard Paste refuses | Edit menu opened | Paste is greyed |
| FILT-5 | IMGUI, Flat on, a chip whose kind the next catalogue lacks | the catalogue swaps while an action is pending | the header keeps its sort; no reveal, no zoom change, no history step |
| 5.3 shape | IMGUI at its minimum width (690) | the chip bar draws, the usages cache building | every chip and Hide third-party reachable (the row wraps); the tree has no horizontal scrollbar |
| KEY-2 | UITK name field open | Enter once | the name is accepted and the renamed asset is not opened |
| INSP-7 | a material shown in the pane | the inspector draws | its properties show without opening a header |
| INSP-9 | IMGUI pane on a prefab | the GameObject is renamed in the header | the prefab is at the top of Recent |
| INSP-13 | UITK, the usages cache building | the progress moves by percents | neither the rows nor the pane rebuild; only the texts and the bar move |
| INFO-4 | the real project | Unused on | 0 of 12020 files listed that a binary-serialized asset or a model importer references |
| OPS-6 | zoomed into a folder | that folder renamed | the zoom root is the new path |
| OPS-9 | zoomed into `Mover/Zoomed` | `Mover` moved into `Beta` | the zoom root is `Beta/Mover/Zoomed`, the moved folder selected |
| OPS-15 | both windows open, zoomed into `Mover/Zoomed`, `Mover/Zoomed/Rock.png` pinned, `Mover` moved into `Beta` by the browser | Ctrl+Z in the Scene view, then Ctrl+Y | undo: `Mover` is back with its `.meta`, both windows' zoom root is `Mover/Zoomed` and the pin shows `Mover/Zoomed/Rock.png`; redo: all of it under `Beta` again |
| OPS-15 | three files selected in a folder | moved with Move to…, then one Ctrl+Z | all three are back |
| OPS-15 | a file renamed in the browser, then pinned | renamed back in Unity's Project window | the pin and the tab show the old name, the catalogue has it without a rebuild |
| CRE-4 | New Material started | Esc, repeatedly | no in-memory material object is left behind |
| PERF-3 | a prefab | modified and saved (Ctrl+S) | its Size and Modified update within about 1 s |
| 5.4 shape | no UITK window open | the menu item | the window floats at 1100x680, not Unity's 321x552 |
| 5.4 top bar, LAYOUT-2 | UITK side dock at its minimum width | searching with a four-digit hit count | nothing overlaps; the search field fills the row |
| 5.4 body | UITK bottom dock narrowing | width falls | the details pane shrinks and hides before the list's 480 px shrink |
| 5.4 rows | UITK at 680 px wide | long names | the name ellipsizes before the Status icons |
| NAV-14 | two UITK windows, the second focused last; a material inspected whose shader field holds a Shader Graph under `Assets` | right-click on the field, "Show in Project Browser" | the second window shows the Shader Graph selected (out of its search, one history step) and has focus |
| NAV-14 | no UITK window open | "Show in Project Browser" on an object field holding a prefab under `Assets` | a window opens and shows the prefab selected |
| NAV-14 | a prefab instance's child selected in the Hierarchy | Alt+F1 in a UITK window | the prefab asset of its nearest instance root is revealed |
| INSP-16 | UITK on Both ways, searching `barr` | a file under `Assets` the results do not hold picked in Unity's Project window | the search ends and the file is revealed; a click on another row of this window then hands it to Unity without revealing it back |
| INSP-16 | UITK on Both ways | a scene object selected in the Hierarchy | nothing changes in the window |
| OPS-16 | UITK Grid of `Buildings` with a `_Variants` folder tile | three files dragged from Explorer over the tile, then dropped | over it: the tile lit, a copy cursor, "Import 3 files into _Variants" under the cursor; dropped: the files are in `_Variants`, selected and revealed, the label gone |
| OPS-16 | UITK tree, a plain scene GameObject | dragged from the Hierarchy onto a folder row, then dropped | "Make prefab in <folder>" under the cursor; dropped: a prefab of it in the folder, selected, the scene object its instance |

## 8. Decisions

| Decision | Why | Rejected |
|---|---|---|
| Two front ends (IMGUI, UITK) over one core | The owner compares both; one core keeps the non-UI rules in one place instead of a copy per window | Drop the UITK window |
| Views, Folders column, navigate to and Control Unity selection are UITK only; the IMGUI window gets only shared core rules | IMGUI stays the comparison point without building every feature twice | Build both; drop IMGUI |
| The Folders column is a second-level zoom: shown, the views show the folder picked there; hidden, they show the zoom root (NAV-13) | The owner wants a zoom below the zoom; picking folders there should not fill back / forward | One "where am I": a Folders pick zooms (a history step) and the Contents folder goes |
| Places and Folders are two columns with two toggles (LAYOUT-8) | Either can be on alone; the Folders toggle is the only switch for the Folders column, in both docks | One sidebar with sections and one toggle; Folders only, with pins as a section |
| In the side dock the strip stays while Folders is on and Places off, holding the Folders button alone (LAYOUT-8) | Either column can be on alone, and the Folders flyout needs its button | The strip only with Places on (the Folders flyout unreachable while the views still show the Contents folder) |
| A tab stored with the older Flat and Follow Selection flags comes back as Tree and Off (3.4) | No second load path for per-user window state; Unity's `JsonUtility` ignores `FormerlySerializedAs`, so a one-time read could not be tested headless (test: the migration test failed in the slot) | Reading the old flags once into the view and Control Unity selection |
| The view decides how results show: Tree a search tree, List a flat list, Grid tiles (VIEW-10) | One toggle fewer; a flat result is what List and Grid draw anyway | Keep the Tree \| Flat toggle in every view |
| The view switch sits in the status bar (VIEW-9) | The top row has no room left, the side dock least of all | Three icons in the top row; the ⋯ menu only |
| Every reported move is remapped in one place, the import callback, with a moves version for the windows (OPS-15) | Undo and redo moves arrive only there; remapping own moves directly as well would remap them twice | Remap own moves at the call and outside moves in the callback |
| Grid previews only textures, materials, prefabs and models (VIEW-11) | Each preview loads its asset; loading some third-party materials dirties them (9) | A preview for every tile |
| The Grid is a list view of tile rows inside the asset view, with the tree's and the list's scroll policy (VIEW-11, VIEW-8) | Rows of fixed height keep it virtualized (PERF-1) and let one anchor rule serve every view; its own tile selection, since a list selects whole rows | A wrapping container of every tile (no virtualization); its own copy of the scroll policy |
| Renames and moves use Unity's own asset-move undo (OPS-15) | Ctrl+Z works anywhere in Unity, in order with every other edit, as in Unity's Project window | An own undo log inside Unity's undo history; an own stack only while the browser has focus |
| Explorer files and Hierarchy objects drop through Unity's own Project window drop (OPS-16) | The same import and prefab flow (names, Original or Variant) as Unity's Project window | Copy and import in our own code |
| Drop-on only, both windows (OPS-4) | Files are sorted, not ordered: a drop between rows reads as reordering and hides the target | Between rows meaning that level's folder |
| Control Unity selection has three values; Both ways ignores the window's own hand-overs (INSP-16) | Navigate from Unity to the browser without each own write echoing back as a reveal (one would clear a search) | Two separate toggles; follow every Unity selection change |
| Navigate to targets the UITK window focused last (NAV-14) | One predictable target with several windows open | Every open window; a picker |
| IMGUI as the house pattern: Unity's tree view with a multi-column header | Virtualized, rename, drag, multi-select and keys built in; every master editor window is IMGUI | - |
| IMGUI inspector = a locked editor tracker locked on the asset through Unity's internal (as Unity's Properties window) | Importer editors get their asset and Apply / Revert | `Editor.CreateCachedEditor` alone: leaves an importer editor unwired |
| UITK inspector wires importer editors through Unity's internal link to the asset editor | Importer editors read the asset through it (preview, texture size, rig) | - |
| Own usages cache (guid scan) is the source for Used by and Unused | Unity Search missed about 4% of references in a spike (468 of 500 exact, 20 missed); used assets on an "unused" list | Unity Search alone; a `GetDependencies` reverse map (exact but 90 s) |
| Binary externals table + importer dependencies in the cache | 606 Unused false positives, 0 of 12020 after | Text scan only |
| Re-read replaces a file's mentions | A lost reference must make the asset unused | Only add new mentions (stale "used") |
| Usages cache saved in `Library/`, byte layout fixed (3.10) | A reload re-reads only changed files; a fixed layout lets another implementation read the same file | Re-scan per domain reload (about 25 s); "any versioned format" |
| Cache builds when the first window opens | It is the main source of Used by and Unused | Build on demand |
| A failed usages build retries after a back-off (5 s doubling to 5 min) | A passing cause (a file locked by a scanner during the walk) clears without any change following; a lasting one logs a few times an hour | Restart every update (logs every frame); restart on the next import only (Used by stays on Unity Search) |
| Unused needs a Ready cache | A whole folder per asset through Unity Search took about 20 s for the project | Per-asset Unity Search fallback for Unused |
| Unity Search stays as the fallback while the cache is not ready, on `asset` + `scene` | Used by is useful before the first build; scene objects count | The `adb` provider (blocks over 30 s) |
| Unity Search answers clear on "search-index-ready" (internal event, reflected) | Search applies an import about 1 s later; earlier answers miss it | Clear on import only |
| Controller is a Darkie editor-container service, constructor-injected, explicit registration line | Lifetime from the container | Type discovery, `[InitializeOnLoad]`, static lifetime |
| The windows find the controller through one static seam in the core, a function the host sets once that reads its current container on every call (owner) | The package references nothing of Darkie; a recreated container needs no new registration | The windows reading Darkie's editor context directly; the host pushing each new controller into the package |
| Controller exposes its parts as read-only fields, methods only for cross-part work | No forwarding of every call | A facade that forwards everything |
| Parts move change counters; windows poll | Nothing calls a window, navigate to's request included (NAV-14: a version the target window takes); any number of windows | Events into windows; a reveal callback the target window sets on the controller |
| IMGUI acts in its update on what OnGUI collected, by path (PERF-11) | Asset moves inside OnGUI break the layout pass and re-enter Unity callbacks | A shared command runner in core |
| One Darkie data provider, batch read per catalogue build | A per-row call scans the loader per visible row | Per-row plugin calls; a plugin list |
| The provider is an interface in core | Core cannot reference Darkie's editor assembly; tests use a fake | Core calls the asset loader directly |
| Core, IMGUI window and UITK window in own assemblies in a package under `Assets/Source/Infra` (owner) | The browser does not depend on Darkie; only the data provider and the registration live in Darkie's editor assembly; each window references only the core | Under Darkie's editor folder, the windows referencing Darkie's core and container |
| The data interface keeps its Darkie names for now (owner) | A generic interface is designed later | A generic interface in the same change |
| No banned-symbol list on the core assembly (owner) | Not worth the machinery | A banned UI-types file |
| Everything under the loader root counts as used | Code loads assets there by sub path string, which neither the configuration nor a scan sees | Config-referenced plus asset-group folders (groups never register in the editor) |
| LFS: batched `git check-attr --stdin`, 3 s timeout | One git call instead of one per file; a call that hangs is killed | One process per path |
| LFS rule label from a small `.gitattributes` parser | The pill names the rule; git does not | Trust the parser for yes / no (git stays the truth) |
| The UITK folder LFS tooltip lists at most 10 unanswered files | A git failure leaves every file of a large folder unanswered (12000 under `Assets`) | The full list (a tooltip taller than the screen) |
| New folder and Material through Unity's menu like every Create item | Esc creates nothing; one path for all items | Own code with a default name and an inline rename |
| Create through a hidden Unity Project window | Unity's Create only targets a Project window; without one assets land in `Assets` | Re-implement each creator |
| A missing template window type ends the creation at once | A template window closed without a pick could never end an Armed creation | Staying Armed without seeing the template window |
| Default search = substring of the name, `/` = path substring, Fuzzy a toggle (owner) | Predictable hits; Unity's fuzzy tier added 55-137 noise hits to normal queries | Fuzzy over the full path by default; initials always on |
| Extension out of default matching | `prefab` would hit every prefab | Match the extension |
| The score formula is part of the spec (SRCH-6) | It fixes the order exactly, ties included, and the code has one | "Tier, then shorter name, then shorter path" without numbers |
| Match case leaves Unity's fuzzy matcher out | `FuzzySearch.FuzzyMatch` has no case mode; every other tier compares ordinally with case | Keep its hits whatever their case; check its matched characters' case afterwards |
| Inline inspector off builds no editor at all, the preview included | The embedded editors are the shaky part (owner); hiding the section would still run them | Hide the Inspector section only; keep the asset editor for the interactive preview |
| No incremental filtering | The whole search takes 2-5 ms | Incremental filters |
| Catalogue rebuilt in the background and swapped whole | No main-thread stall per change (a synchronous refresh took about 0.4 s) | Synchronous refresh on every change |
| Reported moves (our own rename and move among them) and our own delete update the catalogue in place, before our call returns | A tab zoomed into the renamed folder keeps its zoom on a path that exists; a few ms against 1.0-1.6 s for the synchronous full rebuild (25k entries) | Wait for the background rebuild; a synchronous full rebuild |
| The in-place update reuses the build's sort key and per-entry derivation | One definition of the tree order and of an entry's kind and reason; the patched catalogue equals a fresh build | A second comparer for insertion |
| Sort keys built once per path, sorted ordinally (`/` → `\0`, segment markers for folder / file) | A per-character case-folding comparer took 0.8 s of a 1.2 s rebuild over 25k assets | Comparer sort |
| Sizes and dates from one directory walk | 86 ms against 194 ms for a file info each (23k assets) | A file info per asset |
| Expanded folders and history as paths | Survive rebuilds, reloads and restarts | Row ids |
| UITK column layouts serialized on the window, one per view and dock, written only outside the bind's own column writes | Per window and per dock, so the side dock's default columns never overwrite the user's bottom-dock choices | Unity's view data key on the views (stored per window type: every browser window would share one state); one layout for both docks (the dock's visibility rule and the user's header choices write the same field) |
| History keeps every selected path | Back restores a multi-selection | One path per step |
| Pins and recents in `EditorUserSettings`, one JSON key | Per user, per project, shared by all windows | Per-window state |
| Search output in caller-owned buffers | Typing does not allocate | New lists per run |
| Chips without a query filter the normal tree (owner, both windows) | The tree keeps its expand state and the user's place; a chip narrows, it does not search | Chips alone as a search (a fully open result tree) |
| Stored chip labels the chip bar lacks are dropped from the tab when a window shows it | Every reader of "searching" (about 12 sites, titles, Esc) sees pruned labels with one call | A query-time check that needs the catalogue at every reader |
| A scope root inside a third-party folder shows its contents with Hide third-party on | The user zoomed there on purpose (a pinned third-party folder clicked) | Hide it there too (the chip filter emptied the zoom root while the search showed it) |
| IMGUI keeps a selected asset the tree hides in the tab's selection | A Used by reveal of a third-party asset still shows it in the pane | Drop it from the selection (the reveal would show nothing at all) |
| Pinned and Recent in a rail beside the asset view, not as tree sections (owner, both windows) | The tree never shifts when something becomes recent; the rail keeps its own scroll, so its sections need no folding | Pinned / Recent sections above the zoom root's contents |
| One function builds the rail's rows for both windows (core search) | Name, dimmed folder and the chip filter are one rule | Each window filtering its own pins and recents |
| Scroll anchor = path and distance below the view's top, kept in the tab state per history place | Survives catalogue swaps (entry indices change), domain reloads and back / forward | A scroll offset (meaningless once rows are added or removed above) |
| A selection the keys move settles 120 ms after the last move | Holding an arrow builds no inspector and hands Unity's Selection no asset per row passed | Show every row passed |
| No type-to-search (owner, both windows) | Unity's tool shortcuts (W, E, R) take letters before the window sees them | Typed letters into the query |
| No shortcut focuses the rail; a click does (owner, both windows) | The owner's call | Alt+1 focusing the rail (in the side dock opening its flyout) |
| A sidebar toggle in the UITK top bar shows or hides the rail (owner) | Room for the list when the rail is not wanted, as Rider's sidebar toggle | The rail always shown |
| `Assets` is kept out of the file operations by one core rule the controller enforces and the windows read | Both windows grey out the same items; a window that misses a check still cannot change `Assets` | A check per window and menu |
| The Move to… pickers leave out a folder the move refuses for any one of the assets | The same as the tree's drop, which rejects a target wrong for any dragged asset | List it while one asset could still go (moving `X/a` and `Y/b` into `X` then moves only `b` and logs `a`) |
| One cut / copy clipboard in the core, shared by every window | A cut in one tab pastes in another, as pins are shared; no per-window state to keep in step | A clipboard per window; the OS clipboard (paths as text) |
| A cut's paste goes through move, a copy's paste and a Ctrl drop through duplicate into the folder | Pins, recents, the tab and the catalogue's in-place update follow as for Move to…; one copy rule (free name) for Ctrl+D, paste and a Ctrl drop | Own paste code per kind |
| Drop and paste share one rule in the catalogue, which refuses the whole drop when one asset cannot go | The windows' feedback, the Edit menu's Paste item and the move agree; a half-done drop surprises | Moving the assets that can go and skipping the rest |
| UITK double-click on a folder opens or closes it in a tree, opens it from the flat list (owner) | The tree behaves as Unity's and as a file tree; Enter, Alt+. and the menu still zoom | Double-click zooms (the IMGUI window's) |
| The UITK status icon's tooltip is the marker's tooltip, then the sub path | The icon is the only place in the row that names the sub path | The marker label ("Asset loader · <sub path>"), which the icon already says |
| The Folders column counts the files of a folder's whole subtree | The FinalBottom artboard's numbers add up over subfolders (Buildings 6 holds `_Variants` 2) | The direct children only |
| Reflection failures log and degrade | Unity internals change between versions | Throwing |
| UITK keeps a command it refuses from a list away from the IMGUI containers through the event's internal flag (2.2) | UI Toolkit has no public way to refuse a command and end it there: a stopped validate counts as valid, an unstopped one reaches every IMGUI container, and the pane's inspector enabled Paste | Stopping it (Paste enabled and doing nothing); leaving it to the inspector |
| A dock change's scroll waits until the shown viewport differs from the one at the change | The first layout at a new size is still the old dock's, clamped; applying there stored a wrong anchor | Applying at once; a scheduled tick (it can run before the style pass lays out the new dock) |
| IMGUI chip row wraps; the minimum width follows the tree at its default columns, flat list included (690) | Every chip and Hide third-party stay reachable whatever the chips' text (the Unused chip's progress grows it); the tree needs no horizontal scrollbar at the default columns | A minimum wide enough for one chip row; 610 for the asset tree only (the flat list's Path would scroll sideways); a minimum that follows the visible columns (the window would grow when a search goes flat) |

## 9. Known limits by design

- Loading some third-party materials dirties them: URP's material validation writes `_MainTex` / `_Color` into `house06.mat` /
  `house06roof.mat` on any load, browser closed or open (test: `LoadMainAssetAtPath` alone dirtied both within 3 s). A pane preview
  and a Grid tile's preview (materials are one of its four preview kinds, VIEW-11) load them like any preview does; the next Ctrl+S
  saves them. Unity's behaviour, not the browser's.
- A domain reload (and every controller recreation, 5.2) drops: Unity Search's cached answers, every LFS answer, the clipboard, a
  running creation (cancelled), an open UITK name field, the IMGUI tree's scroll position, and unapplied importer changes in a pane
  (closing the window drops them too, without asking). The catalogue is rebuilt synchronously on the main thread, the usages cache
  reloads from `Library/` and re-reads files whose size or date changed, and every model / SpeedTree file is asked again. The usages
  cache's changes since its last save (at most 10 s of re-reads) are not saved by the dispose; the next build re-reads those files.
- More than 1000 changes waiting while the cache is Ready (a branch switch) make it Stale; Used by falls back to Unity Search until the
  rebuild that starts at the next update has finished.
- The cache trusts size and date: a file changed without changing either keeps its old mentions until it is imported.
- Mentions are only `guid` + 32 lower-case hex in text, and externals in binary formats 14-22. Other binaries, LFS pointers and files
  without a `.meta` contribute nothing.
- Unity Search answers before the cache is Ready may miss references and say so.
- The LFS label reads only the repository root's `.gitattributes`; after a git failure everything is Unknown until the next project
  change.
- A provider that throws (3.8) is not caught by the package.
- One creation at a time across all windows.
- Only one marker (asset loader); no folder roll-up.
- Packages are not shown, searched or scanned; dependencies outside `Assets` are not listed under Uses.
- A single click on an object field in Unity's Inspector pings only Unity's own Project window; the browser cannot see it (NAV-14).

## 10. Not met yet

- Usages: model and SpeedTree importer dependencies are not saved, so every editor start asks them again (about 0.3 s).
- VIEW-5: the UITK flat list's column sort among results does not keep folders first.
- NAV-4: the UITK window has no middle click for Open in new tab.
- VIEW-1: neither window has the optional Used-by count column.
- INSP-10: the IMGUI folder pill reads "Asset loader · N files" without the folder's file total ("x of y").
- INSP-8: the UITK pane asks Apply / Revert only when an editor reports unsaved changes, which an importer editor sets only while it
  draws; with the Inspector section folded the question is skipped (suspected).
- NAV-6: revealing an `Assets/ThirdParty*` asset (a Used by row) with Hide third-party on and a zoom root outside the third-party
  folders shows it in the pane only: the zoom root holds it already, so it does not widen, and no row shows it (both windows).
  **Open: owner** — make it show (turn Hide third-party off for it, or zoom into its third-party folder), or keep it in the pane only.

## 11. Appendix: code map

Package `be.mhgamework.multibrowser`, paths below `Assets/Source/Infra/be.mhgamework.multibrowser/` (`Editor/Core/` shortened to
`Core/`, `Editor/Imgui/` to `Imgui/`, `Editor/Uitk/` to `Uitk/`). Namespace `MHGameWork.MultiBrowser`. Darkie side: paths below
`Assets/Source/SpearHat/Editor/`.

| Component | Type (members the spec describes) | File |
|---|---|---|
| Package manifest (editor only) | `be.mhgamework.multibrowser` | `package.json` |
| Core assembly | `be.mhgamework.multibrowser.Editor` (editor only, no references) | `Editor/Core/be.mhgamework.multibrowser.Editor.asmdef` |
| IMGUI assembly | `be.mhgamework.multibrowser.Imgui.Editor` (core) | `Editor/Imgui/be.mhgamework.multibrowser.Imgui.Editor.asmdef` |
| UITK assembly | `be.mhgamework.multibrowser.Uitk.Editor` (core) | `Editor/Uitk/be.mhgamework.multibrowser.Uitk.Editor.asmdef` |
| Tests assembly | `be.mhgamework.multibrowser.Tests.Editor` (core, NUnit) | `Tests/Editor/be.mhgamework.multibrowser.Tests.Editor.asmdef` |
| Host seam | `MultiBrowserHost` (`Find`) | `Core/MultiBrowserHost.cs` |
| Controller | `MultiBrowserController` (`Catalogue`, `Lfs`, `Settings`, `Clipboard`, `Moves` the moves log (its `Count` is the moves version), `CreateFolder`; `Describe` 3.6, `FilesBelow` the Folders counts, `CanChange` the `Assets` rule, `Move` (registers the validated sources with `registerMoveUndo`, the reflected `Undo.RegisterAssetsMoveUndo` looked up in the constructor, then moves), `Rename` (trims, refuses a blank or slash name via `FileName`), `Delete`, `Duplicate(paths, folder, created)`, `PasteFolder(onto)` the paste's target folder by the drop rule, `Paste(onto, pasted)`, `UnityDrop(folder, perform, added)` (Unity's drop through `InternalEditorUtility.ProjectWindowDrag`, the added assets by the folder's disk listing before and after), `AddCreateItems`, `StartCreate`, `PollCreate`, `FinishCreate` (same name rule), navigate to: `NavigatePath` and `NavigateVersion` (the request), `NavigateWindow` (the instance id of the window focused last, 0 = none), `OpenWindows` (the connected UITK windows), `Navigate` (the menu item `UitkWindowMenu` when none is connected), `ConnectWindow`, `DisconnectWindow`, `AssetPath` (an asset under `Assets`, else null; also Locate's and Both ways' rule); `Dispose`; hooks `OnUpdate`, `OnProjectChanged`, `OnAssetsChanged` (follows every reported move, OPS-15) via the nested `AssetsChangedHook` postprocessor, `OnSearchIndexReady`, `OnPropertyMenu` (`EditorApplication.contextualPropertyMenu`); `RebuildNow`, `RebuildAfterInPlaceChange`), `MultiBrowserCreateItem` | `Core/MultiBrowserController.cs` |
| Clipboard | `MultiBrowserClipboard` (`Paths`, `Cut`, `Version`; `Take`, `Clear`, `Remap`) | `Core/MultiBrowserClipboard.cs` |
| Asset catalogue, kinds | `MultiBrowserAssetCatalogue` (+ `Entry`; `Entries`, `IndexOfPath`, `Chips`, `Version`, `UsagesVersion`, `UsagesState`, `UsagesProgress`; `ReadAssetDatabase`, `ReadCatalogueInput`, `Rebuild`, `Build`, `TakeFrom`, in-place `Move` and `Remove`, `SortKey`, `Derive`, `Kinds`, `KindOf`, `SizeLabel`, `AddBadges` (markers), `IsUnused`, `GetDependencies`, `GetUsages`, `CountShown`, `Drop` (the drop rule: a drop's action and folder), `DropFolder` (its folder for project paths; Move to… and paste use it directly), `LoaderRootReason`), `MultiBrowserDropAction`, `MultiBrowserKind`, `MultiBrowserKindMask`, `MultiBrowserKindInfo`, `MultiBrowserCatalogueInput` | `Core/MultiBrowserAssetCatalogue.cs` |
| Usages cache, usages answer | `MultiBrowserAssetUsagesCache` (`State`, `CacheState`, `Progress`, `Version`; `BuildDue`, `StartBuild`, `FilesChanged`, `Poll`, `GetUsages`, `HasUsers`, `SearchIndexReady`, `Dispose`; `ReadMentions`, `AddBinaryExternals`, `Load`, `Save`), `MultiBrowserUsages` (`SameAnswer`, `CopyAnswerFrom`), `MultiBrowserUsagesSource`, `MultiBrowserUsagesStatus` | `Core/MultiBrowserAssetUsagesCache.cs` |
| Pane data, markers | `MultiBrowserAssetDetails` (`LfsUnknown`: a folder's first files without an LFS answer, at most `LfsUnknownListed`, filled by `Describe`), `MultiBrowserBadge` (a marker), `MultiBrowserBadgeColor` | `Core/MultiBrowserAssetDetails.cs` |
| Docks, Auto dock rule | `MultiBrowserDock`, `MultiBrowserAutoDock` (`Choose`) | `Core/MultiBrowserDock.cs` |
| Search | `MultiBrowserSearch` (`Run`, `Score` with its `Tier` enum, `FilterTree` the chip filter, `AddRailRows`, `AddFolders`, `AddChildren` (also the List's rows), `CountChips` the badge counts, `ChipsOn`, `IsThirdParty`, `InThirdParty`, `HidesThirdParty`, `KindOf`, `BuiltInChips`, `UnusedChip`), `MultiBrowserSearchInput`, `MultiBrowserSearchOutput` (`Matches`, `Best`, `Hits`, `HitFolders`), `MultiBrowserSearchRow`, `MultiBrowserHighlight`, `MultiBrowserChip`, `MultiBrowserChipCounts`, `MultiBrowserRailRow` | `Core/MultiBrowserSearch.cs` |
| Tab state | `MultiBrowserTabState` (`View`, `UnitySelection`, `Zoom`, `Back`, `Forward`, `Reveal`, `Select`, `ZoomOutToShow`, `ZoomToFolderOf` (zoom to the folder of), `StandIn`, `LeaveSearch` (`intoFolder`: zoom to the folder of), `Remap`, `DropUnknownChips`, `IsSearching`, `FlatResults` the search's Flat, `ShowsResults`, `HistoryCap`), `MultiBrowserView`, `MultiBrowserUnitySelection`, `MultiBrowserPlace`, `MultiBrowserSections`, `MultiBrowserScrollAnchor` | `Core/MultiBrowserTabState.cs` |
| Path helpers | `MultiBrowserPaths` (`IsOrInside`, `Follow`, `FollowAll`, `AddOutermost` a reported batch without the moves another one carries) | `Core/MultiBrowserPaths.cs` |
| LFS lookup | `MultiBrowserLfsLookup` (`Get`, `CountInFolder`, `Rule`, `Poll`, `Clear`, `ParseCheckAttr`, `ParseGitAttributes`, `FindRule`), `MultiBrowserLfsState`, `MultiBrowserLfsCount`, `MultiBrowserLfsRule` | `Core/MultiBrowserLfsLookup.cs` |
| Settings repository | `MultiBrowserSettingsRepository` (`Pinned`, `Recent`, `RecentCap`, `TogglePins`, `MarkRecent`, `Remap`) | `Core/MultiBrowserSettingsRepository.cs` |
| Darkie data provider interface | `IDarkieDataProvider` (`Read`), `DarkieBrowserData`, `DarkieLoaderAsset` | `Core/IDarkieDataProvider.cs` |
| Create menu hack | `UnityAssetCreateMenuHackApi` (`Start`, `Poll`, `End`, `State`, `Owner`, `DefaultName`, `Extension`), `UnityAssetCreateMenuHackState` | `Core/UnityAssetCreateMenuHackApi.cs` |
| Darkie data provider (Darkie side, namespace `Editor.Features.MultiBrowser`) | `DarkieDataProvider` (over `EditorAssetLoader.HasEditorAssetInRepository`, `EditorAssetsCache.AllEditorAssets`, `EditorAssetsCache.Config.GetRootPath`) | `Features/MultiBrowser/DarkieDataProvider.cs` |
| Registration (Darkie side) | `scope.Register<IDarkieDataProvider, DarkieDataProvider>()`, `scope.Register<MultiBrowserController>()` | `DarkieEditorServiceProvider.cs` |
| Host seam set, container recreation (Darkie side) | `MultiBrowserHost.Find = () => Rts2EditorContext.ActiveContainer?.Get<MultiBrowserController>()` in `DarkieEditorRoot`'s static constructor; `disposeEditorContainer` / `createEditorContainer` on `beforeAssemblyReload`, `RefreshEditorCaches` (menu `Darkie/Refresh Editor Caches`), `OnHotReload` (the configuration assembly), `onPlayModeStateChanged` (dirty configuration) | `DarkieEditorRoot.cs` |
| IMGUI window, collected actions, layout state | `MultiBrowserImguiWindow` (`OnGUI` key block, `RunActions` the drain in `Update`, `ApplyState` shows the tab, `Connect`, `FollowMoves` the tab from the moves log), `MultiBrowserImguiAction`, `MultiBrowserImguiActionKind` (`Select`, `SelectPlace` a rail selection, `RevealRename` the rail's rename, `Reveal`, `Zoom`, `FindReferences`, `Open`, `OpenInNewTab`, `Move`, `MoveTo`, `Rename`, `Delete`, `Duplicate`, `Create`, `FinishCreate`, `TogglePins`, `MarkRecent`, `OpenInInspector`, `CopyPath`, `ShowInExplorer`), `MultiBrowserImguiWindowState` (`ShowDetails`, `DetailWidth`, `Columns`, `SortBeforeSearch`) | `Imgui/MultiBrowserImguiWindow.cs` |
| IMGUI rail | `MultiBrowserImguiRail` | `Imgui/MultiBrowserImguiRail.cs` |
| IMGUI tree | `MultiBrowserImguiTree` (row id = entry index, naming row id −2; `Show`, `BuildRows`, `ActOnFocusedRow`, `Rename` (the menu's Rename calls it directly), `BeginNaming`, `MinWidth`), `MultiBrowserImguiRowAction` | `Imgui/MultiBrowserImguiTree.cs` |
| IMGUI detail pane | `MultiBrowserImguiDetailPane` | `Imgui/MultiBrowserImguiDetailPane.cs` |
| IMGUI context menu | `MultiBrowserImguiContextMenu` | `Imgui/MultiBrowserImguiContextMenu.cs` |
| IMGUI Move to… picker | `MultiBrowserImguiMoveDialog`, `MultiBrowserImguiDialogResult` | `Imgui/MultiBrowserImguiMoveDialog.cs` |
| IMGUI colours and styles | `MultiBrowserImguiStyles` | `Imgui/MultiBrowserImguiStyles.cs` |
| UITK window (the shell) | `MultiBrowserUitkWindow` (`foldersShown`, `contentsFolder` the Contents folder, `ShownFolder`, `FoldersVisible` the column or the open flyout, `ShowTab`, `ShowRail` (also the Folders column's display), `ShowDetails`, `ShowFooter`, `ShowTopBar`, `RunAction`, `ShowMoved`, `rowsVm.OnDrop` (every view's drop callback: the drop rule, the label text, the controller's `UnityDrop` and its added assets selected), `FollowMoves` the tab and the Contents folder from the moves log, `PasteOnto` (the entry a paste goes onto), `EndNaming`, `ZoomTo`, `SelectPath`, `ZoomToShow` (a reveal's zoom root per view), `RevealsIntoFolder` (List and Grid with the Folders column off: a reveal, leaving a search and a creation zoom into the folder), `SwitchView` (the status bar's view switch, `viewButtons`, and Alt+1 / 2 / 3), `tileSize` with `tileSlider` and `SetTileSize` (the Grid's tile size), `OpenFoldersTo`, `SettleSelection`; `pendingPick` the Folders column's arrow-key settle; navigate to: `RevealHere`, `handledNavigate` (the request version taken or noted last; the request taken in `Update`), the controller's `NavigateWindow` set in `OnFocus`, `ConnectWindow` on connecting in `Update`, `DisconnectWindow` in `OnDisable` and on a new controller, `RevealUnitySelection` (Locate, Alt+F1); Control Unity selection: `OnUnitySelectionChanged` (Both ways, subscribed in `OnEnable` / `OnDisable`), `handedToUnity` with `HandToUnity` (the echo guard)) | `Uitk/MultiBrowserUitkWindow.cs` |
| UITK rail (column, strip with the Folders button, flyout) | `MultiBrowserUitkRail` | `Uitk/MultiBrowserUitkRail.cs` |
| UITK Folders column (column, side dock flyout) | `MultiBrowserUitkFolders` | `Uitk/MultiBrowserUitkFolders.cs` |
| UITK rows, the asset view (the tree and the list: the List's children, the flat list; hosts the Grid and hands it its calls while it shows), actions, column layouts, scroll policy | `MultiBrowserUitkRows` (`Bind`, `EnterList`, `Neighbour`, `Shows`, `CaptureAnchor`, `EndName`, `FocusList`; VM `View`, `TileSize`, `OnTileSize`), `MultiBrowserUitkScrollKeeper` (`Apply`, `Waiting()`, `WaitingAnchor`: VIEW-8's scroll for the tree, the list and the Grid), `MultiBrowserUitkAction` (incl. `ShowFolder` the List's and the Grid's folder double-click, `ZoomIn`, `ZoomOut`, `Cut`, `Copy`, `Paste`, `ListUnused` = Show unused), `MultiBrowserUitkRowsState`, `MultiBrowserUitkColumnLayout`, `MultiBrowserUitkColumnState`, `MultiBrowserUitkScroll` | `Uitk/MultiBrowserUitkRows.cs` |
| UITK Grid view (tiles, previews, tile selection and keys, name field, drag out and in) | `MultiBrowserUitkGrid` (`List`, `Bind`, `EnterList`, `Neighbour`, `Shows`, `CaptureAnchor`, `EndName`; `MinTileSize`, `MaxTileSize`, `DefaultTileSize`; the shared preview cache size it grows) | `Uitk/MultiBrowserUitkGrid.cs` |
| UITK row pieces the views share; a view's drag in (the row or tile under the pointer, Ctrl, the feedback, the label under the cursor); the views' drop callback | `MultiBrowserUitkRowParts` (`KindClasses`, `ColourClasses`, `TagText`, `TypeText`, `ModifiedText`, `Highlighted` a search label's rich text, `DragOut`, `AppendRowMenu`, `InTextField`, `InNameField`), `MultiBrowserUitkViewDrop` (`Ctrl`, `RowAt`, `Show` (the highlight and the label, USS class `pb-drop-label`); built for rows by index or for any view by position), `MultiBrowserUitkDropHandler` (the cursor, the folder, the label text) | `Uitk/MultiBrowserUitkRowParts.cs` |
| UITK top bar (with the Locate button) and ⋯ menu (the Control Unity selection group), window settings | `MultiBrowserUitkTopBar` (VM `UnitySelection`, `OnUnitySelection`, `OnLocate`), `MultiBrowserUitkLayout` | `Uitk/MultiBrowserUitkTopBar.cs` |
| UITK filter bar | `MultiBrowserUitkFilterBar` | `Uitk/MultiBrowserUitkFilterBar.cs` |
| UITK line icons (the view switch's `Tree`, `List`, `Grid` too, Locate's `Locate`) | `MultiBrowserUitkIcon` | `Uitk/MultiBrowserUitkIcon.cs` |
| UITK detail pane | `MultiBrowserUitkDetailPane` | `Uitk/MultiBrowserUitkDetailPane.cs` |
| UITK Move to… picker | `MultiBrowserUitkMoveToWindow` | `Uitk/MultiBrowserUitkMoveToWindow.cs` |
| UITK style sheet | `.pb-*` classes | `Uitk/MultiBrowserUitkWindow.uss` |
| Tests (section 7) | `MultiBrowserSearchTests`, `MultiBrowserDockTests`, `MultiBrowserAssetCatalogueTests`, `MultiBrowserAssetCatalogueInPlaceTests`, `MultiBrowserAssetUsagesCacheTests`, `MultiBrowserLfsLookupTests`, `MultiBrowserSettingsRepositoryTests`, `MultiBrowserTabStateTests`, `MultiBrowserClipboardTests` (drop rule, clipboard) | `Tests/Editor/*.cs` |







