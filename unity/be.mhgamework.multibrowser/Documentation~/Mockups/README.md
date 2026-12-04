# MultiBrowser mockups

The screen mockups [MultiBrowserSpec.md](../../MultiBrowserSpec.md) builds on, as PNG renders plus their sources. The spec is the
rule: where a mockup and the spec disagree, the spec wins (the differences are listed per board). The editable original is the Design
canvas "Project Browser V2", https://claude.ai/artifact/B34WJtizkjrExWzFXtX7bt; these files are its copy in the repo. Section numbers
below are the spec's.

- `*.png`: each board rendered at its canvas size.
- `source/*.dc.html`: the boards as the canvas holds them (exact colours, sizes, spacing and sample data; the data sits in each
  file's `renderVals()`). `source/canvas.json`: every board's title, size, position and page, and the canvas notes.
- The folder name ends in `~`, so Unity does not import it.

**Rendering the sources.** A board loads `./support.js`, the canvas's runtime (the canvas serves it as
`artifact-type/dc-runtime.js`). Save that file as `support.js` next to the `.dc.html` files, then per board:
`msedge.exe --headless=new --disable-gpu --hide-scrollbars --screenshot=<Board>.png --window-size=<w>,<h> file:///<folder>/<Board>.dc.html`
with `w` and `h` from `canvas.json`. Fonts (Inter) come from Google Fonts. When a design changes on the canvas, read its
`project/*.dc.html` and `project/canvas.json` again and render them the same way.

## First round (canvas page "V2 mockups")

The first look at the browser: two toolbar rows, the chip row, Pinned / Recent as tree sections. Look, colours, tags, the detail
pane, search results and the menus still hold; the final layout below replaces the UITK window's arrangement.

### Main

![Main](Main.png)

Canvas title "Main: tree, pinned/recent, detail pane", 1280x720 ([source](source/Main.dc.html)). A window zoomed into `Prefabs`,
browsing, `Barracks.prefab` selected, detail pane on. The window's arrangement is the IMGUI window's (5.3): toolbar, chip row, body,
footer.

- Illustrates: NAV-5 (breadcrumb, zoom root), NAV-1 (back / forward), NAV-4 (Unity tabs), SRCH-3 (scope toggle), FILT-2 (chip row),
  FILT-4 (Hide third-party), VIEW-1 (columns, Modified sorted), VIEW-4 (kind tags), VIEW-6 (footer), VIEW-7 (date format), INFO-3
  (Status link icon), INSP-1/2 (Follow Selection), INSP-4, INSP-5 (Asset loader, type / size / date and LFS pills), INSP-6 (preview),
  INSP-7 (inspector foldouts, Open in Inspector), INFO-1 (Used by, Uses; the Config store row's `CFG` tag).
- Differs from the spec: Pinned and Recent show as tree sections and the zoom root as a "PREFABS zoom root" section header; the spec
  puts Pinned / Recent in the rail (NAV-3, LAYOUT-1) and has no section headers. The header has no Pin button (the UITK pane has one,
  5.4 Detail pane). In the UITK window the toolbar, chip row and footer toggles give way to the final layout (5.5).

### SearchTree

![SearchTree](SearchTree.png)

Canvas title "Search: filtered tree (default)", 1280x720 ([source](source/SearchTree.dc.html)). Query `barr`, Whole project, Tree
on: the default results view.

- Illustrates: SRCH-1 (one field, ranked, paths shown by the folders), SRCH-3 (Whole project), SRCH-7 (matched characters bold
  orange), SRCH-9 (footer, tab title "Search: barr"), FILT-1 (search tree, everything open, chain rows: `Assets / Source / SpearHat`,
  `UI / Buttons`), the "N hits" count at the field's end (5.4 Shape and size).
- Differs from the spec: the two-row toolbar (scope and Tree | Flat as labelled segments) is the first round's; the final layout puts
  them as icon toggles in the field (LAYOUT-2). The footer reads "9 hits in 6 folders"; the board's hits sit directly in 5 folders,
  which is SRCH-9's M. The detail pane is abbreviated on purpose ("as in the main view").

### SearchFlat

![SearchFlat](SearchFlat.png)

Canvas title "Search: flat list toggle", 1280x720 ([source](source/SearchFlat.dc.html)). The same search with Flat on, sorted by
Modified.

- Illustrates: FILT-1 (flat list with a Path column, sorted by a clicked column), VIEW-1 (Path column, flat list only), SRCH-7.
- Differs from the spec: the detail pane is hidden to make room for the Path column; the spec keeps the pane by its own rules (5.4
  Shape and size, LAYOUT-4). Two-row toolbar as in SearchTree.

### Details

![Details](Details.png)

Canvas title "Detail pane: material + folder", 900x720 ([source](source/Details.dc.html)). Two detail panes side by side: a file
(`Barracks_Albedo.png`, a texture despite the title) and a folder (`Buildings`).

- Illustrates: INSP-4 (header, path), INSP-5 and LFS-1 (the pill "LFS: yes · rule *.[Pp][Nn][Gg]", LFS-6 for the rule), INSP-6
  (texture preview with format and GPU size, 5.4 Detail pane), INSP-7 (importer inspector with Revert / Apply), INFO-1 (Used by 1, Uses
  0), INSP-10 (folder summary: "13 items · 1 folder · 38 MB", "Asset loader: 6 of 12", "LFS: 4 files" as LFS-4, CONTENTS BY TYPE,
  "Zoom in  Alt+."), INFO-2 (UNUSED IN THIS FOLDER).
- Differs from the spec: the file's type pill reads "Texture · 2048×2048 · 5.6 MB"; the spec's is "<Type> · <size> · <modified>"
  (INSP-5), the dimensions are the UITK preview's info lines (5.4 Detail pane). The folder's unused block shows "Not computed yet (Unity
  Search, per asset)" and a "Find unused" button; the spec answers from the usages cache, shows its state and progress, and its button
  is "Show unused" (5.4 Detail pane, INFO-2). No Pin button in the header (5.4).

### Menu

![Menu](Menu.png)

Canvas title "Context menu + Create", 1000x640 ([source](source/Menu.dc.html)). Right-click on `Barracks.prefab` with Create open;
beside it the Move to… picker for the same asset, query `bui/var`.

- Illustrates: OPS-5 (the menu's items, groups and shortcuts), CRE-1 (Create ▸ Material, Shader Graph (URP Lit), VFX Graph, More…),
  OPS-9 (Move to… picker: caption, ranked folders with their paths, footer), OPS-10 (Copy path, Show in Explorer), INSP-11 (Find
  references), NAV-3 (Pin, Ctrl+P).
- Differs from the spec: the menu's last group has no "Open in new tab" and the menu has no UITK Zoom in / Zoom out group (OPS-5). The
  picker lists `_Variants`, a `ThirdParty/Medieval City Kit/Buildings/Variants` folder and `Buildings` for `bui/var`; by the spec
  (SRCH-4, Fuzzy always off: with `/` a contiguous substring of the path) `bui/var` matches none of them, Hide third-party leaves the
  ThirdParty folder out (FILT-4), and the folder `Barracks.prefab` is in already (`Buildings`) is refused and not listed (OPS-9). The
  picker's footer says "same fuzzy matching as search"; the spec's UITK footer says "same matching as search", the IMGUI one
  "Enter moves · Esc cancels · substring of the name, with '/' of the path" (5.3, 5.4 Move to… picker).

## Final layout (canvas page "Final layout")

The decided UITK window: one 28 px top row, the rail, the filter badges over the detail pane, the ⋯ menu, a bottom or a side dock
picked from the window's shape (5.5). Each board stacks the window in several states, captioned above each state.

Differences all final boards share:

- No sidebar toggle at the top row's left (LAYOUT-7 adds it before back / forward).
- Four search toggles in the field; the spec has five, Match case (`Aa`, Alt+C, SRCH-11) among them (LAYOUT-2).
- The rail's "Alt+1" (the PINNED caption in the bottom dock, "clock or Alt+1" in the side dock): no shortcut focuses the rail, a click
  does (LAYOUT-1, the Decisions table).
- The ⋯ menu is drawn as a custom popup with radio buttons and hints, without an "Inline inspector" item; the spec's is Unity's native
  menu, items checked, disabled "Layout" and "Bottom dock" captions, "Inline inspector" included (LAYOUT-4, INSP-15).
- While searching, the filter row's count reads "6 hits"; the spec's count is always the file count, "<passing> of N files" (LAYOUT-3).
- The file count "6 of 12 files" counts the browsed folder (`Buildings`); the spec counts the files below the scope root (the zoom
  root, `Prefabs`) that the query matches (LAYOUT-3).
- The GP filter badge is `#6fb3f5`; the spec gives GP its chip's kind colour, the prefab `#4c9cf0` (LAYOUT-3). The AU badge's
  `#4cc3b0` is the UITK window's Audio colour (5.4); the IMGUI window's Audio is `#b5c45a` (5.3).
- The detail pane's header carries the type / size pill and the asset loader pill on the name line, with no path row and no Pin
  button; the spec's header is the kind tag, the name, Pin (and Zoom in for a folder), then the selectable path with Copy, then the
  pills (INSP-4, 5.4 Detail pane).
- `AbilityIcons` shows while the Prefabs and Materials badges are on; the chip filter hides a folder with no passing file below it
  (FILT-5).
- The final boards draw no drag and drop, cut / copy / paste or Zoom menu items; they are in the spec (OPS-4, OPS-14, OPS-5).

### FinalBottom

![FinalBottom](FinalBottom.png)

Canvas title "Bottom dock · ⋯ Bottom dock: Split (Folders | Contents)", 1800x1220 ([source](source/FinalBottom.dc.html)). The bottom
dock with Bottom dock = Split, three states: browsing `Buildings` with the Prefabs and Materials badges on and the ⋯ menu open;
searching `barr` (the × in the field, hits as a tree in Contents, Folders dimmed where nothing hits); Details off (the badges move to
a bottom bar with the file count "6 of 12 files").

- Illustrates: LAYOUT-1 (full 200 px rail: PINNED, RECENT), LAYOUT-2 (top row, hit count, ×), LAYOUT-3 (badges on top of the details,
  Clear, the count; the bottom bar with Details off), LAYOUT-4 (⋯ menu: Details pane Ctrl+I, Follow Selection, Layout Auto / Side /
  Bottom, Bottom dock One tree / Split), LAYOUT-5 (bottom dock), LAYOUT-6 (Split: Folders pane with subtree counts, Contents list of the
  folder's direct children; dimmed folders while searching), FILT-1 and FILT-5, NAV-3.
- Differs from the spec: the Folders pane has no zoom root row (`Prefabs`) on top; the spec shows the zoom root as the one top row,
  always open (LAYOUT-6). The Contents list of `Buildings` leaves out its subfolder `_Variants`; the spec lists the direct children,
  folders first (LAYOUT-6). The Contents list has no Status column; the spec gives it the one tree's columns, Status included
  (LAYOUT-6). The counts follow the spec's reading: the whole subtree (Buildings 6 holds `_Variants` 2).

### FinalBottomTree

![FinalBottomTree](FinalBottomTree.png)

Canvas title "Bottom dock · ⋯ Bottom dock: One tree (as today)", 1800x1220 ([source](source/FinalBottomTree.dc.html)). The bottom
dock with Bottom dock = One tree, the same three states as FinalBottom.

- Illustrates: LAYOUT-6 (One tree), LAYOUT-1 to LAYOUT-5 as FinalBottom, FILT-1 (search hits as a tree), FILT-5.
- Differs from the spec: columns Name, Type, Size, Modified; the spec's One tree has Name, Status, Type, Size, Modified, with the asset
  loader marker in Status (LAYOUT-6, INFO-3). The tree's folder rows show file counts (`AbilityIcons 12`); the spec shows counts only in
  Split's Folders pane (LAYOUT-6).

### FinalSide

![FinalSide](FinalSide.png)

Canvas title "Side dock (tall window): browsing, pinned + recent, searching, details off", 1960x1040
([source](source/FinalSide.dc.html)). Four side docks (460 px wide) side by side: browsing with badges over the details; the clock's
Pinned + Recent flyout open over the tree; searching `barr`; Details off with the badges at the bottom.

- Illustrates: LAYOUT-5 (side dock: tree over details), LAYOUT-2 (breadcrumb on its own 22 px row, indented 32 px; the field fills
  the top row), LAYOUT-1 (28 px strip: clock, pinned icons; the 230 px flyout), LAYOUT-3 (one 28 px badge row over the details, at the
  bottom with Details off), the side dock's columns Name and Modified (5.4 Rows), FILT-1.
- Differs from the spec: the filter row shows the count before Clear and without "files" ("6 of 12  Clear"); the spec's row is the
  badges, Clear, then "6 of 12 files" (LAYOUT-3). The tree's folder rows show file counts (`AbilityIcons 12`); the spec shows counts only
  in Split's Folders pane (LAYOUT-6). Shared differences above (Alt+1 on the caption, no sidebar toggle, four toggles).

### FinalComponents

![FinalComponents](FinalComponents.png)

Canvas title "Components: where each part sits + what each does", 1800x1400 ([source](source/FinalComponents.dc.html)). Where the
six per-window parts sit in the bottom dock (details on and off) and the side dock, the six shared parts, and a card per part (for,
holds, gets, gives, never).

- Illustrates: section 6 "Inside a window: shell and views" (the shell decides, views only draw and report, asset rules live in the
  shared parts), LAYOUT-1 to LAYOUT-6, VIEW-8 (scroll policy), INSP-13 (the pane rebuilds only on a new target), INSP-14 (only a real
  edit counts toward Recent), FILT-5.
- Differs from the spec: the shared parts' names (Asset index, Search and filter, Reference finder, Pins and recent, Asset actions,
  Badge providers) are the board's; the spec's parts and their names are in 6.1 (asset catalogue, usages cache, search, controller,
  settings repository, clipboard, LFS lookup, Darkie data provider, create menu hack). The top bar card has four toggles and no sidebar
  toggle.

### FinalComponentsFlow

![FinalComponentsFlow](FinalComponentsFlow.png)

Canvas title "Components: how they talk, key flows, part to code", 1800x1560 ([source](source/FinalComponentsFlow.dc.html)). The
component diagram (who tells or asks whom, and what passes), six key flows, and a part-to-code table.

- Illustrates: 6.2 key flows (search after a 120 ms pause, a filter badge click, selecting an asset, a resize or ⋯ setting, a save or
  import, a rename / create / move / delete), LAYOUT-5 (≥ 1100 px, ≥ 2.5 × height, 10 % hysteresis), LAYOUT-3, VIEW-8 (Keep, Top,
  Restore), INSP-14.
- Differs from the spec: the selection flow says "the shell adds a history step"; a selection is no history step (NAV-1: zooms, reveals,
  a move's selection and leaving a search that widens are). The part-to-code table names the classes of the browser the board was drawn
  from, not this package's; the spec's appendix (section 11) is the code map. The flows describe the same behaviour as 6.2 in the
  board's part names.

## Views v3 (canvas page "Views v3")

The UITK window's views and sidebars: Places and Folders as two columns, the Folders pick as the second-level zoom, Tree / List /
Grid as the view switch that also decides how search results show, the side dock's strip with its flyouts, and the ways into the
browser from outside. Sample counts (files per folder, hits, "N files") are illustrative on every board; the spec's rules for them
are NAV-13 and VIEW-6.

### V3Views

![V3Views](V3Views.png)

Canvas title "V3 views: Places + Folders columns, Folders pick = second-level zoom", 1800x1220 ([source](source/V3Views.dc.html)).
Three windows: Tree with Places and Folders on and Buildings picked; List with Folders on and Places off; Tree with Folders off.

- Illustrates: NAV-13 (Folders column with dimmed subtree counts, the pick shown by every view, the breadcrumb naming the zoom root,
  footer `N items in Buildings`), LAYOUT-8 (the two toggles, Places 200 px), VIEW-9 (status bar view switch), VIEW-10 (List: direct
  children, folders first, no Path column), VIEW-6 (footer), INSP-16 (the top row's right end).
- Differs from the spec: the Folders column is drawn 240 px wide, LAYOUT-8 says 260 px. The Locate button (NAV-14) is drawn as a
  four-point star, the spec's icon is a crosshair. The counts do not add up (Buildings 11 beside nine direct children and a List
  footer of 9 items); the spec's counts are the files at or below the folder.

### V3Search

![V3Search](V3Search.png)

Canvas title "V3 grid + searching: the view decides tree / flat", 1800x1220 ([source](source/V3Search.dc.html)). Grid at a folder
with its tiles; List searching `barr`; Grid searching `barr` with Folders off.

- Illustrates: VIEW-11 (tiles, kind tags, tile size slider, folder dimmed under the name in results, selected tile), VIEW-10 (no
  Tree | Flat toggle, List shows the Path column, Grid the ranked hits), NAV-13 (Folders column counts = hits, folders without a
  hit dim, search below the zoom root), VIEW-6 (footer `6 hits in 2 folders`), VIEW-9.
- Differs from the spec: the folder tile draws a "DIR" kind tag in its preview's lower-left corner; VIEW-11 gives folders the folder
  icon alone, a kind tag only to other kinds. The List's Path column shows the parent's path from the zoom root's name
  (`Prefabs/Buildings`), the Grid's second line from below it (`Buildings`), as VIEW-11 words it for hits below the zoom root.

### V3Side

![V3Side](V3Side.png)

Canvas title "V3 side dock: strip with Places + Folders flyouts, three views", 1500x1000 ([source](source/V3Side.dc.html)). Three side
docks: Tree; List with the Folders flyout open; Grid with four tiles a row at 88 px.

- Illustrates: LAYOUT-8 (strip: clock, Folders button, pins; the 230 px Folders flyout over the views), NAV-13 (the views show the
  Contents folder, Buildings, also with the flyout closed), VIEW-9, VIEW-11 (tile size slider), VIEW-6.
- Differs from the spec: the Folders flyout draws no counts after the folder names, NAV-13 gives every row one. The breadcrumb
  ends in `Buildings` (the Contents folder); NAV-13 has it name the zoom root, `Prefabs`. The Grid window's footer reads `9 items in
  Buildings` without `· 1 selected` while a tile is selected. The strip's pins are drawn with kind tags (`DIR`, `MT`).

### V3Navigate

![V3Navigate](V3Navigate.png)

Canvas title "V3 navigate to + drag in: inspector menu, Locate, Control Unity selection, Explorer drop", 1800x1000
([source](source/V3Navigate.dc.html)). Unity's Inspector menu; the browser's Locate button and ⋯ menu; a drop from Explorer.

- Illustrates: NAV-14 (the object field's menu entry, the Locate button), INSP-16 (Off / Browser → Unity / Both ways), LAYOUT-8 (⋯
  menu: Details pane, Inline inspector, Control Unity selection, Layout), OPS-4 (drop rule by source, Ctrl copy), OPS-16 (Grid drop
  on a folder tile, Unity's drop, the label).
- Differs from the spec: the inspector menu shows a second item, "Show in Project Browser (new tab)", and a right-aligned asset name
  on the first; NAV-14 offers the single "Show in Project Browser". The Locate tooltip appends the asset's name; the spec's text is
  "Reveal Unity's selection here (Alt+F1)". The drop label reads "+ Import 3 files into _Variants" and a second line lists the file
  names; the spec's label is "Import 3 files into _Variants". The drop table does not list OPS-16's refusals (results: file tiles
  and empty space refuse). The browser window is abbreviated: no Places / Folders toggles, no field toggles, no column header.

## Explored and rejected boards (stay on the canvas)

Options weighed before the final layout. They are not copied here; the canvas keeps them.

Page "V2 mockups", previews (grid and tall thumbnail rows are out of scope, VIEW-2):

- ThumbRows: "G-C List with 48/96 px thumbnail rows (extends Main)"
- GridFolders: "G-A Grid at a folder level: folder tiles + jump menu"
- GridTiles: "G-A Grid zoomed into a folder: folders first, then files"
- Thumb: "Thumbnail component (shared)"

Page "Polish round 1":

- PolishRecentRail: "R-A Places rail: pinned + recent in a left column" (chosen, as LAYOUT-1)
- PolishRecentPopup: "R-B Ctrl+E popup: pinned + recent, type to filter"
- PolishRecentChips: "R-C Pinned chips in the breadcrumb bar + recent in empty Ctrl+K"
- PolishRecentStrip: "R-D Bookmarks strip: pinned tabs + Recent dropdown"
- PolishChromeOneRow: "C-A One row 30 px: Filter dropdown + tokens in the field"
- PolishChromeInField: "C-B One row 28 px: toggles as icons at the field end"
- PolishChromeFilterRow: "C-C Chips row only while a filter is on: 28 / 52 px"
- PolishChromeSearchMode: "C-D Row swaps breadcrumb / search: 28 px"
- PolishChromeChosen: "C-E C-A + C-B's icon toggles: Filter menu, tokens"
- PolishChromeTypeToggles: "C-F Same row with type toggle buttons instead of the menu"
- PolishDockThreePane: "L-A Bottom dock: folder tree | contents | detail"
- PolishDockMiller: "L-B Bottom dock: Miller columns"
- PolishDockFlat: "L-C Bottom dock: flat folder list + collapsed detail"
- PolishRecBottom: "Recommended: bottom dock (auto when wide)"
- PolishRecSide: "Recommended: side dock (auto when tall)"
- PolishFilterChips: "Filter chip without text: before / after"
- PolishFilterDetailTop: "F-A Chips on top of the detail pane"
- PolishFilterDetailStrip: "F-B Toggle strip on the detail pane edge"
- PolishFilterRail: "F-C Filter block at the bottom of the Places rail"
- PolishFilterColumn: "F-D Filter column before the detail pane"
- PolishFilterSide: "Side dock: R-A collapsed to 28 px + filter row on the detail pane"
