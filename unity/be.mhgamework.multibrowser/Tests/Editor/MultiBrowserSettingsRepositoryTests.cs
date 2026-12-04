using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// Pins and recents under a test key of EditorUserSettings: a stored value that is no JSON, pins and recents following a move, and
    /// pinning several paths at once
    /// </summary>
    [TestFixture]
    public class MultiBrowserSettingsRepositoryTests
    {
        private const string Key = "MultiBrowserSettingsRepositoryTests";

        [TearDown]
        public void TearDown() => EditorUserSettings.SetConfigValue(Key, null);

        [Test]
        public void BadJson_StartsEmptyWithOneError_TheNextChangeStoresValidJson()
        {
            EditorUserSettings.SetConfigValue(Key, "{\"Pinned\": [\"Assets/A.prefab\"");
            LogAssert.Expect(LogType.Error, new Regex("no valid JSON"));

            var settings = new MultiBrowserSettingsRepository(Key);
            var pinnedAtStart = settings.Pinned.Count + settings.Recent.Count;
            settings.TogglePins(new List<string> { "Assets/B.prefab" });
            settings.MarkRecent("Assets/C.mat");
            var reread = new MultiBrowserSettingsRepository(Key);

            Assert.AreEqual(0, pinnedAtStart);
            CollectionAssert.AreEqual(new[] { "Assets/B.prefab" }, reread.Pinned);
            CollectionAssert.AreEqual(new[] { "Assets/C.mat" }, reread.Recent);
        }

        [Test]
        public void Remap_MovesThePathAndEverythingInsideIt_NullDropsThem()
        {
            var settings = new MultiBrowserSettingsRepository(Key);
            settings.TogglePins(new List<string> { "Assets/Art" });
            settings.TogglePins(new List<string> { "Assets/Art/Rock.prefab" });
            settings.TogglePins(new List<string> { "Assets/Artwork.png" });
            settings.MarkRecent("Assets/Art/Sub/Tex.png");
            settings.MarkRecent("Assets/Old.mat");

            settings.Remap("Assets/Art", "Assets/Props");
            settings.Remap("Assets/Old.mat", null);
            var reread = new MultiBrowserSettingsRepository(Key);

            CollectionAssert.AreEqual(new[] { "Assets/Props", "Assets/Props/Rock.prefab", "Assets/Artwork.png" }, reread.Pinned);
            CollectionAssert.AreEqual(new[] { "Assets/Props/Sub/Tex.png" }, reread.Recent);
        }

        [Test]
        public void TogglePins_PinsTheUnpinnedOnesUnlessAllArePinned_ThenUnpinsAll()
        {
            var settings = new MultiBrowserSettingsRepository(Key);
            settings.TogglePins(new List<string> { "Assets/B.prefab" });

            settings.TogglePins(new List<string> { "Assets/A.mat", "Assets/B.prefab", "Assets/C.png" });
            var mixed = new List<string>(settings.Pinned);
            settings.TogglePins(new List<string> { "Assets/C.png", "Assets/A.mat" });
            var allPinned = new List<string>(settings.Pinned);
            var reread = new MultiBrowserSettingsRepository(Key);

            CollectionAssert.AreEqual(new[] { "Assets/B.prefab", "Assets/A.mat", "Assets/C.png" }, mixed);
            CollectionAssert.AreEqual(new[] { "Assets/B.prefab" }, allPinned);
            CollectionAssert.AreEqual(new[] { "Assets/B.prefab" }, reread.Pinned);
        }
    }
}
