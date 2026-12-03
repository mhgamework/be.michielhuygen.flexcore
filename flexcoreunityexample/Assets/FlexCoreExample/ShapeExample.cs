using System.Runtime.InteropServices;
using FlexCore.SumTypes;

namespace FlexCoreExample
{
    /// <summary>
    /// FlexCore consumed the way a game does: a union with a dispatch and a fields expand, generated in this assembly.
    /// More examples: the FlexCore package, SumTypes/Examples.
    /// </summary>
    public partial class ShapeExample // partial: the rules reopen it to reach the nested types
    {
        public interface IShape
        {
            float Area();
        }

        [SumExpandFieldsWIP(typeof(Circle), "public {HOSTNAME} With{NAME}({TYPE} value) { var copy = this; copy.{NAME} = value; return copy; }")]
        public partial struct Circle : IShape
        {
            public float Radius;
            public float Area() => 3.14159f * Radius * Radius;
        }

        public struct Square : IShape
        {
            public float Side;
            public float Area() => Side * Side;
        }

        [SumTypeUnion(typeof(IShape), MaxSizeBytes = 16)] // generates Shape.MaxSizeBytes and a static constructor that checks the size
        [StructLayout(LayoutKind.Explicit)]
        public partial struct Shape
        {
            [FieldOffset(8)] public Circle Circle;
            [FieldOffset(8)] public Square Square;

            [SumDispatch] public partial float Area(); // generated: switch (Type) { case Types.Circle: return Circle.Area(); ... }
        }
    }
}
