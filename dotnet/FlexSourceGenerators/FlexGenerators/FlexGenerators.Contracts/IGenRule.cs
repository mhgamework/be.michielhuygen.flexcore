using System.Collections.Generic;

namespace FlexGenerators.Contracts;

/// <summary>
/// Interface for user-defined code generation rules that can be loaded as plugins.
/// Implement this in your Rules project to define custom code generation logic.
/// </summary>
public interface IGenRule
{
    /// <summary>
    /// Called by the generator to execute this rule.
    /// </summary>
    /// <param name="context">The generation context providing access to reflection data and code emission.</param>
    void Run(IGenContext context);
}

