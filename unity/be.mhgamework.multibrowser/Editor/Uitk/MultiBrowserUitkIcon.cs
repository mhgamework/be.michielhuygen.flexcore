using UnityEngine;
using UnityEngine.UIElements;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// A line icon of the browser's chrome, drawn on a 24 x 24 grid scaled to the element and stroked in its text colour (USS
    /// <c>color</c>). Unity's editor icons have no scope, fuzzy, match case, third-party, clock, sidebar, folder-tree, locate or view (tree,
    /// list, grid) icon; the shapes follow the Design canvas. Takes no pointer events, so a click goes to the button it sits in
    /// </summary>
    public sealed class MultiBrowserUitkIcon : VisualElement
    {
        public enum Shape
        {
            Back,
            Forward,
            Search,
            Clear,
            Scope,
            Tree,
            List,
            Grid,
            Fuzzy,
            MatchCase,
            ThirdParty,
            Filter,
            More,
            Clock,
            Sidebar,
            FolderTree,
            Folder,
            Locate
        }

        private readonly Shape shape;

        public MultiBrowserUitkIcon(Shape shape)
        {
            this.shape = shape;
            AddToClassList("pb-icon");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        /// <summary>
        /// The colour comes from the style resolved at the repaint; a class change on the button asks for one through MarkDirtyRepaint
        /// </summary>
        private void Draw(MeshGenerationContext context)
        {
            var rect = contentRect;
            var scale = Mathf.Min(rect.width, rect.height) / 24f;
            if (scale <= 0) return;
            var origin = rect.center - new Vector2(12, 12) * scale;
            Vector2 At(float x, float y) => origin + new Vector2(x, y) * scale;
            var p = context.painter2D;
            p.strokeColor = resolvedStyle.color;
            p.fillColor = resolvedStyle.color;
            p.lineWidth = 2 * scale;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();

            // A full circle as two half arcs, started at its right end so no line joins it to the point before
            void Circle(float x, float y, float r)
            {
                p.MoveTo(At(x + r, y));
                p.Arc(At(x, y), r * scale, Angle.Degrees(0), Angle.Degrees(180));
                p.Arc(At(x, y), r * scale, Angle.Degrees(180), Angle.Degrees(360));
            }

            // A closed rectangle from its top-left to its bottom-right corner
            void Box(float left, float top, float right, float bottom)
            {
                p.MoveTo(At(left, top));
                p.LineTo(At(right, top));
                p.LineTo(At(right, bottom));
                p.LineTo(At(left, bottom));
                p.ClosePath();
            }

            switch (shape)
            {
                case Shape.Back:
                    p.MoveTo(At(15, 18));
                    p.LineTo(At(9, 12));
                    p.LineTo(At(15, 6));
                    break;

                case Shape.Forward:
                    p.MoveTo(At(9, 18));
                    p.LineTo(At(15, 12));
                    p.LineTo(At(9, 6));
                    break;

                case Shape.Search:
                    Circle(11, 11, 7);
                    p.MoveTo(At(20, 20));
                    p.LineTo(At(16.5f, 16.5f));
                    break;

                case Shape.Clear:
                    p.MoveTo(At(7, 7));
                    p.LineTo(At(17, 17));
                    p.MoveTo(At(17, 7));
                    p.LineTo(At(7, 17));
                    break;

                case Shape.Scope:
                    Circle(12, 12, 7);
                    Circle(12, 12, 1.5f);
                    break;

                case Shape.Tree:
                    // A parent box, its stem with two branches, a child box at each branch
                    Box(4, 4, 10, 8);
                    p.MoveTo(At(7, 8));
                    p.LineTo(At(7, 19));
                    p.LineTo(At(12, 19));
                    p.MoveTo(At(7, 13));
                    p.LineTo(At(12, 13));
                    Box(14, 11, 20, 15);
                    Box(14, 17, 20, 21);
                    break;

                case Shape.List:
                    // Three rows, each with a dot before it
                    for (var y = 6f; y <= 18f; y += 6f)
                    {
                        p.MoveTo(At(9, y));
                        p.LineTo(At(20, y));
                        p.MoveTo(At(4, y));
                        p.LineTo(At(5, y));
                    }

                    break;

                case Shape.Grid:
                    Box(4, 4, 11, 11);
                    Box(13, 4, 20, 11);
                    Box(4, 13, 11, 20);
                    Box(13, 13, 20, 20);
                    break;

                case Shape.Fuzzy:
                    p.MoveTo(At(3, 14));
                    p.BezierCurveTo(At(6, 9), At(9, 9), At(12, 14));
                    p.BezierCurveTo(At(15, 19), At(18, 19), At(21, 14));
                    break;

                case Shape.MatchCase:
                    // "Aa": a capital A with its bar, a small a as a bowl and a stem
                    p.MoveTo(At(3, 19));
                    p.LineTo(At(7.5f, 5));
                    p.LineTo(At(12, 19));
                    p.MoveTo(At(4.6f, 14));
                    p.LineTo(At(10.4f, 14));
                    Circle(17, 15.5f, 3.5f);
                    p.MoveTo(At(20.5f, 11.5f));
                    p.LineTo(At(20.5f, 19));
                    break;

                case Shape.ThirdParty:
                    p.MoveTo(At(4, 8));
                    p.LineTo(At(12, 4));
                    p.LineTo(At(20, 8));
                    p.LineTo(At(20, 16));
                    p.LineTo(At(12, 20));
                    p.LineTo(At(4, 16));
                    p.ClosePath();
                    p.MoveTo(At(3, 3));
                    p.LineTo(At(21, 21));
                    break;

                case Shape.Filter:
                    p.MoveTo(At(3, 5));
                    p.LineTo(At(21, 5));
                    p.LineTo(At(14, 13));
                    p.LineTo(At(14, 19));
                    p.LineTo(At(10, 21));
                    p.LineTo(At(10, 13));
                    p.ClosePath();
                    break;

                case Shape.Clock:
                    Circle(12, 12, 8);
                    p.MoveTo(At(12, 8));
                    p.LineTo(At(12, 12));
                    p.LineTo(At(15, 14));
                    break;

                case Shape.Sidebar:
                    // A window with its left panel split off
                    p.MoveTo(At(3, 5));
                    p.LineTo(At(21, 5));
                    p.LineTo(At(21, 19));
                    p.LineTo(At(3, 19));
                    p.ClosePath();
                    p.MoveTo(At(9, 5));
                    p.LineTo(At(9, 19));
                    break;

                case Shape.FolderTree:
                    // A folder tab on top, a stem with two branches below it, a box at the lower branch
                    p.MoveTo(At(3, 4));
                    p.LineTo(At(9, 4));
                    p.LineTo(At(11, 6));
                    p.LineTo(At(21, 6));
                    p.LineTo(At(21, 11));
                    p.LineTo(At(3, 11));
                    p.ClosePath();
                    p.MoveTo(At(6, 11));
                    p.LineTo(At(6, 19));
                    p.LineTo(At(10, 19));
                    p.MoveTo(At(6, 15));
                    p.LineTo(At(10, 15));
                    p.MoveTo(At(13, 13));
                    p.LineTo(At(21, 13));
                    p.LineTo(At(21, 17));
                    p.LineTo(At(13, 17));
                    p.ClosePath();
                    break;

                case Shape.Folder:
                    // A folder outline with rounded corners and its tab at the top left
                    p.MoveTo(At(3, 6));
                    p.Arc(At(5, 6), 2 * scale, Angle.Degrees(180), Angle.Degrees(270));
                    p.LineTo(At(9, 4));
                    p.LineTo(At(11, 6));
                    p.LineTo(At(19, 6));
                    p.Arc(At(19, 8), 2 * scale, Angle.Degrees(270), Angle.Degrees(360));
                    p.LineTo(At(21, 17));
                    p.Arc(At(19, 17), 2 * scale, Angle.Degrees(0), Angle.Degrees(90));
                    p.LineTo(At(5, 19));
                    p.Arc(At(5, 17), 2 * scale, Angle.Degrees(90), Angle.Degrees(180));
                    p.ClosePath();
                    break;

                case Shape.Locate:
                    // A crosshair: four ticks around a ring
                    p.MoveTo(At(12, 3));
                    p.LineTo(At(12, 7));
                    p.MoveTo(At(12, 17));
                    p.LineTo(At(12, 21));
                    p.MoveTo(At(3, 12));
                    p.LineTo(At(7, 12));
                    p.MoveTo(At(17, 12));
                    p.LineTo(At(21, 12));
                    Circle(12, 12, 4);
                    break;

                case Shape.More:
                    // Three filled dots
                    Circle(5, 12, 1.8f);
                    Circle(12, 12, 1.8f);
                    Circle(19, 12, 1.8f);
                    p.Fill();
                    return;
            }

            p.Stroke();
        }
    }
}
