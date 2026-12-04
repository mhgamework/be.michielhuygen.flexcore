using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// A tab's history: zoom steps, back and forward with the selection of each place, a new step dropping the forward ones, the cap, a
    /// reference reveal whose zoom-out is part of the same step, a flat view's zoom into the revealed path's folder; the tab following a move, rename or delete, and a batch of moves Unity
    /// reported (a folder move and its undo); stored chips that no longer exist; the view's results; a tab stored with the old flags
    /// </summary>
    [TestFixture]
    public class MultiBrowserTabStateTests
    {
        [Test]
        public void ZoomBackForward_RestoreEachPlacesZoomRootAndSelection_ANewStepDropsTheForwardOnes()
        {
            var tab = new MultiBrowserTabState();
            tab.Selected.Add("Assets/A.prefab");
            var zoomed = tab.Zoom("Assets/Art");
            tab.Selected = new List<string> { "Assets/Art/B.png" };
            tab.Zoom("Assets/Art/Sub");
            var sameAgain = tab.Zoom("Assets/Art/Sub");

            var back = tab.Back();
            var placeArt = (tab.ZoomRoot, string.Join(",", tab.Selected));
            tab.Back();
            var placeAssets = (tab.ZoomRoot, string.Join(",", tab.Selected));
            var pastOldest = tab.Back();
            var forward = tab.Forward();
            var forwardArt = (tab.ZoomRoot, string.Join(",", tab.Selected));
            tab.Zoom("Assets/Other");
            var forwardAfterStep = tab.Forward();
            tab.Back();

            Assert.IsTrue(zoomed);
            Assert.IsFalse(sameAgain);
            Assert.IsTrue(back);
            Assert.AreEqual(("Assets/Art", "Assets/Art/B.png"), placeArt);
            Assert.AreEqual(("Assets", "Assets/A.prefab"), placeAssets);
            Assert.IsFalse(pastOldest);
            Assert.IsTrue(forward);
            Assert.AreEqual(("Assets/Art", "Assets/Art/B.png"), forwardArt);
            Assert.IsFalse(forwardAfterStep);
            Assert.AreEqual("Assets/Art", tab.ZoomRoot);
        }

        [Test]
        public void History_KeepsTheLastCapPlaces()
        {
            var tab = new MultiBrowserTabState();
            for (var i = 0; i < MultiBrowserTabState.HistoryCap + 10; i++) tab.Zoom("Assets/F" + i);

            var steps = 0;
            while (tab.Back()) steps++;

            Assert.AreEqual(MultiBrowserTabState.HistoryCap, tab.History.Count);
            Assert.AreEqual(MultiBrowserTabState.HistoryCap - 1, steps);
            Assert.AreEqual("Assets/F10", tab.ZoomRoot);
        }

        [Test]
        public void Reveal_IsOneStepWithItsZoomOut_BackReturnsToThePlaceBefore()
        {
            var tab = new MultiBrowserTabState();
            tab.Zoom("Assets/Art/Sub");
            tab.Selected.Add("Assets/Art/Sub/C.mat");

            var revealed = tab.Reveal("Assets/Code/X.cs");
            var widened = tab.ZoomOutToShow("Assets/Code/X.cs", false);
            var revealedAgain = tab.Reveal("Assets/Code/X.cs");
            var shown = (tab.ZoomRoot, string.Join(",", tab.Selected), tab.Focused);
            tab.Back();

            Assert.IsTrue(revealed);
            Assert.IsTrue(widened);
            Assert.IsFalse(revealedAgain);
            Assert.AreEqual(("Assets", "Assets/Code/X.cs", "Assets/Code/X.cs"), shown);
            Assert.AreEqual(("Assets/Art/Sub", "Assets/Art/Sub/C.mat"), (tab.ZoomRoot, string.Join(",", tab.Selected)));
        }

        [Test]
        public void ZoomToFolderOf_ZoomsIntoThePathsFolder_AStepWhenAsked_NothingForItsOwnFolderOrAssets()
        {
            var tab = new MultiBrowserTabState();
            tab.Zoom("Assets/Art");
            tab.Selected.Add("Assets/Art/Rock.png");

            var revealed = tab.Reveal("Assets/Code/Sub/X.cs");
            var zoomed = tab.ZoomToFolderOf("Assets/Code/Sub/X.cs", false);
            var shown = (tab.ZoomRoot, tab.HistoryIndex);
            var sameFolder = tab.ZoomToFolderOf("Assets/Code/Sub/Y.cs", true);
            var stepped = tab.ZoomToFolderOf("Assets/Deep/Mat.mat", true);
            var stepIndex = tab.HistoryIndex;
            var assets = tab.ZoomToFolderOf("Assets", true);
            tab.Back();
            var back = tab.ZoomRoot;
            tab.Back();

            Assert.IsTrue(revealed);
            Assert.IsTrue(zoomed);
            Assert.AreEqual(("Assets/Code/Sub", 2), shown);
            Assert.IsFalse(sameFolder);
            Assert.IsTrue(stepped);
            Assert.AreEqual(3, stepIndex);
            Assert.IsFalse(assets);
            Assert.AreEqual("Assets/Code/Sub", back);
            Assert.AreEqual(("Assets/Art", "Assets/Art/Rock.png"), (tab.ZoomRoot, string.Join(",", tab.Selected)));
        }

        [Test]
        public void Remap_TheTabAndItsHistoryFollowAMove_ADeleteDropsThePaths_ADeletedZoomRootBecomesTheFolderAbove()
        {
            var tab = new MultiBrowserTabState();
            tab.Selected.Add("Assets/Source/Art/Rock.prefab");
            tab.Zoom("Assets/Source/Art/Sub");
            tab.Selected = new List<string> { "Assets/Source/Art/Sub/Tex.png", "Assets/Source/Artwork.png", "Assets/Old.mat" };
            tab.Focused = "Assets/Source/Art/Sub/Tex.png";
            tab.Expanded.AddRange(new[] { "Assets/Source", "Assets/Source/Art", "Assets/Source/Art/Sub", "Assets/Gone" });

            tab.Remap("Assets/Source/Art", "Assets/Source/Props");
            tab.Remap("Assets/Old.mat", null);
            tab.Remap("Assets/Gone", null);
            var moved = (tab.ZoomRoot, string.Join(",", tab.Selected), tab.Focused, string.Join(",", tab.Expanded));
            tab.Back();
            var movedBack = (tab.ZoomRoot, string.Join(",", tab.Selected));
            tab.Forward();
            tab.Remap("Assets/Source/Props", null);
            var deleted = (tab.ZoomRoot, string.Join(",", tab.Selected), tab.Focused, string.Join(",", tab.Expanded));
            tab.Back();

            Assert.AreEqual(("Assets/Source/Props/Sub", "Assets/Source/Props/Sub/Tex.png,Assets/Source/Artwork.png", "Assets/Source/Props/Sub/Tex.png",
                "Assets/Source,Assets/Source/Props,Assets/Source/Props/Sub"), moved);
            Assert.AreEqual(("Assets", "Assets/Source/Props/Rock.prefab"), movedBack);
            Assert.AreEqual(("Assets/Source", "Assets/Source/Artwork.png", "", "Assets/Source"), deleted);
            Assert.AreEqual(("Assets", ""), (tab.ZoomRoot, string.Join(",", tab.Selected)));
        }

        [Test]
        public void ReportedMoves_TheFilesAFolderCarriesLeaveTheBatch_TheTabFollowsTheFolderMoveAndItsUndo()
        {
            // Unity can list a moved folder's files as moved too, in no promised order; its undo reports the moves reversed
            var tab = new MultiBrowserTabState();
            tab.Zoom("Assets/Mover/Zoomed");
            tab.Selected = new List<string> { "Assets/Mover/Zoomed/Rock.png", "Assets/Other.mat" };
            tab.Expanded.Add("Assets/Mover");
            var move = new (string From, string To)[]
            {
                ("Assets/Mover/Zoomed/Rock.png", "Assets/Beta/Mover/Zoomed/Rock.png"), ("Assets/Mover", "Assets/Beta/Mover"),
                ("Assets/Mover/Zoomed", "Assets/Beta/Mover/Zoomed"), ("Assets/Mover/Sub.png", "Assets/Elsewhere/Sub.png"), ("Assets/Other.mat", "Assets/Beta/Other.mat")
            };
            var undo = Array.ConvertAll(move, m => (m.To, m.From));
            var moves = new List<(string From, string To)>();

            MultiBrowserPaths.AddOutermost(move, moves);
            foreach (var (from, to) in moves) tab.Remap(from, to);
            var moved = (tab.ZoomRoot, string.Join(",", tab.Selected), string.Join(",", tab.Expanded));
            var undoStart = moves.Count;
            MultiBrowserPaths.AddOutermost(undo, moves);
            for (var i = undoStart; i < moves.Count; i++) tab.Remap(moves[i].From, moves[i].To);

            CollectionAssert.AreEqual(new[]
            {
                ("Assets/Mover", "Assets/Beta/Mover"), ("Assets/Mover/Sub.png", "Assets/Elsewhere/Sub.png"), ("Assets/Other.mat", "Assets/Beta/Other.mat"),
                ("Assets/Beta/Mover", "Assets/Mover"), ("Assets/Elsewhere/Sub.png", "Assets/Mover/Sub.png"), ("Assets/Beta/Other.mat", "Assets/Other.mat")
            }, moves);
            Assert.AreEqual(("Assets/Beta/Mover/Zoomed", "Assets/Beta/Mover/Zoomed/Rock.png,Assets/Beta/Other.mat", "Assets/Beta/Mover"), moved);
            Assert.AreEqual(("Assets/Mover/Zoomed", "Assets/Mover/Zoomed/Rock.png,Assets/Other.mat", "Assets/Mover"),
                (tab.ZoomRoot, string.Join(",", tab.Selected), string.Join(",", tab.Expanded)));
        }

        [Test]
        public void StandIn_RemembersTheHiddenSelectionOnce_LeaveSearchBringsItBack_KeepsTheChips_WidensTheZoomRootAsAStep()
        {
            var tab = new MultiBrowserTabState();
            tab.Zoom("Assets/Art");
            tab.Selected = new List<string> { "Assets/Code/X.cs" };
            tab.Query = "rock";
            tab.ActiveChips.Add("Textures");

            tab.StandIn("Assets/Art/Rock.png");
            tab.StandIn("Assets/Art/Rock2.png");
            var stoodIn = (string.Join(",", tab.Selected), tab.Focused, string.Join(",", tab.HiddenSelected));
            tab.LeaveSearch(true);
            var left = (tab.ZoomRoot, string.Join(",", tab.Selected), tab.Focused, tab.HiddenSelected.Count, tab.Query, string.Join(",", tab.ActiveChips));
            tab.Back();
            var back = tab.ZoomRoot;
            tab.StandIn("");
            tab.Zoom("Assets/Art/Sub");
            var afterStep = (tab.Selected.Count, tab.HiddenSelected.Count);

            Assert.AreEqual(("Assets/Art/Rock2.png", "Assets/Art/Rock2.png", "Assets/Code/X.cs"), stoodIn);
            Assert.AreEqual(("Assets", "Assets/Code/X.cs", "Assets/Code/X.cs", 0, "", "Textures"), left);
            Assert.AreEqual("Assets/Art", back);
            Assert.AreEqual((0, 0), afterStep);
        }

        [Test]
        public void LeaveSearch_IntoFolder_ZoomsIntoTheHiddenSelectionsFolderAsAStep_NothingWhenItIsThere()
        {
            var tab = new MultiBrowserTabState();
            tab.Zoom("Assets/Art");
            tab.Selected = new List<string> { "Assets/Code/Sub/X.cs" };
            tab.Query = "x";
            tab.StandIn("Assets/Art/X.png");

            tab.LeaveSearch(false, true);
            var left = (tab.ZoomRoot, string.Join(",", tab.Selected), tab.Focused, tab.HistoryIndex);
            tab.Query = "x";
            tab.LeaveSearch(false, true);
            var again = (tab.ZoomRoot, tab.HistoryIndex);
            tab.Back();

            Assert.AreEqual(("Assets/Code/Sub", "Assets/Code/Sub/X.cs", "Assets/Code/Sub/X.cs", 2), left);
            Assert.AreEqual(("Assets/Code/Sub", 2), again);
            Assert.AreEqual("Assets/Art", tab.ZoomRoot);
        }

        [Test]
        public void ScrollAnchor_EachPlaceKeepsItsOwn_ANewStepStartsWithout_RemapFollowsItAndADeleteDropsIt()
        {
            var tab = new MultiBrowserTabState();
            tab.Scroll = new MultiBrowserScrollAnchor { Section = MultiBrowserSections.ZoomRoot, Path = "Assets/Art/Rock.png", Dy = 44 };
            tab.Zoom("Assets/Art");
            var afterZoom = tab.Scroll.Section;
            tab.Scroll = new MultiBrowserScrollAnchor { Section = MultiBrowserSections.ZoomRoot, Path = "Assets/Art/Sub", Dy = 22 };

            tab.Back();
            var back = (tab.Scroll.Path, tab.Scroll.Dy);
            tab.Remap("Assets/Art", "Assets/Props");
            var moved = tab.Scroll.Path;
            tab.Forward();
            var forward = (tab.Scroll.Path, tab.Scroll.Dy);
            tab.Remap("Assets/Props/Sub", null);
            var deleted = tab.Scroll.Section;

            Assert.AreEqual(MultiBrowserSections.None, afterZoom);
            Assert.AreEqual(("Assets/Art/Rock.png", 44f), back);
            Assert.AreEqual("Assets/Props/Rock.png", moved);
            Assert.AreEqual(("Assets/Props/Sub", 22f), forward);
            Assert.AreEqual(MultiBrowserSections.None, deleted);
        }

        [Test]
        public void DropUnknownChips_StoredChipsTheChipBarDoesNotHaveGo_OnlyThoseMakeNoSearch()
        {
            var chipBar = new List<MultiBrowserChip>(MultiBrowserSearch.BuiltInChips) { MultiBrowserSearch.UnusedChip };
            var stale = new MultiBrowserTabState { View = MultiBrowserView.List };
            stale.ActiveChips.AddRange(new[] { "Gone", "Old prefabs" });
            var mixed = new MultiBrowserTabState();
            mixed.ActiveChips.AddRange(new[] { "Gone", "Textures", "Unused" });

            var staleSearching = (stale.IsSearching(), stale.ShowsResults());
            stale.DropUnknownChips(chipBar);
            mixed.DropUnknownChips(chipBar);

            Assert.AreEqual((true, true), staleSearching);
            CollectionAssert.IsEmpty(stale.ActiveChips);
            Assert.AreEqual((false, false), (stale.IsSearching(), stale.ShowsResults()));
            CollectionAssert.AreEqual(new[] { "Textures", "Unused" }, mixed.ActiveChips);
            Assert.IsTrue(mixed.IsSearching());
        }

        [Test]
        public void View_ListAndGridRankResultsFlatAndShowChipsAsResults_TheTreeFiltersItsRowsWithThem()
        {
            var shows = new List<(bool, bool)>();
            foreach (var view in new[] { MultiBrowserView.Tree, MultiBrowserView.List, MultiBrowserView.Grid })
            {
                var tab = new MultiBrowserTabState { View = view };
                tab.ActiveChips.Add("Textures");
                shows.Add((tab.FlatResults(), tab.ShowsResults()));
            }

            CollectionAssert.AreEqual(new[] { (false, false), (true, true), (true, true) }, shows);
        }
    }
}
