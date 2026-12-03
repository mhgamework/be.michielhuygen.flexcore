using System.Linq;
using System.Text;
using Xunit;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Flex.Generators;
using Microsoft.CodeAnalysis.Testing; // ← your incremental generator

public class FlexProxyGeneratorDriverTests
{
    // ──────────────────────────────────────────────────────────────────────────
    // 1.  Positive test – the proxy is produced
    // ──────────────────────────────────────────────────────────────────────────
    [Fact]
    public void Generates_proxy_for_IFlexComponentExample()
    {
        const string input = """
                             namespace Demo;

                             public interface IFlexComponentExample { }

                             public class Health : IFlexComponentExample
                             {
                                 public int current;
                                 public readonly int max;
                             }
                             """;

        const string expected = """
                                namespace Demo
                                {
                                
                                public sealed class HealthProxy
                                {
                                    private readonly Health _target;
                                
                                    public HealthProxy(Health target) => _target = target;
                                
                                    public int Current
                                    {
                                        get => _target.current;
                                        set => _target.current = value;
                                    }
                                
                                    public int Max
                                    {
                                        get => _target.max;
                                    }
                                
                                }
                                }
                                
                                """;

        // Create an in-memory Compilation that contains the user code
        var compilation = CSharpCompilation.Create(
            nameof(FlexProxyGeneratorDriverTests),
            syntaxTrees: new[] { CSharpSyntaxTree.ParseText(input) },
            references: new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) }
            );
            // options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))

        // Spin up the driver with *our* generator
        var generator = new FlexProxyGenerator(); // extension method
        var driver = CSharpGeneratorDriver.Create(generator);
        // driver = driver.RunGeneratorsAndUpdateCompilation(compilation,
        //                                                   out var generatedCompilation,
        //                                                   out _);

        // ── Assertions ──────────────────────────────────────────────────────
        var result = driver.RunGenerators(compilation).GetRunResult();//driver.GetRunResult().Results.Single());
        
        // All generated files can be found in 'RunResults.GeneratedTrees'.
        var generatedFileSyntax = result.GeneratedTrees.Single(t => t.FilePath.EndsWith("Health.FlexProxy.g.cs"));
        
        // Complex generators should be tested using text comparison.
        Assert.Equal(expected, generatedFileSyntax.GetText().ToString(),
                     ignoreLineEndingDifferences: true,ignoreWhiteSpaceDifferences:true);
    }

    // ──────────────────────────────────────────────────────────────────────────
    // 2.  Negative test – a class *without* the interface is ignored
    // ──────────────────────────────────────────────────────────────────────────
    [Fact]
    public void No_proxy_generated_for_plain_class()
    {
        var input = "public class Plain { }";

        var compilation = CSharpCompilation.Create(
            nameof(FlexProxyGeneratorDriverTests),
            new[] { CSharpSyntaxTree.ParseText(input) },
            references: new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) }
            );

        var driver = CSharpGeneratorDriver.Create(
            new FlexProxyGenerator().AsSourceGenerator());

        var result = driver.RunGenerators(compilation).GetRunResult();
        
        Assert.Empty(result.GeneratedTrees); // nothing should be emitted
    }
}