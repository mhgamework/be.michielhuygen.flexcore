# Code Generation Builder API Plan

## Overview

Add a fluent, structured code generation API to the rule system, similar to the API outlined in `ExampleProxyCodegenSystem.cs`. This API will make it easier to write rules by providing:
- Automatic indentation management
- Using statement tracking and generation
- Template string interpolation
- Structured code writing methods

## API Design from Example

From `ExampleProxyCodegenSystem.cs`, the desired API looks like:

```csharp
// Rules receive types via GenerateForType() - no need for generateFor()
var g = new CodeGen(type);             // Create generator, optionally with target type
g.import(type);                       // Track imports for the target type
g.write("public partial class {0}ComponentWrap", type.Name.Replace("Component", ""));
using (g.IndentScope())                // Indentation scope
{
    g.write("private FlexEntityHandle handle;");
    g.write("private ref {0} component => World.Db.GetComponentRef<{0}>(handle);", type.Name);
    
    foreach (var f in type.GetFields())
    {
        g.import(f.Type);              // Import field types
        g.write("public {0} {1} {{ get => component.{1}; set => component.{1} = value; }}", 
            f.TypeName, f.Name);
    }
}
```

## Implementation Plan

### 1. Create CodeGen Builder Class

**File:** `Packages/FlexSourceGenerators/Source~/FlexGenerators/FlexGenerators.Contracts/CodeGen.cs`

**Features:**
- `write(string)` - Write a line with current indentation
- `write(string, params object[])` - Write with string.Format
- `import(ITypeInfo)` or `import(string namespaceName)` - Track using statements
- `IndentScope()` - Returns IDisposable for indentation management
- `Indent()` / `Unindent()` - Manual indentation control
- `Append(string)` - Append without newline (for multi-line statements)
- `ToString()` - Get the generated code with using statements

**API Structure:**
```csharp
public sealed class CodeGen : IDisposable
{
    public CodeGen();
    public CodeGen(ITypeInfo targetType);  // Auto-detects namespace from target type
    
    // Basic writing
    public CodeGen write(string line);
    public CodeGen write(string format, params object[] args);
    public CodeGen append(string text);
    
    // Import management
    public CodeGen import(ITypeInfo type);
    public CodeGen import(string namespaceName);
    
    // Indentation
    public IDisposable IndentScope();
    public CodeGen Indent();
    public CodeGen Unindent();
    public CodeGen blank();
    
    // Namespace management (auto-handled when targetType provided)
    public CodeGen beginNamespace(string? namespaceName = null);  // Uses targetType namespace if null
    public CodeGen endNamespace();
    
    // Common patterns
    public CodeGen partialClass(string name, string? modifiers = null, bool matchTargetNamespace = true);
    public CodeGen partialStruct(string name, string? modifiers = null, bool matchTargetNamespace = true);
    public CodeGen @class(string name, string? modifiers = null);
    public CodeGen property(string type, string name, string? getter = null, string? setter = null);
    public CodeGen method(string signature, Action<CodeGen>? body = null);
    
    // Output
    public string ToString();  // Final output with usings and namespace
}
```

### 2. Extend ITypeInfo for CodeGen Support

**File:** `Packages/FlexSourceGenerators/Source~/FlexGenerators/FlexGenerators.Contracts/IGenContext.cs`

**Add to ITypeInfo:**
- `string NameGen { get; }` - Type name for code generation (may include namespace if not imported)
- `string Namespace { get; }` - Namespace name

**Considerations:**
- `NameGen` should return just the type name if namespace will be imported, or full qualified name if not
- Or: CodeGen tracks imports and can determine if full qualification needed

### 3. Add CodeGen Extension Methods (Optional)

**File:** `Packages/FlexSourceGenerators/Source~/FlexGenerators/FlexGenerators.Contracts/CodeGenExtensions.cs`

**Helper Methods (Optional):**
```csharp
public static CodeGen class_(this CodeGen gen, string name, string? modifiers = null)
{
    var line = modifiers != null ? $"{modifiers} class {name}" : $"class {name}";
    return gen.write(line).write("{{").Indent();
}

public static CodeGen endClass(this CodeGen gen) => gen.Unindent().write("}}");

// Other helper methods for common patterns
public static CodeGen namespace_(this CodeGen gen, string name) => gen.write($"namespace {name}").write("{{").Indent();
public static CodeGen endNamespace(this CodeGen gen) => gen.Unindent().write("}}");
```

### 4. Integration with IIncrementalGenContext

**Note:** Rules already receive types via `GenerateForType(ITypeInfo type, IIncrementalGenContext ctx)`, so they can create `CodeGen` directly:

```csharp
public void GenerateForType(ITypeInfo type, IIncrementalGenContext ctx)
{
    var g = new CodeGen(type);  // Pass target type to constructor
    // ... generate code ...
    ctx.AddSource($"{type.Name}.g.cs", g.ToString());
}
```

No need for `generateFor()` helper - rules use the types they receive from the generator.

### 5. Template String Interpolation

**Approach Options:**

**Option A: String.Format style**
```csharp
g.write("public {0} {1} {{ get => component.{1}; set => component.{1} = value; }}", 
    field.TypeName, field.Name);
```

**Option B: Interpolated string handlers (C# 10+)**
```csharp
g.write($"public {field.TypeName} {field.Name} {{ get => component.{field.Name}; set => component.{field.Name} = value; }}");
```

**Option C: Template substitution (similar to example)**
```csharp
g.write("public {TypeName} {Name} {{ get => component.{Name}; set => component.{Name} = value; }}",
    new { TypeName = field.TypeName, Name = field.Name });
```

**Decision:** Support Option A (String.Format) and Option C (anonymous object), plus allow direct interpolation in C# strings.

### 6. Implementation Details

**CodeGen Internal Structure:**
```csharp
internal class CodeGen
{
    private readonly StringBuilder _code = new();
    private readonly HashSet<string> _usings = new();
    private int _indentLevel = 0;
    private const int IndentSize = 4;
    private readonly ITypeInfo? _targetType;
    private string? _currentNamespace;
    private bool _namespaceOpened = false;
    
    private string CurrentIndent => new string(' ', _indentLevel * IndentSize);
    
    public CodeGen()
    {
    }
    
    public CodeGen(ITypeInfo targetType)
    {
        _targetType = targetType;
        // Auto-import target type's namespace if it exists
        if (targetType.Namespace != null)
        {
            _usings.Add(targetType.Namespace);
        }
    }
    
    public CodeGen write(string line)
    {
        _code.Append(CurrentIndent);
        _code.AppendLine(line);
        return this;
    }
    
    public CodeGen write(string format, params object[] args)
    {
        var line = string.Format(format, args);
        return write(line);
    }
    
    public IDisposable IndentScope()
    {
        Indent();
        return new IndentScopeHelper(this);
    }
    
    public CodeGen import(ITypeInfo type)
    {
        if (type.Namespace != null && !string.IsNullOrEmpty(type.Namespace))
        {
            _usings.Add(type.Namespace);
        }
        return this;
    }
    
    public CodeGen import(string namespaceName)
    {
        if (!string.IsNullOrEmpty(namespaceName))
        {
            _usings.Add(namespaceName);
        }
        return this;
    }
    
    public CodeGen beginNamespace(string? namespaceName = null)
    {
        var ns = namespaceName ?? _targetType?.Namespace;
        if (ns == null)
            return this; // Global namespace - no namespace block needed
        
        _currentNamespace = ns;
        write("namespace {0}", ns);
        write("{{");
        _namespaceOpened = true;
        Indent();
        return this;
    }
    
    public CodeGen endNamespace()
    {
        if (_namespaceOpened && _currentNamespace != null)
        {
            Unindent();
            write("}}");
            _namespaceOpened = false;
            _currentNamespace = null;
        }
        return this;
    }
    
    // Helper for partial classes that match target type
    public CodeGen partialClass(string name, string? modifiers = null, bool matchTargetNamespace = true)
    {
        if (matchTargetNamespace && _targetType != null && !_namespaceOpened)
        {
            beginNamespace(); // Auto-open target's namespace
        }
        
        var fullModifiers = modifiers != null ? modifiers + " partial" : "partial";
        write("{0} class {1}", fullModifiers, name);
        write("{{");
        Indent();
        return this;
    }
    
    // Helper for partial structs that match target type
    public CodeGen partialStruct(string name, string? modifiers = null, bool matchTargetNamespace = true)
    {
        if (matchTargetNamespace && _targetType != null && !_namespaceOpened)
        {
            beginNamespace(); // Auto-open target's namespace
        }
        
        var fullModifiers = modifiers != null ? modifiers + " partial" : "partial";
        write("{0} struct {1}", fullModifiers, name);
        write("{{");
        Indent();
        return this;
    }
    
    public override string ToString()
    {
        var sb = new StringBuilder();
        
        // Auto-generated header
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine();
        
        // Using statements (sorted)
        foreach (var usingName in _usings.OrderBy(u => u))
        {
            sb.AppendLine($"using {usingName};");
        }
        if (_usings.Count > 0)
        {
            sb.AppendLine();
        }
        
        // Generated code (includes namespace if opened)
        sb.Append(_code);
        
        // Ensure namespace is closed if it was opened
        if (_namespaceOpened && _currentNamespace != null)
        {
            sb.AppendLine(new string(' ', (_indentLevel - 1) * IndentSize) + "}}");
        }
        
        return sb.ToString();
    }
}
```

### 7. Update Example Rules

**File:** `Packages/FlexSourceGenerators/Source~/FlexGenerators/FlexGenerators.Rules/ExampleRule.cs`

**Convert ExampleRule to use CodeGen (simplified with namespace auto-handling):**
```csharp
[GeneratesFor("GenerateToString")]
public sealed class ExampleToStringRule : IIncrementalGenRule
{
    public void GenerateForType(ITypeInfo type, IIncrementalGenContext ctx)
    {
        if (type.Kind != TypeKind.Class || type.IsAbstract)
            return;

        var g = new CodeGen(type);  // Auto-imports target type's namespace
        g.import("System");
        g.import("System.Text");
        
        // Automatically uses target type's namespace for partial class
        g.partialClass(type.Name, "public")
            .write("public override string ToString()")
            .write("{{");
            using (g.IndentScope())
            {
                g.write("var sb = new StringBuilder();");
                g.write("sb.Append(\"{0} {{\");", type.Name);
                
                var properties = type.GetProperties()
                    .Where(p => p.Accessibility == Accessibility.Public && !p.IsStatic && p.HasGetter)
                    .ToList();
                
                for (int i = 0; i < properties.Count; i++)
                {
                    var prop = properties[i];
                    var comma = i < properties.Count - 1 ? "," : "";
                    g.write("sb.Append($\"{0}:{{{0}}}{1} \");", prop.Name, comma);
                }
                
                g.write("sb.Append(\"}}\");");
                g.write("return sb.ToString();");
            }
            g.write("}}");
        g.Unindent().write("}}");  // Close class
        g.endNamespace();  // Close namespace if it was auto-opened
        
        ctx.AddSource($"{type.Name}.ToString.g.cs", g.ToString());
    }
    
    public void GenerateForTypes(IEnumerable<ITypeInfo> types, IIncrementalGenContext ctx)
    {
        foreach (var type in types)
            GenerateForType(type, ctx);
    }
}
```

**Even simpler version - CodeGen handles namespace automatically in ToString():**
```csharp
public void GenerateForType(ITypeInfo type, IIncrementalGenContext ctx)
{
    if (type.Kind != TypeKind.Class || type.IsAbstract)
        return;

    var g = new CodeGen(type);
    g.import("System");
    g.import("System.Text");
    
    // beginNamespace() automatically uses target type's namespace
    g.beginNamespace();  // Uses type.Namespace automatically
    g.partialClass(type.Name, "public");
    using (g.IndentScope())
    {
        g.write("public override string ToString()")
          .write("{{");
        using (g.IndentScope())
        {
            // ... method body ...
        }
        g.write("}}");
    }
    g.Unindent().write("}}");  // Close class
    g.endNamespace();  // Close namespace
    
    ctx.AddSource($"{type.Name}.ToString.g.cs", g.ToString());
}
```

**Example Proxy Rule using CodeGen (with namespace auto-handling):**
```csharp
[GeneratesFor("GenerateProxy")]
public sealed class ProxyRule : IIncrementalGenRule
{
    public void GenerateForType(ITypeInfo type, IIncrementalGenContext ctx)
    {
        var g = new CodeGen(type);  // Auto-imports target namespace
        g.import("FlexEntityHandle");  // Import dependencies
        g.import("World");
        
        // Automatically uses target type's namespace
        g.beginNamespace();  // Opens target type's namespace
        
        var wrapperName = type.Name.Replace("Component", "") + "ComponentWrap";
        g.partialClass(wrapperName, "public");
        using (g.IndentScope())
        {
            g.write("private FlexEntityHandle handle;");
            g.write("private ref {0} component => World.Db.GetComponentRef<{0}>(handle);", type.Name);
            g.blank();
            
            foreach (var field in type.GetFields().Where(f => !f.IsStatic))
            {
                g.import(field.Type);  // Track field type namespace
                var propName = ToPascalCase(field.Name);
                g.write("public {0} {1}", field.TypeName, propName);
                using (g.IndentScope())
                {
                    g.write("get => component.{0};", field.Name);
                    if (!field.IsReadOnly)
                    {
                        g.write("set => component.{0} = value;", field.Name);
                    }
                }
            }
        }
        g.Unindent().write("}}");  // Close class
        g.endNamespace();  // Close namespace
        
        ctx.AddSource($"{type.Name}.ComponentWrap.g.cs", g.ToString());
    }
    
    private static string ToPascalCase(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        if (name.StartsWith("_"))
            name = name.Substring(1);
        return char.ToUpperInvariant(name[0]) + name.Substring(1);
    }
    
    public void GenerateForTypes(IEnumerable<ITypeInfo> types, IIncrementalGenContext ctx)
    {
        foreach (var type in types)
            GenerateForType(type, ctx);
    }
}
```

**Alternative: Using partialClass helper (even simpler):**
```csharp
public void GenerateForType(ITypeInfo type, IIncrementalGenContext ctx)
{
    var g = new CodeGen(type);
    g.import("FlexEntityHandle");
    g.import("World");
    
    // partialClass automatically handles namespace matching target type
    g.partialClass(type.Name, "public");  // matchTargetNamespace defaults to true
    using (g.IndentScope())
    {
        g.write("private FlexEntityHandle handle;");
        g.write("private ref {0} component => World.Db.GetComponentRef<{0}>(handle);", type.Name);
        
        foreach (var field in type.GetFields().Where(f => !f.IsStatic))
        {
            g.import(field.Type);
            var propName = ToPascalCase(field.Name);
            g.property(field.TypeName, propName,
                getter: $"component.{field.Name}",
                setter: field.IsReadOnly ? null : $"component.{field.Name} = value");
        }
    }
    g.Unindent().write("}}");  // Close class
    g.endNamespace();  // Close namespace if auto-opened
    
    ctx.AddSource($"{type.Name}.ComponentWrap.g.cs", g.ToString());
}
```

**Example: Partial struct generation**
```csharp
[GeneratesFor("GenerateExtensions")]
public sealed class StructExtensionRule : IIncrementalGenRule
{
    public void GenerateForType(ITypeInfo type, IIncrementalGenContext ctx)
    {
        if (type.Kind != TypeKind.Struct)
            return;
            
        var g = new CodeGen(type);
        g.import("System");
        
        // partialStruct automatically uses target struct's namespace
        g.partialStruct(type.Name, "public");
        using (g.IndentScope())
        {
            // Generate extension methods or properties for the struct
            g.write("public int GetHash()");
            g.write("{{");
            using (g.IndentScope())
            {
                g.write("// Implementation");
            }
            g.write("}}");
        }
        g.Unindent().write("}}");  // Close struct
        g.endNamespace();  // Close namespace if auto-opened
        
        ctx.AddSource($"{type.Name}.Extensions.g.cs", g.ToString());
    }
    
    public void GenerateForTypes(IEnumerable<ITypeInfo> types, IIncrementalGenContext ctx)
    {
        foreach (var type in types)
            GenerateForType(type, ctx);
    }
}
```

**Example: Supporting both classes and structs**
```csharp
[GeneratesFor("GenerateToString")]
public sealed class ToStringRule : IIncrementalGenRule
{
    public void GenerateForType(ITypeInfo type, IIncrementalGenContext ctx)
    {
        var g = new CodeGen(type);
        g.import("System");
        g.import("System.Text");
        
        // Choose partialClass or partialStruct based on target type
        if (type.Kind == TypeKind.Class)
        {
            g.partialClass(type.Name, "public");
        }
        else if (type.Kind == TypeKind.Struct)
        {
            g.partialStruct(type.Name, "public");
        }
        else
        {
            return; // Not supported
        }
        
        using (g.IndentScope())
        {
            g.write("public override string ToString()");
            g.write("{{");
            using (g.IndentScope())
            {
                // ... implementation ...
            }
            g.write("}}");
        }
        g.Unindent().write("}}");  // Close class/struct
        g.endNamespace();
        
        ctx.AddSource($"{type.Name}.ToString.g.cs", g.ToString());
    }
    
    public void GenerateForTypes(IEnumerable<ITypeInfo> types, IIncrementalGenContext ctx)
    {
        foreach (var type in types)
            GenerateForType(type, ctx);
    }
}
```

## Files to Create/Modify

1. **Create:** `FlexGenerators.Contracts/CodeGen.cs` - Main builder class
2. **Create:** `FlexGenerators.Contracts/CodeGenExtensions.cs` - Extension methods
3. **Modify:** `FlexGenerators.Contracts/IGenContext.cs` - Consider adding CodeGen helper (optional)
4. **Modify:** `FlexGenerators.Rules/ExampleRule.cs` - Convert to use CodeGen API
5. **Create:** `FlexGenerators.Rules/SampleProxyRule.cs` - Example using CodeGen for proxy generation

## Design Decisions

### Indentation Management
- **Automatic**: `write()` automatically adds current indentation
- **Scope-based**: `IndentScope()` for C# `using` pattern
- **Manual**: `Indent()`/`Unindent()` for fine control

### Using Statement Tracking
- **Implicit**: When `import(type)` is called, namespace is tracked
- **Explicit**: Can also `import("System.Collections.Generic")`
- **Output**: All usings appear at top, sorted alphabetically

### String Formatting
- **Primary**: Support `string.Format` style via `write(format, args)`
- **Secondary**: Support direct string interpolation (C# compiler handles)
- **Optional**: Template substitution with anonymous objects

### Namespace Handling
- **Automatic**: When `CodeGen(targetType)` is used, target type's namespace is auto-imported
- **Auto-matching**: `partialClass()` and `partialStruct()` can automatically open target type's namespace
- **Explicit**: Use `beginNamespace()` to explicitly control namespace (defaults to target type's namespace if not specified)
- **Helper**: `endNamespace()` closes namespace block
- **Global namespace**: If target type has no namespace, no namespace block is generated

### Partial Class vs Partial Struct
- **partialClass()**: Generates `partial class` - use when target type is a class
- **partialStruct()**: Generates `partial struct` - use when target type is a struct
- Both methods support the same parameters and automatic namespace matching
- Use `type.Kind == TypeKind.Class` or `type.Kind == TypeKind.Struct` to determine which helper to use

## Testing Considerations

- Test indentation scoping (nested)
- Test using statement deduplication and sorting
- Test template string substitution
- Test multi-line code generation
- Verify generated code compiles correctly
- Test with various namespace scenarios

## Example Usage Patterns

Rules receive types via `GenerateForType()` - no `generateFor()` helper needed since rules are already scoped to their target types via `[GeneratesForAttribute]`.

**Pattern 1: Simple rule with CodeGen (namespace auto-handled)**
```csharp
[GeneratesFor("MyAttribute")]
public sealed class MyRule : IIncrementalGenRule
{
    public void GenerateForType(ITypeInfo type, IIncrementalGenContext ctx)
    {
        var g = new CodeGen(type);  // Auto-imports target's namespace
        // Generate partial class in same namespace as target
        g.partialClass(type.Name, "public");
        using (g.IndentScope())
        {
            // ... generate code ...
        }
        g.Unindent().write("}}");
        g.endNamespace();  // Close namespace if auto-opened
        ctx.AddSource($"{type.Name}.g.cs", g.ToString());
    }
}
```

**Pattern 1b: Even simpler - let partialClass handle everything**
```csharp
public void GenerateForType(ITypeInfo type, IIncrementalGenContext ctx)
{
    var g = new CodeGen(type);
    // partialClass automatically opens target's namespace and creates partial class
    g.partialClass(type.Name, "public")
        .write("// Generated code here");
    g.Unindent().write("}}");
    g.endNamespace();
    ctx.AddSource($"{type.Name}.g.cs", g.ToString());
}
```

**Pattern 1c: Partial struct example**
```csharp
public void GenerateForType(ITypeInfo type, IIncrementalGenContext ctx)
{
    if (type.Kind != TypeKind.Struct)
        return;
        
    var g = new CodeGen(type);
    // partialStruct automatically opens target's namespace and creates partial struct
    g.partialStruct(type.Name, "public")
        .write("// Generated code for struct");
    g.Unindent().write("}}");
    g.endNamespace();
    ctx.AddSource($"{type.Name}.g.cs", g.ToString());
}
```

**Pattern 2: Using extension helpers (if provided)**
```csharp
var g = new CodeGen(type);
g.class_("MyClass", "public partial")
    .write("// ...")
    .endClass();
```

## Migration Path

1. Create CodeGen class and basic functionality
2. Add to Contracts project
3. Update ExampleRule to demonstrate usage
4. Document API with examples
5. Rules can adopt gradually (backward compatible - old StringBuilder approach still works)

