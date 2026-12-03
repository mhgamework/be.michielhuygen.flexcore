using System;

namespace FlexGenerators.Contracts;

/// <summary>
/// Runs the named rules (public [GeneratorRule] IGenRule types from referenced assemblies) on this assembly. Only the
/// named types are loaded and run; referencing a rule assembly alone runs nothing.
/// <code>[assembly: UseGeneratorRules(typeof(SumTypeRule), typeof(SumExpandRule))]</code>
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class UseGeneratorRulesAttribute : Attribute
{
    public readonly Type[] Rules;
    public UseGeneratorRulesAttribute(params Type[] rules) => Rules = rules;
}
