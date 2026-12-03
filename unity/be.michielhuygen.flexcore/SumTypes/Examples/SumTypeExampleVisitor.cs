using Unity.Collections;
using Order = FlexCore.SumTypes.Examples.SumTypeUnified.Order;
using IOrder = FlexCore.SumTypes.Examples.SumTypeUnified.IOrder;
using OrderA = FlexCore.SumTypes.Examples.SumTypeUnified.OrderA;
using OrderB = FlexCore.SumTypes.Examples.SumTypeUnified.OrderB;

namespace FlexCore.SumTypes.Examples
{
    /// <summary>
    /// Visitor over Order (dispatch.op.typed): one Visit overload per variant, so a new variant is a compile error in every
    /// op. Generated text has no usings, hence the global::.
    /// TODO: note this doesnt work at this point as the sourcerule reflection api does not support generic type parameters on methods
    /// </summary>
    public partial class SumTypeExampleVisitor // partial: SumExpandRule reopens it to reach the nested holders
    {
        public static void Example()
        {
            Order order = new OrderB { Target = 3 };
            var describe = new DescribeOrderOp();
            Accept(ref order, ref describe); // describe.Text == "OrderB 3"
        }

        // generated: void Visit(ref OrderA v); void Visit(ref OrderB v);
        [SumExpandVariantsWIP(typeof(Order), "void Visit(ref {TYPE} v);")]
        public partial interface IOrderTypedVisitor
        {
        }

        // Accept is generic over the visitor, which the rule can't generate yet (IMethodInfo has no type parameters): by hand.
        public static void Accept<TVisitor>(ref Order order, ref TVisitor visitor) where TVisitor : struct, IOrderTypedVisitor
        {
            switch (order.Type)
            {
                case Order.Types.OrderA: visitor.Visit(ref order.OrderA); return;
                case Order.Types.OrderB: visitor.Visit(ref order.OrderB); return;
                default: UnityEngine.Debug.LogError($"Unknown Order kind in Accept: {order.Type}"); return;
            }
        }

        public struct DescribeOrderOp : IOrderTypedVisitor
        {
            public FixedString64Bytes Text;
            public void Visit(ref OrderA v) => Text = "OrderA";
            public void Visit(ref OrderB v) => Text = $"OrderB {v.Target}";
        }

#if CODE_SKETCH // needs type parameters in the rule (IMethodInfo has none): FlexGenerators change
        // Accept generated instead of by hand.
        [SumSwitchTemplate("v.Visit(ref {FIELD}); return;")]
        public partial void Accept<TVisitor>(ref TVisitor v) where TVisitor : struct, IOrderTypedVisitor;

        // Generic visitor (dispatch.op.generic, Zig inline else): one switch, ops are generic structs in any module.
        public partial struct Order
        {
            public interface IVisitor { void Visit<T>(ref T v) where T : unmanaged, IOrder; }

            [SumSwitchTemplate("v.Visit(ref {FIELD}); return;")]
            public partial void Visit<TVisitor>(ref TVisitor v) where TVisitor : struct, IVisitor;
        }
#endif
    }
}
