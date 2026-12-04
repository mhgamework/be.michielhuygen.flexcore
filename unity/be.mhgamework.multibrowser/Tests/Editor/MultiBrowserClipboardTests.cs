using System.Collections.Generic;
using NUnit.Framework;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// Where a drop or a paste puts assets (the catalogue's drop rule) and the shared clipboard following cuts, copies, renames, moves
    /// and deletes
    /// </summary>
    [TestFixture]
    public class MultiBrowserClipboardTests
    {
        /// <summary>
        /// A trailing '/' marks a folder
        /// </summary>
        private static readonly string[] tree =
        {
            "Assets/", "Assets/Art/", "Assets/Art/Icons/", "Assets/Art/Icons/a.png", "Assets/Art/Rock.fbx", "Assets/Game/", "Assets/Game/Units/",
            "Assets/Game/Units/Marine.prefab", "Assets/top.png"
        };

        [TestCase("Assets/Art/Rock.fbx", "Assets/Game", false, "Assets/Game")]
        [TestCase("Assets/Art/Rock.fbx", "Assets/Game/Units/Marine.prefab", false, "Assets/Game/Units")]
        [TestCase("Assets/Art/Rock.fbx; Assets/top.png", "Assets/Game/Units", false, "Assets/Game/Units")]
        [TestCase("Assets/Art", "Assets/Game/Units", false, "Assets/Game/Units")]
        [TestCase("Assets/Art", "Assets/Art", false, "-")]
        [TestCase("Assets/Art", "Assets/Art/Icons", false, "-")]
        [TestCase("Assets/Art", "Assets/Art/Icons/a.png", true, "-")]
        [TestCase("Assets/Art/Rock.fbx", "Assets/Art", false, "-")]
        [TestCase("Assets/Art/Rock.fbx", "Assets/Art/Icons/a.png", false, "Assets/Art/Icons")]
        [TestCase("Assets/Art/Rock.fbx", "Assets/Art", true, "Assets/Art")]
        [TestCase("Assets/Art/Rock.fbx; Assets/Game/Units/Marine.prefab", "Assets/Game/Units", false, "-")]
        [TestCase("Assets/Art/Rock.fbx; C:/Users/me/Desktop/photo.png", "Assets/Game", false, "-")]
        [TestCase("Packages/com.unity.ugui/Runtime/Text.cs", "Assets/Game", false, "-")]
        [TestCase("Assets", "Assets/Game", true, "-")]
        public void DropFolder_AFolderOrAFilesFolder_NothingIntoItselfItsSubtreeItsOwnFolderOrFromOutside(string paths, string onto, bool copy, string expected)
        {
            var catalogue = Catalogue();
            var dropped = new List<string>();
            foreach (var path in paths.Split(';')) dropped.Add(path.Trim());

            var folder = catalogue.DropFolder(dropped, catalogue.IndexOfPath[onto], copy);

            Assert.AreEqual(expected, folder < 0 ? "-" : catalogue.Entries[folder].Path);
        }

        [TestCase("Assets/Art/Rock.fbx", false, "Assets/Game", false, "Move Assets/Game")]
        [TestCase("Assets/Art/Rock.fbx", false, "Assets/Art", true, "Copy Assets/Art")]
        [TestCase("Assets/Art/Rock.fbx; Assets/top.png", false, "Assets/Game/Units/Marine.prefab", true, "Copy Assets/Game/Units")]
        [TestCase("Assets/Art/Rock.fbx", false, "Assets/Art", false, "Refuse -")]
        [TestCase("Assets/Art", false, "Assets/Art/Icons", true, "Refuse -")]
        [TestCase("Packages/com.unity.ugui/Runtime/Text.cs", false, "Assets/Game", false, "Refuse -")]
        [TestCase("Assets/Art/Rock.fbx; C:/Users/me/Desktop/photo.png", false, "Assets/Game", false, "Refuse -")]
        [TestCase("Packages/com.unity.ugui/Runtime/Text.cs; C:/Users/me/Desktop/photo.png", false, "Assets/Game", false, "Refuse -")]
        [TestCase("Assets/Art/Rock.fbx", true, "Assets/Game", false, "Refuse -")]
        [TestCase("", false, "Assets/Game", false, "Refuse -")]
        [TestCase("C:/Users/me/Desktop/photo.png; C:/Users/me/Desktop/Textures", false, "Assets/Game/Units/Marine.prefab", false, "UnityDrop Assets/Game/Units")]
        [TestCase("C:/Users/me/Desktop/photo.png", true, "Assets/Art", true, "UnityDrop Assets/Art")]
        [TestCase("", true, "Assets/top.png", false, "UnityDrop Assets")]
        public void Drop_MoveCopyWithCtrlUnityDropForOutsideOnly_RefusedWhenMixedOrFromAPackage(string paths, bool sceneObjects, string onto, bool ctrl, string expected)
        {
            var catalogue = Catalogue();
            var dropped = new List<string>();
            foreach (var path in paths.Split(';'))
                if (path.Trim().Length > 0)
                    dropped.Add(path.Trim());

            var action = catalogue.Drop(dropped, sceneObjects, catalogue.IndexOfPath[onto], ctrl, out var folder);

            Assert.AreEqual(expected, action + " " + (folder < 0 ? "-" : catalogue.Entries[folder].Path));
        }

        [Test]
        public void Drop_OntoNoEntry_Refused()
        {
            var catalogue = Catalogue();

            var action = catalogue.Drop(new[] { "C:/Users/me/Desktop/photo.png" }, false, -1, false, out var folder);

            Assert.AreEqual((MultiBrowserDropAction.Refuse, -1), (action, folder));
        }

        [Test]
        public void DropFolder_NoPathsOrNoEntry_Nothing()
        {
            var catalogue = Catalogue();

            Assert.AreEqual(-1, catalogue.DropFolder(new List<string>(), catalogue.IndexOfPath["Assets/Game"], false));
            Assert.AreEqual(-1, catalogue.DropFolder(new[] { "Assets/top.png" }, -1, false));
        }

        [Test]
        public void Clipboard_TakeReplaces_RemapFollowsRenamesAndMoves_DeletesLeave_EmptyIsNoCut()
        {
            var clipboard = new MultiBrowserClipboard();
            clipboard.Take(new List<string> { "Assets/Art/Rock.fbx" }, false);
            var copied = (string.Join(",", clipboard.Paths), clipboard.Cut);
            clipboard.Take(new List<string> { "Assets/Art/Icons/a.png", "Assets/Art/Rock.fbx", "Assets/top.png" }, true);
            var version = clipboard.Version;

            clipboard.Remap("Assets/Game", "Assets/Gameplay");
            var unrelated = clipboard.Version;
            clipboard.Remap("Assets/Art", "Assets/Game/Art");
            clipboard.Remap("Assets/Game/Art/Rock.fbx", null);
            var afterRemaps = (string.Join(",", clipboard.Paths), clipboard.Cut);
            var remapped = clipboard.Version;
            clipboard.Remap("Assets/Game", null);
            clipboard.Remap("Assets/top.png", null);
            var allDeleted = (clipboard.Paths.Count, clipboard.Cut);
            var emptied = clipboard.Version;
            clipboard.Clear();

            Assert.AreEqual(("Assets/Art/Rock.fbx", false), copied);
            Assert.AreEqual(version, unrelated);
            Assert.AreEqual(("Assets/Game/Art/Icons/a.png,Assets/top.png", true), afterRemaps);
            Assert.AreNotEqual(version, remapped);
            Assert.AreEqual((0, false), allDeleted);
            Assert.AreEqual(emptied, clipboard.Version);
        }

        [Test]
        public void Clipboard_Clear_EmptiesAndCancelsTheCut()
        {
            var clipboard = new MultiBrowserClipboard();
            clipboard.Take(new List<string> { "Assets/top.png" }, true);
            var version = clipboard.Version;

            clipboard.Clear();

            Assert.AreEqual(0, clipboard.Paths.Count);
            Assert.IsFalse(clipboard.Cut);
            Assert.AreNotEqual(version, clipboard.Version);
        }

        private static MultiBrowserAssetCatalogue Catalogue()
        {
            var items = new List<MultiBrowserAssetCatalogue.Entry>();
            for (var i = 0; i < tree.Length; i++)
                items.Add(new MultiBrowserAssetCatalogue.Entry { Path = tree[i].TrimEnd('/'), IsFolder = tree[i].EndsWith("/"), Guid = i.ToString("x32") });
            var catalogue = new MultiBrowserAssetCatalogue(new MultiBrowserAssetUsagesCache(System.IO.Path.GetTempPath()));
            catalogue.Build(items, new MultiBrowserCatalogueInput { ReasonByGuid = new Dictionary<string, string>(), Darkie = new DarkieBrowserData() });
            return catalogue;
        }
    }
}
