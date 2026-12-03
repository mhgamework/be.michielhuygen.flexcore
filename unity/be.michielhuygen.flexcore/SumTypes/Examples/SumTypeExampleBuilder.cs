namespace FlexCore.SumTypes.Examples
{
    /// <summary>Small uses of the SumExpand primitives. Generated text has no usings, hence the global::.</summary>
    public partial class SumTypeExampleBuilder // partial: SumExpandRule reopens it to reach the nested holders
    {
        public static void Example()
        {
            var grunt = new MyComponent().WithName("Grunt").WithHitpoints(100); // each With returns a changed copy
        }

        // Builder: one WithX per field, a member expand over the struct's own fields.
        // generated: public MyComponent WithName(global::System.String value) { var copy = this; copy.Name = value; return copy; } ...
        // usage: var c = new MyComponent().WithName("Grunt").WithHitpoints(100);
        [SumExpandFieldsWIP(typeof(MyComponent),
            "public {HOSTNAME} With{NAME}({TYPE} value) { var copy = this; copy.{NAME} = value; return copy; }")]
        public partial struct MyComponent
        {
            public string Name;
            public int Hitpoints;
        }
    }
}
