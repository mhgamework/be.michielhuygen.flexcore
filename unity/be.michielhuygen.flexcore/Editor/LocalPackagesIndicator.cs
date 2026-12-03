using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FlexCore.Editor
{
    /// <summary>
    /// Shows in the editor title when packages come from a local checkout instead of the versions pinned in
    /// Packages/manifest.json, so a fix that "doesn't reproduce" can be traced to local code without opening
    /// FlexCore > Local Packages. Local means a junction in Packages/, the same test the switch uses.
    /// </summary>
    [InitializeOnLoad]
    static class LocalPackagesIndicator
    {
        const string loggedKey = "FlexCore.LocalPackagesIndicator.Logged";

        // Runs after every domain reload, so also after a switch (Client.Resolve reloads the domain).
        static LocalPackagesIndicator()
        {
            var packages = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Packages");
            var local = new List<string>();
            foreach (var dir in Directory.GetDirectories(packages))
                if (LocalPackageSwitch.IsJunction(dir)) local.Add(Path.GetFileName(dir));
            if (local.Count == 0) return;

            EditorApplication.updateMainWindowTitle += d => d.title += $" [LOCAL: {local.Count}]";
            EditorApplication.UpdateMainWindowTitle();

            // One warning per editor session and set of local packages, not on every domain reload.
            var names = string.Join(", ", local);
            if (SessionState.GetString(loggedKey, "") == names) return;
            SessionState.SetString(loggedKey, names);
            Debug.LogWarning($"Local packages, not the versions pinned in Packages/manifest.json (FlexCore > Local Packages): {names}");
        }
    }
}
