using System;
using System.IO;
using System.Linq;
using FlexGenerators.SourceRules;
using Microsoft.CodeAnalysis;
using Xunit;

namespace FlexGenerators.Tests;

/// <summary>
/// Rules shared by referencing their assembly: a rule assembly (built to disk, like a Unity asmdef) is referenced by the
/// compilation, and its [GeneratorRule] types run on that compilation.
/// </summary>
public class ReferencedRuleTests
{
    // One rule: per [Marked] type from source, a partial with a generated method. Types from references are skipped.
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
}";

    [Fact]
    public void Runs_Rules_From_A_Referenced_Assembly_On_Source_Types_Only()
    {
        var dir = Path.Combine(Path.GetTempPath(), "flexgen-referenced-rules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var contracts = MetadataReference.CreateFromFile(typeof(FlexGenerators.Contracts.IGenRule).Assembly.Location);

            // The rule assembly, on disk, as a build would leave it.
            var rules = GeneratorTestHelpers.CreateCompilation(RuleSource, "Rules").AddReferences(contracts);
            var rulesPath = Path.Combine(dir, "Rules.dll");
            var emit = rules.Emit(rulesPath);
            Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));

            // Upstream: a marked type, compiled without running the rule (stands in for an assembly the target references).
            var upstream = GeneratorTestHelpers.CreateCompilation("namespace Up { [Rules.Marked] public partial class Upstream { } }", "Upstream")
                .AddReferences(contracts, MetadataReference.CreateFromFile(rulesPath));
            var upstreamPath = Path.Combine(dir, "Upstream.dll");
            Assert.True(upstream.Emit(upstreamPath).Success);

            // Target: references the rule assembly and the upstream one, declares its own marked type.
            var target = GeneratorTestHelpers.CreateCompilation("namespace App { [Rules.Marked] public partial class Mine { } }")
                .AddReferences(contracts, MetadataReference.CreateFromFile(rulesPath), MetadataReference.CreateFromFile(upstreamPath));

            var (result, output) = GeneratorTestHelpers.RunGenerator(new SourceRuleGenerator(), target);

            var diagnostics = result.Results.SelectMany(r => r.Diagnostics).Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
            Assert.True(diagnostics.Count == 0, string.Join("\n", diagnostics));
            var hints = result.Results.SelectMany(r => r.GeneratedSources).Select(s => s.HintName).ToList();
            Assert.Equal(new[] { "Mine.Marked.g.cs" }, hints);
            Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
