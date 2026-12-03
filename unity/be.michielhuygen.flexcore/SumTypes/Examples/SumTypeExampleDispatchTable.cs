using Unity.Burst;
using Unity.Collections;
using Order = FlexCore.SumTypes.Examples.SumTypeUnified.Order;
using OrderA = FlexCore.SumTypes.Examples.SumTypeUnified.OrderA;

namespace FlexCore.SumTypes.Examples
{
    /// <summary>
    /// Burst function pointer table (dispatch.table): a Burst function per variant of Order and the fill of a table indexed
    /// by kind, a vtable instead of a switch. Generated text has no usings, hence the global::.
    /// </summary>
    public partial class SumTypeExampleDispatchTable // partial: SumExpandRule reopens it to reach the nested holders
    {
        public static unsafe void Example()
        {
            using var table = new NativeArray<FunctionPointer<ExecuteFn>>(Order.Count, Allocator.Temp);
            OrderExecuteTable.Fill(table); // once at startup in real code: compiling the function pointers is slow
            OrderExecuteTable.Invoke(table, new OrderA()); // an indirect call by kind instead of a switch
        }

        public unsafe delegate void ExecuteFn(void* order);

        // generated: [BurstCompile] public static unsafe void ExecuteOrderA(void* order) => AsRef<OrderA>(order).Execute(default); ...
        [BurstCompile]
        [SumExpandVariantsWIP(typeof(Order),
            "[global::Unity.Burst.BurstCompile] public static unsafe void Execute{NAME}(void* order) => global::Unity.Collections.LowLevel.Unsafe.UnsafeUtility.AsRef<{TYPE}>(order).Execute(default);")]
        public static partial class OrderExecuteTable
        {
            // The delegate has a pointer: its conversion needs an unsafe context, and Fill's signature has none.
            [SumExpandVariantsWIP(typeof(Order),
                "unsafe { table[(int)SumTypeUnified.Order.Types.{NAME}] = global::Unity.Burst.BurstCompiler.CompileFunctionPointer<ExecuteFn>(Execute{NAME}); }")]
            public static partial void Fill(NativeArray<FunctionPointer<ExecuteFn>> table);

            public static unsafe void Invoke<T>(NativeArray<FunctionPointer<ExecuteFn>> table, T order) where T : unmanaged, SumTypeUnified.IOrder
            {
                table[(int)order.GetKind()].Invoke(&order); // an indirect call by kind instead of a switch
                
            }
        }
    }
}
