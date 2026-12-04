using System.Collections.Generic;
using NUnit.Framework;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The catalogue's merge of Darkie's data: per entry the loader sub path and the configuration's use, the loader root's always-used
    /// reason, the badges, and Darkie's chips in the chip bar
    /// </summary>
    [TestFixture]
    public class MultiBrowserAssetCatalogueTests
    {
        [Test]
        public void Build_MergesDarkieDataPerEntry_LoaderRootIsAlwaysUsed_DarkieChipAfterItsKind_UnusedLast()
        {
            var items = new List<MultiBrowserAssetCatalogue.Entry>
            {
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets", IsFolder = true, Guid = Guid('0') },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Game", IsFolder = true, Guid = Guid('a') },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Game/Loaded", IsFolder = true, Guid = Guid('b') },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Game/Loaded/Barracks.prefab", Guid = Guid('1') },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Game/Loaded/Icon.png", Guid = Guid('2') },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Game/Loaded/Editor/Tool.cs", Guid = Guid('3') },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Game/LoadedNot.prefab", Guid = Guid('4') }
            };
            var catalogue = new MultiBrowserAssetCatalogue(new MultiBrowserAssetUsagesCache(System.IO.Path.GetTempPath()));

            catalogue.Build(items, MultiBrowserAssetCatalogue.ReadCatalogueInput(new FakeDarkie()));

            var merged = new List<string>();
            var badges = new List<MultiBrowserBadge>();
            for (var i = 0; i < catalogue.Entries.Count; i++)
            {
                var e = catalogue.Entries[i];
                catalogue.AddBadges(i, badges);
                merged.Add($"{e.Path}: {e.LoaderSubPath ?? "-"}, {(e.InConfig ? "config" : "-")}, {e.AlwaysUsedReason ?? "-"}");
            }

            var chips = new List<string>();
            foreach (var chip in catalogue.Chips) chips.Add(chip.Label);
            CollectionAssert.AreEqual(new[]
            {
                "Assets: -, -, -", "Assets/Game: -, -, -", "Assets/Game/Loaded: -, -, -",
                "Assets/Game/Loaded/Editor/Tool.cs: -, -, in a folder named Editor",
                "Assets/Game/Loaded/Barracks.prefab: Barracks, config, loaded by sub path through the asset loader",
                "Assets/Game/Loaded/Icon.png: Icon, -, loaded by sub path through the asset loader", "Assets/Game/LoadedNot.prefab: -, -, -"
            }, merged);
            Assert.AreEqual(1, badges.Count);
            Assert.AreEqual("Asset loader", badges[0].Label);
            Assert.AreEqual("Barracks", badges[0].Detail);
            CollectionAssert.AreEqual(new[] { "Textures", "Materials", "Models", "Prefabs", "Game prefabs", "Scenes", "Configs", "Audio", "Animations", "Unused" }, chips);
        }

        private static string Guid(char digit) => new string(digit, 32);

        /// <summary>
        /// A loader root at Assets/Game/Loaded serving two assets, one used by the configuration, and a chip for the prefabs there
        /// </summary>
        private sealed class FakeDarkie : IDarkieDataProvider
        {
            public void Read(DarkieBrowserData into)
            {
                into.Assets.Add(Guid('1'), new DarkieLoaderAsset { SubPath = "Barracks", InConfig = true });
                into.Assets.Add(Guid('2'), new DarkieLoaderAsset { SubPath = "Icon" });
                into.LoaderRoot = "Assets/Game/Loaded";
                into.Chips.Add(new MultiBrowserChip { Label = "Game prefabs", Kinds = MultiBrowserKindMask.Prefab, PathPrefix = "Assets/Game/Loaded/" });
            }
        }
    }
}
