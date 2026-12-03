using System;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;
using System.Security;
using FlexGenerators.Contracts;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FlexGenerators;

/// <summary>
/// TODO @review support nested structs (or custom serialization?)
/// </summary>
// [GeneratorRule]
public class EcsChecksumCalculatorGen : IGenRule
{
    //TODO @review clean this up make proper solution to configure from poject
    HashSet<string> validManagedDeterminismFieldTypes = new[]
    {
        "int","uint", "long", "ulong", "short", "ushort", "sbyte", "float", "byte", "double", "bool", "global::Unity.Collections.FixedString32Bytes", "global::Unity.Collections.FixedString64Bytes", "global::Unity.Collections.FixedString128Bytes",
        "global::Unity.Collections.FixedString512Bytes", "global::Unity.Collections.FixedString4096Bytes", "global::Unity.Collections.FixedBytes16", "global::Unity.Collections.FixedBytes30",
        "global::Unity.Collections.FixedBytes62", "global::Unity.Collections.FixedBytes126", "global::Unity.Collections.FixedBytes510", "global::Unity.Collections.FixedBytes4094"
    }.ToHashSet();

    //TODO @review clean this up make proper solution to configure from poject
    string[] validManagedDeterminismFieldPrefixes = new[]
    {
        "global::Unity.Mathematics", // Allow deterministic AS-IS serialization for unity.mathematics types
    };

    /// <summary>
    /// Custom define of AS-IS serialized types using [EcsChecksumOptions(UseRaw = true)]
    /// </summary>
    public HashSet<string> validManagedDeterminismFieldTypesCustom = new();

    /// <summary>
    /// Custom define of AS-IS serialized types using [EcsChecksumOptions(UseRaw = true)]
    /// </summary>
    public List<string> validManagedDeterminismFieldTypesCustomPrefixes = new();

    public void Run(IGenContext context)
    {
        validManagedDeterminismFieldTypesCustom.Clear();
        validManagedDeterminismFieldTypesCustomPrefixes.Clear();
        // TODO if this is not a struct we should display an error 
        var ecsChecksumRawTypes = context.GetTypesWithAttribute("EcsChecksumOptionsAttribute").ToArray();
        foreach (var t in ecsChecksumRawTypes)
        {
            var attr = t.GetAttributes().First(f => f.Name == "EcsChecksumOptionsAttribute");
            var isRaw = attr.TryGetFieldValue("UseRaw", out var value) && Equals(value.PrimitiveValue, true);
            if (!isRaw) continue; // Ignore
            // context.ReportDiagnostic(DiagnosticSeverity2.Error, "ECS007", $"RAW", t);

            if (!t.IsUnmanagedType)
                context.ReportDiagnostic(DiagnosticSeverity2.Error, "ECS005", "[EcsChecksumOptions(UseRaw = true)] only works on unmanaged types", t);
            else if (t.IsGenericType)
            {
                var fullName = t.FullyQualifiedName;
                if (t.GetTypeArguments().Count() == 1)
                    validManagedDeterminismFieldTypesCustomPrefixes.Add(fullName.Substring(0, fullName.Length - 2)); // "<>"
                else if (t.GetTypeArguments().Count() == 2)
                    validManagedDeterminismFieldTypesCustomPrefixes.Add(fullName.Substring(0, fullName.Length - 3)); // "<,>"
                else
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "ECS006", $"[EcsChecksumOptions(UseRaw = true)] currently not support generic with these arguments: {fullName}", t);
            }
            else
            {
                validManagedDeterminismFieldTypesCustom.Add(t.FullyQualifiedName);
            }
        }

        var deterministicComponents = context.GetAllTypes()
            .Where(f => !f.IsAbstract && !f.IsStatic && f.ImplementsInterface("IFlexComponent") && !f.HasAttribute("NetworkIgnoredAttribute"));

        // did we generate proxy for this type, eg does it have special rules or excluded fields
        var hasDeterministicProxy = new HashSet<string>();
        var nativeComponents = new List<ITypeInfo>();
        var managedComponents = new List<ITypeInfo>();

        // Add manually implemented proxies here. Deterministic version should match fully qualified name + "Deterministic" suffix
        hasDeterministicProxy.Add("global::FlexEntity");
        hasDeterministicProxy.Add("global::Rts2.Core._Config.FlexPrototypeRef");


        // Write all proxies, also outputs the "non proxied" types
        foreach (var t in deterministicComponents)
        {
            bool isNative = t.Kind == TypeKind.Struct && t.ImplementsInterface("IFlexComponent");
            if (isNative) nativeComponents.Add(t);
            else managedComponents.Add(t);

            // Can we copy the component as is, or do we need to proxy it due to ignored attributes or custom serialization (eg flexentity)
            bool requireCustomProxy = false;
            if (!isNative) requireCustomProxy = true; // Managed components always require a proxy
            // native components CAN be used raw, if this method doesnt detect any non-determinism issues

            tryAddDeterministicProxyForType(context, t, requireCustomProxy, isNative, hasDeterministicProxy);
        }

        {
            string writeDeterministicManaged = "";
            string writeDeterministicNative = "";
            string readDeterministic = "";
            string writeAllNative = "";
            string writeAllManaged = "";
            string profilerFields = "";
            int numManagedComponentJobs = 0;

            foreach (var t in nativeComponents)
            {
                if (hasDeterministicProxy.Contains(t.FullyQualifiedName))
                {
                    writeDeterministicNative +=
                        $"if (typeof(T) == typeof({t.FullyQualifiedName})) ctx.wr->Add({GetFullDeterministicTypeName(t)}.From(in UnsafeUtility.As<T, {t.FullyQualifiedName}>(ref c), ctx));\n";
                    readDeterministic += $"if (type == typeof({t.FullyQualifiedName})) c = reader->ReadNext<{GetFullDeterministicTypeName(t)}>();\n";
                }
                else
                {
                    writeDeterministicNative += $"if (typeof(T) == typeof({t.FullyQualifiedName})) ctx.wr->Add(UnsafeUtility.As<T, {t.FullyQualifiedName}>(ref c));\n";
                    readDeterministic += $"if (type == typeof({t.FullyQualifiedName})) c = reader->ReadNext<{t.FullyQualifiedName}>();";
                }


                writeAllNative += $"TryWriteDeterministic<{GetFullDeterministicTypeName(t)}.Mapper, {t.FullyQualifiedName}>(ctx, flexEntityData, entityComponentHandles, snapshot);\n";
            }

            foreach (var t in managedComponents)
            {
                profilerFields += $"private static ProfilerMarker Profiler_ManagedDeterministic_{t.Name} = new ProfilerMarker(\"MD_{t.Name}\");\n";

                // Note: managed always proxy
                writeDeterministicManaged += $"if (typeof(T) == typeof({t.FullyQualifiedName})) ctx.wr->Add({GetFullDeterministicTypeName(t)}.From(({t.FullyQualifiedName})(object)c, ctx));\n";
                readDeterministic += $"if (type == typeof({t.FullyQualifiedName})) c = reader->ReadNext<{GetFullDeterministicTypeName(t)}>();\n";
                //writeAllManaged += $"using(Profiler_ManagedDeterministic_{t.Name}.Auto()) \n    writeManagedComponentToBuffers<{t.FullyQualifiedName}>(networkedEntities, networkedIdFromEntityIndex, componentsBuffers, offsets, lengths);\n";
                writeAllManaged +=
                    $"n[{numManagedComponentJobs++}] = SnapshotManagedComponentsJob<{t.FullyQualifiedName}>.Schedule(networkedEntities, networkedIdFromEntityIndex, generationFromEntityIndex, componentsBuffers, offsets, lengths,pooledManagedLists,dependsOn);\n";
            }

            var source = $@"
using Unity.Collections.LowLevel.Unsafe;
using Unity.Collections;
using Unity.Profiling;
using Unity.Jobs;
using RaisedByRobots.CustomNativeCollections;

namespace Rts2.Bootstrap
{{
    public unsafe partial class EcsChecksumCalculator
    {{
{profilerFields}
        private static partial void writeDeterministicManaged<T>(WriteDeterministicContext ctx, T c)
        {{
            {writeDeterministicManaged}
        }}
        private static partial void writeDeterministicNative<T>(WriteDeterministicContext ctx, T c)
        {{
            {writeDeterministicNative}
        }}

        private static partial object readDeterministic(System.Type type, object c, UnsafeAppendBuffer.Reader* reader)
        {{
            {readDeterministic}
            return c;
        }}

        private static void tryWriteAllComponentsNative(WriteDeterministicContext ctx, FlexEntityData flexEntityData, NativeArray<FlexNativeComponentHandle> entityComponentHandles,
            NativeEcsRawSnapshot snapshot)
        {{
            {writeAllNative}
        }}

        private static JobHandle tryWriteAllComponentsManaged(
            NativeList<FlexEntity> networkedEntities, NativeArray<int> networkedIdFromEntityIndex, NativeArray<uint> generationFromEntityIndex,
            NativeArray<UnsafeAppendBuffer> componentsBuffers, NativeListOfArrays<int> offsets, NativeListOfArrays<int> lengths,
            NativeList<FlexEntity>[] pooledManagedLists, JobHandle dependsOn)
        {{
            var n = new NativeArray<JobHandle>({numManagedComponentJobs}, Allocator.TempJob);
            {writeAllManaged}
            var ret= JobHandle.CombineDependencies(n);

            n.Dispose(ret);
            return ret;
        }}

    }}
}}
";
            context.AddSource($"EcsChecksumCalculator.gen.cs", source);
        }
    }

    private bool tryAddDeterministicProxyForType(IGenContext context, ITypeInfo t, bool requireCustomProxy, bool isNativeComponent, HashSet<string> outHasDeterministicProxy)
    {
        if (outHasDeterministicProxy.Contains(t.FullyQualifiedName)) return true; // Already generated proxy for this type
        if (isValidManagedDeterminismType(t)) return false; // We can use this type as is, no need to proxy it

        // Explicit layout: the members overlap, so the flat proxy below would convert every member from the active member's bytes (a float read
        // as an entity handle, ...): never deterministic across clients. Only a declared discriminated union is supported, see tryAddDiscriminatedUnionProxy
        var isExplicitLayout = hasExplicitLayout(t);
        var isSumTypeUnion = t.HasAttribute("SumTypeUnionAttribute");
        if (isSumTypeUnion || hasChecksumOption(t, "IsDiscriminatedUnion"))
            return tryAddDiscriminatedUnionProxy(context, t, isExplicitLayout, isSumTypeUnion, outHasDeterministicProxy);
        if (isExplicitLayout)
            context.ReportDiagnostic(DiagnosticSeverity2.Error, "ECS007",
                $"{t.Name} has [StructLayout(LayoutKind.Explicit)] and is checksummed: overlapping members reinterpret each other's bytes, a deterministic proxy of it can never be right. Mark it [EcsChecksumOptions(IsDiscriminatedUnion = true)] (one public enum discriminator field, members named after its values), or make the field holding it [NetworkIgnored], or UseRaw when it holds no entity handles",
                t);

        var fields = "";
        var writes = "";
        var listMethods = "";
        HashSet<ITypeInfo> generatedListMethods = null;
        foreach (var f in t.GetFields().Where(f => !f.IsStatic && f.Accessibility == Accessibility.Public)) //TODO @review what about private fields, as they WILL affect checksum
        {
            // If field ignored, skip it, but mark that we NEED wrapper for this type (if not forced already)
            if (f.GetAttributes().Any(f => f.Name == "NetworkIgnoredAttribute")) // TODO Doesnt support namespaces ATM
            {
                requireCustomProxy = true;
                continue;
            }
            // context.ReportDiagnostic(DiagnosticSeverity2.Warning, "ECS103", $"Field: {f.Type.FullyQualifiedName} {f.Name}", t);

            /*// If we have flexentity, we need a custom proxy
            if (f.Type.FullyQualifiedName == "global::FlexEntity")
            {
                requireCustomProxy = true;
                fields += $"public global::Rts2.Bootstrap.EcsChecksumCalculator.FlexEntityDeterministic {f.Name};\n";
                writes += $"{f.Name} = new global::Rts2.Bootstrap.EcsChecksumCalculator.FlexEntityDeterministic(ctx, c.{f.Name}),\n";
                continue;
            }
            // Prototype refs are also mapped
            else if (f.Type.FullyQualifiedName == "global::Rts2.Core._Config.FlexPrototypeRef")
            {
                requireCustomProxy = true;
                fields += $"public global::Rts2.Bootstrap.EcsChecksumCalculator.FlexPrototypeRefDeterministic {f.Name};\n";
                writes += $"{f.Name} = new global::Rts2.Bootstrap.EcsChecksumCalculator.FlexPrototypeRefDeterministic(c.{f.Name}),\n";
                continue;
            }*/
            // If its a "valid" determinism type, meaning we can map it as if, go in.
            if (isValidManagedDeterminismType(f.Type))
            {
                // Write as is. If only these are present, we can skip generating the proxy entirely (at this point, we are ignoring packing issues)
                fields += $"public {f.Type.FullyQualifiedName} {f.Name};\n";
                writes += $"{f.Name} = c.{f.Name},\n";
            }
            // If its a Optional<T> AND the nested type is deterministic-able
            else if (isOptional(f.Type) && tryAddDeterministicProxyForType(context, f.Type.GetTypeArguments().First(), true, false, outHasDeterministicProxy))
            {
                // Optionals that have det types need mapping
                // Note that if the Optional wraps a deterministic as is type, we handled it above

                requireCustomProxy = true;
                var nestedType = f.Type.GetTypeArguments().First();
                var nestedDeterministicType = GetFullDeterministicTypeName(nestedType);

                fields += $"public Optional<{nestedDeterministicType}> {f.Name};\n";
                writes += $"{f.Name} = c.{f.Name}.HasValue ? {nestedDeterministicType}.From(c.{f.Name}.Value, ctx) : default,\n";
            }
            // If its a Optional2<T> AND the nested type is deterministic-able
            else if (isOptional2(f.Type) && tryAddDeterministicProxyForType(context, f.Type.GetTypeArguments().First(), true, false, outHasDeterministicProxy))
            {
                // Optional2 behaves exactly like Optional for checksum mapping
                requireCustomProxy = true;
                var nestedType = f.Type.GetTypeArguments().First();
                var nestedDeterministicType = GetFullDeterministicTypeName(nestedType);

                fields += $"public Optional2<{nestedDeterministicType}> {f.Name};\n";
                writes += $"{f.Name} = c.{f.Name}.HasValue ? {nestedDeterministicType}.From(c.{f.Name}.Value, ctx) : default,\n";
            }
            // If its a fixed list AND the nested type is deterministic-able
            else if (isFixedList(f.Type) && tryAddDeterministicProxyForType(context, f.Type.GetTypeArguments().First(), true, false, outHasDeterministicProxy))
            {
                // Fixed lists need mapping
                // Note that if the fixed list wraps a deterministic as is type, we handled it above
                requireCustomProxy = true;
                generatedListMethods ??= new HashSet<ITypeInfo>();
                if (!generatedListMethods.Contains(f.Type)) // check Already generated
                {
                    generatedListMethods.Add(f.Type);
                    var nestedType = f.Type.GetTypeArguments().First();
                    var nestedDeterministicType = GetFullDeterministicTypeName(nestedType);

                    listMethods += $@"
    private static {f.Type.Name}<{nestedDeterministicType}> from(in {f.Type.Name}<{nestedType.FullyQualifiedName}> list, global::Rts2.Bootstrap.EcsChecksumCalculator.WriteDeterministicContext ctx)
    {{
        var ret = new {f.Type.Name}<{nestedDeterministicType}>();
        foreach(var i in list) ret.Add({nestedDeterministicType}.From(i,ctx));
        return ret;
    }}
";
                    fields += $"public {f.Type.Name}<{nestedDeterministicType}> {f.Name};\n";
                    writes += $"{f.Name} = from(in c.{f.Name}, ctx),\n";
                }
            }
            else if (f.Type.IsUserDefinedStruct && !f.Type.IsGenericType)
            {
                // map the struct to a proxy, generate a wrapper
                // context.ReportDiagnostic(DiagnosticSeverity2.Warning, "ECS102", $"TryAdd: {f.Type.FullyQualifiedName} {f.Name}", t);
                if (tryAddDeterministicProxyForType(context, f.Type, true, false, outHasDeterministicProxy))
                {
                    // Proxy was generated, use that
                    requireCustomProxy = true;
                    fields += $"public {GetFullDeterministicTypeName(f.Type)} {f.Name};\n";
                    writes += $"{f.Name} = {GetFullDeterministicTypeName(f.Type)}.From(in c.{f.Name}, ctx),\n";
                }
                else
                {
                    // No proxy needed, write as is
                    fields += $"public {f.Type.FullyQualifiedName} {f.Name};\n";
                    writes += $"{f.Name} = c.{f.Name},\n";
                }
            }
            else
            {
                //TODO @review handle this better, probably best to just fix in the code itself
                // Map to string

                //context.ReportDiagnostic(DiagnosticSeverity2.Info,"ECS001","Field type does not support desync checking, ToString will be used",f);
                //context.ReportDiagnostic(DiagnosticSeverity2.Error,"ECS002","Field type does not support desync checking, ToString will be used",f);
                // context.ReportDiagnostic(DiagnosticSeverity2.Warning, "ECS003", "Field type does not support desync checking, ToString will be used", f);
                requireCustomProxy = true;

                fields += $"public Unity.Collections.FixedString128Bytes {f.Name};\n";
                if (f.Type.Kind == TypeKind.Struct || f.Type.Kind == TypeKind.Enum)
                    writes += $"{f.Name} = global::Rts2.Bootstrap.EcsChecksumHelper.ClampString(c.{f.Name}.ToString()),\n";
                else
                    writes += $"{f.Name} = global::Rts2.Bootstrap.EcsChecksumHelper.ClampString(c.{f.Name}?.ToString()),\n";
            }
            // //TODO @review handle arrays
        }

        if (requireCustomProxy)
            context.ReportDiagnostic(DiagnosticSeverity2.Info, "ECS101", $"Generating deterministic checksum proxy for this type", t);

        if (requireCustomProxy)
        {
            var source = $@"
public struct {t.Name}Deterministic : System.IEquatable<{t.Name}Deterministic>
{{
    {fields}

    public static {t.Name}Deterministic From(in {t.FullyQualifiedName} c, global::Rts2.Bootstrap.EcsChecksumCalculator.WriteDeterministicContext ctx)
    {{
        return new {t.Name}Deterministic()
        {{
            {writes}
        }};
    }} 
{listMethods}
    public struct Mapper : global::Rts2.Bootstrap.EcsChecksumCalculator.IDeterministicMapper<{t.FullyQualifiedName}>
    {{
        public unsafe void WriteDeterministic(in {t.FullyQualifiedName} from, global::Rts2.Bootstrap.EcsChecksumCalculator.WriteDeterministicContext ctx) => ctx.wr->Add(From(in from, ctx));
    }}

    public bool Equals({t.Name}Deterministic other) => throw new System.NotSupportedException();
    public int GetHashCode() => throw new System.NotSupportedException();

}}
";
            if (t.Namespace != null)
            {
                source = $"namespace {t.Namespace}\n{{\n{source}\n}}";
            }

            source = $"using Unity.Collections;\n{source}";

            context.AddSource($"Deterministic.{t.Name}.gen.cs", source);

            outHasDeterministicProxy.Add(t.FullyQualifiedName);
            return true;
        }
        else
        {
            var source = $@"
public struct {t.Name}Deterministic
{{
    public struct Mapper : global::Rts2.Bootstrap.EcsChecksumCalculator.IDeterministicMapper<{t.FullyQualifiedName}>
    {{
        public unsafe void WriteDeterministic(in {t.FullyQualifiedName} from, global::Rts2.Bootstrap.EcsChecksumCalculator.WriteDeterministicContext ctx) => ctx.wr->Add(from);
    }}
}}
";
            if (t.Namespace != null)
            {
                source = $"namespace {t.Namespace}\n{{\n{source}\n}}";
            }

            context.AddSource($"Deterministic.{t.Name}.gen.cs", source);
        }

        return false;
    }

    /// <summary>
    /// Offset of every union member in the generated proxy: the discriminator sits at 0 (an enum is at most 8 bytes), the members overlap at 8
    /// </summary>
    private const int UnionMemberOffset = 8;

    /// <summary>
    /// Deterministic proxy of a hand-written discriminated union ([EcsChecksumOptions(IsDiscriminatedUnion = true)] + [StructLayout(LayoutKind.Explicit)]):
    /// exactly one public enum field is the discriminator, every other public field is a member and must be named after one of the enum's values
    /// (AbilityStep: Types.Sleep and the field Sleep). The proxy is an explicit layout union too: the discriminator at 0, every member's
    /// deterministic form at UnionMemberOffset, and From converts only the active member (switch on the discriminator). The rest of the proxy stays
    /// the zero bytes of its initialization, so the hashed bytes are a pure function of the active member on every client.
    /// A [SumTypeUnion] (FlexCore SumTypes) is such a union without the option: SumTypeRule generates the discriminator, Types Type at offset 0 with
    /// one value per field named after it. Generators never see each other's output, so here that discriminator is implied and every field is a member.
    /// Returns true when the proxy was generated (it always is for a union: the switch itself is the mapping)
    /// </summary>
    private bool tryAddDiscriminatedUnionProxy(IGenContext context, ITypeInfo t, bool isExplicitLayout, bool isSumTypeUnion, HashSet<string> outHasDeterministicProxy)
    {
        if (!isExplicitLayout)
        {
            context.ReportDiagnostic(DiagnosticSeverity2.Error, "ECS008", isSumTypeUnion
                ? $"[SumTypeUnion] {t.Name} is checksummed as a discriminated union and needs [StructLayout(LayoutKind.Explicit)]"
                : $"[EcsChecksumOptions(IsDiscriminatedUnion = true)] on {t.Name} needs [StructLayout(LayoutKind.Explicit)]: a sequential struct is not a union, drop the option", t);
            return false;
        }

        string discriminatorName;
        string discriminatorType;
        HashSet<string> enumValueNames;
        List<IFieldInfo> members;
        if (isSumTypeUnion)
        {
            // Every instance field is a variant (SumTypeRule reports any other), so one the proxy cannot read would drop out of the checksum silently
            var instanceFields = t.GetFields().Where(f => !f.IsStatic).ToList();
            foreach (var f in instanceFields.Where(f => f.Accessibility != Accessibility.Public && !f.GetAttributes().Any(a => a.Name == "NetworkIgnoredAttribute")))
                context.ReportDiagnostic(DiagnosticSeverity2.Error, "ECS011", $"[SumTypeUnion] {t.Name}.{f.Name} is not public: the checksum proxy reads every variant field, make it public or mark it [NetworkIgnored]", t);
            discriminatorName = "Type";
            discriminatorType = $"{t.FullyQualifiedName}.Types";
            members = instanceFields.Where(f => f.Accessibility == Accessibility.Public).ToList();
            enumValueNames = members.Select(f => f.Name).ToHashSet();
        }
        else
        {
            var publicFields = t.GetFields().Where(f => !f.IsStatic && f.Accessibility == Accessibility.Public).ToList();
            var discriminators = publicFields.Where(f => f.Type.Kind == TypeKind.Enum).ToList();
            if (discriminators.Count != 1)
            {
                context.ReportDiagnostic(DiagnosticSeverity2.Error, "ECS009", $"[EcsChecksumOptions(IsDiscriminatedUnion = true)] on {t.Name} needs exactly one public enum field as the discriminator, found {discriminators.Count}", t);
                return false;
            }

            discriminatorName = discriminators[0].Name;
            discriminatorType = discriminators[0].Type.FullyQualifiedName;
            enumValueNames = discriminators[0].Type.GetFields().Where(f => f.IsStatic).Select(f => f.Name).ToHashSet();
            members = publicFields.Where(f => f != discriminators[0]).ToList();
        }

        var fields = $"[System.Runtime.InteropServices.FieldOffset(0)] public {discriminatorType} {discriminatorName};\n";
        var cases = "";
        foreach (var f in members)
        {
            if (f.GetAttributes().Any(a => a.Name == "NetworkIgnoredAttribute")) continue;
            if (!enumValueNames.Contains(f.Name))
            {
                context.ReportDiagnostic(DiagnosticSeverity2.Error, "ECS010", $"Union member {t.Name}.{f.Name} has no matching discriminator value {f.Name}: members are matched to the discriminator by name, rename the field or the enum value, or mark the field [NetworkIgnored]", t);
                continue;
            }

            string fieldType;
            string write;
            if (isValidManagedDeterminismType(f.Type))
            {
                fieldType = f.Type.FullyQualifiedName;
                write = $"c.{f.Name}";
            }
            else if (f.Type.IsUserDefinedStruct && !f.Type.IsGenericType)
            {
                if (tryAddDeterministicProxyForType(context, f.Type, true, false, outHasDeterministicProxy))
                {
                    fieldType = GetFullDeterministicTypeName(f.Type);
                    write = $"{fieldType}.From(in c.{f.Name}, ctx)";
                }
                else
                {
                    // No proxy needed, the member is deterministic as is
                    fieldType = f.Type.FullyQualifiedName;
                    write = $"c.{f.Name}";
                }
            }
            else
            {
                // Same fallback as the flat proxy: the member's ToString (only a struct or enum can sit in an explicit layout union)
                fieldType = "Unity.Collections.FixedString128Bytes";
                write = $"global::Rts2.Bootstrap.EcsChecksumHelper.ClampString(c.{f.Name}.ToString())";
            }

            fields += $"[System.Runtime.InteropServices.FieldOffset({UnionMemberOffset})] public {fieldType} {f.Name};\n";
            cases += $"            case {discriminatorType}.{f.Name}: ret.{f.Name} = {write}; break;\n";
        }

        context.ReportDiagnostic(DiagnosticSeverity2.Info, "ECS101", $"Generating deterministic checksum proxy for this type (discriminated union)", t);

        var source = $@"
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
public struct {t.Name}Deterministic : System.IEquatable<{t.Name}Deterministic>
{{
    {fields}

    /// <summary>Only the active member is converted, the bytes of the others stay zero (see the checksum generator, discriminated unions)</summary>
    public static {t.Name}Deterministic From(in {t.FullyQualifiedName} c, global::Rts2.Bootstrap.EcsChecksumCalculator.WriteDeterministicContext ctx)
    {{
        var ret = new {t.Name}Deterministic();
        ret.{discriminatorName} = c.{discriminatorName};
        switch (c.{discriminatorName})
        {{
{cases}
        }}
        return ret;
    }}

    public struct Mapper : global::Rts2.Bootstrap.EcsChecksumCalculator.IDeterministicMapper<{t.FullyQualifiedName}>
    {{
        public unsafe void WriteDeterministic(in {t.FullyQualifiedName} from, global::Rts2.Bootstrap.EcsChecksumCalculator.WriteDeterministicContext ctx) => ctx.wr->Add(From(in from, ctx));
    }}

    public bool Equals({t.Name}Deterministic other) => throw new System.NotSupportedException();
    public int GetHashCode() => throw new System.NotSupportedException();
}}
";
        if (t.Namespace != null)
        {
            source = $"namespace {t.Namespace}\n{{\n{source}\n}}";
        }

        source = $"using Unity.Collections;\n{source}";

        context.AddSource($"Deterministic.{t.Name}.gen.cs", source);
        outHasDeterministicProxy.Add(t.FullyQualifiedName);
        return true;
    }

    /// <summary>
    /// [StructLayout(LayoutKind.Explicit)] on the type (LayoutKind.Explicit == 2)
    /// </summary>
    private static bool hasExplicitLayout(ITypeInfo t)
    {
        foreach (var a in t.GetAttributes())
        {
            if (a.Name != "StructLayoutAttribute" || a.ConstructorArguments.Count == 0) continue;
            var arg = a.ConstructorArguments[0];
            var value = arg.Kind == AttributeValueKind.Enum ? arg.EnumValue?.UnderlyingValue : arg.PrimitiveValue;
            if (value != null && Convert.ToInt64(value) == 2) return true;
        }

        return false;
    }

    /// <summary>
    /// A bool option of [EcsChecksumOptions] set to true on the type (UseRaw, IsDiscriminatedUnion, ...)
    /// </summary>
    private static bool hasChecksumOption(ITypeInfo t, string option)
    {
        var attr = t.GetAttributes().FirstOrDefault(a => a.Name == "EcsChecksumOptionsAttribute");
        return attr != null && attr.TryGetFieldValue(option, out var value) && Equals(value.PrimitiveValue, true);
    }

    private string GetFullDeterministicTypeName(ITypeInfo t)
    {
        if (t.Namespace == null) return $"global::{t.Name}Deterministic";
        // Hack to make it work for nested types (pull the deterministic part out)
        return $"global::{t.Namespace}.{t.Name}Deterministic";
    }

    private bool isFixedList(ITypeInfo type)
    {
        return type.IsGenericType && (type.Name == "FixedList32Bytes" || type.Name == "FixedList64Bytes" || type.Name == "FixedList128Bytes" || type.Name == "FixedList512Bytes" ||
                                      type.Name == "FixedList4096Bytes");
    }

    private bool isValidManagedDeterminismType(ITypeInfo type)
    {
        if (isOptional(type) || isOptional2(type))
            return isValidManagedDeterminismType(type.GetTypeArguments().First());
        if (isFixedList(type))
            return isValidManagedDeterminismType(type.GetTypeArguments().First());

        var valid = false;
        var typeFullyQualifiedName = type.FullyQualifiedName;
        if (validManagedDeterminismFieldTypes.Contains(typeFullyQualifiedName))
        {
            valid = true;
        }
        // else if (type.IsUnmanagedType && type.IsSealed) Changed this, now structs need to be generated as well
        // {
        //     valid = true;
        // }
        else if (type.Kind == TypeKind.Enum)
        {
            valid = true;
        }
        else if (validManagedDeterminismFieldTypesCustom.Contains(typeFullyQualifiedName))
        {
            valid = true;
        }
        else // Prefixes
        {
            foreach (var prefix in validManagedDeterminismFieldPrefixes)
            {
                if (typeFullyQualifiedName.StartsWith(prefix))
                {
                    valid = true;
                    break;
                }
            }

            if (!valid)
                foreach (var prefix in validManagedDeterminismFieldTypesCustomPrefixes)
                {
                    if (typeFullyQualifiedName.StartsWith(prefix))
                    {
                        valid = true;
                        break;
                    }
                }
        }

        var isArrayHacky = type.Kind == TypeKind.Unknown && typeFullyQualifiedName.EndsWith("[]");
        if (isArrayHacky) valid = false; // any kind of array is invalid
        return valid;
    }

    private static bool isOptional(ITypeInfo type)
    {
        return type.Name == "Optional" && type.IsGenericType;
    }

    private static bool isOptional2(ITypeInfo type)
    {
        return type.Name == "Optional2" && type.IsGenericType;
    }
}