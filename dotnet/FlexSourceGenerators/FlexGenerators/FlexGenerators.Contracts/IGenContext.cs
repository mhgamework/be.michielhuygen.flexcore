using System;
using System.Collections.Generic;

namespace FlexGenerators.Contracts;

/// <summary>
/// Context provided to IGenRule implementations, giving access to reflection data and code emission.
/// </summary>
public interface IGenContext
{
    /// <summary>
    /// Adds a generated source file to the compilation.
    /// </summary>
    /// <param name="hintName">A unique hint name for the file (e.g., "MyClass.g.cs")</param>
    /// <param name="sourceCode">The C# source code to add</param>
    void AddSource(string hintName, string sourceCode);

    /// <summary>
    /// Gets all types (classes, structs, interfaces, enums) in the compilation.
    /// </summary>
    IEnumerable<ITypeInfo> GetAllTypes();

    /// <summary>
    /// Finds types that have a specific attribute applied.
    /// </summary>
    /// <param name="attributeName">Simple name of the attribute (without "Attribute" suffix), e.g., "GenerateProxy"</param>
    IEnumerable<ITypeInfo> GetTypesWithAttribute(string attributeName);
    
    /// <summary>
    /// Reports a diagnostic message to the user.
    /// </summary>
    void ReportDiagnostic(DiagnosticSeverity2 severity, string message, string? location = null);

    // Typed overloads to target precise declaration locations
    void ReportDiagnostic(DiagnosticSeverity2 severity, string message, ITypeInfo type);
    void ReportDiagnostic(DiagnosticSeverity2 severity, string message, IFieldInfo field);
    void ReportDiagnostic(DiagnosticSeverity2 severity, string message, IMethodInfo method);
    void ReportDiagnostic(DiagnosticSeverity2 severity, string message, IPropertyInfo property);

    // Overloads with explicit diagnostic ID
    void ReportDiagnostic(DiagnosticSeverity2 severity, string id, string message, string? location = null);
    void ReportDiagnostic(DiagnosticSeverity2 severity, string id, string message, ITypeInfo type);
    void ReportDiagnostic(DiagnosticSeverity2 severity, string id, string message, IFieldInfo field);
    void ReportDiagnostic(DiagnosticSeverity2 severity, string id, string message, IMethodInfo method);
    void ReportDiagnostic(DiagnosticSeverity2 severity, string id, string message, IPropertyInfo property);
}

/// <summary>
/// Simplified type information for code generation rules.
/// This is NOT a full Roslyn symbol - it's a lightweight wrapper to avoid type loading issues.
/// </summary>
public interface ITypeInfo : IEquatable<ITypeInfo>
{
    /// <summary>The simple name of the type (e.g., "MyClass")</summary>
    string Name { get; }
    
    /// <summary>The fully qualified name including namespace (e.g., "MyNamespace.MyClass")</summary>
    string FullName { get; }
    
    /// <summary>
    /// Fully-qualified C# display name including global:: prefix and special types (e.g., int),
    /// suitable for robust code generation.
    /// </summary>
    string FullyQualifiedName { get; }
    
    /// <summary>True if this is a constructed generic type.</summary>
    bool IsGenericType { get; }
    
    /// <summary>True if this type is nested within another type.</summary>
    bool IsNestedType { get; }
    
    /// <summary>The containing (declaring) type if nested; null otherwise.</summary>
    ITypeInfo? ContainingType { get; }
    
    /// <summary>Type arguments for constructed generic types (empty otherwise).</summary>
    IEnumerable<ITypeInfo> GetTypeArguments();
    
    /// <summary>All interfaces implemented by this type (direct and inherited).</summary>
    IEnumerable<ITypeInfo> GetInterfaces();
    
    /// <summary>Checks whether this type implements the specified interface (match by full name).</summary>
    bool ImplementsInterface(string interfaceFullName);
    
    /// <summary>The containing namespace (e.g., "MyNamespace"), or null for global namespace</summary>
    string? Namespace { get; }
    
    /// <summary>Type kind: Class, Struct, Interface, Enum</summary>
    TypeKind Kind { get; }
    
    /// <summary>Type visibility</summary>
    Accessibility Accessibility { get; }
    
    /// <summary>Is this an abstract class?</summary>
    bool IsAbstract { get; }
    
    /// <summary>Is this a sealed class?</summary>
    bool IsSealed { get; }
    
    /// <summary>Is this a static class?</summary>
    bool IsStatic { get; }
    
    /// <summary>True if this is a user-defined struct (not a primitive or special type like int, bool, etc.)</summary>
    bool IsUserDefinedStruct { get; }

    /// <summary>True if the type is unmanaged (can be copied as raw memory, no references).</summary>
    bool IsUnmanagedType { get; }

    /// <summary>
    /// True if the type is declared in the source of the compilation being generated, false for a type from a referenced
    /// assembly. A rule runs on every assembly that references it: generate only for types from source, read the rest.
    /// </summary>
    bool IsFromSource { get; }

    /// <summary>All fields declared in this type</summary>
    IEnumerable<IFieldInfo> GetFields();
    
    /// <summary>All properties declared in this type</summary>
    IEnumerable<IPropertyInfo> GetProperties();
    
    /// <summary>All methods declared in this type</summary>
    IEnumerable<IMethodInfo> GetMethods();
    
    /// <summary>All attributes applied to this type</summary>
    IEnumerable<IAttributeInfo> GetAttributes();
    
    /// <summary>Check if this type has a specific attribute</summary>
    bool HasAttribute(string attributeName);
}

public interface IFieldInfo
{
    string Name { get; }
    ITypeInfo Type { get; }
    bool IsStatic { get; }
    bool IsReadOnly { get; }
    Accessibility Accessibility { get; }
    IEnumerable<IAttributeInfo> GetAttributes();
}

public interface IPropertyInfo
{
    string Name { get; }
    ITypeInfo Type { get; }
    bool IsStatic { get; }
    bool HasGetter { get; }
    bool HasSetter { get; }
    Accessibility Accessibility { get; }
    IEnumerable<IAttributeInfo> GetAttributes();
}

public interface IMethodInfo
{
    string Name { get; }
    ITypeInfo ReturnType { get; }
    bool IsStatic { get; }
    Accessibility Accessibility { get; }
    IEnumerable<IParameterInfo> GetParameters();
    IEnumerable<IAttributeInfo> GetAttributes();
}

public interface IParameterInfo
{
    string Name { get; }
    ITypeInfo Type { get; }
    ParameterPassingKind PassingKind { get; }
}

public interface IAttributeInfo
{
    string Name { get; }

    /// <summary>
    /// Ordered constructor arguments supplied to the attribute, matching the constructor signature.
    /// </summary>
    IReadOnlyList<AttributeValue> ConstructorArguments { get; }

    /// <summary>
    /// Fields/properties assigned via named arguments (e.g., <c>[Foo(Name = "bar")]</c>).
    /// </summary>
    IReadOnlyDictionary<string, AttributeValue> Fields { get; }

    /// <summary>
    /// Attempts to get the value assigned to a specific field/property on the attribute.
    /// WARN: if nothing is set this does not work, defaults not implemented
    /// </summary>
    bool TryGetFieldValue(string fieldName, out AttributeValue value);
}

/// <summary>
/// Represents a compile-time constant value supplied to an attribute.
/// </summary>
public readonly struct AttributeValue
{
    private static readonly IReadOnlyList<AttributeValue> EmptyArray = Array.Empty<AttributeValue>();

    private AttributeValue(AttributeValueKind kind, object? rawValue, AttributeEnumValue? enumValue, IReadOnlyList<AttributeValue>? arrayElements)
    {
        Kind = kind;
        RawValue = rawValue;
        EnumValue = enumValue;
        ArrayElements = arrayElements ?? EmptyArray;
    }

    public AttributeValueKind Kind { get; }

    /// <summary>Gets the raw value when <see cref="Kind"/> is <see cref="AttributeValueKind.Primitive"/>, <see cref="AttributeValueKind.Type"/>, or <see cref="AttributeValueKind.Error"/>.</summary>
    public object? RawValue { get; }

    /// <summary>Gets the primitive value (string, bool, int, etc.) when <see cref="Kind"/> is <see cref="AttributeValueKind.Primitive"/>.</summary>
    public object? PrimitiveValue => Kind == AttributeValueKind.Primitive ? RawValue : null;

    /// <summary>Gets the referenced type when <see cref="Kind"/> is <see cref="AttributeValueKind.Type"/>.</summary>
    public ITypeInfo? TypeValue => Kind == AttributeValueKind.Type ? (ITypeInfo?)RawValue : null;

    /// <summary>Gets enum metadata when <see cref="Kind"/> is <see cref="AttributeValueKind.Enum"/>.</summary>
    public AttributeEnumValue? EnumValue { get; }

    /// <summary>Gets child values when <see cref="Kind"/> is <see cref="AttributeValueKind.Array"/>.</summary>
    public IReadOnlyList<AttributeValue> ArrayElements { get; }

    public bool IsNull => Kind == AttributeValueKind.Null;

    public static AttributeValue Null => new(AttributeValueKind.Null, null, null, null);

    public static AttributeValue FromPrimitive(object? value) => new(AttributeValueKind.Primitive, value, null, null);

    public static AttributeValue FromType(ITypeInfo type) => new(AttributeValueKind.Type, type ?? throw new ArgumentNullException(nameof(type)), null, null);

    public static AttributeValue FromEnum(AttributeEnumValue enumValue) => new(AttributeValueKind.Enum, null, enumValue, null);

    public static AttributeValue FromArray(IReadOnlyList<AttributeValue> elements) => new(AttributeValueKind.Array, null, null, elements ?? EmptyArray);

    public static AttributeValue Error(string? message = null) => new(AttributeValueKind.Error, message, null, null);
}

/// <summary>
/// Describes an enum constant supplied to an attribute.
/// </summary>
public readonly struct AttributeEnumValue
{
    public AttributeEnumValue(ITypeInfo enumType, string? memberName, object? underlyingValue)
    {
        EnumType = enumType ?? throw new ArgumentNullException(nameof(enumType));
        MemberName = memberName;
        UnderlyingValue = underlyingValue;
    }

    public ITypeInfo EnumType { get; }
    public string? MemberName { get; }
    public object? UnderlyingValue { get; }
}

public enum AttributeValueKind
{
    Null,
    Primitive,
    Enum,
    Type,
    Array,
    Error
}

public enum TypeKind
{
    Unknown,
    Class,
    Struct,
    Interface,
    Enum,
    Delegate
}

public enum Accessibility
{
    NotApplicable,
    Private,
    ProtectedAndInternal,
    Protected,
    Internal,
    ProtectedOrInternal,
    Public
}

public enum ParameterPassingKind
{
    Regular,
    In,
    Ref,
    Out
}

public enum DiagnosticSeverity2
{
    Hidden,
    Info,
    Warning,
    Error
}



