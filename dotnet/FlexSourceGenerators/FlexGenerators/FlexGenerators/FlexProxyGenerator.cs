using System;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Flex.Generators;

/// <summary>
/// This is an example, can use for reference but not used atm
/// </summary>
[Generator]
public sealed class FlexProxyGenerator : IIncrementalGenerator
{
    private const string InterfaceName = "IFlexComponentExample"; // simple name is enough

    public void Initialize(IncrementalGeneratorInitializationContext ctx)
    {
        // ───────────────────────────────────────────────────────────────────────────
        // 1.  SYNTAX PRE-FILTER  – super cheap: only classes with a base list
        // ───────────────────────────────────────────────────────────────────────────
        var classCandidates = ctx.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax c && c.BaseList is not null,
                static (genCtx, _) =>
                {
                    var classDecl = (ClassDeclarationSyntax)genCtx.Node;
                    var symbol = genCtx.SemanticModel.GetDeclaredSymbol(classDecl) as INamedTypeSymbol;
                    return (classDecl, symbol);
                })
            .Where(static tuple => tuple.symbol is not null);

        // ───────────────────────────────────────────────────────────────────────────
        // 2.  SEMANTIC FILTER – keep only classes that implement IFlexComponentExample
        // ───────────────────────────────────────────────────────────────────────────
        var flexClasses =
            classCandidates.Where(static tuple => ImplementsIFlexComponentExample(tuple.symbol!));

        // ───────────────────────────────────────────────────────────────────────────
        // 3.  CODE GENERATION
        // ───────────────────────────────────────────────────────────────────────────
        ctx.RegisterSourceOutput(flexClasses, static (spc, data) =>
        {
            var (_, symbol) = data;
            var source = GenerateProxyFor(symbol!);
            spc.AddSource($"{symbol!.Name}.FlexProxy.g.cs", SourceText.From(source, Encoding.UTF8));
        });
    }

    // ─────────────────────────── helpers ───────────────────────────

    private static bool ImplementsIFlexComponentExample(INamedTypeSymbol symbol)
    {
        if (symbol.TypeKind != TypeKind.Class || symbol.IsAbstract) return false;

        foreach (var iface in symbol.AllInterfaces)
        {
            if (iface.Name.Equals(InterfaceName, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static string GenerateProxyFor(INamedTypeSymbol target)
    {
        var ns = target.ContainingNamespace.IsGlobalNamespace
                 ? null
                 : target.ContainingNamespace.ToDisplayString();

        var tgtName  = target.Name;
        var proxyName = tgtName + "Proxy";

        var sb = new StringBuilder();

        if (ns is not null)
        {
            sb.AppendLine($"namespace {ns}");
            sb.AppendLine("{");
            sb.AppendLine();
        }

        sb.AppendLine($"public sealed class {proxyName}");
        sb.AppendLine("{");
        sb.AppendLine($"    private readonly {tgtName} _target;");
        sb.AppendLine();
        sb.AppendLine($"    public {proxyName}({tgtName} target) => _target = target;");
        sb.AppendLine();

        // Generate a property for each *instance* field
        foreach (var field in target.GetMembers().OfType<IFieldSymbol>()
                                    .Where(f => !f.IsStatic))
        {
            var fieldType     = field.Type.ToDisplayString();
            var fieldName     = field.Name;
            var propertyName  = char.ToUpper(fieldName[0]) + fieldName.Substring(1);

            sb.AppendLine($"    public {fieldType} {propertyName}");
            sb.AppendLine("    {");
            sb.AppendLine($"        get => _target.{fieldName};");

            if (!field.IsReadOnly)
                sb.AppendLine($"        set => _target.{fieldName} = value;");

            sb.AppendLine("    }");
            sb.AppendLine();
        }

        sb.AppendLine("}");
        sb.AppendLine("}");

        return sb.ToString();
    }
}
