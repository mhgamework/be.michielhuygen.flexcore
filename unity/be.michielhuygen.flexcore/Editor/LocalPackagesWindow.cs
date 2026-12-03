using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace FlexCore.Editor
{
    /// <summary>
    /// FlexCore > Local Packages: per package of this project's manifest, a toggle between the pinned version and a local
    /// checkout. All work is in LocalPackageSwitch; this draws its state and reports clicks.
    /// </summary>
    public class LocalPackagesWindow : EditorWindow
    {
        string project;
        List<string> checkouts = new List<string>();
        Dictionary<string, string> found = new Dictionary<string, string>();
        List<LocalPackageRow> rows = new List<LocalPackageRow>();
        bool lockModified;
        string error;
        Vector2 scroll;
        bool showAll;

        [MenuItem("FlexCore/Local Packages")]
        static void Open() => GetWindow<LocalPackagesWindow>("Local Packages");

        void OnEnable()
        {
            project = Directory.GetParent(Application.dataPath)!.FullName;
            Refresh();
        }

        void OnFocus() => Refresh();

        void Refresh()
        {
            try
            {
                checkouts = LocalPackageSwitch.LoadCheckouts();
                found = LocalPackageSwitch.ScanCheckouts(checkouts);
                rows = LocalPackageSwitch.List(project);
                lockModified = LocalPackageSwitch.LockFileModified(project);
            }
            catch (Exception e) { error = e.Message; }
        }

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);

            // Checkouts on this machine
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Checkouts on this machine", EditorStyles.boldLabel);
            if (GUILayout.Button("Add checkout…", GUILayout.Width(110)))
            {
                var folder = EditorUtility.OpenFolderPanel("Folder with Unity packages (a repo checkout)", "", "");
                if (!string.IsNullOrEmpty(folder)) Act(() => LocalPackageSwitch.AddCheckout(folder), resolve: false);
            }
            EditorGUILayout.EndHorizontal();
            if (checkouts.Count == 0) EditorGUILayout.HelpBox("No checkouts yet. Add the folder of a repo you edit packages in, e.g. your FlexCore clone.", MessageType.Info);
            string remove = null;
            foreach (var checkout in checkouts)
            {
                var count = 0;
                foreach (var folder in found.Values)
                    if (folder.StartsWith(checkout, StringComparison.OrdinalIgnoreCase)) count++;
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent(checkout, checkout), GUILayout.ExpandWidth(true));
                GUILayout.Label($"{count} package{(count == 1 ? "" : "s")}", GUILayout.Width(80));
                if (GUILayout.Button("Remove", GUILayout.Width(70))) remove = checkout;
                EditorGUILayout.EndHorizontal();
            }
            if (remove != null) Act(() => LocalPackageSwitch.RemoveCheckout(remove), resolve: false);

            // This project's packages
            EditorGUILayout.Space();
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Packages in manifest.json", EditorStyles.boldLabel);
            showAll = GUILayout.Toggle(showAll, "show all", GUILayout.Width(70));
            EditorGUILayout.EndHorizontal();
            foreach (var row in rows)
            {
                if (!showAll && row.CheckoutFolder == null && !row.IsLocal) continue;
                // Name and source in their own labels: LabelField's fixed label column cuts long package names.
                var source = row.IsLocal ? $"LOCAL  {row.LocalTarget}" : Shorten(row.Pinned);
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(row.Name, GUILayout.Width(position.width * 0.4f));
                GUILayout.Label(new GUIContent(source, row.IsLocal ? row.LocalTarget : row.Pinned), GUILayout.ExpandWidth(true));
                using (new EditorGUI.DisabledScope(row.CheckoutFolder == null && !row.IsLocal))
                {
                    var local = GUILayout.Toggle(row.IsLocal, row.IsLocal ? "Local" : "Pinned", "Button", GUILayout.Width(70));
                    if (local != row.IsLocal)
                    {
                        var name = row.Name;
                        Act(() => { if (local) LocalPackageSwitch.Link(project, name); else LocalPackageSwitch.Unlink(project, name); }, resolve: true);
                    }
                }
                EditorGUILayout.EndHorizontal();
                if (row.Name.EndsWith(".generators") && row.IsLocal)
                    EditorGUILayout.HelpBox("Hot Reload keeps generator DLLs loaded: restart it after switching this package.", MessageType.None);
            }

            // The lock file stays visible in git while a package is local
            EditorGUILayout.Space();
            var anyLocal = rows.Exists(r => r.IsLocal);
            if (lockModified && anyLocal)
                EditorGUILayout.HelpBox($"{LocalPackageSwitch.LockFile} is modified because a package is local. Don't commit it; switching back restores it.", MessageType.Warning);
            else if (lockModified)
            {
                EditorGUILayout.HelpBox($"{LocalPackageSwitch.LockFile} is modified and no package is local.", MessageType.Info);
                if (GUILayout.Button("Restore committed lock file")) Act(() => LocalPackageSwitch.RestoreLockFile(project), resolve: true);
            }

            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
            if (GUILayout.Button("Refresh")) Refresh();
            EditorGUILayout.EndScrollView();
        }

        void Act(Action action, bool resolve)
        {
            error = null;
            try { action(); }
            catch (Exception e) { error = e.Message; }
            if (resolve) Client.Resolve();
            Refresh();
        }

        // A git URL shows as its tag or branch only; versions and file: paths as they are.
        static string Shorten(string pinned)
        {
            var hash = pinned.LastIndexOf('#');
            return pinned.StartsWith("git") && hash > 0 ? $"git #{pinned.Substring(hash + 1)}" : pinned;
        }
    }
}
