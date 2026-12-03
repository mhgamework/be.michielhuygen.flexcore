using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Xunit.Abstractions;

namespace FlexGenerators.Tests.FlexRts.Multiplayer;

/// <summary>
/// Every integer primitive is a raw field in the deterministic proxy. A primitive missing from the generator's raw list falls back to
/// ToString, which Burst refuses in the checksum job (BC1016 on a ulong field)
/// </summary>
public class EcsChecksumPrimitiveTests
{
    private readonly ITestOutputHelper output;

    public EcsChecksumPrimitiveTests(ITestOutputHelper output) => this.output = output;

    private const string Source = @"
namespace Rts2.Bootstrap { public class EcsChecksumCalculator { } }

public interface IFlexComponent { }

namespace Rts2.Core.EditingCleaned
{
    public struct TestPrimitivesComponent : IFlexComponent
    {
        public long Long;
        public ulong ULong;
        public int Int;
        public uint UInt;
        public short Short;
        public ushort UShort;
        public byte Byte;
        public sbyte SByte;
    }
}
";

    [Fact]
    public void IntegerPrimitives_AreRaw_NoToStringFallback()
    {
        var compilation = CSharpCompilation.Create(nameof(EcsChecksumPrimitiveTests),
            new[] { CSharpSyntaxTree.ParseText(Source) },
            new[] { MetadataReference.CreateFromFile(typeof(object).GetTypeInfo().Assembly.Location) });

        var driver = CSharpGeneratorDriver.Create(new FlexEcsChecksumGenerator());
        var runResult = driver.RunGenerators(compilation).GetRunResult();

        foreach (var d in runResult.Diagnostics) output.WriteLine($"diag: {d}");

        var tree = runResult.GeneratedTrees.Single(t => t.FilePath.EndsWith("Deterministic.TestPrimitivesComponent.gen.cs"));
        var text = tree.GetText().ToString();
        output.WriteLine(text);

        Assert.DoesNotContain("ToString", text);
        Assert.DoesNotContain("From(", text); // every field raw: mapper only, no proxy
    }
}
