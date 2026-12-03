using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FlexGenerators.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class FieldOffsetRequiresUnmanagedTypeAnalyzer : DiagnosticAnalyzer
    {
        public const string DiagnosticId = "FLEX0001";

        private const string Category = "Interops";

        private static readonly LocalizableString Title = "Field with [FieldOffset] must be unmanaged";
        private static readonly LocalizableString MessageFormat = "Field '{0}' with [FieldOffset] must be of an unmanaged type; found '{1}'";
        private static readonly LocalizableString Description = "Fields that specify an explicit memory offset require unmanaged types to ensure deterministic layout.";

        private static readonly DiagnosticDescriptor Rule = new DiagnosticDescriptor(
            DiagnosticId,
            Title,
            MessageFormat,
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: Description);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeField, SymbolKind.Field);
        }

        private static void AnalyzeField(SymbolAnalysisContext context)
        {
            var fieldSymbol = (IFieldSymbol)context.Symbol;

            if (!HasFieldOffsetAttribute(fieldSymbol))
                return;

            var type = fieldSymbol.Type;
            if (type == null)
                return;

            if (type.IsUnmanagedType)
                return;

            var location = GetFieldTypeLocation(fieldSymbol) ?? fieldSymbol.Locations.FirstOrDefault();
            if (location == null)
                return;

            var typeDisplay = type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
            var diagnostic = Diagnostic.Create(Rule, location, fieldSymbol.Name, typeDisplay);
            context.ReportDiagnostic(diagnostic);
        }

        private static bool HasFieldOffsetAttribute(IFieldSymbol fieldSymbol)
        {
            foreach (var attribute in fieldSymbol.GetAttributes())
            {
                var attributeClass = attribute.AttributeClass;
                if (attributeClass == null)
                    continue;

                var fullName = attributeClass.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                if (string.Equals(fullName.TrimStart("global::".ToCharArray()), "System.Runtime.InteropServices.FieldOffsetAttribute", StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        private static Location? GetFieldTypeLocation(IFieldSymbol fieldSymbol)
        {
            var syntaxRef = fieldSymbol.DeclaringSyntaxReferences.FirstOrDefault();
            if (syntaxRef == null)
                return null;

            var syntax = syntaxRef.GetSyntax();
            if (syntax is VariableDeclaratorSyntax declarator &&
                declarator.Parent is VariableDeclarationSyntax varDecl)
            {
                return varDecl.Type?.GetLocation();
            }

            return null;
        }
    }
}

