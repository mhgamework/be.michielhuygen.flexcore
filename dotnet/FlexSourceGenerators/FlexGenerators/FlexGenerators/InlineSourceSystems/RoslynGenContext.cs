using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using FlexGenerators.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FlexGenerators.PluginRules;

/// <summary>
/// Implements IGenContext using Roslyn's SourceProductionContext.
/// This bridges the user-facing API (IGenContext) with Roslyn internals.
/// </summary>
internal sealed class RoslynGenContext : IGenContext
{
    private readonly SourceProductionContext _context;
    private readonly Compilation _compilation;
    private const string DefaultDiagnosticId = "FLEXGEN001";

    public RoslynGenContext(SourceProductionContext context, Compilation compilation)
    {
        _context = context;
        _compilation = compilation ?? throw new ArgumentNullException(nameof(compilation));
    }

    public void AddSource(string hintName, string sourceCode)
    {
        _context.AddSource(hintName, SourceText.From(sourceCode, Encoding.UTF8));
    }

    public IEnumerable<ITypeInfo> GetAllTypes()
    {
        return GetAllTypesRecursive(_compilation.GlobalNamespace);
    }

    private IEnumerable<ITypeInfo> GetAllTypesRecursive(INamespaceSymbol ns)
    {
        foreach (var member in ns.GetMembers())
        {
            if (member is INamedTypeSymbol type)
            {
                yield return new RoslynTypeInfo(type);

                // Recursively get nested types
                foreach (var nestedType in GetNestedTypes(type))
                {
                    yield return nestedType;
                }
            }
            else if (member is INamespaceSymbol childNamespace)
            {
                foreach (var childType in GetAllTypesRecursive(childNamespace))
                {
                    yield return childType;
                }
            }
        }
    }

    private IEnumerable<ITypeInfo> GetNestedTypes(INamedTypeSymbol type)
    {
        foreach (var member in type.GetTypeMembers())
        {
            yield return new RoslynTypeInfo(member);

            foreach (var nestedType in GetNestedTypes(member))
            {
                yield return nestedType;
            }
        }
    }

    public IEnumerable<ITypeInfo> GetTypesWithAttribute(string attributeName)
    {
        var nameWithoutSuffix = attributeName.EndsWith("Attribute")
            ? attributeName.Substring(0, attributeName.Length - "Attribute".Length)
            : attributeName;

        return GetAllTypes().Where(t => t.HasAttribute(nameWithoutSuffix));
    }

    public void ReportDiagnostic(Contracts.DiagnosticSeverity2 severity, string message, string? location = null)
    {
        ReportCore(severity, DefaultDiagnosticId, message, Location.None);
    }

    public void ReportDiagnostic(Contracts.DiagnosticSeverity2 severity, string id, string message, string? location = null)
    {
        ReportCore(severity, string.IsNullOrWhiteSpace(id) ? DefaultDiagnosticId : id, message, Location.None);
    }

    private static Location GetDeclarationLocation(ISymbol symbol, System.Threading.CancellationToken ct)
    {
        var syntax = symbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(ct);
        if (syntax is null)
            return symbol.Locations.FirstOrDefault() ?? Location.None;

        return syntax switch
        {
            TypeDeclarationSyntax t => t.Identifier.GetLocation(),
            EnumDeclarationSyntax e => e.Identifier.GetLocation(),
            DelegateDeclarationSyntax d => d.Identifier.GetLocation(),
            MethodDeclarationSyntax m => m.Identifier.GetLocation(),
            PropertyDeclarationSyntax p => p.Identifier.GetLocation(),
            VariableDeclaratorSyntax v => v.Identifier.GetLocation(),
            ParameterSyntax par => par.Identifier.GetLocation(),
            _ => syntax.GetLocation()
        };
    }

    private void ReportCore(Contracts.DiagnosticSeverity2 severity, string id, string message, Location location)
    {
        var roslynSeverity = severity switch
        {
            Contracts.DiagnosticSeverity2.Hidden => DiagnosticSeverity.Hidden,
            Contracts.DiagnosticSeverity2.Info => DiagnosticSeverity.Info,
            Contracts.DiagnosticSeverity2.Warning => DiagnosticSeverity.Warning,
            Contracts.DiagnosticSeverity2.Error => DiagnosticSeverity.Error,
            _ => DiagnosticSeverity.Info
        };

        var descriptor = new DiagnosticDescriptor(
            id: string.IsNullOrWhiteSpace(id) ? DefaultDiagnosticId : id,
            title: "Plugin Rule Message",
            messageFormat: "{0}",
            category: "FlexGenerators.PluginRules",
            defaultSeverity: roslynSeverity,
            isEnabledByDefault: true);

        _context.ReportDiagnostic(Diagnostic.Create(descriptor, location, message));
    }

    public void ReportDiagnostic(Contracts.DiagnosticSeverity2 severity, string message, Contracts.ITypeInfo type)
    {
        var loc = (type as RoslynTypeInfo) is { } rt
            ? GetDeclarationLocation(rt.UnderlyingSymbol, _context.CancellationToken)
            : Location.None;
        ReportCore(severity, DefaultDiagnosticId, message, loc);
    }

    public void ReportDiagnostic(Contracts.DiagnosticSeverity2 severity, string id, string message, Contracts.ITypeInfo type)
    {
        var loc = (type as RoslynTypeInfo) is { } rt
            ? GetDeclarationLocation(rt.UnderlyingSymbol, _context.CancellationToken)
            : Location.None;
        ReportCore(severity, string.IsNullOrWhiteSpace(id) ? DefaultDiagnosticId : id, message, loc);
    }

    public void ReportDiagnostic(Contracts.DiagnosticSeverity2 severity, string message, Contracts.IFieldInfo field)
    {
        var loc = (field as RoslynFieldInfo) is { } rf
            ? GetDeclarationLocation(rf.UnderlyingSymbol, _context.CancellationToken)
            : Location.None;
        ReportCore(severity, DefaultDiagnosticId, message, loc);
    }

    public void ReportDiagnostic(Contracts.DiagnosticSeverity2 severity, string id, string message, Contracts.IFieldInfo field)
    {
        var loc = (field as RoslynFieldInfo) is { } rf
            ? GetDeclarationLocation(rf.UnderlyingSymbol, _context.CancellationToken)
            : Location.None;
        ReportCore(severity, string.IsNullOrWhiteSpace(id) ? DefaultDiagnosticId : id, message, loc);
    }

    public void ReportDiagnostic(Contracts.DiagnosticSeverity2 severity, string message, Contracts.IMethodInfo method)
    {
        var loc = (method as RoslynMethodInfo) is { } rm
            ? GetDeclarationLocation(rm.UnderlyingSymbol, _context.CancellationToken)
            : Location.None;
        ReportCore(severity, DefaultDiagnosticId, message, loc);
    }

    public void ReportDiagnostic(Contracts.DiagnosticSeverity2 severity, string id, string message, Contracts.IMethodInfo method)
    {
        var loc = (method as RoslynMethodInfo) is { } rm
            ? GetDeclarationLocation(rm.UnderlyingSymbol, _context.CancellationToken)
            : Location.None;
        ReportCore(severity, string.IsNullOrWhiteSpace(id) ? DefaultDiagnosticId : id, message, loc);
    }

    public void ReportDiagnostic(Contracts.DiagnosticSeverity2 severity, string message, Contracts.IPropertyInfo property)
    {
        var loc = (property as RoslynPropertyInfo) is { } rp
            ? GetDeclarationLocation(rp.UnderlyingSymbol, _context.CancellationToken)
            : Location.None;
        ReportCore(severity, DefaultDiagnosticId, message, loc);
    }

    public void ReportDiagnostic(Contracts.DiagnosticSeverity2 severity, string id, string message, Contracts.IPropertyInfo property)
    {
        var loc = (property as RoslynPropertyInfo) is { } rp
            ? GetDeclarationLocation(rp.UnderlyingSymbol, _context.CancellationToken)
            : Location.None;
        ReportCore(severity, string.IsNullOrWhiteSpace(id) ? DefaultDiagnosticId : id, message, loc);
    }
}

