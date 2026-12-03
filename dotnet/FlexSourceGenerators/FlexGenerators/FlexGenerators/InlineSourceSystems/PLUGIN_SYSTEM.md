# FlexGenerators Plugin System

A JAI-inspired code generation system that allows you to write C# code to generate C# code at compile time, using typed reflection data.

## Overview

The plugin system consists of three main components:

1. **FlexGenerators** - The Roslyn generator that loads and executes your rules (contracts embedded)
2. **FlexGenerators.Rules** - Your custom code generation rules (editable, lives in your solution)

This is similar to JAI's compile-time execution or a more powerful version of C macros, but with the full type safety and capabilities of C#.

## Architecture

```
┌─────────────────────┐
│  Your Game Project  │  ← Uses generated code
└──────────┬──────────┘
           │ references (as Analyzer)
           ↓
┌─────────────────────┐
│  FlexGenerators     │
│  (Roslyn Generator) │  ← Contains embedded Contracts (IGenRule API)
└──────────┬──────────┘
           │ loads from memory at compile time
           │ (avoids file locks)
           ↓
┌─────────────────────┐
│  Rules Project      │  ← Implements IGenRule
│  (Your C# Code)     │
└─────────────────────┘
```

**Key Design Decisions:**

- **No Type References**: Rules cannot reference types from the target project (chicken-and-egg problem)
- **Lightweight API**: `IGenContext` provides a simplified reflection API instead of full Roslyn symbols
- **Compilation Trigger**: Rules recompile with your solution and are automatically loaded by the generator
- **Plugin Isolation**: Rules are loaded via AdditionalFiles mechanism
- **Memory-Based Loading**: Plugin DLLs are loaded from memory streams to avoid file locking issues with IDEs

## Quick Start

### 1. Create a Rules Project (Already Done)

The `FlexGenerators.Rules` project is already set up as an example. You can modify it or create your own.

```csharp
// YourRule.cs
using FlexGenerators.Contracts;

public class YourCustomRule : IGenRule
{
    public void Run(IGenContext context)
    {
        // Your code generation logic here
        var types = context.GetTypesWithAttribute("YourAttribute");
        
        foreach (var type in types)
        {
            var code = GenerateCode(type);
            context.AddSource($"{type.Name}.g.cs", code);
        }
    }
}
```

### 2. Reference the Rules in Your Project

Add this to your `.csproj`:

```xml
<ItemGroup>
  <!-- Build Rules project before this one, but don't reference it at runtime -->
  <ProjectReference Include="..\FlexGenerators.Rules\FlexGenerators.Rules.csproj"
                    OutputItemType="Analyzer"
                    ReferenceOutputAssembly="false" />
</ItemGroup>

<!-- Add the built Rules DLL as an AdditionalFile for the generator -->
<Target Name="AddRulesDll" BeforeTargets="GenerateMSBuildEditorConfig">
  <ItemGroup>
    <AdditionalFiles Include="..\FlexGenerators.Rules\bin\$(Configuration)\netstandard2.0\FlexGenerators.Rules.dll" 
                     Condition="Exists('..\FlexGenerators.Rules\bin\$(Configuration)\netstandard2.0\FlexGenerators.Rules.dll')" />
  </ItemGroup>
</Target>
```

### 3. Mark Your Types

```csharp
[GenerateProxy]  // Your custom attribute
public class PlayerData
{
    public string _playerName;
    public int _score;
    
    public void AddScore(int points)
    {
        _score += points;
    }
}
```

### 4. Build

The generator will:
1. Compile the Rules project
2. Load the Rules DLL
3. Execute all `IGenRule` implementations
4. Generate code based on your rules

## API Reference

### IGenContext

The main interface for interacting with the compilation and emitting code.

```csharp
public interface IGenContext
{
    /// <summary>Add generated source code to the compilation</summary>
    void AddSource(string hintName, string sourceCode);

    /// <summary>Get all types in the compilation</summary>
    IEnumerable<ITypeInfo> GetAllTypes();

    /// <summary>Find types with a specific attribute</summary>
    IEnumerable<ITypeInfo> GetTypesWithAttribute(string attributeName);
    
    /// <summary>Report diagnostics (warnings, errors)</summary>
    void ReportDiagnostic(DiagnosticSeverity severity, string message, string? location = null);
}
```

### ITypeInfo

Simplified reflection API for types.

```csharp
public interface ITypeInfo
{
    string Name { get; }              // Simple name: "MyClass"
    string FullName { get; }          // Full name: "MyNamespace.MyClass"
    string? Namespace { get; }        // "MyNamespace" or null
    TypeKind Kind { get; }            // Class, Struct, Interface, Enum, Delegate
    Accessibility Accessibility { get; } // Public, Internal, Private, etc.
    bool IsAbstract { get; }
    bool IsSealed { get; }
    bool IsStatic { get; }
    
    IEnumerable<IFieldInfo> GetFields();
    IEnumerable<IPropertyInfo> GetProperties();
    IEnumerable<IMethodInfo> GetMethods();
    IEnumerable<IAttributeInfo> GetAttributes();
    bool HasAttribute(string attributeName);
}
```

### IAttributeInfo

Access constructor arguments and named fields applied to an attribute.

```csharp
public interface IAttributeInfo
{
    string Name { get; }
    IReadOnlyList<AttributeValue> ConstructorArguments { get; }
    IReadOnlyDictionary<string, AttributeValue> Fields { get; }
    bool TryGetFieldValue(string fieldName, out AttributeValue value);
}
```

`Fields` include any attribute properties or fields assigned via named arguments (`[Foo(Name = "bar")]`).

Each value describes its kind so rules can safely interpret it:

```csharp
public readonly struct AttributeValue
{
    public AttributeValueKind Kind { get; }
    public object? PrimitiveValue { get; }
    public ITypeInfo? TypeValue { get; }
    public AttributeEnumValue? EnumValue { get; }
    public IReadOnlyList<AttributeValue> ArrayElements { get; }
}
```

`Kind` can be `Null`, `Primitive`, `Enum`, `Type`, `Array`, or `Error`.

### IFieldInfo, IPropertyInfo, IMethodInfo

Similar lightweight wrappers for members. See `FlexGenerators.Contracts/IGenContext.cs` for full details.

## Example Rules

### Proxy Pattern Generator

Generates wrapper classes that expose fields as properties:

```csharp
public class ProxyRule : IGenRule
{
    public void Run(IGenContext context)
    {
        foreach (var type in context.GetTypesWithAttribute("GenerateProxy"))
        {
            var sb = new StringBuilder();
            sb.AppendLine($"public class {type.Name}Proxy");
            sb.AppendLine("{");
            sb.AppendLine($"    private readonly {type.Name} _target;");
            
            foreach (var field in type.GetFields())
            {
                var propName = ToPascalCase(field.Name);
                sb.AppendLine($"    public {field.TypeName} {propName}");
                sb.AppendLine($"        {{ get => _target.{field.Name}; }}");
            }
            
            sb.AppendLine("}");
            context.AddSource($"{type.Name}.Proxy.g.cs", sb.ToString());
        }
    }
}
```

### Builder Pattern Generator

Generates fluent builder classes:

```csharp
public class BuilderRule : IGenRule
{
    public void Run(IGenContext context)
    {
        foreach (var type in context.GetTypesWithAttribute("GenerateBuilder"))
        {
            var sb = new StringBuilder();
            sb.AppendLine($"public class {type.Name}Builder");
            sb.AppendLine("{");
            
            foreach (var prop in type.GetProperties().Where(p => p.HasSetter))
            {
                sb.AppendLine($"    private {prop.TypeName} _{ToCamelCase(prop.Name)};");
                sb.AppendLine($"    public {type.Name}Builder With{prop.Name}({prop.TypeName} value)");
                sb.AppendLine($"    {{ _{ToCamelCase(prop.Name)} = value; return this; }}");
            }
            
            sb.AppendLine($"    public {type.Name} Build() {{ /* ... */ }}");
            sb.AppendLine("}");
            context.AddSource($"{type.Name}.Builder.g.cs", sb.ToString());
        }
    }
}
```

See `FlexGenerators.Rules/SampleProxyRule.cs` and `SampleBuilderRule.cs` for complete implementations.

## Advanced Usage

### Multiple Rules

You can have multiple rules in the same assembly. All types implementing `IGenRule` will be discovered and executed:

```csharp
public class ProxyRule : IGenRule { /* ... */ }
public class BuilderRule : IGenRule { /* ... */ }
public class SerializerRule : IGenRule { /* ... */ }
```

### Conditional Generation

Use `ITypeInfo` properties to conditionally generate code:

```csharp
public void Run(IGenContext context)
{
    foreach (var type in context.GetTypesWithAttribute("Generate"))
    {
        if (type.IsAbstract || type.IsStatic)
        {
            context.ReportDiagnostic(
                DiagnosticSeverity.Warning, 
                $"Skipping {type.FullName} - cannot generate for abstract/static types");
            continue;
        }
        
        // Generate...
    }
}
```

### Reporting Diagnostics

Guide users with helpful messages:

```csharp
context.ReportDiagnostic(
    DiagnosticSeverity.Info, 
    $"Generated proxy for {type.Name}");

context.ReportDiagnostic(
    DiagnosticSeverity.Warning, 
    $"Type {type.Name} has no public fields - proxy will be empty");

context.ReportDiagnostic(
    DiagnosticSeverity.Error, 
    $"Type {type.Name} must have a parameterless constructor");
```

## Unity Integration

To use this in your Unity project:

1. The `FlexGenerators` project compiles to `FlexGenerators.dll` and is copied to the Unity package
2. Add a `RoslynAnalyzer` reference in Unity's `.csproj` or use a `.asmdef` with the `RoslynAnalyzerDllPath` field
3. Unity's compilation system will load the generator and execute your rules

For Unity 2021.2+, this should work automatically if you reference the package correctly.

## Limitations & Design Constraints

### Cannot Reference Target Types

Rules **cannot** reference types from the target project being compiled. This is a fundamental limitation:

```csharp
// ❌ WRONG - This will fail!
public class BadRule : IGenRule
{
    public void Run(IGenContext context)
    {
        var myType = typeof(MyGameClass); // MyGameClass is in target project!
    }
}
```

**Why?** The Rules project compiles *before* the target project. The target types don't exist yet.

**Solution:** Use the reflection API instead:

```csharp
// ✅ CORRECT
public void Run(IGenContext context)
{
    var myType = context.GetAllTypes()
        .FirstOrDefault(t => t.Name == "MyGameClass");
}
```

### Simplified Reflection API

The `ITypeInfo` API is intentionally simplified compared to Roslyn's `ISymbol` to:
- Avoid type loading issues across AppDomains
- Provide a stable, forward-compatible API
- Keep the contract lightweight

If you need more advanced reflection:
1. Extend the `ITypeInfo` interface in Contracts
2. Update `RoslynTypeInfo` to expose the additional data
3. Rebuild the generator

### Incremental Compilation

The generator watches for changes to:
- AdditionalFiles (the Rules DLL)
- The compilation itself

If you modify a rule:
1. The Rules project recompiles
2. The generator detects the changed DLL
3. Rules are re-executed
4. Code is regenerated

This happens automatically during normal builds.

## Troubleshooting

### "No IGenRule implementations found"

**Cause:** The Rules DLL is being loaded, but no types implement `IGenRule`.

**Fix:** 
- Check your rule class implements `IGenRule`
- Ensure the class is `public`
- Ensure the class is not `abstract`

### "Plugin DLL not found"

**Cause:** The Rules DLL path in `AdditionalFiles` doesn't exist.

**Fix:**
- Build the Rules project first
- Check the path in your `.csproj` matches the actual output path
- Use `$(Configuration)` to handle Debug/Release builds

### Rules Not Executing

**Cause:** The generator isn't being invoked, or the DLL isn't passed correctly.

**Fix:**
- Ensure the generator is referenced as `OutputItemType="Analyzer"`
- Check the `AdditionalFiles` contains the Rules DLL path
- Clean and rebuild the solution
- Check Output window for generator diagnostics

### Type Not Found

**Cause:** The type you're looking for doesn't exist in the compilation at generation time.

**Fix:**
- Remember, generation happens during compilation
- If a type is generated by another generator, it might not be visible yet
- Use `GetAllTypes()` to see what's actually available

## Performance Considerations

- Rules execute during **every** compilation
- Keep rules fast - they directly impact build times
- Use `GetTypesWithAttribute()` instead of `GetAllTypes()` when possible (more efficient)
- Cache expensive computations if safe to do so
- Report diagnostics sparingly

## Comparison to Other Approaches

| Approach | Pros | Cons |
|----------|------|------|
| **T4 Templates** | IDE integrated | Non-C# syntax, hard to debug, not incremental |
| **Reflection.Emit** | Runtime flexibility | No compile-time checking, performance overhead |
| **Source Generators (direct)** | Fast, integrated | Repackaging required for changes |
| **This Plugin System** | Editable in solution, full C# | More setup, Rules can't reference target types |

## Future Enhancements

Possible improvements:
- Support for analyzing syntax trees (not just symbols)
- Support for reading/modifying existing source files
- Better debugging experience for rules
- Rule configuration via attributes or config files
- Pre-built rule libraries

## Contributing

To add new API surface to `IGenContext`:

1. Update `FlexGenerators.Contracts/IGenContext.cs`
2. Implement in `FlexGenerators/PluginRules/RoslynGenContext.cs`
3. Update this documentation
4. Add tests in `FlexGenerators.Tests`

## License

Same as the parent FlexGenerators project.

---

**Questions?** Open an issue or see the examples in `FlexGenerators.Sample/PluginRuleExamples.cs`.



