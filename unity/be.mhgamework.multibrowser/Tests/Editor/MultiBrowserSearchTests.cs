using System.Collections.Generic;
using System.Text;
using NUnit.Framework;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The project browser's search on a small catalogue built from paths: the substring match on names and, with '/', on paths, and its
    /// order; with fuzzy on the match tiers and their order, word starts and initials, folder segments and exact quotes, Unity's matcher's
    /// positions; Match case; the filtered tree with its folder chains, the scope root, chips, hiding third-party folders. Rows read "depth label",
    /// the matched characters in [brackets]
    /// </summary>
    [TestFixture]
    public class MultiBrowserSearchTests
    {
        /// <summary>
        /// A trailing '/' marks a folder
        /// </summary>
        private static readonly string[] paths =
        {
            "Assets/",
            "Assets/Source/",
            "Assets/Source/SpearHat/",
            "Assets/Source/SpearHat/Core/",
            "Assets/Source/SpearHat/Core/Buildings/",
            "Assets/Source/SpearHat/Core/Buildings/BarracksSystem.cs",
            "Assets/Source/SpearHat/Core/Buildings/BuildingArmorRegenRate.asset",
            "Assets/Source/SpearHat/Core/Buildings/Sentrytower.asset",
            "Assets/Source/SpearHat/Core/Buildings/ThrowerRange.cs",
            "Assets/Source/SpearHat/Core/Buildings/TowerTargeting.cs",
            "Assets/Source/SpearHat/Core/Buildings/WatchTower.cs",
            "Assets/Source/SpearHat/Core/PBTest.cs",
            "Assets/Source/SpearHat/Core/PrefabBaseTool.cs",
            "Assets/Source/SpearHat/Prefabs/",
            "Assets/Source/SpearHat/Prefabs/Barricades/",
            "Assets/Source/SpearHat/Prefabs/Barricades/Fence.prefab",
            "Assets/Source/SpearHat/Prefabs/Buildings/",
            "Assets/Source/SpearHat/Prefabs/Buildings/Barracks.prefab",
            "Assets/Source/SpearHat/Prefabs/Buildings/Barracks_Albedo.png",
            "Assets/Source/SpearHat/Prefabs/Buildings/Barracks_Mat.mat",
            "Assets/Source/SpearHat/Prefabs/Buildings/Tower.prefab",
            "Assets/Source/SpearHat/Prefabs/Buildings/_Variants/",
            "Assets/Source/SpearHat/Prefabs/Buildings/_Variants/Barracks_Ruined.prefab",
            "Assets/Source/SpearHat/Prefabs/UI/",
            "Assets/Source/SpearHat/Prefabs/UI/Buttons/",
            "Assets/Source/SpearHat/Prefabs/UI/Buttons/BuildBarracks_Button.prefab",
            "Assets/Source/SpearHat/Prefabs/Unbarred.prefab",
            "Assets/ThirdParty_Rocks/",
            "Assets/ThirdParty_Rocks/Barrel.prefab",
        };

        [Test]
        public void Flat_SubstringOfTheNameWithoutExtension_ExactPrefixWordStartThenElsewhere_QuotesDropped()
        {
            var ranked = Flat(new MultiBrowserSearchInput { Text = "tower", ScopeRoot = "Assets", HideThirdParty = true });
            var noExtension = Flat(new MultiBrowserSearchInput { Text = "prefab", ScopeRoot = "Assets", HideThirdParty = true });
            var extensionOnly = Flat(new MultiBrowserSearchInput { Text = ".prefab", ScopeRoot = "Assets", HideThirdParty = true });
            var noInitials = Flat(new MultiBrowserSearchInput { Text = "pbt", ScopeRoot = "Assets", HideThirdParty = true });
            var quoted = Flat(new MultiBrowserSearchInput { Text = "\"acks_\"", ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[] { "0 [Tower].prefab", "0 [Tower]Targeting.cs", "0 Watch[Tower].cs", "0 Sentry[tower].asset" }, ranked);
            CollectionAssert.AreEqual(new[] { "0 [Prefab]s", "0 [Prefab]BaseTool.cs" }, noExtension);
            CollectionAssert.IsEmpty(extensionOnly);
            CollectionAssert.AreEqual(new[] { "0 [PBT]est.cs" }, noInitials);
            CollectionAssert.AreEqual(new[]
            {
                "0 Barr[acks_]Mat.mat", "0 Barr[acks_]Albedo.png", "0 Barr[acks_]Ruined.prefab", "0 BuildBarr[acks_]Button.prefab"
            }, quoted);
        }

        [Test]
        public void Flat_SlashIsASubstringOfThePathBelowAssets_EndingInTheNameBeforeOnlyInFolders()
        {
            var inName = Flat(new MultiBrowserSearchInput { Text = "buildings/barr", ScopeRoot = "Assets", HideThirdParty = true });
            var notContiguous = Flat(new MultiBrowserSearchInput { Text = "pref/barr", ScopeRoot = "Assets", HideThirdParty = true });
            var inFoldersLast = Flat(new MultiBrowserSearchInput { Text = "s/barr", ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[]
            {
                "0 [Barr]acks.prefab", "0 [Barr]acks_Mat.mat", "0 [Barr]acksSystem.cs", "0 [Barr]acks_Albedo.png"
            }, inName);
            CollectionAssert.IsEmpty(notContiguous);
            CollectionAssert.AreEqual(new[]
            {
                "0 [Barr]icades", "0 [Barr]acks.prefab", "0 [Barr]acks_Mat.mat", "0 [Barr]acksSystem.cs", "0 [Barr]acks_Albedo.png",
                "0 [Barr]acks_Ruined.prefab", "0 Fence.prefab"
            }, inFoldersLast);
        }

        [Test]
        public void Flat_Fuzzy_TiersInOrder_ExactPrefixWordStartSubstringThenUnityFuzzy()
        {
            var rows = Flat(new MultiBrowserSearchInput { Text = "tower", Fuzzy = true, ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[]
            {
                "0 [Tower].prefab", "0 [Tower]Targeting.cs", "0 Watch[Tower].cs", "0 Sentry[tower].asset", "0 [T]hr[ower]Range.cs"
            }, rows);
        }

        [Test]
        public void Flat_Fuzzy_WithinATier_ShorterNameFirst_InitialsAfterSubstrings()
        {
            var rows = Flat(new MultiBrowserSearchInput { Text = "barr", Fuzzy = true, ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[]
            {
                "0 [Barr]icades", "0 [Barr]acks.prefab", "0 [Barr]acks_Mat.mat", "0 [Barr]acksSystem.cs", "0 [Barr]acks_Albedo.png",
                "0 [Barr]acks_Ruined.prefab", "0 Build[Barr]acks_Button.prefab", "0 Un[barr]ed.prefab", "0 [B]uilding[A]rmor[R]egen[R]ate.asset"
            }, rows);
        }

        [Test]
        public void Flat_Fuzzy_EveryCapitalOfARunIsAWordStart_InitialsOnlyOnWordStarts()
        {
            var initials = Flat(new MultiBrowserSearchInput { Text = "pbt", Fuzzy = true, ScopeRoot = "Assets", HideThirdParty = true });
            var capitalRun = Flat(new MultiBrowserSearchInput { Text = "bt", Fuzzy = true, ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[] { "0 [PBT]est.cs", "0 [P]refab[B]ase[T]ool.cs" }, initials);
            CollectionAssert.AreEqual(new[]
            {
                "0 P[BT]est.cs", "0 Prefab[B]ase[T]ool.cs", "0 [B]u[t]tons", "0 [B]arracks_Ma[t].mat", "0 [B]arracksSys[t]em.cs",
                "0 [B]uildBarracks_Bu[t]ton.prefab", "0 [B]uildingArmorRegenRa[t]e.asset"
            }, capitalRun);
        }

        [Test]
        public void Flat_Fuzzy_SlashMatchesFolderSegments_PlainQueryOnlyNames_QuotesOnlySubstrings()
        {
            var segments = Flat(new MultiBrowserSearchInput { Text = "pref/barr", Fuzzy = true, ScopeRoot = "Assets", HideThirdParty = true });
            var segmentsInOrder = Flat(new MultiBrowserSearchInput { Text = "barric/pref", Fuzzy = true, ScopeRoot = "Assets", HideThirdParty = true });
            var plain = Flat(new MultiBrowserSearchInput { Text = "spearhat", Fuzzy = true, ScopeRoot = "Assets", HideThirdParty = true });
            var quoted = Flat(new MultiBrowserSearchInput { Text = "\"acks_\"", Fuzzy = true, ScopeRoot = "Assets", HideThirdParty = true });
            var quotedNoInitials = Flat(new MultiBrowserSearchInput { Text = "\"bt\"", Fuzzy = true, ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[]
            {
                "0 [Barr]icades", "0 [Barr]acks.prefab", "0 [Barr]acks_Mat.mat", "0 [Barr]acks_Albedo.png", "0 [Barr]acks_Ruined.prefab",
                "0 Build[Barr]acks_Button.prefab", "0 Un[barr]ed.prefab"
            }, segments);
            CollectionAssert.AreEqual(new[] { "0 Fence.[pref]ab" }, segmentsInOrder);
            CollectionAssert.AreEqual(new[] { "0 [SpearHat]" }, plain);
            CollectionAssert.AreEqual(new[]
            {
                "0 Barr[acks_]Mat.mat", "0 Barr[acks_]Albedo.png", "0 Barr[acks_]Ruined.prefab", "0 BuildBarr[acks_]Button.prefab"
            }, quoted);
            CollectionAssert.AreEqual(new[] { "0 P[BT]est.cs" }, quotedNoInitials);
        }

        [Test]
        public void Tree_HitsWithTheirFolders_FolderChainsCompacted_HitFolderWithoutItsChildren()
        {
            var rows = Tree(new MultiBrowserSearchInput { Text = "barr", ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[]
            {
                "0 Source / SpearHat",
                "1 Core / Buildings",
                "2 [Barr]acksSystem.cs",
                "1 Prefabs",
                "2 [Barr]icades",
                "2 Buildings",
                "3 _Variants",
                "4 [Barr]acks_Ruined.prefab",
                "3 [Barr]acks.prefab",
                "3 [Barr]acks_Albedo.png",
                "3 [Barr]acks_Mat.mat",
                "2 UI / Buttons",
                "3 Build[Barr]acks_Button.prefab",
                "2 Un[barr]ed.prefab"
            }, rows);
        }

        [Test]
        public void Tree_ScopeRoot_OnlyItsSubtree_FoldersFirst()
        {
            var rows = Tree(new MultiBrowserSearchInput { Text = "barr", ScopeRoot = "Assets/Source/SpearHat/Prefabs/Buildings", HideThirdParty = true });

            CollectionAssert.AreEqual(new[]
            {
                "0 _Variants", "1 [Barr]acks_Ruined.prefab", "0 [Barr]acks.prefab", "0 [Barr]acks_Albedo.png", "0 [Barr]acks_Mat.mat"
            }, rows);
        }

        [Test]
        public void Flat_ChipsAreOred_AndedWithTheQuery_EmptyQueryPassesAll()
        {
            var materials = new MultiBrowserChip { Label = "Materials", Kinds = MultiBrowserKindMask.Material };
            var buildingPrefabs = new MultiBrowserChip
                { Label = "Building prefabs", Kinds = MultiBrowserKindMask.Prefab, PathPrefix = "Assets/Source/SpearHat/Prefabs/Buildings/" };
            var prefabs = new MultiBrowserChip { Label = "Prefabs", Kinds = MultiBrowserKindMask.Prefab };

            var withQuery = Flat(new MultiBrowserSearchInput
            {
                Text = "barr", ScopeRoot = "Assets", HideThirdParty = true, Chips = new List<MultiBrowserChip> { materials, buildingPrefabs }
            });
            var noQuery = Flat(new MultiBrowserSearchInput
            {
                Text = "", ScopeRoot = "Assets", HideThirdParty = true, Chips = new List<MultiBrowserChip> { prefabs }
            });

            CollectionAssert.AreEqual(new[] { "0 [Barr]acks.prefab", "0 [Barr]acks_Mat.mat", "0 [Barr]acks_Ruined.prefab" }, withQuery);
            CollectionAssert.AreEqual(new[]
            {
                "0 Tower.prefab", "0 Fence.prefab", "0 Unbarred.prefab", "0 Barracks.prefab", "0 Barracks_Ruined.prefab", "0 BuildBarracks_Button.prefab"
            }, noQuery);
        }

        [Test]
        public void Flat_HideThirdPartyOff_SearchesThirdPartyFolders()
        {
            var rows = Flat(new MultiBrowserSearchInput { Text = "barr", ScopeRoot = "Assets", HideThirdParty = false });

            CollectionAssert.AreEqual(new[]
            {
                "0 [Barr]icades", "0 [Barr]el.prefab", "0 [Barr]acks.prefab", "0 [Barr]acks_Mat.mat", "0 [Barr]acksSystem.cs",
                "0 [Barr]acks_Albedo.png", "0 [Barr]acks_Ruined.prefab", "0 Build[Barr]acks_Button.prefab", "0 Un[barr]ed.prefab"
            }, rows);
        }

        [Test]
        public void Tree_AFolderChainEndingInAHit_TheHitsNameHighlightedAfterTheChain_PlainQueryOnlyNames()
        {
            var folderHit = Tree(new MultiBrowserSearchInput { Text = "spear", ScopeRoot = "Assets", HideThirdParty = true });
            var deepFolderHit = Tree(new MultiBrowserSearchInput { Text = "buttons", ScopeRoot = "Assets", HideThirdParty = true });
            var fileHit = Tree(new MultiBrowserSearchInput { Text = "fence", ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[] { "0 Source / [Spear]Hat" }, folderHit);
            CollectionAssert.AreEqual(new[] { "0 Source / SpearHat / Prefabs / UI / [Buttons]" }, deepFolderHit);
            CollectionAssert.AreEqual(new[] { "0 Source / SpearHat / Prefabs / Barricades", "1 [Fence].prefab" }, fileHit);
        }

        [Test]
        public void Tree_ChipsWithoutAQuery_EveryFileTheyPassWithItsFolders_WithAQueryOnlyItsHits()
        {
            var materials = new MultiBrowserChip { Label = "Materials", Kinds = MultiBrowserKindMask.Material };
            var barricadePrefabs = new MultiBrowserChip
                { Label = "Barricade prefabs", Kinds = MultiBrowserKindMask.Prefab, PathPrefix = "Assets/Source/SpearHat/Prefabs/Barricades/" };
            var chips = new List<MultiBrowserChip> { materials, barricadePrefabs };

            var noQuery = Tree(new MultiBrowserSearchInput { Text = "", ScopeRoot = "Assets", HideThirdParty = true, Chips = chips });
            var withQuery = Tree(new MultiBrowserSearchInput { Text = "barr", ScopeRoot = "Assets", HideThirdParty = true, Chips = chips });

            CollectionAssert.AreEqual(new[]
            {
                "0 Source / SpearHat / Prefabs",
                "1 Barricades",
                "2 Fence.prefab",
                "1 Buildings",
                "2 Barracks_Mat.mat"
            }, noQuery);
            CollectionAssert.AreEqual(new[] { "0 Source / SpearHat / Prefabs / Buildings", "1 [Barr]acks_Mat.mat" }, withQuery);
        }

        [Test]
        public void Tree_HideThirdPartyOff_TheThirdPartyFolderAndItsHits_OnHidesThem()
        {
            var shown = Tree(new MultiBrowserSearchInput { Text = "barrel", ScopeRoot = "Assets", HideThirdParty = false });
            var hidden = Tree(new MultiBrowserSearchInput { Text = "barrel", ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[] { "0 ThirdParty_Rocks", "1 [Barrel].prefab" }, shown);
            CollectionAssert.IsEmpty(hidden);
        }

        [Test]
        public void Flat_ACapitalAfterACapitalIsAWordStart()
        {
            var rows = Flat(new MultiBrowserSearchInput { Text = "test", ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[] { "0 PB[Test].cs" }, rows);
        }

        [Test]
        public void Tree_Quoted_CaseInsensitive_WithFuzzyItSeesTheExtension_WithoutNot()
        {
            var fuzzy = Tree(new MultiBrowserSearchInput { Text = "\"RACKS.\"", Fuzzy = true, ScopeRoot = "Assets", HideThirdParty = true });
            var plain = Tree(new MultiBrowserSearchInput { Text = "\"RACKS.\"", ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[] { "0 Source / SpearHat / Prefabs / Buildings", "1 Bar[racks.]prefab" }, fuzzy);
            CollectionAssert.IsEmpty(plain);
        }

        [Test]
        public void Flat_Fuzzy_UnitysMatcherReportingAPositionTwice_GivesSortedRunsThatDoNotOverlap()
        {
            // Unity's matcher answers 8, 13, 16, 16, 17, 34 here
            var rows = Flat(new MultiBrowserSearchInput { Text = "turret", Fuzzy = true, ScopeRoot = "Assets" },
                new[] { "Assets/", "Assets/ServiceAttributeRegistration_BuildTemplate.cs" });

            CollectionAssert.AreEqual(new[] { "0 ServiceA[t]trib[u]te[Re]gistration_Build[T]emplate.cs" }, rows);
        }

        [Test]
        public void Flat_MatchCase_NameTiersPathAndQuotesCompareWithCase()
        {
            var lower = Flat(new MultiBrowserSearchInput { Text = "tower", MatchCase = true, ScopeRoot = "Assets", HideThirdParty = true });
            var capital = Flat(new MultiBrowserSearchInput { Text = "Tower", MatchCase = true, ScopeRoot = "Assets", HideThirdParty = true });
            var upper = Flat(new MultiBrowserSearchInput { Text = "TOWER", MatchCase = true, ScopeRoot = "Assets", HideThirdParty = true });
            var upperIgnoringCase = Flat(new MultiBrowserSearchInput { Text = "TOWER", ScopeRoot = "Assets", HideThirdParty = true });
            var pathLower = Flat(new MultiBrowserSearchInput { Text = "buildings/barr", MatchCase = true, ScopeRoot = "Assets", HideThirdParty = true });
            var path = Flat(new MultiBrowserSearchInput { Text = "Buildings/Barr", MatchCase = true, ScopeRoot = "Assets", HideThirdParty = true });
            var quoted = Flat(new MultiBrowserSearchInput { Text = "\"Barr\"", MatchCase = true, ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[] { "0 Sentry[tower].asset" }, lower);
            CollectionAssert.AreEqual(new[] { "0 [Tower].prefab", "0 [Tower]Targeting.cs", "0 Watch[Tower].cs" }, capital);
            CollectionAssert.IsEmpty(upper);
            CollectionAssert.AreEqual(new[] { "0 [Tower].prefab", "0 [Tower]Targeting.cs", "0 Watch[Tower].cs", "0 Sentry[tower].asset" }, upperIgnoringCase);
            CollectionAssert.IsEmpty(pathLower);
            CollectionAssert.AreEqual(new[] { "0 [Barr]acks.prefab", "0 [Barr]acks_Mat.mat", "0 [Barr]acksSystem.cs", "0 [Barr]acks_Albedo.png" }, path);
            CollectionAssert.AreEqual(new[]
            {
                "0 [Barr]icades", "0 [Barr]acks.prefab", "0 [Barr]acks_Mat.mat", "0 [Barr]acksSystem.cs", "0 [Barr]acks_Albedo.png",
                "0 [Barr]acks_Ruined.prefab", "0 Build[Barr]acks_Button.prefab"
            }, quoted);
        }

        [Test]
        public void Flat_MatchCaseWithFuzzy_InitialsCompareWithCase_UnitysMatcherDoesNotRun()
        {
            var initials = Flat(new MultiBrowserSearchInput { Text = "PBT", Fuzzy = true, MatchCase = true, ScopeRoot = "Assets", HideThirdParty = true });
            var lowerInitials = Flat(new MultiBrowserSearchInput { Text = "pbt", Fuzzy = true, MatchCase = true, ScopeRoot = "Assets", HideThirdParty = true });
            var noUnityMatcher = Flat(new MultiBrowserSearchInput { Text = "Tower", Fuzzy = true, MatchCase = true, ScopeRoot = "Assets", HideThirdParty = true });

            CollectionAssert.AreEqual(new[] { "0 [PBT]est.cs", "0 [P]refab[B]ase[T]ool.cs" }, initials);
            CollectionAssert.IsEmpty(lowerInitials);
            CollectionAssert.AreEqual(new[] { "0 [Tower].prefab", "0 [Tower]Targeting.cs", "0 Watch[Tower].cs" }, noUnityMatcher);
        }

        [Test]
        public void FilterTree_ChipsWithoutAQuery_CountThePassingFilesBelowEachEntry_HitsBelowTheScopeRoot_HiddenThirdPartyCountsNothing()
        {
            var catalogue = Catalogue(paths);
            var materials = new MultiBrowserChip { Label = "Materials", Kinds = MultiBrowserKindMask.Material };
            var barricadePrefabs = new MultiBrowserChip
                { Label = "Barricade prefabs", Kinds = MultiBrowserKindMask.Prefab, PathPrefix = "Assets/Source/SpearHat/Prefabs/Barricades/" };
            var prefabs = new List<MultiBrowserChip> { new MultiBrowserChip { Label = "Prefabs", Kinds = MultiBrowserKindMask.Prefab } };
            var output = new MultiBrowserSearchOutput();
            const string prefabsFolder = "Assets/Source/SpearHat/Prefabs";

            MultiBrowserSearch.FilterTree(catalogue, new MultiBrowserSearchInput
            {
                Text = "ignored", ScopeRoot = prefabsFolder, HideThirdParty = true, Chips = new List<MultiBrowserChip> { materials, barricadePrefabs }
            }, output);
            var counts = Counts(catalogue, output, "Assets", "Assets/Source/SpearHat/Core", prefabsFolder, prefabsFolder + "/Barricades", prefabsFolder + "/Buildings",
                prefabsFolder + "/Buildings/Barracks.prefab", prefabsFolder + "/Buildings/Barracks_Mat.mat", prefabsFolder + "/UI");
            var hits = (output.Hits, output.HitFolders);
            MultiBrowserSearch.FilterTree(catalogue, new MultiBrowserSearchInput { ScopeRoot = "Assets", HideThirdParty = false, Chips = prefabs }, output);
            var thirdPartyShown = Counts(catalogue, output, "Assets", "Assets/ThirdParty_Rocks", "Assets/ThirdParty_Rocks/Barrel.prefab");
            MultiBrowserSearch.FilterTree(catalogue, new MultiBrowserSearchInput { ScopeRoot = "Assets", HideThirdParty = true, Chips = prefabs }, output);
            var thirdPartyHidden = Counts(catalogue, output, "Assets", "Assets/ThirdParty_Rocks", "Assets/ThirdParty_Rocks/Barrel.prefab");

            CollectionAssert.AreEqual(new[] { 2, 0, 2, 1, 1, 0, 1, 0 }, counts);
            Assert.AreEqual((2, 2), hits);
            CollectionAssert.AreEqual(new[] { 7, 1, 1 }, thirdPartyShown);
            CollectionAssert.AreEqual(new[] { 6, 0, 0 }, thirdPartyHidden);
        }

        [Test]
        public void FilterTree_NoChips_CountsEveryFileAtOrBelowEachEntry_FoldersAddNothing_HiddenThirdPartyCountsNothing()
        {
            var catalogue = Catalogue(paths);
            var output = new MultiBrowserSearchOutput();
            const string prefabs = "Assets/Source/SpearHat/Prefabs";
            var entryPaths = new[] { "Assets", "Assets/Source/SpearHat/Core", prefabs, prefabs + "/Buildings", prefabs + "/Buildings/_Variants", prefabs + "/UI", prefabs + "/Unbarred.prefab", "Assets/ThirdParty_Rocks" };

            MultiBrowserSearch.FilterTree(catalogue, new MultiBrowserSearchInput { ScopeRoot = "Assets", HideThirdParty = true }, output);
            var hidden = Counts(catalogue, output, entryPaths);
            MultiBrowserSearch.FilterTree(catalogue, new MultiBrowserSearchInput { ScopeRoot = "Assets", HideThirdParty = false }, output);
            var shown = Counts(catalogue, output, entryPaths);

            CollectionAssert.AreEqual(new[] { 16, 8, 8, 5, 1, 1, 1, 0 }, hidden);
            CollectionAssert.AreEqual(new[] { 17, 8, 8, 5, 1, 1, 1, 1 }, shown);
        }

        [Test]
        public void HideThirdParty_AScopeRootInsideAThirdPartyFolderShowsItsContents_InTheSearchTheChipFilterAndTheCounts()
        {
            var catalogue = Catalogue(paths);
            const string rocks = "Assets/ThirdParty_Rocks";
            var prefabs = new List<MultiBrowserChip> { catalogue.Chips.Find(c => c.Label == "Prefabs") };
            var filter = new MultiBrowserSearchOutput();
            var chipCounts = new MultiBrowserChipCounts();

            var hits = Flat(new MultiBrowserSearchInput { Text = "barr", ScopeRoot = rocks, HideThirdParty = true });
            MultiBrowserSearch.FilterTree(catalogue, new MultiBrowserSearchInput { ScopeRoot = rocks, HideThirdParty = true, Chips = prefabs }, filter);
            var filtered = Counts(catalogue, filter, rocks, rocks + "/Barrel.prefab");
            var filteredHits = (filter.Hits, filter.HitFolders);
            MultiBrowserSearch.CountChips(catalogue, new MultiBrowserSearchInput { ScopeRoot = rocks, HideThirdParty = true, Chips = prefabs }, chipCounts);
            var shown = catalogue.CountShown(catalogue.IndexOfPath[rocks], true);
            var hides = (MultiBrowserSearch.HidesThirdParty(catalogue, catalogue.IndexOfPath["Assets"], true),
                MultiBrowserSearch.HidesThirdParty(catalogue, catalogue.IndexOfPath[rocks], true),
                MultiBrowserSearch.HidesThirdParty(catalogue, catalogue.IndexOfPath["Assets/Source/SpearHat"], false));

            CollectionAssert.AreEqual(new[] { "0 [Barr]el.prefab" }, hits);
            CollectionAssert.AreEqual(new[] { 1, 1 }, filtered);
            Assert.AreEqual((1, 1), filteredHits);
            Assert.AreEqual((1, 1), (chipCounts.Files, chipCounts.FilesShown));
            Assert.AreEqual(1, shown);
            Assert.AreEqual((true, false, false), hides);
        }

        [Test]
        public void AddRailRows_PinnedThenRecent_FolderFromTheZoomRootsNameOn_UnknownPathsLeftOut_TheChipFilterKeepsFoldersAndPassingFiles()
        {
            var catalogue = Catalogue(paths);
            const string prefabs = "Assets/Source/SpearHat/Prefabs";
            var pinned = new List<string> { prefabs + "/Buildings", prefabs + "/Buildings/Barracks.prefab", "Assets/Gone.prefab", "Assets/Source/SpearHat/Core/PBTest.cs" };
            var recent = new List<string> { prefabs + "/Buildings/Barracks_Mat.mat", prefabs + "/Unbarred.prefab" };
            var materials = new List<MultiBrowserChip> { new MultiBrowserChip { Label = "Materials", Kinds = MultiBrowserKindMask.Material } };
            var filter = new MultiBrowserSearchOutput();
            MultiBrowserSearch.FilterTree(catalogue, new MultiBrowserSearchInput { ScopeRoot = prefabs, HideThirdParty = true, Chips = materials }, filter);
            List<string> Rail(MultiBrowserSearchOutput chipFilter)
            {
                var rows = new List<MultiBrowserRailRow>();
                MultiBrowserSearch.AddRailRows(catalogue, pinned, recent, prefabs, chipFilter, rows);
                return rows.ConvertAll(r => $"{r.Section} {catalogue.Entries[r.Entry].Name} {r.Folder}");
            }

            var unfiltered = Rail(null);
            var filtered = Rail(filter);

            CollectionAssert.AreEqual(new[]
            {
                "Pinned Buildings Prefabs", "Pinned Barracks.prefab Prefabs/Buildings", "Pinned PBTest.cs Assets/Source/SpearHat/Core",
                "Recent Barracks_Mat.mat Prefabs/Buildings", "Recent Unbarred.prefab Prefabs"
            }, unfiltered);
            CollectionAssert.AreEqual(new[] { "Pinned Buildings Prefabs", "Recent Barracks_Mat.mat Prefabs/Buildings" }, filtered);
        }

        [Test]
        public void CountChips_FilesTheTextMatchesBelowTheScopeRoot_PerChipAlone_AndWhatTheChipsThatAreOnShow()
        {
            var catalogue = Catalogue(paths);
            var counts = new MultiBrowserChipCounts();
            var materials = new List<MultiBrowserChip> { catalogue.Chips.Find(c => c.Label == "Materials") };
            var prefabs = new List<MultiBrowserChip> { catalogue.Chips.Find(c => c.Label == "Prefabs") };

            MultiBrowserSearch.CountChips(catalogue, new MultiBrowserSearchInput
                { Text = "barr", ScopeRoot = "Assets/Source/SpearHat/Prefabs", HideThirdParty = true, Chips = materials }, counts);
            var withText = (new List<int>(counts.PerChip), counts.Files, counts.FilesShown);
            MultiBrowserSearch.CountChips(catalogue, new MultiBrowserSearchInput { ScopeRoot = "Assets", HideThirdParty = false, Chips = prefabs }, counts);
            var wholeProject = (new List<int>(counts.PerChip), counts.Files, counts.FilesShown);

            CollectionAssert.AreEqual(new[] { "Textures", "Materials", "Models", "Prefabs", "Scenes", "Configs", "Audio", "Animations", "Unused" },
                catalogue.Chips.ConvertAll(c => c.Label));
            CollectionAssert.AreEqual(new[] { 1, 1, 0, 4, 0, 0, 0, 0, 0 }, withText.Item1);
            Assert.AreEqual((6, 1), (withText.Files, withText.FilesShown));
            CollectionAssert.AreEqual(new[] { 1, 1, 0, 7, 0, 2, 0, 0, 0 }, wholeProject.Item1);
            Assert.AreEqual((17, 7), (wholeProject.Files, wholeProject.FilesShown));
        }

        [Test]
        public void Run_CountsTheHitsAtOrBelowEachEntryUpToTheScopeRoot_TreeAndFlatAlike()
        {
            var catalogue = Catalogue(paths);
            var tree = new MultiBrowserSearchOutput();
            var flat = new MultiBrowserSearchOutput();
            var input = new MultiBrowserSearchInput { Text = "barr", ScopeRoot = "Assets/Source/SpearHat/Prefabs", HideThirdParty = true };
            MultiBrowserSearch.Run(catalogue, input, tree);
            input.Flat = true;
            MultiBrowserSearch.Run(catalogue, input, flat);
            var entryPaths = new[]
            {
                "Assets/Source", "Assets/Source/SpearHat/Prefabs", "Assets/Source/SpearHat/Prefabs/Barricades", "Assets/Source/SpearHat/Prefabs/Barricades/Fence.prefab",
                "Assets/Source/SpearHat/Prefabs/Buildings", "Assets/Source/SpearHat/Prefabs/Buildings/_Variants", "Assets/Source/SpearHat/Prefabs/Buildings/Tower.prefab",
                "Assets/Source/SpearHat/Prefabs/UI", "Assets/Source/SpearHat/Prefabs/UI/Buttons"
            };

            CollectionAssert.AreEqual(new[] { 0, 7, 1, 0, 4, 1, 0, 1, 1 }, Counts(catalogue, tree, entryPaths));
            CollectionAssert.AreEqual(new[] { 0, 7, 1, 0, 4, 1, 0, 1, 1 }, Counts(catalogue, flat, entryPaths));
        }

        [Test]
        public void AddFolders_FoldersBelowTheRootInTreeOrder_AddChildren_DirectChildrenFoldersFirst_BothWithoutHiddenThirdParty()
        {
            var catalogue = Catalogue(paths);
            var assets = catalogue.IndexOfPath["Assets"];
            var prefabs = catalogue.IndexOfPath["Assets/Source/SpearHat/Prefabs"];
            var filter = new MultiBrowserSearchOutput();
            MultiBrowserSearch.FilterTree(catalogue, new MultiBrowserSearchInput
                { ScopeRoot = "Assets", HideThirdParty = true, Chips = new List<MultiBrowserChip> { catalogue.Chips.Find(c => c.Label == "Materials") } }, filter);
            List<string> Folders(int root, bool hideThirdParty)
            {
                var into = new List<int>();
                MultiBrowserSearch.AddFolders(catalogue, root, hideThirdParty, into);
                return into.ConvertAll(i => catalogue.Entries[i].Path.Substring("Assets/".Length));
            }

            List<string> Children(int folder, bool hideThirdParty, MultiBrowserSearchOutput chipFilter)
            {
                var into = new List<int>();
                MultiBrowserSearch.AddChildren(catalogue, folder, hideThirdParty, chipFilter, into);
                return into.ConvertAll(i => catalogue.Entries[i].Name);
            }

            CollectionAssert.AreEqual(new[]
            {
                "Source/SpearHat/Prefabs/Barricades", "Source/SpearHat/Prefabs/Buildings", "Source/SpearHat/Prefabs/Buildings/_Variants",
                "Source/SpearHat/Prefabs/UI", "Source/SpearHat/Prefabs/UI/Buttons"
            }, Folders(prefabs, true));
            CollectionAssert.AreEqual(new[]
            {
                "Source", "Source/SpearHat", "Source/SpearHat/Core", "Source/SpearHat/Core/Buildings", "Source/SpearHat/Prefabs",
                "Source/SpearHat/Prefabs/Barricades", "Source/SpearHat/Prefabs/Buildings", "Source/SpearHat/Prefabs/Buildings/_Variants",
                "Source/SpearHat/Prefabs/UI", "Source/SpearHat/Prefabs/UI/Buttons", "ThirdParty_Rocks"
            }, Folders(assets, false));
            CollectionAssert.AreEqual(new[] { "Barricades", "Buildings", "UI", "Unbarred.prefab" }, Children(prefabs, true, null));
            CollectionAssert.AreEqual(new[] { "Buildings" }, Children(prefabs, true, filter));
            CollectionAssert.AreEqual(new[] { "Source" }, Children(assets, true, null));
            CollectionAssert.AreEqual(new[] { "Source", "ThirdParty_Rocks" }, Children(assets, false, null));
        }

        private static List<int> Counts(MultiBrowserAssetCatalogue catalogue, MultiBrowserSearchOutput output, params string[] entryPaths)
        {
            var counts = new List<int>();
            foreach (var path in entryPaths) counts.Add(output.Matches[catalogue.IndexOfPath[path]]);
            return counts;
        }

        private static List<string> Flat(MultiBrowserSearchInput input, string[] catalogue = null)
        {
            input.Flat = true;
            var output = new MultiBrowserSearchOutput();
            MultiBrowserSearch.Run(Catalogue(catalogue ?? paths), input, output);
            return Lines(output);
        }

        private static List<string> Tree(MultiBrowserSearchInput input)
        {
            var output = new MultiBrowserSearchOutput();
            MultiBrowserSearch.Run(Catalogue(paths), input, output);
            return Lines(output);
        }

        /// <summary>
        /// The catalogue of <paramref name="list"/>, in pre-order; a trailing '/' marks a folder
        /// </summary>
        private static MultiBrowserAssetCatalogue Catalogue(string[] list)
        {
            var items = new List<MultiBrowserAssetCatalogue.Entry>();
            foreach (var path in list) items.Add(new MultiBrowserAssetCatalogue.Entry { Path = path.TrimEnd('/'), IsFolder = path.EndsWith("/") });
            var catalogue = new MultiBrowserAssetCatalogue(new MultiBrowserAssetUsagesCache(System.IO.Path.GetTempPath()));
            catalogue.Build(items, new MultiBrowserCatalogueInput { ReasonByGuid = new Dictionary<string, string>(), Darkie = new DarkieBrowserData() });
            return catalogue;
        }

        /// <summary>
        /// "depth label" per row, the matched characters of the name in [brackets]
        /// </summary>
        private static List<string> Lines(MultiBrowserSearchOutput output)
        {
            var lines = new List<string>();
            var line = new StringBuilder();
            foreach (var row in output.Rows)
            {
                line.Clear().Append(row.Depth).Append(' ');
                var at = 0;
                for (var h = row.HighlightStart; h < row.HighlightStart + row.HighlightCount; h++)
                {
                    var run = output.Highlights[h];
                    var start = row.NameStart + run.Start;
                    line.Append(row.Label, at, start - at).Append('[').Append(row.Label, start, run.Length).Append(']');
                    at = start + run.Length;
                }

                line.Append(row.Label, at, row.Label.Length - at);
                lines.Add(line.ToString());
            }

            return lines;
        }
    }
}
