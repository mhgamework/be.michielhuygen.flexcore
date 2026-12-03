# Dynamic C# Code Compilation in Source Generators

This guide explains how to compile dynamic C# code within a Roslyn source generator, create instances of classes from that code, and pass objects from the generator to those instances.

## Overview

The pattern demonstrated in `SourceRuleGenerator.cs` shows how to:
1. Parse and compile C# source code at compile-time
2. Load the compiled assembly using `AssemblyLoadContext`
3. Instantiate classes via reflection
4. Pass objects (like `IGenContext`) to dynamically compiled instances

## Architecture Pattern

```
┌─────────────────────────────────────────────────────────┐
│         Source Generator (Roslyn Generator)              │
│  ┌───────────────────────────────────────────────────┐  │
│  │  1. Parse dynamic C# code                         │  │
│  │  2. Compile to in-memory assembly                 │  │
│  │  3. Load assembly via AssemblyLoadContext         │  │
│  │  4. Create instance of compiled class             │  │
│  │  5. Pass objects (IGenContext, etc.) to instance  │  │
│  └───────────────────────────────────────────────────┘  │
└─────────────────────────────────────────────────────────┘
                        │
                        │ passes objects to
                        ▼
┌─────────────────────────────────────────────────────────┐
│      Dynamically Compiled Code (User Rules)            │
│  ┌───────────────────────────────────────────────────┐  │
│  │  public class MyRule : IGenRule                   │  │
│  │  {                                                 │  │
│  │      public void Run(IGenContext context)         │  │
│  │      {                                             │  │
│  │          // Use context to generate code          │  │
│  │      }                                             │  │
│  │  }                                                 │  │
│  └───────────────────────────────────────────────────┘  │
└─────────────────────────────────────────────────────────┘
```

## Step-by-Step Implementation

### Step 1: Parse Dynamic Code into Syntax Trees

```csharp
var dynamicCode = @"
using FlexGenerators.Contracts;

[GeneratorRule]
public sealed class MyRule : IGenRule
{
    public void Run(IGenContext context)
    {
        context.AddSource(""Generated.g.cs"", ""public class Generated {}"");
    }
}";

var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
var syntaxTree = CSharpSyntaxTree.ParseText(dynamicCode, parseOptions);
```

### Step 2: Create a Compilation with Required References

You need to include all assemblies that the dynamic code depends on:

```csharp
var references = new List<MetadataReference>
{
    // Core BCL references
    MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
    MetadataReference.CreateFromFile(typeof(Attribute).Assembly.Location),
    MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location),
    
    // Your contracts/interface definitions
    MetadataReference.CreateFromFile(typeof(IGenRule).Assembly.Location),
    
    // Any other required dependencies
};

var compilation = CSharpCompilation.Create(
    assemblyName: "DynamicAssembly." + Guid.NewGuid().ToString("N"),
    syntaxTrees: new[] { syntaxTree },
    references: references,
    options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
);
```

### Step 3: Emit the Assembly to Memory

```csharp
using var peStream = new MemoryStream();
var emitResult = compilation.Emit(peStream);

if (!emitResult.Success)
{
    var errors = string.Join("\n", emitResult.Diagnostics
        .Where(d => d.Severity == DiagnosticSeverity.Error)
        .Select(d => d.ToString()));
    throw new InvalidOperationException($"Compilation failed: {errors}");
}

peStream.Position = 0; // Reset for loading
```

### Step 4: Load Assembly Using AssemblyLoadContext

**Important**: Use a custom `AssemblyLoadContext` to avoid assembly loading conflicts and type identity issues.

```csharp
// Custom ALC that can resolve shared dependencies
public sealed class CustomAssemblyLoadContext : AssemblyLoadContext
{
    private readonly Assembly _contractsAssembly;
    
    public CustomAssemblyLoadContext(Assembly contractsAssembly) 
        : base(isCollectible: false) // Use false for compatibility
    {
        _contractsAssembly = contractsAssembly;
    }
    
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // Resolve Contracts assembly from default context
        if (assemblyName?.Name == _contractsAssembly.GetName().Name)
        {
            return _contractsAssembly;
        }
        
        // Return null to fall back to default context for framework assemblies
        return null;
    }
    
    // Helper method to load from stream
    public Assembly LoadFromStream(Stream assemblyStream)
    {
        // Note: AssemblyLoadContext.LoadFromStream may not be available on all targets
        // Alternative: Use LoadFromStream if available, or write to temp file
        assemblyStream.Position = 0;
        return LoadFromStream(assemblyStream);
    }
}

// Usage:
var alc = new CustomAssemblyLoadContext(contractsAssembly);
var dynamicAssembly = alc.LoadFromStream(peStream);
```

### Step 5: Find and Instantiate Classes

```csharp
// Find the class by name (you can also enumerate types)
var ruleType = dynamicAssembly.GetType("MyRule", throwOnError: false);

if (ruleType == null)
{
    throw new InvalidOperationException("Could not find MyRule type");
}

// Create instance
object? instance = null;
try
{
    instance = Activator.CreateInstance(ruleType);
}
catch (Exception ex)
{
    // Fallback: use FormatterServices for types with complex constructors
    instance = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(ruleType);
    var ctor = ruleType.GetConstructor(Type.EmptyTypes);
    if (ctor != null)
    {
        ctor.Invoke(instance, null);
    }
}
```

### Step 6: Pass Objects to the Instance

#### Method 1: Via Method Parameters (Recommended)

This is what `SourceRuleGenerator` does - the dynamically compiled class implements an interface with a method that accepts the object:

```csharp
// The dynamic class implements:
public interface IGenRule
{
    void Run(IGenContext context);
}

// In the generator:
var runMethod = ruleType.GetMethod("Run", BindingFlags.Public | BindingFlags.Instance);
if (runMethod == null)
{
    throw new InvalidOperationException("Could not find Run method");
}

var context = new RoslynGenContext(sourceProductionContext, compilation);
runMethod.Invoke(instance, new object[] { context });
```

#### Method 2: Via Constructor

```csharp
// In dynamic code:
public class MyRule
{
    private readonly IGenContext _context;
    
    public MyRule(IGenContext context)
    {
        _context = context;
    }
    
    public void Execute()
    {
        _context.AddSource("...", "...");
    }
}

// In generator:
var ctor = ruleType.GetConstructor(new[] { typeof(IGenContext) });
var instance = ctor.Invoke(new object[] { context });
```

#### Method 3: Via Property Setter

```csharp
// In dynamic code:
public class MyRule
{
    public IGenContext? Context { get; set; }
    
    public void Execute()
    {
        Context?.AddSource("...", "...");
    }
}

// In generator:
var contextProperty = ruleType.GetProperty("Context");
contextProperty?.SetValue(instance, context);

var executeMethod = ruleType.GetMethod("Execute");
executeMethod?.Invoke(instance, null);
```

## Key Challenges and Solutions

### Challenge 1: Type Identity Across Assembly Boundaries

When dynamically compiled code implements interfaces from your generator assembly, type identity issues can occur.

**Solution**: Use name-based checks for interfaces/attributes:

```csharp
private static bool ImplementsInterface(Type type, string interfaceFullName)
{
    // Try direct type check first
    var ifaceType = typeof(IGenRule);
    if (ifaceType.IsAssignableFrom(type))
        return true;
    
    // Fallback: name-based check
    return type.GetInterfaces()
        .Any(i => string.Equals(i.FullName, interfaceFullName, StringComparison.Ordinal));
}
```

### Challenge 2: Assembly Resolution Failures

Dynamically loaded assemblies may fail to resolve dependencies.

**Solution**: Set up `Resolving` event on `AssemblyLoadContext`:

```csharp
alc.Resolving += (context, assemblyName) =>
{
    if (assemblyName.Name == "FlexGenerators.Contracts")
    {
        return contractsAssembly; // Return from default context
    }
    return null; // Fall back to default
};
```

### Challenge 3: ReflectionTypeLoadException

When enumerating types, some may fail to load due to missing dependencies.

**Solution**: Handle `ReflectionTypeLoadException` and extract valid types:

```csharp
try
{
    var allTypes = dynamicAssembly.GetTypes();
    // Process types...
}
catch (ReflectionTypeLoadException ex)
{
    // Some types failed to load, but we can still work with valid ones
    foreach (var type in ex.Types)
    {
        if (type != null && type != null)
        {
            // Process this valid type
        }
    }
}
```

### Challenge 4: Passing Roslyn Types Across Boundaries

Roslyn types like `Compilation` or `ISymbol` cannot be passed directly because they're tightly bound to the compilation that created them.

**Solution**: Create wrapper/adapter objects:

```csharp
// Instead of passing Compilation directly:
public interface IGenContext
{
    void AddSource(string hintName, string sourceCode);
    IEnumerable<ITypeInfo> GetAllTypes();
}

// RoslynGenContext wraps Compilation and SourceProductionContext
internal class RoslynGenContext : IGenContext
{
    private readonly SourceProductionContext _context;
    private readonly Compilation _compilation;
    
    public RoslynGenContext(SourceProductionContext context, Compilation compilation)
    {
        _context = context;
        _compilation = compilation;
    }
    
    public void AddSource(string hintName, string sourceCode)
    {
        _context.AddSource(hintName, SourceText.From(sourceCode));
    }
    
    // Convert Roslyn symbols to lightweight ITypeInfo objects
    public IEnumerable<ITypeInfo> GetAllTypes()
    {
        // Walk the compilation and convert INamedTypeSymbol to ITypeInfo
        // This avoids passing Roslyn types directly
    }
}
```

## Complete Working Example

Here's a simplified version based on `SourceRuleGenerator`:

```csharp
[Generator]
public sealed class DynamicCodeGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterSourceOutput(
            context.CompilationProvider,
            (spc, compilation) => Execute(spc, compilation));
    }
    
    private void Execute(SourceProductionContext spc, Compilation compilation)
    {
        // 1. Get dynamic code (from attribute, file, etc.)
        var dynamicCode = GetDynamicCode();
        
        // 2. Parse and compile
        var syntaxTree = CSharpSyntaxTree.ParseText(dynamicCode);
        var references = GetRequiredReferences(compilation);
        var ruleCompilation = CSharpCompilation.Create(
            assemblyName: "Dynamic." + Guid.NewGuid().ToString("N"),
            syntaxTrees: new[] { syntaxTree },
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );
        
        // 3. Emit to memory
        using var peStream = new MemoryStream();
        var emitResult = ruleCompilation.Emit(peStream);
        if (!emitResult.Success)
        {
            var errors = string.Join("\n", emitResult.Diagnostics
                .Where(d => d.Severity == DiagnosticSeverity.Error));
            spc.ReportDiagnostic(Diagnostic.Create(
                new DiagnosticDescriptor("ERR001", "Compilation failed", 
                    "{0}", "DynamicCode", DiagnosticSeverity.Error, true),
                Location.None, errors));
            return;
        }
        
        // 4. Load assembly
        peStream.Position = 0;
        var contractsAssembly = typeof(IGenRule).Assembly;
        var alc = new CustomAssemblyLoadContext(contractsAssembly);
        var dynamicAssembly = alc.LoadFromStream(peStream);
        
        // 5. Find and instantiate
        var ruleType = dynamicAssembly.GetType("MyRule");
        var instance = Activator.CreateInstance(ruleType);
        
        // 6. Pass context and invoke
        var context = new RoslynGenContext(spc, compilation);
        var runMethod = ruleType.GetMethod("Run");
        runMethod.Invoke(instance, new object[] { context });
    }
    
    private List<MetadataReference> GetRequiredReferences(Compilation compilation)
    {
        var refs = new List<MetadataReference>
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(IGenRule).Assembly.Location),
        };
        return refs;
    }
    
    private string GetDynamicCode()
    {
        return @"
using FlexGenerators.Contracts;

public sealed class MyRule : IGenRule
{
    public void Run(IGenContext context)
    {
        context.AddSource(""Generated.g.cs"", ""public class Generated {}"");
    }
}";
    }
}
```

## Best Practices

1. **Always use `AssemblyLoadContext`**: Don't use `Assembly.Load()` directly - use ALC for proper isolation
2. **Handle type loading failures gracefully**: Use try-catch around `GetTypes()` and handle `ReflectionTypeLoadException`
3. **Use interfaces for communication**: Define interfaces in a shared assembly (like `FlexGenerators.Contracts`)
4. **Pass lightweight objects**: Convert Roslyn types to simple DTOs/interfaces before passing
5. **Handle compilation errors**: Report diagnostics when dynamic code fails to compile
6. **Isolate dependencies**: Only reference assemblies that are guaranteed to be available
7. **Use name-based checks**: When type identity fails, fall back to string-based checks

## Reference Implementation

See `SourceRuleGenerator.cs` for a complete, production-ready implementation that handles all edge cases, type identity issues, and assembly loading scenarios.

