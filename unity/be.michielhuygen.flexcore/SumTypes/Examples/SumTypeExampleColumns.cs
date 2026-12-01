using System;
using Unity.Collections;
using Order = FlexCore.SumTypes.Examples.SumTypeUnified.Order;
using OrderA = FlexCore.SumTypes.Examples.SumTypeUnified.OrderA;
using OrderB = FlexCore.SumTypes.Examples.SumTypeUnified.OrderB;
using OrderContext = FlexCore.SumTypes.Examples.SumTypeUnified.OrderContext;

namespace FlexCore.SumTypes.Examples
{
    /// <summary>
    /// Columns per variant (union.columns.packed): one dense column per variant of Order instead of one array of unions,
    /// so a loop over one kind touches only that kind. Generated text has no usings, hence the global::.
    /// </summary>
    public partial class SumTypeExampleColumns // partial: SumExpandRule reopens it to reach the nested holders
    {
        public static void Example()
        {
            var columns = OrderColumns.Create(16, Allocator.Temp);
            columns.Add(7, new OrderA()); // unit 7: the overload picks the column
            columns.Add(8, new OrderB());

            // A loop over one kind touches only that kind's column: no switch, no other kinds in the cache.
            for (var i = 0; i < columns.OrderA.Items.Length; i++) columns.OrderA.Items.ElementAt(i).Execute(new OrderContext());

            columns.Dispose(); // one Dispose per column, generated
        }

        // generated: public PackedColumn<OrderA> OrderA; public PackedColumn<OrderB> OrderB;
        // generated: public void Add(int owner, OrderA item) => OrderA.Add(owner, item); ... one overload per variant
        [SumExpandVariantsWIP(typeof(Order), "public PackedColumn<{TYPE}> {NAME};")]
        [SumExpandVariantsWIP(typeof(Order), "public void Add(int owner, {TYPE} item) => {NAME}.Add(owner, item);")]
        public partial struct OrderColumns : IDisposable
        {
            public static OrderColumns Create(int capacity, Allocator allocator)
            {
                var columns = new OrderColumns();
                CreateEach(ref columns, capacity, allocator);
                return columns;
            }

            [SumExpandVariantsWIP(typeof(Order), "columns.{NAME} = PackedColumn<{TYPE}>.Create(capacity, allocator);")]
            private static partial void CreateEach(ref OrderColumns columns, int capacity, Allocator allocator);

            [SumExpandVariantsWIP(typeof(Order), "{NAME}.Dispose();")]
            public partial void Dispose();
        }

        public struct PackedColumn<T> : IDisposable where T : unmanaged
        {
            public NativeList<T> Items;     // dense: iterate this
            public NativeList<int> Owner;   // Items[i] belongs to unit Owner[i]

            public static PackedColumn<T> Create(int capacity, Allocator allocator) =>
                new PackedColumn<T> { Items = new NativeList<T>(capacity, allocator), Owner = new NativeList<int>(capacity, allocator) };

            public void Add(int owner, T item)
            {
                Items.Add(item);
                Owner.Add(owner);
            }

            public void Dispose()
            {
                Items.Dispose();
                Owner.Dispose();
            }
        }

#if CODE_SKETCH // needs type parameters in the rule (IMethodInfo has none): FlexGenerators change
        // VisitColumns: one generic call per column, no switch.
        public partial struct OrderColumns
        {
            [SumExpandVariantsWIP(typeof(Order), "v.Visit(ref {NAME});")]
            public partial void VisitColumns<TVisitor>(ref TVisitor v) where TVisitor : struct, IColumnVisitor;
        }
#endif
    }
}
