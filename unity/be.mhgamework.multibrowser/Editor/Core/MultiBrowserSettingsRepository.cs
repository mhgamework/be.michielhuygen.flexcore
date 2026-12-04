using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The user's pinned and recent assets, shared by all windows: one JSON under one <see cref="EditorUserSettings"/> key (per project,
    /// per user), read once, written on each change
    /// </summary>
    public sealed class MultiBrowserSettingsRepository
    {
        public const int RecentCap = 20;

        /// <summary>
        /// The stored JSON's shape
        /// </summary>
        [Serializable]
        private struct Stored
        {
            public List<string> Pinned;
            public List<string> Recent;
        }

        /// <summary>
        /// In pin order
        /// </summary>
        public readonly List<string> Pinned = new List<string>();

        /// <summary>
        /// Opened or edited in a detail pane, most recent first, at most <see cref="RecentCap"/>
        /// </summary>
        public readonly List<string> Recent = new List<string>();

        /// <summary>
        /// Counts the changes: a window that shows an older one shows its Places rail again
        /// </summary>
        public int Version;

        private readonly string key;

        /// <summary>
        /// The JSON last read or written, so an unchanged one is not written again
        /// </summary>
        private string written;

        /// <summary>
        /// Reads the lists stored under <paramref name="key"/>; JSON that does not parse leaves them empty, logged once, and is
        /// overwritten by the next change
        /// </summary>
        public MultiBrowserSettingsRepository(string key)
        {
            this.key = key;
            written = EditorUserSettings.GetConfigValue(key);
            if (string.IsNullOrEmpty(written)) return;
            try
            {
                var stored = JsonUtility.FromJson<Stored>(written);
                if (stored.Pinned != null) Pinned.AddRange(stored.Pinned);
                if (stored.Recent != null) Recent.AddRange(stored.Recent);
            }
            catch (ArgumentException e)
            {
                Debug.LogError($"Project Browser: the pins and recents under {key} are no valid JSON, starting without them: {e.Message}");
            }
        }

        /// <summary>
        /// Pins the paths not pinned yet, in their order; when all are pinned, unpins them all
        /// </summary>
        public void TogglePins(List<string> paths)
        {
            var allPinned = paths.TrueForAll(Pinned.Contains);
            foreach (var path in paths)
                if (allPinned) Pinned.Remove(path);
                else if (!Pinned.Contains(path)) Pinned.Add(path);
            Write();
        }

        public void MarkRecent(string path)
        {
            Recent.Remove(path);
            Recent.Insert(0, path);
            if (Recent.Count > RecentCap) Recent.RemoveRange(RecentCap, Recent.Count - RecentCap);
            Write();
        }

        /// <summary>
        /// An asset or folder moved or was renamed from <paramref name="from"/> to <paramref name="to"/> (null = deleted): its pins and
        /// recents and those of everything inside it follow
        /// </summary>
        public void Remap(string from, string to)
        {
            MultiBrowserPaths.FollowAll(Pinned, from, to);
            MultiBrowserPaths.FollowAll(Recent, from, to);
            Write();
        }

        /// <summary>
        /// Writes the JSON when it differs from the stored one
        /// </summary>
        private void Write()
        {
            var json = JsonUtility.ToJson(new Stored { Pinned = Pinned, Recent = Recent });
            if (json == written) return;
            EditorUserSettings.SetConfigValue(key, json);
            written = json;
            Version++;
        }
    }
}
