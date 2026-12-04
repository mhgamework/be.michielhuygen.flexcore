using System;

namespace FlexCore.SumTypes
{
    /// <summary>
    /// Sum type stored elsewhere: every struct implementing the interface is a variant, kinds sorted by full name.
    /// SumTypeRule generates the kind enum, GetKind and the bodies of the [SumDispatch] / [SumSwitchTemplate] partial methods.
    /// Example: SumTypeUnified.ICommand; the union version is SumTypeUnified.Order.
    /// </summary>
    [AttributeUsage(AttributeTargets.Interface)]
    public sealed class SumTypeCollectPartialsAttribute : Attribute
    {
    }

    /// <summary>
    /// Sum type stored inline: an explicit-layout struct with one field per struct implementing the interface, at offset 8
    /// or later. The fields are the variant list, written by hand: their order is the kind order, and SumTypeRule
    /// reports a variant without a field. Generates what SumTypeCollectPartials does, plus the kind field at offset 0
    /// and an implicit conversion per variant.
    /// </summary>
    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class SumTypeUnionAttribute : Attribute
    {
        public readonly Type InterfaceType;

        /// <summary>
        /// Opt-in size budget: generates <c>public const int MaxSizeBytes</c> and a static constructor that logs an error when
        /// <c>UnsafeUtility.SizeOf</c> of the union is above it (the generator cannot measure a struct). That takes the union's one static
        /// constructor: its own static setup goes in <c>static partial void OnStaticInit()</c>, called after the check. 0 = no budget.
        /// </summary>
        public int MaxSizeBytes;

        public SumTypeUnionAttribute(Type interfaceType) => InterfaceType = interfaceType;
    }

    /// <summary>
    /// Sum type stored side by side: a plain struct with its own kind field (an enum) and one field per variant, each named
    /// like the enum member it belongs to. Nothing overlaps, so variants may be managed (hold class references), unlike
    /// SumTypeUnion and SumTypeCollectPartials. Enum members without a field (None, a retired kind) are allowed: their
    /// dispatch case does nothing and returns default. Generates only the bodies of instance [SumDispatch] /
    /// [SumSwitchTemplate] partial methods: the struct keeps its own enum, layout, ToString and Equals, so a savegamed
    /// struct can adopt it without changing its data.
    /// </summary>
    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class SumTypeTaggedAttribute : Attribute
    {
        public readonly Type InterfaceType;

        /// <summary>The kind field: an enum field of the struct. Each variant field is named like one of its members.</summary>
        public string KindField = "Type";

        public SumTypeTaggedAttribute(Type interfaceType) => InterfaceType = interfaceType;
    }

    /// <summary>
    /// On a partial method of a sum type: SumTypeRule writes the body, a switch on the kind with one case per variant.
    /// The signature picks one of the templates below as the case body (a void method gets <c>…; return;</c>).
    /// Another signature is SUM020, a missing "needs" is SUM021; for any other body use [SumSwitchTemplate].
    /// Declare it unsafe exactly when a parameter is a pointer: both parts must agree.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class SumDispatchAttribute : Attribute
    {
        /// <summary>If instance method <c>R M(args)</c> on a union or tagged struct. Needs <c>R M(args)</c> on the interface.</summary>
        public const string Field = "return {FIELD}.{METHOD}({ARGS});";

        /// <summary>If static <c>R M(Types kind, void* data, args)</c>. Needs <c>R M(args)</c> on the interface.</summary>
        public const string Pointer = "return global::Unity.Collections.LowLevel.Unsafe.UnsafeUtility.AsRef<{TYPE}>({DATA}).{METHOD}({ARGS});";

        /// <summary>
        /// If static <c>R M(Types kind, args)</c>. Needs <c>static R M&lt;T&gt;(args)</c> on the sum type; a per-type value
        /// writes it as <c>static R M&lt;T&gt;() =&gt; default(T).M();</c>.
        /// </summary>
        public const string Generic = "return {METHOD}<{TYPE}>({ARGS});";
    }

    /// <summary>
    /// Like [SumDispatch], with the case body written out: statements that end in return, stamped per variant.
    /// Same signatures as [SumDispatch]; nothing needs to exist. Placeholders (an unknown one is SUM022):
    /// {TYPE} the variant type, {NAME} the kind name, {METHOD} this method's name, {ARGS} the parameters after kind
    /// (and data), {FIELD} the variant's field (union only), {DATA} the data pointer (void* data only). Parameters can
    /// also be used by name. Names resolve from inside the sum type, anything else needs global::.
    /// The [SumDispatch] templates work here too: <c>[SumSwitchTemplate(SumDispatchAttribute.Generic)]</c>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class SumSwitchTemplateAttribute : Attribute
    {
        public readonly string Template;
        public SumSwitchTemplateAttribute(string template) => Template = template;
    }
}

// Rule assembly: an assembly that references this one gets the rule run on it by SourceRuleGenerator (FlexGenerators).
namespace FlexCore.SumTypes.Rules
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    using FlexGenerators.Contracts;

    [GeneratorRule]
    public sealed class SumTypeRule : IGenRule
    {
        // Name is the enum member (union: the field name, collect: the type name).
        struct Variant
        {
            public string Name;
            public ITypeInfo Type;
        }

        // Instance: a union method, switch on the stored kind. Pointer: (Types kind, void* data, args). Static: (Types kind, args).
        enum Shape { Instance, Pointer, Static }

        // The method a default template calls, with the dispatch's name and remaining parameters.
        enum Target { IfaceInstance, HostStaticGeneric }

        struct DefaultTemplate
        {
            public string Name;
            public Shape Shape;
            public Target Needs;
            public string Text;
        }

        // How a dispatch switch names its kinds. Collect and union: the generated Types, switched on Type (instance) or on
        // the kind parameter (static). Tagged: the struct's own enum and kind field, plus the enum members without a field.
        struct KindSpace
        {
            public string Prefix;            // the enum a case label qualifies with: Types, or the tagged enum's full name
            public string InstanceSwitchOn;  // the field an instance dispatch switches on
            public bool HasFields;           // union and tagged: variants are fields, so instance dispatch and {FIELD} exist
            public bool InstanceOnly;        // tagged: there is no generated Types for a static dispatch to take
            public List<string> Fieldless;   // tagged: enum members without a variant field, their case does nothing
        }

        // What a dispatch passes on: its name, the switch variable, the data pointer (Pointer only), the parameters after those.
        struct Call
        {
            public string Method;
            public string SwitchOn;
            public string Data;
            public List<IParameterInfo> Rest;
        }

        // The texts live on SumDispatchAttribute, where users read them. Tried in order; the first whose shape matches and
        // whose target exists is the template. No default(T) entry: a per-type value is an explicit static M<T> (or a
        // template with default({TYPE})), so reading fields of an all-zero variant is never picked silently.
        static readonly DefaultTemplate[] Defaults =
        {
            new DefaultTemplate { Name = nameof(SumDispatchAttribute.Field), Shape = Shape.Instance, Needs = Target.IfaceInstance, Text = SumDispatchAttribute.Field },
            new DefaultTemplate { Name = nameof(SumDispatchAttribute.Pointer), Shape = Shape.Pointer, Needs = Target.IfaceInstance, Text = SumDispatchAttribute.Pointer },
            new DefaultTemplate { Name = nameof(SumDispatchAttribute.Generic), Shape = Shape.Static, Needs = Target.HostStaticGeneric, Text = SumDispatchAttribute.Generic },
        };

        public void Run(IGenContext context)
        {
            // Only sum types declared here: the rule runs on every assembly that references it, references are input.
            var collects = context.GetTypesWithAttribute("SumTypeCollectPartials").Where(t => t.IsFromSource).ToList();
            var unions = context.GetTypesWithAttribute("SumTypeUnion").Where(t => t.IsFromSource).ToList();
            var taggeds = context.GetTypesWithAttribute("SumTypeTagged").Where(t => t.IsFromSource).ToList();
            if (collects.Count == 0 && unions.Count == 0 && taggeds.Count == 0) return;

            // One walk over every type (GetAllTypes includes referenced assemblies), structs only.
            var structs = context.GetAllTypes().Where(t => t.Kind == TypeKind.Struct && !t.IsGenericType).ToList();

            foreach (var iface in collects)
            {
                // Sorted by full name: the kind must not depend on file or compile order. Adding or renaming a variant
                // still shifts later kinds; a union's field list is the stable alternative.
                var variants = Implementers(context, structs, iface)
                    .OrderBy(s => s.FullyQualifiedName, StringComparer.Ordinal)
                    .Select(s => new Variant { Name = s.Name, Type = s })
                    .ToList();
                if (variants.Count == 0)
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM010", $"No struct implements the sum type interface: {iface.FullName}", iface);
                    continue;
                }
                var duplicateNames = variants.GroupBy(v => v.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                foreach (var name in duplicateNames)
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM012", $"Two sum type variants share a name, the kind enum needs unique names: {name}", iface);
                if (duplicateNames.Count > 0) continue;

                Emit(context, iface, iface, variants, isUnion: false, maxSizeBytes: 0);
            }

            foreach (var union in unions)
            {
                var attribute = union.GetAttributes().First(a => a.Name == "SumTypeUnionAttribute");
                var iface = attribute.ConstructorArguments[0].TypeValue;
                if (iface == null || iface.Kind != TypeKind.Interface)
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM001", $"SumTypeUnion needs an interface type: {union.FullName}", union);
                    continue;
                }

                // MaxSizeBytes: the attribute is the one definition, a hand-written member of that name would be a second
                var maxSizeBytes = attribute.TryGetFieldValue(nameof(SumTypeUnionAttribute.MaxSizeBytes), out var maxSizeValue) && maxSizeValue.PrimitiveValue is int max ? max : 0;
                if (maxSizeBytes < 0)
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM033", $"SumTypeUnion MaxSizeBytes must be positive (0 = no budget): {union.Name} has {maxSizeBytes}", union);
                    continue;
                }
                if (maxSizeBytes > 0 && (union.GetFields().Any(f => f.Name == "MaxSizeBytes") || union.GetProperties().Any(p => p.Name == "MaxSizeBytes")))
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM034", $"{union.Name} declares MaxSizeBytes and sets it on [SumTypeUnion]: remove the member, the rule generates it", union);
                    continue;
                }

                // The hand-written fields must be exactly the implementers: one field each, nothing else, none at offset 0.
                var implementers = Implementers(context, structs, iface);
                var fields = union.GetFields().Where(f => !f.IsStatic).ToList();
                var ok = true;
                foreach (var s in implementers.Where(s => fields.All(f => f.Type.FullyQualifiedName != s.FullyQualifiedName)))
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM030", $"{iface.Name} variant has no field in {union.Name}, add [FieldOffset(8)] public {s.Name} {s.Name}: {s.FullName}", union);
                    ok = false;
                }
                foreach (var f in fields)
                {
                    if (implementers.All(s => s.FullyQualifiedName != f.Type.FullyQualifiedName))
                    {
                        context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM031", $"{union.Name} field is not a {iface.Name} variant: {f.Name}", f);
                        ok = false;
                    }
                    else if (fields.Count(other => other.Type.FullyQualifiedName == f.Type.FullyQualifiedName) > 1)
                    {
                        context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM032", $"{union.Name} has two fields of the same variant type: {f.Name}", f);
                        ok = false;
                    }
                    var offset = f.GetAttributes().FirstOrDefault(a => a.Name == "FieldOffsetAttribute");
                    if (offset != null && offset.ConstructorArguments.Count == 1 && offset.ConstructorArguments[0].PrimitiveValue is int o && o < 8)
                    {
                        context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM003", $"Variant field overlaps the kind at offset 0..7: {union.Name}.{f.Name}", f);
                        ok = false;
                    }
                }
                if (!ok) continue;
                if (fields.Count == 0)
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM010", $"No struct implements the sum type interface: {iface.FullName}", union);
                    continue;
                }

                // Field order is the kind order.
                Emit(context, union, iface, fields.Select(f => new Variant { Name = f.Name, Type = f.Type }).ToList(), isUnion: true, maxSizeBytes);
            }

            foreach (var tagged in taggeds)
            {
                var attribute = tagged.GetAttributes().First(a => a.Name == "SumTypeTaggedAttribute");
                var iface = attribute.ConstructorArguments[0].TypeValue;
                if (iface == null || iface.Kind != TypeKind.Interface)
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM001", $"SumTypeTagged needs an interface type: {tagged.FullName}", tagged);
                    continue;
                }

                var kindFieldName = attribute.TryGetFieldValue(nameof(SumTypeTaggedAttribute.KindField), out var kindFieldValue) && kindFieldValue.PrimitiveValue is string k ? k : "Type";
                var fields = tagged.GetFields().Where(f => !f.IsStatic).ToList();
                var kindField = fields.FirstOrDefault(f => f.Name == kindFieldName);
                if (kindField == null || kindField.Type.Kind != TypeKind.Enum)
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM050", $"SumTypeTagged {tagged.Name} needs an enum field named {kindFieldName} (set KindField on the attribute for another name)", tagged);
                    continue;
                }

                // Variants are the fields whose type implements the interface, each named like an enum member. Managed
                // variants are fine: nothing overlaps. Enum order is the case order; members without a field do nothing.
                var members = kindField.Type.GetFields().Where(f => f.IsStatic).Select(f => f.Name).ToList();
                var variantFields = fields.Where(f => f != kindField && Implements(f.Type, iface.FullyQualifiedName)).ToList();
                var ok = true;
                foreach (var f in variantFields.Where(f => !members.Contains(f.Name)))
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM051", $"{tagged.Name} variant field {f.Name} is not a member of {kindField.Type.Name}: rename the field or add the member", f);
                    ok = false;
                }
                var implementers = structs.Where(s => Implements(s, iface.FullyQualifiedName)).ToList();
                foreach (var s in implementers.Where(s => variantFields.All(f => f.Type.FullyQualifiedName != s.FullyQualifiedName)))
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM030", $"{iface.Name} variant has no field in {tagged.Name}, add public {s.Name} <{kindField.Type.Name} member>: {s.FullName}", tagged);
                    ok = false;
                }
                if (!ok) continue;
                if (variantFields.Count == 0)
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM010", $"No struct implements the sum type interface: {iface.FullName}", tagged);
                    continue;
                }

                var variants = members.Where(m => variantFields.Any(f => f.Name == m))
                    .Select(m => new Variant { Name = m, Type = variantFields.First(f => f.Name == m).Type }).ToList();
                EmitTagged(context, tagged, iface, variants, new KindSpace
                {
                    Prefix = kindField.Type.FullyQualifiedName,
                    InstanceSwitchOn = kindField.Name,
                    HasFields = true,
                    InstanceOnly = true,
                    Fieldless = members.Where(m => variantFields.All(f => f.Name != m)).ToList(),
                });
            }
        }

        static bool Implements(ITypeInfo type, string interfaceFullyQualifiedName) =>
            type.GetInterfaces().Any(i => i.FullyQualifiedName == interfaceFullyQualifiedName);

        static bool DeclaresToString(ITypeInfo type) =>
            type.GetMethods().Any(m => m.Name == "ToString" && !m.IsStatic && !m.GetParameters().Any());

        static List<ITypeInfo> Implementers(IGenContext context, List<ITypeInfo> structs, ITypeInfo iface)
        {
            var implementers = structs.Where(s => s.GetInterfaces().Any(i => i.FullyQualifiedName == iface.FullyQualifiedName)).ToList();
            foreach (var s in implementers.Where(s => !s.IsUnmanagedType))
                context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM011", $"Sum type variant must be unmanaged: {s.FullName}", s);
            return implementers.Where(s => s.IsUnmanagedType).ToList();
        }

        /// <summary>host: the type reopened (the interface for collect, the struct for a union). maxSizeBytes: 0 = no budget.</summary>
        static void Emit(IGenContext context, ITypeInfo host, ITypeInfo iface, List<Variant> variants, bool isUnion, int maxSizeBytes)
        {
            var ifaceRef = iface.FullyQualifiedName;
            var sb = new StringBuilder();
            sb.AppendLine("// <auto-generated> SumTypeRule </auto-generated>");
            if (host.Namespace != null) sb.AppendLine($"namespace {host.Namespace} {{");

            // Containing types are reopened as partial: they must be declared partial by the user.
            var containers = new List<ITypeInfo>();
            for (var c = host.ContainingType; c != null; c = c.ContainingType) containers.Insert(0, c);
            foreach (var c in containers)
                sb.AppendLine($"partial {(c.Kind == TypeKind.Struct ? "struct" : "class")} {c.Name} {{");

            sb.AppendLine($"partial {(isUnion ? "struct" : "interface")} {host.Name}");
            sb.AppendLine("{");
            sb.AppendLine($"    public enum Types {{ None, {string.Join(", ", variants.Select(v => v.Name))} }}");
            sb.AppendLine();
            sb.AppendLine("    /// <summary>Every Types value, None included: size per-kind arrays with it and index them by (int)Type.</summary>");
            sb.AppendLine($"    public const int Count = {variants.Count + 1};");

            // Storage: union only.
            if (isUnion)
            {
                sb.AppendLine();
                sb.AppendLine("    [global::System.Runtime.InteropServices.FieldOffset(0)] public Types Type;");
                if (maxSizeBytes > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine($"    /// <summary>Size budget from [SumTypeUnion(MaxSizeBytes = {maxSizeBytes})], checked by the static constructor.</summary>");
                    sb.AppendLine($"    public const int MaxSizeBytes = {maxSizeBytes};");
                    sb.AppendLine();
                    sb.AppendLine("    // Runs before the first static member use (an implicit conversion, GetKind), once per domain. A const read or default(T) does not run it.");
                    sb.AppendLine("    // A type has one static constructor: the union's own static setup goes in OnStaticInit.");
                    sb.AppendLine($"    static {host.Name}()");
                    sb.AppendLine("    {");
                    sb.AppendLine($"        var size = global::Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<{host.Name}>();");
                    sb.AppendLine($"        if (size > MaxSizeBytes) global::UnityEngine.Debug.LogError($\"{host.Name} is {{size}} bytes, above its MaxSizeBytes {{MaxSizeBytes}}: move a variant's big data out or raise MaxSizeBytes on [SumTypeUnion]\");");
                    sb.AppendLine("        OnStaticInit();");
                    sb.AppendLine("    }");
                    sb.AppendLine();
                    sb.AppendLine("    /// <summary>Optional: the union's static constructor body, called after the size check. Implement as <c>static partial void OnStaticInit() { .. }</c>.</summary>");
                    sb.AppendLine("    static partial void OnStaticInit();");
                }
                sb.AppendLine();
                foreach (var v in variants)
                    sb.AppendLine($"    public static implicit operator {host.Name}({v.Type.FullyQualifiedName} value) => new {host.Name} {{ Type = Types.{v.Name}, {v.Name} = value }};");

                // ToString, unless the union declares its own: the kind, plus the variant's text when the variant declares
                // ToString (a struct's default text is only its type name).
                if (!DeclaresToString(host))
                {
                    sb.AppendLine();
                    sb.AppendLine("    public override string ToString()");
                    sb.AppendLine("    {");
                    sb.AppendLine("        switch (Type)");
                    sb.AppendLine("        {");
                    sb.AppendLine("            case Types.None: return \"None\";");
                    foreach (var v in variants)
                        sb.AppendLine(DeclaresToString(v.Type)
                            ? $"            case Types.{v.Name}: return $\"{v.Name}({{{v.Name}}})\";"
                            : $"            case Types.{v.Name}: return \"{v.Name}\";");
                    sb.AppendLine("            default: return $\"Invalid({(int)Type})\";");
                    sb.AppendLine("        }");
                    sb.AppendLine("    }");
                }

                // Equals, when the union declares IEquatable<Self>: same kind, then the variant's own IEquatable, so no boxing.
                if (Implements(host, $"global::System.IEquatable<{host.FullyQualifiedName}>"))
                {
                    var notEquatable = variants.Where(v => !Implements(v.Type, $"global::System.IEquatable<{v.Type.FullyQualifiedName}>")).ToList();
                    foreach (var v in notEquatable)
                        context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM040", $"{host.Name} is IEquatable, so every variant must be IEquatable<itself>: {v.Type.FullName}", v.Type);
                    if (notEquatable.Count == 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine($"    public bool Equals({host.Name} other)");
                        sb.AppendLine("    {");
                        sb.AppendLine("        if (Type != other.Type) return false;");
                        sb.AppendLine("        switch (Type)");
                        sb.AppendLine("        {");
                        sb.AppendLine("            case Types.None: return true;");
                        foreach (var v in variants)
                            sb.AppendLine($"            case Types.{v.Name}: return {v.Name}.Equals(other.{v.Name});");
                        sb.AppendLine("            default:");
                        sb.AppendLine($"                global::UnityEngine.Debug.LogError($\"Unknown {host.Name} kind in Equals: {{Type}}\");");
                        sb.AppendLine("                return false;");
                        sb.AppendLine("        }");
                        sb.AppendLine("    }");

                        // Equals(object) boxes and is never the comparison we want: it throws, so a boxed compare shows up at
                        // once. EqualityComparer<T>.Default, Dictionary and List.Contains go through IEquatable and never call it.
                        if (!host.GetMethods().Any(m => m.Name == "Equals" && !m.IsStatic && m.GetParameters().Count() == 1 && m.GetParameters().First().Type.FullyQualifiedName == "object"))
                        {
                            sb.AppendLine();
                            sb.AppendLine($"    public override bool Equals(object obj) => throw new global::System.NotSupportedException(\"{host.Name}.Equals(object) boxes, compare with Equals({host.Name})\");");
                        }

                        // GetHashCode, consistent with Equals: the kind mixed with the variant's own hash. A variant without its
                        // own GetHashCode is error SUM041 (a struct's default boxes and is not Burst-safe); its case throws.
                        if (!host.GetMethods().Any(m => m.Name == "GetHashCode" && !m.IsStatic && !m.GetParameters().Any()))
                        {
                            sb.AppendLine();
                            sb.AppendLine("    public override int GetHashCode()");
                            sb.AppendLine("    {");
                            sb.AppendLine("        switch (Type)");
                            sb.AppendLine("        {");
                            foreach (var v in variants)
                            {
                                if (v.Type.GetMethods().Any(m => m.Name == "GetHashCode" && !m.IsStatic && !m.GetParameters().Any()))
                                {
                                    sb.AppendLine($"            case Types.{v.Name}: return (int)Type * 397 ^ {v.Name}.GetHashCode();");
                                    continue;
                                }
                                context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM041", $"{host.Name} is IEquatable, so every variant must declare GetHashCode: {v.Type.FullName}", v.Type);
                                sb.AppendLine($"            case Types.{v.Name}: throw new global::System.NotSupportedException(\"{v.Type.Name} declares no GetHashCode, so {host.Name}.GetHashCode can't hash it\");");
                            }
                            sb.AppendLine("            default: return (int)Type;");
                            sb.AppendLine("        }");
                            sb.AppendLine("    }");
                        }
                    }
                }
            }

            // GetKind: T is a struct, so the JIT folds the typeof compares per T. Burst compiles every branch for every T
            // (burst skill), so there it is a chain of up to Count compares.
            sb.AppendLine();
            sb.AppendLine($"    public static Types GetKind<T>() where T : unmanaged, {ifaceRef}");
            sb.AppendLine("    {");
            foreach (var v in variants)
                sb.AppendLine($"        if (typeof(T) == typeof({v.Type.FullyQualifiedName})) return Types.{v.Name};");
            sb.AppendLine($"        global::UnityEngine.Debug.LogError(\"Type is not a {iface.Name} variant in {host.Name}.GetKind\");");
            sb.AppendLine("        return Types.None;");
            sb.AppendLine("    }");

            EmitDispatches(context, sb, host, iface, variants, new KindSpace
            {
                Prefix = "Types",
                InstanceSwitchOn = "Type",
                HasFields = isUnion,
                InstanceOnly = false,
                Fieldless = new List<string>(),
            });

            sb.AppendLine("}");
            foreach (var _ in containers) sb.AppendLine("}");

            // variant.GetKind(): extension methods must live in a top-level static class. Container names in the class
            // name keep two nested sum types with the same name in one namespace apart.
            var hostRef = host.FullyQualifiedName;
            sb.AppendLine();
            sb.AppendLine($"public static class {string.Concat(containers.Select(c => c.Name + "_"))}{host.Name}KindExtensions");
            sb.AppendLine("{");
            sb.AppendLine($"    public static {hostRef}.Types GetKind<T>(this T variant) where T : unmanaged, {ifaceRef} => {hostRef}.GetKind<T>();");
            sb.AppendLine("}");

            if (host.Namespace != null) sb.AppendLine("}");

            context.AddSource($"{host.FullName}.SumType.g.cs", sb.ToString());
        }

        /// <summary>
        /// One body per [SumDispatch] / [SumSwitchTemplate] partial of host: classify the signature, choose the template
        /// (the attribute's, else the first default that fits), stamp it per variant, emit the switch.
        /// </summary>
        static void EmitDispatches(IGenContext context, StringBuilder sb, ITypeInfo host, ITypeInfo iface, List<Variant> variants, KindSpace kinds)
        {
            var hostMethods = host.GetMethods().ToList();
            var ifaceMethods = kinds.HasFields ? iface.GetMethods().ToList() : hostMethods;
            foreach (var m in hostMethods.Where(IsDispatch))
            {
                // Classify. Types is generated by this rule, so the rule sees it unresolved: match the name.
                var ps = m.GetParameters().ToList();
                if (m.IsStatic && kinds.InstanceOnly)
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM020", $"SumTypeTagged supports instance dispatch only (it has no Types for a kind parameter): {host.Name}.{m.Name}", m);
                    continue;
                }
                Shape shape;
                if (!m.IsStatic) shape = Shape.Instance;
                else if (ps.Count > 0 && ps[0].Type.Name == "Types") shape = ps.Count >= 2 && ps[1].Type.FullyQualifiedName == "void*" ? Shape.Pointer : Shape.Static;
                else
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM020", $"Static SumDispatch needs Types kind as first parameter: {host.Name}.{m.Name}", m);
                    continue;
                }
                if (shape == Shape.Instance && !kinds.HasFields)
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM020", $"SumDispatch on an interface needs a static method whose first parameter is Types kind: {host.Name}.{m.Name}", m);
                    continue;
                }
                var call = new Call
                {
                    Method = m.Name,
                    SwitchOn = shape == Shape.Instance ? kinds.InstanceSwitchOn : ps[0].Name,
                    Data = shape == Shape.Pointer ? ps[1].Name : null,
                    Rest = ps.Skip(shape == Shape.Instance ? 0 : shape == Shape.Pointer ? 2 : 1).ToList(),
                };
                var isVoid = m.ReturnType.FullyQualifiedName == "void";

                // Choose. A default fits when its shape matches and the method it calls exists: same name, the remaining
                // parameters. Static generic targets are assumed generic over the variant (IMethodInfo has no type parameters).
                string templateName, template;
                var custom = m.GetAttributes().FirstOrDefault(a => a.Name == "SumSwitchTemplateAttribute")?.ConstructorArguments
                    .Select(a => a.PrimitiveValue as string).FirstOrDefault();
                if (custom != null)
                {
                    templateName = "custom";
                    template = custom;
                }
                else
                {
                    var candidates = Defaults.Where(d => d.Shape == shape).ToList();
                    var chosen = candidates.Where(d => (d.Needs == Target.HostStaticGeneric ? hostMethods.Where(t => t.IsStatic) : ifaceMethods.Where(t => !t.IsStatic))
                        .Any(t => t.Name == m.Name && !IsDispatch(t) && SameParameters(t.GetParameters().ToList(), call.Rest))).ToList();
                    if (chosen.Count == 0)
                    {
                        var tried = string.Join("; ", candidates.Select(d => d.Needs == Target.HostStaticGeneric
                            ? $"{d.Name} needs static {m.Name}<T> on {host.Name}"
                            : $"{d.Name} needs {m.Name} on {iface.Name}"));
                        context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM021", $"SumDispatch {host.Name}.{m.Name}: no default template fits the remaining parameters ({tried})", m);
                        continue;
                    }
                    templateName = chosen[0].Name;
                    // Void: "return X;" becomes "X; return;".
                    var text = chosen[0].Text;
                    template = isVoid ? text.Substring("return ".Length, text.Length - "return ".Length - 1) + "; return;" : text;
                }

                // Check: a placeholder left after stamping is a typo, or one that does not exist for this shape or kind.
                var leftover = Placeholder(Stamp(template, call, variants[0], kinds.HasFields));
                if (leftover != null)
                {
                    var known = "{TYPE} {NAME} {METHOD} {ARGS}" + (call.Data != null ? " {DATA}" : "") + (kinds.HasFields ? " {FIELD}" : "");
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM022", $"SumSwitchTemplate of {host.Name}.{m.Name} has an unknown placeholder {leftover}; known here: {known}", m);
                    continue;
                }

                // Emit. The body repeats the declaration; unsafe must match on both parts (CS0764): unsafe exactly when a
                // pointer is involved.
                var isUnsafe = m.ReturnType.FullyQualifiedName.EndsWith("*") || ps.Any(p => p.Type.FullyQualifiedName.EndsWith("*"));
                var decl = string.Join(", ", ps.Select((p, i) => m.IsStatic && i == 0
                    ? $"Types {p.Name}"
                    : $"{SumTypeRule.Modifier(p.PassingKind)}{p.Type.FullyQualifiedName} {p.Name}"));

                sb.AppendLine();
                sb.AppendLine($"    // template: {templateName} \"{template.Replace("\r", " ").Replace("\n", " ")}\"");
                sb.AppendLine($"    {AccessibilityKeyword(m.Accessibility)} {(m.IsStatic ? "static " : "")}{(isUnsafe ? "unsafe " : "")}partial {m.ReturnType.FullyQualifiedName} {m.Name}({decl})");
                sb.AppendLine("    {");
                sb.AppendLine($"        switch ({call.SwitchOn})");
                sb.AppendLine("        {");
                foreach (var v in variants)
                {
                    // Braces: each case is its own scope, so a template may declare locals.
                    sb.AppendLine($"            case {kinds.Prefix}.{v.Name}: {{ {Stamp(template, call, v, kinds.HasFields)} }}");
                }
                if (kinds.Fieldless.Count > 0)
                {
                    // Kinds without a variant field (tagged only): nothing to dispatch to.
                    foreach (var f in kinds.Fieldless)
                        sb.AppendLine($"            case {kinds.Prefix}.{f}:");
                    foreach (var p in call.Rest.Where(p => p.PassingKind == ParameterPassingKind.Out))
                        sb.AppendLine($"                {p.Name} = default;");
                    sb.AppendLine(isVoid ? "                return;" : "                return default;");
                }
                sb.AppendLine("            default:");
                foreach (var p in call.Rest.Where(p => p.PassingKind == ParameterPassingKind.Out))
                    sb.AppendLine($"                {p.Name} = default;");
                sb.AppendLine($"                global::UnityEngine.Debug.LogError($\"Unknown {host.Name} kind in {m.Name}: {{{call.SwitchOn}}}\");");
                sb.AppendLine(isVoid ? "                return;" : "                return default;");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
            }
        }

        /// <summary>Tagged: reopens the struct for the dispatch bodies only, the struct owns everything else.</summary>
        static void EmitTagged(IGenContext context, ITypeInfo host, ITypeInfo iface, List<Variant> variants, KindSpace kinds)
        {
            var sb = new StringBuilder();
            sb.AppendLine("// <auto-generated> SumTypeRule </auto-generated>");
            if (host.Namespace != null) sb.AppendLine($"namespace {host.Namespace} {{");

            // Containing types are reopened as partial: they must be declared partial by the user.
            var containers = new List<ITypeInfo>();
            for (var c = host.ContainingType; c != null; c = c.ContainingType) containers.Insert(0, c);
            foreach (var c in containers)
                sb.AppendLine($"partial {(c.Kind == TypeKind.Struct ? "struct" : "class")} {c.Name} {{");

            sb.AppendLine($"partial struct {host.Name}");
            sb.AppendLine("{");
            EmitDispatches(context, sb, host, iface, variants, kinds);
            sb.AppendLine("}");
            foreach (var _ in containers) sb.AppendLine("}");
            if (host.Namespace != null) sb.AppendLine("}");

            context.AddSource($"{host.FullName}.SumType.g.cs", sb.ToString());
        }

        /// <summary>Method placeholders first: {ARGS} and {DATA} expand to parameter names, never to placeholders.</summary>
        static string Stamp(string template, Call call, Variant v, bool isUnion)
        {
            var args = string.Join(", ", call.Rest.Select(p => $"{SumTypeRule.Modifier(p.PassingKind)}{p.Name}"));
            var stamped = template.Replace("{METHOD}", call.Method).Replace("{ARGS}", args);
            if (call.Data != null) stamped = stamped.Replace("{DATA}", call.Data);
            stamped = stamped.Replace("{TYPE}", v.Type.FullyQualifiedName).Replace("{NAME}", v.Name);
            return isUnion ? stamped.Replace("{FIELD}", v.Name) : stamped;
        }

        /// <summary>The first {UPPERCASE} token, or null.</summary>
        static string Placeholder(string text)
        {
            for (var open = text.IndexOf('{'); open >= 0; open = text.IndexOf('{', open + 1))
            {
                var close = text.IndexOf('}', open + 1);
                if (close > open + 1 && text.Substring(open + 1, close - open - 1).All(c => c >= 'A' && c <= 'Z'))
                    return text.Substring(open, close - open + 1);
            }
            return null;
        }

        static bool IsDispatch(IMethodInfo m) => m.GetAttributes().Any(a => a.Name == "SumDispatchAttribute" || a.Name == "SumSwitchTemplateAttribute");

        static bool SameParameters(List<IParameterInfo> a, List<IParameterInfo> b) =>
            a.Count == b.Count && a.Zip(b, (x, y) => x.PassingKind == y.PassingKind && x.Type.FullyQualifiedName == y.Type.FullyQualifiedName).All(same => same);

        static string AccessibilityKeyword(Accessibility a) => a switch
        {
            Accessibility.Private => "private",
            Accessibility.Protected => "protected",
            Accessibility.Internal => "internal",
            Accessibility.ProtectedOrInternal => "protected internal",
            Accessibility.ProtectedAndInternal => "private protected",
            _ => "public",
        };

        /// <summary>The parameter modifier keyword, with its trailing space.</summary>
        internal static string Modifier(ParameterPassingKind kind) => kind switch
        {
            ParameterPassingKind.In => "in ",
            ParameterPassingKind.Ref => "ref ",
            ParameterPassingKind.Out => "out ",
            _ => "",
        };
    }
}
