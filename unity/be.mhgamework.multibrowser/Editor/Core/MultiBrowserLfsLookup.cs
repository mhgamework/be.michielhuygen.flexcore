using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MHGameWork.MultiBrowser
{
    public enum MultiBrowserLfsState : byte
    {
        Pending,
        Yes,
        No,

        /// <summary>
        /// git is missing, the project is no repository, or git failed or timed out
        /// </summary>
        Unknown
    }

    /// <summary>
    /// The LFS answers for a list of files, a folder's count
    /// </summary>
    public struct MultiBrowserLfsCount
    {
        /// <summary>
        /// Files git stores in LFS, among the answered ones
        /// </summary>
        public int Lfs;

        /// <summary>
        /// Files still waiting for git
        /// </summary>
        public int Pending;

        /// <summary>
        /// Files git gave no answer for
        /// </summary>
        public int Unknown;
    }

    /// <summary>
    /// One .gitattributes line that sets or unsets the filter attribute
    /// </summary>
    public struct MultiBrowserLfsRule
    {
        /// <summary>
        /// The pattern as written in the file, the chip's label
        /// </summary>
        public string Pattern;

        public Regex Regex;

        /// <summary>
        /// The pattern has no '/': it matches the file name in any folder; with one it matches the path from the repository root
        /// </summary>
        public bool NameOnly;

        /// <summary>
        /// The line sets <c>filter=lfs</c>; false for another filter or an unset one
        /// </summary>
        public bool Lfs;
    }

    /// <summary>
    /// Whether git stores a file in LFS: asked paths queue up and go to one <c>git check-attr -z --stdin filter</c> per batch on a
    /// pool thread, so the pane never waits; cached until the project changes. Also names the .gitattributes rule for the label
    /// </summary>
    public sealed class MultiBrowserLfsLookup
    {
        /// <summary>
        /// Per batch; git answers 4096 paths of this repository in about 60 ms
        /// </summary>
        private const int TimeoutMs = 3000;

        private const int MaxBatch = 4096;

        /// <summary>
        /// Paths sent to git together, and the check that answers them: null on success, else why git failed
        /// </summary>
        private struct Batch
        {
            public List<string> Paths;

            /// <summary>
            /// Written by the check's thread, read once the check completed
            /// </summary>
            public Dictionary<string, MultiBrowserLfsState> Answers;

            public Task<string> Check;
        }

        /// <summary>
        /// Counts landed batches and clears: a window that showed an older one rebuilds its pane's chips
        /// </summary>
        public int Version;

        /// <summary>
        /// The folder holding Assets, git's working directory; paths are relative to it
        /// </summary>
        private readonly string projectRoot;

        private readonly Dictionary<string, MultiBrowserLfsState> states = new Dictionary<string, MultiBrowserLfsState>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Pending paths not sent to git yet, in asking order
        /// </summary>
        private readonly List<string> queued = new List<string>();

        /// <summary>
        /// The batch git answers now; Check is null when none runs
        /// </summary>
        private Batch running;

        /// <summary>
        /// Why git failed, null while it works; until the next Clear no batch starts and every new path is Unknown
        /// </summary>
        private string failure;

        /// <summary>
        /// The repository root's .gitattributes filter lines in file order, read on the first Rule call
        /// </summary>
        private List<MultiBrowserLfsRule> rules;

        /// <summary>
        /// The project folder's path inside the repository, "" or "Game/" ('/' at the end)
        /// </summary>
        private string repositoryPrefix;

        public MultiBrowserLfsLookup()
        {
            projectRoot = Path.GetDirectoryName(Application.dataPath);
        }

        /// <summary>
        /// The cached state; a miss queues the path and is Pending until a <see cref="Poll"/> after its batch ends
        /// </summary>
        public MultiBrowserLfsState Get(string path)
        {
            if (states.TryGetValue(path, out var state)) return state;
            state = failure == null ? MultiBrowserLfsState.Pending : MultiBrowserLfsState.Unknown;
            states.Add(path, state);
            if (failure == null) queued.Add(path);
            return state;
        }

        /// <summary>
        /// Counts the LFS files among <paramref name="files"/> (a folder's files from the catalogue, "Assets/..."); unanswered ones
        /// queue like <see cref="Get"/>, ask again after <see cref="Version"/> changes
        /// </summary>
        public MultiBrowserLfsCount CountInFolder(IReadOnlyList<string> files)
        {
            var count = new MultiBrowserLfsCount();
            for (var i = 0; i < files.Count; i++)
            {
                switch (Get(files[i]))
                {
                    case MultiBrowserLfsState.Yes: count.Lfs++; break;
                    case MultiBrowserLfsState.Pending: count.Pending++; break;
                    case MultiBrowserLfsState.Unknown: count.Unknown++; break;
                }
            }

            return count;
        }

        /// <summary>
        /// The .gitattributes pattern that makes <paramref name="path"/> LFS, for the chip's label: the last filter line matching it,
        /// null when that line is not <c>filter=lfs</c> or none matches. Only the repository root's .gitattributes is read; git's
        /// answer (<see cref="Get"/>) stays the truth for yes / no
        /// </summary>
        public string Rule(string path)
        {
            if (rules == null)
            {
                // The repository root holds .git: a folder in the main checkout, a file in a linked worktree
                rules = new List<MultiBrowserLfsRule>();
                var root = projectRoot;
                while (root != null && !Directory.Exists(Path.Combine(root, ".git")) && !File.Exists(Path.Combine(root, ".git"))) root = Path.GetDirectoryName(root);
                repositoryPrefix = root == null || root.Length >= projectRoot.Length ? "" : projectRoot.Substring(root.Length + 1).Replace('\\', '/') + "/";
                var attributes = root == null ? null : Path.Combine(root, ".gitattributes");
                if (attributes != null && File.Exists(attributes)) ParseGitAttributes(File.ReadAllText(attributes, Encoding.UTF8), rules);
            }

            return FindRule(rules, repositoryPrefix + path);
        }

        /// <summary>
        /// Takes over the batch that ended and sends the next queued paths to git. Main thread, every editor update (the controller's)
        /// </summary>
        public void Poll()
        {
            // The batch that ended: its answers, or Unknown for all of it and everything queued when git failed
            if (running.Check != null && running.Check.IsCompleted)
            {
                var batch = running;
                running = default;
                var batchFailure = batch.Check.Result;
                var unanswered = 0;
                foreach (var path in batch.Paths)
                {
                    if (batchFailure == null && batch.Answers.TryGetValue(path, out var answer))
                    {
                        states[path] = answer;
                        continue;
                    }

                    states[path] = MultiBrowserLfsState.Unknown;
                    unanswered++;
                }

                if (batchFailure != null)
                {
                    failure = batchFailure;
                    foreach (var path in queued) states[path] = MultiBrowserLfsState.Unknown;
                    queued.Clear();
                    Debug.LogWarning($"Project browser: git check-attr failed in {projectRoot}, LFS shows unknown until the project changes: {failure}");
                }
                else if (unanswered > 0) Debug.LogError($"Project browser: git check-attr gave no answer for {unanswered} of {batch.Paths.Count} paths, first {batch.Paths[0]}");

                Version++;
            }

            // The next batch, one at a time
            if (running.Check != null || queued.Count == 0) return;
            var paths = queued.GetRange(0, Math.Min(queued.Count, MaxBatch));
            queued.RemoveRange(0, paths.Count);
            var answers = new Dictionary<string, MultiBrowserLfsState>(StringComparer.OrdinalIgnoreCase);
            var workingDirectory = projectRoot;
            running = new Batch
            {
                Paths = paths,
                Answers = answers,
                Check = Task.Run(() =>
                {
                    try
                    {
                        var info = new ProcessStartInfo("git", "check-attr -z --stdin filter")
                        {
                            WorkingDirectory = workingDirectory, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8,
                            StandardErrorEncoding = Encoding.UTF8
                        };
                        using var git = Process.Start(info);

                        // Read and write at once: a large batch fills git's output pipe before its input ends. The write runs on
                        // its own task so a git that stops reading cannot hold this thread past the timeout
                        var output = git.StandardOutput.ReadToEndAsync();
                        var errors = git.StandardError.ReadToEndAsync();
                        var input = new StringBuilder();
                        foreach (var path in paths) input.Append(path).Append('\0');
                        var bytes = new UTF8Encoding(false).GetBytes(input.ToString());
                        Task.Run(() =>
                        {
                            try
                            {
                                git.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                                git.StandardInput.Close();
                            }
                            catch (Exception)
                            {
                                // git was killed on the timeout or exited early; the wait below reports it
                            }
                        });

                        if (!git.WaitForExit(TimeoutMs) || !output.Wait(TimeoutMs))
                        {
                            try
                            {
                                git.Kill();
                            }
                            catch (Exception)
                            {
                                // It exited in the meantime
                            }

                            return $"no answer within {TimeoutMs} ms for {paths.Count} paths";
                        }

                        if (git.ExitCode != 0) return $"exit code {git.ExitCode}: {errors.Result.Trim()}";
                        ParseCheckAttr(output.Result, answers);
                        return null;
                    }
                    catch (Exception e)
                    {
                        // No git on the PATH
                        return e.Message;
                    }
                })
            };
        }

        /// <summary>
        /// On a project change: answers, queued paths and a git failure are dropped, a running batch's answers are ignored; paths are
        /// checked again on the next Get
        /// </summary>
        public void Clear()
        {
            states.Clear();
            queued.Clear();
            running = default;
            failure = null;
            rules = null;
            Version++;
        }

        /// <summary>
        /// Reads <c>git check-attr -z filter</c> output (path, attribute, value, each NUL-terminated) into
        /// <paramref name="into"/>: Yes for <c>lfs</c>, No for unspecified, unset, set or another filter
        /// </summary>
        public static void ParseCheckAttr(string output, Dictionary<string, MultiBrowserLfsState> into)
        {
            var parts = output.Split('\0');
            for (var i = 0; i + 2 < parts.Length; i += 3) into[parts[i]] = parts[i + 2] == "lfs" ? MultiBrowserLfsState.Yes : MultiBrowserLfsState.No;
        }

        /// <summary>
        /// Adds the lines of a .gitattributes text that set or unset the filter attribute to <paramref name="into"/>, in file order
        /// </summary>
        public static void ParseGitAttributes(string text, List<MultiBrowserLfsRule> into)
        {
            foreach (var rawLine in text.Split('\n'))
            {
                // A pattern, quoted when it holds spaces, then its attributes; [attr] lines define macros
                var line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#' || line.StartsWith("[attr]", StringComparison.Ordinal)) continue;
                string pattern;
                int rest;
                if (line[0] == '"')
                {
                    var close = line.IndexOf('"', 1);
                    if (close < 0) continue;
                    pattern = line.Substring(1, close - 1).Replace("\\\"", "\"").Replace("\\\\", "\\");
                    rest = close + 1;
                }
                else
                {
                    rest = line.IndexOfAny(new[] { ' ', '\t' });
                    if (rest < 0) continue;
                    pattern = line.Substring(0, rest);
                }

                // A pattern ending in '/' matches folders only, never a file in attributes
                if (pattern.EndsWith("/", StringComparison.Ordinal)) continue;
                bool? lfs = null;
                foreach (var attribute in line.Substring(rest).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                    if (attribute.StartsWith("filter=", StringComparison.Ordinal) || attribute == "-filter" || attribute == "!filter" || attribute == "filter")
                        lfs = attribute == "filter=lfs";
                if (lfs == null) continue;

                // Glob to regex: '*' and '?' stay inside a segment, "**/" any folders, [..] a class, '\' escapes. Git on Windows
                // matches without case (core.ignorecase)
                var glob = pattern.TrimStart('/');
                var regex = new StringBuilder("^");
                for (var i = 0; i < glob.Length; i++)
                {
                    var c = glob[i];
                    if (c == '*' && i + 1 < glob.Length && glob[i + 1] == '*')
                    {
                        var slashAfter = i + 2 < glob.Length && glob[i + 2] == '/';
                        regex.Append(slashAfter ? "(?:.*/)?" : ".*");
                        i += slashAfter ? 2 : 1;
                    }
                    else if (c == '*') regex.Append("[^/]*");
                    else if (c == '?') regex.Append("[^/]");
                    else if (c == '\\' && i + 1 < glob.Length) regex.Append(Regex.Escape(glob[++i].ToString()));
                    else if (c == '[' && glob.IndexOf(']', i + 1) > i + 1)
                    {
                        var end = glob.IndexOf(']', i + 1);
                        var set = glob.Substring(i + 1, end - i - 1);
                        regex.Append('[').Append(set[0] == '!' ? "^" + set.Substring(1) : set).Append(']');
                        i = end;
                    }
                    else regex.Append(Regex.Escape(c.ToString()));
                }

                into.Add(new MultiBrowserLfsRule
                {
                    Pattern = pattern,
                    Regex = new Regex(regex.Append('$').ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
                    NameOnly = pattern.IndexOf('/') < 0,
                    Lfs = lfs.Value
                });
            }
        }

        /// <summary>
        /// The pattern of the last rule matching <paramref name="repositoryPath"/> (relative to the repository root) when it sets
        /// <c>filter=lfs</c>; null when it does not or none matches
        /// </summary>
        public static string FindRule(IReadOnlyList<MultiBrowserLfsRule> rules, string repositoryPath)
        {
            var name = repositoryPath.Substring(repositoryPath.LastIndexOf('/') + 1);
            for (var r = rules.Count - 1; r >= 0; r--)
                if (rules[r].Regex.IsMatch(rules[r].NameOnly ? name : repositoryPath))
                    return rules[r].Lfs ? rules[r].Pattern : null;
            return null;
        }
    }
}
