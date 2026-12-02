using System;
using System.IO;
using System.Linq;
using FlexGenerators.SourceRules;
using Microsoft.CodeAnalysis;
using Xunit;

namespace FlexGenerators.Tests;

/// <summary>
/// Source rules compile against the BCL and Contracts references of the compilation being built, never against files of
/// the generator's own process: Hot Reload's single-file compiler has none (Assembly.Location is empty there).
/// </summary>
public class SourceRuleReferenceTests
{
    static readonly MetadataReference Contracts =
        MetadataReference.CreateFromFile(typeof(FlexGenerators.Contracts.IGenRule).Assembly.Location);

    [Fact]
    public void Rule_References_Are_The_Compilations_Own_BCL_And_Contracts()
    {
        var game = GeneratorTestHelpers.CreateCompilation("namespace Game { public class Unit { } }", "Game").ToMetadataReference();
        var compilation = GeneratorTestHelpers.CreateCompilation("class A { }").AddReferences(Contracts, game);

        var refs = SourceRuleGenerator.RuleReferences(compilation);
        var names = refs.Select(r => ((IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(r)!).Identity.Name).ToList();

        Assert.All(refs, r => Assert.Contains(r, compilation.References));
        Assert.Contains("FlexGenerators.Contracts", names);
        Assert.Contains("System.Runtime", names);
        Assert.DoesNotContain("Game", names);
    }

    [Fact]
    public void A_Compilation_Without_Contracts_Is_An_Error()
    {
        var compilation = GeneratorTestHelpers.CreateCompilation("class A { }");
        var ex = Assert.Throws<InvalidOperationException>(() => SourceRuleGenerator.RuleReferences(compilation));
        Assert.Contains("FlexGenerators.Contracts", ex.Message);
    }
}
