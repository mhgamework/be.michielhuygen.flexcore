using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace MyCompany.Analyzers;

/// <summary>
/// Flags  implicit  string ➜ MyAssetReference  conversions whose value
/// is not present in AssetAddresses.txt (an AdditionalFile).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MyAssetReferenceStringValidationAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "MYASSET001";

    private static readonly DiagnosticDescriptor Rule = new(
        id: DiagnosticId,
        title: "Unknown asset address",
        messageFormat: "The string \"{0}\" does not match any entry in AssetAddresses.txt",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,      // change to Warning if you prefer
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(startCtx =>
        {
            // 1. Find the MyAssetReference symbol in the current compilation
            var assetRefType = startCtx.Compilation
                                       .GetTypeByMetadataName("MyNamespace.MyAssetReference");
            if (assetRefType is null)
                return;                                   // type not referenced in this project

            // 2. Load the “database” once per compilation
            var knownIds = startCtx.Options.AdditionalFiles
                               .Where(f => Path.GetFileName(f.Path)
                                            .Equals("AssetAddresses.txt",
                                                    System.StringComparison.OrdinalIgnoreCase))
                               .SelectMany(f => f.GetText(startCtx.CancellationToken)?
                                                  .Lines
                                                  .Select(l => l.ToString().Trim())
                                                  ?? Enumerable.Empty<string>())
                               .ToImmutableHashSet();

            // 3. Inspect every *implicit* conversion operation
            startCtx.RegisterOperationAction(opCtx =>
            {
                var conv = (IConversionOperation)opCtx.Operation;

                // We only care about implicit conversions to MyAssetReference
                if (!conv.IsImplicit ||
                    !SymbolEqualityComparer.Default.Equals(conv.Type, assetRefType))
                    return;

                // Only validate when the operand is a constant string
                if (conv.Operand.ConstantValue.HasValue &&
                    conv.Operand.ConstantValue.Value is string s &&
                    !knownIds.Contains(s))
                {
                    opCtx.ReportDiagnostic(
                        Diagnostic.Create(Rule, conv.Syntax.GetLocation(), s));
                }

            }, OperationKind.Conversion);
        });
    }
}
