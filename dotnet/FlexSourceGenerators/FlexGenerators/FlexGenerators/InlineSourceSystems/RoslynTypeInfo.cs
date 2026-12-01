using System;
using System.Collections.Generic;
using System.Linq;
using FlexGenerators.Contracts;
using Microsoft.CodeAnalysis;

namespace FlexGenerators.PluginRules;

/// <summary>
/// Wraps a Roslyn INamedTypeSymbol to implement ITypeInfo.
/// This provides a stable API for user rules without exposing Roslyn types.
/// </summary>
internal sealed class RoslynTypeInfo : ITypeInfo
{
    private readonly ITypeSymbol _symbol;
    private ITypeInfo? _containingType;

    internal ISymbol UnderlyingSymbol => _symbol;
    
    private static readonly SymbolDisplayFormat FullyQualifiedTypeFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Included,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions:
            SymbolDisplayMiscellaneousOptions.ExpandNullable |
            SymbolDisplayMiscellaneousOptions.UseSpecialTypes |
            SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

    public RoslynTypeInfo(ITypeSymbol symbol)
    {
        _symbol = symbol ?? throw new ArgumentNullException(nameof(symbol));
    }

    public string Name => _symbol.Name;

    public string FullName => _symbol.ToDisplayString();

    public string FullyQualifiedName => _symbol.ToDisplayString(FullyQualifiedTypeFormat);

    public bool IsGenericType => _symbol is INamedTypeSymbol nts && nts.IsGenericType;

    public bool IsNestedType => (_symbol as INamedTypeSymbol)?.ContainingType != null;

    public ITypeInfo? ContainingType
    {
        get
        {
            var named = _symbol as INamedTypeSymbol;
            if (named?.ContainingType is null)
                return null;
            return _containingType ??= new RoslynTypeInfo(named.ContainingType);
        }
    }

    private IReadOnlyList<ITypeInfo>? _typeArguments;
    public IEnumerable<ITypeInfo> GetTypeArguments()
    {
        if (_typeArguments != null) return _typeArguments;
        if (_symbol is INamedTypeSymbol nts && nts.IsGenericType)
        {
            _typeArguments = nts.TypeArguments.Select(t => (ITypeInfo)new RoslynTypeInfo(t)).ToArray();
            return _typeArguments;
        }
        _typeArguments = Array.Empty<ITypeInfo>();
        return _typeArguments;
    }

    private IReadOnlyList<ITypeInfo>? _interfaces;
    public IEnumerable<ITypeInfo> GetInterfaces()
    {
        if (_interfaces != null) return _interfaces;
        if (_symbol is INamedTypeSymbol nts)
        {
            _interfaces = nts.AllInterfaces.Select(i => (ITypeInfo)new RoslynTypeInfo(i)).ToArray();
            return _interfaces;
        }
        _interfaces = Array.Empty<ITypeInfo>();
        return _interfaces;
    }

    public bool ImplementsInterface(string interfaceFullName)
    {
        if (string.IsNullOrEmpty(interfaceFullName)) return false;
        if (_symbol is not INamedTypeSymbol nts) return false;
        foreach (var i in nts.AllInterfaces)
        {
            var nameFq = i.ToDisplayString(FullyQualifiedTypeFormat);
            if (string.Equals(nameFq, interfaceFullName, StringComparison.Ordinal))
                return true;
            // Also allow non-global and metadata/simple matches for convenience
            if (string.Equals(i.ToDisplayString(), interfaceFullName, StringComparison.Ordinal))
                return true;
            if (string.Equals(i.MetadataName, interfaceFullName, StringComparison.Ordinal))
                return true;
            if (string.Equals(i.Name, interfaceFullName, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    public string? Namespace =>
        _symbol.ContainingNamespace?.IsGlobalNamespace == true
            ? null
            : _symbol.ContainingNamespace?.ToDisplayString();

    public Contracts.TypeKind Kind => _symbol.TypeKind switch
    {
        Microsoft.CodeAnalysis.TypeKind.Class => Contracts.TypeKind.Class,
        Microsoft.CodeAnalysis.TypeKind.Struct => Contracts.TypeKind.Struct,
        Microsoft.CodeAnalysis.TypeKind.Interface => Contracts.TypeKind.Interface,
        Microsoft.CodeAnalysis.TypeKind.Enum => Contracts.TypeKind.Enum,
        Microsoft.CodeAnalysis.TypeKind.Delegate => Contracts.TypeKind.Delegate,
        _ => Contracts.TypeKind.Unknown
    };

    public Contracts.Accessibility Accessibility => ConvertAccessibility(_symbol.DeclaredAccessibility);

    public bool IsAbstract => _symbol.IsAbstract;

    public bool IsSealed => _symbol.IsSealed;

    public bool IsStatic => _symbol.IsStatic;

    public bool IsUserDefinedStruct =>
        _symbol is INamedTypeSymbol nts &&
        nts.TypeKind == Microsoft.CodeAnalysis.TypeKind.Struct &&
        nts.SpecialType == SpecialType.None &&
        !nts.IsTupleType;

    public bool IsUnmanagedType => _symbol.IsUnmanagedType;

    public bool IsFromSource => _symbol.Locations.Any(l => l.IsInSource);

    public IEnumerable<IFieldInfo> GetFields()
    {
        return _symbol.GetMembers()
            .OfType<IFieldSymbol>()
            .Select(f => new RoslynFieldInfo(f));
    }

    public IEnumerable<IPropertyInfo> GetProperties()
    {
        return _symbol.GetMembers()
            .OfType<IPropertySymbol>()
            .Select(p => new RoslynPropertyInfo(p));
    }

    public IEnumerable<IMethodInfo> GetMethods()
    {
        return _symbol.GetMembers()
            .OfType<IMethodSymbol>()
            .Where(m => m.MethodKind == MethodKind.Ordinary) // Filter out constructors, property accessors, etc.
            .Select(m => new RoslynMethodInfo(m));
    }

    public IEnumerable<IAttributeInfo> GetAttributes()
    {
        return _symbol.GetAttributes()
            .Select(a => new RoslynAttributeInfo(a));
    }

    public bool HasAttribute(string attributeName)
    {
        var nameWithoutSuffix = attributeName.EndsWith("Attribute")
            ? attributeName.Substring(0, attributeName.Length - "Attribute".Length)
            : attributeName;

        return _symbol.GetAttributes().Any(a =>
            a.AttributeClass?.Name == attributeName ||
            a.AttributeClass?.Name == nameWithoutSuffix ||
            a.AttributeClass?.Name == nameWithoutSuffix + "Attribute");
    }

    private static Contracts.Accessibility ConvertAccessibility(Microsoft.CodeAnalysis.Accessibility accessibility)
    {
        return accessibility switch
        {
            Microsoft.CodeAnalysis.Accessibility.NotApplicable => Contracts.Accessibility.NotApplicable,
            Microsoft.CodeAnalysis.Accessibility.Private => Contracts.Accessibility.Private,
            Microsoft.CodeAnalysis.Accessibility.ProtectedAndInternal => Contracts.Accessibility.ProtectedAndInternal,
            Microsoft.CodeAnalysis.Accessibility.Protected => Contracts.Accessibility.Protected,
            Microsoft.CodeAnalysis.Accessibility.Internal => Contracts.Accessibility.Internal,
            Microsoft.CodeAnalysis.Accessibility.ProtectedOrInternal => Contracts.Accessibility.ProtectedOrInternal,
            Microsoft.CodeAnalysis.Accessibility.Public => Contracts.Accessibility.Public,
            _ => Contracts.Accessibility.NotApplicable
        };
    }

    private bool Equals(RoslynTypeInfo other)
    {
        return _symbol.Equals(other._symbol, SymbolEqualityComparer.Default);
    }

    bool IEquatable<ITypeInfo>.Equals(ITypeInfo? other)
    {
        if (!(other is RoslynTypeInfo rti)) return false;
        return Equals(rti);
    }

    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj) || obj is RoslynTypeInfo other && Equals(other);
    }

    public override int GetHashCode()
    {
        return SymbolEqualityComparer.Default.GetHashCode(_symbol);
    }
}

internal sealed class RoslynFieldInfo : IFieldInfo
{
    private readonly IFieldSymbol _symbol;
    private ITypeInfo? _type;

    internal ISymbol UnderlyingSymbol => _symbol;

    public RoslynFieldInfo(IFieldSymbol symbol)
    {
        _symbol = symbol ?? throw new ArgumentNullException(nameof(symbol));
    }

    public string Name => _symbol.Name;
    public ITypeInfo Type => _type ??= new RoslynTypeInfo(_symbol.Type);
    public bool IsStatic => _symbol.IsStatic;
    public bool IsReadOnly => _symbol.IsReadOnly;
    public Contracts.Accessibility Accessibility => ConvertAccessibility(_symbol.DeclaredAccessibility);

    public IEnumerable<IAttributeInfo> GetAttributes()
    {
        return _symbol.GetAttributes().Select(a => new RoslynAttributeInfo(a));
    }

    private static Contracts.Accessibility ConvertAccessibility(Microsoft.CodeAnalysis.Accessibility accessibility)
    {
        return accessibility switch
        {
            Microsoft.CodeAnalysis.Accessibility.NotApplicable => Contracts.Accessibility.NotApplicable,
            Microsoft.CodeAnalysis.Accessibility.Private => Contracts.Accessibility.Private,
            Microsoft.CodeAnalysis.Accessibility.ProtectedAndInternal => Contracts.Accessibility.ProtectedAndInternal,
            Microsoft.CodeAnalysis.Accessibility.Protected => Contracts.Accessibility.Protected,
            Microsoft.CodeAnalysis.Accessibility.Internal => Contracts.Accessibility.Internal,
            Microsoft.CodeAnalysis.Accessibility.ProtectedOrInternal => Contracts.Accessibility.ProtectedOrInternal,
            Microsoft.CodeAnalysis.Accessibility.Public => Contracts.Accessibility.Public,
            _ => Contracts.Accessibility.NotApplicable
        };
    }
}

internal sealed class RoslynPropertyInfo : IPropertyInfo
{
    private readonly IPropertySymbol _symbol;
    private ITypeInfo? _type;

    internal ISymbol UnderlyingSymbol => _symbol;

    public RoslynPropertyInfo(IPropertySymbol symbol)
    {
        _symbol = symbol ?? throw new ArgumentNullException(nameof(symbol));
    }

    public string Name => _symbol.Name;
    public ITypeInfo Type => _type ??= new RoslynTypeInfo(_symbol.Type);
    public bool IsStatic => _symbol.IsStatic;
    public bool HasGetter => _symbol.GetMethod is not null;
    public bool HasSetter => _symbol.SetMethod is not null;
    public Contracts.Accessibility Accessibility => ConvertAccessibility(_symbol.DeclaredAccessibility);

    public IEnumerable<IAttributeInfo> GetAttributes()
    {
        return _symbol.GetAttributes().Select(a => new RoslynAttributeInfo(a));
    }

    private static Contracts.Accessibility ConvertAccessibility(Microsoft.CodeAnalysis.Accessibility accessibility)
    {
        return accessibility switch
        {
            Microsoft.CodeAnalysis.Accessibility.NotApplicable => Contracts.Accessibility.NotApplicable,
            Microsoft.CodeAnalysis.Accessibility.Private => Contracts.Accessibility.Private,
            Microsoft.CodeAnalysis.Accessibility.ProtectedAndInternal => Contracts.Accessibility.ProtectedAndInternal,
            Microsoft.CodeAnalysis.Accessibility.Protected => Contracts.Accessibility.Protected,
            Microsoft.CodeAnalysis.Accessibility.Internal => Contracts.Accessibility.Internal,
            Microsoft.CodeAnalysis.Accessibility.ProtectedOrInternal => Contracts.Accessibility.ProtectedOrInternal,
            Microsoft.CodeAnalysis.Accessibility.Public => Contracts.Accessibility.Public,
            _ => Contracts.Accessibility.NotApplicable
        };
    }
}

internal sealed class RoslynMethodInfo : IMethodInfo
{
    private readonly IMethodSymbol _symbol;
    private ITypeInfo? _returnType;

    internal ISymbol UnderlyingSymbol => _symbol;

    public RoslynMethodInfo(IMethodSymbol symbol)
    {
        _symbol = symbol ?? throw new ArgumentNullException(nameof(symbol));
    }

    public string Name => _symbol.Name;
    public ITypeInfo ReturnType => _returnType ??= new RoslynTypeInfo(_symbol.ReturnType);
    public bool IsStatic => _symbol.IsStatic;
    public Contracts.Accessibility Accessibility => ConvertAccessibility(_symbol.DeclaredAccessibility);

    public IEnumerable<IParameterInfo> GetParameters()
    {
        return _symbol.Parameters.Select(p => new RoslynParameterInfo(p));
    }

    public IEnumerable<IAttributeInfo> GetAttributes()
    {
        return _symbol.GetAttributes().Select(a => new RoslynAttributeInfo(a));
    }

    private static Contracts.Accessibility ConvertAccessibility(Microsoft.CodeAnalysis.Accessibility accessibility)
    {
        return accessibility switch
        {
            Microsoft.CodeAnalysis.Accessibility.NotApplicable => Contracts.Accessibility.NotApplicable,
            Microsoft.CodeAnalysis.Accessibility.Private => Contracts.Accessibility.Private,
            Microsoft.CodeAnalysis.Accessibility.ProtectedAndInternal => Contracts.Accessibility.ProtectedAndInternal,
            Microsoft.CodeAnalysis.Accessibility.Protected => Contracts.Accessibility.Protected,
            Microsoft.CodeAnalysis.Accessibility.Internal => Contracts.Accessibility.Internal,
            Microsoft.CodeAnalysis.Accessibility.ProtectedOrInternal => Contracts.Accessibility.ProtectedOrInternal,
            Microsoft.CodeAnalysis.Accessibility.Public => Contracts.Accessibility.Public,
            _ => Contracts.Accessibility.NotApplicable
        };
    }
}

internal sealed class RoslynParameterInfo : IParameterInfo
{
    private readonly IParameterSymbol _symbol;
    private ITypeInfo? _type;

    public RoslynParameterInfo(IParameterSymbol symbol)
    {
        _symbol = symbol ?? throw new ArgumentNullException(nameof(symbol));
    }

    public string Name => _symbol.Name;
    public ITypeInfo Type => _type ??= new RoslynTypeInfo(_symbol.Type);
    public Contracts.ParameterPassingKind PassingKind => _symbol.RefKind switch
    {
        RefKind.None => Contracts.ParameterPassingKind.Regular,
        RefKind.In => Contracts.ParameterPassingKind.In,
        RefKind.Ref => Contracts.ParameterPassingKind.Ref,
        RefKind.Out => Contracts.ParameterPassingKind.Out,
        _ => Contracts.ParameterPassingKind.Regular
    };
}

internal sealed class RoslynAttributeInfo : IAttributeInfo
{
    private readonly AttributeData _attribute;
    private readonly IReadOnlyList<AttributeValue> _constructorArguments;
    private readonly IReadOnlyDictionary<string, AttributeValue> _fields;
    private static readonly IReadOnlyList<AttributeValue> EmptyValues = Array.Empty<AttributeValue>();
    private static readonly IReadOnlyDictionary<string, AttributeValue> EmptyFields =
        new Dictionary<string, AttributeValue>(0, StringComparer.Ordinal);

    public RoslynAttributeInfo(AttributeData attribute)
    {
        _attribute = attribute ?? throw new ArgumentNullException(nameof(attribute));
        _constructorArguments = attribute.ConstructorArguments.Length == 0
            ? EmptyValues
            : attribute.ConstructorArguments.Select(ConvertTypedConstant).ToArray();

        if (attribute.NamedArguments.Length == 0)
        {
            _fields = EmptyFields;
        }
        else
        {
            var dict = new Dictionary<string, AttributeValue>(attribute.NamedArguments.Length, StringComparer.Ordinal);
            foreach (var kvp in attribute.NamedArguments)
            {
                dict[kvp.Key] = ConvertTypedConstant(kvp.Value);
            }
            _fields = dict;
        }
    }

    public string Name => _attribute.AttributeClass?.Name ?? "Unknown";

    public IReadOnlyList<AttributeValue> ConstructorArguments => _constructorArguments;

    public IReadOnlyDictionary<string, AttributeValue> Fields => _fields;

    public bool TryGetFieldValue(string fieldName, out AttributeValue value)
    {
        if (string.IsNullOrWhiteSpace(fieldName))
        {
            value = AttributeValue.Null;
            return false;
        }

        return _fields.TryGetValue(fieldName, out value);
    }

    private static AttributeValue ConvertTypedConstant(TypedConstant constant)
    {
        if (constant.IsNull)
            return AttributeValue.Null;

        switch (constant.Kind)
        {
            case TypedConstantKind.Array:
                if (constant.Values.IsDefaultOrEmpty)
                    return AttributeValue.FromArray(EmptyValues);
                var items = constant.Values.Select(ConvertTypedConstant).ToArray();
                return AttributeValue.FromArray(items);

            case TypedConstantKind.Type:
                if (constant.Value is ITypeSymbol typeSymbol)
                    return AttributeValue.FromType(new RoslynTypeInfo(typeSymbol));
                return AttributeValue.Error("Type symbol missing from attribute argument.");

            // Roslyn reports an enum argument ([StructLayout(LayoutKind.Explicit)]) as TypedConstantKind.Enum, not as a Primitive of enum type
            case TypedConstantKind.Enum:
            case TypedConstantKind.Primitive:
                if (constant.Type is INamedTypeSymbol named && named.TypeKind == Microsoft.CodeAnalysis.TypeKind.Enum)
                {
                    var enumInfo = new RoslynTypeInfo(named);
                    var memberName = FindEnumMemberName(named, constant.Value);
                    var enumValue = new AttributeEnumValue(enumInfo, memberName, constant.Value);
                    return AttributeValue.FromEnum(enumValue);
                }
                return AttributeValue.FromPrimitive(constant.Value);

            case TypedConstantKind.Error:
            default:
                return AttributeValue.Error("Unable to materialize attribute constant.");
        }
    }

    private static string? FindEnumMemberName(INamedTypeSymbol enumSymbol, object? constantValue)
    {
        foreach (var member in enumSymbol.GetMembers().OfType<IFieldSymbol>())
        {
            if (!member.HasConstantValue)
                continue;
            if (Equals(member.ConstantValue, constantValue))
                return member.Name;
        }

        return null;
    }
}



