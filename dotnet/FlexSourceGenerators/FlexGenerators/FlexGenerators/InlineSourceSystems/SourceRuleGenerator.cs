using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using FlexGenerators.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FlexGenerators.SourceRules;

/// <summary>
/// This compiles [GeneratorRule] annotated classes INSIDE the source generator, and runs it to generate classes.
/// I had big issues using FlexGenerators.Contracts inside the generator. The solution turned out to be to include FlexGenerators.Contracts as analyzer, which makes it available
/// This implementation uses a custom AssemblyLoadContext, which links in the Contracts Assembly that the roslyn generator itself is using so we can pass types across the boundary.
/// I had to use net50 instead of netstandard20 to be able to create "isCollectible:true" assemblyloadcontexts.
/// As far as i understood, the ContractsAssembly loaded by the generator is in a collectible context, which means it can be released/disposed, so they dynamically created rules assembly must also be collectible so everything can be disposed
///
/// TODO NOTE: this will include the ENTIRE file as script, not just the specific class, we could improve this
/// EDIT TODO: i see some examples are injecting code into the target assembly before incremental gens run. Maybe this is an alternative to inject the contracts dll, but current solution is ok
/// TODO: optimize the graph to pre-filter on interfaces that the rule targets ( faster iteration)
/// TODO: Use context.SyntaxProvider.ForAttributeWithMetadataName
/// 
/// </summary>
[Generator]
public sealed class SourceRuleGenerator : IIncrementalGenerator
{
    // Set to true to enable debug diagnostic messages
    private const bool ENABLE_DEBUG_LOGGING = true;

    // ✅ SAFE: Can use types in method bodies, during execution
    // ❌ NOT SAFE: Cannot use typeof() in static field initializers or static constructors
    //    (e.g., private static readonly Type T = typeof(IGenRule); would crash)

    private static void DebugLog(SourceProductionContext spc, string message, DiagnosticSeverity diagnosticSeverity)
    {
        if (!ENABLE_DEBUG_LOGGING)
            return;

        var descriptor = new DiagnosticDescriptor(
            "FLEXSRDEBUG",
            "Debug",
            message,
            "FlexGenerators.Debug",
            diagnosticSeverity,
            isEnabledByDefault: true);
        spc.ReportDiagnostic(Diagnostic.Create(descriptor, Location.None));
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var ruleFilesPlain = context.SyntaxProvider
            .ForAttributeWithMetadataName("FlexGenerators.Contracts.GeneratorRuleAttribute", (_, _) => true,
                                          static (ctx, _) => ctx.TargetNode.SyntaxTree.FilePath)
            .Where(path => path is not null)
            .Select((path, _) => path!);
        // var ruleFilesInterface = context.SyntaxProvider
        //     .ForAttributeWithMetadataName("FlexGenerators.Contracts.GeneratorRuleAttribute", (_, _) => true,
        //                                   static (ctx, _) => ctx.TargetNode.SyntaxTree.FilePath)
        //     .Where(path => path is not null)
        //     .Select((path, _) => path!);
        var ruleFiles = ruleFilesPlain//ImmutableArray.Create(ruleFilesInterface, ruleFilesPlain)
            .Collect()
            .Select((paths, _) => paths.Distinct(StringComparer.OrdinalIgnoreCase).ToImmutableArray());

        //TODO: how does this even cache the execution? Not sure how it knows to regen as we are using filenames? I think its just doing it again for every compile due to CompilationProvider changing?
        
        IncrementalValueProvider<(Compilation Left, ImmutableArray<string> Right)> combined = context.CompilationProvider.Combine(ruleFiles);

        context.RegisterSourceOutput(combined, (spc, data) =>
        {
            var (compilation, files) = data;

            DebugLog(spc, $"=== Generator executing ===", DiagnosticSeverity.Info);
            DebugLog(spc, $"Compilation: {compilation.AssemblyName}", DiagnosticSeverity.Info);
            DebugLog(spc, $"Syntax trees: {compilation.SyntaxTrees.Count()}", DiagnosticSeverity.Info);
            DebugLog(spc, $"Rule files found: {files.Length}", DiagnosticSeverity.Info);

            if (files.IsDefaultOrEmpty)
            {
                DebugLog(spc, "No rule files found, exiting", DiagnosticSeverity.Info);
                return;
            }

            foreach (var file in files)
            {
                DebugLog(spc, $"Rule file: {file}", DiagnosticSeverity.Info);
            }

            try
            {
                CompileAndExecute(spc, compilation, files);
            }
            catch (Exception ex)
            {
                // DebugLog(spc, $"ERROR: {ex.GetType().Name}: {ex.Message}", DiagnosticSeverity.Info);

                // var descriptor = new DiagnosticDescriptor(
                //     "FLEXSR000",
                //     "Source rule processing failed",
                //     ex.Message,
                //     "FlexGenerators.SourceRules",
                //     DiagnosticSeverity.Error,
                //     true);
                // spc.ReportDiagnostic(Diagnostic.Create(descriptor, Location.None));
            }
        });
    }

    // private static IncrementalValueProvider<ImmutableArray<string>> getRulesFilesPTComplicado(IncrementalGeneratorInitializationContext context)
    // {
    //     return context.SyntaxProvider
    //         .CreateSyntaxProvider(
    //             static (node, _) => node is ClassDeclarationSyntax cds && cds.AttributeLists.Count > 0,
    //             static (ctx, _) =>
    //             {
    //                 var cds = (ClassDeclarationSyntax)ctx.Node;
    //                 var model = ctx.SemanticModel;
    //
    //                 foreach (var list in cds.AttributeLists)
    //                 foreach (var attr in list.Attributes)
    //                 {
    //                     var symbolInfo = model.GetSymbolInfo(attr);
    //                     if (symbolInfo.Symbol is IMethodSymbol methodSymbol)
    //                     {
    //                         var attrType = methodSymbol.ContainingType;
    //                         var attrFullName = attrType.ToDisplayString();
    //                         if (attrFullName.EndsWith("GeneratorRuleAttribute", StringComparison.Ordinal) ||
    //                             attrFullName == "FlexGenerators.Contracts.GeneratorRuleAttribute")
    //                         {
    //                             var filePath = cds.SyntaxTree.FilePath;
    //                             if (string.IsNullOrEmpty(filePath))
    //                             {
    //                                 filePath = $"synthetic_{cds.SyntaxTree.GetText().ToString().GetHashCode()}.cs";
    //                             }
    //
    //                             return filePath;
    //                         }
    //                     }
    //
    //                     var name = attr.Name.ToString();
    //                     if (IsGeneratorRuleName(name))
    //                     {
    //                         var filePath = cds.SyntaxTree.FilePath;
    //                         if (string.IsNullOrEmpty(filePath))
    //                         {
    //                             filePath = $"synthetic_{cds.SyntaxTree.GetText().ToString().GetHashCode()}.cs";
    //                         }
    //
    //                         return filePath;
    //                     }
    //                 }
    //
    //                 return null;
    //             })
    //         .Where(path => path is not null)
    //         .Select((path, _) => path!)
    //         .Collect()
    //         .Select((paths, _) => paths.Distinct(StringComparer.OrdinalIgnoreCase).ToImmutableArray());
    // }
    //
    // private static bool IsGeneratorRuleName(string name)
    // {
    //     if (string.IsNullOrWhiteSpace(name)) return false;
    //     name = name.Trim();
    //     var simple = name.Contains('.') ? name.Split('.').Last().Trim() : name;
    //     var normalized = simple.EndsWith("Attribute", StringComparison.Ordinal)
    //         ? simple.Substring(0, simple.Length - 9)
    //         : simple;
    //     return string.Equals(normalized, "GeneratorRule", StringComparison.OrdinalIgnoreCase);
    // }

    private static void CompileAndExecute(
        SourceProductionContext spc,
        Compilation compilation,
        ImmutableArray<string> filePaths)
    {
        DebugLog(spc, "CompileAndExecute: Starting", DiagnosticSeverity.Info);

        var byPath = compilation.SyntaxTrees
            .GroupBy(t => t.FilePath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var bySyntheticPath = new Dictionary<string, SyntaxTree>(StringComparer.OrdinalIgnoreCase);
        foreach (var tree in compilation.SyntaxTrees)
        {
            if (string.IsNullOrEmpty(tree.FilePath))
            {
                var synthetic = $"synthetic_{tree.GetText(spc.CancellationToken)?.ToString().GetHashCode()}.cs";
                bySyntheticPath[synthetic] = tree;
            }
        }

        var parseOptions = compilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions
                           ?? new CSharpParseOptions(LanguageVersion.Latest);

        var texts = new List<string>();
        foreach (var path in filePaths)
        {
            if (string.IsNullOrEmpty(path))
                continue;

            if (!byPath.TryGetValue(path, out var tree) && !bySyntheticPath.TryGetValue(path, out tree))
            {
                DebugLog(spc, $"Could not find tree for path: {path}", DiagnosticSeverity.Info);
                continue;
            }

            var text = tree.GetText(spc.CancellationToken)?.ToString();
            if (!string.IsNullOrEmpty(text))
                texts.Add(text!);
        }

        DebugLog(spc, $"Extracted {texts.Count} source texts", DiagnosticSeverity.Info);

        if (texts.Count == 0)
        {
            DebugLog(spc, "No texts extracted, exiting", DiagnosticSeverity.Info);
            return;
        }

        var ruleTrees = texts.Select(t => CSharpSyntaxTree.ParseText(t, parseOptions));

        var refs = new List<MetadataReference>
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Attribute).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(List<>).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(ArrayList).Assembly.Location)
        };


        var tpa = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES");
        if (!string.IsNullOrEmpty(tpa))
        {
            foreach (var path in tpa.Split(new[] { Path.PathSeparator }, StringSplitOptions.RemoveEmptyEntries))
            {
                var fileName = Path.GetFileNameWithoutExtension(path);
                if (string.Equals(fileName, "System.Runtime", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fileName, "netstandard", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fileName, "System.Collections", StringComparison.OrdinalIgnoreCase)
                    )
                {
#pragma warning disable RS1035
                    refs.Add(MetadataReference.CreateFromFile(path));
#pragma warning restore RS1035
                }
            }
        }


        var contractsAsm = typeof(IGenRule).Assembly;
        if (string.IsNullOrEmpty(contractsAsm.Location))
            throw new InvalidOperationException("Contracts assembly has no location");

        DebugLog(spc, $"Contracts assembly: {contractsAsm.Location}", DiagnosticSeverity.Info);
        refs.Add(MetadataReference.CreateFromFile(contractsAsm.Location));

        DebugLog(spc, $"Creating compilation with {refs.Count} references", DiagnosticSeverity.Info);
        var ruleCompilation = CSharpCompilation.Create(
            assemblyName: "Flex.DynamicRules." + Guid.NewGuid().ToString("N"),
            syntaxTrees: ruleTrees,
            references: refs,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var pe = new MemoryStream();
        DebugLog(spc, "Emitting compilation...", DiagnosticSeverity.Info);
        var emit = ruleCompilation.Emit(pe);
        if (!emit.Success)
        {
            var messages = string.Join("; ", emit.Diagnostics
                                           .Where(d => d.Severity == DiagnosticSeverity.Error)
                                           .Select(d => d.ToString()));
            DebugLog(spc, $"Compilation failed: {messages}", DiagnosticSeverity.Info);
            throw new InvalidOperationException($"Failed to compile source rules: {messages}");
        }

        DebugLog(spc, "Compilation successful", DiagnosticSeverity.Info);
        pe.Position = 0;

        var flexGeneratorsAsm = typeof(FlexGenerators.PluginRules.RoslynGenContext).Assembly;
        DebugLog(spc, $"FlexGenerators assembly: {flexGeneratorsAsm.Location ?? "no location"}", DiagnosticSeverity.Info);

        var alc = new RuleAssemblyLoadContext(contractsAsm, flexGeneratorsAsm);
        DebugLog(spc, "Loading assembly from stream...", DiagnosticSeverity.Info);
        var asm = alc.LoadFromStream(pe);
        DebugLog(spc, $"Assembly loaded: {asm.FullName}", DiagnosticSeverity.Info);

        DebugLog(spc, "Getting types from assembly...", DiagnosticSeverity.Info);
        var allTypes = asm.GetTypes();
        DebugLog(spc, $"Found {allTypes.Length} total types", DiagnosticSeverity.Info);

        var ruleTypes = allTypes
            .Where(t => !t.IsAbstract && !t.IsInterface)
            .Where(t => typeof(IGenRule).IsAssignableFrom(t))
            .Where(t => t.IsDefined(typeof(GeneratorRuleAttribute), inherit: false))
            .ToList();

        DebugLog(spc, $"Found {ruleTypes.Count} rule types", DiagnosticSeverity.Info);
        foreach (var type in ruleTypes)
        {
            DebugLog(spc, $"  - {type.FullName}", DiagnosticSeverity.Info);
        }

        if (ruleTypes.Count == 0)
        {
            DebugLog(spc, "No rule types found, exiting", DiagnosticSeverity.Info);
            return;
        }

        var genContext = new FlexGenerators.PluginRules.RoslynGenContext(spc, compilation);
        foreach (var type in ruleTypes)
        {
            DebugLog(spc, $"Executing rule: {type.FullName}", DiagnosticSeverity.Info);

            var runMethod = type.GetMethod("Run", BindingFlags.Public | BindingFlags.Instance);
            if (runMethod == null)
            {
                DebugLog(spc, $"  ERROR: No Run method found", DiagnosticSeverity.Info);
                continue;
            }

            var instance = Activator.CreateInstance(type);
            if (instance == null)
            {
                DebugLog(spc, $"  ERROR: Failed to create instance", DiagnosticSeverity.Info);
                continue;
            }

            DebugLog(spc, $"  Invoking Run method...", DiagnosticSeverity.Info);
            runMethod.Invoke(instance, new object[] { genContext });
            DebugLog(spc, $"  Rule executed successfully", DiagnosticSeverity.Info);
        }

        DebugLog(spc, "=== CompileAndExecute: Complete ===", DiagnosticSeverity.Info);
    }

    private sealed class RuleAssemblyLoadContext : AssemblyLoadContext
    {
        private readonly Assembly _contracts;
        private readonly Assembly? _flexGenerators;

        public RuleAssemblyLoadContext(Assembly contracts, Assembly? flexGenerators = null)
            : base(isCollectible: true)
        {
            _contracts = contracts;
            _flexGenerators = flexGenerators;
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName == null || string.IsNullOrEmpty(assemblyName.Name))
                return null;

            var contractsName = _contracts.GetName().Name;
            if (string.Equals(assemblyName.Name, contractsName, StringComparison.OrdinalIgnoreCase))
            {
                // Return the original assembly reference - preserves type identity
                // This works because both contexts are non-collectible
                return _contracts;
            }

            // if (_flexGenerators != null)
            // {
            //     var flexGenName = _flexGenerators.GetName().Name;
            //     if (string.Equals(assemblyName.Name, flexGenName, StringComparison.OrdinalIgnoreCase))
            //     {
            //         // Return the original assembly reference - preserves type identity
            //         return _flexGenerators;
            //     }
            // }

            // For other assemblies, try default context (also non-collectible)
            try
            {
                return AssemblyLoadContext.Default.LoadFromAssemblyName(assemblyName);
            }
            catch (Exception ex)
            {
                throw ex;
            }

            // if (assemblyName == null || string.IsNullOrEmpty(assemblyName.Name))
            //     return null;
            //
            // var contractsName = _contracts.GetName().Name;
            // if (string.Equals(assemblyName.Name, contractsName, StringComparison.OrdinalIgnoreCase))
            // {
            //     // if (!string.IsNullOrEmpty(_contracts.Location))
            //     //     return LoadFromAssemblyPath(_contracts.Location);
            //     return _contracts;
            // }
            //
            // if (_flexGenerators != null)
            // {
            //     var flexGenName = _flexGenerators.GetName().Name;
            //     if (string.Equals(assemblyName.Name, flexGenName, StringComparison.OrdinalIgnoreCase))
            //     {
            //         if (!string.IsNullOrEmpty(_flexGenerators.Location))
            //             return LoadFromAssemblyPath(_flexGenerators.Location);
            //         return _flexGenerators;
            //     }
            // }
            //
            // return null;
        }
    }
}