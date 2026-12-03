using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Xunit.Abstractions;

namespace FlexGenerators.Tests.FlexRts.Multiplayer;

/// <summary>
/// [EcsChecksumOptions(UseRaw = true)] on a generic struct (Spec&lt;T&gt;, ManagedSpec&lt;T&gt;) must make every constructed use of it a raw
/// field in the deterministic proxy. When it does not, the generator falls back to ToString, which Burst refuses in the checksum job
/// (BC1016 on Spec&lt;Ability&gt;.ToString / ManagedSpec&lt;NamedEntityModifier&gt;.ToString)
/// </summary>
public class EcsChecksumUseRawGenericTests
{
    private readonly ITestOutputHelper output;

    public EcsChecksumUseRawGenericTests(ITestOutputHelper output) => this.output = output;

    private const string Source = @"
using System;

namespace Rts2.Bootstrap { public class EcsChecksumCalculator { } }

public interface IFlexComponent { }

public class EcsChecksumOptionsAttribute : Attribute
{
    public bool UseToStringInDump;
    public bool UseRaw;
}

namespace Rts2.Core._Config
{
    [EcsChecksumOptions(UseRaw = true, UseToStringInDump = true)]
    public struct ManagedSpec<T> where T : class
    {
        public int Index;
    }

    [EcsChecksumOptions(UseRaw = true, UseToStringInDump = true)]
    public struct Spec<T> where T : struct
    {
        public int Index;
    }
}

namespace Rts2.Core.Features.EntityModifiers { public class NamedEntityModifier { } }
namespace Rts2.Core.Features.Abilities { public struct Ability { public int A; } }

namespace Rts2.Abilities
{
    public struct TestStepComponent : IFlexComponent
    {
        public Rts2.Core._Config.ManagedSpec<Rts2.Core.Features.EntityModifiers.NamedEntityModifier> Modifier;
        public Rts2.Core._Config.Spec<Rts2.Core.Features.Abilities.Ability> Ability;
        public int Plain;
    }
}
";

    [Fact]
    public void UseRawOnGenericStruct_ConstructedFieldsAreRaw_NoToStringFallback()
    {
        var compilation = CSharpCompilation.Create(nameof(EcsChecksumUseRawGenericTests),
            new[] { CSharpSyntaxTree.ParseText(Source) },
            new[] { MetadataReference.CreateFromFile(typeof(object).GetTypeInfo().Assembly.Location) });

        var driver = CSharpGeneratorDriver.Create(new FlexEcsChecksumGenerator());
        var runResult = driver.RunGenerators(compilation).GetRunResult();

        foreach (var d in runResult.Diagnostics) output.WriteLine($"diag: {d}");
        foreach (var t in runResult.GeneratedTrees) output.WriteLine($"generated: {t.FilePath}");

        var tree = runResult.GeneratedTrees.SingleOrDefault(t => t.FilePath.EndsWith("Deterministic.TestStepComponent.gen.cs"));
        var text = tree?.GetText().ToString() ?? "(no Deterministic.TestStepComponent.gen.cs: every field was raw, no proxy needed)";
        output.WriteLine(text);

        Assert.DoesNotContain("ToString", text);
        Assert.DoesNotContain("ECS005", string.Join("\n", runResult.Diagnostics.Select(d => d.Id)));
        Assert.DoesNotContain("ECS006", string.Join("\n", runResult.Diagnostics.Select(d => d.Id)));
    }

    /// <summary>
    /// The real shape: AbilityCastsComponent -> FixedList of AbilityCastSlot (Spec&lt;Ability&gt;) -> AbilityCastState ->
    /// AbilityStep explicit-layout union -> ApplyEntityModificationStep (ManagedSpec&lt;NamedEntityModifier&gt;)
    /// </summary>
    private const string NestedSource = @"
using System;
using System.Runtime.InteropServices;

namespace Rts2.Bootstrap { public class EcsChecksumCalculator { } }

public interface IFlexComponent { }

public class EcsChecksumOptionsAttribute : Attribute
{
    public bool UseToStringInDump;
    public bool UseRaw;
}

namespace Unity.Collections
{
    public struct FixedList4096Bytes<T> where T : unmanaged
    {
        public int Length;
    }
}

namespace Rts2.Core._Config
{
    [EcsChecksumOptions(UseRaw = true, UseToStringInDump = true)]
    public struct ManagedSpec<T> where T : class
    {
        public int Index;
    }

    [EcsChecksumOptions(UseRaw = true, UseToStringInDump = true)]
    public struct Spec<T> where T : struct
    {
        public int Index;
    }
}

namespace Rts2.Core.Features.EntityModifiers { public class NamedEntityModifier { } }
namespace Rts2.Core.Features.Abilities { public struct Ability { public int A; } }

namespace Rts2.Abilities
{
    public struct ApplyEntityModificationStep
    {
        public Rts2.Core._Config.ManagedSpec<Rts2.Core.Features.EntityModifiers.NamedEntityModifier> Modifier;
    }

    public struct SleepStep
    {
        public float Duration;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct AbilityStep
    {
        public enum Types { None, Sleep, ApplyEntityModification }
        [FieldOffset(0)] public Types Type;
        [FieldOffset(8)] public SleepStep Sleep;
        [FieldOffset(8)] public ApplyEntityModificationStep ApplyEntityModification;
    }

    public struct AbilityCastState
    {
        public int RunningStepIndex;
        public AbilityStep RunningStep;
    }
}

namespace Rts2.Core.Features.Abilities
{
    public struct AbilityCastSlot
    {
        public int Slot;
        public Rts2.Core._Config.Spec<Ability> Ability;
        public Rts2.Abilities.AbilityCastState State;
    }

    public struct AbilityCastsComponent : IFlexComponent
    {
        public Unity.Collections.FixedList4096Bytes<AbilityCastSlot> Casts;
    }
}
";

    [Fact]
    public void UseRawOnGenericStruct_NestedThroughFixedListSlotStateAndUnion_NoToStringFallback()
    {
        var compilation = CSharpCompilation.Create(nameof(EcsChecksumUseRawGenericTests) + "Nested",
            new[] { CSharpSyntaxTree.ParseText(NestedSource) },
            new[] { MetadataReference.CreateFromFile(typeof(object).GetTypeInfo().Assembly.Location) });

        var driver = CSharpGeneratorDriver.Create(new FlexEcsChecksumGenerator());
        var runResult = driver.RunGenerators(compilation).GetRunResult();

        foreach (var d in runResult.Diagnostics) output.WriteLine($"diag: {d}");
        var all = "";
        foreach (var t in runResult.GeneratedTrees.Where(t => t.FilePath.Contains("Deterministic.")))
        {
            output.WriteLine($"===== {t.FilePath}");
            var text = t.GetText().ToString();
            output.WriteLine(text);
            all += text;
        }

        Assert.DoesNotContain("ToString", all);
    }
}
