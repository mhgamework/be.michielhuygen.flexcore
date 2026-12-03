using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Xunit.Abstractions;

namespace FlexGenerators.Tests.FlexRts.Multiplayer;

/// <summary>
/// Discriminated unions in the checksum generator: [EcsChecksumOptions(IsDiscriminatedUnion = true)] on an explicit layout struct makes the
/// deterministic proxy convert only the active member (switch on the enum discriminator, members matched by name). An explicit layout struct
/// without the option is an error (ECS007): its flat proxy would read every member from the active member's bytes
/// </summary>
public class EcsChecksumUnionTests
{
    private readonly ITestOutputHelper output;

    public EcsChecksumUnionTests(ITestOutputHelper output) => this.output = output;

    private const string Preamble = @"
using System;
using System.Runtime.InteropServices;

namespace Rts2.Bootstrap { public class EcsChecksumCalculator { } }

public interface IFlexComponent { }
public class NetworkIgnoredAttribute : Attribute { }

public class EcsChecksumOptionsAttribute : Attribute
{
    public bool UseToStringInDump;
    public bool UseRaw;
    public bool IsDiscriminatedUnion;
}

public struct FlexEntity { public int Index; }
";

    private const string UnionSource = Preamble + @"
namespace Rts2.Abilities
{
    public struct SleepStep
    {
        public float Duration;
    }

    public struct ThrowStep
    {
        public FlexEntity Rock;
        public float Height;
    }

    [StructLayout(LayoutKind.Explicit)]
    [EcsChecksumOptions(IsDiscriminatedUnion = true)]
    public struct AbilityStep
    {
        public enum Types { None, Sleep, Throw }

        [FieldOffset(0)] public Types Type;
        [FieldOffset(8)] public SleepStep Sleep;
        [FieldOffset(8)] public ThrowStep Throw;
    }

    public struct AbilityCastState
    {
        public int RunningStepIndex;
        public AbilityStep RunningStep;
    }

    public struct CastComponent : IFlexComponent
    {
        public AbilityCastState State;
    }
}
";

    [Fact]
    public void Union_ProxyIsExplicitLayoutAndConvertsOnlyTheActiveMember()
    {
        var runResult = run(UnionSource);
        assertNoErrors(runResult);

        var text = generated(runResult, "Deterministic.AbilityStep.gen.cs");
        output.WriteLine(text);

        Assert.Contains("[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]", text);
        Assert.Contains("[System.Runtime.InteropServices.FieldOffset(0)] public global::Rts2.Abilities.AbilityStep.Types Type;", text);
        // Nested structs always get their own proxy (same as the flat path), ThrowStep's maps its entity
        Assert.Contains("[System.Runtime.InteropServices.FieldOffset(8)] public global::Rts2.Abilities.SleepStepDeterministic Sleep;", text);
        Assert.Contains("[System.Runtime.InteropServices.FieldOffset(8)] public global::Rts2.Abilities.ThrowStepDeterministic Throw;", text);
        Assert.Contains("switch (c.Type)", text);
        Assert.Contains("case global::Rts2.Abilities.AbilityStep.Types.Sleep: ret.Sleep = global::Rts2.Abilities.SleepStepDeterministic.From(in c.Sleep, ctx); break;", text);
        Assert.Contains("case global::Rts2.Abilities.AbilityStep.Types.Throw: ret.Throw = global::Rts2.Abilities.ThrowStepDeterministic.From(in c.Throw, ctx); break;", text);
        Assert.DoesNotContain("Types.None", text);
        Assert.DoesNotContain("ToString", text);

        // The union sits inside the state like any other proxied struct
        var state = generated(runResult, "Deterministic.AbilityCastState.gen.cs");
        Assert.Contains("RunningStep = global::Rts2.Abilities.AbilityStepDeterministic.From(in c.RunningStep, ctx),", state);
    }

    [Fact]
    public void ExplicitLayoutWithoutTheOption_IsAnError()
    {
        var source = UnionSource.Replace("[EcsChecksumOptions(IsDiscriminatedUnion = true)]", "");
        var runResult = run(source);

        Assert.Contains(runResult.Diagnostics, d => d.Id == "ECS007" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void OptionWithoutExplicitLayout_IsAnError()
    {
        var source = UnionSource.Replace("[StructLayout(LayoutKind.Explicit)]", "").Replace("[FieldOffset(0)] ", "").Replace("[FieldOffset(8)] ", "");
        var runResult = run(source);

        Assert.Contains(runResult.Diagnostics, d => d.Id == "ECS008" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void MemberWithoutMatchingEnumValue_IsAnError()
    {
        var source = UnionSource.Replace("[FieldOffset(8)] public ThrowStep Throw;", "[FieldOffset(8)] public ThrowStep Throwing;");
        var runResult = run(source);

        Assert.Contains(runResult.Diagnostics, d => d.Id == "ECS010" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void NetworkIgnoredMember_IsSkipped()
    {
        var source = UnionSource.Replace("[FieldOffset(8)] public ThrowStep Throw;", "[FieldOffset(8)] [NetworkIgnored] public ThrowStep Throw;");
        var runResult = run(source);
        assertNoErrors(runResult);

        var text = generated(runResult, "Deterministic.AbilityStep.gen.cs");
        Assert.DoesNotContain("Throw", text);
        Assert.Contains("case global::Rts2.Abilities.AbilityStep.Types.Sleep:", text);
    }

    // [SumTypeUnion] from FlexCore SumTypes: SumTypeRule generates Types and the Type field, which this generator never sees
    private const string SumTypeUnionSource = Preamble + @"
namespace FlexCore.SumTypes
{
    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class SumTypeUnionAttribute : Attribute
    {
        public SumTypeUnionAttribute(Type interfaceType) { }
    }
}

namespace Rts2.Abilities
{
    public interface IAbilityStepDesc { }

    public struct SleepStep : IAbilityStepDesc
    {
        public float Duration;
    }

    public struct ThrowStep : IAbilityStepDesc
    {
        public FlexEntity Rock;
        public float Height;
    }

    [StructLayout(LayoutKind.Explicit)]
    [FlexCore.SumTypes.SumTypeUnion(typeof(IAbilityStepDesc))]
    public partial struct AbilityStep
    {
        [FieldOffset(8)] public SleepStep Sleep;
        [FieldOffset(8)] public ThrowStep Throw;
    }

    public struct CastComponent : IFlexComponent
    {
        public AbilityStep RunningStep;
    }
}
";

    [Fact]
    public void SumTypeUnion_IsAUnionWithoutTheOption_DiscriminatorImplied()
    {
        var runResult = run(SumTypeUnionSource);
        assertNoErrors(runResult);

        var text = generated(runResult, "Deterministic.AbilityStep.gen.cs");
        output.WriteLine(text);

        Assert.Contains("[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]", text);
        Assert.Contains("[System.Runtime.InteropServices.FieldOffset(0)] public global::Rts2.Abilities.AbilityStep.Types Type;", text);
        Assert.Contains("ret.Type = c.Type;", text);
        Assert.Contains("switch (c.Type)", text);
        Assert.Contains("case global::Rts2.Abilities.AbilityStep.Types.Sleep: ret.Sleep = global::Rts2.Abilities.SleepStepDeterministic.From(in c.Sleep, ctx); break;", text);
        Assert.Contains("case global::Rts2.Abilities.AbilityStep.Types.Throw: ret.Throw = global::Rts2.Abilities.ThrowStepDeterministic.From(in c.Throw, ctx); break;", text);
    }

    [Fact]
    public void SumTypeUnion_WithTheOptionToo_SameProxy()
    {
        var runResult = run(SumTypeUnionSource.Replace("[StructLayout(LayoutKind.Explicit)]", "[StructLayout(LayoutKind.Explicit)]\n    [EcsChecksumOptions(IsDiscriminatedUnion = true)]"));
        assertNoErrors(runResult);

        Assert.Contains("switch (c.Type)", generated(runResult, "Deterministic.AbilityStep.gen.cs"));
    }

    [Fact]
    public void SumTypeUnion_NonPublicVariantField_IsAnError()
    {
        var source = SumTypeUnionSource.Replace("[FieldOffset(8)] public ThrowStep Throw;", "[FieldOffset(8)] internal ThrowStep Throw;");
        var runResult = run(source);

        Assert.Contains(runResult.Diagnostics, d => d.Id == "ECS011" && d.Severity == DiagnosticSeverity.Error);
    }

    private static GeneratorDriverRunResult run(string source)
    {
        var compilation = CSharpCompilation.Create("EcsChecksumUnionTests",
            new[] { CSharpSyntaxTree.ParseText(source) },
            new[] { MetadataReference.CreateFromFile(typeof(object).GetTypeInfo().Assembly.Location) });
        var driver = CSharpGeneratorDriver.Create(new FlexEcsChecksumGenerator());
        return driver.RunGenerators(compilation).GetRunResult();
    }

    private void assertNoErrors(GeneratorDriverRunResult runResult)
    {
        foreach (var d in runResult.Diagnostics) output.WriteLine($"diag: {d}");
        Assert.DoesNotContain(runResult.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
    }

    private static string generated(GeneratorDriverRunResult runResult, string fileNameSuffix)
    {
        var tree = runResult.GeneratedTrees.SingleOrDefault(t => t.FilePath.EndsWith(fileNameSuffix));
        Assert.True(tree != null, $"no generated file {fileNameSuffix}, got: {string.Join(", ", runResult.GeneratedTrees.Select(t => t.FilePath))}");
        return tree.GetText().ToString();
    }
}
