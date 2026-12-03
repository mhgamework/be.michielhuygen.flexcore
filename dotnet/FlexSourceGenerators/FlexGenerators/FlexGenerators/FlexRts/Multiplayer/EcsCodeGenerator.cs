using System;
using System.Collections.Generic;
using System.Linq;
using FlexGenerators.Contracts;

namespace FlexGenerators.Sample
{
    // [GeneratorRuleForInterface(typeof(IFlexComponent))]
    // public class Generator : IGenRuleForInterface
    [GeneratorRule]
    public class EcsCodeGenerator : IGenRule
    {
        public void Run(IGenContext context)
        {
            generateEcsProxies(context);
            generateIFlexJob(context);
            generateFlexDatabaseMethods(context);
            generateComponentRegistry(context);
        }

        private void generateComponentRegistry(IGenContext context)
        {
            string registerNative = "";
            string registerManaged = "";

            var types = context.GetAllTypes()
                .Where(f =>
                    (f.Kind == TypeKind.Struct || f.Kind == TypeKind.Class) &&
                    !f.IsAbstract &&
                    f.ImplementsInterface("IFlexComponent")).ToList();

            foreach (var type in types)
            {
                if (type.ImplementsInterface("IFlexComponent") && type.Kind == TypeKind.Class)
                    registerManaged += $"registerComponentTypeManaged<{type.FullyQualifiedName}>();\n";
                else if (type.ImplementsInterface("IFlexComponent") && type.Kind == TypeKind.Struct)
                    registerNative += $"registerComponentTypeNative<{type.FullyQualifiedName}>();\n";
                else throw new Exception($"Found IFlexComponent that is neither managed or native?? {type.FullyQualifiedName}");
            }

            var source = $@"

namespace Rts2.Core
{{
    public partial struct NativeFlexDatabaseRegistry
    {{
    
        partial void registerAllComponentTypes()
        {{
            {registerNative}
            {registerManaged}
        }}
    }}
}}
";
            context.AddSource($"NativeFlexDatabaseRegistry.g.cs", source);
        }


        private void generateFlexDatabaseMethods(IGenContext context)
        {
            //TODO: fix this filter
            var types = context.GetAllTypes()
                .Where(f =>
                    // f.Name.Contains("Component") &&
                    (f.Kind == TypeKind.Struct || f.Kind == TypeKind.Class) &&
                    !f.IsAbstract &&
                    f.ImplementsInterface("IFlexComponent")).ToList();

            var deletes = "";
            foreach (var t in types)
            {
                if (t.ImplementsInterface("IFlexComponentPreserved")) continue; // dont remove preserved
                deletes += $"this.TryRemoveComponent<{t.FullyQualifiedName}>(e);\n";
            }

            var listAllComponentTypes = "";
            foreach (var t in types)
                listAllComponentTypes += $"if (Database.HasComponentDEBUG<{t.FullyQualifiedName}>(e)) types.Add(typeof({t.FullyQualifiedName}));\n";


            var trygetBoxed = "";
            var trygetBoxedDEBUG = "";
            foreach (var t in types)
            {
                if (t.ImplementsInterface("IFlexComponent") && t.Kind == TypeKind.Class)
                    {
                    trygetBoxed += $"if (type.ManagedType == typeof({t.FullyQualifiedName})) return tryGetComponentBoxedManaged<{t.FullyQualifiedName}>(e, out component);\n";
                    trygetBoxedDEBUG += $"if (type.ManagedType == typeof({t.FullyQualifiedName})) return tryGetComponentBoxedManagedDEBUG<{t.FullyQualifiedName}>(e, out component);\n";
                    }
                else
                 {   
                    trygetBoxed += $"if (type.ManagedType == typeof({t.FullyQualifiedName})) return tryGetComponentBoxedNative<{t.FullyQualifiedName}>(e, out component);\n";
                    trygetBoxedDEBUG += $"if (type.ManagedType == typeof({t.FullyQualifiedName})) return tryGetComponentBoxedNativeDEBUG<{t.FullyQualifiedName}>(e, out component);\n";
                }
            }
                
            
            var source = $@"

//namespace 
//{{
public partial class FlexDatabase
{{
    //TODO @review this can be done using ComponentTypes and the registry
    private partial void removeAllNonPreservedComponents(FlexEntity e)
    {{
        {deletes}
    }}
    //TODO @review this can be done using ComponentTypes and the registry
    private partial void listAllComponentTypesDEBUG(FlexEntity e, System.Collections.Generic.List<System.Type> types)
    {{
        {listAllComponentTypes}
    }}

    
    public partial bool tryGetComponentBoxed(FlexEntity e, Rts2.Core.ComponentType type, out object component)
    {{
        {trygetBoxed}

        throw new System.Exception($""Could not find component: {{type.ManagedType}}"");
    }}
    public partial bool tryGetComponentBoxedDEBUG(FlexEntity e, Rts2.Core.ComponentType type, out object component)
    {{
        {trygetBoxedDEBUG}

        throw new System.Exception($""Could not find component: {{type.ManagedType}}"");
    }}
}}
//}}
";
            context.AddSource($"FlexDatabase.g.cs", source);
        }

        private static void generateIFlexJob(IGenContext context)
        {
            var types = context.GetAllTypes()
                .Where(f =>
                    f.Name.Contains("Job") &&
                    f.Kind == TypeKind.Struct &&
                    f.ImplementsInterface("IFlexJob")).ToList();
            foreach (var type in types)
            {
                var m = type.GetMethods().FirstOrDefault(m => m.Name == "Execute");
                if (m == null) continue;

                var ifs = "";
                string execute = "";
                string queryHas = "";
                var parameters = m.GetParameters().ToList();
                foreach (var p in parameters)
                {
                    if (p.Type.Name == "FlexEntity") continue; // hack to skip first
                    if (p.Type.FullyQualifiedName == "int") continue; // hack to skip index (second slot only) 
                    if (execute.Length != 0) execute += ", ";

                    // Support Optional2<T> as read-only parameter: TryGet, pass Optional2<T>, and DO NOT add to query filter
                    var isOptional = p.Type.Name == "Optional2" && p.Type.IsGenericType;
                    if (isOptional)
                    {
                        var inner = p.Type.GetTypeArguments().First();

                        // Guard against ref Optional<T> which is not supported
                        if (p.PassingKind == ParameterPassingKind.Ref || p.PassingKind == ParameterPassingKind.Out)
                        {
                            context.ReportDiagnostic(DiagnosticSeverity2.Error, "ECS201",
                                $"Optional2<{inner.FullyQualifiedName}> cannot be passed by {p.PassingKind} in IFlexJob.Execute; only regular (read-only) Optional2<T> is supported",
                                m);
                        }

                        // Declare Optional2<T> and try-get the component
                        ifs += $"Optional2<{inner.FullyQualifiedName}> {p.Name} = default;\n";
                        ifs += $"if (Database.TryGetComponentRO(Entities[index], out {inner.FullyQualifiedName} __opt_{p.Name})) {p.Name} = __opt_{p.Name};\n";

                        // Pass Optional2<T> to Execute
                        execute += p.Name;

                        // Do NOT add to queryHas for Optional2<T>
                        continue;
                    }

                    if (p.PassingKind == ParameterPassingKind.Ref)
                    {
                        ifs += $"if (!Database.TryGetComponentRW(Entities[index], out Ref<{p.Type.FullyQualifiedName}> {p.Name})) return;\n";
                        execute += $"ref {p.Name}.Value";
                        queryHas += $"query = query.Has<{p.Type.FullyQualifiedName}>();\n";
                    }
                    else
                    {
                        ifs += $"if (!Database.TryGetComponentRO(Entities[index], out {p.Type.FullyQualifiedName} {p.Name})) return;\n";
                        execute += p.Name;
                        queryHas += $"query = query.Has<{p.Type.FullyQualifiedName}>();\n";
                    }

                }

                var executeCommand = "";
                if (parameters.Count() > 1 && parameters[1].Type.FullyQualifiedName == "int")
                    executeCommand = $"Execute(Entities[index], index,{execute});";
                else
                    executeCommand = $"Execute(Entities[index],{execute});";
                
                var source = $@"
using System;
using System.Collections.Generic;
using Reusable.FlexContainer;
using Rts2.Bootstrap;
using Rts2.Core.Features.Multiplayer;
using Rts2.Core.Infra.AssetsSystems;
using Rts2.Core.Infra.Database;
using Unity.Mathematics;
using Unity.Collections;
using UnityEngine;
using Unity.Jobs;
using Unity.Collections.LowLevel.Unsafe;
using EcsProxies; // included the proxy trygetcomponents


namespace {type.Namespace}
{{
    public partial class {type.ContainingType.Name}
    {{
        public partial struct {type.Name} : IJobParallelForDefer, IJob
        {{
            [ReadOnly] private FlexDatabaseNative Database;
            [ReadOnly] private NativeArray<FlexEntity> Entities;

            public void Execute(int index)
            {{
                {ifs}
                {executeCommand}
            }}
            public void Execute()
            {{
                for (int i = 0; i < Entities.Length; i++)
                {{
                    Execute(i);
                }}
            }}

            [Unity.Burst.BurstDiscard]
            public void Bind(FlexDatabaseNative db, NativeArray<FlexEntity> entities)
            {{
                Database = db;
                Entities = entities;
            }}

            public FlexDatabaseQuery AddToQuery(FlexDatabaseQuery query)
            {{
                {queryHas}
                return query;
            }}
        }}
    }}
}}
";
                context.AddSource($"{type.Name}.g.cs", source);
            }
        }

        private void generateEcsProxies(IGenContext context)
        {
            //TODO: fix this filter
            var types = context.GetAllTypes()
                .Where(f =>
                    //f.Name.Contains("Component") &&
                    f.Kind == TypeKind.Struct &&
                    f.ImplementsInterface("IFlexComponent")).ToList();

            foreach (var t in types)
                Gen(context, t);
        }

        public void Gen(IGenContext ctx, ITypeInfo t)
        {
            var proxyName = getProxyName(t);
            var proxyFullName = getProxyFullName(t, proxyName);

            var fields = "";
            foreach (var f in t.GetFields())
            {
                if (f.Accessibility != Accessibility.Public) continue;
                if (f.IsStatic) continue;
                if (f.IsReadOnly)
                    fields += $"public {f.Type.FullyQualifiedName} {f.Name} {{get=>component.{f.Name};}}\n";
                else
                    fields += $"public {f.Type.FullyQualifiedName} {f.Name} {{get=>component.{f.Name}; set=>component.{f.Name} = value;}}\n";
            }

            // var methods = "";
            // foreach (var m in t.GetMethods())
            // {
            //     if (m.Accessibility != Accessibility.Public) continue;
            //     var parameters = "";
            //     var arguments = "";
            //     methods += $"public {m.ReturnType.FullyQualifiedName} {m.Name}({parameters}) => component.{m.Name}({arguments});\n";
            // }

            var properties = "";
            foreach (var m in t.GetProperties())
            {
                if (m.Accessibility != Accessibility.Public) continue;
                var parameters = "";
                var arguments = "";
                properties += $"public {m.Type.FullyQualifiedName} {m.Name} => component.{m.Name};\n";
            }

            // Generate a simple utility class as an example
            var source = $@"
using System;
using System.Collections.Generic;
using Reusable.FlexContainer;
using Rts2.Bootstrap;
using Rts2.Core.Features.Multiplayer;
using Rts2.Core.Infra.AssetsSystems;
using Rts2.Core.Infra.Database;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;


namespace {t.Namespace ?? "EcsProxies"}
{{

    public struct {proxyName} : Rts2.Core.IEcsProxy
    {{
        public FlexEntity Entity;

        private ref {t.FullyQualifiedName} component => ref FlexECS.ProxyHelpers.GetRefRW<{t.FullyQualifiedName}>(Entity);
       
        public {proxyName}(FlexEntity entity) => Entity = entity;

        {fields}
        {properties}
        
    }}

    [Unity.Burst.BurstCompile]
    public static class {t.Name}ProxyExtensions
    {{
        [System.Runtime.CompilerServices.MethodImplAttribute(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static bool TryGetComponent(this FlexDatabase db, FlexEntity e, out {proxyName} component)
        {{
            var hasComponent = db.HasComponent<{t.FullyQualifiedName}>(e);
            component = hasComponent ? new {proxyFullName}(e) : default;
            return hasComponent;
        }}
        //public static {proxyFullName} Get{proxyName}(this FlexDatabase db, FlexEntity e)
        //{{
        //    if (!db.HasComponent<{t.FullyQualifiedName}>(e)) throw new Exception($""Entity does not have component {{nameof({t.Name})}}: {{e}}"");
        //    return new {proxyName}(e);
        //}}
    }}
}}
";
            ctx.AddSource($"{proxyName}.g.cs", source);
        }

        private static string getProxyFullName(ITypeInfo t, string proxyName)
        {
            if (t.Namespace == null) return $"global::EcsProxies.{proxyName}";
            return $"global::{t.Namespace}.{proxyName}";
        }

        private static string getProxyName(ITypeInfo t)
        {
            var proxyName = $"{t.Name}Proxy";
            // if (t.Name == "TransformComponent") proxyName = "TransformComponentProxy";
            return proxyName;
        }
    }
}