using System.Linq;
using FlexGenerators.Contracts;

namespace FlexGenerators.Sample;

/// <summary>
/// Example [GeneratorRule] class that demonstrates the SourceRuleGenerator PoC.
/// This class is compiled separately by the generator and executed to generate code.
/// 
/// The rule generates a simple utility class that can be used by the Sample project.
/// </summary>
[GeneratorRule]
public sealed class SampleSourceRule : IGenRule
{
    public void Run(IGenContext context)
    {
        var l = context.GetAllTypes().ToList();
        // Generate a simple utility class as an example
        var source = @"namespace FlexGenerators.Sample;

/// <summary>
/// Auto-generated helper class created by SampleSourceRule.
/// This demonstrates that SourceRuleGenerator successfully compiled and executed the rule.
/// </summary>
public static class GeneratedHelper
{
    /// <summary>
    /// Returns a greeting message indicating the rule executed successfully.
    /// </summary>
    public static string GetGreeting() => ""Hello from SourceRuleGenerator PoC!"";

    /// <summary>
    /// Returns a message with the current UTC timestamp.
    /// </summary>
    public static string GetTimestampedMessage() => $""Generated at: {System.DateTime.UtcNow:O}"";
}
";
        context.AddSource("GeneratedHelper.g.cs", source);
    }
}

public static class Test2
{
    public static void Testff()
    {
    }
}

