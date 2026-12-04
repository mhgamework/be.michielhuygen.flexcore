using System;
using System.IO;
using System.Linq;
using System.Reflection;
using FlexGenerators.SourceRules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace FlexGenerators.Tests;

/// <summary>
/// SumTypeRule from the Unity package source (unity/be.michielhuygen.flexcore/SumTypes/SumTypeRule.cs), built as a rule
/// assembly the way Unity builds the asmdef, then run by SourceRuleGenerator on a target compilation.
/// </summary>
public class SumTypeRuleTests
{
    // The generated code logs through UnityEngine.Debug: a stub that records the last message.
    const string UnityStub = @"
namespace UnityEngine { public static class Debug { public static string Last; public static void LogError(object message) => Last = message?.ToString(); } }";

    // Its own syntax tree: an assembly attribute can't follow the target's namespaces.
    const string UseRule = "[assembly: FlexGenerators.Contracts.UseGeneratorRules(typeof(FlexCore.SumTypes.Rules.SumTypeRule))]";

    // A tagged struct the way StarshipTroopers' UnitOrder is: its own enum, variants holding class references, a ref
    // parameter. None has no field, like a union's None.
    const string Tagged = @"
using FlexCore.SumTypes;
namespace App
{
    public class Target { public int Hp; }
    public struct Ctx { public int Calls; }

    public enum OrderTypes { None, Attack, Move }

    public interface IOrder
    {
        bool IsComplete(ref Ctx ctx, int frame);
        void Update(ref Ctx ctx);
    }

    public struct AttackOrder : IOrder
    {
        public Target Target; // managed: not allowed in a union or collect
        public bool IsComplete(ref Ctx ctx, int frame) { ctx.Calls++; return Target.Hp <= 0; }
        public void Update(ref Ctx ctx) => ctx.Calls += 10;
    }

    public struct MoveOrder : IOrder
    {
        public int Distance;
        public bool IsComplete(ref Ctx ctx, int frame) { ctx.Calls++; return frame >= Distance; }
        public void Update(ref Ctx ctx) => ctx.Calls += 100;
    }

    [SumTypeTagged(typeof(IOrder))]
    public partial struct Order
    {
        public OrderTypes Type;
        public AttackOrder Attack;
        public MoveOrder Move;

        [SumDispatch] public partial bool IsComplete(ref Ctx ctx, int frame);
        [SumDispatch] public partial void Update(ref Ctx ctx);
    }

    public static class Probe
    {
        // results and calls: the dispatch reaches the variant's field; a kind without a field logs and returns default
        public static string Run()
        {
            var ctx = new Ctx();
            var attack = new Order { Type = OrderTypes.Attack, Attack = new AttackOrder { Target = new Target { Hp = 0 } } };
            var move = new Order { Type = OrderTypes.Move, Move = new MoveOrder { Distance = 5 } };
            var r = $""{attack.IsComplete(ref ctx, 0)} {move.IsComplete(ref ctx, 3)}"";
            attack.Update(ref ctx); move.Update(ref ctx);
            UnityEngine.Debug.Last = null;
            var noneDone = new Order { Type = OrderTypes.None }.IsComplete(ref ctx, 0);
            var none = UnityEngine.Debug.Last;
            UnityEngine.Debug.Last = null;
            new Order { Type = (OrderTypes)42 }.Update(ref ctx);
            return $""{r} {noneDone} calls={ctx.Calls} none={none} unknown={UnityEngine.Debug.Last}"";
        }
    }
}";

    /// <summary>
    /// What: a tagged struct with managed variants generates dispatch bodies that compile and call the variant field.
    /// Why: SumTypeTagged exists for structs that can't be unions (class references, savegamed layout). Error logging is
    /// the same as a union's: a kind without a field (None) and an invalid value both log "Unknown kind" and return default.
    /// </summary>
    [Fact]
    public void Tagged_Dispatches_To_The_Field_Of_The_Kind()
    {
        var assembly = Build(Tagged + UnityStub, out var errors, out var generated);
        Assert.Empty(errors);
        Assert.Contains("case global::App.OrderTypes.Attack: { return Attack.IsComplete(ref ctx, frame); }", generated);
        Assert.DoesNotContain("case global::App.OrderTypes.None", generated);
        var result = (string)assembly!.GetType("App.Probe")!.GetMethod("Run")!.Invoke(null, null)!;
        Assert.Equal("True False False calls=112 none=Unknown Order kind in IsComplete: None unknown=Unknown Order kind in Update: 42", result);
    }

    /// <summary>What: static dispatch on a tagged struct is SUM020. Why: there is no generated Types to take as kind.</summary>
    [Fact]
    public void Tagged_Static_Dispatch_Is_An_Error()
    {
        var source = Tagged.Replace("[SumDispatch] public partial void Update(ref Ctx ctx);",
            "[SumDispatch] public partial void Update(ref Ctx ctx);\n        [SumDispatch] public static partial bool IsDone(OrderTypes kind);");
        Build(source + UnityStub, out var errors, out _);
        Assert.Contains(errors, d => d.Id == "SUM020");
    }

    /// <summary>What: a variant field not named like an enum member is SUM051. Why: the field name is the kind mapping.</summary>
    [Fact]
    public void Tagged_Field_Must_Be_An_Enum_Member()
    {
        Build(Tagged.Replace("public MoveOrder Move;", "public MoveOrder Walk;") + UnityStub, out var errors, out _);
        Assert.Contains(errors, d => d.Id == "SUM051");
    }

    /// <summary>What: a missing kind field is SUM050. Why: the switch needs the struct's own enum field.</summary>
    [Fact]
    public void Tagged_Needs_The_Kind_Field()
    {
        Build(Tagged.Replace("[SumTypeTagged(typeof(IOrder))]", "[SumTypeTagged(typeof(IOrder), KindField = \"Kind\")]") + UnityStub, out var errors, out _);
        Assert.Contains(errors, d => d.Id == "SUM050");
    }

    /// <summary>What: managed variants stay SUM011 for unions. Why: a union overlaps its variants in memory.</summary>
    [Fact]
    public void Union_Still_Rejects_Managed_Variants()
    {
        const string union = @"
using System.Runtime.InteropServices;
using FlexCore.SumTypes;
namespace App
{
    public interface IShape { int Area(); }
    public struct Box : IShape { public object Tag; public int Area() => 1; }
    [SumTypeUnion(typeof(IShape))]
    [StructLayout(LayoutKind.Explicit)]
    public partial struct Shape { [FieldOffset(8)] public Box Box; }
}";
        Build(union + UnityStub, out var errors, out _);
        Assert.Contains(errors, d => d.Id == "SUM011");
    }

    /// <summary>Builds SumTypeRule.cs into a rule assembly, runs the generator on the target, loads the result when it compiles.</summary>
    static Assembly? Build(string targetSource, out Diagnostic[] errors, out string generated)
    {
        var contracts = MetadataReference.CreateFromFile(typeof(FlexGenerators.Contracts.IGenRule).Assembly.Location);
        // On disk, like Unity's ScriptAssemblies: SourceRuleGenerator loads a referenced rule assembly from its file.
        var rulePath = Path.Combine(Path.GetTempPath(), "flexgen-sumtyperule-" + Guid.NewGuid().ToString("N"), "be.michielhuygen.flexcore.SumTypes.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(rulePath)!);
        var ruleEmit = GeneratorTestHelpers.CreateCompilation(File.ReadAllText(RuleSourcePath()), "be.michielhuygen.flexcore.SumTypes")
            .AddReferences(contracts).Emit(rulePath);
        Assert.True(ruleEmit.Success, string.Join("\n", ruleEmit.Diagnostics));
        var rules = MetadataReference.CreateFromFile(rulePath);

        var target = GeneratorTestHelpers.CreateCompilation(targetSource).AddReferences(contracts, rules);
        target = target.AddSyntaxTrees(CSharpSyntaxTree.ParseText(UseRule, (CSharpParseOptions)target.SyntaxTrees.First().Options));
        var (result, output) = GeneratorTestHelpers.RunGenerator(new SourceRuleGenerator(), target);

        errors = result.Results.SelectMany(r => r.Diagnostics).Where(d => d.Severity == DiagnosticSeverity.Error)
            .Concat(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)).ToArray();
        generated = string.Join("\n", result.Results.SelectMany(r => r.GeneratedSources).Select(s => s.SourceText.ToString()));
        if (errors.Length > 0) return null;

        using var image = new MemoryStream();
        var emit = output.Emit(image);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
        // The target references the rule and contracts assemblies only for the attributes, which the probe never touches.
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
            args.Name.StartsWith("be.michielhuygen.flexcore.SumTypes") ? Assembly.LoadFrom(rulePath) : null;
        return Assembly.Load(image.ToArray());
    }

    /// <summary>The rule lives in the Unity package; walk up from the test binaries to the repo root.</summary>
    static string RuleSourcePath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "unity", "be.michielhuygen.flexcore", "SumTypes", "SumTypeRule.cs");
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException("SumTypeRule.cs not found above " + AppContext.BaseDirectory);
    }
}
