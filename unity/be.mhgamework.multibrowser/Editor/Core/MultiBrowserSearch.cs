using System;
using System.Collections.Generic;
using UnityEditor.Search;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// A chip of the chip bar: assets of some kinds, optionally only below a folder; or the Unused chip
    /// </summary>
    public struct MultiBrowserChip
    {
        public string Label;

        /// <summary>
        /// The short mark a filter badge shows ("TX", "GP"); null = no badge
        /// </summary>
        public string Tag;

        /// <summary>
        /// None = every kind
        /// </summary>
        public MultiBrowserKindMask Kinds;

        /// <summary>
        /// "Assets/Source/SpearHat/Prefabs/", null or "" = anywhere
        /// </summary>
        public string PathPrefix;

        /// <summary>
        /// Keeps only the files <see cref="MultiBrowserAssetCatalogue.IsUnused"/>, and with the other chips that are on instead of as one
        /// of them; filters nothing while the usages cache is not Ready
        /// </summary>
        public bool Unused;
    }

    /// <summary>
    /// What a search shows: entries below the scope root that match the text and the chips, as a tree or a flat list
    /// </summary>
    public struct MultiBrowserSearchInput
    {
        /// <summary>
        /// A substring of the name ("barr"), or with a '/' of the path below Assets ("buildings/barr"); see
        /// <see cref="MultiBrowserSearch.Score"/>
        /// </summary>
        public string Text;

        /// <summary>
        /// Loose matching: word starts, initials, folder segments before a '/' and Unity's fuzzy matcher besides substrings
        /// </summary>
        public bool Fuzzy;

        /// <summary>
        /// Every text compare is ordinal with case; Unity's fuzzy matcher, which has no case mode, does not run
        /// </summary>
        public bool MatchCase;

        /// <summary>
        /// The folder searched below: the zoom root, or "Assets" for the whole project
        /// </summary>
        public string ScopeRoot;

        /// <summary>
        /// The chips that are on: the kind chips OR'ed, the Unused chip AND'ed; null or empty = no limit
        /// </summary>
        public List<MultiBrowserChip> Chips;

        /// <summary>
        /// Leaves out the Assets/ThirdParty* folders
        /// </summary>
        public bool HideThirdParty;

        /// <summary>
        /// The hits only, best score first, instead of the filtered tree
        /// </summary>
        public bool Flat;
    }

    /// <summary>
    /// A run of matched characters of a row's name
    /// </summary>
    public struct MultiBrowserHighlight
    {
        /// <summary>
        /// Counted from the row's NameStart in its Label
        /// </summary>
        public int Start;

        public int Length;
    }

    /// <summary>
    /// One row of a search result
    /// </summary>
    public struct MultiBrowserSearchRow
    {
        /// <summary>
        /// Catalogue entry; for a compacted folder chain its last folder
        /// </summary>
        public int Entry;

        /// <summary>
        /// 0 for the scope root's children, always 0 in the flat list
        /// </summary>
        public int Depth;

        /// <summary>
        /// The entry's name, or "Core / Buildings" for a compacted folder chain
        /// </summary>
        public string Label;

        /// <summary>
        /// Where the entry's own name starts in Label
        /// </summary>
        public int NameStart;

        /// <summary>
        /// The row's matched characters: <see cref="MultiBrowserSearchOutput.Highlights"/> from HighlightStart, HighlightCount of them
        /// </summary>
        public int HighlightStart;

        public int HighlightCount;

        /// <summary>
        /// Higher is better; -1 for a folder that only shows because a hit is inside it
        /// </summary>
        public int Score;
    }

    /// <summary>
    /// A search's result, owned by the caller and reused: <see cref="MultiBrowserSearch.Run"/> clears and fills it, so typing does not
    /// allocate once its lists have grown
    /// </summary>
    public sealed class MultiBrowserSearchOutput
    {
        public readonly List<MultiBrowserSearchRow> Rows = new List<MultiBrowserSearchRow>();
        public readonly List<MultiBrowserHighlight> Highlights = new List<MultiBrowserHighlight>();

        /// <summary>
        /// The usages cache at the run: an Unused chip that is on filters only once it is Ready, a window says "building 40%" meanwhile
        /// and runs again when <see cref="MultiBrowserAssetCatalogue.UsagesVersion"/> moves
        /// </summary>
        public MultiBrowserAssetUsagesCache.State UsagesState;

        public float UsagesProgress;

        /// <summary>
        /// The hits, files and folders, and the folders they are in: a window's footer counts
        /// </summary>
        public int Hits;

        public int HitFolders;

        /// <summary>
        /// After <see cref="MultiBrowserSearch.Run"/>: the best-scored hit's row, the first of them in row order; -1 = none
        /// </summary>
        public int Best = -1;

        /// <summary>
        /// The Unused chip was on in the run: a window runs again when <see cref="MultiBrowserAssetCatalogue.UsagesVersion"/> moves
        /// </summary>
        public bool UnusedOn;

        /// <summary>
        /// Per catalogue entry, after <see cref="MultiBrowserSearch.FilterTree"/>: the files below it that pass the chips, a passing file
        /// itself 1, 0 = the normal tree hides it; after <see cref="MultiBrowserSearch.Run"/>: the hits at or below it up to the scope
        /// root, 0 = no hit there (the Folders pane dims it). Grown, never shrunk
        /// </summary>
        public int[] Matches = Array.Empty<int>();

        /// <summary>
        /// The tree's scratch, per catalogue entry: the hit's row + 1 (0 = no hit), kept for the tree, kept children; grown, never shrunk.
        /// <see cref="hitFolders"/> collects the hits' folders for <see cref="HitFolders"/>
        /// </summary>
        internal readonly List<MultiBrowserSearchRow> hits = new List<MultiBrowserSearchRow>();

        internal readonly HashSet<int> hitFolders = new HashSet<int>();

        internal int[] hitRow = Array.Empty<int>();
        internal bool[] kept = Array.Empty<bool>();
        internal int[] keptChildren = Array.Empty<int>();
        internal readonly List<int> open = new List<int>();
    }

    /// <summary>
    /// The filter badges' counts, owned by the caller and reused: <see cref="MultiBrowserSearch.CountChips"/> clears and fills it
    /// </summary>
    public sealed class MultiBrowserChipCounts
    {
        /// <summary>
        /// Per chip of <see cref="MultiBrowserAssetCatalogue.Chips"/>, in that order: the files that chip alone would show
        /// </summary>
        public readonly List<int> PerChip = new List<int>();

        /// <summary>
        /// The files the text matches, whatever the chips; and of those the ones the chips that are on show ("6 of 12 files")
        /// </summary>
        public int Files;

        public int FilesShown;

        /// <summary>
        /// Score's matched runs, thrown away per entry
        /// </summary>
        internal readonly List<MultiBrowserHighlight> highlights = new List<MultiBrowserHighlight>();
    }

    /// <summary>
    /// A row of the Places rail: a pinned or recent asset, both windows' rails draw it as is
    /// </summary>
    public struct MultiBrowserRailRow
    {
        /// <summary>
        /// Pinned or Recent
        /// </summary>
        public MultiBrowserSections Section;

        public int Entry;

        /// <summary>
        /// The folder shown dimmed after the name: from the zoom root's name on when inside the zoom root ("Prefabs/Buildings"), else
        /// the whole folder path
        /// </summary>
        public string Folder;
    }

    /// <summary>
    /// Searches the asset catalogue: the tiered score, the filtered tree and the flat hit list. Works on catalogue data only, no
    /// AssetDatabase; main thread, holds nothing between calls
    /// </summary>
    public static class MultiBrowserSearch
    {
        /// <summary>
        /// The generic chips; the catalogue adds Darkie's and <see cref="UnusedChip"/>
        /// </summary>
        public static readonly MultiBrowserChip[] BuiltInChips =
        {
            new MultiBrowserChip { Label = "Textures", Tag = "TX", Kinds = MultiBrowserKindMask.Texture },
            new MultiBrowserChip { Label = "Materials", Tag = "MT", Kinds = MultiBrowserKindMask.Material },
            new MultiBrowserChip { Label = "Models", Tag = "FBX", Kinds = MultiBrowserKindMask.Model },
            new MultiBrowserChip { Label = "Prefabs", Tag = "PF", Kinds = MultiBrowserKindMask.Prefab },
            new MultiBrowserChip { Label = "Scenes", Tag = "SC", Kinds = MultiBrowserKindMask.Scene },
            new MultiBrowserChip { Label = "Configs", Tag = "SO", Kinds = MultiBrowserKindMask.Config },
            new MultiBrowserChip { Label = "Audio", Tag = "AU", Kinds = MultiBrowserKindMask.Audio },
            new MultiBrowserChip { Label = "Animations", Tag = "AN", Kinds = MultiBrowserKindMask.Animation }
        };

        public static readonly MultiBrowserChip UnusedChip = new MultiBrowserChip { Label = "Unused", Unused = true };

        /// <summary>
        /// Unity's matched character indices for one name; search runs on the main thread only
        /// </summary>
        private static readonly List<int> fuzzyMatches = new List<int>();

        /// <summary>
        /// Best score first; within a score (same tier, name length and path length) alphabetical
        /// </summary>
        private static readonly IComparer<MultiBrowserSearchRow> byScore = Comparer<MultiBrowserSearchRow>.Create((a, b) =>
        {
            if (a.Score != b.Score) return b.Score.CompareTo(a.Score);
            var byName = string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : a.Entry.CompareTo(b.Entry);
        });

        /// <summary>
        /// How an entry matches the query, best last; the score's high bits. One search only meets the tiers of its own kind of query
        /// </summary>
        private enum Tier
        {
            /// <summary>
            /// Empty query or empty name part: everything matches alike
            /// </summary>
            Any,

            /// <summary>
            /// A '/' query without fuzzy: the path match ends in the folders, or inside the name
            /// </summary>
            PathInFolders,
            PathInName,

            UnityFuzzy,
            Initials,
            Substring,
            WordStart,
            Prefix,
            Exact
        }

        /// <summary>
        /// A folder or file directly in Assets whose name starts with ThirdParty: the subtrees "Hide third-party" leaves out below the
        /// scope root. A walk from a root meets one only when the root is Assets, so a root inside one shows its contents
        /// </summary>
        public static bool IsThirdParty(in MultiBrowserAssetCatalogue.Entry e) =>
            e.Depth == 1 && e.Name.StartsWith("ThirdParty", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Hide third-party leaves the <see cref="IsThirdParty"/> subtrees out for the scope root <paramref name="scope"/>: it is on and the
        /// scope root is not inside one (the user zoomed there on purpose). For a pass over the whole catalogue, which meets them all
        /// </summary>
        public static bool HidesThirdParty(MultiBrowserAssetCatalogue catalogue, int scope, bool hideThirdParty) =>
            hideThirdParty && !InThirdParty(catalogue, scope);

        /// <summary>
        /// Whether <paramref name="entry"/> is an <see cref="IsThirdParty"/> top folder or file, or inside one
        /// </summary>
        public static bool InThirdParty(MultiBrowserAssetCatalogue catalogue, int entry)
        {
            var entries = catalogue.Entries;
            var top = entry;
            while (entries[top].Depth > 1) top = entries[top].Parent;
            return IsThirdParty(entries[top]);
        }

        /// <summary>
        /// The kind a chip's filter badge takes its colour from: its first kind, Other for none
        /// </summary>
        public static MultiBrowserKind KindOf(in MultiBrowserChip chip)
        {
            for (var k = 0; k < MultiBrowserAssetCatalogue.Kinds.Length; k++)
                if ((chip.Kinds & (MultiBrowserKindMask)(1 << k)) != 0)
                    return (MultiBrowserKind)k;
            return MultiBrowserKind.Other;
        }

        /// <summary>
        /// Adds the catalogue's chips whose label is in <paramref name="labels"/> (a tab's chips that are on), in chip bar order: the
        /// search input's <see cref="MultiBrowserSearchInput.Chips"/>
        /// </summary>
        public static void ChipsOn(MultiBrowserAssetCatalogue catalogue, List<string> labels, List<MultiBrowserChip> into)
        {
            foreach (var chip in catalogue.Chips)
                if (labels.Contains(chip.Label))
                    into.Add(chip);
        }

        /// <summary>
        /// Clears <paramref name="output"/> and fills it: with <see cref="MultiBrowserSearchInput.Flat"/> the hits below the scope root,
        /// files and folders, best score first; else the filtered tree below it as pre-order rows: every hit and the folders it is in, all
        /// open. A folder is a hit when its own name matches; its children show only when they are hits too. A folder that is no hit and
        /// holds a single shown folder joins it into one row ("Core / Buildings"), down the chain. Also the hit counts, the hits at or below
        /// each entry (<see cref="MultiBrowserSearchOutput.Matches"/>) and whether the Unused chip was on
        /// </summary>
        public static void Run(MultiBrowserAssetCatalogue catalogue, in MultiBrowserSearchInput input, MultiBrowserSearchOutput output)
        {
            output.Rows.Clear();
            output.Highlights.Clear();
            output.Best = -1;
            output.UsagesState = catalogue.UsagesState;
            output.UsagesProgress = catalogue.UsagesProgress;
            var entries = catalogue.Entries;
            var hits = input.Flat ? output.Rows : output.hits;
            hits.Clear();
            FindHits(catalogue, input, output, hits);

            // The hits and the folders they are in; per entry the hits at or below it, up to the scope root
            var scope = catalogue.IndexOfPath.TryGetValue(input.ScopeRoot ?? "Assets", out var s) ? s : 0;
            output.Hits = hits.Count;
            output.hitFolders.Clear();
            if (output.Matches.Length < entries.Count) output.Matches = new int[entries.Count];
            else Array.Clear(output.Matches, 0, entries.Count);
            foreach (var hit in hits)
            {
                output.hitFolders.Add(entries[hit.Entry].Parent);
                for (var i = hit.Entry; i != scope; i = entries[i].Parent) output.Matches[i]++;
                output.Matches[scope]++;
            }

            output.HitFolders = output.hitFolders.Count;
            if (input.Flat)
            {
                output.Rows.Sort(byScore);
                if (output.Rows.Count > 0) output.Best = 0;
                return;
            }

            // Keep every hit and its folders up to the scope root. hitRow = hits index + 1, 0 = no hit; keptChildren counts each kept
            // entry once in its folder
            if (output.hitRow.Length < entries.Count)
            {
                output.hitRow = new int[entries.Count];
                output.kept = new bool[entries.Count];
                output.keptChildren = new int[entries.Count];
            }
            else
            {
                Array.Clear(output.hitRow, 0, entries.Count);
                Array.Clear(output.kept, 0, entries.Count);
                Array.Clear(output.keptChildren, 0, entries.Count);
            }

            var hitRow = output.hitRow;
            var kept = output.kept;
            var keptChildren = output.keptChildren;
            for (var k = 0; k < hits.Count; k++)
            {
                hitRow[hits[k].Entry] = k + 1;
                for (var i = hits[k].Entry; i != scope && !kept[i]; i = entries[i].Parent)
                {
                    kept[i] = true;
                    keptChildren[entries[i].Parent]++;
                }
            }

            // One pass in pre-order over the kept entries, skipping the rest by subtree. open holds the End of each row the next entry
            // can be inside, outermost first: its count is the depth
            var open = output.open;
            open.Clear();
            var end = entries[scope].End;
            var at = scope + 1;
            while (at < end)
            {
                if (!kept[at])
                {
                    at = entries[at].End;
                    continue;
                }

                while (open.Count > 0 && open[open.Count - 1] <= at) open.RemoveAt(open.Count - 1);

                // A folder chain: each folder that is no hit and holds exactly one kept entry, a folder, joins it
                var last = at;
                string label = null;
                while (entries[last].IsFolder && hitRow[last] == 0 && keptChildren[last] == 1)
                {
                    var child = last + 1;
                    while (!kept[child]) child = entries[child].End;
                    if (!entries[child].IsFolder) break;
                    label = (label ?? entries[last].Name) + " / " + entries[child].Name;
                    last = child;
                }

                var name = entries[last].Name;
                label = label ?? name;
                var hit = hitRow[last];
                if (hit > 0 && (output.Best < 0 || hits[hit - 1].Score > output.Rows[output.Best].Score)) output.Best = output.Rows.Count;
                output.Rows.Add(new MultiBrowserSearchRow
                {
                    Entry = last,
                    Depth = open.Count,
                    Label = label,
                    NameStart = label.Length - name.Length,
                    HighlightStart = hit > 0 ? hits[hit - 1].HighlightStart : 0,
                    HighlightCount = hit > 0 ? hits[hit - 1].HighlightCount : 0,
                    Score = hit > 0 ? hits[hit - 1].Score : -1
                });
                open.Add(entries[last].End);
                at = last + 1;
            }
        }

        /// <summary>
        /// Score of <paramref name="entry"/> for the input's <see cref="MultiBrowserSearchInput.Text"/>, higher is better, -1 = no match;
        /// adds the name's matched runs to <paramref name="highlights"/> (nothing on no match). Case-insensitive unless
        /// <see cref="MultiBrowserSearchInput.MatchCase"/>, which also leaves out Unity's fuzzy matcher; an empty query matches everything;
        /// within a tier a shorter name, then a shorter path ranks first. Without <see cref="MultiBrowserSearchInput.Fuzzy"/> the query is
        /// a substring of the name: exact, prefix, at a word start, elsewhere; with a '/' a substring of the path below Assets instead,
        /// ending inside the name before only in the folders. Quotes around it are dropped. With
        /// <see cref="MultiBrowserSearchInput.Fuzzy"/>, on the name with its extension: exact (with or
        /// without extension), prefix, word start, substring, initials (each query letter on a word start, in order), Unity's fuzzy
        /// matcher; each part before a last '/' a substring of a folder segment, each in a later one; in double quotes only the substring
        /// tiers, '/' a character
        /// </summary>
        public static int Score(in MultiBrowserSearchInput input, in MultiBrowserAssetCatalogue.Entry entry, List<MultiBrowserHighlight> highlights)
        {
            var query = input.Text;
            var path = entry.Path;
            var name = entry.Name;
            var comparison = input.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            var order = (255 - Math.Min(name.Length, 255)) << 10 | (1023 - Math.Min(path.Length, 1023));
            var qs = 0;
            var qe = query?.Length ?? 0;
            while (qs < qe && char.IsWhiteSpace(query[qs])) qs++;
            while (qe > qs && char.IsWhiteSpace(query[qe - 1])) qe--;
            if (qs == qe) return order;

            // The name part: between the quotes, else the query; with fuzzy the part after the last '/'. stem = the name without its
            // extension, a folder's name is all stem; nameEnd = where the name part may match up to: without fuzzy the stem, so "prefab"
            // does not hit every *.prefab
            var quoted = qe - qs >= 2 && query[qs] == '"' && query[qe - 1] == '"';
            var ns = quoted ? qs + 1 : qs;
            var ne = quoted ? qe - 1 : qe;
            var stem = entry.IsFolder ? -1 : name.LastIndexOf('.');
            if (stem <= 0) stem = name.Length;
            var nameEnd = input.Fuzzy ? name.Length : stem;

            // Fuzzy with '/': each part before the last '/' is a substring of a folder segment of the path, each in a later segment
            var slash = !input.Fuzzy || quoted ? -1 : query.LastIndexOf('/', qe - 1, qe - qs);
            if (slash >= 0)
            {
                ns = slash + 1;
                var folders = path.Length - name.Length;
                var segment = 0;
                for (var part = qs; part < slash;)
                {
                    var ps = part;
                    var pe = query.IndexOf('/', part, slash + 1 - part);
                    part = pe + 1;
                    while (ps < pe && char.IsWhiteSpace(query[ps])) ps++;
                    while (pe > ps && char.IsWhiteSpace(query[pe - 1])) pe--;
                    if (ps == pe) continue;

                    var found = false;
                    while (!found && segment < folders)
                    {
                        var segmentEnd = path.IndexOf('/', segment, folders - segment);
                        for (var p = segment; !found && p + pe - ps <= segmentEnd; p++)
                            found = string.Compare(path, p, query, ps, pe - ps, comparison) == 0;
                        segment = segmentEnd + 1;
                    }

                    if (!found) return -1;
                }

                while (ns < ne && char.IsWhiteSpace(query[ns])) ns++;
            }

            var length = ne - ns;
            if (length == 0) return order;

            // Without fuzzy, a '/': a substring of the path below Assets, up to nameEnd. The last occurrence ends latest, so it ends inside
            // the name when any does; the name's part of it is highlighted. The first-character check before the compare: 4.9 ms instead
            // of 7.9 over the 25k real paths (net8)
            if (!input.Fuzzy && query.IndexOf('/', ns, length) >= 0)
            {
                var nameStart = path.Length - name.Length;
                var textStart = Math.Min(path.Length, "Assets/".Length);
                var first = input.MatchCase ? query[ns] : char.ToUpperInvariant(query[ns]);
                for (var p = nameStart + nameEnd - length; p >= textStart; p--)
                {
                    if ((input.MatchCase ? path[p] : char.ToUpperInvariant(path[p])) != first) continue;
                    if (string.Compare(path, p, query, ns, length, comparison) != 0) continue;
                    if (p + length <= nameStart) return (int)Tier.PathInFolders << 20 | order;
                    var from = Math.Max(p, nameStart);
                    highlights.Add(new MultiBrowserHighlight { Start = from - nameStart, Length = p + length - from });
                    return (int)Tier.PathInName << 20 | order;
                }

                return -1;
            }

            // Exact, prefix, word start, substring: the first occurrence at a word start, else the first occurrence
            var tier = Tier.Any;
            var at = -1;
            for (var p = 0; p + length <= nameEnd; p++)
            {
                if (string.Compare(name, p, query, ns, length, comparison) != 0) continue;
                if (at < 0)
                {
                    at = p;
                    tier = Tier.Substring;
                }

                if (!IsWordStart(name, p)) continue;
                at = p;
                tier = p > 0 ? Tier.WordStart : length == name.Length || length == stem ? Tier.Exact : Tier.Prefix;
                break;
            }

            if (at >= 0)
            {
                highlights.Add(new MultiBrowserHighlight { Start = at, Length = length });
                return (int)tier << 20 | order;
            }

            if (!input.Fuzzy || quoted) return -1;

            // Initials: each query character on the next word start that has it
            var added = highlights.Count;
            var k = ns;
            for (var p = 0; p < name.Length && k < ne; p++)
            {
                if (!IsWordStart(name, p) || (input.MatchCase ? name[p] != query[k] : char.ToLowerInvariant(name[p]) != char.ToLowerInvariant(query[k]))) continue;
                AddCharacter(highlights, added, p);
                k++;
            }

            if (k == ne) return (int)Tier.Initials << 20 | order;
            highlights.RemoveRange(added, highlights.Count - added);

            // Unity's fuzzy matcher, for what the plain-text tiers miss; it has no case mode, so Match case leaves it out
            if (input.MatchCase) return -1;
            var pattern = ns == 0 && ne == query.Length ? query : query.Substring(ns, length);
            long fuzzyScore = 0;
            fuzzyMatches.Clear();
            if (!FuzzySearch.FuzzyMatch(pattern, name, ref fuzzyScore, fuzzyMatches)) return -1;

            // Unity's matcher can report a position twice ("turret" in ServiceAttributeRegistration_BuildTemplate: 16, 16): sorted and
            // each once, so the runs do not overlap
            fuzzyMatches.Sort();
            for (var m = 0; m < fuzzyMatches.Count; m++)
                if (m == 0 || fuzzyMatches[m] != fuzzyMatches[m - 1])
                    AddCharacter(highlights, added, fuzzyMatches[m]);
            return (int)Tier.UnityFuzzy << 20 | order;
        }

        /// <summary>
        /// The normal tree's chip filter, without a query: clears <paramref name="output"/> and fills its Matches over the whole catalogue,
        /// for the rows and the Places rail, and its Hits and HitFolders below the scope root, for the footer. Hidden third-party subtrees
        /// count nothing, unless the scope root is inside one (<see cref="HidesThirdParty"/>)
        /// </summary>
        public static void FilterTree(MultiBrowserAssetCatalogue catalogue, in MultiBrowserSearchInput input, MultiBrowserSearchOutput output)
        {
            output.Rows.Clear();
            output.Highlights.Clear();
            output.Best = -1;
            output.UsagesState = catalogue.UsagesState;
            output.UsagesProgress = catalogue.UsagesProgress;
            ReadChips(catalogue, input.Chips, out var kindChips, out output.UnusedOn, out var unused);
            var entries = catalogue.Entries;
            if (output.Matches.Length < entries.Count) output.Matches = new int[entries.Count];
            else Array.Clear(output.Matches, 0, entries.Count);

            // Back to front: an entry's subtree follows it in pre-order, so its count is complete when the entry is reached. A hidden
            // third-party subtree is cleared again and adds nothing to Assets
            var scope = catalogue.IndexOfPath.TryGetValue(input.ScopeRoot ?? "Assets", out var s) ? s : 0;
            var hideThirdParty = HidesThirdParty(catalogue, scope, input.HideThirdParty);
            var matches = output.Matches;
            for (var i = entries.Count - 1; i > 0; i--)
            {
                var e = entries[i];
                if (hideThirdParty && IsThirdParty(e))
                {
                    Array.Clear(matches, i, e.End - i);
                    continue;
                }

                if (!e.IsFolder && PassesChips(catalogue, i, input.Chips, kindChips, unused)) matches[i]++;
                matches[e.Parent] += matches[i];
            }

            output.Hits = 0;
            output.hitFolders.Clear();
            for (var i = scope + 1; i < entries[scope].End; i++)
            {
                if (entries[i].IsFolder || matches[i] == 0) continue;
                output.Hits++;
                output.hitFolders.Add(entries[i].Parent);
            }

            output.HitFolders = output.hitFolders.Count;
        }

        /// <summary>
        /// Adds the Places rail's rows: <paramref name="pinned"/>, then <paramref name="recent"/>, one per path the catalogue has; with
        /// the normal tree's chip filter (<see cref="FilterTree"/>'s output, null = none) only the folders and the files that pass
        /// </summary>
        public static void AddRailRows(MultiBrowserAssetCatalogue catalogue, List<string> pinned, List<string> recent, string zoomRoot,
            MultiBrowserSearchOutput filter, List<MultiBrowserRailRow> rows)
        {
            var entries = catalogue.Entries;
            var zoomCut = zoomRoot.LastIndexOf('/') + 1;
            for (var s = 0; s < 2; s++)
                foreach (var path in s == 0 ? pinned : recent)
                {
                    if (!catalogue.IndexOfPath.TryGetValue(path, out var i) || filter != null && !entries[i].IsFolder && filter.Matches[i] == 0) continue;
                    var folder = entries[i].Parent >= 0 ? entries[entries[i].Parent].Path : "";
                    rows.Add(new MultiBrowserRailRow
                    {
                        Section = s == 0 ? MultiBrowserSections.Pinned : MultiBrowserSections.Recent, Entry = i,
                        Folder = MultiBrowserPaths.IsOrInside(folder, zoomRoot) ? folder.Substring(zoomCut) : folder
                    });
                }
        }

        /// <summary>
        /// Adds the folders below <paramref name="root"/> in tree order (pre-order, folders by name), hidden third-party subtrees left
        /// out: the bottom dock's Folders pane
        /// </summary>
        public static void AddFolders(MultiBrowserAssetCatalogue catalogue, int root, bool hideThirdParty, List<int> into)
        {
            var entries = catalogue.Entries;
            for (var i = root + 1; i < entries[root].End; i++)
            {
                var e = entries[i];
                if (!e.IsFolder || hideThirdParty && IsThirdParty(e)) i = e.End - 1;
                else into.Add(i);
            }
        }

        /// <summary>
        /// Adds the entries directly in <paramref name="folder"/> in tree order (folders first, by name), hidden third-party subtrees
        /// left out; with the normal tree's chip filter (<see cref="FilterTree"/>'s output, null = none) only the files that pass and
        /// the folders with one below them: the IMGUI tree's rows, the UI Toolkit List view
        /// </summary>
        public static void AddChildren(MultiBrowserAssetCatalogue catalogue, int folder, bool hideThirdParty, MultiBrowserSearchOutput filter, List<int> into)
        {
            var entries = catalogue.Entries;
            for (var i = folder + 1; i < entries[folder].End; i = entries[i].End)
                if (!(hideThirdParty && IsThirdParty(entries[i])) && (filter == null || filter.Matches[i] > 0))
                    into.Add(i);
        }

        /// <summary>
        /// The filter badges' counts: clears <paramref name="counts"/> and fills it with the files below the scope root (Hide
        /// third-party honoured) that the text matches, per chip of the catalogue the ones that chip alone shows (an Unused chip that is
        /// on narrows every chip), and the ones the chips that are on show. Flat is not read
        /// </summary>
        public static void CountChips(MultiBrowserAssetCatalogue catalogue, in MultiBrowserSearchInput input, MultiBrowserChipCounts counts)
        {
            var chips = catalogue.Chips;
            counts.PerChip.Clear();
            for (var c = 0; c < chips.Count; c++) counts.PerChip.Add(0);
            counts.Files = 0;
            counts.FilesShown = 0;
            ReadChips(catalogue, input.Chips, out var kindChips, out _, out var unused);
            var ready = catalogue.UsagesState == MultiBrowserAssetUsagesCache.State.Ready;
            var entries = catalogue.Entries;
            var scope = catalogue.IndexOfPath.TryGetValue(input.ScopeRoot ?? "Assets", out var s) ? s : 0;
            var end = entries[scope].End;
            var i = scope + 1;
            while (i < end)
            {
                var e = entries[i];
                if (input.HideThirdParty && IsThirdParty(e))
                {
                    i = e.End;
                    continue;
                }

                var entry = i++;
                if (e.IsFolder) continue;
                counts.highlights.Clear();
                if (Score(input, e, counts.highlights) < 0) continue;
                counts.Files++;
                var isUnused = ready && catalogue.IsUnused(entry);
                if (PassesChips(catalogue, entry, input.Chips, kindChips, unused)) counts.FilesShown++;
                for (var c = 0; c < chips.Count; c++)
                    if (chips[c].Unused ? isUnused : (!unused || isUnused) && InChip(e, chips[c]))
                        counts.PerChip[c]++;
            }
        }

        /// <summary>
        /// What the chips that are on ask: whether a kind chip limits, whether the Unused chip is on (<paramref name="unusedOn"/>) and
        /// whether it limits, which it does only with a Ready usages cache
        /// </summary>
        private static void ReadChips(MultiBrowserAssetCatalogue catalogue, List<MultiBrowserChip> chips, out bool kindChips, out bool unusedOn, out bool unused)
        {
            unusedOn = false;
            kindChips = false;
            if (chips != null)
                foreach (var chip in chips)
                {
                    if (chip.Unused) unusedOn = true;
                    else kindChips = true;
                }

            unused = unusedOn && catalogue.UsagesState == MultiBrowserAssetUsagesCache.State.Ready;
        }

        /// <summary>
        /// <paramref name="entry"/> passes the chips: unused when <paramref name="unused"/>, and in one of the kind chips when
        /// <paramref name="kindChips"/>
        /// </summary>
        private static bool PassesChips(MultiBrowserAssetCatalogue catalogue, int entry, List<MultiBrowserChip> chips, bool kindChips, bool unused)
        {
            if (unused && !catalogue.IsUnused(entry)) return false;
            if (!kindChips) return true;
            var e = catalogue.Entries[entry];
            foreach (var p in chips)
                if (!p.Unused && InChip(e, p))
                    return true;
            return false;
        }

        /// <summary>
        /// <paramref name="e"/> is one of the kind chip's kinds, below its path prefix
        /// </summary>
        private static bool InChip(in MultiBrowserAssetCatalogue.Entry e, in MultiBrowserChip chip) =>
            (chip.Kinds == MultiBrowserKindMask.None || (chip.Kinds & (MultiBrowserKindMask)(1 << (int)e.Kind)) != 0) &&
            (string.IsNullOrEmpty(chip.PathPrefix) || e.Path.StartsWith(chip.PathPrefix, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Adds the hits below the scope root that pass the chips, a row each (depth 0, label = name), in catalogue order
        /// </summary>
        private static void FindHits(MultiBrowserAssetCatalogue catalogue, in MultiBrowserSearchInput input, MultiBrowserSearchOutput output,
            List<MultiBrowserSearchRow> into)
        {
            ReadChips(catalogue, input.Chips, out var kindChips, out output.UnusedOn, out var unused);
            var entries = catalogue.Entries;
            var scope = catalogue.IndexOfPath.TryGetValue(input.ScopeRoot ?? "Assets", out var s) ? s : 0;
            var end = entries[scope].End;
            var i = scope + 1;
            while (i < end)
            {
                var e = entries[i];
                if (input.HideThirdParty && IsThirdParty(e))
                {
                    i = e.End;
                    continue;
                }

                var entry = i++;
                if (!PassesChips(catalogue, entry, input.Chips, kindChips, unused)) continue;
                var highlightStart = output.Highlights.Count;
                var score = Score(input, e, output.Highlights);
                if (score < 0) continue;
                into.Add(new MultiBrowserSearchRow
                    { Entry = entry, Label = e.Name, HighlightStart = highlightStart, HighlightCount = output.Highlights.Count - highlightStart, Score = score });
            }
        }

        /// <summary>
        /// Adds character <paramref name="at"/> of a name, joining the last run when it ends there and was added from
        /// <paramref name="first"/> on
        /// </summary>
        private static void AddCharacter(List<MultiBrowserHighlight> highlights, int first, int at)
        {
            var last = highlights.Count - 1;
            if (last >= first && highlights[last].Start + highlights[last].Length == at)
            {
                var run = highlights[last];
                run.Length++;
                highlights[last] = run;
                return;
            }

            highlights.Add(new MultiBrowserHighlight { Start = at, Length = 1 });
        }

        /// <summary>
        /// The first character, one after '_', '-', '.' or ' ', and a capital after a letter: each capital of a run counts, so "pbt" finds
        /// the start of PBTest
        /// </summary>
        private static bool IsWordStart(string name, int i)
        {
            if (i == 0) return true;
            var prev = name[i - 1];
            return prev == '_' || prev == '-' || prev == '.' || prev == ' ' || (char.IsUpper(name[i]) && char.IsLetter(prev));
        }
    }
}
