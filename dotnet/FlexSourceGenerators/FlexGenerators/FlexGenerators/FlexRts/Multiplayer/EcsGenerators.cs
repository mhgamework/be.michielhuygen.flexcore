using FlexGenerators.PluginRules;
using FlexGenerators.Sample;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FlexGenerators;

/// <summary>
/// TODO @review ive temporarily moved the SourceRule generators here because that fixes hot reload.
/// I can keep using sourcerules for prototyping and the api is still useful, must investigate later.
/// If keep as incremental generators, investigate optimizing them using incremental filters
/// </summary>
[Generator]
public sealed class FlexEcsChecksumGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext ctx)
    {
        // TODO @review temp hack to make it only trigger for the Ecs asmdef, fix later
        var candidates = ctx.SyntaxProvider
            .CreateSyntaxProvider(static (node, _) => node is ClassDeclarationSyntax c && c.Identifier.ValueText == "EcsChecksumCalculator", 
                                  static (genCtx, _) =>
            {
                var typeDecl = (TypeDeclarationSyntax)genCtx.Node;
                var symbol = genCtx.SemanticModel.GetDeclaredSymbol(typeDecl) as INamedTypeSymbol;
                return (typeDecl, symbol);
            })
            .Where(static tuple => tuple.symbol is not null && tuple.symbol.ToDisplayString() == "Rts2.Bootstrap.EcsChecksumCalculator");

        var combined = candidates.Combine(ctx.CompilationProvider);
        
        ctx.RegisterSourceOutput(combined, (spc, data) =>
            {
                var gen = new RoslynGenContext(spc, data.Item2);
                new EcsCodeGenerator().Run(gen);
            }
        );
        ctx.RegisterSourceOutput(combined, (spc, data) =>
            {
                var gen = new RoslynGenContext(spc, data.Item2);
                new EcsChecksumCalculatorGen().Run(gen);
            }
        );
    }
}