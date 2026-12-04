using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The type filters as coloured badges in the rows' tag colours, Clear and the file count, one row. Shows its VM and raises its
    /// callbacks; the window puts it on top of the details pane, or at the window's bottom while the pane is off (the funnel icon shows
    /// only there, through the style sheet)
    /// </summary>
    public sealed class MultiBrowserUitkFilterBar : VisualElement
    {
        public sealed class VM
        {
            /// <summary>
            /// One badge: its chip's label (what OnToggle raises), its tag ("TX"), the kind whose colour it wears, the files it alone shows
            /// </summary>
            public struct Badge
            {
                public string Label;
                public string Tag;
                public MultiBrowserKind Kind;
                public int Count;
                public bool On;
            }

            public readonly List<Badge> Badges = new List<Badge>();

            /// <summary>
            /// A filter is on, so Clear has something to clear
            /// </summary>
            public bool AnyOn;

            /// <summary>
            /// "6 of 12 files"
            /// </summary>
            public string Status;

            public Action<string> OnToggle;
            public Action OnClear;
        }

        private readonly VisualElement badges;
        private readonly Button clear;
        private readonly Label status;
        private VM vm;

        /// <summary>
        /// Builds the row; the badges and Clear raise the callbacks of the VM bound last and never take keyboard focus
        /// </summary>
        public MultiBrowserUitkFilterBar()
        {
            AddToClassList("pb-filter");
            var funnel = new MultiBrowserUitkIcon(MultiBrowserUitkIcon.Shape.Filter);
            funnel.AddToClassList("pb-filter-icon");
            Add(funnel);
            badges = new VisualElement();
            badges.AddToClassList("pb-filter-badges");
            Add(badges);
            clear = new Button(() => vm.OnClear()) { text = "Clear", tooltip = "Turn every filter off", focusable = false };
            clear.AddToClassList("pb-filter-clear");
            Add(clear);
            var spacer = new VisualElement();
            spacer.AddToClassList("pb-spacer");
            Add(spacer);
            status = new Label();
            status.AddToClassList("pb-filter-status");
            Add(status);
        }

        /// <summary>
        /// Shows <paramref name="vm"/>: the badges are rebuilt, an active one highlighted, one with no files dimmed
        /// </summary>
        public void Bind(VM vm)
        {
            this.vm = vm;
            badges.Clear();
            foreach (var b in vm.Badges)
            {
                var label = b.Label;
                var badge = new Button(() => this.vm.OnToggle(label)) { tooltip = $"{b.Label} · {b.Count}", focusable = false };
                badge.AddToClassList("pb-badge");
                badge.EnableInClassList("pb-badge--on", b.On);
                badge.EnableInClassList("pb-badge--empty", b.Count == 0);
                var tag = new Label(b.Tag);
                tag.AddToClassList("pb-tag");
                tag.AddToClassList(MultiBrowserUitkRowParts.KindClasses[(int)b.Kind]);
                badge.Add(tag);
                badges.Add(badge);
            }

            clear.SetEnabled(vm.AnyOn);
            status.text = vm.Status;
        }
    }
}
