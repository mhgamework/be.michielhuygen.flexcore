using System;
using System.IO;
using System.Linq;
using FlexGenerators.SourceRules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace FlexGenerators.Tests;

/// <summary>
/// Rules from a referenced rule assembly (built to disk, like a Unity asmdef) run only when the compilation names them in
/// [assembly: UseGeneratorRules(typeof(...))], and only on the compilation's own types.
/// </summary>
public class ReferencedRuleTests
{
    // Two rules: MarkedRule writes a partial per [Marked] type from source, OtherRule writes a file that must never appear.
    const string RuleSource = @"
using System;
using System.Linq;
using FlexGenerators.Contracts;

namespace Rules
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    public sealed class MarkedAttribute : Attribute { }

    [GeneratorRule]
    public sealed class MarkedRule : IGenRule
    {
        public void Run(IGenContext context)
        {
            foreach (var t in context.GetTypesWithAttribute(""Marked"").Where(t => t.IsFromSource))
                context.AddSource(t.Name + "".Marked.g.cs"", $""namespace {t.Namespace} {{ partial class {t.Name} {{ public static string Generated() => \""{t.Name}\""; }} }}"");
        }
    }

    [GeneratorRule]
    public sealed class OtherRule : IGenRule
    {
        public void Run(IGenContext context) => context.AddSource(""Other.g.cs"", ""class Other { }"");
    }
}";

    [Fact]
    public void Runs_Only_The_Named_Rules_On_Source_Types()
    {
        var hints = Run("[assembly: FlexGenerators.Contracts.UseGeneratorRules(typeof(Rules.MarkedRule))]\nnamespace App { [Rules.Marked] public partial class Mine { } }", out var errors);
        Assert.Empty(errors);
        Assert.Equal(new[] { "Mine.Marked.g.cs" }, hints);
    }

    /// <summary>Hot Reload compiles in a Roslyn workspace: the rule assembly is a project reference, a compilation, no file.</summary>
    [Fact]
    public void Runs_Named_Rules_From_A_Referenced_Compilation()
    {
        var hints = Run("[assembly: FlexGenerators.Contracts.UseGeneratorRules(typeof(Rules.MarkedRule))]\nnamespace App { [Rules.Marked] public partial class Mine { } }", out var errors, rulesAsCompilation: true);
        Assert.Empty(errors);
        Assert.Equal(new[] { "Mine.Marked.g.cs" }, hints);
    }

    [Fact]
    public void Referencing_A_Rule_Assembly_Alone_Runs_Nothing()
    {
        var hints = Run("namespace App { [Rules.Marked] public partial class Mine { } }", out var errors);
        Assert.Empty(errors);
        Assert.Empty(hints);
    }

    [Fact]
    public void Naming_A_Type_That_Is_Not_A_Rule_Is_An_Error()
    {
        var hints = Run("[assembly: FlexGenerators.Contracts.UseGeneratorRules(typeof(Rules.MarkedAttribute))]\nnamespace App { }", out var errors);
        Assert.Empty(hints);
        Assert.Contains(errors, d => d.Id == "FLEXSR001");
    }

    /// <summary>Builds the rule assembly and an upstream assembly with a [Marked] type to disk, then runs the generator on the target.</summary>
    static string[] Run(string targetSource, out Diagnostic[] errors, bool rulesAsCompilation = false)
    {
        var dir = Path.Combine(Path.GetTempPath(), "flexgen-referenced-rules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var contracts = MetadataReference.CreateFromFile(typeof(FlexGenerators.Contracts.IGenRule).Assembly.Location);

            var rulesPath = Path.Combine(dir, "Rules.dll");
            var rulesCompilation = GeneratorTestHelpers.CreateCompilation(RuleSource, "Rules").AddReferences(contracts);
            var emit = rulesCompilation.Emit(rulesPath);
            Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
            MetadataReference rules = rulesAsCompilation ? rulesCompilation.ToMetadataReference() : MetadataReference.CreateFromFile(rulesPath);

            // Upstream: a marked type in an assembly the target references; the rule must not generate for it.
            var upstreamPath = Path.Combine(dir, "Upstream.dll");
            Assert.True(GeneratorTestHelpers.CreateCompilation("namespace Up { [Rules.Marked] public partial class Upstream { } }", "Upstream")
                .AddReferences(contracts, rules).Emit(upstreamPath).Success);

            var target = GeneratorTestHelpers.CreateCompilation(targetSource)
                .AddReferences(contracts, rules, MetadataReference.CreateFromFile(upstreamPath));
            var (result, output) = GeneratorTestHelpers.RunGenerator(new SourceRuleGenerator(), target);

            errors = result.Results.SelectMany(r => r.Diagnostics).Where(d => d.Severity == DiagnosticSeverity.Error)
                .Concat(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)).ToArray();
            return result.Results.SelectMany(r => r.GeneratedSources).Select(s => s.HintName)
                .Where(h => h != "ReportAttribute.g.cs").ToArray();
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
