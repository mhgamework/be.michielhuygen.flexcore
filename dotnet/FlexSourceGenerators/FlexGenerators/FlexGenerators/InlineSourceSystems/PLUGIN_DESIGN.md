# Plugin-Based Code Generation Design

## Overview

This implements a JAI-like plugin system for C# source generation, allowing you to write code generation rules in C# that execute during compilation with access to typed reflection data.

## Architecture

```
┌─────────────────────────────────────────────────────────────┐
│                     Target Project                           │
│  ┌──────────────────────────────────────────────────────┐  │
│  │  PluginBasedGenerator (ISourceGenerator)            │  │
│  │  - Discovers DLL files in AdditionalFiles           │  │
│  │  - Loads plugin assemblies dynamically              │  │
│  │  - Executes IGenRule implementations                │  │
│  └──────────────────────────────────────────────────────┘  │
│                          │                                  │
│                          │ loads                            │
│                          ▼                                  │
│  ┌──────────────────────────────────────────────────────┐  │
│  │              Rules DLL                          │  │
│  │  │  ExampleToStringRule : IGenRule                  │  │
│  │  │  MyCustomRule : IGenRule                         │  │
│  │  │  ...                                             │  │
│  └──────────────────────────────────────────────────────┘  │
│                          │                                  │
│                          │ implements                       │
│                          ▼                                  │
│  ┌──────────────────────────────────────────────────────┐  │
│  │              Contracts (Shared)                      │  │
│  │  IGenRule, IGenContext                               │  │
│  └──────────────────────────────────────────────────────┘  │
└─────────────────────────────────────────────────────────────┘
```

## Key Design Decisions

### 1. Plugin Assembly Loading
- **Why**: Allows rules to be written in C# and compiled separately
- **How**: Rules DLL is specified as `AdditionalFile`, generator loads it via `AssemblyLoadContext`
- **Benefit**: Rules can be changed without repackaging the generator

### 2. Contract-Based Interface
- **Why**: Prevents circular dependencies (rules can't reference target project types)
- **How**: Lightweight `IGenRule` and `IGenContext` interfaces
- **Benefit**: Clean separation, rules only see Roslyn symbols, not actual types

### 3. Linked Source Files for Contracts
- **Why**: Rules project needs contracts without referencing generator DLL
- **How**: Contracts are included as linked files in Rules project
- **Benefit**: Avoids assembly references while sharing interfaces

### 4. Build-Time Integration
- **Why**: Rules must compile before target project uses them
- **How**: ProjectReference with `OutputItemType="Analyzer"` and `ReferenceOutputAssembly="false"`
- **Benefit**: MSBuild handles build order automatically

## Project Structure

```
FlexGenerators/
├── FlexGenerators/              # Main generator project
│   ├── Contracts/
│   │   ├── IGenRule.cs         # Rule interface
│   │   ├── IGenContext.cs      # Context interface  
│   │   └── RoslynGenContext.cs # Implementation
│   └── PluginBasedGenerator.cs # Main generator
│
├── FlexGenerators.Rules/        # Example rules project
│   └── ExampleToStringRule.cs   # Sample rule
│
└── FlexGenerators.Sample/       # Target project using plugins
    └── ExampleClass.cs          # Class that gets code generated
```

## Usage Example

### 1. Create a Rule

```csharp
// FlexGenerators.Rules/MyRule.cs
public sealed class MyRule : IGenRule
{
    public void Run(IGenContext ctx)
    {
        var classes = ctx.GetTypes(t => 
            t.TypeKind == TypeKind.Class && 
            !t.IsAbstract);
            
        foreach (var cls in classes)
        {
            var code = GenerateCodeFor(cls);
            ctx.AddSource($"{cls.Name}.g.cs", code);
        }
    }
}
```

### 2. Configure Target Project

```xml
<!-- TargetProject.csproj -->
<ItemGroup>
  <!-- Reference generator -->
  <ProjectReference Include="..\FlexGenerators\FlexGenerators.csproj" 
                    OutputItemType="Analyzer" 
                    ReferenceOutputAssembly="false"/>
  
  <!-- Build Rules first, but don't reference at runtime -->
  <ProjectReference Include="..\FlexGenerators.Rules\FlexGenerators.Rules.csproj"
                    OutputItemType="Analyzer"
                    ReferenceOutputAssembly="false" />
</ItemGroup>

<!-- Add Rules DLL to generator -->
<Target Name="AddRulesDll" BeforeTargets="GenerateMSBuildEditorConfig">
  <ItemGroup>
    <AdditionalFiles Include="..\FlexGenerators.Rules\bin\$(Configuration)\netstandard2.0\FlexGenerators.Rules.dll" 
                     Condition="Exists('..\FlexGenerators.Rules\bin\$(Configuration)\netstandard2.0\FlexGenerators.Rules.dll')" />
  </ItemGroup>
</Target>
```

## Constraints & Limitations

1. **No Target Type Dependencies**: Rules cannot reference types from the target project (the project being generated for). This would create circular dependencies.

2. **Roslyn Symbols Only**: Rules work with `INamedTypeSymbol`, `IPropertySymbol`, etc., not actual runtime types.

3. **Assembly Loading**: Plugin assemblies are loaded into `AssemblyLoadContext.Default`. In complex scenarios, you might need custom load contexts.

4. **Error Handling**: Rule execution errors are reported as warnings/errors but don't fail the build (configurable).

## Benefits Over Alternatives

- **vs Meta-Code/Config**: Full C# power, IntelliSense, debugging
- **vs Inline Generators**: Reusable rules, easier to test, can be shared across projects
- **vs Templates**: Type-safe, compile-time validated, IDE support

## Extension Points

- Add more helper methods to `IGenContext` for common queries
- Support rule ordering/priority if needed
- Add rule configuration via attributes or config files
- Support incremental generation (convert to `IIncrementalGenerator`)

