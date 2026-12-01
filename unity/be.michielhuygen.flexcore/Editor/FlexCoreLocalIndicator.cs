using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace FlexCore.Editor
{
    /// <summary>
    /// Shows when FlexCore comes from a local checkout instead of the git tag pinned in Packages/manifest.json.
    /// tools/flexcore-link.ps1 junctions the checkout into Packages/, which makes Unity load it as an embedded
    /// package. Nothing else in the editor shows that switch, so a fix that "doesn't reproduce" can be local code.
    /// </summary>
    [InitializeOnLoad]
    static class FlexCoreLocalIndicator
    {
        const string loggedKey = "FlexCore.LocalIndicator.Logged";

        static FlexCoreLocalIndicator()
        {
            var package = PackageInfo.FindForAssembly(typeof(FlexCoreLocalIndicator).Assembly);
            if (package == null || package.source != PackageSource.Embedded) return;

            EditorApplication.updateMainWindowTitle += d => d.title += " [FlexCore LOCAL]";
            EditorApplication.UpdateMainWindowTitle();

            // Once per editor session, not on every domain reload.
            if (SessionState.GetBool(loggedKey, false)) return;
            SessionState.SetBool(loggedKey, true);
            Debug.LogWarning($"FlexCore: using the local checkout at {package.resolvedPath}, not the version pinned in Packages/manifest.json");
        }
    }
}
