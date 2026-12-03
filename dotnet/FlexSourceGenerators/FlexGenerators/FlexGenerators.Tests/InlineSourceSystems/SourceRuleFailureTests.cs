using System;
using System.Collections.Generic;
using System.Linq;
using FlexGenerators.SourceRules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace FlexGenerators.Tests;

/// <summary>
/// A source rule that fails is an error in the rule file: FLEXSR002 where it does not compile (a rule sees only the BCL and
/// Contracts), FLEXSR003 at the rule that throws. Not a warning without a place, with the failure showing up elsewhere as
/// missing generated types.
/// </summary>
public class SourceRuleFailureTests
{
    [Fact]
    public void A_Rule_Using_Game_Code_Is_An_Error_At_That_Line_Of_The_Rule_File()
    {
        var rule = $@"using FlexGenerators.Contracts;
using Game.Battles;

// {Guid.NewGuid():N}
[GeneratorRule]
public sealed class UsesGameCode : IGenRule
{{
    public void Run(IGenContext context) => context.AddSource(""X.g.cs"", BattleNames.First);
}}";
        var game = "namespace Game.Battles { public static class BattleNames { public const string First = \"\"; } }";

        var (diagnostics, generated) = Run(("Rules/UsesGameCode.cs", rule), ("Game.cs", game));

        var errors = diagnostics.Where(d => d.Id == "FLEXSR002").ToList();
        Assert.NotEmpty(errors);
        Assert.All(errors, e => Assert.Equal(DiagnosticSeverity.Error, e.Severity));
        Assert.All(errors, e => Assert.Equal("Rules/UsesGameCode.cs", e.Location.GetLineSpan().Path));
        Assert.Contains(errors, e => e.Location.GetLineSpan().StartLinePosition.Line == 1); // using Game.Battles;
        Assert.DoesNotContain(diagnostics, d => d.Id == "FLEXSR000");
        Assert.Empty(generated);
    }

    [Fact]
    public void A_Rule_With_A_Syntax_Error_Is_Left_To_The_Compiler()
    {
        var rule = $@"using FlexGenerators.Contracts;
// {Guid.NewGuid():N}
[GeneratorRule]
public sealed class Broken : IGenRule
{{
    public void Run(IGenContext context) => context.AddSource(""X.g.cs"", ""
}}";

        var (diagnostics, _) = Run(("Rules/Broken.cs", rule));

        Assert.DoesNotContain(diagnostics, d => d.Id.StartsWith("FLEXSR", StringComparison.Ordinal) && d.Id != "FLEXSRDEBUG");
    }

    [Fact]
    public void A_Rule_That_Throws_Is_An_Error_At_The_Rule_And_The_Other_Rules_Still_Run()
    {
        var marker = Guid.NewGuid().ToString("N");
        var throwing = $@"using FlexGenerators.Contracts;
// {marker}
[GeneratorRule]
public sealed class Throws : IGenRule
{{
    public void Run(IGenContext context) => throw new System.InvalidOperationException(""rule broke"");
}}";
        var working = $@"using FlexGenerators.Contracts;
// {marker}
[GeneratorRule]
public sealed class Works : IGenRule
{{
    public void Run(IGenContext context) => context.AddSource(""Works.g.cs"", ""public class FromWorks {{ }}"");
}}";

        var (diagnostics, generated) = Run(("Rules/Throws.cs", throwing), ("Rules/Works.cs", working));

        var error = Assert.Single(diagnostics, d => d.Id == "FLEXSR003");
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Equal("Rules/Throws.cs", error.Location.GetLineSpan().Path);
        Assert.Contains("InvalidOperationException: rule broke", error.GetMessage());
        Assert.Contains("Works.g.cs", generated);
    }

    static (List<Diagnostic> Diagnostics, List<string> Generated) Run(params (string Path, string Source)[] files)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
        var compilation = GeneratorTestHelpers.CreateCompilation("class Other { }")
            .AddSyntaxTrees(files.Select(f => CSharpSyntaxTree.ParseText(f.Source, parseOptions, path: f.Path)))
            .AddReferences(MetadataReference.CreateFromFile(typeof(FlexGenerators.Contracts.IGenRule).Assembly.Location));

        var (result, _) = GeneratorTestHelpers.RunGenerator(new SourceRuleGenerator(), compilation);
        return (result.Results.SelectMany(r => r.Diagnostics).ToList(),
            result.Results.SelectMany(r => r.GeneratedSources).Select(s => s.HintName).ToList());
    }
}
