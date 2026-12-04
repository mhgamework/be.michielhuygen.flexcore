using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.ProjectWindowCallback;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MHGameWork.MultiBrowser
{
    public enum UnityAssetCreateMenuHackState : byte
    {
        None,

        /// <summary>
        /// The menu item opened a template window; the creation arrives when the user picks a template there
        /// </summary>
        Armed,

        /// <summary>
        /// A creation waits for its name: <see cref="UnityAssetCreateMenuHackApi.End"/> creates it in a folder or cancels it
        /// </summary>
        Naming
    }

    /// <summary>
    /// Runs Unity's Create menu items into a folder of ours with a name of ours. Every Unity creator ends in
    /// <c>ProjectWindowUtil.StartNameEditingIfProjectWindowExists</c>, which hands the creation to the static last interacted Project
    /// window to rename (without one the asset lands in Assets). Here a hidden, never shown Project window is that window while the item
    /// runs; the pending creation is taken out of it and ended later with our folder and name, as Unity's rename would. One creation at a
    /// time, for one owner window
    /// </summary>
    public static class UnityAssetCreateMenuHackApi
    {
        public static UnityAssetCreateMenuHackState State;

        /// <summary>
        /// The window that started the creation and names it
        /// </summary>
        public static object Owner;

        /// <summary>
        /// The pending creation's default name without its extension, "New Material", while Naming
        /// </summary>
        public static string DefaultName;

        /// <summary>
        /// The pending creation's extension, ".mat", "" for a folder, while Naming
        /// </summary>
        public static string Extension;

        private static readonly Type browserType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.ProjectBrowser");
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        private static readonly FieldInfo lastInteracted = browserType?.GetField("s_LastInteractedProjectBrowser", Any);
        private static readonly FieldInfo listAreaState = browserType?.GetField("m_ListAreaState", Any);
        private static readonly MethodInfo endRenaming = browserType?.GetMethod("EndRenaming", Any, null, Type.EmptyTypes, null);
        private static readonly FieldInfo createAssetUtility = listAreaState?.FieldType.GetField("m_CreateAssetUtility", Any);
        private static readonly Type utilityType = createAssetUtility?.FieldType;
        private static readonly FieldInfo endActionField = utilityType?.GetField("m_EndAction", Any);
        private static readonly FieldInfo instanceIdField = utilityType?.GetField("m_InstanceID", Any);
        private static readonly FieldInfo pathField = utilityType?.GetField("m_Path", Any);
        private static readonly FieldInfo resourceFileField = utilityType?.GetField("m_ResourceFile", Any);
        private static readonly MethodInfo clearUtility = utilityType?.GetMethod("Clear", Any, null, Type.EmptyTypes, null);

        private static readonly MethodInfo endNameEditAction = typeof(ProjectWindowUtil).GetMethod("EndNameEditAction", Any, null,
            new[] { typeof(EndNameEditAction), typeof(int), typeof(string), typeof(string), typeof(bool) }, null);

        /// <summary>
        /// The VFX Graph and Shader Graph template picker; its items only open it
        /// </summary>
        private static readonly Type templateWindowType = Type.GetType("UnityEditor.Experimental.GraphView.GraphViewTemplateWindow, UnityEditor.GraphViewModule");

        /// <summary>
        /// A missing <see cref="templateWindowType"/> is logged once, at the first item that started no creation: a template window it
        /// opened is not seen, so the creation ends and a template picked there lands Unity's own way
        /// </summary>
        private static bool templateWindowMissingLogged;

        /// <summary>
        /// The first Unity member not found, null when all are there: then Start falls back to Unity's own behaviour
        /// </summary>
        private static readonly string missing =
            browserType == null ? "UnityEditor.ProjectBrowser" :
            lastInteracted == null ? "ProjectBrowser.s_LastInteractedProjectBrowser" :
            listAreaState == null ? "ProjectBrowser.m_ListAreaState" :
            endRenaming == null ? "ProjectBrowser.EndRenaming()" :
            createAssetUtility == null ? "ObjectListAreaState.m_CreateAssetUtility" :
            endActionField == null ? "CreateAssetUtility.m_EndAction" :
            instanceIdField == null ? "CreateAssetUtility.m_InstanceID" :
            pathField == null ? "CreateAssetUtility.m_Path" :
            resourceFileField == null ? "CreateAssetUtility.m_ResourceFile" :
            clearUtility == null ? "CreateAssetUtility.Clear()" :
            endNameEditAction == null ? "ProjectWindowUtil.EndNameEditAction(EndNameEditAction, int, string, string, bool)" : null;

        /// <summary>
        /// The hidden Project window, from Start to the end of the creation
        /// </summary>
        private static ScriptableObject hidden;

        /// <summary>
        /// The real last interacted Project window, while the hidden one is installed in its place
        /// </summary>
        private static object installedOver;

        /// <summary>
        /// The open template window while Armed
        /// </summary>
        private static Object templateWindow;

        /// <summary>
        /// The pending creation taken out of the hidden window: what Unity's rename would end
        /// </summary>
        private static EndNameEditAction endAction;

        private static int instanceId;

        /// <summary>
        /// Unity's Selection before the menu item ran: Unity selects the pending object, the end action the new asset; End gives it back
        /// </summary>
        private static Object[] selectionAtStart;

        private static string defaultPath;
        private static string resourceFile;

        /// <summary>
        /// Runs a menu item under Assets/Create for <paramref name="owner"/>: Naming when it started a creation, Armed when it opened a
        /// template window, None when it did its work without a name (or Unity's own way, when a member is missing). Cancels a creation
        /// still running
        /// </summary>
        public static void Start(string menuPath, object owner)
        {
            if (State != UnityAssetCreateMenuHackState.None) End(null, null);
            if (missing != null)
            {
                Debug.LogError($"Project Browser: {missing} not found, Unity creates '{menuPath}' its own way");
                EditorApplication.ExecuteMenuItem(menuPath);
                return;
            }

            // The real last interacted window is read before the hidden one exists: its OnEnable makes itself the last interacted
            var real = lastInteracted.GetValue(null);
            selectionAtStart = Selection.objects;
            hidden = ScriptableObject.CreateInstance(browserType);
            hidden.hideFlags = HideFlags.HideAndDontSave;
            installedOver = real;
            lastInteracted.SetValue(null, hidden);
            Owner = owner;
            try
            {
                EditorApplication.ExecuteMenuItem(menuPath);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }

            if (Poll()) return;

            // A template window: the hidden window stays installed until a template is picked or the window closes
            var templates = templateWindowType != null ? Resources.FindObjectsOfTypeAll(templateWindowType) : Array.Empty<Object>();
            if (templates.Length > 0)
            {
                templateWindow = templates[0];
                State = UnityAssetCreateMenuHackState.Armed;
                return;
            }

            if (templateWindowType == null && !templateWindowMissingLogged)
            {
                templateWindowMissingLogged = true;
                Debug.LogError($"Project Browser: UnityEditor.Experimental.GraphView.GraphViewTemplateWindow not found, a template picked after '{menuPath}' " +
                               "is created Unity's own way (into Unity's Project window folder)");
            }

            End(null, null);
        }

        /// <summary>
        /// Takes a pending creation out of the hidden window: true and Naming when there is one. While Armed the owner calls it every
        /// Update; a closed template window ends the creation
        /// </summary>
        public static bool Poll()
        {
            var areaState = listAreaState.GetValue(hidden);
            var utility = areaState != null ? createAssetUtility.GetValue(areaState) : null;
            var path = utility != null ? (string)pathField.GetValue(utility) : null;
            if (string.IsNullOrEmpty(path))
            {
                if (State == UnityAssetCreateMenuHackState.Armed && templateWindow == null) End(null, null);
                return false;
            }

            endAction = (EndNameEditAction)endActionField.GetValue(utility);
            instanceId = (int)instanceIdField.GetValue(utility);
            resourceFile = (string)resourceFileField.GetValue(utility);
            defaultPath = path;
            Extension = System.IO.Path.GetExtension(path);
            DefaultName = System.IO.Path.GetFileNameWithoutExtension(path);

            // Out of the hidden window: a rename it still has open would later rename the new asset back
            clearUtility.Invoke(utility, null);
            endRenaming.Invoke(hidden, null);
            if (ReferenceEquals(lastInteracted.GetValue(null), hidden)) lastInteracted.SetValue(null, installedOver);
            templateWindow = null;
            State = UnityAssetCreateMenuHackState.Naming;
            return true;
        }

        /// <summary>
        /// Ends the creation: Naming with a <paramref name="name"/> creates the asset in <paramref name="folder"/> at a free path, which
        /// it returns; a null name cancels as Unity's Escape does. Armed, the template window is left alone. Naming, Unity's Selection is
        /// given back as it was at Start, unless the user selected something else meanwhile
        /// </summary>
        public static string End(string folder, string name)
        {
            string created = null;
            if (State == UnityAssetCreateMenuHackState.Naming)
            {
                // The pending object (an in-memory asset; none for a folder or a template file) and whether it still holds the Selection
                var pending = EditorUtility.EntityIdToObject(instanceId);
                var restoreSelection = pending == null || Selection.activeObject == pending;

                // The hidden window is the last interacted again while Unity's end action runs (it frames and selects in it)
                var path = name != null ? AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + Extension) : defaultPath;
                var real = lastInteracted.GetValue(null);
                lastInteracted.SetValue(null, hidden);
                try
                {
                    endNameEditAction.Invoke(null, new object[] { endAction, instanceId, path, resourceFile, name != null });
                    if (name != null) created = path;
                }
                catch (Exception e)
                {
                    Debug.LogException(e.InnerException ?? e);
                }

                lastInteracted.SetValue(null, real);

                // Unity's cancel leaves the in-memory object alive (and selected): an Escape on New Material leaked one per try
                if (name == null && pending != null && !EditorUtility.IsPersistent(pending)) Object.DestroyImmediate(pending);
                if (restoreSelection) Selection.objects = selectionAtStart;
            }
            else if (ReferenceEquals(lastInteracted.GetValue(null), hidden)) lastInteracted.SetValue(null, installedOver);

            if (hidden != null) Object.DestroyImmediate(hidden);
            hidden = null;
            installedOver = null;
            templateWindow = null;
            endAction = null;
            selectionAtStart = null;
            DefaultName = null;
            Extension = null;
            Owner = null;
            State = UnityAssetCreateMenuHackState.None;
            return created;
        }
    }
}
