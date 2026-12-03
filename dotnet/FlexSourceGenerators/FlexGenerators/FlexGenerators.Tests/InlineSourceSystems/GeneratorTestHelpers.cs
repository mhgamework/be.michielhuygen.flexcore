using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace FlexGenerators.Tests;

internal static class GeneratorTestHelpers
{
    public static CSharpCompilation CreateCompilation(string source, string assemblyName = "TestAssembly")
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
        var syntaxTree = CSharpSyntaxTree.ParseText(source, parseOptions);

        var references = GetTrustedPlatformMetadataReferences();

        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        return CSharpCompilation.Create(assemblyName, new[] { syntaxTree }, references, options);
    }

    public static (GeneratorDriverRunResult runResult, Compilation outputCompilation) RunGenerator(
        IIncrementalGenerator generator,
        CSharpCompilation compilation,
        params AdditionalText[] additionalTexts)
    {
        // Wrap incremental generator into ISourceGenerator for Roslyn versions lacking the incremental overload
        var wrapped = WrapIncremental(generator);

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: ImmutableArray.Create<ISourceGenerator>(wrapped),
            additionalTexts: additionalTexts.ToImmutableArray(),
            parseOptions: (CSharpParseOptions)compilation.SyntaxTrees.First().Options,
            optionsProvider: null);

        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);

        var result = driver.GetRunResult();
        return (result, outputCompilation);
    }

    public static AdditionalText FromFilePath(string path)
    {
        return new AdditionalTextFile(path);
    }

    private static ISourceGenerator WrapIncremental(IIncrementalGenerator generator)
    {
        var roslynAsm = typeof(GeneratorDriver).Assembly;
        var wrapperType = roslynAsm.GetType("Microsoft.CodeAnalysis.IncrementalGeneratorWrapper", throwOnError: false);
        if (wrapperType == null)
            throw new NotSupportedException("IncrementalGeneratorWrapper not found in Microsoft.CodeAnalysis. Update Roslyn packages or use a non-incremental generator.");

        var instance = Activator.CreateInstance(wrapperType, generator);
        if (instance is not ISourceGenerator sg)
            throw new InvalidOperationException("Failed to wrap IIncrementalGenerator as ISourceGenerator.");
        return sg;
    }

    private static IEnumerable<PortableExecutableReference> GetTrustedPlatformMetadataReferences()
    {
        var tpa = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES");
        if (string.IsNullOrEmpty(tpa))
            throw new InvalidOperationException("TRUSTED_PLATFORM_ASSEMBLIES is not set");

        var paths = tpa.Split(Path.PathSeparator);
        // Filter to common assemblies only to reduce load time
        var include = new[]
        {
            "System.Runtime",
            "System.Console",
            "System.Linq",
            "System.Private.CoreLib",
            "System.Collections",
            "System.Runtime.Extensions",
            "System.Runtime.InteropServices",
            "System.Text.RegularExpressions",
            "System.IO",
            "System.Private.Uri",
            "netstandard"
        };

        foreach (var p in paths)
        {
            var file = Path.GetFileNameWithoutExtension(p);
            if (include.Contains(file!, StringComparer.OrdinalIgnoreCase))
            {
                yield return MetadataReference.CreateFromFile(p);
            }
        }

        // Always include mscorlib/object
        yield return MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
        yield return MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location);
    }

    private sealed class AdditionalTextFile : AdditionalText
    {
        private readonly string _path;

        public AdditionalTextFile(string path)
        {
            _path = path ?? throw new ArgumentNullException(nameof(path));
        }

        public override string Path => _path;

        public override SourceText? GetText(System.Threading.CancellationToken cancellationToken = default)
        {
            // Not needed for our generator - it only uses the Path
            return null;
        }
    }
}


