using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace FlexCore.Editor
{
    /// <summary>One package of a project's manifest.json, as the switcher sees it.</summary>
    public struct LocalPackageRow
    {
        public string Name;
        public string Pinned;          // the manifest.json value: a git URL, a version, a file: path
        public bool IsLocal;           // Packages/<Name> is a junction
        public string LocalTarget;     // where that junction points, when local
        public string CheckoutFolder;  // the folder with this package.json in a registered checkout, null when none has it
    }

    /// <summary>
    /// Switches packages of a Unity project between the version pinned in Packages/manifest.json and a local checkout.
    /// A folder in Packages/&lt;name&gt; overrides the manifest entry with the same name, so "local" is a junction there
    /// and "pinned" is no junction: the junction is the only state. The one thing stored is this machine's list of
    /// checkout folders (CheckoutsPath). No UnityEditor references: the Unity window and dotnet/FlexLocalPackages
    /// (for agents and scripts) both compile this file.
    /// </summary>
    public static class LocalPackageSwitch
    {
        public const string LockFile = "Packages/packages-lock.json";

        public static string CheckoutsPath() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlexCore", "local-checkouts.json");

        // ---- Checkouts: the per-machine list of folders to look for packages in ----

        public static List<string> LoadCheckouts()
        {
            var result = new List<string>();
            var path = CheckoutsPath();
            if (!File.Exists(path)) return result;
            if (Json.Parse(File.ReadAllText(path)) is Dictionary<string, object> root &&
                root.TryGetValue("checkouts", out var list) && list is List<object> items)
            {
                foreach (var item in items)
                    if (item is string folder) result.Add(folder);
            }
            return result;
        }

        public static void AddCheckout(string folder)
        {
            folder = Path.GetFullPath(folder).TrimEnd('\\', '/');
            if (!Directory.Exists(folder)) throw new InvalidOperationException($"{folder} does not exist");
            var checkouts = LoadCheckouts();
            if (checkouts.Exists(c => SamePath(c, folder))) return;
            checkouts.Add(folder);
            SaveCheckouts(checkouts);
        }

        public static void RemoveCheckout(string folder)
        {
            var checkouts = LoadCheckouts();
            checkouts.RemoveAll(c => SamePath(c, folder));
            SaveCheckouts(checkouts);
        }

        static void SaveCheckouts(List<string> checkouts)
        {
            var path = CheckoutsPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var sb = new StringBuilder("{\n  \"checkouts\": [");
            for (var i = 0; i < checkouts.Count; i++)
                sb.Append(i == 0 ? "\n    " : ",\n    ").Append(Json.Quote(checkouts[i]));
            sb.Append(checkouts.Count == 0 ? "]\n}\n" : "\n  ]\n}\n");
            File.WriteAllText(path, sb.ToString());
        }

        /// <summary>
        /// Package name -> folder, for every package.json under the checkouts (first checkout wins). Skips folders Unity
        /// and .NET builds don't hold packages in, and doesn't look inside a package.
        /// </summary>
        public static Dictionary<string, string> ScanCheckouts(List<string> checkouts)
        {
            const int maxDepth = 4;
            var packages = new Dictionary<string, string>();
            foreach (var checkout in checkouts)
            {
                if (!Directory.Exists(checkout)) continue;
                var stack = new Stack<(string Dir, int Depth)>();
                stack.Push((checkout, 0));
                while (stack.Count > 0)
                {
                    var (dir, depth) = stack.Pop();
                    var packageJson = Path.Combine(dir, "package.json");
                    if (File.Exists(packageJson))
                    {
                        if (Json.Parse(File.ReadAllText(packageJson)) is Dictionary<string, object> p &&
                            p.TryGetValue("name", out var name) && name is string n && !packages.ContainsKey(n))
                            packages[n] = dir;
                        continue;
                    }
                    if (depth == maxDepth) continue;
                    foreach (var sub in Directory.GetDirectories(dir))
                    {
                        var leaf = Path.GetFileName(sub);
                        if (leaf.StartsWith(".") || leaf.EndsWith("~") || leaf is "node_modules" or "Library" or "obj" or "bin" or "Temp" or "Logs")
                            continue;
                        stack.Push((sub, depth + 1));
                    }
                }
            }
            return packages;
        }

        // ---- A project's packages ----

        public static List<LocalPackageRow> List(string project)
        {
            var found = ScanCheckouts(LoadCheckouts());
            var rows = new List<LocalPackageRow>();
            foreach (var (name, pinned) in ManifestDependencies(project))
            {
                var link = LinkPath(project, name);
                var isLocal = IsJunction(link);
                rows.Add(new LocalPackageRow
                {
                    Name = name,
                    Pinned = pinned,
                    IsLocal = isLocal,
                    LocalTarget = isLocal ? JunctionTarget(link) : null,
                    CheckoutFolder = found.TryGetValue(name, out var folder) ? folder : null,
                });
            }
            return rows;
        }

        /// <summary>Junctions the package's checkout folder into Packages/, with its ignore line in Packages/.gitignore.</summary>
        public static void Link(string project, string package)
        {
            if (!ManifestDependencies(project).Exists(d => d.Name == package))
                throw new InvalidOperationException($"{package} is not in {project}/Packages/manifest.json");
            if (!ScanCheckouts(LoadCheckouts()).TryGetValue(package, out var folder))
                throw new InvalidOperationException($"No registered checkout has {package}. Add the folder that holds it first.");

            var link = LinkPath(project, package);
            if (IsJunction(link)) Unlink(project, package);
            else if (GetFileAttributesW(link) != invalidAttributes)
                throw new InvalidOperationException($"{link} is a real folder or file on disk, not a junction. Move it away first.");

            // The junction must never be committed: its own line in Packages/.gitignore, a visible change committed
            // once. Always this line, not "unless git check-ignore says ignored": check-ignore on a folder path that
            // doesn't exist yet also matches a whitespace-only .gitignore line that git status ignores.
            var gitignore = Path.Combine(project, "Packages", ".gitignore");
            var ignoreLine = $"/{package}/";
            var existing = File.Exists(gitignore) ? File.ReadAllText(gitignore) : "";
            if (Array.IndexOf(existing.Replace("\r", "").Split('\n'), ignoreLine) < 0)
            {
                var separator = existing.Length == 0 || existing.EndsWith("\n") ? "" : "\n";
                File.AppendAllText(gitignore, $"{separator}# Added by FlexCore Local Packages: local checkout junction, never committed\n{ignoreLine}\n");
            }

            var mklink = Run("cmd.exe", $"/c mklink /J \"{link}\" \"{folder}\"", project);
            if (mklink.ExitCode != 0) throw new InvalidOperationException($"mklink failed: {mklink.Output}");

            // Verify with git status, the view a commit uses: a later "!" pattern could still un-ignore the junction.
            if (Git(project, $"status --porcelain --untracked-files=all -- \"Packages/{package}\"").Output.Trim().Length > 0)
            {
                RemoveDirectoryW(link);
                throw new InvalidOperationException($"git status still shows Packages/{package} with the line in {gitignore}: a negating pattern (!) un-ignores it. Linking undone.");
            }
            ClearOldLockHiding(project);
        }

        /// <summary>Removes the junction only; the checkout's files stay. Unity writes the pinned entry back into the lock file on its next resolve.</summary>
        public static void Unlink(string project, string package)
        {
            var link = LinkPath(project, package);
            if (!IsJunction(link)) return;
            // RemoveDirectory on a junction removes the link, never the target's files (unlike a recursive delete).
            if (!RemoveDirectoryW(link)) throw new InvalidOperationException($"Could not remove {link}: Win32 error {Marshal.GetLastWin32Error()}");
            ClearOldLockHiding(project);
        }

        /// <summary>
        /// Unity rewrites the lock file to "embedded" while a package is local. It stays visible in git, never hidden;
        /// a lock file an earlier tool hid with skip-worktree counts as modified, so it shows up and can be restored.
        /// </summary>
        public static bool LockFileModified(string project) =>
            Git(project, $"status --porcelain -- {LockFile}").Output.Trim().Length > 0 ||
            Git(project, $"ls-files -v -- {LockFile}").Output.StartsWith("S ");

        /// <summary>Puts back the committed lock file, for when nothing is local anymore and Unity left it modified.</summary>
        public static void RestoreLockFile(string project)
        {
            ClearOldLockHiding(project);
            var result = Git(project, $"checkout -- {LockFile}");
            if (result.ExitCode != 0) throw new InvalidOperationException($"git checkout failed: {result.Output}");
        }

        /// <summary>An earlier link script hid the lock file with skip-worktree; switching through here undoes that.</summary>
        static void ClearOldLockHiding(string project)
        {
            if (Git(project, $"ls-files -v -- {LockFile}").Output.StartsWith("S "))
                Git(project, $"update-index --no-skip-worktree -- {LockFile}");
        }

        static List<(string Name, string Pinned)> ManifestDependencies(string project)
        {
            var path = Path.Combine(project, "Packages", "manifest.json");
            if (!File.Exists(path)) throw new InvalidOperationException($"No Packages/manifest.json in {project}");
            var result = new List<(string, string)>();
            if (Json.Parse(File.ReadAllText(path)) is Dictionary<string, object> root &&
                root.TryGetValue("dependencies", out var deps) && deps is Dictionary<string, object> d)
            {
                foreach (var pair in d) result.Add((pair.Key, pair.Value as string ?? ""));
            }
            return result;
        }

        static string LinkPath(string project, string package) => Path.Combine(project, "Packages", package);

        /// <summary>
        /// Asks the disk through Win32, never System.IO: inside the Unity editor System.IO maps Packages/&lt;name&gt; onto the
        /// resolved package, so a git package in Library/PackageCache looks like a real folder there with nothing on disk.
        /// </summary>
        public static bool IsJunction(string path)
        {
            var attributes = GetFileAttributesW(path);
            return attributes != invalidAttributes && (attributes & directoryAttribute) != 0 && (attributes & reparsePointAttribute) != 0;
        }

        static bool SamePath(string a, string b) =>
            string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

        // ---- Processes ----

        static (int ExitCode, string Output) Git(string project, string args) => Run("git", $"-C \"{project}\" {args}", project);

        static (int ExitCode, string Output) Run(string file, string args, string workingDirectory)
        {
            var info = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = workingDirectory,
            };
            using var process = Process.Start(info)!;
            var stderr = process.StandardError.ReadToEndAsync();
            var stdout = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, stdout + stderr.Result);
        }

        // ---- Win32: what is on disk under Packages/, junction target and removal; Unity's System.IO remaps those paths ----

        static string JunctionTarget(string path)
        {
            const uint shareAll = 7, openExisting = 3, backupSemantics = 0x02000000;
            using var handle = CreateFileW(path, 0, shareAll, IntPtr.Zero, openExisting, backupSemantics, IntPtr.Zero);
            if (handle.IsInvalid) return null;
            var buffer = new StringBuilder(1024);
            var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
            if (length == 0 || length >= buffer.Capacity) return null;
            var target = buffer.ToString();
            if (target.StartsWith(@"\\?\UNC\")) return @"\\" + target.Substring(8);
            return target.StartsWith(@"\\?\") ? target.Substring(4) : target;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint length, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool RemoveDirectoryW(string path);

        const uint invalidAttributes = 0xFFFFFFFF, directoryAttribute = 0x10, reparsePointAttribute = 0x400;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFileAttributesW(string path);

        // ---- JSON: just enough for manifest.json, package.json and the checkout list, no package dependency ----

        static class Json
        {
            public static object Parse(string text)
            {
                var i = 0;
                var value = ParseValue(text, ref i);
                return value;
            }

            public static string Quote(string s)
            {
                var sb = new StringBuilder("\"");
                foreach (var c in s)
                {
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                            else sb.Append(c);
                            break;
                    }
                }
                return sb.Append('"').ToString();
            }

            static object ParseValue(string s, ref int i)
            {
                SkipWhitespace(s, ref i);
                if (i >= s.Length) throw new FormatException("Unexpected end of JSON");
                switch (s[i])
                {
                    case '{':
                    {
                        var obj = new Dictionary<string, object>();
                        i++;
                        SkipWhitespace(s, ref i);
                        if (s[i] == '}') { i++; return obj; }
                        while (true)
                        {
                            SkipWhitespace(s, ref i);
                            var key = ParseString(s, ref i);
                            SkipWhitespace(s, ref i);
                            Expect(s, ref i, ':');
                            obj[key] = ParseValue(s, ref i);
                            SkipWhitespace(s, ref i);
                            if (s[i] == ',') { i++; continue; }
                            Expect(s, ref i, '}');
                            return obj;
                        }
                    }
                    case '[':
                    {
                        var list = new List<object>();
                        i++;
                        SkipWhitespace(s, ref i);
                        if (s[i] == ']') { i++; return list; }
                        while (true)
                        {
                            list.Add(ParseValue(s, ref i));
                            SkipWhitespace(s, ref i);
                            if (s[i] == ',') { i++; continue; }
                            Expect(s, ref i, ']');
                            return list;
                        }
                    }
                    case '"':
                        return ParseString(s, ref i);
                    default:
                    {
                        var start = i;
                        while (i < s.Length && ",}] \t\r\n".IndexOf(s[i]) < 0) i++;
                        var word = s.Substring(start, i - start);
                        if (word == "true") return true;
                        if (word == "false") return false;
                        if (word == "null") return null;
                        return double.Parse(word, CultureInfo.InvariantCulture);
                    }
                }
            }

            static string ParseString(string s, ref int i)
            {
                Expect(s, ref i, '"');
                var sb = new StringBuilder();
                while (s[i] != '"')
                {
                    var c = s[i++];
                    if (c != '\\') { sb.Append(c); continue; }
                    var e = s[i++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u': sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break;
                        default: sb.Append(e); break; // \" \\ \/
                    }
                }
                i++;
                return sb.ToString();
            }

            static void SkipWhitespace(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            }

            static void Expect(string s, ref int i, char c)
            {
                if (i >= s.Length || s[i] != c) throw new FormatException($"Expected '{c}' at {i}");
                i++;
            }
        }
    }
}
