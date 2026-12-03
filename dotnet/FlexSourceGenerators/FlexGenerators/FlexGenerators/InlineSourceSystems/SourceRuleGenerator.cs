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
using FlexGenerators.PluginRules;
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

            // Rules from referenced assemblies, only the ones this assembly names: [assembly: UseGeneratorRules(typeof(X))].
            RunNamedRules(spc, compilation);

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
                ReportFailure(spc, "FLEXSR000", "source rules", ex);
            }
        });
    }

    /// <summary>A failing rule must not disappear: one diagnostic with the exception, the other rules still run.</summary>
    private static void ReportFailure(SourceProductionContext spc, string id, string what, Exception ex,
        DiagnosticSeverity severity = DiagnosticSeverity.Warning)
    {
        if (ex is TargetInvocationException { InnerException: not null } tie) ex = tie.InnerException;
        var descriptor = new DiagnosticDescriptor(id, "Source rule failed", "{0} failed: {1}", "FlexGenerators.SourceRules",
            severity, isEnabledByDefault: true);
        spc.ReportDiagnostic(Diagnostic.Create(descriptor, Location.None, what, $"{ex.GetType().Name}: {ex.Message}"));
    }

    // Loaded rule assemblies by path, reloaded when the file changes (a rule edit recompiles the rule assembly).
    private static readonly Dictionary<string, (DateTime Stamp, RuleAssemblyLoadContext Context, Assembly Assembly)> ReferencedRuleAssemblies =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Runs the rules this assembly names in [assembly: UseGeneratorRules(typeof(...))]. Only the named types run and only
    /// their assemblies are loaded; nothing else among the references is looked at.
    /// </summary>
    private static void RunNamedRules(SourceProductionContext spc, Compilation compilation)
    {
        var named = compilation.Assembly.GetAttributes()
            .Where(a => a.AttributeClass?.ToDisplayString() == "FlexGenerators.Contracts.UseGeneratorRulesAttribute")
            .SelectMany(a => a.ConstructorArguments.Length == 1 && a.ConstructorArguments[0].Kind == TypedConstantKind.Array
                ? a.ConstructorArguments[0].Values
                : ImmutableArray<TypedConstant>.Empty)
            .Select(v => v.Value as INamedTypeSymbol)
            .Where(t => t != null)
            .Distinct(SymbolEqualityComparer.Default)
            .Cast<INamedTypeSymbol>()
            .ToList();
        if (named.Count == 0) return;

        RoslynGenContext? genContext = null;
        foreach (var rule in named)
        {
            var name = rule.ToDisplayString();
            try
            {
                // A rule in this assembly's own source already runs as a source rule.
                if (SymbolEqualityComparer.Default.Equals(rule.ContainingAssembly, compilation.Assembly))
                    throw new InvalidOperationException("it is declared in this assembly, where it already runs as a source rule; name only rules from referenced assemblies");

                var reference = compilation.References
                    .FirstOrDefault(r => SymbolEqualityComparer.Default.Equals(compilation.GetAssemblyOrModuleSymbol(r), rule.ContainingAssembly));
                // Unity's Bee passes built files; Hot Reload compiles the solution in a Roslyn workspace, where a project
                // reference is the referenced project's compilation.
                var (assembly, from) = reference switch
                {
                    PortableExecutableReference { FilePath: { } file } => (LoadReferenced(ImplementationPath(file)), ImplementationPath(file)),
                    CompilationReference c => (LoadCompiled(c.Compilation), "compilation " + c.Compilation.AssemblyName),
                    _ => throw new InvalidOperationException($"no file or compilation for its assembly {rule.ContainingAssembly.Name}")
                };
                var type = assembly.GetType(MetadataName(rule), throwOnError: true)!;
                if (!typeof(IGenRule).IsAssignableFrom(type) || !type.IsDefined(typeof(GeneratorRuleAttribute), inherit: false))
                    throw new InvalidOperationException("it is not a [GeneratorRule] IGenRule");

                DebugLog(spc, $"Named rule: {name} from {from}", DiagnosticSeverity.Info);
                genContext ??= new RoslynGenContext(spc, compilation);
                ((IGenRule)Activator.CreateInstance(type)!).Run(genContext);
            }
            catch (Exception ex)
            {
                // Named on purpose, so a rule that can't run fails the build.
                ReportFailure(spc, "FLEXSR001", $"rule {name} named in UseGeneratorRules", ex, DiagnosticSeverity.Error);
            }
        }
    }

    /// <summary>The reflection name: Namespace.Outer+Inner`1.</summary>
    private static string MetadataName(INamedTypeSymbol type)
    {
        var name = type.MetadataName;
        for (var c = type.ContainingType; c != null; c = c.ContainingType) name = c.MetadataName + "+" + name;
        return type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + name : name;
    }

    /// <summary>
    /// A build can hand the compiler a reference assembly (no method bodies, Unity's Bee writes X.ref.dll next to X.dll);
    /// rules need the implementation next to it.
    /// </summary>
    private static string ImplementationPath(string path)
    {
        const string refSuffix = ".ref.dll";
        if (!path.EndsWith(refSuffix, StringComparison.OrdinalIgnoreCase)) return path;
        var implementation = path.Substring(0, path.Length - refSuffix.Length) + ".dll";
#pragma warning disable RS1035
        return File.Exists(implementation) ? implementation : path;
#pragma warning restore RS1035
    }

    /// <summary>Loaded from bytes, so the file is never locked and a rebuilt rule assembly is picked up on the next run.</summary>
    private static Assembly LoadReferenced(string path)
    {
#pragma warning disable RS1035
        var stamp = File.GetLastWriteTimeUtc(path);
        lock (ReferencedRuleAssemblies)
        {
            if (ReferencedRuleAssemblies.TryGetValue(path, out var cached))
            {
                if (cached.Stamp == stamp) return cached.Assembly;
                cached.Context.Unload();
            }

            var context = new RuleAssemblyLoadContext(typeof(IGenRule).Assembly, typeof(FlexGenerators.PluginRules.RoslynGenContext).Assembly);
            var assembly = context.LoadFromStream(new MemoryStream(File.ReadAllBytes(path)));
            ReferencedRuleAssemblies[path] = (stamp, context, assembly);
            return assembly;
        }
#pragma warning restore RS1035
    }

    /// <summary>
    /// A referenced project's compilation, emitted in memory once per compilation object: a workspace reuses the object
    /// while that project is unchanged. The entry, and with it the collectible load context, goes when the compilation does.
    /// </summary>
    private static Assembly LoadCompiled(Compilation referenced)
    {
        lock (CompiledReferences)
        {
            if (CompiledReferences.TryGetValue(referenced, out var cached)) return cached;

            using var pe = new MemoryStream();
            var emit = referenced.Emit(pe);
            if (!emit.Success)
                throw new InvalidOperationException($"its assembly {referenced.AssemblyName} does not compile: " +
                    string.Join("; ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(5)));
            pe.Position = 0;
            var context = new RuleAssemblyLoadContext(typeof(IGenRule).Assembly, typeof(FlexGenerators.PluginRules.RoslynGenContext).Assembly);
            var assembly = context.LoadFromStream(pe);
            CompiledReferences.Add(referenced, assembly);
            return assembly;
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, Assembly> CompiledReferences = new();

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

        // The rule files' own trees: a rule compile error then points into the rule file.
        var trees = new List<SyntaxTree>();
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
            if (string.IsNullOrEmpty(text))
                continue;
            trees.Add(tree);
            texts.Add(text!);
        }

        DebugLog(spc, $"Extracted {texts.Count} source texts", DiagnosticSeverity.Info);

        if (texts.Count == 0)
        {
            DebugLog(spc, "No texts extracted, exiting", DiagnosticSeverity.Info);
            return;
        }

        // The rule texts rarely change between compiles: reuse the compiled rule assembly while they are the same.
        var key = RuleSetKey(texts, parseOptions);
        Assembly asm;
        lock (CompiledRuleAssemblies)
        {
            if (CompiledRuleAssemblies.TryGetValue(key, out var cached))
            {
                DebugLog(spc, "Rule assembly cache hit", DiagnosticSeverity.Info);
                CompiledRuleOrder.Remove(key);
                CompiledRuleOrder.AddLast(key);
                asm = cached.Assembly;
            }
            else
            {
                // Not cached when it fails: the errors are reported again on every run until the rule is fixed.
                if (CompileRuleAssembly(spc, compilation, trees) is not { } compiled)
                    return;
                CompiledRuleAssemblies[key] = compiled;
                CompiledRuleOrder.AddLast(key);
                asm = compiled.Assembly;
                // Least recently used out: an edited rule set leaves its old assembly behind once.
                while (CompiledRuleOrder.Count > MaxCompiledRuleAssemblies)
                {
                    var oldest = CompiledRuleOrder.First!.Value;
                    CompiledRuleOrder.RemoveFirst();
                    CompiledRuleAssemblies[oldest].Context.Unload();
                    CompiledRuleAssemblies.Remove(oldest);
                }
            }
        }

        RunRuleTypes(spc, compilation, asm);
        DebugLog(spc, "=== CompileAndExecute: Complete ===", DiagnosticSeverity.Info);
    }

    // Compiled source-rule assemblies by rule set (language version + rule texts), least recently used first.
    private const int MaxCompiledRuleAssemblies = 16;
    private static readonly Dictionary<string, (RuleAssemblyLoadContext Context, Assembly Assembly)> CompiledRuleAssemblies = new();
    private static readonly LinkedList<string> CompiledRuleOrder = new();

    /// <summary>A hash of the language version and the rule texts in a fixed order: same key, same rule assembly.</summary>
    private static string RuleSetKey(List<string> texts, CSharpParseOptions parseOptions)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var all = parseOptions.LanguageVersion + "\0" + string.Join("\0", texts.OrderBy(t => t, StringComparer.Ordinal));
        return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(all)));
    }

    /// <summary>
    /// The references source rules compile against: the BCL and FlexGenerators.Contracts, taken from the compilation being
    /// built, never from this process. Hot Reload's compiler is a single-file app: its runtime assemblies have no file
    /// (Assembly.Location is empty), so references built from this process's locations throw there.
    /// </summary>
    internal static List<MetadataReference> RuleReferences(Compilation compilation)
    {
        var contractsName = typeof(IGenRule).Assembly.GetName().Name;
        var refs = new List<MetadataReference>();
        var hasContracts = false;
        foreach (var reference in compilation.References)
        {
            if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly)
                continue;
            var name = assembly.Identity.Name;
            var isContracts = string.Equals(name, contractsName, StringComparison.OrdinalIgnoreCase);
            hasContracts |= isContracts;
            if (isContracts || IsBclAssembly(name))
                refs.Add(reference);
        }

        if (!hasContracts)
            throw new InvalidOperationException($"The compilation does not reference {contractsName}, which source rules compile against");
        return refs;
    }

    private static bool IsBclAssembly(string name) =>
        name is "mscorlib" or "netstandard" or "System" or "System.Private.CoreLib" ||
        name.StartsWith("System.", StringComparison.Ordinal);

    // A rule file is compiled on its own, against RuleReferences only: a game type or namespace in it does not resolve.
    private static readonly DiagnosticDescriptor RuleDoesNotCompile = new(
        "FLEXSR002", "Source rule does not compile",
        "Source rule does not compile: {0} {1} (source rules see only the .NET base libraries and FlexGenerators.Contracts)",
        "FlexGenerators.SourceRules", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private const int MaxReportedRuleErrors = 20;

    // A rule that throws while it runs; the other rules still run.
    private static readonly DiagnosticDescriptor RuleThrew = new(
        "FLEXSR003", "Source rule failed", "Source rule {0} failed: {1}",
        "FlexGenerators.SourceRules", DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>
    /// Compiles the rule files in memory and loads them into their own collectible load context. Null when they do not
    /// compile: each error is reported as FLEXSR002 at its place in the rule file. Syntax errors are left to the compilation
    /// itself, which reports them already.
    /// </summary>
    private static (RuleAssemblyLoadContext Context, Assembly Assembly)? CompileRuleAssembly(
        SourceProductionContext spc, Compilation compilation, List<SyntaxTree> ruleTrees)
    {
        var refs = RuleReferences(compilation);
        var contractsAsm = typeof(IGenRule).Assembly;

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
            var hasSyntaxErrors = ruleTrees.Any(t => t.GetDiagnostics(spc.CancellationToken).Any(d => d.Severity == DiagnosticSeverity.Error));
            DebugLog(spc, $"Compilation failed, syntax errors: {hasSyntaxErrors}", DiagnosticSeverity.Info);
            if (!hasSyntaxErrors)
                foreach (var error in emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(MaxReportedRuleErrors))
                    spc.ReportDiagnostic(Diagnostic.Create(RuleDoesNotCompile, error.Location, error.Id, error.GetMessage()));
            return null;
        }

        DebugLog(spc, "Compilation successful", DiagnosticSeverity.Info);
        pe.Position = 0;

        var flexGeneratorsAsm = typeof(FlexGenerators.PluginRules.RoslynGenContext).Assembly;
        DebugLog(spc, $"FlexGenerators assembly: {flexGeneratorsAsm.Location ?? "no location"}", DiagnosticSeverity.Info);

        var alc = new RuleAssemblyLoadContext(contractsAsm, flexGeneratorsAsm);
        DebugLog(spc, "Loading assembly from stream...", DiagnosticSeverity.Info);
        var asm = alc.LoadFromStream(pe);
        DebugLog(spc, $"Assembly loaded: {asm.FullName}", DiagnosticSeverity.Info);
        return (alc, asm);
    }

    /// <summary>Runs every non-abstract [GeneratorRule] IGenRule type of a loaded rule assembly on the compilation.</summary>
    private static void RunRuleTypes(SourceProductionContext spc, Compilation compilation, Assembly asm)
    {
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
            DebugLog(spc, "No rule types found", DiagnosticSeverity.Info);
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
            try
            {
                runMethod.Invoke(instance, new object[] { genContext });
                DebugLog(spc, $"  Rule executed successfully", DiagnosticSeverity.Info);
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                // At the rule's declaration: the rule assembly was compiled from this compilation's own trees.
                var declaration = compilation.GetTypeByMetadataName(type.FullName!)?.Locations.FirstOrDefault(l => l.IsInSource) ?? Location.None;
                spc.ReportDiagnostic(Diagnostic.Create(RuleThrew, declaration, type.FullName,
                    $"{ex.InnerException.GetType().Name}: {ex.InnerException.Message}"));
            }
        }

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