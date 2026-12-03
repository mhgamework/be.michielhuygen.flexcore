using FlexCore.SumTypes.Rules;
using FlexGenerators.Contracts;

// The sum-type rules run on this assembly because it names them; referencing be.michielhuygen.flexcore.SumTypes alone runs nothing.
[assembly: UseGeneratorRules(typeof(SumTypeRule), typeof(SumExpandRule))]
