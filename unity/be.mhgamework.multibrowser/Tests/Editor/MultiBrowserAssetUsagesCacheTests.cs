using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The usages cache over a small project written to a temp folder (which files mention which guid), kept current through imports,
    /// deletes and moves, and saved to Library for the next build; a failed build's back-off; the catalogue's always-used reasons and the Unused chip on its answers
    /// </summary>
    [TestFixture]
    public class MultiBrowserAssetUsagesCacheTests
    {
        private static readonly string own = Guid('a');
        private static readonly string material = Guid('1');
        private static readonly string texture = Guid('2');
        private static readonly string farTexture = Guid('3');
        private static readonly string remapped = Guid('4');
        private static readonly string graphTexture = Guid('5');
        private static readonly string binaryOnly = Guid('6');
        private static readonly string added = Guid('7');
        private static readonly string newFile = Guid('8');
        private static readonly string withoutMeta = Guid('9');

        /// <summary>
        /// Lava.terrainlayer's guid: a real .terrain.asset stores it as the bytes cc 23 e6 75 f4 c4 f9 45 af ae 49 4d 9a e9 ca 4f
        /// </summary>
        private const string terrainLayer = "cc326e574f4c9f54faea94d4a99eacf4";

        private string projectDir;
        private readonly List<MultiBrowserAssetUsagesCache> caches = new List<MultiBrowserAssetUsagesCache>();

        [SetUp]
        public void SetUp()
        {
            projectDir = Path.Combine(Path.GetTempPath(), "MultiBrowserAssetUsagesCacheTests-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(projectDir, "Assets"));

            // A prefab mentions a material, a texture and itself
            Write("Assets/A.prefab", "%YAML 1.1\n--- !u!1 &1\nGameObject:\n" +
                                     $"  m_Material: {{fileID: 2100000, guid: {material}, type: 2}}\n" +
                                     $"  m_Texture: {{fileID: 2800000, guid: {texture}, type: 3}}\n" +
                                     $"  m_Self: {{fileID: 100100000, guid: {own}, type: 3}}\n");
            Write("Assets/A.prefab.meta", $"fileFormatVersion: 2\nguid: {own}\n");

            // A material mentions the material too, not-guids (33 digits, upper case) and a texture whose guid starts 14 bytes before the
            // end of the reader's second read (it reads 64 bytes, then 1 MB blocks that start with the last 43 bytes of the one before)
            Write("Assets/B.mat", "%YAML 1.1\n" +
                                  $"  m_Parent: {{fileID: 2100000, guid: {material}, type: 2}}\n" +
                                  $"  m_Long: {{fileID: 0, guid: {new string('c', 33)}, type: 2}}\n" +
                                  $"  m_Upper: {{fileID: 0, guid: {new string('D', 32)}, type: 2}}\n" +
                                  "  m_Padding: " + new string('x', (1 << 20) - 273) + "\n" +
                                  $"  m_Far: {{fileID: 2800000, guid: {farTexture}, type: 3}}\n");
            Write("Assets/B.mat.meta", $"fileFormatVersion: 2\nguid: {Guid('b')}\n");

            // A model is binary, not read; its .meta remaps a material
            Write("Assets/Model.fbx", $"\0\0Kaydara FBX Binary guid: {binaryOnly}\n");
            Write("Assets/Model.fbx.meta", $"fileFormatVersion: 2\nguid: {Guid('c')}\nModelImporter:\n  externalObjects:\n" +
                                           $"  - first:\n      type: UnityEngine:Material\n    second: {{fileID: 2100000, guid: {remapped}, type: 2}}\n");

            // A shader graph is JSON, its texture reference escaped inside a string
            Write("Assets/Graph.shadergraph", "{\n    \"m_SerializedTexture\": \"{\\\"texture\\\":{\\\"fileID\\\":2800000,\\\"guid\\\":\\\"" + graphTexture +
                                              "\\\",\\\"type\\\":3}}\"\n}\n");
            Write("Assets/Graph.shadergraph.meta", $"fileFormatVersion: 2\nguid: {Guid('d')}\n");

            // Without a .meta Unity ignores a file
            Write("Assets/Notes.asset", $"%YAML 1.1\n  m_Ref: {{fileID: 0, guid: {withoutMeta}, type: 2}}\n");

            // Terrain data in Unity's binary serialization references its terrain layer
            WriteBinarySerialized("Assets/Terrain.asset", new byte[] { 0xcc, 0x23, 0xe6, 0x75, 0xf4, 0xc4, 0xf9, 0x45, 0xaf, 0xae, 0x49, 0x4d, 0x9a, 0xe9, 0xca, 0x4f });
            Write("Assets/Terrain.asset.meta", $"fileFormatVersion: 2\nguid: {Guid('e')}\n");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var cache in caches) cache.Dispose();
            caches.Clear();
            Directory.Delete(projectDir, true);
        }

        [Test]
        public void Build_ListsTheFilesMentioningEachGuid_BinarySerializedToo_NotOwnGuidsOtherBinariesOrFilesWithoutMeta()
        {
            var cache = Built();

            Assert.AreEqual(MultiBrowserAssetUsagesCache.State.Ready, cache.CacheState);
            Assert.AreEqual(1f, cache.Progress);
            CollectionAssert.AreEqual(new[] { "Assets/A.prefab", "Assets/B.mat" }, Users(cache, material));
            CollectionAssert.AreEqual(new[] { "Assets/A.prefab" }, Users(cache, texture));
            CollectionAssert.AreEqual(new[] { "Assets/B.mat" }, Users(cache, farTexture));
            CollectionAssert.AreEqual(new[] { "Assets/Model.fbx" }, Users(cache, remapped));
            CollectionAssert.AreEqual(new[] { "Assets/Graph.shadergraph" }, Users(cache, graphTexture));
            CollectionAssert.AreEqual(new[] { "Assets/Terrain.asset" }, Users(cache, terrainLayer));
            CollectionAssert.IsEmpty(Users(cache, own));
            CollectionAssert.IsEmpty(Users(cache, binaryOnly));
            CollectionAssert.IsEmpty(Users(cache, withoutMeta));
        }

        [Test]
        public void Imported_ReReadsTheFiles_TheirNewMentionsReplaceTheOld()
        {
            var cache = Built();
            Write("Assets/A.prefab", $"%YAML 1.1\n  m_Material: {{fileID: 2100000, guid: {added}, type: 2}}\n");
            Write("Assets/C.asset", $"%YAML 1.1\n  m_Script: {{fileID: 11500000, guid: {newFile}, type: 3}}\n");
            Write("Assets/C.asset.meta", $"fileFormatVersion: 2\nguid: {Guid('f')}\n");
            var before = cache.Version;

            cache.FilesChanged(new[] { "Assets/A.prefab", "Assets/C.asset", "Packages/com.unity.x/Y.asset" }, new string[0], new (string, string)[0]);
            WaitFor(cache, () => cache.Version != before, "the re-read did not land");

            CollectionAssert.AreEqual(new[] { "Assets/B.mat" }, Users(cache, material));
            CollectionAssert.IsEmpty(Users(cache, texture));
            CollectionAssert.AreEqual(new[] { "Assets/A.prefab" }, Users(cache, added));
            CollectionAssert.AreEqual(new[] { "Assets/C.asset" }, Users(cache, newFile));
        }

        [Test]
        public void FailedBuild_LeavesTheCacheNotBuilt_NextBuildDueAfterABackOff_AReadyBuildIsNeverDue()
        {
            var assets = Path.Combine(projectDir, "Assets");
            var parked = Path.Combine(projectDir, "AssetsParked");
            Directory.Move(assets, parked);
            var cache = new MultiBrowserAssetUsagesCache(projectDir);
            caches.Add(cache);
            var dueAtStart = cache.BuildDue();
            LogAssert.Expect(LogType.Error, new Regex("the usages cache build failed, the next one starts in 5 s"));

            cache.StartBuild();
            var dueWhileBuilding = cache.BuildDue();
            WaitFor(cache, () => cache.CacheState != MultiBrowserAssetUsagesCache.State.Building, "the build did not end");
            var failed = (cache.CacheState, Due: cache.BuildDue());
            Directory.Move(parked, assets);
            cache.StartBuild();
            WaitFor(cache, () => cache.CacheState == MultiBrowserAssetUsagesCache.State.Ready, "the second build did not get ready");

            Assert.IsTrue(dueAtStart);
            Assert.IsFalse(dueWhileBuilding);
            Assert.AreEqual(MultiBrowserAssetUsagesCache.State.NotBuilt, failed.CacheState);
            Assert.IsFalse(failed.Due);
            Assert.IsFalse(cache.BuildDue());
            CollectionAssert.AreEqual(new[] { "Assets/A.prefab", "Assets/B.mat" }, Users(cache, material));
        }

        [Test]
        public void DeletedAndMoved_DropAndReKeyTheirMentions()
        {
            var cache = Built();
            Directory.CreateDirectory(Path.Combine(projectDir, "Assets/Sub"));
            File.Move(Path.Combine(projectDir, "Assets/A.prefab"), Path.Combine(projectDir, "Assets/Sub/A.prefab"));
            File.Move(Path.Combine(projectDir, "Assets/A.prefab.meta"), Path.Combine(projectDir, "Assets/Sub/A.prefab.meta"));
            File.Delete(Path.Combine(projectDir, "Assets/Graph.shadergraph"));
            File.Delete(Path.Combine(projectDir, "Assets/Graph.shadergraph.meta"));

            cache.FilesChanged(new string[0], new[] { "Assets/Graph.shadergraph" }, new[] { ("Assets/A.prefab", "Assets/Sub/A.prefab") });

            CollectionAssert.AreEqual(new[] { "Assets/B.mat", "Assets/Sub/A.prefab" }, Users(cache, material));
            CollectionAssert.AreEqual(new[] { "Assets/Sub/A.prefab" }, Users(cache, texture));
            CollectionAssert.IsEmpty(Users(cache, graphTexture));
        }

        [Test]
        public void NextBuild_KeepsSavedFilesOfTheSameSizeAndDate_ReReadsChanged_DropsMissing()
        {
            Built().Dispose();

            // Same size and date: the saved mentions stay, although the content differs
            var graph = Path.Combine(projectDir, "Assets/Graph.shadergraph");
            var date = File.GetLastWriteTimeUtc(graph);
            File.WriteAllText(graph, File.ReadAllText(graph).Replace(graphTexture, added));
            File.SetLastWriteTimeUtc(graph, date);
            Write("Assets/B.mat", $"%YAML 1.1\n  m_Parent: {{fileID: 2100000, guid: {newFile}, type: 2}}\n");
            File.Delete(Path.Combine(projectDir, "Assets/Model.fbx"));
            File.Delete(Path.Combine(projectDir, "Assets/Model.fbx.meta"));

            var cache = Built();

            CollectionAssert.AreEqual(new[] { "Assets/Graph.shadergraph" }, Users(cache, graphTexture));
            CollectionAssert.IsEmpty(Users(cache, added));
            CollectionAssert.AreEqual(new[] { "Assets/B.mat" }, Users(cache, newFile));
            CollectionAssert.AreEqual(new[] { "Assets/A.prefab" }, Users(cache, material));
            CollectionAssert.IsEmpty(Users(cache, farTexture));
            CollectionAssert.IsEmpty(Users(cache, remapped));
        }

        [Test]
        public void AlwaysUsedReason_ListedGuidsThenSpecialFoldersThenCodeAndShadersThenTheLoaderRoot()
        {
            var paths = new[]
            {
                "Assets/Art/Rock.prefab", "Assets/Art/Resources/Icon.png", "Assets/StreamingAssets/data.bin", "Assets/Tools/Editor/Gizmo.png",
                "Assets/Gizmos/Light.png", "Assets/Code/Unit.cs", "Assets/Code/Game.asmdef", "Assets/Code/csc.rsp", "Assets/Plugins/Native.dll",
                "Assets/Shaders/Water.shader", "Assets/Shaders/Common.hlsl", "Assets/Shaders/Water.shadergraph", "Assets/Scenes/Main.unity",
                "Assets/Scenes/Test.unity", "Assets/Settings/Pipeline.asset", "Assets/Game/Loaded/Barracks.prefab", "Assets/Game/Loaded/Editor/Tool.cs",
                "Assets/Art/EditorIcons.png", "Assets/Art/Resources.png"
            };
            var items = new List<MultiBrowserAssetCatalogue.Entry> { new MultiBrowserAssetCatalogue.Entry { Path = "Assets", IsFolder = true, Guid = Guid('0') } };
            foreach (var path in paths)
                items.Add(new MultiBrowserAssetCatalogue.Entry
                    { Path = path, Guid = path == "Assets/Scenes/Main.unity" ? Guid('e') : path == "Assets/Settings/Pipeline.asset" ? Guid('d') : Guid('f') });
            var input = new MultiBrowserCatalogueInput
            {
                ReasonByGuid = new Dictionary<string, string> { { Guid('e'), "scene in the build settings" }, { Guid('d'), "referenced by ProjectSettings/GraphicsSettings.asset" } },
                Darkie = new DarkieBrowserData { LoaderRoot = "Assets/Game/Loaded" }
            };
            var catalogue = new MultiBrowserAssetCatalogue(new MultiBrowserAssetUsagesCache(projectDir));

            catalogue.Build(items, input);

            var alwaysUsed = new List<string>();
            foreach (var e in catalogue.Entries)
                if (e.AlwaysUsedReason != null)
                    alwaysUsed.Add($"{e.Path}: {e.AlwaysUsedReason}");
            CollectionAssert.AreEquivalent(new[]
            {
                "Assets/Art/Resources/Icon.png: in a folder named Resources", "Assets/StreamingAssets/data.bin: in a folder named StreamingAssets",
                "Assets/Tools/Editor/Gizmo.png: in a folder named Editor", "Assets/Gizmos/Light.png: in a folder named Gizmos", "Assets/Code/Unit.cs: script",
                "Assets/Code/Game.asmdef: assembly definition", "Assets/Code/csc.rsp: compiler options", "Assets/Plugins/Native.dll: library",
                "Assets/Shaders/Water.shader: shader", "Assets/Shaders/Common.hlsl: shader", "Assets/Scenes/Main.unity: scene in the build settings",
                "Assets/Settings/Pipeline.asset: referenced by ProjectSettings/GraphicsSettings.asset",
                "Assets/Game/Loaded/Barracks.prefab: loaded by sub path through the asset loader",
                "Assets/Game/Loaded/Editor/Tool.cs: in a folder named Editor"
            }, alwaysUsed);
        }

        [Test]
        public void UnusedChip_KeepsFilesNoFileMentionsWithoutAReasonOrConfigUse_AndedWithKindChips_NothingUntilReady()
        {
            // Mentioned: the material (A.prefab, B.mat) and the texture (A.prefab). Never mentioned: A.prefab itself (only its own .meta),
            // Lonely.png (only inside the binary model), Loaded.prefab (the configuration uses it), Tool.cs (a script)
            var items = new List<MultiBrowserAssetCatalogue.Entry>
            {
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets", IsFolder = true, Guid = Guid('0') },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/A.prefab", Guid = own },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Art", IsFolder = true, Guid = Guid('b') },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Art/Material.mat", Guid = material },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Art/Texture.png", Guid = texture },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Art/Lonely.png", Guid = binaryOnly },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Art/Loaded.prefab", Guid = Guid('e') },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Code", IsFolder = true, Guid = Guid('c') },
                new MultiBrowserAssetCatalogue.Entry { Path = "Assets/Code/Tool.cs", Guid = Guid('f') }
            };
            var darkie = new DarkieBrowserData();
            darkie.Assets.Add(Guid('e'), new DarkieLoaderAsset { SubPath = "Loaded", InConfig = true });
            var input = new MultiBrowserCatalogueInput { ReasonByGuid = new Dictionary<string, string>(), Darkie = darkie };
            var notBuilt = new MultiBrowserAssetCatalogue(new MultiBrowserAssetUsagesCache(projectDir));
            notBuilt.Build(new List<MultiBrowserAssetCatalogue.Entry>(items), input);
            var ready = new MultiBrowserAssetCatalogue(Built());
            ready.Build(new List<MultiBrowserAssetCatalogue.Entry>(items), input);
            var unused = new List<MultiBrowserChip> { MultiBrowserSearch.UnusedChip };
            var unusedTextures = new List<MultiBrowserChip> { MultiBrowserSearch.UnusedChip, MultiBrowserSearch.BuiltInChips[0] };

            var waiting = Names(notBuilt, new MultiBrowserSearchInput { ScopeRoot = "Assets", Chips = unused, Flat = true }, out var waitingState);
            var flat = Names(ready, new MultiBrowserSearchInput { ScopeRoot = "Assets", Chips = unused, Flat = true }, out var readyState);
            var tree = Names(ready, new MultiBrowserSearchInput { ScopeRoot = "Assets", Chips = unused }, out _);
            var textures = Names(ready, new MultiBrowserSearchInput { ScopeRoot = "Assets", Chips = unusedTextures, Flat = true }, out _);

            Assert.AreEqual(MultiBrowserAssetUsagesCache.State.NotBuilt, waitingState);
            Assert.AreEqual(items.Count - 1, waiting.Count);
            Assert.AreEqual(MultiBrowserAssetUsagesCache.State.Ready, readyState);
            CollectionAssert.AreEqual(new[] { "0 A.prefab", "0 Lonely.png" }, flat);
            CollectionAssert.AreEqual(new[] { "0 Art", "1 Lonely.png", "0 A.prefab" }, tree);
            CollectionAssert.AreEqual(new[] { "0 Lonely.png" }, textures);
        }

        /// <summary>
        /// A cache built over the files written so far, its result saved
        /// </summary>
        private MultiBrowserAssetUsagesCache Built()
        {
            var cache = new MultiBrowserAssetUsagesCache(projectDir);
            caches.Add(cache);
            var saved = Path.Combine(projectDir, "Library", "MultiBrowserUsages.bin");
            var savedBefore = File.Exists(saved) ? File.GetLastWriteTimeUtc(saved) : DateTime.MinValue;
            cache.StartBuild();
            WaitFor(cache, () => cache.CacheState != MultiBrowserAssetUsagesCache.State.Building && File.Exists(saved) && File.GetLastWriteTimeUtc(saved) != savedBefore,
                "the build did not finish and save");
            return cache;
        }

        private static void WaitFor(MultiBrowserAssetUsagesCache cache, Func<bool> done, string what)
        {
            for (var i = 0; i < 2000 && !done(); i++)
            {
                Thread.Sleep(5);
                cache.Poll();
            }

            Assert.IsTrue(done(), what);
        }

        /// <summary>
        /// "depth label" per row of a search on <paramref name="catalogue"/>, and the usages cache's state it saw
        /// </summary>
        private static List<string> Names(MultiBrowserAssetCatalogue catalogue, MultiBrowserSearchInput input, out MultiBrowserAssetUsagesCache.State state)
        {
            var output = new MultiBrowserSearchOutput();
            MultiBrowserSearch.Run(catalogue, input, output);
            state = output.UsagesState;
            var names = new List<string>();
            foreach (var row in output.Rows) names.Add($"{row.Depth} {row.Label}");
            return names;
        }

        /// <summary>
        /// The cache's users of a guid, sorted
        /// </summary>
        private static List<string> Users(MultiBrowserAssetUsagesCache cache, string guid)
        {
            var usages = new MultiBrowserUsages();
            var users = new List<string>();
            cache.GetUsages(guid, "", usages, users);
            Assert.AreEqual(MultiBrowserUsagesSource.Cache, usages.Source);
            users.Sort(StringComparer.Ordinal);
            return users;
        }

        private static string Guid(char digit) => new string(digit, 32);

        private void Write(string path, string text) => File.WriteAllText(Path.Combine(projectDir, path), text);

        /// <summary>
        /// A file in Unity's binary serialization as Unity 6 writes it (format 22, little-endian, no type trees): one TerrainData object
        /// and one external reference, to the asset whose guid is stored as <paramref name="guid"/>
        /// </summary>
        private void WriteBinarySerialized(string path, byte[] guid)
        {
            // The metadata: Unity version, platform (the editor), no type trees; one type, TerrainData (class 156); one object, its
            // path id 4-aligned in the file (after the 48-byte header); no scripts; one external: empty string, guid, type 2, empty path
            var metadata = new List<byte>();
            metadata.AddRange(System.Text.Encoding.ASCII.GetBytes("6000.3.3f1\0"));
            metadata.AddRange(BitConverter.GetBytes(-2));
            metadata.Add(0);
            metadata.AddRange(BitConverter.GetBytes(1));
            metadata.AddRange(BitConverter.GetBytes(156));
            metadata.Add(0);
            metadata.AddRange(BitConverter.GetBytes((short)-1));
            metadata.AddRange(new byte[16]);
            metadata.AddRange(BitConverter.GetBytes(1));
            while ((48 + metadata.Count) % 4 != 0) metadata.Add(0);
            metadata.AddRange(BitConverter.GetBytes(1L));
            metadata.AddRange(BitConverter.GetBytes(0L));
            metadata.AddRange(BitConverter.GetBytes(4));
            metadata.AddRange(BitConverter.GetBytes(0));
            metadata.AddRange(BitConverter.GetBytes(0));
            metadata.AddRange(BitConverter.GetBytes(1));
            metadata.Add(0);
            metadata.AddRange(guid);
            metadata.AddRange(BitConverter.GetBytes(2));
            metadata.Add(0);

            // The header, big-endian: format 22 in the old layout's third int, endianness 0, then metadata size, file size, data offset
            // (the object's 4 bytes after the metadata, 16-aligned)
            var dataOffset = (48 + metadata.Count + 15) / 16 * 16;
            var header = new byte[48];
            header[11] = 22;
            WriteBigEndian(header, 20, metadata.Count, 4);
            WriteBigEndian(header, 24, dataOffset + 4, 8);
            WriteBigEndian(header, 32, dataOffset, 8);
            var file = new byte[dataOffset + 4];
            header.CopyTo(file, 0);
            metadata.CopyTo(file, 48);
            File.WriteAllBytes(Path.Combine(projectDir, path), file);
        }

        private static void WriteBigEndian(byte[] into, int at, long value, int bytes)
        {
            for (var b = 0; b < bytes; b++) into[at + b] = (byte)(value >> 8 * (bytes - 1 - b));
        }
    }
}
