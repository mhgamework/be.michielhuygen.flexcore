using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeRefactorings;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Text;

namespace FlexGenerators.Refactorings
{
    [ExportCodeRefactoringProvider(LanguageNames.CSharp, Name = nameof(ServiceContextGetToInjectedFieldRefactoring))]
    [Shared]
    public class ServiceContextGetToInjectedFieldRefactoring : CodeRefactoringProvider
    {
        private const string ServiceContextFullName = "Reusable.FlexContainer.ServiceContext";
        private const string InjectAttributeName = "InjectAttribute";
        private const string InjectNamespace = "Reusable.FlexContainer";

        private enum RefactorScope
        {
            ThisOccurrence,
            ContainingType,
            Document,
            Folder,
            Solution
        }

        public override async Task ComputeRefactoringsAsync(CodeRefactoringContext context)
        {
            var document = context.Document;
            var cancellationToken = context.CancellationToken;

            var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
            if (root == null)
                return;

            var node = root.FindNode(context.Span);
            var invocation = node.FirstAncestorOrSelf<InvocationExpressionSyntax>();
            if (invocation == null)
                return;

            var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
            if (semanticModel == null)
                return;

            if (!TryMatchServiceContextGet(invocation, semanticModel, out _, out var injectedType))
                return;

            if (injectedType == null)
                return;

            if (IsStaticContext(invocation))
                return;

            var containingType = invocation.FirstAncestorOrSelf<TypeDeclarationSyntax>();
            if (containingType == null || IsStatic(containingType))
                return;

            if (invocation.GetLocation().SourceTree != root.SyntaxTree)
                return;

            var serviceTypeMetadataName = injectedType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var invocationSpan = invocation.Span;
            var typeSpan = containingType.Span;
            var typeDisplayName = containingType.Identifier.ValueText;
            var serviceDisplayName = injectedType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

            var actions = new List<CodeAction>
            {
                CreateDocumentAction(
                    $"Inject field and replace all ServiceContext.Get<{serviceDisplayName}>() in {typeDisplayName}",
                    RefactorScope.ContainingType,
                    document,
                    invocationSpan: null,
                    typeSpan: typeSpan,
                    serviceTypeMetadataName: serviceTypeMetadataName,
                    equivalenceKey: "ServiceContextInjectField_Type"),

                // CreateDocumentAction(
                //     $"Inject field and replace this ServiceContext.Get<{serviceDisplayName}>() call only",
                //     RefactorScope.ThisOccurrence,
                //     document,
                //     invocationSpan,
                //     typeSpan,
                //     serviceTypeMetadataName,
                //     equivalenceKey: "ServiceContextInjectField_Single"),

                CreateDocumentAction(
                    "Inject fields and replace all ServiceContext.Get<T>() in this document",
                    RefactorScope.Document,
                    document,
                    invocationSpan: null,
                    typeSpan: null,
                    serviceTypeMetadataName: null,
                    equivalenceKey: "ServiceContextInjectField_Document")
            };

            // var folderPath = document.FilePath != null ? Path.GetDirectoryName(document.FilePath) : null;
            // if (!string.IsNullOrEmpty(folderPath))
            // {
            //     var folderName = Path.GetFileName(folderPath!.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            //     actions.Add(CreateSolutionAction(
            //         $"Inject fields and replace all ServiceContext.Get<T>() in folder '{folderName}'",
            //         RefactorScope.Folder,
            //         document,
            //         folderPath!,
            //         equivalenceKey: "ServiceContextInjectField_Folder"));
            // }
            //
            // actions.Add(CreateSolutionAction(
            //     "Inject fields and replace all ServiceContext.Get<T>() in the solution",
            //     RefactorScope.Solution,
            //     document,
            //     folderPath: null,
            //     equivalenceKey: "ServiceContextInjectField_Solution"));

            foreach (var action in actions)
            {
                context.RegisterRefactoring(action);
            }
        }

        private static CodeAction CreateDocumentAction(
            string title,
            RefactorScope scope,
            Document document,
            TextSpan? invocationSpan,
            TextSpan? typeSpan,
            string? serviceTypeMetadataName,
            string equivalenceKey)
        {
            return CodeAction.Create(
                title,
                cancellationToken => ApplyWithinDocumentAsync(document, scope, invocationSpan, typeSpan, serviceTypeMetadataName, cancellationToken),
                equivalenceKey);
        }

        private static CodeAction CreateSolutionAction(
            string title,
            RefactorScope scope,
            Document document,
            string? folderPath,
            string equivalenceKey)
        {
            return CodeAction.Create(
                title,
                cancellationToken => ApplyAcrossSolutionAsync(document, scope, folderPath, cancellationToken),
                equivalenceKey);
        }

        private static async Task<Document> ApplyWithinDocumentAsync(
            Document document,
            RefactorScope scope,
            TextSpan? invocationSpan,
            TextSpan? typeSpan,
            string? serviceTypeMetadataName,
            CancellationToken cancellationToken)
        {
            if (scope == RefactorScope.Folder || scope == RefactorScope.Solution)
                throw new ArgumentOutOfRangeException(nameof(scope), "Document application is not valid for solution scoped operations.");

            var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
            if (root == null)
                return document;

            var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
            if (semanticModel == null)
                return document;

            var invocations = GetInvocationsForScope(root, semanticModel, scope, invocationSpan, typeSpan, serviceTypeMetadataName, cancellationToken).ToImmutableArray();
            if (invocations.IsEmpty)
                return document;

            var editor = await DocumentEditor.CreateAsync(document, cancellationToken).ConfigureAwait(false);
            var changed = ProcessInvocations(editor, invocations);
            if (!changed)
                return document;

            return editor.GetChangedDocument();
        }

        private static async Task<Solution> ApplyAcrossSolutionAsync(
            Document document,
            RefactorScope scope,
            string? folderPath,
            CancellationToken cancellationToken)
        {
            if (scope != RefactorScope.Folder && scope != RefactorScope.Solution)
                throw new ArgumentOutOfRangeException(nameof(scope));

            var solution = document.Project.Solution;
            var currentSolution = solution;

            foreach (var projectId in solution.ProjectIds.ToList())
            {
                var currentProject = currentSolution.GetProject(projectId);
                if (currentProject == null)
                    continue;

                foreach (var documentId in currentProject.DocumentIds.ToList())
                {
                    var currentDocument = currentSolution.GetDocument(documentId);
                    if (currentDocument == null)
                        continue;

                    if (scope == RefactorScope.Folder)
                    {
                        if (string.IsNullOrEmpty(folderPath))
                            continue;

                        var docPath = currentDocument.FilePath;
                        if (string.IsNullOrEmpty(docPath))
                            continue;

                        if (!IsPathWithinFolder(docPath!, folderPath!))
                            continue;
                    }

                    var updatedDocument = await ApplyWithinDocumentAsync(
                        currentDocument,
                        RefactorScope.Document,
                        invocationSpan: null,
                        typeSpan: null,
                        serviceTypeMetadataName: null,
                        cancellationToken).ConfigureAwait(false);

                    if (updatedDocument != currentDocument)
                    {
                        currentSolution = updatedDocument.Project.Solution;
                    }
                }
            }

            return currentSolution;
        }

        private static IEnumerable<InvocationExpressionSyntax> GetInvocationsForScope(
            SyntaxNode root,
            SemanticModel semanticModel,
            RefactorScope scope,
            TextSpan? invocationSpan,
            TextSpan? typeSpan,
            string? serviceTypeMetadataName,
            CancellationToken cancellationToken)
        {
            switch (scope)
            {
                case RefactorScope.ThisOccurrence:
                    if (invocationSpan is TextSpan singleSpan &&
                        root.FindNode(singleSpan) is InvocationExpressionSyntax singleInvocation &&
                        IsConvertibleInvocation(singleInvocation, semanticModel, serviceTypeMetadataName))
                    {
                        yield return singleInvocation;
                    }
                    yield break;

                case RefactorScope.ContainingType:
                    if (typeSpan is TextSpan containingTypeSpan &&
                        root.FindNode(containingTypeSpan) is TypeDeclarationSyntax typeDeclaration)
                    {
                        foreach (var invocation in typeDeclaration.DescendantNodes().OfType<InvocationExpressionSyntax>())
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (IsConvertibleInvocation(invocation, semanticModel, serviceTypeMetadataName))
                                yield return invocation;
                        }
                    }
                    yield break;

                case RefactorScope.Document:
                    foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (IsConvertibleInvocation(invocation, semanticModel, requiredServiceTypeName: null))
                            yield return invocation;
                    }
                    yield break;

                default:
                    yield break;
            }
        }

        private static bool ProcessInvocations(DocumentEditor editor, ImmutableArray<InvocationExpressionSyntax> invocations)
        {
            if (invocations.IsDefaultOrEmpty)
                return false;

            var semanticModel = editor.SemanticModel;
            var typeContexts = new Dictionary<TypeDeclarationSyntax, TypeInjectionContext>(ReferenceEqualityComparer.Instance);
            var anyReplacement = false;
            var addedInjectField = false;

            foreach (var invocation in invocations)
            {
                if (!TryMatchServiceContextGet(invocation, semanticModel, out _, out var serviceType) || serviceType == null)
                    continue;

                var containingType = invocation.FirstAncestorOrSelf<TypeDeclarationSyntax>();
                if (containingType == null || IsStatic(containingType))
                    continue;

                if (IsStaticContext(invocation))
                    continue;

                if (!typeContexts.TryGetValue(containingType, out var context))
                {
                    context = new TypeInjectionContext(containingType, editor, semanticModel);
                    typeContexts.Add(containingType, context);
                }

                var fieldName = context.GetOrCreateFieldName(serviceType, out var createdField);
                addedInjectField |= createdField;

                var replacement = SyntaxFactory.IdentifierName(fieldName)
                    .WithTriviaFrom(invocation);

                editor.ReplaceNode(invocation, replacement);
                anyReplacement = true;
            }

            if (addedInjectField)
            {
                EnsureUsing(editor, InjectNamespace);
            }

            return anyReplacement;
        }

        private static bool TryMatchServiceContextGet(
            InvocationExpressionSyntax invocation,
            SemanticModel semanticModel,
            out IMethodSymbol? methodSymbol,
            out ITypeSymbol? injectedType)
        {
            methodSymbol = semanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            injectedType = null;

            if (methodSymbol == null)
                return false;

            if (!string.Equals(methodSymbol.Name, "Get", StringComparison.Ordinal))
                return false;

            if (methodSymbol.TypeArguments.Length != 1)
                return false;

            var containingType = methodSymbol.ContainingType;
            if (containingType == null)
                return false;

            var fullName = containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                .TrimStart("global::".ToCharArray());

            if (!string.Equals(fullName, ServiceContextFullName, StringComparison.Ordinal))
                return false;

            injectedType = methodSymbol.TypeArguments[0];
            return true;
        }

        private static bool IsConvertibleInvocation(
            InvocationExpressionSyntax invocation,
            SemanticModel semanticModel,
            string? requiredServiceTypeName)
        {
            if (!TryMatchServiceContextGet(invocation, semanticModel, out _, out var actualServiceType) || actualServiceType == null)
                return false;

            if (requiredServiceTypeName != null)
            {
                var actualName = actualServiceType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                if (!string.Equals(actualName, requiredServiceTypeName, StringComparison.Ordinal))
                    return false;
            }

            if (IsStaticContext(invocation))
                return false;

            var containingType = invocation.FirstAncestorOrSelf<TypeDeclarationSyntax>();
            if (containingType == null || IsStatic(containingType))
                return false;

            return true;
        }

        private static bool IsStaticContext(SyntaxNode node)
        {
            var member = node.FirstAncestorOrSelf<MemberDeclarationSyntax>();
            return member switch
            {
                BaseMethodDeclarationSyntax method => method.Modifiers.Any(SyntaxKind.StaticKeyword),
                PropertyDeclarationSyntax property => property.Modifiers.Any(SyntaxKind.StaticKeyword),
                FieldDeclarationSyntax field => field.Modifiers.Any(SyntaxKind.StaticKeyword),
                EventFieldDeclarationSyntax evt => evt.Modifiers.Any(SyntaxKind.StaticKeyword),
                _ => false
            };
        }

        private static bool IsStatic(TypeDeclarationSyntax typeDeclaration)
        {
            return typeDeclaration.Modifiers.Any(SyntaxKind.StaticKeyword);
        }

        private static void EnsureUsing(DocumentEditor editor, string namespaceName)
        {
            if (editor.OriginalRoot is not CompilationUnitSyntax root)
                return;

            if (root.Usings.Any(u => u.Name.ToString() == namespaceName))
                return;

            var updated = root.AddUsings(SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(namespaceName))
                .WithTrailingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed));

            editor.ReplaceNode(root, updated);
        }

        private static bool IsPathWithinFolder(string filePath, string folderPath)
        {
            var normalizedFolder = NormalizeFolder(folderPath);
            var normalizedFile = Path.GetFullPath(filePath);
            return normalizedFile.StartsWith(normalizedFolder, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeFolder(string folderPath)
        {
            var normalized = Path.GetFullPath(folderPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return normalized + Path.DirectorySeparatorChar;
        }

        private sealed class TypeInjectionContext
        {
            private readonly TypeDeclarationSyntax typeDeclaration;
            private readonly DocumentEditor editor;
            private readonly SemanticModel semanticModel;
            private readonly Dictionary<ITypeSymbol, string> fieldNames = new(SymbolEqualityComparer.Default);
            private readonly HashSet<string> usedFieldNames;

            public TypeInjectionContext(TypeDeclarationSyntax typeDeclaration, DocumentEditor editor, SemanticModel semanticModel)
            {
                this.typeDeclaration = typeDeclaration;
                this.editor = editor;
                this.semanticModel = semanticModel;
                usedFieldNames = typeDeclaration.Members
                    .OfType<FieldDeclarationSyntax>()
                    .SelectMany(f => f.Declaration.Variables)
                    .Select(v => v.Identifier.ValueText)
                    .ToHashSet(StringComparer.Ordinal);
            }

            public string GetOrCreateFieldName(ITypeSymbol serviceType, out bool createdField)
            {
                createdField = false;
                if (fieldNames.TryGetValue(serviceType, out var cached))
                    return cached;

                var existing = FindExistingInjectedField(typeDeclaration, serviceType, semanticModel);
                if (existing != null)
                {
                    fieldNames[serviceType] = existing;
                    return existing;
                }

                var generated = GenerateFieldName(serviceType, usedFieldNames);
                var fieldNode = CreateInjectedField(editor, serviceType, generated);
                InsertField(editor, typeDeclaration, fieldNode);

                fieldNames[serviceType] = generated;
                usedFieldNames.Add(generated);
                createdField = true;
                return generated;
            }
        }

        private static string? FindExistingInjectedField(
            TypeDeclarationSyntax typeDeclaration,
            ITypeSymbol serviceType,
            SemanticModel semanticModel)
        {
            foreach (var field in typeDeclaration.Members.OfType<FieldDeclarationSyntax>())
            {
                if (!FieldHasInjectAttribute(field, semanticModel))
                    continue;

                var fieldType = semanticModel.GetTypeInfo(field.Declaration.Type).Type;
                if (fieldType == null)
                    continue;

                if (!SymbolEqualityComparer.Default.Equals(fieldType, serviceType))
                    continue;

                var variable = field.Declaration.Variables.FirstOrDefault();
                if (variable == null)
                    continue;

                return variable.Identifier.ValueText;
            }

            return null;
        }

        private static bool FieldHasInjectAttribute(FieldDeclarationSyntax field, SemanticModel semanticModel)
        {
            foreach (var attribute in field.AttributeLists.SelectMany(a => a.Attributes))
            {
                var attributeType = semanticModel.GetTypeInfo(attribute).Type;
                if (attributeType == null)
                    continue;

                if (string.Equals(attributeType.Name, InjectAttributeName, StringComparison.Ordinal) ||
                    string.Equals(attributeType.ToDisplayString(), $"{InjectNamespace}.{InjectAttributeName}", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static string GenerateFieldName(ITypeSymbol serviceType, HashSet<string> existingNames)
        {
            var baseName = GetPreferredBaseName(serviceType);
            var uniqueName = baseName;
            var index = 2;
            while (existingNames.Contains(uniqueName))
            {
                uniqueName = $"{baseName}{index}";
                index++;
            }

            return uniqueName;
        }

        private static string GetPreferredBaseName(ITypeSymbol serviceType)
        {
            var typeName = serviceType.Name;

            if (string.Equals(typeName, "FlexDatabase", StringComparison.Ordinal))
                return "db";

            if (string.Equals(typeName, "IServiceLocator", StringComparison.Ordinal))
                return "l";

            if (typeName.EndsWith("Repository", StringComparison.Ordinal))
            {
                var trimmed = typeName.Substring(0, typeName.Length - "Repository".Length) + "Repo";
                return ToCamelCase(trimmed);
            }

            if (serviceType.TypeKind == TypeKind.Interface &&
                typeName.Length > 1 &&
                typeName[0] == 'I' &&
                char.IsUpper(typeName[1]))
            {
                typeName = typeName.Substring(1);
            }

            return ToCamelCase(typeName);
        }

        private static string ToCamelCase(string name)
        {
            if (string.IsNullOrEmpty(name))
                return name;

            if (name.Length == 1)
                return name.ToLowerInvariant();

            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }

        private static SyntaxNode CreateInjectedField(DocumentEditor editor, ITypeSymbol serviceType, string fieldName)
        {
            var typeDisplay = serviceType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
            var fieldText = $"[Inject] private {typeDisplay} {fieldName};";
            if (SyntaxFactory.ParseMemberDeclaration(fieldText) is FieldDeclarationSyntax field)
            {
                return field
                    .WithLeadingTrivia(SyntaxFactory.ElasticWhitespace("        "))
                    .WithTrailingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed);
            }

            var typeSyntax = (TypeSyntax)editor.Generator.TypeExpression(serviceType);
            var fallbackVariable = SyntaxFactory.VariableDeclarator(fieldName);
            var fallbackDeclaration = SyntaxFactory.VariableDeclaration(typeSyntax)
                .WithVariables(SyntaxFactory.SingletonSeparatedList(fallbackVariable));

            var attributeList = SyntaxFactory.AttributeList(
                    SyntaxFactory.SingletonSeparatedList(
                        SyntaxFactory.Attribute(SyntaxFactory.IdentifierName("Inject"))));

            return SyntaxFactory.FieldDeclaration(fallbackDeclaration)
                .WithAttributeLists(SyntaxFactory.SingletonList(attributeList))
                .WithModifiers(SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.PrivateKeyword)))
                .WithLeadingTrivia(SyntaxFactory.ElasticWhitespace("        "))
                .WithTrailingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed);
        }

        private static void InsertField(DocumentEditor editor, TypeDeclarationSyntax typeDeclaration, SyntaxNode fieldNode)
        {
            var members = typeDeclaration.Members;
            var injectFields = members
                .OfType<FieldDeclarationSyntax>()
                .Where(FieldHasInjectTrivia)
                .ToList();

            int insertIndex = injectFields.Count > 0
                ? members.IndexOf(injectFields.Last()) + 1
                : 0;

            editor.InsertMembers(typeDeclaration, insertIndex, new[] { fieldNode });
        }

        private static bool FieldHasInjectTrivia(FieldDeclarationSyntax field)
        {
            return field.AttributeLists.SelectMany(a => a.Attributes)
                .Any(a => a.Name.ToString().Contains("Inject", StringComparison.Ordinal));
        }
    }
}

