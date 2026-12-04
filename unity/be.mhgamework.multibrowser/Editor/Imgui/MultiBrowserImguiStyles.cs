using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The colours, styles and icon the tree, the detail pane and the Move to… picker share. Built on the first read, which is in an
    /// OnGUI: the styles copy <see cref="EditorStyles"/>, which need a GUI skin
    /// </summary>
    public static class MultiBrowserImguiStyles
    {
        /// <summary>
        /// Secondary text: paths, "n selected", folders after a name
        /// </summary>
        public static readonly Color32 DimColor = new Color32(0x9a, 0x9a, 0x9a, 255);

        /// <summary>
        /// Notes and footers, dimmer than <see cref="DimColor"/>
        /// </summary>
        public static readonly Color32 SubColor = new Color32(0x8f, 0x8f, 0x8f, 255);

        public static readonly Color32 CaptionColor = new Color32(0xa8, 0xa8, 0xa8, 255);

        /// <summary>
        /// A kind tag's text, dark on the tag's colour
        /// </summary>
        public static readonly Color32 TagTextColor = new Color32(0x11, 0x11, 0x11, 255);

        /// <summary>
        /// A kind tag in a row
        /// </summary>
        public static readonly GUIStyle Tag = new GUIStyle(EditorStyles.miniBoldLabel)
            { alignment = TextAnchor.MiddleCenter, fontSize = 8, padding = new RectOffset(), normal = { textColor = TagTextColor } };

        /// <summary>
        /// Section headers and captions: "PINNED", "CONTENTS BY TYPE"
        /// </summary>
        public static readonly GUIStyle Caption = new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = CaptionColor } };

        public static readonly Texture FolderIcon = EditorGUIUtility.IconContent("Folder Icon").image;

        /// <summary>
        /// A kind tag's colour, indexed by <c>(int)kind</c>; alpha 0 for the kinds without a tag
        /// </summary>
        public static readonly Color32[] KindColors =
        {
            new Color32(0, 0, 0, 0), // Folder
            new Color32(0x4c, 0x9c, 0xf0, 255), // Prefab
            new Color32(0xe0, 0x95, 0x5a, 255), // Material
            new Color32(0xa6, 0x8b, 0xe6, 255), // Texture
            new Color32(0x62, 0xc2, 0x83, 255), // Model
            new Color32(0xd4, 0xb1, 0x3c, 255), // Animation
            new Color32(0xa3, 0xa3, 0xa3, 255), // Config
            new Color32(0xe0, 0x7a, 0x76, 255), // Scene
            new Color32(0x7a, 0xb3, 0xe0, 255), // Script
            new Color32(0x5f, 0xc0, 0xc9, 255), // ShaderGraph
            new Color32(0xd9, 0x7c, 0xc4, 255), // VfxGraph
            new Color32(0xb5, 0xc4, 0x5a, 255), // Audio
            new Color32(0x8f, 0xa3, 0xc2, 255), // Shader
            new Color32(0, 0, 0, 0) // Other
        };

        /// <summary>
        /// A badge's tint, indexed by <c>(int)</c><see cref="MultiBrowserBadgeColor"/>; alpha 0 = a plain grey chip
        /// </summary>
        public static readonly Color32[] BadgeColors =
        {
            new Color32(0, 0, 0, 0), // None
            new Color32(0x4c, 0xc3, 0xb0, 255), // Teal
            new Color32(0x7f, 0xa6, 0xf0, 255) // Blue
        };

        private static readonly GUIContent tagContent = new GUIContent();

        /// <summary>
        /// Badge icon name -> the editor skin's texture, looked up once: the Status column asks per visible row per repaint
        /// </summary>
        private static readonly Dictionary<string, Texture> badgeIcons = new Dictionary<string, Texture>();

        /// <summary>
        /// The kind's tag in its colour, nothing for a kind without one (a folder draws its icon instead). Repaint only
        /// </summary>
        public static void DrawKindTag(Rect rect, MultiBrowserKind kind, GUIStyle style)
        {
            var info = MultiBrowserAssetCatalogue.Kinds[(int)kind];
            if (info.Tag.Length == 0) return;
            EditorGUI.DrawRect(rect, KindColors[(int)kind]);
            tagContent.text = info.Tag;
            style.Draw(rect, tagContent, false, false, false, false);
        }

        /// <summary>
        /// The texture of a <see cref="MultiBrowserBadge.Icon"/> name, the dark-skin variant ("d_" + name) in the dark skin
        /// </summary>
        public static Texture BadgeIcon(string name)
        {
            if (badgeIcons.TryGetValue(name, out var icon)) return icon;
            icon = EditorGUIUtility.IconContent(EditorGUIUtility.isProSkin ? "d_" + name : name).image;
            badgeIcons[name] = icon;
            return icon;
        }
    }
}
