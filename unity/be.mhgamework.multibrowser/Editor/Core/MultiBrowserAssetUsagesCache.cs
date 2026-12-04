using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.Search;
using UnityEngine;

namespace MHGameWork.MultiBrowser
{
    public enum MultiBrowserUsagesSource : byte
    {
        /// <summary>
        /// Nothing answered: Unity Search cannot (<see cref="MultiBrowserUsagesStatus.NoDependencyIndex"/>)
        /// </summary>
        None,

        Cache,
        UnitySearch
    }

    public enum MultiBrowserUsagesStatus : byte
    {
        Ready,

        /// <summary>
        /// A Unity Search query runs: the answer lands later and <see cref="MultiBrowserAssetUsagesCache.Version"/> moves
        /// </summary>
        Pending,

        /// <summary>
        /// The Search index has no dependencies: a reference query finds nothing, whatever uses the asset
        /// </summary>
        NoDependencyIndex
    }

    /// <summary>
    /// Who uses one asset, as <see cref="MultiBrowserAssetCatalogue.GetUsages"/> answers it, with where the answer comes from. The caller
    /// keeps one and clears <see cref="Users"/> before each ask
    /// </summary>
    public sealed class MultiBrowserUsages
    {
        public MultiBrowserUsagesSource Source;
        public MultiBrowserUsagesStatus Status;

        /// <summary>
        /// The cache's state and build progress (0 to 1) at the ask, so a Unity Search answer can say "cache building 40%"
        /// </summary>
        public MultiBrowserAssetUsagesCache.State CacheState;

        public float Progress;

        /// <summary>
        /// Pending while Unity Search's index loads or updates: the answer comes once the index is ready, minutes while it builds
        /// </summary>
        public bool SearchIndexing;

        /// <summary>
        /// Catalogue entry indices of the assets whose file or .meta mention the asset, in tree order
        /// </summary>
        public readonly List<int> Users = new List<int>();

        /// <summary>
        /// The same answer as <paramref name="other"/>: source, status, indexing and users; the cache's state and progress are not compared
        /// </summary>
        public bool SameAnswer(MultiBrowserUsages other)
        {
            if (Source != other.Source || Status != other.Status || SearchIndexing != other.SearchIndexing || Users.Count != other.Users.Count) return false;
            for (var i = 0; i < Users.Count; i++)
                if (Users[i] != other.Users[i])
                    return false;
            return true;
        }

        /// <summary>
        /// <paramref name="other"/>'s answer as <see cref="SameAnswer"/> compares it
        /// </summary>
        public void CopyAnswerFrom(MultiBrowserUsages other)
        {
            Source = other.Source;
            Status = other.Status;
            SearchIndexing = other.SearchIndexing;
            Users.Clear();
            Users.AddRange(other.Users);
        }
    }

    /// <summary>
    /// Which files mention each guid, as the AssetDatabase's dependencies count them: every asset under Assets with its .meta, YAML, JSON
    /// and Unity's binary serialization read, other binaries skipped; models and SpeedTree files also take their importer's dependencies
    /// from the AssetDatabase. A build reads on 8 threads and saves to Library, so the next one re-reads only files whose size or date
    /// changed. Imports are re-read, deletes and moves edit the maps. Until it is ready, <see cref="GetUsages"/> asks Unity Search instead
    /// </summary>
    public sealed class MultiBrowserAssetUsagesCache : IDisposable
    {
        public enum State : byte
        {
            /// <summary>
            /// No build finished, or the last one failed (the next is due after a back-off, <see cref="BuildDue"/>): answers come from Unity
            /// Search
            /// </summary>
            NotBuilt,

            /// <summary>
            /// A build reads the files and asks the AssetDatabase about the model and SpeedTree files, <see cref="Progress"/> of them done;
            /// answers come from Unity Search
            /// </summary>
            Building,

            Ready,

            /// <summary>
            /// More files changed than the cache re-reads one by one (a branch switch): answers come from Unity Search until the next
            /// <see cref="StartBuild"/>, which re-reads the files whose size or date changed
            /// </summary>
            Stale
        }

        /// <summary>
        /// Changed files waiting beyond this make the cache <see cref="State.Stale"/>
        /// </summary>
        private const int MaxQueued = 1000;

        /// <summary>
        /// The reading threads and the files a thread takes at a time. A cold read of 23k files + .meta (530 MB) took 153 s on one thread,
        /// 22 s on 8 (NVMe, net8); warm 1.2 s / 0.3 s
        /// </summary>
        private const int ScanThreads = 8;

        private const int ScanChunk = 64;

        /// <summary>
        /// The longest mention after the start of "guid": the word, up to 6 separators (<c>\": \"</c> in escaped JSON), 32 hex digits
        /// and the character after them
        /// </summary>
        private const int MentionLength = 4 + 6 + 32 + 1;

        /// <summary>
        /// The serialized file formats whose metadata layout <see cref="ReadMentions"/> knows: 14 is Unity 5.0, 22 is Unity 2020 to 6.3
        /// </summary>
        private const int MinBinaryFormat = 14;

        private const int MaxBinaryFormat = 22;

        /// <summary>
        /// The main thread's time per update for asking the AssetDatabase about a build's model and SpeedTree files
        /// </summary>
        private const int AskBudgetMilliseconds = 8;

        /// <summary>
        /// The saved file's first two ints; a file with another format is ignored and the build reads everything
        /// </summary>
        private const int FileMagic = 0x5355424D;

        private const int FileFormat = 2;

        /// <summary>
        /// Bounds that reject a corrupt saved file before it allocates
        /// </summary>
        private const int MaxSavedFiles = 1 << 22;

        private const int MaxSavedGuids = 1 << 20;

        /// <summary>
        /// Re-reads save at most this often; a lost save costs only re-reads, the next build compares sizes and dates
        /// </summary>
        private static readonly TimeSpan saveInterval = TimeSpan.FromSeconds(10);

        /// <summary>
        /// The back-off after a failed build (a file locked or a folder unreadable during the walk): short for a passing cause, capped
        /// so a lasting one logs a few times an hour
        /// </summary>
        private static readonly TimeSpan firstRetry = TimeSpan.FromSeconds(5);

        private static readonly TimeSpan lastRetry = TimeSpan.FromMinutes(5);

        private static readonly byte[] guidWord = Encoding.ASCII.GetBytes("guid");

        /// <summary>
        /// Unity Search's providers of "Find References In Project" without adb, which blocks the main thread for half a minute: the
        /// assets on disk and the objects of the open scenes
        /// </summary>
        private static readonly string[] searchProviders = { "asset", "scene" };

        /// <summary>
        /// Unity's own check whether a loaded Search index has dependencies (it enables "Find References In Project"); internal
        /// </summary>
        private static readonly MethodInfo supportsDependencies =
            typeof(SearchUtils).GetMethod("SupportsFindDependenciesInProject", BindingFlags.Static | BindingFlags.NonPublic, null, Type.EmptyTypes, null);

        public State CacheState;

        /// <summary>
        /// Building: the files read and asked of those to read and ask, 0 to 1
        /// </summary>
        public float Progress;

        /// <summary>
        /// Counts changes of what <see cref="GetUsages"/> answers: a state change, a build's progress per percent, a re-read, a delete or
        /// move, a Unity Search answer or clear. Main thread
        /// </summary>
        public int Version;

        /// <summary>
        /// What a build or re-read found for one asset: the size and date of the file and its .meta when read, and the guids they mention
        /// </summary>
        private struct FileRecord
        {
            /// <summary>
            /// "Assets/Source/Foo.prefab"
            /// </summary>
            public string Path;

            public long Size;
            public long Ticks;
            public long MetaSize;
            public long MetaTicks;

            /// <summary>
            /// Distinct, without the asset's own guid; null = the asset is gone (a re-read of a deleted file, of a folder)
            /// </summary>
            public (ulong, ulong)[] Guids;

            /// <summary>
            /// A model or SpeedTree file: its AssetDatabase dependencies that <see cref="Guids"/> does not have (the materials and textures
            /// its importer finds by name). Asked on the main thread after every read, never saved; null until asked
            /// </summary>
            public (ulong, ulong)[] ImporterGuids;
        }

        /// <summary>
        /// One build's files to read and the ones read so far, written by its threads
        /// </summary>
        private sealed class BuildCounter
        {
            public int Done;
            public int Total;
        }

        /// <summary>
        /// The folder holding Assets, ProjectSettings and Library
        /// </summary>
        private readonly string projectDir;

        private readonly string savePath;

        /// <summary>
        /// Per asset path, what it mentions; replaced as a whole by a build, edited by re-reads, deletes and moves. Main thread
        /// </summary>
        private Dictionary<string, FileRecord> files = new Dictionary<string, FileRecord>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Per guid, the paths of <see cref="files"/> that mention it, each once
        /// </summary>
        private Dictionary<(ulong, ulong), List<string>> usersByGuid = new Dictionary<(ulong, ulong), List<string>>();

        private Task<(Dictionary<string, FileRecord> Files, Dictionary<(ulong, ulong), List<string>> Users, List<string> Importer)> build;
        private BuildCounter buildCounter;

        /// <summary>
        /// Builds failed in a row; a Ready build resets it
        /// </summary>
        private int failedBuilds;

        /// <summary>
        /// After a failed build, when its back-off ends
        /// </summary>
        private DateTime retryAt;

        /// <summary>
        /// A finished build's model and SpeedTree paths, asked from the AssetDatabase up to <see cref="asked"/>; the build is Ready once all
        /// are. Null when none waits
        /// </summary>
        private List<string> asking;

        private int asked;
        private Task<FileRecord[]> reread;
        private readonly CancellationTokenSource cancel = new CancellationTokenSource();

        /// <summary>
        /// Changes waiting for the running build or re-read: imported paths to read, and deletes (To null) and moves in their order
        /// </summary>
        private readonly HashSet<string> queuedReads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly List<(string From, string To)> queuedRemoves = new List<(string From, string To)>();

        /// <summary>
        /// The maps changed since the last save started
        /// </summary>
        private bool dirty;

        private DateTime lastSave;
        private Task save;

        /// <summary>
        /// Unity Search's answers per guid, user paths; null while the query runs. Cleared by changed files and an index update
        /// </summary>
        private readonly Dictionary<string, List<string>> searched = new Dictionary<string, List<string>>();

        /// <summary>
        /// Counts clears of <see cref="searched"/>: a query started before the last one drops its answer
        /// </summary>
        private int searchClears;

        public MultiBrowserAssetUsagesCache(string projectDir)
        {
            this.projectDir = projectDir;
            savePath = Path.Combine(projectDir, "Library", "MultiBrowserUsages.bin");
            if (supportsDependencies == null) Debug.LogError("Project Browser: SearchUtils.SupportsFindDependenciesInProject not found, Used by assumes the Search index has dependencies");
        }

        /// <summary>
        /// Main thread: starts a build on background threads. It loads the saved cache (the current maps when it has them), walks Assets,
        /// keeps the records whose file and .meta have the size and date they were read at, reads the others and drops the missing.
        /// No saved file reads everything. <see cref="Poll"/> takes the result over and asks the AssetDatabase about its model and
        /// SpeedTree files. Nothing while a build runs
        /// </summary>
        public void StartBuild()
        {
            if (build != null || asking != null) return;

            // A re-read in flight is dropped: the build reads its files again when they changed since the maps it starts from
            reread = null;
            var previous = files.Count > 0 ? new Dictionary<string, FileRecord>(files, StringComparer.OrdinalIgnoreCase) : null;
            var counter = new BuildCounter();
            var dir = projectDir;
            var saved = savePath;
            var token = cancel.Token;
            buildCounter = counter;
            build = Task.Run(() => Build(dir, saved, previous, counter, token));
            CacheState = State.Building;
            Progress = 0;
            Version++;
        }

        /// <summary>
        /// Whether the controller starts the next build now: at once for a new or a Stale cache; after a failed build, after a back-off
        /// that doubles per failure in a row (<see cref="firstRetry"/> up to <see cref="lastRetry"/>); never while one runs or once Ready
        /// </summary>
        public bool BuildDue() => CacheState == State.Stale || CacheState == State.NotBuilt && DateTime.UtcNow >= retryAt;

        /// <summary>
        /// Main thread, from Unity's import callback: Unity Search's answers are dropped; a ready cache drops deleted files, re-keys moved
        /// ones and re-reads imported ones in the background (Assets only). While building they wait for the build; more than
        /// <see cref="MaxQueued"/> make it stale. A cache that is not built or stale ignores them: its next build reads the disk
        /// </summary>
        public void FilesChanged(IReadOnlyList<string> imported, IReadOnlyList<string> deleted, IReadOnlyList<(string From, string To)> moved)
        {
            if (searched.Count > 0)
            {
                searched.Clear();
                searchClears++;
                Version++;
            }

            if (CacheState == State.NotBuilt || CacheState == State.Stale) return;
            foreach (var path in deleted)
                if (path.StartsWith("Assets/", StringComparison.Ordinal))
                    queuedRemoves.Add((path, null));
            foreach (var move in moved)
                if (move.From.StartsWith("Assets/", StringComparison.Ordinal))
                    queuedRemoves.Add(move);
            foreach (var path in imported)
                if (path.StartsWith("Assets/", StringComparison.Ordinal))
                    queuedReads.Add(path);

            if (CacheState != State.Ready) return;
            if (queuedReads.Count + queuedRemoves.Count > MaxQueued)
            {
                CacheState = State.Stale;
                queuedReads.Clear();
                queuedRemoves.Clear();
                Version++;
                return;
            }

            if (reread == null) ApplyQueued();
        }

        /// <summary>
        /// Main thread, every editor update (the controller's): takes a finished build or re-read over, asks the AssetDatabase about its
        /// model and SpeedTree files, applies the changes that waited for it, and saves (after a build, then at most every
        /// <see cref="saveInterval"/>)
        /// </summary>
        public void Poll()
        {
            // A finished build replaces the maps, its model and SpeedTree files are asked next; a failed or cancelled one leaves the cache
            // not built, the next build due after the back-off
            if (build != null && build.IsCompleted)
            {
                if (build.IsFaulted || build.Result.Files == null)
                {
                    var retry = TimeSpan.FromTicks(Math.Min(lastRetry.Ticks, firstRetry.Ticks << Math.Min(failedBuilds, 16)));
                    failedBuilds++;
                    retryAt = DateTime.UtcNow + retry;
                    if (build.IsFaulted) Debug.LogError($"Project Browser: the usages cache build failed, the next one starts in {retry.TotalSeconds:0} s: {build.Exception}");
                    CacheState = State.NotBuilt;
                    queuedReads.Clear();
                    queuedRemoves.Clear();
                    buildCounter = null;
                }
                else
                {
                    files = build.Result.Files;
                    usersByGuid = build.Result.Users;
                    asking = build.Result.Importer;
                    asked = 0;
                }

                build = null;
                Version++;
            }

            // The AssetDatabase answers on the main thread only, so a build's model and SpeedTree files are asked within a time budget per
            // update. Then the cache is ready; too many changes while it built make it stale
            if (asking != null)
            {
                using (new ProfilerMarker("MultiBrowser.Usages.AskImporter").Auto())
                {
                    var budget = System.Diagnostics.Stopwatch.StartNew();
                    for (; asked < asking.Count && budget.ElapsedMilliseconds < AskBudgetMilliseconds; asked++)
                    {
                        Interlocked.Increment(ref buildCounter.Done);
                        if (!files.TryGetValue(asking[asked], out var record)) continue;
                        AskImporter(ref record);
                        files[record.Path] = record;
                        AddUsers(usersByGuid, record.Path, record.ImporterGuids);
                    }
                }

                if (asked == asking.Count)
                {
                    asking = null;
                    buildCounter = null;
                    searched.Clear();
                    searchClears++;
                    failedBuilds = 0;
                    CacheState = queuedReads.Count + queuedRemoves.Count > MaxQueued ? State.Stale : State.Ready;
                    if (CacheState != State.Ready)
                    {
                        queuedReads.Clear();
                        queuedRemoves.Clear();
                    }

                    Progress = 1;
                    dirty = true;
                    lastSave = DateTime.MinValue;
                    Version++;
                }
            }

            // Building: the files read and asked of all, per percent
            if (buildCounter != null)
            {
                var progress = buildCounter.Total == 0 ? 0 : (float)Volatile.Read(ref buildCounter.Done) / buildCounter.Total;
                if ((int)(progress * 100) != (int)(Progress * 100))
                {
                    Progress = progress;
                    Version++;
                }
            }

            // A finished re-read replaces its files' mentions, a model or SpeedTree file's asked again; a gone file only loses them
            if (reread != null && reread.IsCompleted)
            {
                if (reread.IsFaulted) Debug.LogError($"Project Browser: re-reading changed files failed, their Used by can be out of date: {reread.Exception}");
                else if (CacheState == State.Ready)
                {
                    foreach (var read in reread.Result)
                    {
                        Forget(read.Path, out _);
                        if (read.Guids == null) continue;
                        var record = read;
                        if (HasImporterDependencies(record.Path)) AskImporter(ref record);
                        files[record.Path] = record;
                        AddUsers(usersByGuid, record.Path, record.Guids);
                        AddUsers(usersByGuid, record.Path, record.ImporterGuids);
                    }

                    dirty = true;
                    Version++;
                }

                reread = null;
            }

            if (CacheState == State.Ready && reread == null && queuedReads.Count + queuedRemoves.Count > 0) ApplyQueued();

            // The records are copied here; their guid arrays are never changed, only replaced
            if (!dirty || CacheState != State.Ready || (save != null && !save.IsCompleted) || DateTime.UtcNow - lastSave < saveInterval) return;
            var records = new List<FileRecord>(files.Values);
            var path = savePath;
            save = Task.Run(() => Save(path, records));
            dirty = false;
            lastSave = DateTime.UtcNow;
        }

        /// <summary>
        /// Main thread, never blocks: adds to <paramref name="users"/> the paths of the assets that mention <paramref name="guid"/>
        /// (the asset at <paramref name="path"/>) and says in <paramref name="into"/> where the answer comes from. Ready: from the maps.
        /// Otherwise Unity Search's reference query on the assets and the open scenes (a scene object counts as its scene), cached per
        /// guid; the first ask starts it and answers Pending
        /// </summary>
        public void GetUsages(string guid, string path, MultiBrowserUsages into, List<string> users)
        {
            into.CacheState = CacheState;
            into.Progress = Progress;
            into.SearchIndexing = false;
            if (CacheState == State.Ready)
            {
                into.Source = MultiBrowserUsagesSource.Cache;
                into.Status = MultiBrowserUsagesStatus.Ready;
                if (TryParseGuid(guid, out var key) && usersByGuid.TryGetValue(key, out var mentioning)) users.AddRange(mentioning);
                return;
            }

            into.Source = MultiBrowserUsagesSource.UnitySearch;
            into.Status = MultiBrowserUsagesStatus.Pending;
            if (searched.TryGetValue(guid, out var found))
            {
                if (found != null)
                {
                    into.Status = MultiBrowserUsagesStatus.Ready;
                    users.AddRange(found);
                }
                else into.SearchIndexing = !SearchService.IsIndexReady(null);

                return;
            }

            if (supportsDependencies != null && !(bool)supportsDependencies.Invoke(null, null))
            {
                into.Source = MultiBrowserUsagesSource.None;
                into.Status = MultiBrowserUsagesStatus.NoDependencyIndex;
                return;
            }

            searched.Add(guid, null);
            into.SearchIndexing = !SearchService.IsIndexReady(null);
            var startedAt = searchClears;
            var context = SearchService.CreateContext(searchProviders, $"ref:\"{path}\"", SearchFlags.None);
            SearchService.Request(context, (done, items) =>
            {
                // A sub-asset hit gives its main asset's path again, the asset itself can come back too
                if (startedAt == searchClears)
                {
                    var hits = new List<string>(items.Count);
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { path };
                    foreach (var item in items)
                    {
                        string user;
                        if (item.provider.id == "scene")
                        {
                            var hit = item.ToObject();
                            var gameObject = hit is Component component ? component.gameObject : hit as GameObject;
                            user = gameObject != null ? gameObject.scene.path : null;
                        }
                        else user = SearchUtils.GetAssetPath(item);

                        if (!string.IsNullOrEmpty(user) && seen.Add(user)) hits.Add(user);
                    }

                    searched[guid] = hits;
                    Version++;
                }

                // Owned here, as Unity's Request(string) disposes the context it creates after its callback
                done.Dispose();
            }, SearchFlags.None);
        }

        /// <summary>
        /// Main thread, no allocation: a file mentions <paramref name="guid"/>. From the maps only, so meaningful only while Ready
        /// </summary>
        public bool HasUsers(string guid) => TryParseGuid(guid, out var key) && usersByGuid.TryGetValue(key, out var users) && users.Count > 0;

        /// <summary>
        /// Unity Search applied a change to its index: its answers since the last import may miss it (Search takes an import 1 s after it)
        /// </summary>
        public void SearchIndexReady()
        {
            if (searched.Count == 0) return;
            searched.Clear();
            searchClears++;
            Version++;
        }

        /// <summary>
        /// A running build or re-read stops after its current chunk and is dropped; a running save finishes
        /// </summary>
        public void Dispose()
        {
            cancel.Cancel();
            build = null;
            buildCounter = null;
            asking = null;
            reread = null;
        }

        /// <summary>
        /// Adds the guids file <paramref name="path"/> (project relative) and its .meta mention, in Unity's spelling; any thread
        /// </summary>
        internal static void AddMentionedGuids(string projectDir, string path, List<string> into, byte[] block)
        {
            var found = new HashSet<(ulong, ulong)>();
            ReadMentions(projectDir, path, found, block);
            foreach (var guid in found) into.Add($"{guid.Item1:x16}{guid.Item2:x16}");
        }

        /// <summary>
        /// Ready, no re-read running: applies the waiting deletes and moves in order and starts re-reading the imported files
        /// </summary>
        private void ApplyQueued()
        {
            foreach (var (from, to) in queuedRemoves)
            {
                if (!Forget(from, out var record) || to == null) continue;
                Forget(to, out _);
                record.Path = to;
                files[to] = record;
                AddUsers(usersByGuid, to, record.Guids);
                AddUsers(usersByGuid, to, record.ImporterGuids);
            }

            if (queuedRemoves.Count > 0)
            {
                queuedRemoves.Clear();
                dirty = true;
                Version++;
            }

            if (queuedReads.Count == 0) return;
            var paths = new List<string>(queuedReads);
            queuedReads.Clear();
            var dir = projectDir;
            var token = cancel.Token;
            reread = Task.Run(() => ReadAll(dir, paths, new BuildCounter(), token));
        }

        /// <summary>
        /// Drops the record of <paramref name="path"/> and its mentions; false when there is none
        /// </summary>
        private bool Forget(string path, out FileRecord record)
        {
            if (!files.TryGetValue(path, out record)) return false;
            files.Remove(path);
            foreach (var guid in record.Guids)
                if (usersByGuid.TryGetValue(guid, out var users) && users.Remove(record.Path) && users.Count == 0)
                    usersByGuid.Remove(guid);
            if (record.ImporterGuids != null)
                foreach (var guid in record.ImporterGuids)
                    if (usersByGuid.TryGetValue(guid, out var users) && users.Remove(record.Path) && users.Count == 0)
                        usersByGuid.Remove(guid);
            return true;
        }

        /// <summary>
        /// Adds <paramref name="path"/> as a user of each of <paramref name="guids"/>; null = none
        /// </summary>
        private static void AddUsers(Dictionary<(ulong, ulong), List<string>> usersByGuid, string path, (ulong, ulong)[] guids)
        {
            if (guids == null) return;
            foreach (var guid in guids)
            {
                if (!usersByGuid.TryGetValue(guid, out var users)) usersByGuid.Add(guid, users = new List<string>(1));
                users.Add(path);
            }
        }

        /// <summary>
        /// A model or a SpeedTree file: its importer finds materials and textures by name, which only the AssetDatabase knows
        /// </summary>
        private static bool HasImporterDependencies(string path)
        {
            var extension = Path.GetExtension(path);
            return MultiBrowserAssetCatalogue.KindOf(extension, out _) == MultiBrowserKind.Model || extension.Equals(".spm", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".st", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Main thread: sets <paramref name="record"/>'s ImporterGuids to the AssetDatabase's direct dependencies of its file that its
        /// Guids do not have
        /// </summary>
        private static void AskImporter(ref FileRecord record)
        {
            var found = new List<(ulong, ulong)>();
            foreach (var dependency in AssetDatabase.GetDependencies(record.Path, false))
                if (dependency != record.Path && TryParseGuid(AssetDatabase.AssetPathToGUID(dependency), out var key) && Array.IndexOf(record.Guids, key) < 0 &&
                    !found.Contains(key))
                    found.Add(key);
            record.ImporterGuids = found.ToArray();
        }

        /// <summary>
        /// Background: the maps of the files under Assets. An asset is a file with a .meta next to it (Unity ignores the others); a record
        /// of <paramref name="previous"/>, else of the saved file, stays when the asset and its .meta still have its size and date. With
        /// the paths of the model and SpeedTree files for the main thread to ask; the counter counts those too. Default when cancelled
        /// </summary>
        private static (Dictionary<string, FileRecord> Files, Dictionary<(ulong, ulong), List<string>> Users, List<string> Importer) Build(string projectDir,
            string savePath, Dictionary<string, FileRecord> previous, BuildCounter counter, CancellationToken token)
        {
            using (new ProfilerMarker("MultiBrowser.Usages.Build").Auto())
            {
                previous = previous ?? Load(savePath);

                // Sizes and dates from one directory walk: on Windows the listing carries them
                var stats = new Dictionary<string, (long Size, long Ticks)>(StringComparer.OrdinalIgnoreCase);
                var assets = new DirectoryInfo(Path.Combine(projectDir, "Assets"));
                var projectPrefix = assets.FullName.Length - "Assets".Length;
                foreach (var info in assets.EnumerateFiles("*", SearchOption.AllDirectories))
                    stats[info.FullName.Substring(projectPrefix).Replace('\\', '/')] = (info.Length, info.LastWriteTimeUtc.Ticks);

                // A kept record's importer dependencies are asked again: they change with files the importer finds by name
                var files = new Dictionary<string, FileRecord>(stats.Count / 2 + 1, StringComparer.OrdinalIgnoreCase);
                var toRead = new List<string>();
                var importer = new List<string>();
                foreach (var stat in stats)
                {
                    if (stat.Key.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) || !stats.TryGetValue(stat.Key + ".meta", out var meta)) continue;
                    if (HasImporterDependencies(stat.Key)) importer.Add(stat.Key);
                    if (previous != null && previous.TryGetValue(stat.Key, out var record) && record.Size == stat.Value.Size && record.Ticks == stat.Value.Ticks &&
                        record.MetaSize == meta.Size && record.MetaTicks == meta.Ticks)
                    {
                        record.Path = stat.Key;
                        record.ImporterGuids = null;
                        files.Add(stat.Key, record);
                    }
                    else toRead.Add(stat.Key);
                }

                counter.Total = toRead.Count + importer.Count;
                var read = ReadAll(projectDir, toRead, counter, token);
                if (token.IsCancellationRequested) return default;
                foreach (var record in read)
                    if (record.Guids != null)
                        files[record.Path] = record;

                var usersByGuid = new Dictionary<(ulong, ulong), List<string>>(1 << 14);
                foreach (var record in files.Values) AddUsers(usersByGuid, record.Path, record.Guids);
                return (files, usersByGuid, importer);
            }
        }

        /// <summary>
        /// Background: the record of each path, in chunks over up to <see cref="ScanThreads"/> threads (a cold read is mostly waiting on
        /// the open, the virus scanner, which threads overlap). Records of a cancelled read stay default
        /// </summary>
        private static FileRecord[] ReadAll(string projectDir, List<string> paths, BuildCounter counter, CancellationToken token)
        {
            var records = new FileRecord[paths.Count];
            var chunks = (paths.Count + ScanChunk - 1) / ScanChunk;
            var nextChunk = -1;
            Parallel.For(0, Math.Min(ScanThreads, chunks), _ =>
            {
                var block = new byte[1 << 20];
                var found = new HashSet<(ulong, ulong)>();
                int c;
                while ((c = Interlocked.Increment(ref nextChunk)) < chunks && !token.IsCancellationRequested)
                    for (var i = c * ScanChunk; i < Math.Min((c + 1) * ScanChunk, paths.Count); i++)
                    {
                        // One asset: sizes and dates before content, Guids null when it or its .meta is gone
                        var path = paths[i];
                        var file = new FileInfo(Path.Combine(projectDir, path));
                        var meta = new FileInfo(file.FullName + ".meta");
                        var record = new FileRecord { Path = path };
                        if (file.Exists && meta.Exists)
                        {
                            record = new FileRecord
                                { Path = path, Size = file.Length, Ticks = file.LastWriteTimeUtc.Ticks, MetaSize = meta.Length, MetaTicks = meta.LastWriteTimeUtc.Ticks };
                            found.Clear();
                            ReadMentions(projectDir, path, found, block);
                            record.Guids = new (ulong, ulong)[found.Count];
                            found.CopyTo(record.Guids);
                        }

                        records[i] = record;
                        Interlocked.Increment(ref counter.Done);
                    }
            });
            return records;
        }

        /// <summary>
        /// Adds the guids a file and its .meta mention (<c>guid</c>, up to 6 of <c>: "\</c>, then 32 lower-case hex digits: YAML and JSON,
        /// also escaped inside JSON strings). The asset's own guid, the first in its .meta, does not count. The file itself only when it
        /// starts as YAML or JSON, or is Unity's binary serialization: then the external references of its metadata. Other binaries and
        /// LFS pointers are not read. A file that cannot be opened is skipped. Any thread
        /// </summary>
        private static void ReadMentions(string projectDir, string path, HashSet<(ulong, ulong)> into, byte[] block)
        {
            (ulong, ulong) own = default;
            var hasOwn = false;
            for (var pass = 0; pass < 2; pass++)
            {
                FileStream stream;
                try
                {
                    stream = new FileStream(Path.Combine(projectDir, pass == 0 ? path + ".meta" : path), FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    continue;
                }

                using (stream)
                {
                    // Blocks with the last MentionLength bytes carried into the next one, so a mention across two blocks is seen whole
                    var kept = 0;
                    var first = true;
                    while (true)
                    {
                        // The asset's first read is a few bytes: most assets are binary, read no further unless Unity serialized them
                        var read = stream.Read(block, kept, first && pass == 1 ? 64 : block.Length - kept);
                        var length = kept + read;
                        if (first && pass == 1 && (length == 0 || block[0] != (byte)'%' && block[0] != (byte)'{'))
                        {
                            AddBinaryExternals(stream, path, block, length, into);
                            break;
                        }

                        first = false;

                        // Mentions whose word starts before end; at the file's end all of them
                        var end = read == 0 ? length : Math.Max(length - MentionLength, 0);
                        var at = 0;
                        while (at < end)
                        {
                            var hit = new ReadOnlySpan<byte>(block, at, Math.Min(end + guidWord.Length - 1, length) - at).IndexOf(guidWord);
                            if (hit < 0) break;
                            var word = at + hit;
                            at = word + guidWord.Length;
                            var digits = at;
                            while (digits < length && digits - at < 6 && (block[digits] == ':' || block[digits] == ' ' || block[digits] == '"' || block[digits] == '\\')) digits++;
                            if (digits == at || digits + 32 > length) continue;
                            var hex = 0;
                            while (hex < 32 && IsHex(block[digits + hex])) hex++;
                            if (hex < 32 || digits + 32 < length && IsHex(block[digits + 32])) continue;

                            ulong high = 0, low = 0;
                            for (var h = 0; h < 16; h++) high = high << 4 | HexValue(block[digits + h]);
                            for (var h = 16; h < 32; h++) low = low << 4 | HexValue(block[digits + h]);
                            at = digits + 32;
                            if (!hasOwn && pass == 0)
                            {
                                own = (high, low);
                                hasOwn = true;
                            }
                            else if (!hasOwn || own != (high, low)) into.Add((high, low));
                        }

                        if (read == 0) break;
                        kept = length - end;
                        Buffer.BlockCopy(block, end, block, 0, kept);
                    }
                }
            }
        }

        /// <summary>
        /// Adds the guids of the external references of a file in Unity's binary serialization (terrain data, lighting data, binary
        /// prefabs, scenes and materials): a big-endian header, then the metadata with the type, object and script tables and the
        /// externals, each a guid as 16 bytes whose hex digits read low nibble first. <paramref name="block"/> holds the file's first
        /// <paramref name="length"/> bytes. Another binary adds nothing; this format unreadable or in an unknown version is logged. Any thread
        /// </summary>
        private static void AddBinaryExternals(FileStream stream, string path, byte[] block, int length, HashSet<(ulong, ulong)> into)
        {
            // The header: metadata size, file size, format, data offset, endianness; format 22 repeats the sizes as 64 bits after it. The
            // file size tells the format from other binaries
            if (length < 20) return;
            var format = BigEndian(block, 8);
            var wide = format >= 22;
            if (wide ? length < 48 || ((long)BigEndian(block, 24) << 32 | BigEndian(block, 28)) != stream.Length : BigEndian(block, 4) != stream.Length) return;
            if (format < MinBinaryFormat || format > MaxBinaryFormat)
            {
                Debug.LogWarning($"Project Browser: {path} is in binary serialization format {format}, its references are not read and Unused can list what it uses");
                return;
            }

            // The metadata whole, in the block when it fits
            var headerSize = wide ? 48 : 20;
            var end = headerSize + (long)(wide ? BigEndian(block, 20) : BigEndian(block, 0));
            var little = block[16] == 0;
            var data = end <= block.Length ? block : end <= stream.Length ? new byte[end] : null;
            if (data != null && data != block) Buffer.BlockCopy(block, 0, data, 0, length);
            for (var got = length; data != null && got < end;)
            {
                var read = stream.Read(data, got, (int)end - got);
                if (read == 0) data = null;
                got += read;
            }

            var unreadable = $"Project Browser: cannot read the references of {path} (binary serialization format {format}), Unused can list what it uses";
            if (data == null)
            {
                Debug.LogWarning(unreadable);
                return;
            }

            var at = headerSize;
            try
            {
                // Unity version, platform and whether types carry their trees; the types: class id, stripped (16+), script index (17+),
                // the script hash of a MonoBehaviour, the type hash, the tree's nodes (32 bytes from 19) and strings, its dependencies (21+)
                while (data[at] != 0) at++;
                at += 1 + 4;
                var trees = data[at++] != 0;
                for (var types = Int32(); types > 0 && at < end; types--)
                {
                    var classId = Int32();
                    if (format >= 16) at += 1;
                    if (format >= 17) at += 2;
                    if (format < 16 && classId < 0 || format >= 16 && classId == 114) at += 16;
                    at += 16;
                    if (!trees) continue;
                    var nodes = Int32();
                    var strings = Int32();
                    at += nodes * (format >= 19 ? 32 : 24) + strings;
                    var dependencies = format >= 21 ? Int32() : 0;
                    at += 4 * dependencies;
                }

                // The objects: aligned path id, data start (64 bits from 22), size, type, class id (before 16), script index (before 17),
                // stripped (15 and 16); the scripts: file index and aligned local id
                for (var objects = Int32(); objects > 0 && at < end; objects--)
                {
                    at = (at + 3) & ~3;
                    at += 8 + (wide ? 8 : 4) + 4 + 4;
                    if (format < 16) at += 2;
                    if (format < 17) at += 2;
                    if (format == 15 || format == 16) at += 1;
                }

                for (var scripts = Int32(); scripts > 0 && at < end; scripts--) at = ((at + 4 + 3) & ~3) + 8;

                // The externals: an empty string, the guid (each of its four ints in the file's byte order), a type, a path
                for (var externals = Int32(); externals > 0 && at < end; externals--)
                {
                    while (data[at] != 0) at++;
                    at++;
                    ulong high = 0, low = 0;
                    for (var b = 0; b < 16; b++)
                    {
                        var value = data[at + (little ? b : b & ~3 | 3 - (b & 3))];
                        var digits = (ulong)((value & 15) << 4 | value >> 4);
                        if (b < 8) high = high << 8 | digits;
                        else low = low << 8 | digits;
                    }

                    at += 16 + 4;
                    while (data[at] != 0) at++;
                    at++;
                    if (at <= end) into.Add((high, low));
                }

                if (at <= end) return;
            }
            catch (IndexOutOfRangeException)
            {
                // A corrupt table runs past the bytes read
            }

            Debug.LogWarning(unreadable);

            int Int32()
            {
                var value = little ? data[at] | data[at + 1] << 8 | data[at + 2] << 16 | data[at + 3] << 24 : (int)BigEndian(data, at);
                at += 4;
                return value;
            }
        }

        private static uint BigEndian(byte[] data, int at) => (uint)(data[at] << 24 | data[at + 1] << 16 | data[at + 2] << 8 | data[at + 3]);

        private static bool IsHex(byte b) => b >= '0' && b <= '9' || b >= 'a' && b <= 'f';

        private static ulong HexValue(byte b) => (ulong)(b <= '9' ? b - '0' : b - 'a' + 10);

        /// <summary>
        /// A guid as the AssetDatabase spells it, 32 lower-case hex digits
        /// </summary>
        private static bool TryParseGuid(string guid, out (ulong, ulong) key)
        {
            key = default;
            if (guid == null || guid.Length != 32) return false;
            ulong high = 0, low = 0;
            for (var i = 0; i < 32; i++)
            {
                var c = guid[i];
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
                if (i < 16) high = high << 4 | HexValue((byte)c);
                else low = low << 4 | HexValue((byte)c);
            }

            key = (high, low);
            return true;
        }

        /// <summary>
        /// Background: the saved records, null when there is no file or it is unreadable or of another format. Layout: magic, format,
        /// count, then per asset its path, size, date ticks, .meta size, .meta date ticks (UTC), guid count and the guids as two ulongs
        /// </summary>
        private static Dictionary<string, FileRecord> Load(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                using (var reader = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16)))
                {
                    if (reader.ReadInt32() != FileMagic || reader.ReadInt32() != FileFormat) return null;
                    var count = reader.ReadInt32();
                    if (count < 0 || count > MaxSavedFiles) return null;
                    var files = new Dictionary<string, FileRecord>(count, StringComparer.OrdinalIgnoreCase);
                    for (var i = 0; i < count; i++)
                    {
                        var record = new FileRecord
                            { Path = reader.ReadString(), Size = reader.ReadInt64(), Ticks = reader.ReadInt64(), MetaSize = reader.ReadInt64(), MetaTicks = reader.ReadInt64() };
                        var guids = reader.ReadInt32();
                        if (guids < 0 || guids > MaxSavedGuids) return null;
                        record.Guids = new (ulong, ulong)[guids];
                        for (var g = 0; g < guids; g++) record.Guids[g] = (reader.ReadUInt64(), reader.ReadUInt64());
                        files[record.Path] = record;
                    }

                    return files;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
            {
                Debug.LogWarning($"Project Browser: the saved usages cache {path} is unreadable, every file is read again: {e.Message}");
                return null;
            }
        }

        /// <summary>
        /// Background: writes the records in <see cref="Load"/>'s layout to a temporary file that then replaces the saved one
        /// </summary>
        private static void Save(string path, List<FileRecord> records)
        {
            var temp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var writer = new BinaryWriter(new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16)))
                {
                    writer.Write(FileMagic);
                    writer.Write(FileFormat);
                    writer.Write(records.Count);
                    foreach (var record in records)
                    {
                        writer.Write(record.Path);
                        writer.Write(record.Size);
                        writer.Write(record.Ticks);
                        writer.Write(record.MetaSize);
                        writer.Write(record.MetaTicks);
                        writer.Write(record.Guids.Length);
                        foreach (var (high, low) in record.Guids)
                        {
                            writer.Write(high);
                            writer.Write(low);
                        }
                    }
                }

                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Project Browser: saving the usages cache to {path} failed, the next build reads more files: {e.Message}");
            }
        }
    }
}
