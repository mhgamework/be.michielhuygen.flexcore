using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// How a tab's asset view draws the shown folder and the search results: Tree (the tree, results as the search tree), List and Grid
    /// (results ranked flat). The values are stored in serialized tabs
    /// </summary>
    public enum MultiBrowserView
    {
        Tree = 0,
        List = 1,
        Grid = 2
    }

    /// <summary>
    /// Whether a tab's selection controls Unity's Selection: not at all, browser to Unity, or both ways (Unity's selection revealed in
    /// the browser too). The values are stored in serialized tabs
    /// </summary>
    public enum MultiBrowserUnitySelection
    {
        Off = 0,
        ToUnity = 1,
        BothWays = 2
    }

    /// <summary>
    /// Where a row shows: the Places rail's Pinned and Recent, or the asset view's zoom root contents. The values are stored in serialized
    /// scroll anchors
    /// </summary>
    public enum MultiBrowserSections
    {
        None = 0,
        Pinned = 1,
        Recent = 2,
        ZoomRoot = 4
    }

    /// <summary>
    /// A row of a window's asset view that keeps its place on screen: its section (ZoomRoot) and path, and its top's distance below the
    /// top of the view. Section None = no anchor
    /// </summary>
    [Serializable]
    public struct MultiBrowserScrollAnchor
    {
        public MultiBrowserSections Section;

        public string Path;

        public float Dy;
    }

    /// <summary>
    /// A place a tab can go back or forward to
    /// </summary>
    [Serializable]
    public struct MultiBrowserPlace
    {
        public string ZoomRoot;
        public List<string> Selected;

        /// <summary>
        /// Where the list was scrolled when the tab left this place
        /// </summary>
        public MultiBrowserScrollAnchor Scroll;
    }

    /// <summary>
    /// Where one browser tab is and what it shows, serialized with its window (survives domain reloads and editor restarts). Plain data
    /// with the navigation steps; never touches assets
    /// </summary>
    [Serializable]
    public sealed class MultiBrowserTabState
    {
        public const int HistoryCap = 50;

        /// <summary>
        /// The folder shown as the tree's root, "Assets/Source"
        /// </summary>
        public string ZoomRoot = "Assets";

        /// <summary>
        /// Oldest first, at most <see cref="HistoryCap"/>; History[HistoryIndex] is the current place, written when the tab leaves it
        /// </summary>
        public List<MultiBrowserPlace> History = new List<MultiBrowserPlace> { new MultiBrowserPlace { ZoomRoot = "Assets", Selected = new List<string>() } };

        public int HistoryIndex;

        /// <summary>
        /// Paths of the expanded folders, also outside the zoom root
        /// </summary>
        public List<string> Expanded = new List<string>();

        public List<string> Selected = new List<string>();

        /// <summary>
        /// The selected path the detail pane shows (the last clicked row), "" = none: the pane shows the zoom root
        /// </summary>
        public string Focused = "";

        /// <summary>
        /// The selection while the query or the chips hide it and a shown row stands in (<see cref="StandIn"/>); empty for none. A window
        /// selects it again once its rows show it, and <see cref="LeaveSearch"/> brings it back
        /// </summary>
        public List<string> HiddenSelected = new List<string>();

        /// <summary>
        /// The current place's scroll anchor, kept by the window as its list scrolls; a history step stores it with the place it leaves
        /// </summary>
        public MultiBrowserScrollAnchor Scroll;

        /// <summary>
        /// The search text; with no chip on either, an empty one shows the asset tree
        /// </summary>
        public string Query = "";

        /// <summary>
        /// Labels of the chips that are on
        /// </summary>
        public List<string> ActiveChips = new List<string>();

        /// <summary>
        /// Search below Assets instead of below the zoom root
        /// </summary>
        public bool WholeProject;

        /// <summary>
        /// How the asset view draws the shown folder and the results (<see cref="FlatResults"/>)
        /// </summary>
        public MultiBrowserView View;

        /// <summary>
        /// The search's loose matching (<see cref="MultiBrowserSearchInput.Fuzzy"/>) instead of a plain substring
        /// </summary>
        public bool Fuzzy;

        /// <summary>
        /// The search compares text with case (<see cref="MultiBrowserSearchInput.MatchCase"/>)
        /// </summary>
        public bool MatchCase;

        /// <summary>
        /// Leaves the Assets/ThirdParty* folders out of the tree and the search
        /// </summary>
        public bool HideThirdParty = true;

        /// <summary>
        /// A selection also sets Unity's Selection (ToUnity and BothWays), as in Unity's Project window; BothWays also reveals Unity's
        /// selection in the browser
        /// </summary>
        public MultiBrowserUnitySelection UnitySelection;

        /// <summary>
        /// A query or a chip is on: the tab shows the search result
        /// </summary>
        public bool IsSearching() => !string.IsNullOrWhiteSpace(Query) || ActiveChips.Count > 0;

        /// <summary>
        /// Results rank flat (List and Grid) instead of forming the search tree (Tree): the search's <see cref="MultiBrowserSearchInput.Flat"/>
        /// </summary>
        public bool FlatResults() => View != MultiBrowserView.Tree;

        /// <summary>
        /// The search's rows replace the tree: a query, or chips in a flat view. Chips without a query in the tree filter the normal tree
        /// instead (<see cref="MultiBrowserSearch.FilterTree"/>), which keeps its expand state
        /// </summary>
        public bool ShowsResults() => !string.IsNullOrWhiteSpace(Query) || FlatResults() && ActiveChips.Count > 0;

        /// <summary>
        /// Drops the chip labels <paramref name="chips"/> (the catalogue's chip bar) does not have: a stored chip that no longer exists
        /// makes no search. A window calls it before it reads <see cref="IsSearching"/> for a catalogue; allocates nothing
        /// </summary>
        public void DropUnknownChips(List<MultiBrowserChip> chips)
        {
            for (var i = ActiveChips.Count - 1; i >= 0; i--)
            {
                var known = false;
                foreach (var chip in chips)
                    if (chip.Label == ActiveChips[i])
                    {
                        known = true;
                        break;
                    }

                if (!known) ActiveChips.RemoveAt(i);
            }
        }

        /// <summary>
        /// Zooms into <paramref name="folder"/> as a history step; false when it is the zoom root already
        /// </summary>
        public bool Zoom(string folder)
        {
            if (folder == ZoomRoot) return false;
            Step();
            ZoomRoot = folder;
            return true;
        }

        /// <summary>
        /// The previous place's zoom root and selection; false at the oldest
        /// </summary>
        public bool Back()
        {
            if (HistoryIndex <= 0) return false;
            History[HistoryIndex] = Here();
            HistoryIndex--;
            GoTo(History[HistoryIndex]);
            return true;
        }

        public bool Forward()
        {
            if (HistoryIndex >= History.Count - 1) return false;
            History[HistoryIndex] = Here();
            HistoryIndex++;
            GoTo(History[HistoryIndex]);
            return true;
        }

        /// <summary>
        /// Selects <paramref name="path"/> alone and shows it in the pane, as a history step (a reference row's click); false when it is
        /// the selection already. The zoom root is left: <see cref="ZoomOutToShow"/> widens it
        /// </summary>
        public bool Reveal(string path)
        {
            if (Selected.Count == 1 && Selected[0] == path) return false;
            Step();
            Select(path);
            return true;
        }

        /// <summary>
        /// Selects <paramref name="path"/> alone ("" = nothing) and shows it in the pane, without a history step; a selection the search
        /// hid is forgotten
        /// </summary>
        public void Select(string path)
        {
            HiddenSelected.Clear();
            Selected = path == "" ? new List<string>() : new List<string> { path };
            Focused = path;
        }

        /// <summary>
        /// Widens the zoom root until it holds <paramref name="path"/> (or is it), a history step when <paramref name="historyStep"/>;
        /// false when it holds it already
        /// </summary>
        public bool ZoomOutToShow(string path, bool historyStep)
        {
            var root = ZoomRoot;
            while (root != "Assets" && !MultiBrowserPaths.IsOrInside(path, root)) root = root.Substring(0, root.LastIndexOf('/'));
            if (root == ZoomRoot) return false;
            if (historyStep) Step();
            ZoomRoot = root;
            return true;
        }

        /// <summary>
        /// Zooms into the folder <paramref name="path"/> is in, a history step when <paramref name="historyStep"/>: a view that lists one
        /// level (List, Grid) shows the path there. False when that folder is the zoom root already, or for Assets
        /// </summary>
        public bool ZoomToFolderOf(string path, bool historyStep)
        {
            var slash = path.LastIndexOf('/');
            if (slash < 0) return false;
            var folder = path.Substring(0, slash);
            if (folder == ZoomRoot) return false;
            if (historyStep) Step();
            ZoomRoot = folder;
            return true;
        }

        /// <summary>
        /// The rows show none of the selection because the query or the chips hide it: it is remembered in <see cref="HiddenSelected"/>
        /// (unless it is already) and <paramref name="standIn"/> ("" = nothing) is selected in its place, without a history step
        /// </summary>
        public void StandIn(string standIn)
        {
            if (HiddenSelected.Count == 0) HiddenSelected = Selected;
            Selected = standIn == "" ? new List<string>() : new List<string> { standIn };
            Focused = standIn;
        }

        /// <summary>
        /// Ends the search (Esc, an emptied query): the query clears, the chips too unless <paramref name="keepChips"/>; a selection the
        /// search hid comes back, and the zoom root widens until it holds the first selected asset, or with <paramref name="intoFolder"/>
        /// (a view that lists one level, List and Grid, shows it there) becomes that asset's folder; a history step when it moves
        /// </summary>
        public void LeaveSearch(bool keepChips, bool intoFolder = false)
        {
            Query = "";
            if (!keepChips) ActiveChips.Clear();
            if (HiddenSelected.Count > 0)
            {
                Selected = HiddenSelected;
                Focused = Selected[0];
                HiddenSelected = new List<string>();
            }

            if (Selected.Count == 0) return;
            if (intoFolder) ZoomToFolderOf(Selected[0], true);
            else ZoomOutToShow(Selected[0], true);
        }

        /// <summary>
        /// An asset or folder moved or was renamed from <paramref name="from"/> to <paramref name="to"/> (null = deleted): the selection,
        /// the hidden selection, the focused path, the expanded folders, the zoom root, the scroll anchors and the history's places follow
        /// it and everything inside it. Deleted paths leave the lists, a deleted zoom root becomes the folder <paramref name="from"/> was
        /// in, a deleted anchor row is no anchor
        /// </summary>
        public void Remap(string from, string to)
        {
            if (from == to) return;
            var fromFolder = from.LastIndexOf('/') > 0 ? from.Substring(0, from.LastIndexOf('/')) : "Assets";
            ZoomRoot = MultiBrowserPaths.Follow(ZoomRoot, from, to) ?? fromFolder;
            Focused = MultiBrowserPaths.Follow(Focused, from, to) ?? "";
            MultiBrowserPaths.FollowAll(Selected, from, to);
            MultiBrowserPaths.FollowAll(HiddenSelected, from, to);
            MultiBrowserPaths.FollowAll(Expanded, from, to);
            Scroll = FollowAnchor(Scroll, from, to);
            for (var i = 0; i < History.Count; i++)
            {
                var place = History[i];
                place.ZoomRoot = MultiBrowserPaths.Follow(place.ZoomRoot, from, to) ?? fromFolder;
                MultiBrowserPaths.FollowAll(place.Selected, from, to);
                place.Scroll = FollowAnchor(place.Scroll, from, to);
                History[i] = place;
            }
        }

        /// <summary>
        /// <paramref name="anchor"/> after a move, rename or delete; an anchor without a path stays
        /// </summary>
        private static MultiBrowserScrollAnchor FollowAnchor(MultiBrowserScrollAnchor anchor, string from, string to)
        {
            if (string.IsNullOrEmpty(anchor.Path)) return anchor;
            anchor.Path = MultiBrowserPaths.Follow(anchor.Path, from, to);
            return anchor.Path == null ? default : anchor;
        }

        /// <summary>
        /// The current place becomes a history step: written into its slot, the forward steps dropped, a new current slot after it, the
        /// oldest dropped past <see cref="HistoryCap"/>. The new place has no scroll anchor and no hidden selection yet
        /// </summary>
        private void Step()
        {
            History[HistoryIndex] = Here();
            History.RemoveRange(HistoryIndex + 1, History.Count - HistoryIndex - 1);
            Scroll = default;
            HiddenSelected = new List<string>();
            History.Add(Here());
            HistoryIndex++;
            if (History.Count <= HistoryCap) return;
            History.RemoveAt(0);
            HistoryIndex--;
        }

        private MultiBrowserPlace Here() => new MultiBrowserPlace { ZoomRoot = ZoomRoot, Selected = new List<string>(Selected), Scroll = Scroll };

        /// <summary>
        /// Back or forward to <paramref name="place"/>: its zoom root, selection and scroll anchor; a hidden selection stays behind
        /// </summary>
        private void GoTo(MultiBrowserPlace place)
        {
            ZoomRoot = place.ZoomRoot;
            Selected = new List<string>(place.Selected);
            Scroll = place.Scroll;
            HiddenSelected = new List<string>();
        }
    }
}
