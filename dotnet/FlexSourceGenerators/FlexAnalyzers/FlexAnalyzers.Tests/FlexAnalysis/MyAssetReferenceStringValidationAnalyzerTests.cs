using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;
using MyCompany.Analyzers; // ← your analyzer namespace
using static Microsoft.CodeAnalysis.Testing.DiagnosticResult;
using Verify = Microsoft.CodeAnalysis.CSharp.Testing.CSharpAnalyzerVerifier<MyCompany.Analyzers.MyAssetReferenceStringValidationAnalyzer, Microsoft.CodeAnalysis.Testing.DefaultVerifier>;
using VerifyCS = Microsoft.CodeAnalysis.CSharp.Testing.CSharpAnalyzerTest<MyCompany.Analyzers.MyAssetReferenceStringValidationAnalyzer, Microsoft.CodeAnalysis.Testing.DefaultVerifier>;
/// <summary>
/// Docs: https://github.com/dotnet/roslyn-sdk/blob/main/src/Microsoft.CodeAnalysis.Testing/README.md
/// </summary>
public class MyAssetReferenceStringValidationAnalyzerTests
{
    private const string AssetDb =
        @"weapons/shotgun
          characters/hero_female
          ui/main_menu_background";

    private const string MyAssetReferenceStub =
        @"namespace MyNamespace
        {
            public readonly struct MyAssetReference
            {
                public static implicit operator MyAssetReference(string s) => new MyAssetReference();
            }
        }";

    [Fact]
    public async Task NoDiagnostic_When_String_Is_In_AssetDatabase()
    {
        var testCode = @"
using MyNamespace;
class C
{
    private MyAssetReference validRef = ""weapons/shotgun"";
}
";

        await new VerifyCS()
        {
            TestCode = testCode,
            // ReferenceAssemblies = ReferenceAssemblies.Net.Net70,

            // bring the implicit-conversion type into the compilation
            TestState =
            {
                Sources = { MyAssetReferenceStub },
                AdditionalFiles = { ("AssetAddresses.txt", AssetDb) },
            }
        }.RunAsync();
    }

    [Fact]
    public async Task Diagnostic_When_String_Is_Missing_From_AssetDatabase()
    {
        var testCode = @"
using MyNamespace;
class C
{
    private MyAssetReference missing = ""weapons/ufo_laser"";
}";

        var expected = Verify.Diagnostic(MyAssetReferenceStringValidationAnalyzer.DiagnosticId)
            .WithArguments("weapons/ufo_laser")
            .WithSpan(5, 40, 5, 59);

        await new VerifyCS()
        {
            TestCode = testCode,
            // ReferenceAssemblies = ReferenceAssemblies.Net.Net70,
            ExpectedDiagnostics = { expected },
            TestState =
            {
                Sources = { MyAssetReferenceStub },
                AdditionalFiles = { ("AssetAddresses.txt", AssetDb) }
            }
        }.RunAsync();
    }
}