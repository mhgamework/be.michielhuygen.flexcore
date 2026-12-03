using FlexCore.SumTypes.Rules;
using FlexGenerators.Contracts;

// A game assembly opts in the same way: reference be.michielhuygen.FlexSourceGenerators (so the generators run here)
// and name the rule assemblies to run. Referencing be.michielhuygen.flexcore.SumTypes alone runs nothing.
[assembly: UseGeneratorRules(typeof(SumTypeRule), typeof(SumExpandRule))]
