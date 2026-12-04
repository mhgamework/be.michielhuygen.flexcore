using System.Collections.Generic;
using NUnit.Framework;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The catalogue's in-place Move and Remove give the same entries, in the same order, as a fresh Build of the changed file list
    /// </summary>
    [TestFixture]
    public class MultiBrowserAssetCatalogueInPlaceTests
    {
        /// <summary>
        /// A trailing '/' marks a folder. Editor is a special folder, Game/Loaded the asset loader root, top.png a build-listed guid
        /// </summary>
        private static readonly string[] tree =
        {
            "Assets/", "Assets/Art/", "Assets/Art/Editor/", "Assets/Art/Editor/Tool.cs", "Assets/Art/Icons/", "Assets/Art/Icons/a.png", "Assets/Art/Icons/b.png",
            "Assets/Art/Rock.fbx", "Assets/Art/stone.mat", "Assets/Game/", "Assets/Game/Loaded/", "Assets/Game/Loaded/Barracks.prefab", "Assets/Game/Units/",
            "Assets/Game/Units/Sub/", "Assets/Game/Units/Sub/Deep.asset", "Assets/Game/Units/Marine.prefab", "Assets/Game/Readme.txt", "Assets/Zeta/",
            "Assets/Zeta/z.png", "Assets/top.png"
        };

        [TestCase("Assets/Art/stone.mat > Assets/Art/Alpha.mat")]
        [TestCase("Assets/Art/stone.mat > Assets/Art/Stone.mat")]
        [TestCase("Assets/Game/Units > Assets/Game/AUnits")]
        [TestCase("Assets/Art/Icons > Assets/Art/Zicons")]
        [TestCase("Assets/Zeta/z.png > Assets/Art/z.png")]
        [TestCase("Assets/Art/Icons/a.png > Assets/Zeta/a.png")]
        [TestCase("Assets/Game/Units > Assets/Art/Units")]
        [TestCase("Assets/Art/Icons > Assets/Zeta/Icons")]
        [TestCase("Assets/Game/Units > Assets/Art/Editor/Units")]
        [TestCase("Assets/Art/Rock.fbx > Assets/Game/Loaded/Rock.fbx")]
        [TestCase("Assets/Game/Readme.txt > Assets/Readme.txt")]
        [TestCase("Assets/Art/Rock.fbx > Assets/Zeta/Rock.fbx; Assets/Game/Loaded/Barracks.prefab > Assets/Zeta/Barracks.prefab; Assets/Zeta > Assets/Art/Zeta")]
        public void Move_EqualsAFreshBuildOfTheMovedPaths(string moves)
        {
            var parsed = new List<(string From, string To)>();
            foreach (var move in moves.Split(';'))
            {
                var parts = move.Split('>');
                parsed.Add((parts[0].Trim(), parts[1].Trim()));
            }

            var moved = Items();
            foreach (var (from, to) in parsed)
                for (var i = 0; i < moved.Count; i++)
                {
                    var e = moved[i];
                    if (e.Path != from && !e.Path.StartsWith(from + "/")) continue;
                    e.Path = to + e.Path.Substring(from.Length);
                    moved[i] = e;
                }

            var catalogue = Catalogue(Items());
            var version = catalogue.Version;

            var followed = catalogue.Move(parsed);

            Assert.IsTrue(followed);
            Assert.AreEqual(version + 1, catalogue.Version);
            CollectionAssert.AreEqual(Dump(Catalogue(moved)), Dump(catalogue));
        }

        [TestCase("Assets/Art/Rock.fbx")]
        [TestCase("Assets/Game/Units")]
        [TestCase("Assets/Game; Assets/Game/Readme.txt; Assets/top.png")]
        public void Remove_EqualsAFreshBuildWithoutThePaths_SkipsAPathAlreadyGone(string paths)
        {
            var removed = new List<string>();
            foreach (var path in paths.Split(';')) removed.Add(path.Trim());
            var kept = Items();
            kept.RemoveAll(e => removed.Exists(path => e.Path == path || e.Path.StartsWith(path + "/")));
            var catalogue = Catalogue(Items());
            var version = catalogue.Version;

            catalogue.Remove(removed);

            Assert.AreEqual(version + 1, catalogue.Version);
            CollectionAssert.AreEqual(Dump(Catalogue(kept)), Dump(catalogue));
        }

        [TestCase("Assets/Nope.png > Assets/Art/Nope.png")]
        [TestCase("Assets/top.png > Assets/New/top.png")]
        public void Move_PathNotInTheCatalogue_ReturnsFalse(string move)
        {
            var parts = move.Split('>');
            var catalogue = Catalogue(Items());

            Assert.IsFalse(catalogue.Move(new List<(string From, string To)> { (parts[0].Trim(), parts[1].Trim()) }));
        }

        /// <summary>
        /// The tree's entries with a guid and a size of their own, so the test sees them travel with the entry
        /// </summary>
        private static List<MultiBrowserAssetCatalogue.Entry> Items()
        {
            var items = new List<MultiBrowserAssetCatalogue.Entry>();
            for (var i = 0; i < tree.Length; i++)
                items.Add(new MultiBrowserAssetCatalogue.Entry { Path = tree[i].TrimEnd('/'), IsFolder = tree[i].EndsWith("/"), Guid = Guid(i), Size = 100 + i });
            return items;
        }

        private static MultiBrowserAssetCatalogue Catalogue(List<MultiBrowserAssetCatalogue.Entry> items)
        {
            var darkie = new DarkieBrowserData { LoaderRoot = "Assets/Game/Loaded" };
            darkie.Assets.Add(Guid(11), new DarkieLoaderAsset { SubPath = "Barracks", InConfig = true });
            var input = new MultiBrowserCatalogueInput { ReasonByGuid = new Dictionary<string, string> { { Guid(19), "scene in the build settings" } }, Darkie = darkie };
            var catalogue = new MultiBrowserAssetCatalogue(new MultiBrowserAssetUsagesCache(System.IO.Path.GetTempPath()));
            catalogue.Build(items, input);
            return catalogue;
        }

        /// <summary>
        /// Every entry's fields in order, and the path map's disagreements with the entries
        /// </summary>
        private static List<string> Dump(MultiBrowserAssetCatalogue catalogue)
        {
            var lines = new List<string>();
            for (var i = 0; i < catalogue.Entries.Count; i++)
            {
                var e = catalogue.Entries[i];
                lines.Add($"{i} {e.Path} name {e.Name}, parent {e.Parent}, depth {e.Depth}, end {e.End}, {e.Kind}, {e.AlwaysUsedReason ?? "-"}, {e.Guid}, " +
                          $"{e.Size}, {e.LoaderSubPath ?? "-"}, {e.InConfig}");
                if (!catalogue.IndexOfPath.TryGetValue(e.Path, out var mapped) || mapped != i) lines.Add($"map: {e.Path} at {mapped}");
            }

            if (catalogue.IndexOfPath.Count != catalogue.Entries.Count) lines.Add($"map: {catalogue.IndexOfPath.Count} paths");
            return lines;
        }

        private static string Guid(int index) => index.ToString("x32");
    }
}
