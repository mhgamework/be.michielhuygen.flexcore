using System;

namespace FlexCore.SumTypes
{
    // Expand: a template stamped once per item of a list, outside a switch (the note's base.expand; derive is the same over
    // fields). The attribute's name says what is looped over, where it sits says where the output goes:
    //   on a partial type    → one member per item inside it
    //   on a partial method  → its body, one braced block per item and nothing else; a hand-written method around it does
    //                          the setup and the result (declare the expanded one private when only the wrapper calls it)
    //   ...ToAssembly on a partial type → one assembly-level line per item at the top of that type's generated file; the
    //                          type is reopened there, so Ctrl-click on it reaches the generated lines
    // Placeholders: {NAME} the field or kind name, {TYPE} its type (fully qualified), {HOST} the holder (fully qualified,
    // without type arguments), {HOSTNAME} its simple name. Generated files have no usings: names outside the holder's
    // namespace need global::. WIP: incubating.

    /// <summary>Loop over the instance fields of a struct, in declaration order.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class SumExpandFieldsWIPAttribute : Attribute
    {
        public readonly Type List;
        public readonly string Template;
        public SumExpandFieldsWIPAttribute(Type list, string template) { List = list; Template = template; }
    }

    /// <summary>Loop over the variants of a sum type ([SumTypeUnion] or [SumTypeCollectPartials]), in kind order.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class SumExpandVariantsWIPAttribute : Attribute
    {
        public readonly Type List;
        public readonly string Template;
        public SumExpandVariantsWIPAttribute(Type list, string template) { List = list; Template = template; }
    }

    /// <summary>Loop over the variants of a sum type, one assembly-level line each, e.g. a RegisterGenericJobType per variant.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface, AllowMultiple = true)]
    public sealed class SumExpandVariantsToAssemblyWIPAttribute : Attribute
    {
        public readonly Type List;
        public readonly string Template;
        public SumExpandVariantsToAssemblyWIPAttribute(Type list, string template) { List = list; Template = template; }
    }

    /// <summary>
    /// Derive recipes: per-field texts for SumExpandFieldsWIP on a method, the way SumDispatchAttribute holds the dispatch
    /// defaults. The comment above each names the expanded method and the wrapper around it.
    /// </summary>
    public static class SumDeriveWIP
    {
        // partial void EqualsEach(in Self other, ref bool equal);  wrapper: var equal = true; EqualsEach(other, ref equal); return equal;
        public const string EqualsEach = "equal &= {NAME}.Equals(other.{NAME});";

        // partial void DebugEach(StringBuilder sb);  wrapper: "Self { " + items + " }", managed, debug only (Append(object) boxes).
        public const string DebugEach = "sb.Append(\"{NAME} = \").Append({NAME}).Append(\", \");";

        // public partial void Write(ref UnsafeAppendBuffer buffer);  raw bytes per field in field order: the order is the format.
        public const string WriteEach = "buffer.Add({NAME});";

        // partial void ReadEach(ref UnsafeAppendBuffer.Reader reader);  wrapper: var value = new Self(); value.ReadEach(ref reader); return value;
        public const string ReadEach = "{NAME} = reader.ReadNext<{TYPE}>();";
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
    public sealed class SumExpandRule : IGenRule
    {
        const string Fields = "SumExpandFieldsWIPAttribute";
        const string Variants = "SumExpandVariantsWIPAttribute";
        const string VariantsToAssembly = "SumExpandVariantsToAssemblyWIPAttribute";

        struct Item
        {
            public string Name;
            public ITypeInfo Type;
        }

        public void Run(IGenContext context)
        {
            // One walk over every type (includes referenced assemblies): holders are types declared here with an expand on
            // themselves or on one of their methods. Sorted, so the generated text does not depend on file order.
            var all = context.GetAllTypes().ToList();
            var holders = all
                .Where(t => t.IsFromSource && (t.GetAttributes().Any(IsExpand) || t.GetMethods().Any(m => m.GetAttributes().Any(IsExpand))))
                .OrderBy(t => t.FullyQualifiedName, StringComparer.Ordinal)
                .ToList();
            if (holders.Count == 0) return;
            var structs = all.Where(t => t.Kind == TypeKind.Struct && !t.IsGenericType).ToList();

            foreach (var holder in holders)
            {
                // Containers are reopened by name only, so they must not be generic; the holder itself may be.
                var containers = new List<ITypeInfo>();
                for (var c = holder.ContainingType; c != null; c = c.ContainingType) containers.Insert(0, c);
                if (containers.Any(c => c.FullyQualifiedName.EndsWith(">")))
                {
                    context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM052", $"SumExpand needs non-generic containing types (their type parameters are not visible to the rule): {holder.FullName}", holder);
                    continue;
                }

                var top = new StringBuilder();
                var body = new StringBuilder();

                // On the type: members inside it, or assembly lines at the top of its file.
                foreach (var a in holder.GetAttributes().Where(IsExpand))
                {
                    if (!Args(a, out var list, out var template)) continue;
                    var items = List(context, structs, a.Name, list, holder, null);
                    if (items == null || !Known(context, template, items[0], holder, a.Name, null)) continue;
                    var target = a.Name == VariantsToAssembly ? top : body;
                    foreach (var item in items) target.AppendLine((target == body ? "    " : "") + Stamp(template, item, holder));
                }

                // On a method: its body, one block per item.
                foreach (var m in holder.GetMethods())
                {
                    var expands = m.GetAttributes().Where(IsExpand).ToList();
                    if (expands.Count == 0) continue;
                    if (expands.Count > 1)
                    {
                        context.ReportDiagnostic(DiagnosticSeverity2.Error, "SUM053", $"{holder.Name}.{m.Name} has {expands.Count} expands; a method body is one expand", m);
                        continue;
                    }
                    var a = expands[0];
                    if (!Args(a, out var list, out var template)) continue;
                    var items = List(context, structs, a.Name, list, holder, m);
                    if (items == null || !Known(context, template, items[0], holder, a.Name, m)) continue;

                    // The body repeats the declaration; unsafe must match on both parts (CS0764).
                    var ps = m.GetParameters().ToList();
                    var isUnsafe = m.ReturnType.FullyQualifiedName.EndsWith("*") || ps.Any(p => p.Type.FullyQualifiedName.EndsWith("*"));
                    var decl = string.Join(", ", ps.Select(p => $"{SumTypeRule.Modifier(p.PassingKind)}{p.Type.FullyQualifiedName} {p.Name}"));
                    body.AppendLine();
                    body.AppendLine($"    {AccessibilityKeyword(m.Accessibility)} {(m.IsStatic ? "static " : "")}{(isUnsafe ? "unsafe " : "")}partial {m.ReturnType.FullyQualifiedName} {m.Name}({decl})");
                    body.AppendLine("    {");
                    foreach (var item in items) body.AppendLine("        { " + Stamp(template, item, holder) + " }");
                    body.AppendLine("    }");
                }

                if (top.Length == 0 && body.Length == 0) continue;

                // The holder is reopened even when it only has assembly lines: Ctrl-click on it then offers this file.
                var sb = new StringBuilder();
                sb.AppendLine("// <auto-generated> SumExpandRule </auto-generated>");
                sb.Append(top);
                if (holder.Namespace != null) sb.AppendLine($"namespace {holder.Namespace} {{");
                foreach (var c in containers) sb.AppendLine($"partial {Keyword(c)} {c.Name} {{");
                sb.AppendLine($"partial {Keyword(holder)} {holder.Name}{TypeParameters(holder)}");
                sb.AppendLine("{");
                sb.Append(body);
                sb.AppendLine("}");
                foreach (var _ in containers) sb.AppendLine("}");
                if (holder.Namespace != null) sb.AppendLine("}");
                context.AddSource($"{HintName(holder.FullName)}.SumExpand.g.cs", sb.ToString());
            }
        }

        static bool IsExpand(IAttributeInfo a) => a.Name == Fields || a.Name == Variants || a.Name == VariantsToAssembly;

        /// <summary>False for an attribute that did not bind its constructor; the compiler reports that one.</summary>
        static bool Args(IAttributeInfo a, out ITypeInfo list, out string template)
        {
            list = a.ConstructorArguments.Count == 2 ? a.ConstructorArguments[0].TypeValue : null;
            template = a.ConstructorArguments.Count == 2 ? a.ConstructorArguments[1].PrimitiveValue as string : null;
            return list != null && template != null;
        }

        /// <summary>
        /// Fields: the type's instance fields in order. Variants: a collect's implementers sorted by full name (SumTypeRule's
        /// kind order), or a union's fields (they are its variants, in kind order). Null after reporting.
        /// </summary>
        static List<Item> List(IGenContext context, List<ITypeInfo> structs, string attribute, ITypeInfo list, ITypeInfo holder, IMethodInfo method)
        {
            var where = method != null ? $"{holder.Name}.{method.Name}" : holder.Name;
            var isCollect = list.HasAttribute("SumTypeCollectPartials");
            var isUnion = list.HasAttribute("SumTypeUnion");
            if (attribute != Fields && !isCollect && !isUnion)
            {
                Report(context, "SUM054", $"SumExpandVariants on {where} needs a sum type ([SumTypeUnion] or [SumTypeCollectPartials]): {list.FullName}", holder, method);
                return null;
            }

            var items = attribute != Fields && isCollect
                ? structs
                    .Where(s => s.IsUnmanagedType && s.GetInterfaces().Any(i => i.FullyQualifiedName == list.FullyQualifiedName))
                    .OrderBy(s => s.FullyQualifiedName, StringComparer.Ordinal)
                    .Select(s => new Item { Name = s.Name, Type = s })
                    .ToList()
                // Compiler-made fields (auto-property backing fields) have names starting with '<'.
                : list.GetFields().Where(f => !f.IsStatic && !f.Name.StartsWith("<")).Select(f => new Item { Name = f.Name, Type = f.Type }).ToList();

            if (items.Count == 0)
            {
                Report(context, "SUM050", $"SumExpand list on {where} has no items (a sum type without variants, or a type without instance fields): {list.FullName}", holder, method);
                return null;
            }
            return items;
        }

        /// <summary>False after reporting a placeholder left once the first item is stamped.</summary>
        static bool Known(IGenContext context, string template, Item first, ITypeInfo holder, string attribute, IMethodInfo method)
        {
            var leftover = Placeholder(Stamp(template, first, holder));
            if (leftover == null) return true;
            var message = $"{attribute} on {holder.Name}{(method != null ? "." + method.Name : "")} has an unknown placeholder {leftover}; known: {{NAME}} {{TYPE}} {{HOST}} {{HOSTNAME}}";
            Report(context, "SUM051", message, holder, method);
            return false;
        }

        /// <summary>On the method when the expand sits on one, else on the holder.</summary>
        static void Report(IGenContext context, string id, string message, ITypeInfo holder, IMethodInfo method)
        {
            if (method != null) context.ReportDiagnostic(DiagnosticSeverity2.Error, id, message, method);
            else context.ReportDiagnostic(DiagnosticSeverity2.Error, id, message, holder);
        }

        static string Stamp(string template, Item item, ITypeInfo holder)
        {
            var host = holder.FullyQualifiedName;
            var generic = host.IndexOf('<');
            return template
                .Replace("{NAME}", item.Name)
                .Replace("{TYPE}", item.Type.FullyQualifiedName)
                .Replace("{HOST}", generic < 0 ? host : host.Substring(0, generic))
                .Replace("{HOSTNAME}", holder.Name);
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

        /// <summary>"&lt;T&gt;" for a generic definition (its display name ends with the parameter list), else "". Constraints may be left out on a partial part.</summary>
        static string TypeParameters(ITypeInfo t)
        {
            var name = t.FullyQualifiedName;
            var at = name.LastIndexOf(t.Name + "<", StringComparison.Ordinal);
            return at < 0 || !name.EndsWith(">") ? "" : name.Substring(at + t.Name.Length);
        }

        static string HintName(string name) => new string(name.Select(c => char.IsLetterOrDigit(c) || c == '.' || c == '_' ? c : '_').ToArray());

        static string Keyword(ITypeInfo t) => t.Kind == TypeKind.Struct ? "struct" : t.Kind == TypeKind.Interface ? "interface" : "class";

        static string AccessibilityKeyword(Accessibility a) => a switch
        {
            Accessibility.Private => "private",
            Accessibility.Protected => "protected",
            Accessibility.Internal => "internal",
            Accessibility.ProtectedOrInternal => "protected internal",
            Accessibility.ProtectedAndInternal => "private protected",
            _ => "public",
        };
    }
}
