using System.Collections.Generic;
using Rts2.Core.Features.Multiplayer.Serialization;


namespace Rts2.Core.Features.Multiplayer.Serialization
{
    public class NetworkedWriter
    {
        public void Serialize(in int a){}
        public void Serialize(in ushort a){}

    }

    public class NetworkedReader
    {
        public void Serialize(out int a) { a = 5; }
        public void Serialize(out ushort a) { a = 5; }
    }

}

namespace FlexGenerators.Sample
{
    public interface IFlexNetworkSerializable
    {
    }
    // public struct ExampleCommand : IFlexNetworkSerializable
    // {
    //     public FlexEntity Player;
    //     public List<FlexEntity> Construct_Builders;
    //     public float2 Construct_Position;
    // }
    public enum MyEnum
    {
        ValueA,
        ValueB
    }
    public partial struct ExampleNetworkEntity : IFlexNetworkSerializable
    {
        public int Value;
        public MyEnum Value2;
        public List<int> ValueList;
        public List<MyEnum> ValueList2;
    }

    public static class Test
    {
        static void testMethod()
        {
            NetworkedWriter w = default;
            w.Serialize(new ExampleNetworkEntity());
            // w.Serialize(new ExampleCommand());
        }
    }
}
