using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The LFS lookup's pure parts: reading git's <c>check-attr -z</c> answer, and the .gitattributes rule named on the chip, on
    /// lines from the repository's own .gitattributes
    /// </summary>
    [TestFixture]
    public class MultiBrowserLfsLookupTests
    {
        [Test]
        public void ParseCheckAttr_LfsIsYes_UnspecifiedUnsetAndOtherFiltersAreNo_PathsWithSpacesKept()
        {
            var output = "Assets/Art/Icon.png\0filter\0lfs\0"
                + "Assets/My Folder/Some Script.cs\0filter\0unspecified\0"
                + "Assets/Data/Table.bin\0filter\0crypt\0"
                + "Assets/Docs/Read me.txt\0filter\0unset\0"
                + "Assets/Terrains/New Terrain 2.asset\0filter\0lfs\0";
            var answers = new Dictionary<string, MultiBrowserLfsState>();

            MultiBrowserLfsLookup.ParseCheckAttr(output, answers);

            var expected = new[]
            {
                "Assets/Art/Icon.png: Yes",
                "Assets/Data/Table.bin: No",
                "Assets/Docs/Read me.txt: No",
                "Assets/My Folder/Some Script.cs: No",
                "Assets/Terrains/New Terrain 2.asset: Yes",
            };
            CollectionAssert.AreEqual(expected, answers.Select(a => $"{a.Key}: {a.Value}").OrderBy(s => s, StringComparer.Ordinal).ToArray());
        }

        [Test]
        public void FindRule_LastMatchingFilterLineWins_NamesTheLfsPattern()
        {
            var text = string.Join("\r\n",
                "* text=auto",
                "*.cs text diff=csharp",
                "*.asset -text",
                "\"New Terrain [0-9]*.asset\" filter=lfs diff=lfs merge=lfs -text",
                "*.terrain.asset filter=lfs diff=lfs merge=lfs -text",
                "elemental.bytes filter=lfs diff=lfs merge=lfs -text",
                "Assets/StreamingAssets/Scenarios/**/*.txt text eol=lf",
                "**/ThirdParty*/**/*.unity filter=lfs diff=lfs merge=lfs -text",
                "*.[Pp][Nn][Gg] filter=lfs diff=lfs merge=lfs -text",
                "Assets/Generated/*.png -filter");
            var rules = new List<MultiBrowserLfsRule>();
            MultiBrowserLfsLookup.ParseGitAttributes(text, rules);

            var expected = new (string Path, string Rule)[]
            {
                ("Assets/Art/Icon.PNG", "*.[Pp][Nn][Gg]"),
                ("Assets/Generated/Shot.png", null),
                ("Assets/Generated/Sub/Shot.png", "*.[Pp][Nn][Gg]"),
                ("Assets/Terrains/New Terrain 2.asset", "New Terrain [0-9]*.asset"),
                ("Assets/Maps/Big.terrain.asset", "*.terrain.asset"),
                ("Assets/StreamingAssets/Scenarios/Desert/elemental.bytes", "elemental.bytes"),
                ("Assets/ThirdParty_Rocks/Scenes/Demo.unity", "**/ThirdParty*/**/*.unity"),
                ("Assets/Scenarios/Desert.unity", null),
                ("Assets/Source/Thing.cs", null),
            };
            foreach (var (path, rule) in expected) Assert.AreEqual(rule, MultiBrowserLfsLookup.FindRule(rules, path), path);
        }
    }
}
