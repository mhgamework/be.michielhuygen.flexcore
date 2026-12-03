# Plugin-Based Code Generation Contracts

This directory contains the contracts for the plugin-based code generation system, enabling JAI-like compile-time code generation in C#.

## Architecture

The plugin system allows you to write code generation rules in C# that:
- Run during compilation
- Access typed reflection data about the compilation
- Generate source code using a simple API
- Live in separate "Rules" projects that are loaded as plugins

## Key Components

### IGenRule
Interface that all plugin rules must implement. Rules are discovered automatically from plugin DLLs.

### IGenContext
Provides access to:
- The compilation being processed
- Helper methods to query types
- Source generation (`AddSource`)

### Attribute Metadata
`IAttributeInfo` exposes both constructor arguments and named fields through the `AttributeValue` type so rules can inspect data supplied to custom attributes without touching Roslyn symbols directly.

### RoslynGenContext
Internal implementation that wraps `GeneratorExecutionContext` from Roslyn.

## Design Principles

1. **No Target Type Dependencies**: Rules must not reference types from the target project (the project being generated for). This avoids circular dependencies.
2. **Lightweight Contracts**: Rules only depend on `IGenRule` and `IGenContext` interfaces.
3. **Type Safety**: Rules use Roslyn's `INamedTypeSymbol` and related APIs for type-safe reflection.
4. **Separation**: Rules are compiled separately and loaded dynamically, keeping the generator independent of rule implementations.

## Usage Flow

1. Write rules in a separate `Rules` project implementing `IGenRule`
2. Build the Rules project to produce a DLL
3. Reference the Rules project in your target project's `.csproj` (as analyzer, no runtime reference)
4. Include the Rules DLL as an `AdditionalFile`
5. The `PluginBasedGenerator` discovers and executes all rules during compilation

