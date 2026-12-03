using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Order = FlexCore.SumTypes.Examples.SumTypeUnified.Order;
using IOrder = FlexCore.SumTypes.Examples.SumTypeUnified.IOrder;
using OrderContext = FlexCore.SumTypes.Examples.SumTypeUnified.OrderContext;

namespace FlexCore.SumTypes.Examples
{
    /// <summary>
    /// The SumExpand primitives, one per list and placement: Variants / Fields on a type (members), on a method (its body),
    /// and Variants to the assembly. Derive = Fields on a method with a SumDeriveWIP recipe. Uses: SumTypeExample*.cs.
    /// Generated text has no usings, hence the global::.
    /// </summary>
    public partial class SumTypeExpand // partial: SumExpandRule reopens it to reach the nested holders
    {
        // ---- Variants of Order ----

        // On a type: one member per variant.     generated: public int OrderA; public int OrderB;
        // On a method: its body, one block per variant.   generated: { OrderA = 0; } { OrderB = 0; }
        [SumExpandVariantsWIP(typeof(Order), "public int {NAME};")]
        public partial struct OrderCounts
        {
            [SumExpandVariantsWIP(typeof(Order), "{NAME} = 0;")]
            public partial void Clear();
        }

        // To the assembly: one line per variant at the top of this job's .g.cs, which also reopens the job, so Ctrl-click
        // on it reaches the lines. Burst can't see generic job instances scheduled from generic code without them.
        // generated: [assembly: RegisterGenericJobType(typeof(UpdateOrderJob<OrderA>))] ...
        [SumExpandVariantsToAssemblyWIP(typeof(Order), "[assembly: global::Unity.Jobs.RegisterGenericJobType(typeof({HOST}<{TYPE}>))]")]
        [BurstCompile]
        public partial struct UpdateOrderJob<T> : IJob where T : unmanaged, IOrder
        {
            public NativeList<T> Items;

            public void Execute()
            {
                for (var i = 0; i < Items.Length; i++) Items.ElementAt(i).Execute(new OrderContext());
            }
        }

        // ---- Fields of Particle ----

        // On a type: one member per field of another type.   generated: public bool Position; public bool Velocity;
        [SumExpandFieldsWIP(typeof(Particle), "public bool {NAME};")]
        public partial struct ParticleChanged
        {
        }

        // On a method, with the SumDeriveWIP recipes (derive): the expanded method holds the items only, the hand-written
        // one around it does the setup and the result.
        public partial struct Particle : IEquatable<Particle>
        {
            public float3 Position;
            public float3 Velocity;

            public bool Equals(Particle other)
            {
                var equal = true;
                EqualsEach(other, ref equal);
                return equal;
            }

            [SumExpandFieldsWIP(typeof(Particle), SumDeriveWIP.EqualsEach)]
            private partial void EqualsEach(in Particle other, ref bool equal);

            // "Particle { Position = float3(1f, 0f, 2f), Velocity = float3(0f, 1f, 0f) }"
            public override string ToString()
            {
                var sb = new System.Text.StringBuilder("Particle { ");
                DebugEach(sb);
                sb.Length -= 2;
                return sb.Append(" }").ToString();
            }

            [SumExpandFieldsWIP(typeof(Particle), SumDeriveWIP.DebugEach)]
            private partial void DebugEach(System.Text.StringBuilder sb);

            // Memento: the field order is the format.
            [SumExpandFieldsWIP(typeof(Particle), SumDeriveWIP.WriteEach)]
            public partial void Write(ref UnsafeAppendBuffer buffer);

            public static Particle Read(ref UnsafeAppendBuffer.Reader reader)
            {
                var value = new Particle();
                value.ReadEach(ref reader);
                return value;
            }

            [SumExpandFieldsWIP(typeof(Particle), SumDeriveWIP.ReadEach)]
            private partial void ReadEach(ref UnsafeAppendBuffer.Reader reader);
        }
    }
}
