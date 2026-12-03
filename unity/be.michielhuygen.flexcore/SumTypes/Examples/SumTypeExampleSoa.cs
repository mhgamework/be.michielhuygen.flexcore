using System;
using Unity.Collections;
using Unity.Mathematics;

namespace FlexCore.SumTypes.Examples
{
    /// <summary>
    /// SoA: one list per field of Particle, for loops that read one field of many items. The expands loop over another
    /// type's fields. Generated text has no usings, hence the global::.
    /// </summary>
    public partial class SumTypeExampleSoa // partial: SumExpandRule reopens it to reach the nested holders
    {
        public static void Example()
        {
            var particles = ParticleSoa.Create(16, Allocator.Temp);
            particles.Add(new Particle { Position = float3.zero, Velocity = new float3(0, 1, 0) });

            // A loop that reads two fields touches only those two lists.
            for (var i = 0; i < particles.Position.Length; i++) particles.Position[i] += particles.Velocity[i];

            var first = particles.Get(0); // the item back as one struct
            particles.Dispose();
        }

        public struct Particle
        {
            public float3 Position;
            public float3 Velocity;
        }

        // generated: public NativeList<float3> Position; public NativeList<float3> Velocity;
        [SumExpandFieldsWIP(typeof(Particle), "public global::Unity.Collections.NativeList<{TYPE}> {NAME};")]
        public partial struct ParticleSoa : IDisposable
        {
            public static ParticleSoa Create(int capacity, Allocator allocator)
            {
                var soa = new ParticleSoa();
                allocateAll(ref soa, capacity, allocator);
                return soa;
            }

            [SumExpandFieldsWIP(typeof(Particle), "soa.{NAME} = new global::Unity.Collections.NativeList<{TYPE}>(capacity, allocator);")]
            private static partial void allocateAll(ref ParticleSoa soa, int capacity, Allocator allocator);

            [SumExpandFieldsWIP(typeof(Particle), "{NAME}.Add(item.{NAME});")]
            public partial void Add(in Particle item);

            public Particle Get(int index)
            {
                var item = new Particle();
                readAll(index, ref item);
                return item;
            }

            [SumExpandFieldsWIP(typeof(Particle), "item.{NAME} = {NAME}[index];")]
            private partial void readAll(int index, ref Particle item);

            [SumExpandFieldsWIP(typeof(Particle), "{NAME}.Dispose();")]
            public partial void Dispose();
        }
    }
}
