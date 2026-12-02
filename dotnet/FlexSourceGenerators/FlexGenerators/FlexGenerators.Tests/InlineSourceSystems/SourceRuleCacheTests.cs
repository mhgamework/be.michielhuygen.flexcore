using System;
using System.Linq;
using FlexGenerators.SourceRules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace FlexGenerators.Tests;

/// <summary>
/// Source rules (rules in the compilation's own source) are compiled in memory once per rule set: an unchanged rule
/// reuses the compiled assembly, an edited rule compiles again.
/// </summary>
public class SourceRuleCacheTests
{
    static string RuleSource(string marker, string output) => $@"
using FlexGenerators.Contracts;

// {marker}
[GeneratorRule]
public sealed class CachedRule : IGenRule
{{
    public void Run(IGenContext context) => context.AddSource(""FromCachedRule.g.cs"", ""public class {output} {{ }}"");
}}";

    [Fact]
    public void Unchanged_Rules_Reuse_The_Compiled_Assembly_And_Edited_Rules_Recompile()
    {
        var marker = Guid.NewGuid().ToString("N"); // a rule set no other test has compiled

        var first = Run(RuleSource(marker, "FirstOutput"), "class A { }");
        var second = Run(RuleSource(marker, "FirstOutput"), "class B { }");   // same rule, other code
        var edited = Run(RuleSource(marker, "EditedOutput"), "class B { }");  // rule changed

        Assert.False(first.CacheHit);
        Assert.Contains("class FirstOutput", first.Output);
        Assert.True(second.CacheHit);
        Assert.Contains("class FirstOutput", second.Output);
        Assert.False(edited.CacheHit);
        Assert.Contains("class EditedOutput", edited.Output);
    }

    static (bool CacheHit, string Output) Run(string ruleSource, string otherSource)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
        var compilation = GeneratorTestHelpers.CreateCompilation(otherSource)
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText(ruleSource, parseOptions, path: "Rules/CachedRule.cs"))
            .AddReferences(MetadataReference.CreateFromFile(typeof(FlexGenerators.Contracts.IGenRule).Assembly.Location));

        var (result, _) = GeneratorTestHelpers.RunGenerator(new SourceRuleGenerator(), compilation);
        var diagnostics = result.Results.SelectMany(r => r.Diagnostics).ToList();
        Assert.DoesNotContain(diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
        var output = string.Join("\n", result.Results.SelectMany(r => r.GeneratedSources)
            .Where(s => s.HintName == "FromCachedRule.g.cs").Select(s => s.SourceText.ToString()));
        return (diagnostics.Any(d => d.GetMessage() == "Rule assembly cache hit"), output);
    }
}
