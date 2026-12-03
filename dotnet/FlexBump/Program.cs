using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

// Release FlexCore from origin/master: bump "version" in every unity/*/package.json, commit "Release vX.Y.Z",
// tag vX.Y.Z (annotated) and push commit + tag to origin/master in one atomic push.
// Works in a temporary detached worktree of origin/master, so the checkout you run it from (its branch, its
// uncommitted or unpushed work) is never touched and never released. Pull afterwards to see the release commit.
const string usage = @"Usage: dotnet run --project dotnet/FlexBump -- <patch|minor> [options]
  patch                 0.x.y -> 0.x.(y+1)
  minor                 0.x.y -> 0.(x+1).0
Options:
  --message <text>      one-line summary: commit body and tag subject (""FlexCore vX.Y.Z: <text>"")
  --dry-run             show the new version, files and messages; commit, tag and push nothing
  --remote <name>       default origin
  --branch <name>       default master
  --repo <folder>       the flexcore repo; default: the repo this tool's source is in";

string part = null, message = null, remote = "origin", branch = "master", repo = null;
var dryRun = false;
for (var i = 0; i < args.Length; i++)
{
    string Next() => i + 1 < args.Length ? args[++i] : throw new FormatException($"{args[i]} needs a value\n\n{usage}");
    switch (args[i])
    {
        case "patch" or "minor" when part == null: part = args[i]; break;
        case "--message": message = Next(); break;
        case "--dry-run": dryRun = true; break;
        case "--remote": remote = Next(); break;
        case "--branch": branch = Next(); break;
        case "--repo": repo = Next(); break;
        default:
            Console.Error.WriteLine(usage);
            return 2;
    }
}
if (part == null)
{
    Console.Error.WriteLine(usage);
    return 2;
}
repo ??= Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", ".."));

string worktree = null;
string createdTag = null;
try
{
    Git(repo, "fetch", "--tags", "--force", remote, branch);
    var head = Git(repo, "rev-parse", $"{remote}/{branch}");

    worktree = Path.Combine(Path.GetTempPath(), "flexbump-" + Guid.NewGuid().ToString("N")[..8]);
    Git(repo, "worktree", "add", "--detach", worktree, head);

    // Current version: every package.json must agree; the release tag for it must exist and be behind head.
    var packages = Directory.GetDirectories(Path.Combine(worktree, "unity"))
        .Select(d => Path.Combine(d, "package.json")).Where(File.Exists).OrderBy(p => p, StringComparer.Ordinal).ToList();
    if (packages.Count == 0) throw new InvalidOperationException($"no unity/*/package.json in {remote}/{branch}");
    var versionRegex = new Regex(@"(""version""\s*:\s*"")(\d+)\.(\d+)\.(\d+)("")");
    var versions = packages.ToDictionary(p => p, p =>
    {
        var m = versionRegex.Match(File.ReadAllText(p));
        if (!m.Success) throw new InvalidOperationException($"no \"version\": \"x.y.z\" in {Rel(p)}");
        return (Major: int.Parse(m.Groups[2].Value), Minor: int.Parse(m.Groups[3].Value), Patch: int.Parse(m.Groups[4].Value));
    });
    var current = versions.Values.First();
    if (versions.Values.Any(v => v != current))
        throw new InvalidOperationException("package.json versions differ:\n" + string.Join("\n", versions.Select(p => $"  {Rel(p.Key)}: {Str(p.Value)}")));

    var currentTag = "v" + Str(current);
    var tags = Git(worktree, "tag", "-l", "v*").Split('\n', StringSplitOptions.RemoveEmptyEntries);
    if (!tags.Contains(currentTag))
        throw new InvalidOperationException($"package.json says {Str(current)} but there is no tag {currentTag}: tag that release first, or fix the versions");
    var changes = Git(worktree, "log", "--no-merges", "--format=- %s", $"{currentTag}..HEAD");
    if (changes.Length == 0)
        throw new InvalidOperationException($"nothing to release: {remote}/{branch} is at {currentTag}");

    var next = part == "minor" ? (current.Major, current.Minor + 1, 0) : (current.Major, current.Minor, current.Patch + 1);
    var nextTag = "v" + Str(next);
    if (tags.Contains(nextTag)) throw new InvalidOperationException($"tag {nextTag} already exists");

    foreach (var p in packages)
    {
        var text = File.ReadAllText(p);
        File.WriteAllText(p, versionRegex.Replace(text, m => m.Groups[1].Value + Str(next) + m.Groups[5].Value, 1));
    }

    var summary = string.IsNullOrWhiteSpace(message) ? "" : message.Trim();
    var commitMessage = $"Release {nextTag}\n\n" + (summary.Length > 0 ? summary + "\n\n" : "") + $"Changes since {currentTag}:\n{changes}\n";
    var tagMessage = $"FlexCore {nextTag}" + (summary.Length > 0 ? ": " + summary : "") + $"\n\nChanges since {currentTag}:\n{changes}\n";

    Console.WriteLine($"{remote}/{branch} {head[..7]}: {currentTag} -> {nextTag} ({part})");
    foreach (var p in packages) Console.WriteLine($"  {Rel(p)}");
    Console.WriteLine($"\n--- commit ---\n{commitMessage}");

    if (dryRun)
    {
        Console.WriteLine("Dry run: nothing committed, tagged or pushed.");
        return 0;
    }

    var messageFile = Path.Combine(worktree, ".git-flexbump-msg");
    File.WriteAllText(messageFile, commitMessage);
    Git(worktree, new[] { "add", "--" }.Concat(packages).ToArray());
    Git(worktree, "commit", "--quiet", "-F", messageFile);
    File.WriteAllText(messageFile, tagMessage);
    Git(worktree, "tag", "-a", nextTag, "-F", messageFile);
    createdTag = nextTag;
    File.Delete(messageFile);

    // Atomic: commit and tag land together or not at all. Rejected when origin/master moved since the fetch: run again.
    Git(worktree, "push", "--atomic", remote, $"HEAD:refs/heads/{branch}", $"refs/tags/{nextTag}");
    createdTag = null;

    var released = Git(worktree, "rev-parse", "HEAD");
    Console.WriteLine($"Pushed {nextTag} ({released[..7]}) to {remote}/{branch}.");
    Console.WriteLine($"To upgrade a game: #{currentTag} -> #{nextTag} in its Packages/manifest.json. Pull here to get the release commit.");
    return 0;
}
catch (Exception e) when (e is InvalidOperationException || e is FormatException || e is IOException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
finally
{
    if (createdTag != null) TryGit(repo, "tag", "-d", createdTag);
    if (worktree != null) TryGit(repo, "worktree", "remove", "--force", worktree);
}

string Rel(string path) => worktree == null ? path : Path.GetRelativePath(worktree, path).Replace('\\', '/');

static string Str((int Major, int Minor, int Patch) v) => $"{v.Major}.{v.Minor}.{v.Patch}";

static string ThisFile([CallerFilePath] string path = "") => path;

static string Git(string cwd, params string[] gitArgs)
{
    var (code, output, error) = RunGit(cwd, gitArgs);
    if (code != 0) throw new InvalidOperationException($"git {string.Join(" ", gitArgs)} failed ({code}):\n{error}{output}".TrimEnd());
    return output.TrimEnd();
}

static void TryGit(string cwd, params string[] gitArgs)
{
    var (code, output, error) = RunGit(cwd, gitArgs);
    if (code != 0) Console.Error.WriteLine($"git {string.Join(" ", gitArgs)} failed ({code}): {error}{output}".TrimEnd());
}

static (int Code, string Output, string Error) RunGit(string cwd, IEnumerable<string> gitArgs)
{
    var info = new ProcessStartInfo("git") { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    foreach (var a in gitArgs) info.ArgumentList.Add(a);
    using var process = Process.Start(info)!;
    var error = process.StandardError.ReadToEndAsync();
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return (process.ExitCode, output.Replace("\r\n", "\n"), error.Result.Replace("\r\n", "\n"));
}
