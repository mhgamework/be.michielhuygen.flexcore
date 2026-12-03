using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace FlexGenerators.Tests;

public class FlexNetworkSerializableExtensionsGeneratorTests
{
    private const string ExampleCommandText = @"
using Rts2.Core.Features.Multiplayer.Serialization;
using System.Collections.Generic;

namespace TestNamespace;

public struct ExampleCommand : IFlexNetworkSerializable
{
    public FlexEntity Player;
    public List<FlexEntity> Construct_Builders;
    public float2 Construct_Position;
}";

    // New sample with enums
    private const string EnumSampleText = @"
using Rts2.Core.Features.Multiplayer.Serialization;
using System.Collections.Generic;

namespace TestNamespace;

public enum MoveType : int { Idle = 0, Move = 1 }
public enum StatusType : ushort { OK = 0, Error = 1 }

public struct EnumCommand : IFlexNetworkSerializable
{
    public MoveType Move;
    public List<StatusType> Statuses;
}";

    [Fact]
    public void GenerateNetworkSerializableExtensions()
    {
        var generator = new FlexNetworkSerializableExtensionsGenerator();
        var driver    = CSharpGeneratorDriver.Create(generator);

        var compilation = CSharpCompilation.Create(nameof(FlexNetworkSerializableExtensionsGeneratorTests),
                           new[] { CSharpSyntaxTree.ParseText(ExampleCommandText) },
                           new[] { MetadataReference.CreateFromFile(typeof(object).GetTypeInfo().Assembly.Location) });

        var runResult = driver.RunGenerators(compilation).GetRunResult();
        var generated = runResult.GeneratedTrees.Single(t => t.FilePath.EndsWith("ExampleCommand.g.NetworkSerializableExtensions.cs")).GetText().ToString();

        // Assert core pieces exist
        Assert.Contains("public static class ExampleCommandExtensions", generated);
        Assert.Contains("public static void Serialize(this NetworkedWriter n, in ExampleCommand desc)", generated);
        Assert.Contains("n.Serialize(in desc.Player);", generated);
        Assert.Contains("if (desc.Construct_Builders.Count > ushort.MaxValue)", generated);
        Assert.Contains("public static void Serialize(this NetworkedReader n, out ExampleCommand desc)", generated);
        Assert.Contains("desc.Construct_Builders = new System.Collections.Generic.List<FlexEntity>", generated);
        Assert.Contains("n.Serialize(out desc.Construct_Position);", generated);
    }

    [Fact]
    public void NoExtensionsGeneratedForNonSerializableType()
    {
        // Create an instance of the source generator.
        var generator = new FlexNetworkSerializableExtensionsGenerator();

        // Source generators should be tested using 'GeneratorDriver'.
        var driver = CSharpGeneratorDriver.Create(generator);

        // Test with a struct that doesn't implement IFlexNetworkSerializable
        var nonSerializableText = @"
namespace TestNamespace;

public struct PlainStruct
{
    public int Value;
    public string Name;
}";

        // We need to create a compilation with the required source code.
        var compilation = CSharpCompilation.Create(nameof(FlexNetworkSerializableExtensionsGeneratorTests),
                                                   new[] { CSharpSyntaxTree.ParseText(nonSerializableText) },
                                                   new[]
                                                   {
                                                       MetadataReference.CreateFromFile(typeof(object).GetTypeInfo().Assembly.Location)
                                                   });

        // Run generators and retrieve all results.
        var runResult = driver.RunGenerators(compilation).GetRunResult();

        // No generated files should be created for non-serializable types
        Assert.Empty(runResult.GeneratedTrees);
    }

    [Fact]
    public void Serialize_List_Field_Generated_Correctly()
    {
        var generator = new FlexNetworkSerializableExtensionsGenerator();
        var driver    = CSharpGeneratorDriver.Create(generator);

        var compilation = CSharpCompilation.Create("ListFieldCheck",
                           new[] { CSharpSyntaxTree.ParseText(ExampleCommandText) },
                           new[] { MetadataReference.CreateFromFile(typeof(object).GetTypeInfo().Assembly.Location) });

        var runResult = driver.RunGenerators(compilation).GetRunResult();
        var generated = runResult.GeneratedTrees.Single(t => t.FilePath.EndsWith("ExampleCommand.g.NetworkSerializableExtensions.cs")).GetText().ToString();

        Assert.Contains("ushort __len_", generated);
        Assert.Contains("for (int __idx_", generated);
        Assert.Contains("desc.Construct_Builders.Add(__item_", generated);
    }

    [Fact]
    public void GenerateEnumSerialization()
    {
        var generator = new FlexNetworkSerializableExtensionsGenerator();
        var driver    = CSharpGeneratorDriver.Create(generator);

        var compilation = CSharpCompilation.Create("EnumTest",
                           new[] { CSharpSyntaxTree.ParseText(EnumSampleText) },
                           new[] { MetadataReference.CreateFromFile(typeof(object).GetTypeInfo().Assembly.Location) });

        var runResult = driver.RunGenerators(compilation).GetRunResult();
        var generated = runResult.GeneratedTrees.Single(t => t.FilePath.EndsWith("EnumCommand.g.NetworkSerializableExtensions.cs")).GetText().ToString();

        // Writer side
        Assert.Contains("n.Serialize((int)desc.Move);", generated);
        Assert.Contains("n.Serialize((ushort)desc.Statuses[__idx_", generated);

        // Reader side
        Assert.Contains("n.Serialize(out int __raw_", generated);
        Assert.Contains("desc.Move = (TestNamespace.MoveType)__raw_", generated);
        Assert.Contains("n.Serialize(out ushort __raw_", generated);
        Assert.Contains("desc.Statuses.Add(__item_", generated);
    }
} 